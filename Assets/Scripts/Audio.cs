using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 音の再生窓口。どこからでも Audio.Sfx("jump") や Audio.Bgm("game") で鳴らせる。
/// ・音は Synth.cs がコードで作る。Assets/Resources/Sounds/ に同名の音声ファイルを置けば、そちらが優先される
///     効果音: Sounds/<名前>(例: Sounds/shoot_pistol.wav)   BGM: Sounds/Bgm_<名前>(例: Sounds/Bgm_boss.wav)
/// ・音量(全体・効果音・BGM)は PlayerPrefs に保存され、次回起動でも残る。
/// ・実際に音を出す AudioManager は、最初に使われたときに自動で作られ、シーンをまたいで残る。
/// </summary>
public static class Audio
{
    const string MasterKey = "neon_vol_master", SfxKey = "neon_vol_sfx", BgmKey = "neon_vol_bgm";

    /// <summary>全体の音量(0〜1)。</summary>
    public static float Master
    {
        get => PlayerPrefs.GetFloat(MasterKey, 0.7f);
        set
        {
            PlayerPrefs.SetFloat(MasterKey, Mathf.Clamp01(value));
            AudioListener.volume = Mathf.Clamp01(value);
        }
    }

    /// <summary>効果音の音量(0〜1)。</summary>
    public static float SfxVolume
    {
        get => PlayerPrefs.GetFloat(SfxKey, 1f);
        set => PlayerPrefs.SetFloat(SfxKey, Mathf.Clamp01(value));
    }

    /// <summary>BGMの音量(0〜1)。</summary>
    public static float BgmVolume
    {
        get => PlayerPrefs.GetFloat(BgmKey, 0.5f);
        set => PlayerPrefs.SetFloat(BgmKey, Mathf.Clamp01(value));
    }

    static readonly Dictionary<string, AudioClip> sfxCache = new Dictionary<string, AudioClip>();
    static readonly Dictionary<string, AudioClip> bgmCache = new Dictionary<string, AudioClip>();
    static readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();

    // ドメインリロード無効の設定でも、再生開始時に状態を初期化する
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        sfxCache.Clear();
        bgmCache.Clear();
        lastPlayed.Clear();
    }

    /// <summary>
    /// 効果音を鳴らす。volume: 音量の倍率 / pitch: 音の高さの倍率(1 = そのまま)。
    /// 毎回ほんの少し高さをずらして、単調に聞こえないようにしている。
    /// 同じ音が 0.035 秒以内に重なる場合は鳴らさない(クリスタルを一度に取ったときなどのうるささ対策)。
    /// </summary>
    public static void Sfx(string name, float volume = 1f, float pitch = 1f)
    {
        float now = Time.unscaledTime;
        if (lastPlayed.TryGetValue(name, out float last) && now - last < 0.035f) return;
        lastPlayed[name] = now;

        var clip = GetSfx(name);
        if (clip == null) return;
        AudioManager.Instance.PlaySfx(clip, volume * SfxVolume, pitch * Random.Range(0.94f, 1.06f));
    }

    /// <summary>BGMを切り替える(名前: title / game / boss、"none" で停止)。いまと同じ曲なら何もしない。切り替えはフェードで行う。</summary>
    public static void Bgm(string name) => AudioManager.Instance.SetBgm(name);

    /// <summary>効果音のクリップを返す(Resources にあればそれ、無ければ合成)。</summary>
    public static AudioClip GetSfx(string name)
    {
        if (!sfxCache.TryGetValue(name, out var clip))
        {
            clip = Resources.Load<AudioClip>("Sounds/" + name);
            if (clip == null) clip = Synth.Sfx(name);
            sfxCache[name] = clip;
        }
        return clip;
    }

    /// <summary>BGMのクリップを返す(Resources にあればそれ、無ければ合成)。</summary>
    public static AudioClip GetBgm(string name)
    {
        if (!bgmCache.TryGetValue(name, out var clip))
        {
            clip = Resources.Load<AudioClip>("Sounds/Bgm_" + name);
            if (clip == null) clip = Synth.Bgm(name);
            bgmCache[name] = clip;
        }
        return clip;
    }

    /// <summary>全ての音を先に作っておく(ゲーム中に初めて鳴らしたときのカクつきを防ぐ)。</summary>
    public static void Preload()
    {
        foreach (var n in Synth.SfxNames) GetSfx(n);
        foreach (var n in Synth.BgmNames) GetBgm(n);
    }
}

/// <summary>
/// 実際に音を出す係。効果音は 16 個の AudioSource を順番に使い回し(同時に最大16音)、BGM は専用の1つで鳴らす。
/// ・BGM の切り替えはフェードアウト → 切り替え → フェードイン
/// ・マップを開いて時間が止まっている間は、BGM を小さくする
/// ・スローモーション中は、BGM の高さを下げる(ヒットストップの一瞬は変えない)
/// </summary>
public class AudioManager : MonoBehaviour
{
    const int Voices = 16;

    static AudioManager instance;

    public static AudioManager Instance
    {
        get
        {
            if (instance == null)
            {
                var go = new GameObject("AudioManager");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<AudioManager>();
            }
            return instance;
        }
    }

    AudioSource[] voices;
    int nextVoice;
    AudioSource music;
    string wanted = "none", playing = "none";   // 鳴らしたい曲 / いま鳴っている曲
    float musicGain;                            // フェード用の音量(0〜1)

    void Awake()
    {
        AudioListener.volume = Audio.Master;

        voices = new AudioSource[Voices];
        for (int i = 0; i < Voices; i++) voices[i] = NewSource(false);
        music = NewSource(true);

        Audio.Preload();
    }

    AudioSource NewSource(bool loop)
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.loop = loop;
        s.spatialBlend = 0f;   // 2Dの音(距離で小さくならない)
        return s;
    }

    public void PlaySfx(AudioClip clip, float volume, float pitch)
    {
        var s = voices[nextVoice];
        nextVoice = (nextVoice + 1) % Voices;   // 一番古い音から順に使い回す
        s.clip = clip;
        s.volume = Mathf.Clamp01(volume);
        s.pitch = pitch;
        s.Play();
    }

    public void SetBgm(string name) => wanted = name;

    void Update()
    {
        float dt = Time.unscaledDeltaTime;

        // 曲の切り替え: 今の曲をフェードアウトして、消えたら新しい曲を始める
        if (playing != wanted)
        {
            musicGain = Mathf.MoveTowards(musicGain, 0f, dt * 2.5f);
            if (musicGain <= 0.001f)
            {
                music.Stop();
                playing = wanted;
                if (playing != "none")
                {
                    music.clip = Audio.GetBgm(playing);
                    music.Play();
                }
            }
        }
        else
        {
            musicGain = Mathf.MoveTowards(musicGain, playing == "none" ? 0f : 1f, dt * 1.5f);
        }

        float duck = Time.timeScale <= 0.001f ? 0.35f : 1f;   // マップを開いている間は小さく
        music.volume = musicGain * Audio.BgmVolume * duck;
        music.pitch = Time.timeScale > 0.05f ? Mathf.Lerp(0.7f, 1f, Mathf.Clamp01(Time.timeScale)) : 1f;
        AudioListener.volume = Audio.Master;
    }
}
