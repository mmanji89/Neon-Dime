using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>部屋の種類。</summary>
public enum RoomType
{
    Start,      // 開始部屋(敵なし)
    Combat,     // 戦闘部屋(敵を全滅させるまでドアが閉まる)
    Treasure,   // 宝部屋(アイテムを1つ選べる)
    Boss,       // ボス部屋(撃破でポータルが出る)
    Shop,       // ショップ(クリスタルで武器・アイテム・回復が買える)
}

/// <summary>
/// 部屋の四隅の出入口(左右の壁の、下側と上側)。
/// Down(下側)は床の高さ、Up(上側)は床から約8.5上にある。
/// 部屋は「列ごとに縦に半分(8.5)ずらして」並べてあるので、
///   右上の出入口 → 右隣の列の、半段上の部屋(その部屋の下側の出入口とつながる)
///   右下の出入口 → 右隣の列の、半段下の部屋(その部屋の上側の出入口とつながる)
/// という具合に、四隅がそれぞれ別の部屋につながる。
/// </summary>
public enum Corner { UpRight = 0, DownRight = 1, UpLeft = 2, DownLeft = 3 }

/// <summary>
/// シーン上の各部屋に付けるコンポーネント。
/// BoxCollider2D(トリガー)が部屋の内部範囲になる。
/// 部屋に SpawnPoint の子があれば、プレイヤーが入るとドアを閉めて敵をウェーブ順に出し、
/// 全滅させるとドアを開ける。
/// </summary>
public class RoomController : MonoBehaviour
{
    public RoomType type;
    public BoxCollider2D zone;          // 部屋の内部範囲
    [Tooltip("戦闘中に閉まるドア(当たり判定のある障害物)")]
    public GameObject[] doors;
    [Tooltip("ボス部屋: クリア時に出現させる出口ポータル")]
    public GameObject portal;
    [Tooltip("宝部屋: 並べたアイテム(1つだけ取れる)")]
    public Pickup[] treasureItems;
    [Tooltip("クリア時にテレポーターが出る確率(%)。出たときは、ハートも一緒に落ちる")]
    [FormerlySerializedAs("heartChance")]
    [Range(0, 100)] public int teleporterChance = 30;

    [Header("グリッド配置とランダム生成(LevelGenerator が設定する)")]
    public Vector2Int gridPos;          // グリッド上の座標(x: 右が正、y: 上が正)
    [Tooltip("四隅の出入口を塞ぐ壁(Corner の番号順)。道が繋がると無効化される。隣の部屋が無い隅は null")]
    public GameObject[] gates = new GameObject[4];
    public GameObject combatSpawns;     // 戦闘部屋の敵出現位置をまとめた親
    public GameObject bossSpawn;        // ボスの出現位置の親
    public GameObject treasureRoot;     // 宝部屋のアイテムと台座の親
    public GameObject shopRoot;         // ショップの商品棚の親
    [System.NonSerialized] public bool[] open = new bool[4];   // その隅の出入口が繋がっているか(Corner の番号順)
    [HideInInspector] public int depth;                         // スタート部屋からの距離(部屋数)
    public bool Visited { get; set; }                           // 一度でも入ったか(マップ表示用)

    public bool Cleared { get; private set; }      // クリア済みか
    public bool InCombat => active;                // 戦闘中か(ドアが閉まっている間。テレポート禁止の判定に使う)

    // --- テレポート ---
    public bool HasTeleporter { get; private set; }                          // クリアしてテレポーターが出現しているか
    public bool IsTeleportTarget => type == RoomType.Start || HasTeleporter; // マップからテレポートで来られる部屋か(スタートは常に可)
    Vector2 TeleporterPos => new Vector2(Center.x - 3f, zone.bounds.min.y);  // テレポーターの位置(床の上、中央より少し左)

    /// <summary>テレポートで着くプレイヤーの位置。テレポーターのある部屋ではその上、スタートでは中央の床。</summary>
    public Vector3 ArrivalPos
    {
        get
        {
            float x = HasTeleporter ? TeleporterPos.x : Center.x;
            return new Vector3(x, zone.bounds.min.y + 0.8f, 0f);
        }
    }
    public Vector2 Center => zone.bounds.center;   // 部屋の中心座標

    SpawnPoint[] points;        // この部屋の敵出現位置
    int wavesTotal;             // ウェーブ総数
    int wave;                   // 次に出すウェーブ番号
    int alive;                  // 現在生きている敵の数
    bool active;                // 戦闘中か

    // 敵が倒されたイベントを受け取る
    void OnEnable() => Enemy.Killed += OnKilled;
    void OnDisable() => Enemy.Killed -= OnKilled;

    void Start()
    {
        // SpawnPoint を集めてウェーブ総数を数える。敵がいない部屋は最初からクリア扱い
        points = GetComponentsInChildren<SpawnPoint>();
        foreach (var p in points) wavesTotal = Mathf.Max(wavesTotal, p.wave + 1);
        Cleared = wavesTotal == 0;

        // ドアとポータルは最初は隠す(シーン上では見えるよう有効にしてある)
        SetDoors(false);
        if (portal != null) portal.SetActive(false);

        // 宝部屋: アイテムの中身を重複なくランダムに決め、「1つ取ると他が消える」グループにする
        if (treasureItems != null && treasureItems.Length > 0)
        {
            var picks = Upgrades.PickDistinct(treasureItems.Length);
            var group = new List<Pickup>(treasureItems);
            for (int i = 0; i < treasureItems.Length; i++)
            {
                treasureItems[i].SetUpgrade(picks[i]);
                treasureItems[i].Group = group;
            }
        }
    }

    /// <summary>指定した隅の出入口の先にある部屋のグリッド座標(範囲外のこともある)。</summary>
    public static Vector2Int Neighbor(Vector2Int p, Corner k)
    {
        bool right = k == Corner.UpRight || k == Corner.DownRight;
        bool up = k == Corner.UpRight || k == Corner.UpLeft;
        bool odd = (p.x & 1) == 1;   // 奇数列は偶数列より半段(8.5)上にずれている
        int dRow = up ? (odd ? 1 : 0) : (odd ? 0 : -1);
        return new Vector2Int(p.x + (right ? 1 : -1), p.y + dRow);
    }

    /// <summary>向かい合う隅(右上 ↔ 左下、右下 ↔ 左上)。隣の部屋側から見た同じ出入口。</summary>
    public static Corner Opposite(Corner k) => (Corner)(3 - (int)k);

    /// <summary>
    /// 部屋の種類を決める。種類に合わない中身(敵・ボス・宝・ポータル)は非表示にして取り除く。
    /// Start より前(LevelGenerator の Awake)に呼ぶこと。
    /// </summary>
    public void ApplyType(RoomType t)
    {
        type = t;
        if (combatSpawns != null) combatSpawns.SetActive(t == RoomType.Combat);
        if (bossSpawn != null) bossSpawn.SetActive(t == RoomType.Boss);
        if (treasureRoot != null) treasureRoot.SetActive(t == RoomType.Treasure);
        if (shopRoot != null) shopRoot.SetActive(t == RoomType.Shop);
        if (t != RoomType.Treasure) treasureItems = null;
        if (t != RoomType.Boss && portal != null)
        {
            portal.SetActive(false);
            portal = null;   // ポータルが無い部屋は、クリア報酬がハートになる
        }
    }

    /// <summary>指定座標が部屋の内部にあるか。</summary>
    public bool Contains(Vector2 p) =>
        zone.bounds.Contains(new Vector3(p.x, p.y, zone.bounds.center.z));

    /// <summary>プレイヤーがこの部屋にいる間、GameManager から毎フレーム呼ばれる。</summary>
    public void Tick(Player hero)
    {
        if (Cleared || active || hero.Health.Dead) return;
        // 戦闘開始(敵が出現し、ドアが閉まる)の条件は、次の2つがそろったとき:
        //  1. プレイヤーの体がドアに重なっていない(距離ではなく、実際の当たり判定の重なりで調べる)
        //  2. カメラが部屋に移動し終わって、フォーカスされた(カメラが動いている間は、まだ閉まらない)
        // (部屋の中にいることは、GameManager が「プレイヤーのいる部屋」を決める時点で確認済み)
        if (!OverlapsDoor(hero) && GameManager.I.CameraFocused)
            Begin();
    }

    // プレイヤーの体が、この部屋のドア(閉まったときに置かれる位置)のどれかに重なっているか。
    // ドアは開いている間は非表示で当たり判定が使えないので、ドアの位置と大きさから範囲を計算して調べる
    bool OverlapsDoor(Player hero)
    {
        if (doors == null) return false;
        var body = hero.GetComponent<Collider2D>().bounds;   // プレイヤーの当たり判定の範囲
        foreach (var d in doors)
        {
            if (d == null) continue;
            Vector3 p = d.transform.position, s = d.transform.lossyScale;   // ドアは 1x1 の四角を拡大したもの
            if (Mathf.Abs(body.center.x - p.x) < body.extents.x + s.x / 2f
                && Mathf.Abs(body.center.y - p.y) < body.extents.y + s.y / 2f)
                return true;
        }
        return false;
    }

    // 戦闘開始: ドアを閉めて最初のウェーブを出す
    void Begin()
    {
        active = true;
        wave = 0;
        SetDoors(true);
        GameManager.I.Toast(type == RoomType.Boss ? $"BOSS {RunData.Stage} / {RunData.MaxStage}" : "FIGHT!");
        Audio.Sfx("fight", 0.9f);
        if (type == RoomType.Boss) Audio.Bgm("boss");   // ボス戦はBGMが変わる

        // 戦闘開始の演出: 部屋の中心から赤い衝撃波と、画面の揺れ
        RingFx.Spawn(Center, Neon.Red, 14f, 0.7f, 0.4f);
        GameManager.I.Shake(type == RoomType.Boss ? 0.5f : 0.2f);
        GameManager.I.Flash(Neon.Red, type == RoomType.Boss ? 0.3f : 0.15f);
        SpawnWave();
    }

    // 現在のウェーブ番号の SpawnPoint から敵を出す
    void SpawnWave()
    {
        alive = 0;
        foreach (var p in points)
        {
            if (p.wave != wave || p.prefab == null) continue;
            Enemy.Spawn(p.prefab, p.transform.position, transform);   // この部屋の子として生成
            alive++;
        }
        wave++;
        if (alive == 0) Clear();   // 出す敵がなければ即クリア
    }

    // 敵が倒された時: この部屋の敵なら残数を減らし、0になったら次のウェーブかクリア
    void OnKilled(Enemy e)
    {
        if (!active || !e.transform.IsChildOf(transform)) return;
        alive--;
        if (alive > 0) return;
        if (wave < wavesTotal) StartCoroutine(NextWave());
        else Clear();
    }

    // 次のウェーブは1秒空けてから出す
    IEnumerator NextWave()
    {
        yield return new WaitForSeconds(1f);
        SpawnWave();
    }

    // クリア: ドアを開け、ポータルまたはハートの報酬を出す
    void Clear()
    {
        Cleared = true;
        active = false;
        SetDoors(false);

        GameManager.I.Toast(type == RoomType.Boss
            ? (RunData.Stage >= RunData.MaxStage ? "全ボス撃破! ポータルへ" : "ボス撃破! ポータルで次のステージへ")
            : "ROOM CLEARED");

        // クリアの演出: 部屋の中心から広がる輪
        Audio.Sfx(type == RoomType.Boss ? "stage_clear" : "clear", 0.9f);
        if (type == RoomType.Boss) Audio.Bgm("game");   // ボスを倒したら通常のBGMに戻る
        RingFx.Spawn(Center, Neon.Green, 16f, 0.8f, 0.4f);
        RingFx.Spawn(Center, Color.white, 10f, 0.55f, 0.25f);
        GameManager.I.Flash(Color.white, 0.15f);

        Vector2 spot = new Vector2(Center.x, zone.bounds.min.y + 1.5f);   // 部屋中央の床の少し上
        if (portal != null) portal.SetActive(true);                       // ボス部屋: 出口が出現
        else if (Random.Range(0, 100) < teleporterChance)
        {
            // 確率でテレポーターが出現し(マップからこの部屋へテレポートできるようになる)、同時にハートも落ちる
            Pickup.Drop(PickupKind.Heart, spot, transform);
            SpawnTeleporter();
        }

        // 部屋の敵を全滅させたら、この部屋に落ちているクリスタルと回復(ハート)を、すべて自動で回収する。
        // (クリア報酬のハートも対象にするため、報酬を出したあとに行う)
        foreach (var p in Pickup.All)
            if (p.transform.IsChildOf(transform)) p.Attract();
    }

    // テレポーターを床に出す。以後、マップ(Mキー)でこの部屋をクリックするとここへテレポートできる
    void SpawnTeleporter()
    {
        if (HasTeleporter) return;
        HasTeleporter = true;
        TeleportPad.Create(transform, TeleporterPos, GameManager.I.Hero.BarrelSprite);
        Audio.Sfx("teleport", 0.5f, 1.3f);
        RingFx.Spawn(TeleporterPos + Vector2.up * 0.3f, Neon.Cyan, 4f, 0.6f, 0.3f);   // 出現の輪
        Particle.Burst(TeleporterPos + Vector2.up * 0.5f, Neon.Cyan, 30, 8f, 0.22f);
        GameManager.I.Toast("ROOM CLEARED - テレポーター出現(Mでマップ)");
    }

    // ドアの開閉
    void SetDoors(bool locked)
    {
        if (doors == null) return;
        foreach (var d in doors) if (d != null) d.SetActive(locked);
    }
}
