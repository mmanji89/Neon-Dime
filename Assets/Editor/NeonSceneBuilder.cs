#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// ワンクリック生成ツール: メニュー Tools > Neon > Build Game Scene。
/// スプライト・プレハブ・Title/Game/Result の3シーンを作り、全オブジェクトをシーン上に配置する。
/// Game シーンには 5列x3行 の部屋を、列ごとに縦へ半段ずらして並べる。
/// 各部屋には四隅(左右の壁の上側・下側)に出入口があり、実行時に LevelGenerator がランダムに
/// 「繋がる出入口」と「塞がれたままの出入口」を決める。上側の出入口には階段状の足場で登る。
/// 生成後は普通のシーンなので、部屋・足場・スポーン地点・プレハブを手で自由に編集できる。
/// ※Game シーンは、メニューから実行すると作り直され、手で編集した内容は消える。
/// ※Title / Result が無いときだけ、自動で作られる(Game シーンには触らない)。
/// </summary>
[InitializeOnLoad]
public static class NeonSceneBuilder
{
    const string ArtDir = "Assets/Art", PrefabDir = "Assets/Prefabs";
    const string ScenePath = "Assets/Scenes/Game.unity";       // インゲーム
    const string TitlePath = "Assets/Scenes/Title.unity";      // タイトル
    const string ResultPath = "Assets/Scenes/Result.unity";    // リザルト
    const string TestPath = "Assets/Scenes/TestPlay.unity";    // テストプレイ(武器・敵の確認用)

    // 部屋の寸法: 幅W・高さH・出入口の高さ DoorH
    const float W = 30f, H = 16f, DoorH = 3.5f;
    // 部屋同士の中心間距離(壁・床1枚ぶんを共有するので +1)
    const float StepX = W + 1f, StepY = H + 1f;
    // 上側の出入口の床の高さ(= 半段ずれた隣の部屋の床の高さ = StepY / 2)
    const float HighSill = StepY / 2f;
    // 部屋グリッドの大きさ: 5列、各列3部屋(奇数列は半段上にずれる)
    const int Cols = 5, Rows = 3;

    // 生成したアセットを他のメソッドから使うための保持用
    static Sprite square, circle;
    static PhysicsMaterial2D noFriction;
    static Bullet bulletPrefab; static Particle particlePrefab;
    static Pickup coinPrefab, heartPrefab, itemPrefab, portalPrefab;
    static ShopCounter shopCounterPrefab;
    static Player playerPrefab;
    static Enemy walker, flyer, shooter, charger, bomber, boss;

    // Unity 起動・コンパイル完了時に呼ばれ、足りないシーンを自動生成する
    static NeonSceneBuilder()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            if (!File.Exists(ScenePath)) { Build(); return; }   // 初回: すべて生成

            // Game シーンは触らず(手動編集を守る)、足りないタイトル/リザルト/テストプレイだけ生成
            bool changed = false;
            if (!File.Exists(TitlePath) || !File.Exists(ResultPath)) { BuildFlowScenes(); changed = true; }
            if (!File.Exists(TestPath)) { BuildTestScene(); changed = true; }
            if (changed) UpdateBuildSettings();
        };
    }

    /// <summary>メインの処理: アセット → プレハブ → シーンの順に作る。</summary>
    [MenuItem("Tools/Neon/Build Game Scene")]
    public static void Build()
    {
        // 未保存のシーンがあれば保存を確認(キャンセルされたら中止)
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        foreach (var d in new[] { ArtDir, PrefabDir, "Assets/Scenes" }) Directory.CreateDirectory(d);
        AssetDatabase.Refresh();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 画像(四角・丸)と摩擦ゼロの物理マテリアルを作る
        square = MakeSprite("Square", false);
        circle = MakeSprite("Circle", true);
        AssetDatabase.DeleteAsset(ArtDir + "/NoFriction.physicsMaterial2D");
        noFriction = new PhysicsMaterial2D("NoFriction") { friction = 0f, bounciness = 0f };
        AssetDatabase.CreateAsset(noFriction, ArtDir + "/NoFriction.physicsMaterial2D");

        MakePrefabs();
        BuildSceneContents();

        // Game シーンを保存し、続けてタイトル/リザルトを作って、3つともビルド設定に登録
        // (SceneManager.LoadScene で遷移するために必須)
        EditorSceneManager.SaveScene(scene, ScenePath);
        BuildFlowScenes();
        BuildTestScene();
        UpdateBuildSettings();
        AssetDatabase.SaveAssets();
        Debug.Log("[Neon] Built Title / Game / Result scenes - open Title.unity and press Play.");
    }

    // ==================================================================
    // アセット生成
    // ==================================================================

    /// <summary>32x32 の白い四角/丸の PNG を作り、スプライトとして読み込む。</summary>
    static Sprite MakeSprite(string name, bool round)
    {
        string path = $"{ArtDir}/{name}.png";
        const int n = 32;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        var px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = x + 0.5f - n / 2f, dy = y + 0.5f - n / 2f;
                // 丸なら中心からの距離が半径以内のピクセルだけ白、四角なら全面白
                px[y * n + x] = !round || dx * dx + dy * dy <= (n / 2f) * (n / 2f) ? Color.white : Color.clear;
            }
        tex.SetPixels(px);
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);

        // スプライトとして設定。1ユニット = 32px にして、スケール1 = 1ユニットの大きさにする
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = n;
        imp.filterMode = FilterMode.Bilinear;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    /// <summary>スプライト付きオブジェクトを作る(pos はワールド座標、size はスケールで指定)。</summary>
    static GameObject Spr(string name, Sprite s, Vector2 pos, Vector2 size, Color c, Transform parent = null, int order = 0)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.localScale = new Vector3(size.x, size.y, 1f);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = s; sr.color = c; sr.sortingOrder = order;
        return go;
    }

    /// <summary>四角いブロックを作る。solid が true なら当たり判定(壁・床)付き。</summary>
    static GameObject Block(Transform parent, string name, Vector2 pos, Vector2 size, Color c, bool solid, int order)
    {
        var go = Spr(name, square, pos, size, c, parent, order);
        if (solid) go.AddComponent<BoxCollider2D>().size = Vector2.one;
        return go;
    }

    /// <summary>オブジェクトをプレハブとして保存し、シーン上の元オブジェクトは消して、プレハブ側の指定コンポーネントを返す。</summary>
    static T SavePrefab<T>(GameObject go, string name) where T : Component
    {
        string path = $"{PrefabDir}/{name}.prefab";
        PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        return AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<T>();
    }

    // ==================================================================
    // プレハブ生成
    // ==================================================================
    static void MakePrefabs()
    {
        // ----- パーティクル -----
        var go = Spr("Particle", square, Vector2.zero, Vector2.one * 0.2f, Color.white, null, 8);
        go.AddComponent<Particle>();
        particlePrefab = SavePrefab<Particle>(go, "Particle");

        // ----- 弾(トリガー判定 + 物理で動かさない Kinematic) -----
        go = Spr("Bullet", circle, Vector2.zero, Vector2.one * 0.3f, Color.white, null, 6);
        go.AddComponent<CircleCollider2D>().isTrigger = true;
        var rb = go.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Kinematic; rb.gravityScale = 0f;
        go.AddComponent<Bullet>();
        bulletPrefab = SavePrefab<Bullet>(go, "Bullet");

        // ----- ピックアップ(コイン・ハート・アイテム・ポータル) -----
        coinPrefab = MakePickup("Coin", PickupKind.Coin, circle, Vector2.one * 0.35f, Neon.Yellow, 0f);
        heartPrefab = MakePickup("Heart", PickupKind.Heart, circle, Vector2.one * 0.55f, Neon.Red, 0f);
        itemPrefab = MakePickup("Item", PickupKind.Item, square, Vector2.one * 0.8f, Neon.Yellow, 45f);   // 45度回してひし形に
        portalPrefab = MakePickup("Portal", PickupKind.Portal, circle, new Vector2(1.6f, 2.6f), Neon.Purple, 0f);

        // ----- ショップの商品棚(商品の見た目は実行時に商品の色で塗られる) -----
        var shopRoot = new GameObject("ShopCounter");
        var shopVis = Spr("Visual", square, Vector2.zero, Vector2.one * 0.8f, Neon.Orange, shopRoot.transform, 4);
        shopVis.transform.rotation = Quaternion.Euler(0, 0, 45f);     // ひし形
        shopRoot.AddComponent<ShopCounter>().visual = shopVis.transform;
        shopCounterPrefab = SavePrefab<ShopCounter>(shopRoot, "ShopCounter");

        // ----- プレイヤー -----
        go = new GameObject("Player");
        rb = go.AddComponent<Rigidbody2D>();
        rb.gravityScale = 4f; rb.freezeRotation = true;                                   // 回転しない
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;                  // 高速でも壁抜けしない
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;                          // 動きをなめらかに
        var col = go.AddComponent<BoxCollider2D>();
        col.size = new Vector2(0.8f, 1.3f); col.sharedMaterial = noFriction;             // 壁に張り付かない
        var hp = go.AddComponent<Health>();
        hp.max = hp.current = 6f; hp.isPlayer = true; hp.invulnTime = 1f;                 // 体力6、被弾後1秒無敵
        var body = Spr("Body", square, Vector2.zero, new Vector2(0.8f, 1.3f), Neon.Cyan, go.transform, 10);
        Spr("Visor", square, new Vector2(0.12f, 0.3f), new Vector2(0.45f, 0.2f), Color.white, go.transform, 11);
        var pivot = new GameObject("Gun");                                                // 銃の回転軸
        pivot.transform.SetParent(go.transform, false);
        Spr("Barrel", square, new Vector2(0.55f, 0f), new Vector2(0.85f, 0.22f), Neon.Pink, pivot.transform, 12);
        var player = go.AddComponent<Player>();
        player.gun = pivot.transform;
        player.bodyRend = body.GetComponent<SpriteRenderer>();
        playerPrefab = SavePrefab<Player>(go, "Player");

        // ----- 敵(体力, 速度, 攻撃間隔, 体当たりダメージ, コイン数, 飛行するか) -----
        // 引数: 名前, 種類, 当たり判定の大きさ, 見た目の拡大率, パーティクル色, 丸い当たり判定か,
        //       体力, 速度, 攻撃間隔, 体当たりダメージ, コイン数, 飛行するか
        // 見た目は EnemySprites が種類ごとに描いた専用スプライト(Assets/Art/Enemy_*.png)
        walker = MakeEnemy("Walker", EnemyKind.Walker, Vector2.one, 1f, Neon.Pink, false, 3f, 3.5f, 0f, 1f, 2, false);
        flyer = MakeEnemy("Flyer", EnemyKind.Flyer, Vector2.one * 0.9f, 1.4f, Neon.Orange, true, 2f, 3.5f, 0f, 1f, 2, true);
        shooter = MakeEnemy("Shooter", EnemyKind.Shooter, new Vector2(1f, 1.2f), 1f, Neon.Purple, false, 3f, 2.2f, 1.6f, 1f, 3, false);
        charger = MakeEnemy("Charger", EnemyKind.Charger, new Vector2(1.4f, 1f), 1f, Neon.Green, false, 5f, 14f, 0f, 1f, 3, false);
        bomber = MakeEnemy("Bomber", EnemyKind.Bomber, new Vector2(1.3f, 0.7f), 1.2f, Neon.Yellow, false, 3f, 3f, 1.4f, 1f, 3, true);
        boss = MakeEnemy("Boss", EnemyKind.Boss, new Vector2(3f, 3f), 1f, Neon.Red, false, 90f, 2f, 2.2f, 2f, 12, false);
    }

    /// <summary>ピックアップのプレハブ(親オブジェクト + 見た目の子 "Visual")を作る。</summary>
    static Pickup MakePickup(string name, PickupKind kind, Sprite s, Vector2 size, Color c, float rotZ)
    {
        var root = new GameObject(name);
        var vis = Spr("Visual", s, Vector2.zero, size, c, root.transform, 4);
        vis.transform.rotation = Quaternion.Euler(0, 0, rotZ);
        var p = root.AddComponent<Pickup>();
        p.kind = kind; p.visual = vis.transform;
        return SavePrefab<Pickup>(root, name);
    }

    /// <summary>
    /// 敵のプレハブを作り、種類ごとの専用スプライトを Visual にアタッチする。flying が true なら重力なし。
    /// colSize: 当たり判定の大きさ / visualMul: 見た目をその何倍にするか(羽などはみ出す絵のため)。
    /// スプライトは自前の色を持つので、SpriteRenderer の色は白のまま。fx はパーティクルの色。
    /// </summary>
    static Enemy MakeEnemy(string name, EnemyKind kind, Vector2 colSize, float visualMul, Color fx, bool round,
                           float hpMax, float speed, float shotInterval, float contact, int coins, bool flying)
    {
        var go = new GameObject(name);
        var rb = go.AddComponent<Rigidbody2D>();
        rb.freezeRotation = true; rb.gravityScale = flying ? 0f : 4f;

        // 丸/四角のコライダーを付ける
        Collider2D col;
        if (round) { var cc = go.AddComponent<CircleCollider2D>(); cc.radius = colSize.x / 2f; col = cc; }
        else { var bc = go.AddComponent<BoxCollider2D>(); bc.size = colSize; col = bc; }
        col.sharedMaterial = noFriction;

        // 専用スプライトを生成して Visual にアタッチ
        var sprite = EnemySprites.Create($"Enemy_{name}", kind);
        Spr("Visual", sprite, Vector2.zero, colSize * visualMul, Color.white, go.transform, 5);

        var hp = go.AddComponent<Health>();
        hp.max = hp.current = hpMax;
        var e = go.AddComponent<Enemy>();
        e.kind = kind; e.speed = speed; e.shotInterval = shotInterval; e.contactDamage = contact; e.coinDrop = coins;
        e.fxColor = fx;
        return SavePrefab<Enemy>(go, name);
    }

    // ==================================================================
    // Game シーン生成
    // ==================================================================
    static void BuildSceneContents()
    {
        // ----- カメラとネオン風ポストプロセス -----
        var cam = CreateCameraAndVolume();

        // ----- プレイヤー(仮の位置。実行時に LevelGenerator がスタート部屋へ移動させる) -----
        var heroGo = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab.gameObject);
        heroGo.transform.position = new Vector2(0f, -H / 2f + 0.8f);

        // ----- 部屋グリッド(4列x3行) -----
        var level = new GameObject("Level");
        var rooms = new List<RoomController>();
        for (int gy = 0; gy < Rows; gy++)
            for (int gx = 0; gx < Cols; gx++)
                rooms.Add(BuildRoom(level.transform, gx, gy));

        // 道の繋がりと部屋の種類を実行時にランダムに決める
        var gen = level.AddComponent<LevelGenerator>();
        gen.rooms = rooms.ToArray();
        gen.cols = Cols; gen.rows = Rows;
        gen.hero = heroGo.GetComponent<Player>();

        // ----- クロスヘア -----
        var cross = Spr("Crosshair", circle, Vector2.zero, Vector2.one * 0.35f, Color.white, null, 100);

        // ----- GameManager(各種参照をここで設定) -----
        var gm = new GameObject("GameManager").AddComponent<GameManager>();
        gm.hero = heroGo.GetComponent<Player>();
        gm.cam = cam;
        gm.crosshair = cross.transform;
        gm.bulletPrefab = bulletPrefab; gm.particlePrefab = particlePrefab;
        gm.coinPrefab = coinPrefab; gm.heartPrefab = heartPrefab;
    }

    /// <summary>部屋グリッド (gx,gy) の部屋の中心座標。奇数列は偶数列より半段(StepY/2)上にずらす。</summary>
    static Vector2 RoomCenter(int gx, int gy) =>
        new Vector2(gx * StepX, gy * StepY + (gx % 2 == 1 ? StepY / 2f : 0f));

    /// <summary>
    /// 1部屋ぶんのオブジェクトを作る。
    /// ・四隅の出入口: 左右の壁に、下側(床の高さ)と上側(床から HighSill 上)の出入口が1つずつ。
    ///   隣の部屋は列ごとに半段ずれているので、四隅がそれぞれ別の部屋につながる(Corner の説明を参照)。
    ///   どの出入口も最初は壁(Gate)で塞がれていて、LevelGenerator が繋がる所だけ取り除く。
    /// ・上側の出入口には、届くように階段状の足場を壁際に置く(左右とも)。
    /// ・全種類の中身(戦闘の敵・ボス・宝・ポータル)を入れておき、実行時に決まった種類以外は非表示にする。
    /// ・Doors: 戦闘中に閉まるドア(つながっている出入口をすべて塞ぐ)。
    /// </summary>
    static RoomController BuildRoom(Transform level, int gx, int gy)
    {
        Vector2 c = RoomCenter(gx, gy);   // この部屋の中心
        var gp = new Vector2Int(gx, gy);

        var root = new GameObject($"Room_{gx}_{gy}");
        root.transform.SetParent(level, false);
        root.transform.position = c;

        // 部屋の管理コンポーネントと、内部範囲を表すトリガーコライダー
        var rc = root.AddComponent<RoomController>();
        rc.gridPos = gp;
        rc.type = RoomType.Combat;
        rc.gates = new GameObject[4];
        var zone = root.AddComponent<BoxCollider2D>();
        zone.isTrigger = true; zone.size = new Vector2(W, H);
        rc.zone = zone;

        // ヒエラルキーを整理するための子グループ
        Transform Group(string n) { var g = new GameObject(n).transform; g.SetParent(root.transform, false); return g; }
        var decor = Group("Decor"); var geo = Group("Geometry"); var plats = Group("Platforms"); var doorsT = Group("Doors");

        Color wall = new Color(0.22f, 0.10f, 0.40f), edge = Neon.Purple;
        float floorTop = c.y - H / 2f;
        var doors = new List<GameObject>();

        // ----- 背景と薄いグリッド線 -----
        Block(decor, "Background", c, new Vector2(W, H), new Color(0.035f, 0.03f, 0.08f), false, -20);
        Color grid = new Color(0.07f, 0.06f, 0.15f);
        for (float x = -W / 2f + 3f; x < W / 2f; x += 3f) Block(decor, "GridV", c + new Vector2(x, 0), new Vector2(0.05f, H), grid, false, -19);
        for (float y = -H / 2f + 4f; y < H / 2f; y += 4f) Block(decor, "GridH", c + new Vector2(0, y), new Vector2(W, 0.05f), grid, false, -19);

        // ----- 床と天井(光る縁取り付き)。縦の行き来はないので、どちらも全面が壁 -----
        Block(geo, "Floor", c + new Vector2(0, -H / 2f - 0.5f), new Vector2(W + 2f, 1f), wall, true, -5);
        Block(geo, "Ceiling", c + new Vector2(0, H / 2f + 0.5f), new Vector2(W + 2f, 1f), wall, true, -5);
        Block(decor, "FloorEdge", c + new Vector2(0, -H / 2f), new Vector2(W, 0.1f), edge, false, -4);
        Block(decor, "CeilingEdge", c + new Vector2(0, H / 2f), new Vector2(W, 0.1f), edge, false, -4);

        // ----- 左右の壁と、四隅の出入口 -----
        // dir: +1 = 右の壁 / -1 = 左の壁。壁の高さ(床基準)は 0〜H。
        //   下側の出入口: 0 〜 DoorH           (床の高さ)
        //   上側の出入口: HighSill 〜 HighSill+DoorH  (隣の部屋の床の高さ)
        // 壁は隣の部屋と同じ位置を共有するので、どちら側の部屋も同じ出入口の高さで穴を開ける。
        void Side(float dir, Corner up, Corner down)
        {
            float wx = c.x + dir * (W / 2f + 0.5f);

            void WallPiece(string n, float y0, float y1) =>
                Block(geo, n, new Vector2(wx, floorTop + (y0 + y1) / 2f), new Vector2(1f, y1 - y0), wall, true, -5);

            // 出入口と出入口の間・上の壁
            WallPiece("WallMid", DoorH, HighSill);
            WallPiece("WallTop", HighSill + DoorH, H);

            // 出入口: 隣の部屋があれば「塞ぐ壁(Gate)」+「戦闘中のドア」、無ければ常に壁
            void Doorway(Corner k, float y0)
            {
                Vector2 pos = new Vector2(wx, floorTop + y0 + DoorH / 2f);
                Vector2 size = new Vector2(1f, DoorH);
                var n = RoomController.Neighbor(gp, k);
                bool exists = n.x >= 0 && n.x < Cols && n.y >= 0 && n.y < Rows;
                if (!exists) { Block(geo, "WallFill", pos, size, wall, true, -5); return; }

                var gate = Group($"Gate_{k}");
                Block(gate, "Fill", pos, size, wall, true, -5);
                rc.gates[(int)k] = gate.gameObject;
                doors.Add(Block(doorsT, $"Door_{k}", pos, size, Neon.Red, true, 3));
            }
            Doorway(down, 0f);
            Doorway(up, HighSill);

            // 上側の出入口に届く階段状の足場(壁際。壁に近づくほど高い):
            //   段1: 床から3、段2: 床から6、段3: 床から HighSill(出入口の床と同じ高さ)
            PlatAbs(dir * 7.25f, 3f, 3.5f);
            PlatAbs(dir * 10.5f, 6f, 3f);
            PlatAbs(dir * 13.5f, HighSill, 3f);
        }

        // 一方通行(下から通り抜けられ、上から乗れる)の足場。surface = 床から上面までの高さ
        void PlatAbs(float x, float surfaceAboveFloor, float w)
        {
            float surface = floorTop + surfaceAboveFloor;
            var plat = Block(plats, "Platform", new Vector2(c.x + x, surface - 0.2f), new Vector2(w, 0.4f), Neon.Dim(Neon.Cyan, 0.35f), true, -2);
            plat.GetComponent<BoxCollider2D>().usedByEffector = true;
            var eff = plat.AddComponent<PlatformEffector2D>();
            eff.useOneWay = true; eff.surfaceArc = 170f;
            Block(plats, "PlatformEdge", new Vector2(c.x + x, surface - 0.04f), new Vector2(w, 0.08f), Neon.Cyan, false, -1);   // 上面の光るライン
        }

        Side(+1f, Corner.UpRight, Corner.DownRight);
        Side(-1f, Corner.UpLeft, Corner.DownLeft);
        rc.doors = doors.ToArray();

        // 中央の足場(部屋ごとに位置と高さが変わる)
        var rng = new System.Random(gx * 131 + gy * 17 + 7);   // 部屋の位置から決まる乱数(毎回同じ配置になる)
        PlatAbs((float)(rng.NextDouble() * 6 - 3), rng.Next(0, 2) == 0 ? 4.5f : 7.5f, 6f);

        // ----- 戦闘部屋の敵出現位置(1波目は全員、2波目はスタートから遠い部屋だけ) -----
        var cs = Group("CombatSpawns");
        rc.combatSpawns = cs.gameObject;
        AddWave(cs, c, floorTop, rng, 0, 3 + rng.Next(0, 3));
        AddWave(cs, c, floorTop, rng, 1, 2 + rng.Next(0, 2));

        // ----- ボスの出現位置と、クリア後に出る出口ポータル -----
        var bs = Group("BossSpawn");
        rc.bossSpawn = bs.gameObject;
        var sp = new GameObject("Spawn_Boss").AddComponent<SpawnPoint>();
        sp.transform.SetParent(bs, false);
        sp.transform.position = new Vector2(c.x + 8f, floorTop + 1.6f);
        sp.prefab = boss; sp.wave = 0;
        var portal = (GameObject)PrefabUtility.InstantiatePrefab(portalPrefab.gameObject);
        portal.transform.SetParent(root.transform, false);
        portal.transform.position = new Vector2(c.x, floorTop + 1.5f);
        rc.portal = portal;

        // ----- 宝部屋: 台座の上にアイテムを3つ(中身は実行時にランダム決定) -----
        var tr = Group("Treasure");
        rc.treasureRoot = tr.gameObject;
        var items = new List<Pickup>();
        // 並べ方(間隔 7、高さ 1.8)はショップの商品棚と同じ
        foreach (float x in new[] { -7f, 0f, 7f })
        {
            Block(tr, "Pedestal", new Vector2(c.x + x, floorTop + 0.5f), new Vector2(1.6f, 1f), Neon.Dim(Neon.Yellow, 0.4f), false, -1);
            var item = (GameObject)PrefabUtility.InstantiatePrefab(itemPrefab.gameObject);
            item.transform.SetParent(tr, false);
            item.transform.position = new Vector2(c.x + x, floorTop + 1.8f);
            items.Add(item.GetComponent<Pickup>());
        }
        rc.treasureItems = items.ToArray();

        // ----- ショップ: 台座の上に商品棚を3つ(左から 武器 / アイテム / 回復)。中身は実行時に決まる -----
        var shop = Group("Shop");
        rc.shopRoot = shop.gameObject;
        var kinds = new[] { ShopKind.Weapon, ShopKind.Upgrade, ShopKind.Heal };
        var xs = new[] { -7f, 0f, 7f };
        for (int k = 0; k < 3; k++)
        {
            Block(shop, "Pedestal", new Vector2(c.x + xs[k], floorTop + 0.5f), new Vector2(1.6f, 1f), Neon.Dim(Neon.Orange, 0.4f), false, -1);
            var counter = (GameObject)PrefabUtility.InstantiatePrefab(shopCounterPrefab.gameObject);
            counter.transform.SetParent(shop, false);
            counter.transform.position = new Vector2(c.x + xs[k], floorTop + 1.8f);
            counter.GetComponent<ShopCounter>().kind = kinds[k];
        }

        return rc;
    }

    /// <summary>1ウェーブぶんの SpawnPoint を count 個、ランダムな位置と種類で作る。</summary>
    static void AddWave(Transform spawns, Vector2 c, float floorTop, System.Random rng, int wave, int count)
    {
        for (int n = 0; n < count; n++)
        {
            // 種類: Walker 30% / Flyer 20% / Shooter 20% / Charger 15% / Bomber 15%
            double roll = rng.NextDouble();
            Enemy prefab = roll < 0.30 ? walker : roll < 0.50 ? flyer : roll < 0.70 ? shooter : roll < 0.85 ? charger : bomber;
            bool airborne = prefab == flyer || prefab == bomber;   // 飛ぶ敵は空中に出す
            // x: 中央から左右どちらかへ 4〜13 離れた位置(壁際の出入口には近づけすぎない)
            float side = rng.NextDouble() < 0.5 ? -1f : 1f;
            float x = c.x + side * (4f + (float)rng.NextDouble() * 9f);
            float y = airborne ? c.y + (float)(rng.NextDouble() * 6 - 1) : floorTop + 0.7f;   // 飛ぶ敵は空中、他は床の上
            var sp = new GameObject($"Spawn_w{wave}_{prefab.name}").AddComponent<SpawnPoint>();
            sp.transform.SetParent(spawns, false);
            sp.transform.position = new Vector2(x, y);
            sp.prefab = prefab; sp.wave = wave;
        }
    }

    // ==================================================================
    // タイトル / リザルトシーン、共通部品
    // ==================================================================

    /// <summary>メインカメラ(2D用の正投影、暗い背景)とグローバルボリュームを作り、カメラを返す。</summary>
    static Camera CreateCameraAndVolume()
    {
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true; cam.orthographicSize = 9.5f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.01f, 0.01f, 0.03f);
        camGo.transform.position = new Vector3(0, 0, -10f);
        camGo.AddComponent<AudioListener>();
        camGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;   // ポストエフェクトを有効化

        var vol = new GameObject("Global Volume").AddComponent<Volume>();
        vol.isGlobal = true; vol.priority = 100; vol.sharedProfile = GetProfile();
        return cam;
    }

    /// <summary>ネオン風ポストプロセス(ブルーム + ビネット)のプロファイルを取得。無ければ作る。</summary>
    static VolumeProfile GetProfile()
    {
        string path = ArtDir + "/NeonVolumeProfile.asset";
        var existing = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (existing != null) return existing;

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);
        var bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(0.6f); bloom.intensity.Override(1.6f); bloom.scatter.Override(0.65f);
        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.3f);
        AssetDatabase.AddObjectToAsset(bloom, profile);     // 効果をプロファイルアセットの一部として保存
        AssetDatabase.AddObjectToAsset(vig, profile);
        EditorUtility.SetDirty(profile);
        return profile;
    }

    /// <summary>タイトルとリザルトのシーンを作る(背景 + 画面用スクリプトを1つ置くだけ)。</summary>
    static void BuildFlowScenes()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Directory.CreateDirectory("Assets/Scenes");

        // 背景用の四角スプライトを用意(無ければ生成)
        if (square == null) square = AssetDatabase.LoadAssetAtPath<Sprite>(ArtDir + "/Square.png");
        if (square == null) { Directory.CreateDirectory(ArtDir); square = MakeSprite("Square", false); }

        for (int k = 0; k < 2; k++)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateCameraAndVolume();
            BuildBackdrop();
            var screen = new GameObject(k == 0 ? "TitleScreen" : "ResultScreen");
            if (k == 0) screen.AddComponent<TitleScreen>();
            else screen.AddComponent<ResultScreen>();
            EditorSceneManager.SaveScene(scene, k == 0 ? TitlePath : ResultPath);
        }

        // 作業していた Game シーンを開き直す
        if (File.Exists(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
    }

    /// <summary>タイトル/リザルト用の背景(グリッド線とネオンの帯)。</summary>
    static void BuildBackdrop()
    {
        var root = new GameObject("Backdrop").transform;
        Color grid = new Color(0.07f, 0.06f, 0.15f);
        for (float x = -21f; x <= 21f; x += 3f) Block(root, "GridV", new Vector2(x, 0), new Vector2(0.05f, 24f), grid, false, -19);
        for (float y = -12f; y <= 12f; y += 4f) Block(root, "GridH", new Vector2(0, y), new Vector2(42f, 0.05f), grid, false, -19);
        // 画面下に光る水平ライン
        Block(root, "BarPink", new Vector2(0, -6.5f), new Vector2(34f, 0.12f), Neon.Pink, false, -4);
        Block(root, "BarCyan", new Vector2(0, -6.9f), new Vector2(26f, 0.08f), Neon.Cyan, false, -4);
        Block(root, "BarPurple", new Vector2(0, 6.5f), new Vector2(30f, 0.08f), Neon.Purple, false, -4);
    }

    // ==================================================================
    // テストプレイシーン
    // ==================================================================

    /// <summary>メニューから単独で実行: テストプレイシーンだけを作り直す(Game シーンには触らない)。</summary>
    [MenuItem("Tools/Neon/Build TestPlay Scene")]
    public static void BuildTestMenu()
    {
        BuildTestScene();
        UpdateBuildSettings();
    }

    // プレハブ名からコンポーネントを読み込む(無ければ null)
    static T LoadPrefab<T>(string name) where T : Component
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{name}.prefab");
        return go != null ? go.GetComponent<T>() : null;
    }

    // Unity を開き直すと static 変数が空になるので、保存済みのプレハブから集め直す。足りなければ false
    static bool LoadPrefabsFromAssets()
    {
        if (playerPrefab == null) playerPrefab = LoadPrefab<Player>("Player");
        if (bulletPrefab == null) bulletPrefab = LoadPrefab<Bullet>("Bullet");
        if (particlePrefab == null) particlePrefab = LoadPrefab<Particle>("Particle");
        if (coinPrefab == null) coinPrefab = LoadPrefab<Pickup>("Coin");
        if (heartPrefab == null) heartPrefab = LoadPrefab<Pickup>("Heart");
        if (walker == null) walker = LoadPrefab<Enemy>("Walker");
        if (flyer == null) flyer = LoadPrefab<Enemy>("Flyer");
        if (shooter == null) shooter = LoadPrefab<Enemy>("Shooter");
        if (charger == null) charger = LoadPrefab<Enemy>("Charger");
        if (bomber == null) bomber = LoadPrefab<Enemy>("Bomber");
        if (boss == null) boss = LoadPrefab<Enemy>("Boss");

        return playerPrefab != null && bulletPrefab != null && particlePrefab != null && coinPrefab != null
            && heartPrefab != null && walker != null && flyer != null && shooter != null
            && charger != null && bomber != null && boss != null;
    }

    /// <summary>
    /// テストプレイ用シーン(Assets/Scenes/TestPlay.unity)を作る。
    /// 敵のいない広い1部屋に、プレイヤーと操作盤(TestPlayController)だけを置く。
    /// 敵は F1〜F6 キーでカーソル位置に好きなだけ出せる(操作は TestPlayController を参照)。
    /// </summary>
    static void BuildTestScene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (!LoadPrefabsFromAssets())
        {
            Debug.LogWarning("[Neon] テストプレイシーンに必要なプレハブが足りません。先に Tools > Neon > Build Game Scene を実行してください。");
            return;
        }
        Directory.CreateDirectory("Assets/Scenes");
        if (square == null) square = AssetDatabase.LoadAssetAtPath<Sprite>(ArtDir + "/Square.png");
        if (circle == null) circle = AssetDatabase.LoadAssetAtPath<Sprite>(ArtDir + "/Circle.png");
        if (square == null || circle == null)
        {
            Debug.LogWarning("[Neon] Assets/Art の Square.png / Circle.png が見つかりません。先に Tools > Neon > Build Game Scene を実行してください。");
            return;
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var cam = CreateCameraAndVolume();

        // ----- 闘技場: 敵のいない1部屋(RoomController は「クリア済みの部屋」として働く) -----
        var arena = new GameObject("Arena").transform;
        var rc = arena.gameObject.AddComponent<RoomController>();
        rc.type = RoomType.Start;
        var zone = arena.gameObject.AddComponent<BoxCollider2D>();
        zone.isTrigger = true; zone.size = new Vector2(W, H);
        rc.zone = zone;

        Color wall = new Color(0.22f, 0.10f, 0.40f), edge = Neon.Purple;
        float floorTop = -H / 2f;
        Block(arena, "Background", Vector2.zero, new Vector2(W, H), new Color(0.035f, 0.03f, 0.08f), false, -20);
        Color grid = new Color(0.07f, 0.06f, 0.15f);
        for (float x = -W / 2f + 3f; x < W / 2f; x += 3f) Block(arena, "GridV", new Vector2(x, 0), new Vector2(0.05f, H), grid, false, -19);
        for (float y = -H / 2f + 4f; y < H / 2f; y += 4f) Block(arena, "GridH", new Vector2(0, y), new Vector2(W, 0.05f), grid, false, -19);
        Block(arena, "Floor", new Vector2(0, -H / 2f - 0.5f), new Vector2(W + 2f, 1f), wall, true, -5);
        Block(arena, "Ceiling", new Vector2(0, H / 2f + 0.5f), new Vector2(W + 2f, 1f), wall, true, -5);
        Block(arena, "WallLeft", new Vector2(-W / 2f - 0.5f, 0), new Vector2(1f, H), wall, true, -5);
        Block(arena, "WallRight", new Vector2(W / 2f + 0.5f, 0), new Vector2(1f, H), wall, true, -5);
        Block(arena, "FloorEdge", new Vector2(0, -H / 2f), new Vector2(W, 0.1f), edge, false, -4);
        Block(arena, "CeilingEdge", new Vector2(0, H / 2f), new Vector2(W, 0.1f), edge, false, -4);

        // 一方通行の足場(位置x, 床からの高さ, 幅)
        foreach (var p in new[] { new Vector3(-9f, 3f, 6f), new Vector3(9f, 3f, 6f), new Vector3(0f, 6f, 7f),
                                  new Vector3(-11f, 9f, 5f), new Vector3(11f, 9f, 5f) })
        {
            float surface = floorTop + p.y;
            var plat = Block(arena, "Platform", new Vector2(p.x, surface - 0.2f), new Vector2(p.z, 0.4f), Neon.Dim(Neon.Cyan, 0.35f), true, -2);
            plat.GetComponent<BoxCollider2D>().usedByEffector = true;
            var eff = plat.AddComponent<PlatformEffector2D>();
            eff.useOneWay = true; eff.surfaceArc = 170f;
            Block(arena, "PlatformEdge", new Vector2(p.x, surface - 0.04f), new Vector2(p.z, 0.08f), Neon.Cyan, false, -1);
        }

        // ----- プレイヤー、クロスヘア、GameManager、テスト操作盤 -----
        var heroGo = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab.gameObject);
        heroGo.transform.position = new Vector2(-8f, floorTop + 0.8f);

        var cross = Spr("Crosshair", circle, Vector2.zero, Vector2.one * 0.35f, Color.white, null, 100);

        var gm = new GameObject("GameManager").AddComponent<GameManager>();
        gm.hero = heroGo.GetComponent<Player>();
        gm.cam = cam;
        gm.crosshair = cross.transform;
        gm.bulletPrefab = bulletPrefab; gm.particlePrefab = particlePrefab;
        gm.coinPrefab = coinPrefab; gm.heartPrefab = heartPrefab;
        gm.testMode = true;                 // 死んでもリザルトへ行かない・記録に影響しない

        var ctrl = new GameObject("TestPlay").AddComponent<TestPlayController>();
        ctrl.enemyPrefabs = new[] { walker, flyer, shooter, charger, bomber, boss };   // F1〜F6 の順

        EditorSceneManager.SaveScene(scene, TestPath);

        // 作業していた Game シーンを開き直す
        if (File.Exists(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
        Debug.Log("[Neon] Built " + TestPath);
    }

    /// <summary>Title → Game → Result → TestPlay の順でビルド設定に登録する(存在するシーンのみ)。</summary>
    static void UpdateBuildSettings()
    {
        var list = new List<EditorBuildSettingsScene>();
        foreach (var p in new[] { TitlePath, ScenePath, ResultPath, TestPath })
            if (File.Exists(p)) list.Add(new EditorBuildSettingsScene(p, true));
        EditorBuildSettings.scenes = list.ToArray();
    }
}
#endif
