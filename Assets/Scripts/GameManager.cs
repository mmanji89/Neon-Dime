using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>ゲームの状態。</summary>
public enum GameState { Playing, Dead, Won }

/// <summary>
/// シーン全体の管理役: カメラ追従、クロスヘア、HUD表示、リスタート。
/// 参照類はシーン上のインスペクターで設定する。
/// DefaultExecutionOrder(-100) で、他のスクリプトより先に Awake が走る。
/// </summary>
[DefaultExecutionOrder(-100)]
public class GameManager : MonoBehaviour
{
    /// <summary>どこからでも GameManager.I でアクセスできる。</summary>
    public static GameManager I { get; private set; }

    [Header("シーン内の参照")]
    public Player hero;             // プレイヤー
    public Camera cam;              // メインカメラ
    public Transform crosshair;     // マウス位置に出す照準マーク

    [Header("実行中に生成するプレハブ")]
    public Bullet bulletPrefab;
    public Particle particlePrefab;
    public Pickup coinPrefab;
    public Pickup heartPrefab;

    [Header("テストプレイ")]
    [Tooltip("テストプレイ用シーンで true。死んでもリザルトへ行かず(R でやり直し)、ステージ進行や記録に影響しない")]
    public bool testMode;

    public Player Hero => hero;
    public GameState State { get; private set; }
    public RoomController CurrentRoom { get; private set; }   // プレイヤーがいる部屋

    public bool MapOpen { get; private set; }   // Mキーで開く全体マップが開いているか(開いている間はゲーム停止)
    public bool Paused { get; private set; }    // Esc で開くポーズ画面が開いているか(開いている間はゲーム停止)

    float camFocusError = 999f;                 // カメラが、今いる部屋に合わせた目標位置まで、あと何ユニットか
    /// <summary>カメラが今いる部屋にほぼ追いついた(フォーカスされた)か。部屋に入ってカメラが動き終わったときに true になる。</summary>
    public bool CameraFocused => camFocusError < 0.35f;

    // ポーズ画面の項目: 0 再開 / 1 全体の音量 / 2 BGMの音量 / 3 効果音の音量 / 4 タイトルへ戻る
    const int PauseItems = 5;
    static readonly string[] PauseLabels = { "再開", "全体の音量", "BGMの音量", "効果音の音量", "タイトルへ戻る" };
    int pauseIndex;                 // 選んでいる項目
    bool confirmQuit;               // 「タイトルへ戻る」を1回押した状態(もう一度押すと戻る)

    /// <summary>このプレイで取得したアイテム(マップ画面で一覧表示する)。</summary>
    public readonly List<Upgrade> Collected = new List<Upgrade>();
    Pickup nearItem;                // E キーで取れる、一番近いアイテム(無ければ null)
    ShopCounter nearCounter;        // E キーで買える、一番近いショップの商品棚(無ければ null)

    // 全体マップ(Mキー)の部屋マスの大きさ。OnGUI の描画とクリック判定で共通に使う
    // (約1.5倍に拡大。16:9 の画面なら、マップの左右に約420ピクセルの余白が残る)
    const float BigCw = 170, BigCh = 100, BigGapX = 56, BigGapY = 20;

    RoomController startRoom;       // スタート部屋(テレポート先)
    RoomController[] rooms;         // 全部屋
    int cols, rows;                 // 部屋グリッドの大きさ(マップ描画用)
    float shake;                    // 画面揺れの強さ
    float toastUntil, startTime;    // 通知メッセージの表示期限 / 開始時刻
    float endAt;                    // この時刻にリザルト画面へ移る(終了後に設定)
    bool fading;                    // ステージ移動の暗転中か
    float fadeStart;                // 暗転を始めた時刻(Time.unscaledTime)
    string toast = "";              // 画面上部に出す通知メッセージ
    GUIStyle label, big, small, hud;   // HUDの文字スタイル(hud: 装備中の武器の一覧用。色タグが使える)
    GUIStyle popStyle, toastStyle, menuStyle;   // ダメージ数字 / 通知メッセージ / ポーズ画面の項目の文字スタイル

    // ---------------- 演出(エフェクト)の状態 ----------------
    float hitStopUntil;             // この時刻(実時間)まで、ほぼ時間を止める(ヒットストップ)
    float slowUntil, slowScale = 1f;// この時刻(実時間)まで、時間をゆっくりにする(スローモーション)
    float flashAlpha; Color flashColor = Color.white;   // 画面全体のフラッシュの強さ(だんだん消える)と色
    float zoomKick;                 // カメラが寄っている量(だんだん戻る)
    float chromaKick;               // 色収差の強さ(だんだん戻る)
    float toastStart;               // 通知メッセージが出た時刻(出た瞬間に大きく弾ませる)
    Bloom bloom; float baseBloom = 2.2f;                // ポストエフェクト(ブルーム: 明るい所が光る)
    ChromaticAberration chroma;                         // ポストエフェクト(色収差: 色がずれる)

    // ダメージの数字(敵に与えた数・自分が受けた数)。位置からゆっくり昇って消える
    struct Popup { public Vector2 pos; public string text; public Color color; public float size; public float t0; }
    readonly List<Popup> popups = new List<Popup>();

    void Awake()
    {
        I = this;
        if (cam == null) cam = Camera.main;
        Cursor.visible = false;     // 通常のカーソルを隠す(代わりにクロスヘアを使う)
        State = GameState.Playing;
        startTime = Time.time;
        // テストプレイは毎回まっさらな状態で始める。通常のプレイは、タイトルを通らずに Game シーンを直接開いた場合だけここで始める
        if (testMode || !RunData.Active) RunData.NewRun();
        Collected.AddRange(RunData.SavedUpgrades);   // 前のステージまでに取得したアイテム(マップの一覧用)を引き継ぐ
        Toast($"STAGE {RunData.Stage} / {RunData.MaxStage}", 3f);
        Audio.Bgm("game");          // ステージのBGM(ボス戦では RoomController が "boss" に切り替える)

        // シーン内の全部屋を集め、左から右の順に並べる(ミニマップ用)
        Time.timeScale = 1f;        // マップで停止したまま戻ってきた場合の保険

        // シーン内の全部屋を集め、グリッドの大きさを求める
        rooms = FindObjectsByType<RoomController>(FindObjectsSortMode.None);
        foreach (var r in rooms)
        {
            cols = Mathf.Max(cols, r.gridPos.x + 1);
            rows = Mathf.Max(rows, r.gridPos.y + 1);
        }

        // LevelGenerator が決めたスタート部屋にカメラを合わせ、訪問済みにする
        var gen = FindFirstObjectByType<LevelGenerator>();
        if (gen != null && gen.StartRoom != null)
        {
            startRoom = gen.StartRoom;
            CurrentRoom = startRoom;
            CurrentRoom.Visited = true;
            Vector3 sp = CurrentRoom.transform.position;
            cam.transform.position = new Vector3(sp.x, sp.y, -10f);
        }

        // プレイヤーの被弾・死亡イベントを購読
        // (Player.Awake より先に動くので、Health は GetComponent で直接取る)
        var hp = hero.GetComponent<Health>();
        hp.Damaged += _ => Shake(0.35f);
        hp.Died += OnHeroDied;

        // 全てのダメージを受け取って、ダメージの数字や被弾の演出を出す
        Health.AnyDamaged += OnAnyDamaged;

        // ポストエフェクトを演出用に調整(ブルームを強め、色収差を足す)。プロファイルのコピーを使うので、元のアセットは変わらない
        var vol = FindFirstObjectByType<Volume>();
        if (vol != null)
        {
            var profile = vol.profile;
            if (profile.TryGet(out bloom)) bloom.intensity.Override(baseBloom);
            if (!profile.TryGet(out chroma)) chroma = profile.Add<ChromaticAberration>(true);
            chroma.intensity.Override(0f);
        }
    }

    void OnDestroy()
    {
        Health.AnyDamaged -= OnAnyDamaged;
        Cursor.visible = true;
        Time.timeScale = 1f;        // シーンを離れるときは必ず時間を戻す
    }

    // ==================================================================
    // 演出(エフェクト)。他のスクリプトから GameManager.I.Flash(...) のように呼ぶ
    // ==================================================================

    /// <summary>ヒットストップ: 指定した秒数(実時間)、ほぼ時間を止める。倒した・攻撃を受けた瞬間の手応えを出す。</summary>
    public void HitStop(float seconds) => hitStopUntil = Mathf.Max(hitStopUntil, Time.unscaledTime + seconds);

    /// <summary>スローモーション: seconds 秒(実時間)のあいだ、時間の流れを scale 倍にする。</summary>
    public void SlowMo(float seconds, float scale)
    {
        slowUntil = Time.unscaledTime + seconds;
        slowScale = scale;
    }

    /// <summary>画面全体を指定の色でぱっと光らせる(strength: 0〜1、だんだん消える)。</summary>
    public void Flash(Color color, float strength)
    {
        if (strength < flashAlpha) return;      // 強い光の最中は、弱い光で上書きしない
        flashColor = color;
        flashAlpha = Mathf.Clamp01(strength);
    }

    /// <summary>カメラをぐっと寄せる(amount: 寄る大きさ。すぐ元に戻る)。</summary>
    public void Punch(float amount) => zoomKick = Mathf.Max(zoomKick, amount);

    /// <summary>色収差(色がずれて見える効果)を強める。すぐ元に戻る。</summary>
    public void Chroma(float amount) => chromaKick = Mathf.Max(chromaKick, amount);

    // 時間の流れを決める。マップ中は完全停止、ヒットストップ中はほぼ停止、スロー中は指定の倍率
    void ApplyTimeScale()
    {
        float scale = 1f;
        if (MapOpen || Paused) scale = 0f;
        else if (Time.unscaledTime < hitStopUntil) scale = 0.03f;
        else if (Time.unscaledTime < slowUntil) scale = slowScale;
        Time.timeScale = scale;
    }

    // ダメージの数字を出す
    void PopText(Vector2 pos, string text, Color color, float size)
    {
        if (popups.Count > 40) popups.RemoveAt(0);
        popups.Add(new Popup { pos = pos + new Vector2(UnityEngine.Random.Range(-0.4f, 0.4f), 0f), text = text, color = color, size = size, t0 = Time.unscaledTime });
    }

    // どの体力にダメージが入っても呼ばれる: 数字を出し、プレイヤーが受けた時は大きな演出を出す
    void OnAnyDamaged(Health h, float dmg)
    {
        if (h == null) return;
        Vector2 pos = (Vector2)h.transform.position + Vector2.up * 0.9f;
        string text = dmg.ToString("0.#");

        if (h.isPlayer)
        {
            PopText(pos, "-" + text, Neon.Red, 44f);
            Audio.Sfx("hurt", 1f);
            Flash(Neon.Red, 0.4f);          // 画面が赤く光る
            HitStop(0.09f);                 // 一瞬止まる
            Punch(0.3f);                    // カメラが寄る
            Chroma(0.7f);                   // 色がずれる
            Particle.Burst(h.transform.position, Neon.Red, 16, 8f, 0.22f);
            RingFx.Spawn(h.transform.position, Neon.Red, 2.5f, 0.3f, 0.25f);
        }
        else
        {
            // 大きなダメージは黄色く大きく出す
            bool heavy = dmg >= 3f;
            Audio.Sfx("hit", heavy ? 0.9f : 0.5f, heavy ? 0.8f : 1f);   // 大きなダメージは低く重い音
            PopText(pos, text, heavy ? Neon.Yellow : Color.white, heavy ? 42f : 28f);
        }
    }

    // 全体マップ上で、マウスが重なっているテレポート先の部屋(無ければ null)。OnGUI と同じ座標系で判定する。
    // テレポート先になるのは、行ったことがあって、スタートかテレポーターのある部屋
    RoomController HoveredTarget()
    {
        if (Mouse.current == null) return null;
        float s = Screen.height / 1080f;
        float sw = Screen.width / s;
        Vector2 size = MapSize(BigCw, BigCh, BigGapX, BigGapY);
        var origin = new Vector2((sw - size.x) / 2f, (1080 - size.y) / 2f);

        Vector2 mp = Mouse.current.position.ReadValue();
        var gui = new Vector2(mp.x / s, (Screen.height - mp.y) / s);   // OnGUI は左上原点なので縦を反転
        foreach (var r in rooms)
        {
            if (!r.Visited || !r.IsTeleportTarget) continue;
            Vector2 p = MapPos(r.gridPos, origin, BigCw, BigCh, BigGapX, BigGapY);
            if (new Rect(p.x, p.y, BigCw, BigCh).Contains(gui)) return r;
        }
        return null;
    }

    // 指定した部屋へテレポートする。戦闘中(ドアが閉まっている間)は使えない
    void TeleportTo(RoomController room)
    {
        if (room == null) return;
        if (room == CurrentRoom) { Toast("今いる部屋です"); return; }
        if (CurrentRoom != null && CurrentRoom.InCombat)
        {
            Toast("戦闘中はテレポートできません");
            return;
        }

        SetMap(false);   // 時間を動かしてからテレポート(演出が止まらないように)
        Audio.Sfx("teleport", 0.9f);
        Particle.Burst(hero.transform.position, Neon.Cyan, 40, 10f, 0.25f);   // 出発地点の演出
        RingFx.Spawn(hero.transform.position, Neon.Cyan, 4f, 0.5f, 0.35f);
        Flash(Neon.Cyan, 0.7f);                                               // 画面がシアンに光る
        Chroma(1f);                                                           // 色がずれる

        Vector3 pos = room.ArrivalPos;
        hero.transform.position = pos;
        hero.Body.position = pos;
        hero.Body.linearVelocity = Vector2.zero;
        hero.GetComponent<Health>().Invuln(1f);   // 着地直後の事故を防ぐため少しだけ無敵

        CurrentRoom = room;
        cam.transform.position = new Vector3(room.transform.position.x, room.transform.position.y, -10f);
        Particle.Burst(pos, Neon.Cyan, 40, 10f, 0.25f);                       // 到着地点の演出
        RingFx.Spawn(pos, Neon.Cyan, 5f, 0.6f, 0.4f);
        RingFx.Spawn(pos, Color.white, 3f, 0.4f, 0.2f);
        Punch(0.6f);
        Toast(room == startRoom ? "スタートへテレポート" : "テレポート");
    }

    // ==================================================================
    // ポーズ画面(Esc)。項目: 再開 / 音量 x3 / タイトルへ戻る
    // 操作: W S ↑ ↓ で選ぶ、A D ← → で音量を変える、Enter / Space で決定、Esc で再開。マウスも使える
    // ==================================================================

    // ポーズ画面を開く / 閉じる。開いている間は時間が止まり、本物のマウスカーソルを出す
    void SetPaused(bool pause)
    {
        if (Paused == pause) return;
        Paused = pause;
        pauseIndex = 0;
        confirmQuit = false;
        UpdateCursor();
        Audio.Sfx("ui_move", 0.6f);
        ApplyTimeScale();
        if (!pause) hero.BlockFire(0.15f);   // 再開のクリックで弾が出ないようにする
    }

    // マップやポーズ画面のような操作画面の間は、本物のマウスカーソルを出して、ゲーム中の照準マークは隠す。
    // (照準マークは画面の奥にあり、画面いっぱいのマップやポーズの背景に隠れて見えなくなるため)
    void UpdateCursor()
    {
        bool ui = MapOpen || Paused;
        Cursor.visible = ui;
        if (crosshair != null) crosshair.gameObject.SetActive(!ui);
    }

    // ウィンドウから離れたら、自動でポーズする(戦闘中に気づかないうちに倒されないように)
    void OnApplicationFocus(bool focused)
    {
        if (!focused && State == GameState.Playing && !Paused && !MapOpen && !fading) SetPaused(true);
    }

    // 項目の行の位置(OnGUI の描画とマウスの当たり判定で共通に使う)。sw: スケール後の画面幅
    static Rect PauseRow(int i, float sw) => new Rect(sw / 2f - 350f, 360f + i * 78f, 700f, 64f);
    static Rect PauseBar(int i, float sw) { var r = PauseRow(i, sw); return new Rect(r.x + 380f, r.y + 22f, 240f, 20f); }

    // マウスの位置を、OnGUI と同じ座標(高さ1080、左上原点)で返す
    static Vector2 MouseGui()
    {
        float s = Screen.height / 1080f;
        Vector2 mp = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
        return new Vector2(mp.x / s, (Screen.height - mp.y) / s);
    }

    float GetVolume(int row) => row == 1 ? Audio.Master : row == 2 ? Audio.BgmVolume : Audio.SfxVolume;

    // 音量を 0.05 刻みで変える。変えたことが分かるよう、効果音も鳴らす
    void SetVolume(int row, float v)
    {
        v = Mathf.Round(Mathf.Clamp01(v) * 20f) / 20f;
        if (row == 1) Audio.Master = v;
        else if (row == 2) Audio.BgmVolume = v;
        else Audio.SfxVolume = v;
        Audio.Sfx("ui_move", 0.8f);
    }

    void UpdatePause()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb == null) return;

        // Esc でゲームに戻る
        if (kb.escapeKey.wasPressedThisFrame) { SetPaused(false); return; }

        float sw = Screen.width / (Screen.height / 1080f);
        Vector2 m = MouseGui();
        bool click = mouse != null && mouse.leftButton.wasPressedThisFrame;

        // マウス: 動かしたときだけ、重なった行を選択する(キーボードで選んだ項目を勝手に戻さないため)
        int hovered = -1;
        for (int i = 0; i < PauseItems; i++)
            if (PauseRow(i, sw).Contains(m)) hovered = i;
        if (hovered >= 0 && mouse != null && mouse.delta.ReadValue().sqrMagnitude > 0.01f && hovered != pauseIndex)
        {
            pauseIndex = hovered;
            confirmQuit = false;
            Audio.Sfx("ui_move", 0.4f);
        }

        // キーボード: 上下で選ぶ
        int move = (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame ? 1 : 0)
                 - (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame ? 1 : 0);
        if (move != 0)
        {
            pauseIndex = (pauseIndex + move + PauseItems) % PauseItems;
            confirmQuit = false;
            Audio.Sfx("ui_move", 0.6f);
        }

        // 左右で音量を変える(音量の行を選んでいるとき)
        int adjust = (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame ? 1 : 0)
                   - (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame ? 1 : 0);
        if (adjust != 0 && pauseIndex >= 1 && pauseIndex <= 3)
            SetVolume(pauseIndex, GetVolume(pauseIndex) + adjust * 0.1f);

        // マウス: 音量バーをクリックすると、その位置の音量にする
        if (click)
            for (int i = 1; i <= 3; i++)
            {
                var bar = PauseBar(i, sw);
                var hit = new Rect(bar.x - 8f, bar.y - 12f, bar.width + 16f, bar.height + 24f);
                if (hit.Contains(m)) { pauseIndex = i; SetVolume(i, (m.x - bar.x) / bar.width); }
            }

        // 決定: Enter / Space、または選んでいる行をクリック
        bool select = kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame
                   || (click && hovered == pauseIndex && (hovered == 0 || hovered == 4));
        if (!select) return;

        if (pauseIndex == 0)
        {
            Audio.Sfx("ui_ok", 0.8f);
            SetPaused(false);
        }
        else if (pauseIndex == 4)
        {
            if (!confirmQuit)
            {
                confirmQuit = true;           // 1回目: 確認の表示に変わる
                Audio.Sfx("ui_move", 0.8f);
            }
            else
            {
                Audio.Sfx("ui_ok", 0.8f);
                Time.timeScale = 1f;
                SceneManager.LoadScene(SceneNames.Title);   // 2回目: タイトルへ戻る(このプレイは途中で終わる)
            }
        }
    }

    // マップの開閉。開いている間は時間を止める
    void SetMap(bool open)
    {
        if (MapOpen != open) Audio.Sfx("ui_move", 0.6f);
        MapOpen = open;
        UpdateCursor();
        Time.timeScale = open ? 0f : 1f;
    }

    // プレイヤー死亡: 爆発演出を出して非表示にし、リザルトへ向かう
    void OnHeroDied()
    {
        Particle.Burst(hero.transform.position, Neon.Cyan, 40, 9f, 0.3f);
        Shake(0.8f);
        hero.gameObject.SetActive(false);
        Audio.Bgm("none");              // BGMを止めて、ゲームオーバーのジングルを鳴らす
        Audio.Sfx("gameover", 1f);

        if (testMode)
        {
            // テストプレイ: 記録は残さず、R でやり直し(Update で処理)
            State = GameState.Dead;
            Toast("やられた!  R: リセット   Esc: タイトル", 999f);
            return;
        }
        FinishRun(false);
    }

    /// <summary>
    /// ボスを倒したあとのポータルに到達した。
    /// 最終ステージ(3体目のボス)ならクリア。そうでなければ暗転して次のステージへ進む。
    /// </summary>
    public void ReachExit()
    {
        if (State != GameState.Playing || fading) return;

        if (RunData.Stage >= RunData.MaxStage)
        {
            Audio.Bgm("none");
            Audio.Sfx("victory", 1f);                // ゲームクリアのファンファーレ
            FinishRun(true);                         // 3体のボスを倒した: ゲームクリア
            return;
        }
        Audio.Sfx("portal", 1f);                     // 次のステージへ

        // 次のステージへ: 成績を足し、プレイヤーの状態を保存して、暗転(0.5秒)のあとに Game シーンを読み直す
        CountRooms(out int cleared, out int total);
        RunData.AddStageStats(cleared, total, Time.time - startTime);
        RunData.SavePlayer(hero, Collected);
        RunData.Stage++;
        Flash(Color.white, 0.9f);       // ポータルに入る瞬間、画面が白く光る
        Chroma(1f);
        RingFx.Spawn(hero.transform.position, Neon.Purple, 8f, 0.7f, 0.5f);
        fading = true;
        fadeStart = Time.unscaledTime;
        Toast($"STAGE {RunData.Stage - 1} CLEAR!", 2f);
    }

    // 戦闘部屋(Combat / Boss)のクリア数と総数を数える
    void CountRooms(out int cleared, out int total)
    {
        cleared = 0; total = 0;
        foreach (var r in rooms)
        {
            if (r.type != RoomType.Combat && r.type != RoomType.Boss) continue;
            total++;
            if (r.Cleared) cleared++;
        }
    }

    // プレイ終了処理: 結果を RunData に書き込み、数秒後にリザルト画面へ移る
    void FinishRun(bool won)
    {
        State = won ? GameState.Won : GameState.Dead;

        // このステージの成績を足して、プレイ全体の合計にする
        CountRooms(out int cleared, out int total);
        RunData.AddStageStats(cleared, total, Time.time - startTime);

        RunData.Won = won;
        RunData.Coins = hero.coins;
        RunData.Commit();           // ベスト記録を保存
        RunData.Active = false;     // プレイ終了(次は Title / Result の NewRun() で始まる)

        endAt = Time.time + 3f;     // 3秒後(または Enter)にリザルトへ
    }

    /// <summary>画面上部に短いメッセージを表示する。</summary>
    public void Toast(string text, float seconds = 2.5f)
    {
        toast = text;
        toastUntil = Time.time + seconds;
        toastStart = Time.unscaledTime;    // 出た瞬間に大きく弾ませるための基準
    }

    /// <summary>画面を揺らす(値が大きいほど強い)。</summary>
    public void Shake(float amount) => shake = Mathf.Max(shake, amount);

    void Update()
    {
        // 演出の状態を実時間で減衰させ、時間の流れ(ヒットストップ・スロー・マップ停止)を反映する
        float dt = Time.unscaledDeltaTime;
        flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, dt * 2.2f);
        zoomKick = Mathf.MoveTowards(zoomKick, 0f, dt * 3f);
        chromaKick = Mathf.MoveTowards(chromaKick, 0f, dt * 2.5f);
        ApplyTimeScale();

        // ステージ移動: 暗転が終わったら Game シーンを読み直す(部屋の配置はまた新しくランダムに決まる)
        if (fading)
        {
            if (Time.unscaledTime - fadeStart >= 0.5f) SceneManager.LoadScene(SceneNames.Game);
            return;
        }

        // クロスヘアをマウス位置に移動
        var mouse = Mouse.current;
        if (mouse != null && crosshair != null)
        {
            Vector2 mp = mouse.position.ReadValue();
            crosshair.position = cam.ScreenToWorldPoint(new Vector3(mp.x, mp.y, 10f));
        }

        // ポーズ中は、ポーズ画面の操作だけを受け付ける(ゲームの処理は進めない)
        if (Paused)
        {
            UpdatePause();
            return;
        }

        if (State == GameState.Playing)
        {
            // プレイヤーがどの部屋にいるか判定し、その部屋の戦闘処理を進める
            Vector2 hp = hero.transform.position;
            foreach (var r in rooms)
                if (r.Contains(hp)) { CurrentRoom = r; break; }
            if (CurrentRoom != null)
            {
                CurrentRoom.Visited = true;   // 入った部屋はマップに表示される
                CurrentRoom.Tick(hero);
            }
        }
        else if (testMode)
        {
            // テストプレイ: 死んだらリザルトへは行かず、R でシーンをやり直す / Esc でタイトルへ
            var tk = Keyboard.current;
            if (tk != null && tk.rKey.wasPressedThisFrame) SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            if (tk != null && tk.escapeKey.wasPressedThisFrame) SceneManager.LoadScene(SceneNames.Title);
        }
        else if (Time.time >= endAt || (Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame))
        {
            // 死亡・クリア後、数秒経つか Enter でリザルト画面へ
            SceneManager.LoadScene(SceneNames.Result);
        }

        var kb = Keyboard.current;
        if (State == GameState.Playing && kb != null)
        {
            // M キーでマップの開閉(開いている間は Time.timeScale = 0 でゲーム停止)
            if (kb.mKey.wasPressedThisFrame) SetMap(!MapOpen);

            // 近くのアイテムを探し、E キーで取得する(宝部屋のアイテムは触れただけでは取れない)
            nearItem = null;
            if (!MapOpen)
            {
                float best = 2f;   // この距離以内にあるものだけ対象
                foreach (var p in Pickup.All)
                {
                    // 対象: 宝部屋のアイテム と 落ちている武器
                    bool takable = (p.kind == PickupKind.Item && p.Upgrade != null) || p.kind == PickupKind.Weapon;
                    if (!takable) continue;
                    float d = Vector2.Distance(p.transform.position, hero.transform.position);
                    if (d < best) { best = d; nearItem = p; }
                }
                if (nearItem != null && kb.eKey.wasPressedThisFrame) nearItem.Take(hero);
            }

            // ショップの商品棚も同様に、近くにあれば E キーで購入する
            nearCounter = null;
            if (!MapOpen)
            {
                float best = 2f;
                foreach (var c in ShopCounter.All)
                {
                    float d = Vector2.Distance(c.transform.position, hero.transform.position);
                    if (d < best) { best = d; nearCounter = c; }
                }
                if (nearCounter != null && kb.eKey.wasPressedThisFrame) nearCounter.TryBuy(hero);
            }

            // マップを開いている間: T キーでスタート部屋へ。光っている部屋(スタートか、クリアしてテレポーターが出た部屋)をクリックでその部屋へテレポート
            if (MapOpen)
            {
                if (startRoom != null && kb.tKey.wasPressedThisFrame) TeleportTo(startRoom);
                else if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) TeleportTo(HoveredTarget());
            }

            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (MapOpen) SetMap(false);                      // マップを開いていれば閉じるだけ
                else SetPaused(true);                            // そうでなければポーズ画面を開く
            }
        }
    }

    void LateUpdate()
    {
        // 画面の縦横比に関わらず、部屋の横幅が収まるようカメラの大きさを調整
        // (zoomKick ぶん小さくすると、カメラが寄って見える)
        cam.orthographicSize = Mathf.Max(9.5f, 16.5f / cam.aspect) - zoomKick;

        // ポストエフェクト: フラッシュの強さに合わせてブルームを強め、色収差を反映する
        if (bloom != null) bloom.intensity.Override(baseBloom + flashAlpha * 4f);
        if (chroma != null) chroma.intensity.Override(Mathf.Clamp01(chromaKick));

        // カメラの目標位置: 現在の部屋の中心を基準に、プレイヤー方向へ少しだけ寄せる
        Vector3 target = cam.transform.position;
        if (CurrentRoom != null)
        {
            Vector2 c = CurrentRoom.Center, p = hero.transform.position;
            target = new Vector3(c.x + (p.x - c.x) * 0.06f, c.y + (p.y - c.y) * 0.04f, -10f);
        }
        // なめらかに移動 + 画面揺れを加算
        Vector3 pos = Vector3.Lerp(cam.transform.position, target, 1f - Mathf.Exp(-7f * Time.deltaTime));
        camFocusError = ((Vector2)pos - (Vector2)target).magnitude;   // 目標の位置まであと何ユニットか(画面揺れを足す前)
        pos += (Vector3)(UnityEngine.Random.insideUnitCircle * shake);
        pos.z = -10f;
        cam.transform.position = pos;
        shake = Mathf.MoveTowards(shake, 0f, Time.deltaTime * 1.5f);   // 揺れを徐々に弱める
    }

    // ==================================================================
    // HUD(OnGUI で描画。座標は 1080p 基準で、画面サイズに合わせて拡大縮小される)
    // ==================================================================

    // 文字スタイルの初期化(GUI.skin は OnGUI 内でしか使えない)
    void MakeStyles()
    {
        label = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold };
        label.normal.textColor = Color.white;
        big = new GUIStyle(label) { fontSize = 96, alignment = TextAnchor.UpperCenter };
        small = new GUIStyle(label) { fontSize = 24, alignment = TextAnchor.UpperCenter };
        hud = new GUIStyle(label) { fontSize = 24, alignment = TextAnchor.UpperLeft, richText = true };
        popStyle = new GUIStyle(label) { fontSize = 30, alignment = TextAnchor.MiddleCenter };
        toastStyle = new GUIStyle(label) { fontSize = 40, alignment = TextAnchor.UpperCenter };
        menuStyle = new GUIStyle(label) { fontSize = 34, alignment = TextAnchor.MiddleLeft };
    }

    // 影付きの文字を描く(明るい背景でも読めるよう、黒い影を右下に重ねる)
    static void LabelShadow(Rect r, string text, GUIStyle style, Color color, float shadow = 3f)
    {
        var old = style.normal.textColor;
        style.normal.textColor = new Color(0f, 0f, 0f, color.a * 0.8f);
        GUI.Label(new Rect(r.x + shadow, r.y + shadow, r.width, r.height), text, style);
        style.normal.textColor = color;
        GUI.Label(r, text, style);
        style.normal.textColor = old;
    }

    // 単色の四角を描くヘルパー
    static void Box(Rect r, Color c)
    {
        var old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = old;
    }

    // マップ描画の座標計算に使う「半段」: 部屋は列ごとに縦に半段ずらして並ぶので、
    // 部屋の縦位置は半段単位(半段番号 = 2*行 + (列が奇数なら1))で表す。
    float HalfStep(float ch, float gapY) => (ch + gapY) / 2f;
    int HalfIndex(Vector2Int p) => 2 * p.y + (p.x & 1);

    // 部屋の左上のマップ座標
    Vector2 MapPos(Vector2Int p, Vector2 origin, float cw, float ch, float gapX, float gapY)
    {
        int maxHalf = 2 * (rows - 1) + 1;
        return new Vector2(origin.x + p.x * (cw + gapX),
                           origin.y + (maxHalf - HalfIndex(p)) * HalfStep(ch, gapY));   // 画面は下向きなので上下を反転
    }

    // マップに重ねるテレポートのアイコン(Resources/Icons/Icon_Teleport。IconSprites が作る)
    Sprite teleportIcon;
    Sprite TeleportIconSprite
    {
        get
        {
            if (teleportIcon == null) teleportIcon = Resources.Load<Sprite>("Icons/Icon_Teleport");
            return teleportIcon;
        }
    }

    // マップ全体の大きさ
    Vector2 MapSize(float cw, float ch, float gapX, float gapY)
    {
        int maxHalf = 2 * (rows - 1) + 1;
        return new Vector2(cols * cw + (cols - 1) * gapX, maxHalf * HalfStep(ch, gapY) + ch);
    }

    /// <summary>
    /// 訪問済みの部屋だけをマップとして描く。
    /// origin: 左上の座標 / cw,ch: 部屋マスの大きさ / gapX,gapY: マス間の隙間。
    /// 色は部屋の種類、暗いのは未クリア、点滅する白い四角が現在地。
    /// 通路は、繋がっている出入口から隣の部屋へ向けて描く(未訪問の先の部屋自体は描かない)。
    /// </summary>
    void DrawMap(Vector2 origin, float cw, float ch, float gapX, float gapY)
    {
        float t = Mathf.Min(cw, ch) * 0.12f;                    // 通路の太さ
        Color link = new Color(0.8f, 0.8f, 0.95f, 0.85f);

        foreach (var r in rooms)
        {
            if (!r.Visited) continue;

            Vector2 p = MapPos(r.gridPos, origin, cw, ch, gapX, gapY);

            Color c = r.type == RoomType.Boss ? Neon.Red : r.type == RoomType.Treasure ? Neon.Yellow
                    : r.type == RoomType.Shop ? Neon.Orange
                    : r.type == RoomType.Start ? Neon.Green : Neon.Purple;
            if (!r.Cleared) c = Neon.Dim(c, 0.5f);
            Box(new Rect(p.x, p.y, cw, ch), c);

            // 繋がっている四隅の出入口ごとに、隣の部屋の同じ出入口まで線を引く
            for (int i = 0; i < 4; i++)
            {
                if (!r.open[i]) continue;
                var k = (Corner)i;
                bool right = k == Corner.UpRight || k == Corner.DownRight;
                bool up = k == Corner.UpRight || k == Corner.UpLeft;

                Vector2Int np = RoomController.Neighbor(r.gridPos, k);
                Vector2 q = MapPos(np, origin, cw, ch, gapX, gapY);

                // 自分側の出入口(上側は部屋の上寄り、下側は下寄り)と、隣の部屋側の出入口(上下が逆)
                float y1 = p.y + ch * (up ? 0.25f : 0.75f);
                float y2 = q.y + ch * (up ? 0.75f : 0.25f);
                float x1 = right ? p.x + cw : p.x;
                float x2 = right ? q.x : q.x + cw;
                float mid = right ? p.x + cw + gapX / 2f : p.x - gapX / 2f;

                // 横 → 縦 → 横 の3本の線
                Box(new Rect(Mathf.Min(x1, mid), y1 - t / 2f, Mathf.Abs(mid - x1), t), link);
                Box(new Rect(mid - t / 2f, Mathf.Min(y1, y2) - t / 2f, t, Mathf.Abs(y2 - y1) + t), link);
                Box(new Rect(Mathf.Min(mid, x2), y2 - t / 2f, Mathf.Abs(x2 - mid), t), link);
            }

            // テレポートできる部屋(スタート、テレポーターのある部屋)には、右側にテレポートのアイコンを重ねる(ゆっくり明滅)
            if (r.IsTeleportTarget)
            {
                float isz = Mathf.Min(ch * 0.7f, cw * 0.28f);
                var irect = new Rect(p.x + cw - isz - cw * 0.05f, p.y + (ch - isz) / 2f, isz, isz);
                var icon = TeleportIconSprite;
                if (icon != null)
                {
                    var prevColor = GUI.color;
                    GUI.color = new Color(1f, 1f, 1f, 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 4f));
                    GUI.DrawTexture(irect, icon.texture, ScaleMode.ScaleToFit);
                    GUI.color = prevColor;
                }
                else Box(irect, Neon.Cyan);   // アイコンの画像が無い場合は、シアンの四角で代用
            }

            // 現在地(時間停止中でも点滅するよう unscaledTime を使う)
            if (r == CurrentRoom && (int)(Time.unscaledTime * 3f) % 2 == 0)
                Box(new Rect(p.x + cw * 0.32f, p.y + ch * 0.32f, cw * 0.36f, ch * 0.36f), Color.white);
        }
    }

    void OnGUI()
    {
        if (hero == null) return;
        if (label == null) MakeStyles();

        // 画面の高さを 1080 として座標を扱えるようにスケーリング
        float s = Screen.height / 1080f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        float sw = Screen.width / s;   // スケール後の画面幅

        // ----- 体力(赤い四角) -----
        var hp = hero.GetComponent<Health>();
        for (int i = 0; i < Mathf.CeilToInt(hp.max); i++)
            Box(new Rect(40 + i * 44, 40, 36, 36), i < Mathf.CeilToInt(hp.current) ? Neon.Red : new Color(0.25f, 0.05f, 0.1f));

        // ----- ダッシュのクールダウンバー -----
        Box(new Rect(40, 86, 160, 8), new Color(0.1f, 0.15f, 0.2f));
        Box(new Rect(40, 86, 160 * hero.DashReady, 8), Neon.Cyan);

        GUI.Label(new Rect(40, 100, 800, 40), $"STAGE {RunData.Stage}/{RunData.MaxStage}   CRYSTALS {hero.coins}", label);

        // 持っている武器(1つだけ)。名前の色は武器の色
        var curWeapon = hero.Weapon;
        string weaponHex = ColorUtility.ToHtmlStringRGB(curWeapon.Color);
        // 武器のアイコン(横長の絵)を左に、名前と説明を右に並べる
        float textX = 40;
        if (curWeapon.Icon != null)
        {
            GUI.DrawTexture(new Rect(40, 138, 120, 40), curWeapon.Icon.texture, ScaleMode.ScaleToFit);
            textX = 172;
        }
        GUI.Label(new Rect(textX, 142, 900, 36),
                  $"<b><color=#{weaponHex}>{curWeapon.Name}</color></b>  <color=#888888>{curWeapon.Desc}</color>", hud);

        // ----- ミニマップ(右上): 行ったことのある部屋だけ表示。Mキーで全体マップ -----
        if (!MapOpen)
        {
            Vector2 ms = MapSize(34, 20, 10, 6);          // ミニマップも大きく(各部屋 34x20)
            DrawMap(new Vector2(sw - 40 - ms.x, 44), 34, 20, 10, 6);
            GUI.Label(new Rect(sw - 40 - ms.x - 60, 44 + ms.y + 6, ms.x + 120, 30), "M: MAP", small);
        }

        // ----- ボスのHPバー(画面下) -----
        if (Enemy.Boss != null && Enemy.Boss.Hp != null)
        {
            float w = 800, x = (sw - w) / 2f;
            Box(new Rect(x - 4, 984, w + 8, 28), new Color(0, 0, 0, 0.6f));
            Box(new Rect(x, 988, w * Mathf.Clamp01(Enemy.Boss.Hp.current / Enemy.Boss.Hp.max), 20), Neon.Red);
        }

        // ----- 宝部屋のアイテムと落ちている武器の、名前と説明(その上に表示) -----
        foreach (var p in Pickup.All)
        {
            bool isItem = p.kind == PickupKind.Item && p.Upgrade != null;
            if (!isItem && p.kind != PickupKind.Weapon) continue;

            string pname = isItem ? p.Upgrade.Name : p.WeaponDef.Name;
            string pdesc = isItem ? p.Upgrade.Desc : p.WeaponDef.Desc;
            Vector3 sp = cam.WorldToScreenPoint(p.transform.position + Vector3.up * 1.4f);
            float gx = sp.x / s, gy = (Screen.height - sp.y) / s;   // OnGUI は上原点なので縦を反転
            GUI.Label(new Rect(gx - 200, gy - 30, 400, 40), pname, small);
            GUI.Label(new Rect(gx - 200, gy, 400, 40), pdesc, small);
            if (p == nearItem)   // 取得できる距離にいる時だけ、操作の案内を黄色で出す
            {
                small.normal.textColor = Neon.Yellow;
                GUI.Label(new Rect(gx - 200, gy + 32, 400, 40),
                          isItem ? "[E] 取る" : "[E] 拾う(今の武器は落ちる)", small);
                small.normal.textColor = Color.white;
            }
        }

        // ----- ショップの商品棚: 名前・説明・値段(買えるなら黄色、足りなければ赤)を棚の上に表示 -----
        foreach (var c in ShopCounter.All)
        {
            Vector3 sp = cam.WorldToScreenPoint(c.transform.position + Vector3.up * 1.4f);
            float gx = sp.x / s, gy = (Screen.height - sp.y) / s;
            small.normal.textColor = c.Sold ? new Color(1f, 1f, 1f, 0.5f) : Color.white;
            GUI.Label(new Rect(gx - 200, gy - 62, 400, 40), c.Title, small);
            if (!c.Sold)
            {
                GUI.Label(new Rect(gx - 200, gy - 32, 400, 40), c.Desc, small);
                small.normal.textColor = hero.coins >= c.Price ? Neon.Yellow : Neon.Red;
                GUI.Label(new Rect(gx - 200, gy - 2, 400, 40), $"{c.Price} クリスタル", small);
                if (c == nearCounter)
                {
                    small.normal.textColor = Neon.Green;
                    GUI.Label(new Rect(gx - 200, gy + 28, 400, 40), "[E] 買う", small);
                }
            }
            small.normal.textColor = Color.white;
        }

        // ----- ダメージの数字: 位置から上へ昇りながら、最初は大きく弾んで、薄くなって消える -----
        for (int i = popups.Count - 1; i >= 0; i--)
        {
            var pu = popups[i];
            float age = Time.unscaledTime - pu.t0;
            if (age > 0.9f) { popups.RemoveAt(i); continue; }

            float k = age / 0.9f;
            Vector3 psp = cam.WorldToScreenPoint(pu.pos);
            float px = psp.x / s, py = (Screen.height - psp.y) / s - age * 70f;   // 上へ昇る
            popStyle.fontSize = (int)(pu.size * (1f + 0.5f * Mathf.Max(0f, 1f - age / 0.12f)));   // 出た直後は1.5倍
            var pc = new Color(pu.color.r, pu.color.g, pu.color.b, 1f - k * k);
            LabelShadow(new Rect(px - 100, py - 25, 200, 50), pu.text, popStyle, pc, 2f);
        }

        // ----- 通知メッセージ: 出た瞬間に大きく弾み、影付きで表示 -----
        if (Time.time < toastUntil)
        {
            float tAge = Time.unscaledTime - toastStart;
            float pop = 1f + 0.35f * Mathf.Max(0f, 1f - tAge / 0.2f);              // 最初の0.2秒で 1.35倍 → 1倍
            var pivot = new Vector3(sw / 2f, 215f, 0f);
            var prev = GUI.matrix;
            GUI.matrix = prev * Matrix4x4.Translate(pivot) * Matrix4x4.Scale(new Vector3(pop, pop, 1f)) * Matrix4x4.Translate(-pivot);
            LabelShadow(new Rect(0, 190, sw, 60), toast, toastStyle, Color.white, 3f);
            GUI.matrix = prev;
        }

        // ----- HP が少ないとき、画面のふちが赤く脈打つ -----
        if (State == GameState.Playing && hp.current <= 1.5f && hp.current > 0f)
        {
            float pulse = 0.12f + 0.1f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f));
            for (int e = 0; e < 3; e++)   // 外側ほど濃い(3重の枠でぼかす)
            {
                float th = 24f + e * 26f;
                var vc = new Color(1f, 0.1f, 0.15f, pulse * (1f - e * 0.3f));
                Box(new Rect(0, 0, sw, th), vc);
                Box(new Rect(0, 1080 - th, sw, th), vc);
                Box(new Rect(0, 0, th, 1080), vc);
                Box(new Rect(sw - th, 0, th, 1080), vc);
            }
        }

        // ----- 画面全体のフラッシュ(被弾・爆発・テレポートなど) -----
        if (flashAlpha > 0.01f)
            Box(new Rect(0, 0, sw, 1080), new Color(flashColor.r, flashColor.g, flashColor.b, flashAlpha * 0.6f));

        // ----- 開始から15秒だけ操作説明を表示 -----
        if (Time.time - startTime < 15f && State == GameState.Playing)
            GUI.Label(new Rect(0, 1020, sw, 40), "A/D move   Space jump (x2)   S drop   Shift dash   Mouse aim + hold LMB fire   E take / buy / swap weapon   M map", small);

        // ----- 全体マップ(Mキーで開閉) -----
        if (MapOpen)
        {
            Box(new Rect(0, 0, sw, 1080), new Color(0, 0, 0, 0.85f));

            float cw = BigCw, ch = BigCh, gapX = BigGapX, gapY = BigGapY;
            Vector2 mapSize = MapSize(cw, ch, gapX, gapY);
            float mapH = mapSize.y;
            var origin = new Vector2((sw - mapSize.x) / 2f, (1080 - mapH) / 2f);

            big.normal.textColor = Color.white;
            GUI.Label(new Rect(0, origin.y - 150, sw, 120), "MAP", big);
            DrawMap(origin, cw, ch, gapX, gapY);

            // 取得したアイテムの一覧(マップの左側)。リッチテキストで名前だけアイテムの色にする
            // (マップを大きくしたので、左の余白は約400ピクセル。一覧はその幅に収め、説明文は折り返す)
            var listStyle = new GUIStyle(small) { alignment = TextAnchor.UpperLeft, richText = true, wordWrap = true };
            GUI.Label(new Rect(40, 250, 360, 40), "取得アイテム", listStyle);
            if (Collected.Count == 0)
                GUI.Label(new Rect(40, 296, 360, 40), "なし", listStyle);
            for (int i = 0; i < Collected.Count; i++)
            {
                var u = Collected[i];
                string hex = ColorUtility.ToHtmlStringRGB(u.Color);
                float rowY = 296 + i * 100;
                // アイコンを左に、名前(アイテムの色)と説明を右に並べる
                float itemX = 40;
                if (u.Icon != null)
                {
                    GUI.DrawTexture(new Rect(40, rowY, 56, 56), u.Icon.texture, ScaleMode.ScaleToFit);
                    itemX = 108;
                }
                GUI.Label(new Rect(itemX, rowY, 300, 32), $"<color=#{hex}>{u.Name}</color>", listStyle);
                GUI.Label(new Rect(itemX, rowY + 30, 300, 64), u.Desc, listStyle);
            }

            // テレポートできる部屋(スタート、クリアしてテレポーターが出た部屋)に、シアンの枠を付ける。
            // マウスを重ねると枠が明るくなってラベルが出る。クリックでその部屋へテレポート
            var hovered = HoveredTarget();
            foreach (var r in rooms)
            {
                if (!r.Visited || !r.IsTeleportTarget) continue;
                Vector2 sp = MapPos(r.gridPos, origin, cw, ch, gapX, gapY);
                bool hover = r == hovered;
                Color o = hover ? Color.white : new Color(Neon.Cyan.r, Neon.Cyan.g, Neon.Cyan.b, 0.7f);
                float th = hover ? 4f : 3f;
                Box(new Rect(sp.x - th, sp.y - th, cw + 2 * th, th), o);          // 上
                Box(new Rect(sp.x - th, sp.y + ch, cw + 2 * th, th), o);          // 下
                Box(new Rect(sp.x - th, sp.y, th, ch), o);                        // 左
                Box(new Rect(sp.x + cw, sp.y, th, ch), o);                        // 右
                if (hover)
                    GUI.Label(new Rect(sp.x - 40, sp.y + ch + 6, cw + 80, 32),
                              r == CurrentRoom ? "今いる部屋" : (r == startRoom ? "テレポート [T]" : "テレポート"), small);
            }

            // 凡例(色と部屋の種類の対応)
            string[] names = { "START", "COMBAT", "TREASURE", "SHOP", "BOSS" };
            Color[] cols4 = { Neon.Green, Neon.Purple, Neon.Yellow, Neon.Orange, Neon.Red };
            float lx = (sw - names.Length * 200) / 2f, ly = origin.y + mapH + 50;
            for (int i = 0; i < names.Length; i++)
            {
                Box(new Rect(lx + i * 200 + 80, ly, 40, 24), cols4[i]);
                GUI.Label(new Rect(lx + i * 200, ly + 28, 200, 36), names[i], small);
            }
            GUI.Label(new Rect(0, ly + 90, sw, 36), "暗い色 = 未クリア     テレポートアイコンの部屋をクリック: テレポート / T: スタートへ(戦闘中は不可)     M / Esc: 閉じる", small);
        }

        // ----- ポーズ画面 -----
        if (Paused)
        {
            Box(new Rect(0, 0, sw, 1080), new Color(0, 0, 0, 0.8f));
            big.normal.textColor = Color.white;
            GUI.Label(new Rect(0, 180, sw, 140), "PAUSE", big);

            for (int i = 0; i < PauseItems; i++)
            {
                var row = PauseRow(i, sw);
                bool sel = i == pauseIndex;
                if (sel)
                {
                    Box(row, new Color(1f, 1f, 1f, 0.1f));
                    Box(new Rect(row.x, row.y, 6, row.height), Neon.Cyan);   // 選んでいる項目の印
                }

                // 項目名(「タイトルへ戻る」は1回押すと確認の文に変わる)
                string text = PauseLabels[i];
                Color tc = sel ? Neon.Cyan : new Color(1f, 1f, 1f, 0.75f);
                if (i == 4 && confirmQuit) { text = "本当に戻りますか?"; tc = Neon.Red; }
                menuStyle.normal.textColor = tc;
                GUI.Label(new Rect(row.x + 24, row.y, 360, row.height), text, menuStyle);

                // 音量の行: バーと数字
                if (i >= 1 && i <= 3)
                {
                    float v = GetVolume(i);
                    var bar = PauseBar(i, sw);
                    Box(bar, new Color(0.1f, 0.15f, 0.2f));
                    Box(new Rect(bar.x, bar.y, bar.width * v, bar.height), sel ? Neon.Cyan : Neon.Dim(Neon.Cyan, 0.6f));
                    menuStyle.normal.textColor = tc;
                    GUI.Label(new Rect(row.x + 630, row.y, 70, row.height), $"{Mathf.RoundToInt(v * 100f)}", menuStyle);
                }
            }

            small.normal.textColor = new Color(1f, 1f, 1f, 0.6f);
            GUI.Label(new Rect(0, 800, sw, 40), "↑↓ 選ぶ    ←→ 音量    Enter 決定    Esc 再開(マウスも使えます)", small);
            GUI.Label(new Rect(0, 850, sw, 40), "A/D 移動  Space ジャンプ  S 足場を降りる  Shift ダッシュ  左クリック 攻撃  E 取る/買う  M マップ", small);
            small.normal.textColor = Color.white;
        }

        // ----- ステージ移動の暗転(0.5秒かけて真っ黒になる) -----
        if (fading)
            Box(new Rect(0, 0, sw, 1080), new Color(0, 0, 0, Mathf.Clamp01((Time.unscaledTime - fadeStart) / 0.5f)));

        // ----- ゲームオーバー / クリア画面 -----
        if (State != GameState.Playing)
        {
            Box(new Rect(0, 0, sw, 1080), new Color(0, 0, 0, 0.6f));
            big.normal.textColor = State == GameState.Won ? Neon.Green : Neon.Red;
            GUI.Label(new Rect(0, 340, sw, 140), State == GameState.Won ? "VICTORY" : "YOU DIED", big);
            GUI.Label(new Rect(0, 500, sw, 40), testMode ? "R: リセット   Esc: タイトル" : $"Crystals {hero.coins}   -   Press Enter for results", small);
        }
    }
}
