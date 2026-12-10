using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 実行開始時に、部屋同士の「繋がり」と「部屋の種類」をランダムに決める。
///   1. ランダムな迷路(全部屋が必ず繋がる最小の道)を作る
///   2. 追加でいくつか道を開けて、回り道ができるようにする
///   3. スタート部屋を決め、そこから一番遠い部屋をボス部屋、ほかの1部屋ずつを宝部屋とショップにする
///   4. 残りは戦闘部屋(スタートから遠いほど2ウェーブ目が出る)
/// 各部屋の四隅の出入口は、最初は壁(gate)で塞がれており、道が繋がった出入口だけ壁を取り除く。
/// 部屋や壁の実体はシーン上にあるので、見た目や配置はシーンで自由に編集できる。
/// </summary>
[DefaultExecutionOrder(-200)]   // RoomController.Start や GameManager.Awake より先に実行する
public class LevelGenerator : MonoBehaviour
{
    public RoomController[] rooms;      // 全部屋(シーンで設定済み)
    public int cols = 5, rows = 3;      // グリッドの大きさ(列数、各列の部屋数)
    public Player hero;                 // スタート部屋へ移動させるプレイヤー
    [Range(0f, 1f)] public float extraLinkChance = 0.25f;   // 追加で道を開ける確率
    [Tooltip("0以上なら固定シード(毎回同じ地形)。-1 なら毎回ランダム")]
    public int seed = -1;

    public RoomController StartRoom { get; private set; }   // スタート部屋

    RoomController[,] grid;
    static readonly Corner[] Corners = { Corner.UpRight, Corner.DownRight, Corner.UpLeft, Corner.DownLeft };

    void Awake()
    {
        if (seed >= 0) Random.InitState(seed);

        grid = new RoomController[cols, rows];
        foreach (var r in rooms)
        {
            r.open = new bool[4];
            grid[r.gridPos.x, r.gridPos.y] = r;
        }

        CarveMaze();
        AddExtraLinks();
        AssignRooms();
    }

    bool InBounds(Vector2Int p) => p.x >= 0 && p.y >= 0 && p.x < cols && p.y < rows;

    // 部屋 r の隅 k の先にある部屋(無ければ null)
    RoomController NeighborOf(RoomController r, Corner k)
    {
        var n = RoomController.Neighbor(r.gridPos, k);
        return InBounds(n) ? grid[n.x, n.y] : null;
    }

    // ---------------------------------------------------------------- 道づくり
    // ランダムな深さ優先探索で、全部屋を1本の木としてつなぐ
    void CarveMaze()
    {
        var seen = new HashSet<RoomController>();
        var stack = new Stack<RoomController>();
        var first = rooms[Random.Range(0, rooms.Length)];
        seen.Add(first);
        stack.Push(first);

        while (stack.Count > 0)
        {
            var cur = stack.Peek();
            var candidates = new List<Corner>();
            foreach (var k in Corners)
            {
                var n = NeighborOf(cur, k);
                if (n != null && !seen.Contains(n)) candidates.Add(k);
            }
            if (candidates.Count == 0) { stack.Pop(); continue; }   // 行き止まりなので戻る

            var corner = candidates[Random.Range(0, candidates.Count)];
            var next = NeighborOf(cur, corner);
            Connect(cur, corner);
            seen.Add(next);
            stack.Push(next);
        }
    }

    // まだ繋がっていない隣同士を、一定確率で追加で繋ぐ(ループや近道ができる)
    void AddExtraLinks()
    {
        foreach (var r in rooms)
            foreach (var k in new[] { Corner.UpRight, Corner.DownRight })   // 右側だけ見れば全ての組を1回ずつ調べられる
            {
                if (NeighborOf(r, k) == null || r.open[(int)k]) continue;
                if (Random.value < extraLinkChance) Connect(r, k);
            }
    }

    // 部屋 a の隅 k の出入口を、隣の部屋と繋ぐ(両側の壁を取り除き、「開いている」フラグを立てる)
    void Connect(RoomController a, Corner k)
    {
        var b = NeighborOf(a, k);
        var opp = RoomController.Opposite(k);
        a.open[(int)k] = true;
        b.open[(int)opp] = true;
        Open(a.gates[(int)k]);
        Open(b.gates[(int)opp]);
    }

    static void Open(GameObject gate) { if (gate != null) gate.SetActive(false); }

    // ---------------------------------------------------------------- 部屋の割り当て
    void AssignRooms()
    {
        // スタート部屋: ランダム
        StartRoom = rooms[Random.Range(0, rooms.Length)];

        // スタートからの距離を幅優先探索で計算
        var dist = new Dictionary<RoomController, int> { [StartRoom] = 0 };
        var queue = new Queue<RoomController>();
        queue.Enqueue(StartRoom);
        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            foreach (var k in Corners)
            {
                if (!cur.open[(int)k]) continue;
                var n = NeighborOf(cur, k);
                if (n == null || dist.ContainsKey(n)) continue;
                dist[n] = dist[cur] + 1;
                queue.Enqueue(n);
            }
        }

        // ボス部屋: スタートから最も遠い部屋(同率ならランダム)
        int maxDist = 0;
        foreach (var r in rooms) maxDist = Mathf.Max(maxDist, dist[r]);
        var farthest = new List<RoomController>();
        foreach (var r in rooms) if (dist[r] == maxDist && r != StartRoom) farthest.Add(r);
        var boss = farthest[Random.Range(0, farthest.Count)];

        // 宝部屋: スタートとボス以外から1つ。できればスタートから2部屋以上離れた所
        var treasureCandidates = new List<RoomController>();
        foreach (var r in rooms)
            if (r != StartRoom && r != boss && dist[r] >= 2) treasureCandidates.Add(r);
        if (treasureCandidates.Count == 0)
            foreach (var r in rooms) if (r != StartRoom && r != boss) treasureCandidates.Add(r);
        var treasure = treasureCandidates[Random.Range(0, treasureCandidates.Count)];

        // ショップ: スタート・ボス・宝部屋以外から1つ
        var shopCandidates = new List<RoomController>();
        foreach (var r in rooms) if (r != StartRoom && r != boss && r != treasure) shopCandidates.Add(r);
        var shop = shopCandidates[Random.Range(0, shopCandidates.Count)];

        // 種類を適用。戦闘部屋は、スタートから近いうちは2ウェーブ目の敵を出さない
        foreach (var r in rooms)
        {
            r.depth = dist[r];
            RoomType t = r == StartRoom ? RoomType.Start : r == boss ? RoomType.Boss : r == treasure ? RoomType.Treasure
                       : r == shop ? RoomType.Shop : RoomType.Combat;
            r.ApplyType(t);

            if (t == RoomType.Combat && r.depth < 3)
                foreach (var sp in r.combatSpawns.GetComponentsInChildren<SpawnPoint>())
                    if (sp.wave >= 1) sp.gameObject.SetActive(false);
        }

        // プレイヤーをスタート部屋の床の上に移動
        if (hero != null)
        {
            Vector3 pos = StartRoom.transform.position + Vector3.down * (StartRoom.zone.size.y / 2f - 0.8f);
            hero.transform.position = pos;
            var rb = hero.GetComponent<Rigidbody2D>();
            if (rb != null) rb.position = pos;
        }
    }
}
