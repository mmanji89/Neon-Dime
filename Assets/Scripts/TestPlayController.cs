using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// テストプレイ用シーン(TestPlay)の操作盤。武器や敵の動き・強さを確認するための機能をまとめている。
/// 通常のゲーム(Game シーン)では使われない。キー操作は画面右の一覧にも表示される。
///   1〜5     ... 武器に持ち替え(今持っている武器はその場に落ち、E で拾い直せる)
///   F1〜F6   ... 敵をマウスカーソルの位置に出す(Walker / Flyer / Shooter / Charger / Bomber / Boss)
///   B        ... F6 で出すボスの種類を切り替え(1 デーモン → 2 ハイブ → 3 タイラント)
///   F7       ... 敵と弾をすべて消す
///   F8       ... 無敵の ON/OFF(最初は ON)
///   F9       ... クリスタル +100
///   F10      ... HP 全回復
///   F11      ... 敵の強さ(ステージ1〜3相当)を切り替え。次に出す敵から反映される
///   F12      ... 敵を全種類まとめて出す
///   P        ... 敵のAI停止の ON/OFF(止まった的に武器を撃ち込める)
///   I        ... アイテムを1つずつ付与
///   Backspace... ダメージ計測をリセット
/// </summary>
public class TestPlayController : MonoBehaviour
{
    [Tooltip("F1〜F6 に対応する敵プレハブ(Walker, Flyer, Shooter, Charger, Bomber, Boss の順)")]
    public Enemy[] enemyPrefabs;

    bool god = true;                // 無敵か
    bool frozenAI;                  // 敵のAIを止めているか
    int nextUpgrade;                // 次に付与するアイテムの番号
    int bossChoice = 1;             // F6 で出すボスの種類(1 デーモン / 2 ハイブ / 3 タイラント)。B キーで切り替え
    static readonly string[] BossNames = { "ネオンデーモン(地上・リング弾)", "ハイブ(空中・渦巻き/急降下)", "タイラント(重量級・踏みつけ/弾の雨)" };

    // ダメージ計測: 直近3秒の与ダメージから DPS を求める
    struct Hit { public float time; public float damage; }
    readonly List<Hit> hits = new List<Hit>();
    float totalDamage;
    const float DpsWindow = 3f;

    GUIStyle style, titleStyle;

    static readonly Key[] SpawnKeys = { Key.F1, Key.F2, Key.F3, Key.F4, Key.F5, Key.F6 };
    static readonly string[] EnemyNames = { "Walker", "Flyer", "Shooter", "Charger", "Bomber", "Boss" };

    void Start()
    {
        var hero = GameManager.I.Hero;
        hero.Equip(0);

        Health.AnyDamaged += OnAnyDamaged;
        GameManager.I.Toast("テストプレイ: 右の一覧を見てください", 4f);
    }

    void OnDestroy()
    {
        Health.AnyDamaged -= OnAnyDamaged;
        Enemy.Frozen = false;
    }

    // 敵に与えたダメージを記録する(プレイヤーが受けたダメージは数えない)
    void OnAnyDamaged(Health h, float dmg)
    {
        if (h.isPlayer) return;
        hits.Add(new Hit { time = Time.time, damage = dmg });
        totalDamage += dmg;
    }

    void Update()
    {
        var kb = Keyboard.current;
        var gm = GameManager.I;
        if (kb == null || gm.State != GameState.Playing || gm.MapOpen || gm.Paused) return;
        var hero = gm.Hero;

        // 無敵: 毎フレーム短い無敵時間を足し続ける
        if (god) hero.GetComponent<Health>().Invuln(0.5f);

        // ---------- 1〜5: 武器に持ち替える(今の武器はその場に落ちる。E で拾い直せる) ----------
        for (int i = 0; i < Weapons.All.Length; i++)
            if (kb[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame && i != hero.CurrentWeapon)
            {
                hero.SwapWeapon(i);
                gm.Toast($"{Weapons.All[i].Name}に持ち替えた");
            }

        // ---------- F1〜F6: 敵をカーソル位置に出す ----------
        for (int i = 0; i < SpawnKeys.Length && i < enemyPrefabs.Length; i++)
            if (kb[SpawnKeys[i]].wasPressedThisFrame) SpawnEnemy(i, CursorWorld());

        // ---------- B: F6 で出すボスの種類を切り替える ----------
        if (kb.bKey.wasPressedThisFrame)
        {
            bossChoice = bossChoice % 3 + 1;
            gm.Toast($"ボス {bossChoice}: {BossNames[bossChoice - 1]}(F6 で出す)");
        }

        // ---------- F12: 全種類(ボス以外)を部屋の中に並べて出す ----------
        if (kb.f12Key.wasPressedThisFrame)
            for (int i = 0; i < enemyPrefabs.Length - 1; i++)
                SpawnEnemy(i, new Vector2(-8f + i * 4f, 2f));

        // ---------- F7: 敵と弾を消す ----------
        if (kb.f7Key.wasPressedThisFrame)
        {
            foreach (var e in FindObjectsByType<Enemy>(FindObjectsSortMode.None)) Destroy(e.gameObject);
            foreach (var b in FindObjectsByType<Bullet>(FindObjectsSortMode.None)) Destroy(b.gameObject);
            foreach (var wp in FindObjectsByType<Pickup>(FindObjectsSortMode.None))
                if (wp.kind == PickupKind.Weapon) Destroy(wp.gameObject);   // 落ちている武器も消す
            gm.Toast("敵・弾・落ちている武器を消しました");
        }

        // ---------- F8: 無敵 ----------
        if (kb.f8Key.wasPressedThisFrame)
        {
            god = !god;
            gm.Toast(god ? "無敵 ON" : "無敵 OFF");
        }

        // ---------- F9 / F10: クリスタル・HP ----------
        if (kb.f9Key.wasPressedThisFrame) { hero.coins += 100; gm.Toast("クリスタル +100"); }
        if (kb.f10Key.wasPressedThisFrame)
        {
            var h = hero.GetComponent<Health>();
            h.Heal(h.max);
            gm.Toast("HP全回復");
        }

        // ---------- F11: 敵の強さ(体力の倍率)をステージ1〜3で切り替え ----------
        if (kb.f11Key.wasPressedThisFrame)
        {
            RunData.Stage = RunData.Stage % RunData.MaxStage + 1;
            gm.Toast($"敵の強さ: ステージ{RunData.Stage}相当(次に出す敵から)");
        }

        // ---------- P: 敵のAI停止 ----------
        if (kb.pKey.wasPressedThisFrame)
        {
            frozenAI = !frozenAI;
            Enemy.Frozen = frozenAI;
            gm.Toast(frozenAI ? "敵のAI 停止" : "敵のAI 動作");
        }

        // ---------- I: アイテムを順番に付与 ----------
        if (kb.iKey.wasPressedThisFrame)
        {
            var u = Upgrades.All[nextUpgrade % Upgrades.All.Count];
            nextUpgrade++;
            u.Apply(hero);
            gm.Collected.Add(u);
            gm.Toast($"{u.Name}: {u.Desc}");
        }

        // ---------- Backspace: 計測リセット ----------
        if (kb.backspaceKey.wasPressedThisFrame)
        {
            hits.Clear();
            totalDamage = 0f;
        }

        // 古い計測データを捨てる
        hits.RemoveAll(h => Time.time - h.time > DpsWindow);
    }

    // マウスカーソルのワールド座標
    Vector2 CursorWorld()
    {
        var cam = GameManager.I.cam;
        Vector2 mp = Mouse.current.position.ReadValue();
        return cam.ScreenToWorldPoint(new Vector3(mp.x, mp.y, -cam.transform.position.z));
    }

    // 敵を出す。親は闘技場の部屋(ドロップ品の置き場になり、ボス3の「弾の雨」の範囲もここから分かる)
    // ボス(最後の番号)は、B キーで選んだ種類で出す
    void SpawnEnemy(int index, Vector2 pos)
    {
        var arena = FindFirstObjectByType<RoomController>();
        Transform parent = arena != null ? arena.transform : transform;

        bool boss = index == enemyPrefabs.Length - 1;
        if (boss) Enemy.BossTypeOverride = bossChoice;   // 生成の瞬間(Awake)だけ、ボスの種類を指定する
        Enemy.Spawn(enemyPrefabs[index], pos, parent);
        Enemy.BossTypeOverride = 0;
    }

    int AliveEnemies() => FindObjectsByType<Enemy>(FindObjectsSortMode.None).Length;

    // ------------------------------------------------------------------ 画面表示
    void OnGUI()
    {
        var gm = GameManager.I;
        if (gm == null || gm.Hero == null) return;
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.UpperLeft, richText = true };
            style.normal.textColor = Color.white;
            titleStyle = new GUIStyle(style) { fontSize = 28, fontStyle = FontStyle.Bold };
        }

        float s = Screen.height / 1080f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        float sw = Screen.width / s;

        // 武器の性能(理論値)と、実際に測ったダメージ
        var hero = gm.Hero;
        var w = hero.Weapon;
        float interval = w.Interval * hero.fireIntervalMul;
        int count = w.Melee ? 1 : w.Pellets + hero.extraPellets;
        float perHit = w.Damage * hero.damageMul;
        float theoreticalDps = perHit * count / Mathf.Max(0.01f, interval);

        float windowDamage = 0f;
        foreach (var h in hits) windowDamage += h.damage;
        float measuredDps = windowDamage / DpsWindow;

        string on = "<color=#4dff8c>ON</color>", off = "<color=#ff5566>OFF</color>";
        string[] lines =
        {
            "1-5 : 武器に持ち替え(今の武器は落ちる)   E : 拾う",
            "F1-F6 : 敵をカーソル位置に出す",
            "   " + string.Join(" / ", new[] { "F1 " + EnemyNames[0], "F2 " + EnemyNames[1], "F3 " + EnemyNames[2] }),
            "   " + string.Join(" / ", new[] { "F4 " + EnemyNames[3], "F5 " + EnemyNames[4], "F6 " + EnemyNames[5] }),
            $"B : F6 のボスを切り替え = {bossChoice} {BossNames[bossChoice - 1]}",
            "F12 : 全種類を並べて出す      F7 : 敵と弾を全消去",
            $"F8 : 無敵 {(god ? on : off)}      P : 敵のAI停止 {(frozenAI ? on : off)}",
            "F9 : クリスタル+100      F10 : HP全回復",
            $"F11 : 敵の強さ = ステージ{RunData.Stage}相当(次に出す敵から)",
            $"I : アイテム付与(次: {Upgrades.All[nextUpgrade % Upgrades.All.Count].Name})",
            "M : マップ      Esc : タイトルへ      R : 死亡後のリセット",
        };

        float x = sw - 700, y = 230, width = 660;
        float height = 50 + lines.Length * 30 + 200;
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(new Rect(x - 20, y - 12, width + 40, height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUI.Label(new Rect(x, y, width, 36), "テストプレイ", titleStyle);
        y += 44;
        foreach (var line in lines)
        {
            GUI.Label(new Rect(x, y, width, 30), line, style);
            y += 30;
        }

        y += 14;
        string hex = ColorUtility.ToHtmlStringRGB(w.Color);
        GUI.Label(new Rect(x, y, width, 30), $"装備: <color=#{hex}><b>{w.Name}</b></color>", style); y += 30;
        GUI.Label(new Rect(x, y, width, 30),
            w.Melee ? $"1振り {perHit:0.0}  間隔 {interval:0.00}秒  範囲 {w.Range:0.0}m / {w.Arc:0}°"
                    : $"1発 {perHit:0.0} x {count}発  間隔 {interval:0.00}秒  貫通 {w.Pierce + hero.extraPierce}", style); y += 30;
        GUI.Label(new Rect(x, y, width, 30), $"理論DPS {theoreticalDps:0.0}   <b>計測DPS(直近3秒) {measuredDps:0.0}</b>", style); y += 30;
        GUI.Label(new Rect(x, y, width, 30), $"合計ダメージ {totalDamage:0}   場の敵 {AliveEnemies()}体   (Backspace: リセット)", style);
    }
}
