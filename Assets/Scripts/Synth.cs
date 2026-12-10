using System;
using UnityEngine;

/// <summary>
/// 効果音とBGMを、コードで波形から合成して AudioClip にする(音声ファイルは1つも要らない)。
/// 全て Audio.cs から名前で呼ばれる。同じ名前の音声ファイルを Assets/Resources/Sounds/ に置くと、そちらが優先される
/// (効果音: Sounds/<名前>、BGM: Sounds/Bgm_<名前>)。つまり、後から本物の音に差し替えられる。
/// 波形の作り方: 時間 t(秒)と進行度 p(0〜1)から、その瞬間の音の大きさ(-1〜1)を返す関数を渡して、1サンプルずつ計算する。
/// </summary>
public static class Synth
{
    const int SfxRate = 44100;      // 効果音のサンプリング周波数
    const int BgmRate = 22050;      // BGM(長いので軽くするため低め)

    /// <summary>用意している効果音の名前の一覧(起動時に先に作っておき、ゲーム中のカクつきを防ぐ)。</summary>
    public static readonly string[] SfxNames =
    {
        "shoot_pistol", "shoot_machinegun", "shoot_rifle", "shoot_shotgun", "swing",
        "hit", "impact", "enemy_die", "boss_die", "hurt",
        "jump", "djump", "dash", "land",
        "coin", "heart", "item", "buy", "error",
        "fight", "clear", "teleport", "portal", "spawn",
        "enemy_shoot", "charge", "bomb",
        "stage_clear", "gameover", "victory", "ui_move", "ui_ok",
    };

    public static readonly string[] BgmNames = { "title", "game", "boss" };

    // ------------------------------------------------------------------ 波形の部品
    static uint seed = 12345u;

    // ノイズ(-1〜1)。毎回同じ音になるよう、乱数は自前の簡単な計算で作る
    static float Noise()
    {
        seed = seed * 1664525u + 1013904223u;
        return ((seed >> 8) & 0xFFFF) / 32768f - 1f;
    }

    // 引数 cycles は「波が何周したか」(周波数 × 時間)。小数部が位相になる
    static float Sn(float cycles) => Mathf.Sin(cycles * 2f * Mathf.PI);                    // サイン波(丸い音)
    static float Sq(float cycles) => (cycles - Mathf.Floor(cycles)) < 0.5f ? 1f : -1f;     // 矩形波(ファミコンっぽい音)
    static float Saw(float cycles) => 2f * (cycles - Mathf.Floor(cycles)) - 1f;            // のこぎり波(ギラついた音)

    // 周波数が f0 から f1 へ dur 秒かけて直線的に変わるときの、時刻 t までの周回数(音程が滑る音に使う)
    static float Sweep(float f0, float f1, float dur, float t) => f0 * t + (f1 - f0) * t * t / (2f * dur);

    static float Dec(float p, float k) => Mathf.Pow(Mathf.Clamp01(1f - p), k);   // だんだん小さくなる(k が大きいほど急)
    static float Bell(float p) => Mathf.Sin(Mathf.Clamp01(p) * Mathf.PI);          // 小さい→大きい→小さい
    static float Hz(float semitonesFromA4) => 440f * Mathf.Pow(2f, semitonesFromA4 / 12f);   // 音程(A4=0、半音で数える)→周波数

    // 風を切る音(ノイズをローパスで丸める。c0→c1 でこもった音から明るい音へ)
    static Func<float, float, float> Whoosh(float c0, float c1, float gain)
    {
        float lp = 0f;
        return (t, p) =>
        {
            lp += (Noise() - lp) * Mathf.Lerp(c0, c1, p);
            return lp * gain * Bell(p) * 2.5f;
        };
    }

    // 音階を順に鳴らすジングル(取得音・ファンファーレ)。step 秒ごとに次の音へ。最後の音だけ長く伸ばす
    static Func<float, float, float> Jingle(float step, float[] freqs, float lastDecay)
    {
        return (t, p) =>
        {
            int i = Mathf.Min((int)(t / step), freqs.Length - 1);
            float lt = t - i * step;
            float env = i == freqs.Length - 1 ? Mathf.Exp(-lt * lastDecay) : Mathf.Exp(-lt * 7f);
            float f = freqs[i];
            return (Sq(f * t) * 0.16f + Sn(f * t) * 0.3f) * env;
        };
    }

    // 波形を計算して AudioClip にする
    static AudioClip Build(string name, float seconds, Func<float, float, float> f)
    {
        int n = (int)(seconds * SfxRate);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SfxRate;
            float v = f(t, t / seconds);
            // 最後の数ミリ秒は音量を0に絞って、プツッというノイズを防ぐ
            float tail = Mathf.Clamp01((n - i) / (SfxRate * 0.004f));
            data[i] = Mathf.Clamp(v, -1f, 1f) * tail;
        }
        var clip = AudioClip.Create(name, n, 1, SfxRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // ------------------------------------------------------------------ 効果音
    /// <summary>名前から効果音を合成して返す。知らない名前なら null。</summary>
    public static AudioClip Sfx(string name)
    {
        switch (name)
        {
            // ----- 武器 -----
            case "shoot_pistol":     // ピストル: 短く高めの「ピュン」
                return Build(name, 0.12f, (t, p) => Sq(Sweep(900, 250, 0.12f, t)) * 0.45f * Dec(p, 2f) + Noise() * 0.18f * Dec(p, 6f));
            case "shoot_machinegun": // マシンガン: もっと短く軽い連射音
                return Build(name, 0.07f, (t, p) => Sq(Sweep(1200, 500, 0.07f, t)) * 0.3f * Dec(p, 2f) + Noise() * 0.14f * Dec(p, 5f));
            case "shoot_rifle":      // ライフル: 重い「ドン」
                return Build(name, 0.35f, (t, p) => Noise() * 0.5f * Dec(p, 4f) + Sn(Sweep(300, 60, 0.35f, t)) * 0.7f * Dec(p, 2f));
            case "shoot_shotgun":    // ショットガン: 長めの爆音
                return Build(name, 0.4f, (t, p) => Noise() * 0.75f * Dec(p, 3f) + Sn(Sweep(200, 50, 0.4f, t)) * 0.6f * Dec(p, 2f));
            case "swing":            // 剣: 風を切る音
                return Build(name, 0.22f, Whoosh(0.05f, 0.5f, 1f));

            // ----- 戦闘 -----
            case "hit":              // 敵に命中
                return Build(name, 0.07f, (t, p) => Noise() * 0.5f * Dec(p, 5f) + Sq(Sweep(500, 200, 0.07f, t)) * 0.2f * Dec(p, 3f));
            case "impact":           // 弾が壁などに当たる小さな音
                return Build(name, 0.05f, (t, p) => Noise() * 0.4f * Dec(p, 6f));
            case "enemy_die":        // 敵の撃破
                return Build(name, 0.35f, (t, p) => Noise() * 0.5f * Dec(p, 3f) + Sn(Sweep(400, 60, 0.35f, t)) * 0.6f * Dec(p, 1.5f));
            case "boss_die":         // ボスの撃破: 長く重い大爆発
                return Build(name, 1.4f, (t, p) => Noise() * 0.7f * Dec(p, 1.5f) + Sn(Sweep(120, 25, 1.4f, t)) * 0.9f * Dec(p, 1f)
                                                 + Saw(Sweep(300, 40, 1.4f, t)) * 0.3f * Dec(p, 2f));
            case "hurt":             // プレイヤーの被弾: 下がっていくギラついた音
                return Build(name, 0.4f, (t, p) => Saw(Sweep(500, 120, 0.4f, t)) * 0.45f * Dec(p, 1.2f) + Noise() * 0.2f * Dec(p, 4f));
            case "enemy_shoot":      // 敵の発射
                return Build(name, 0.12f, (t, p) => Sq(Sweep(600, 300, 0.12f, t)) * 0.25f * Dec(p, 2f));
            case "charge":           // チャージャーの突進の予備動作: 上がっていく音
                return Build(name, 0.6f, (t, p) => Saw(Sweep(150, 600, 0.6f, t)) * 0.22f * p);
            case "bomb":             // ボマーの爆弾投下: ヒューッと落ちる音
                return Build(name, 0.5f, (t, p) => Sn(Sweep(1500, 400, 0.5f, t)) * 0.22f * Dec(p, 1f));
            case "spawn":            // 敵の出現
                return Build(name, 0.25f, (t, p) => Sn(Sweep(200, 800, 0.25f, t)) * 0.22f * Bell(p));

            // ----- 移動 -----
            case "jump":
                return Build(name, 0.15f, (t, p) => Sn(Sweep(300, 700, 0.15f, t)) * 0.4f * Dec(p, 1.5f));
            case "djump":            // 空中ジャンプ: 高めで軽い
                return Build(name, 0.18f, (t, p) => Sq(Sweep(500, 1100, 0.18f, t)) * 0.22f * Dec(p, 1.5f));
            case "dash":
                return Build(name, 0.25f, Whoosh(0.08f, 0.7f, 1.2f));
            case "land":             // 着地のドスッ
                return Build(name, 0.12f, (t, p) => Sn(Sweep(120, 50, 0.12f, t)) * 0.7f * Dec(p, 2f) + Noise() * 0.2f * Dec(p, 6f));

            // ----- 取得・ショップ -----
            case "coin":             // クリスタル: 二音の「ピロン」
                return Build(name, 0.2f, (t, p) =>
                {
                    float f = t < 0.07f ? 1318f : 1760f;
                    return Sq(f * t) * 0.1f * Dec(p, 2f) + Sn(f * t) * 0.25f * Dec(p, 2f);
                });
            case "heart":            // 回復: 明るい4音
                return Build(name, 0.45f, Jingle(0.08f, new[] { Hz(3), Hz(7), Hz(10), Hz(15) }, 5f));
            case "item":             // アイテム・武器の取得: 上がっていく5音
                return Build(name, 0.8f, Jingle(0.08f, new[] { Hz(3), Hz(7), Hz(10), Hz(15), Hz(19) }, 3f));
            case "buy":              // 購入: レジの「チーン」
                return Build(name, 0.4f, (t, p) =>
                {
                    float f = t < 0.09f ? 1568f : 2093f;
                    return Sn(f * t) * 0.35f * Dec(p, 2f) + Sn(f * 2.01f * t) * 0.12f * Dec(p, 3f);
                });
            case "error":            // 買えない・使えない: 低いブザー
                return Build(name, 0.25f, (t, p) => Sq(110f * t) * 0.3f * (0.6f + 0.4f * Sq(18f * t)) * Dec(p, 1.2f));

            // ----- 部屋・ステージ -----
            case "fight":            // 戦闘開始: ドラムと、せり上がる音
                return Build(name, 0.6f, (t, p) => Sn(Sweep(150, 40, 0.3f, t)) * 0.7f * Dec(p, 3f) + Saw(Sweep(80, 300, 0.6f, t)) * 0.25f * Bell(p));
            case "clear":            // 部屋のクリア: ファンファーレ
                return Build(name, 0.9f, Jingle(0.1f, new[] { Hz(3), Hz(7), Hz(10), Hz(15), Hz(19) }, 2.5f));
            case "teleport":         // テレポート: きらめきながら駆け上がる
                return Build(name, 0.6f, (t, p) => (Sn(Sweep(300, 1800, 0.6f, t)) * 0.3f + Sn(Sweep(310, 1820, 0.6f, t)) * 0.25f) * Bell(p));
            case "portal":           // ポータル: うなりながら上がる
                {
                    var wind = Whoosh(0.03f, 0.3f, 0.6f);
                    return Build(name, 0.8f, (t, p) => Sn(Sweep(200, 900, 0.8f, t)) * 0.35f * Bell(p) + wind(t, p));
                }
            case "stage_clear":      // ステージクリアのジングル
                return Build(name, 1.2f, Jingle(0.12f, new[] { Hz(3), Hz(10), Hz(15), Hz(19), Hz(22) }, 2f));
            case "gameover":         // ゲームオーバー: 下がっていく4音
                {
                    var notes = new[] { Hz(-5), Hz(-7), Hz(-9), Hz(-14) };
                    return Build(name, 1.4f, (t, p) =>
                    {
                        int i = Mathf.Min((int)(t / 0.3f), 3);
                        float lt = t - i * 0.3f;
                        return Saw(notes[i] * t) * 0.3f * Mathf.Exp(-lt * (i == 3 ? 2f : 5f));
                    });
                }
            case "victory":          // ゲームクリア: 長いファンファーレ
                return Build(name, 1.8f, Jingle(0.14f, new[] { Hz(3), Hz(7), Hz(10), Hz(15), Hz(10), Hz(15), Hz(19), Hz(22) }, 1.6f));

            // ----- メニュー -----
            case "ui_move":
                return Build(name, 0.05f, (t, p) => Sq(900f * t) * 0.2f * Dec(p, 1f));
            case "ui_ok":
                return Build(name, 0.15f, (t, p) => Sq((t < 0.06f ? 900f : 1350f) * t) * 0.22f * Dec(p, 1.5f));
        }
        return null;
    }

    // ------------------------------------------------------------------ BGM
    /// <summary>
    /// 名前(title / game / boss)からループするBGMを合成して返す。
    /// 4小節(16拍)のコード進行に、アルペジオ(分散和音)、ベース、ドラムを重ねている。
    ///   title: ゆっくり。ドラムなしで、ふんわりしたパッド(和音の持続音)中心
    ///   game : 128BPM。アルペジオ + ベース + キック・スネア・ハイハット
    ///   boss : 150BPM。のこぎり波の鋭いアルペジオ、低い進行、キックが倍
    /// </summary>
    public static AudioClip Bgm(string kind)
    {
        float bpm; float[] roots; bool[] minor; int drums; bool pad, sawLead;
        switch (kind)
        {
            case "title":
                bpm = 84f; roots = new[] { 110f, 87.31f, 130.81f, 98f }; minor = new[] { true, false, false, false };
                drums = 0; pad = true; sawLead = false;
                break;
            case "boss":
                bpm = 150f; roots = new[] { 73.42f, 58.27f, 87.31f, 65.41f }; minor = new[] { true, false, false, false };
                drums = 2; pad = false; sawLead = true;
                break;
            default: // game
                bpm = 128f; roots = new[] { 110f, 87.31f, 130.81f, 98f }; minor = new[] { true, false, false, false };
                drums = 1; pad = false; sawLead = false;
                break;
        }

        const int beats = 16;                               // 4小節
        float spb = 60f / bpm;                              // 1拍の長さ(秒)
        int n = (int)(beats * spb * BgmRate);
        var data = new float[n];
        var arpPattern = new[] { 0, 2, 1, 3, 2, 3, 1, 2 }; // アルペジオで使う和音の何番目の音か
        var ratios = new float[4];
        float hatPrev = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)BgmRate;
            float beat = t / spb;
            int bar = ((int)(beat / 4f)) % 4;
            float root = roots[bar];
            ratios[0] = 1f; ratios[1] = minor[bar] ? 1.1892f : 1.2599f; ratios[2] = 1.4983f; ratios[3] = 2f;   // 和音: 根音・3度・5度・オクターブ
            float s = 0f;

            // パッド: 和音の音を長く伸ばす
            if (pad)
                for (int k = 0; k < 3; k++) s += Sn(root * 2f * ratios[k] * t) * 0.07f;

            // ベース: 8分音符で根音を刻む
            float e8 = beat * 2f;
            float lt8 = (e8 - Mathf.Floor(e8)) * spb * 0.5f;
            float bassVol = drums == 0 ? 0.08f : 0.2f;
            s += (Sq(root * t) * 0.6f + Sn(root * t) * 0.4f) * bassVol * Mathf.Exp(-lt8 * 8f);

            // アルペジオ: 16分音符で和音を順に鳴らす
            float e16 = beat * 4f;
            int idx16 = (int)e16;
            float lt16 = (e16 - idx16) * spb * 0.25f;
            float af = root * 4f * ratios[arpPattern[idx16 % 8]];
            float wave = sawLead ? Saw(af * t) : Sq(af * t);
            float arpVol = drums == 0 ? 0.07f : (sawLead ? 0.1f : 0.11f);
            s += wave * arpVol * Mathf.Exp(-lt16 * 10f);

            // ドラム
            if (drums >= 1)
            {
                float ltBeat = (beat - Mathf.Floor(beat)) * spb;
                s += Sn(Sweep(130f, 45f, 0.15f, ltBeat)) * Mathf.Exp(-ltBeat * 18f) * 0.45f;               // キック(毎拍)
                if (drums >= 2)
                {
                    float ltHalf = lt8;                                                                    // ボスは半拍にもキック
                    s += Sn(Sweep(130f, 45f, 0.15f, ltHalf)) * Mathf.Exp(-ltHalf * 18f) * 0.25f;
                }
                if (((int)beat) % 2 == 1)
                    s += Noise() * Mathf.Exp(-ltBeat * 20f) * 0.22f;                                       // スネア(2・4拍目)
                float nz = Noise();
                s += (nz - hatPrev) * Mathf.Exp(-lt8 * 60f) * 0.06f;                                       // ハイハット(8分。ノイズの高音だけ取り出す)
                hatPrev = nz;
            }

            data[i] = Mathf.Clamp(s, -1f, 1f) * 0.9f;
        }

        var clip = AudioClip.Create("Bgm_" + kind, n, 1, BgmRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
