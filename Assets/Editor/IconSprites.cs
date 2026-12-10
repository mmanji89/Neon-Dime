#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// アイテム(8種類 + 回復)と武器(5種類)のアイコンを、ドット絵風 PNG としてコードで描いて書き出す。
/// 出力先は Assets/Resources/Icons/(実行時に Resources.Load で名前から読み込まれるため、ここに置く)。
///   アイテム: Item_<Id>.png   32x32  (1ユニット四方)
///   武器:     Weapon_<Id>.png 48x16  (3x1ユニット。右向き、左端がグリップ、右端が銃口・剣先)
/// Id は Upgrades.cs / Weapons.cs で各アイテム・武器に付けている名前と同じ。
/// 絵を差し替えたいときは、同じ名前の PNG を上書きするだけでよい(再生成されるのは、ファイルが無いときか、メニューを実行したとき)。
/// </summary>
[InitializeOnLoad]
public static class IconSprites
{
    const string Dir = "Assets/Resources/Icons";
    const string BossDir = "Assets/Resources/Bosses";   // ステージ2・3のボスの絵(Enemy.SetupBoss が Boss_2 / Boss_3 を読み込む)

    static readonly Color Clear = new Color(0f, 0f, 0f, 0f);
    static readonly Color White = Color.white;
    static readonly Color Ink = new Color(0.08f, 0.05f, 0.12f);

    // Unity 起動・コンパイル完了時に、アイコンが無ければ自動生成する
    static IconSprites()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            // どれか1つでも無ければ、まとめて作る
            if (!File.Exists($"{Dir}/Item_Damage.png") || !File.Exists($"{Dir}/Weapon_Sword.png")
                || !File.Exists($"{Dir}/Icon_Teleport.png")
                || !File.Exists($"{BossDir}/Boss_2.png") || !File.Exists($"{BossDir}/Boss_3.png")) BuildAll();
        };
    }

    [MenuItem("Tools/Neon/Build Item & Weapon Icons")]
    public static void BuildAll()
    {
        Directory.CreateDirectory(Dir);

        // ----- アイテム -----
        Make("Item_Damage", 32, 32, Damage);        // ネオン弾
        Make("Item_FireRate", 32, 32, FireRate);    // オーバークロック
        Make("Item_Twin", 32, 32, Twin);            // ツインバレル
        Make("Item_Pierce", 32, 32, Pierce);        // 貫通弾
        Make("Item_Heart", 32, 32, HeartContainer); // ハートの器
        Make("Item_Wings", 32, 32, Wings);          // 翼
        Make("Item_Boots", 32, 32, Boots);          // ハイパーブーツ
        Make("Item_Scope", 32, 32, Scope);          // レールスコープ
        Make("Item_Heal", 32, 32, Heal);            // ショップの「回復」

        // ----- 武器(横長。(u,v) を実際の長さ(ユニット)に直してから描く) -----
        Make("Weapon_Pistol", 48, 16, Wp(Pistol));
        Make("Weapon_MachineGun", 48, 16, Wp(MachineGun));
        Make("Weapon_Rifle", 48, 16, Wp(Rifle));
        Make("Weapon_Shotgun", 48, 16, Wp(Shotgun));
        Make("Weapon_Sword", 48, 16, Wp(Sword));

        // ----- マップのテレポートアイコン -----
        Make("Icon_Teleport", 32, 32, TeleportIcon);

        // ----- ボス(64x64)。ボス1(デーモン)は Enemy_Boss.png のまま、2・3 は専用の絵 -----
        Make("Boss_2", 64, 64, Hive, BossDir);       // ハイブ(オレンジの飛ぶ虫)
        Make("Boss_3", 64, 64, Tyrant, BossDir);     // タイラント(紫の重量級ロボ)

        AssetDatabase.SaveAssets();
        Debug.Log("[Neon] Built item, weapon & boss icons in " + Dir + " / " + BossDir);
    }

    // 武器の絵は x: -1.5〜1.5、y: -0.5〜0.5 (ユニット) の座標で描くので、(u,v) = -1〜1 から変換する
    static Func<float, float, Color> Wp(Func<float, float, Color> f) => (u, v) => f(u * 1.5f, v * 0.5f);

    // ------------------------------------------------------------------ 書き出し
    // 画素ごとに色を決め、透明に接する画素を暗くして輪郭をつけ、PNG に保存して Point フィルタのスプライトとして取り込む。
    static void Make(string name, int w, int h, Func<float, float, Color> paint, string dir = null)
    {
        string folder = dir ?? Dir;                 // 出力先(指定が無ければアイコンのフォルダ)
        Directory.CreateDirectory(folder);
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = paint((x + 0.5f) / w * 2f - 1f, (y + 0.5f) / h * 2f - 1f);

        var outlined = (Color[])px.Clone();
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var c = px[y * w + x];
                if (c.a < 0.01f) continue;
                bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1
                         || px[y * w + x - 1].a < 0.01f || px[y * w + x + 1].a < 0.01f
                         || px[(y - 1) * w + x].a < 0.01f || px[(y + 1) * w + x].a < 0.01f;
                if (edge) outlined[y * w + x] = new Color(c.r * 0.35f, c.g * 0.35f, c.b * 0.35f, 1f);
            }

        string path = $"{folder}/{name}.png";
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.SetPixels(outlined);
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);

        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = h;                 // アイテム=32px/ユニット(1x1)、武器=16px/ユニット(3x1)
        imp.filterMode = FilterMode.Point;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();
    }

    // ------------------------------------------------------------------ 図形の判定(EnemySprites と共通)
    static bool Ell(float u, float v, float cx, float cy, float rx, float ry) => EnemySprites.Ell(u, v, cx, cy, rx, ry);
    static bool Box(float u, float v, float x0, float y0, float x1, float y1) => EnemySprites.Box(u, v, x0, y0, x1, y1);
    static bool Seg(float u, float v, float x0, float y0, float x1, float y1, float th) => EnemySprites.Seg(u, v, x0, y0, x1, y1, th);
    static Color Dim(Color c, float k) => EnemySprites.Dim(c, k);

    // ハート型(陰関数)。s は大きさの倍率(1 = 全体、小さくすると内側の同じ形)
    static bool Heart(float u, float v, float s)
    {
        float x = u / s * 1.25f, y = v / s * 1.25f;
        float a = x * x + y * y - 1f;
        return a * a * a - x * x * y * y * y <= 0f;
    }

    // ------------------------------------------------------------------ アイテムの絵

    // ネオン弾(ピンク): 光の弾が弾けるところ。中心が白く、8方向にトゲ
    static Color Damage(float u, float v)
    {
        var p = Neon.Pink;
        if (Ell(u, v, 0f, 0f, 0.2f, 0.2f)) return White;
        if (Ell(u, v, 0f, 0f, 0.5f, 0.5f)) return p;
        for (int k = 0; k < 8; k++)
        {
            float a = k * Mathf.PI / 4f, len = k % 2 == 0 ? 0.95f : 0.7f;
            if (Seg(u, v, 0f, 0f, Mathf.Cos(a) * len, Mathf.Sin(a) * len, 0.12f)) return Dim(p, 0.8f);
        }
        return Clear;
    }

    // オーバークロック(黄): 稲妻
    static Color FireRate(float u, float v)
    {
        Vector2 a = new Vector2(0.35f, 0.9f), b = new Vector2(-0.3f, 0.05f), c = new Vector2(0.15f, 0.05f), d = new Vector2(-0.35f, -0.9f);
        if (Seg(u, v, a.x, a.y, b.x, b.y, 0.06f) || Seg(u, v, b.x, b.y, c.x, c.y, 0.06f) || Seg(u, v, c.x, c.y, d.x, d.y, 0.06f)) return White;
        if (Seg(u, v, a.x, a.y, b.x, b.y, 0.17f) || Seg(u, v, b.x, b.y, c.x, c.y, 0.17f) || Seg(u, v, c.x, c.y, d.x, d.y, 0.17f)) return Neon.Yellow;
        return Clear;
    }

    // ツインバレル(シアン): 並んだ2本の銃身
    static Color Twin(float u, float v)
    {
        var c = Neon.Cyan;
        if (Ell(u, v, -0.375f, 0.62f, 0.13f, 0.09f) || Ell(u, v, 0.375f, 0.62f, 0.13f, 0.09f)) return Ink;   // 銃口
        if (Box(u, v, -0.65f, -0.6f, -0.1f, 0.7f) || Box(u, v, 0.1f, -0.6f, 0.65f, 0.7f)) return c;           // 銃身
        if (Box(u, v, -0.72f, -0.82f, 0.72f, -0.55f)) return Dim(c, 0.6f);                                     // 台座
        return Clear;
    }

    // 貫通弾(紫): 壁の隙間を突き抜ける矢
    static Color Pierce(float u, float v)
    {
        if (Seg(u, v, 0.45f, 0.5f, 0.9f, 0f, 0.1f) || Seg(u, v, 0.45f, -0.5f, 0.9f, 0f, 0.1f)
            || Seg(u, v, -0.8f, 0f, 0.8f, 0f, 0.1f)) return Neon.Purple;
        if (Box(u, v, -0.12f, 0.25f, 0.1f, 0.9f) || Box(u, v, -0.12f, -0.9f, 0.1f, -0.25f)) return new Color(0.5f, 0.5f, 0.62f);
        return Clear;
    }

    // ハートの器(赤): 金のふちのハート
    static Color HeartContainer(float u, float v)
    {
        if (!Heart(u, v, 1f)) return Clear;
        if (!Heart(u, v, 0.82f)) return new Color(1f, 0.85f, 0.3f);                 // 金のふち
        if (Ell(u, v, -0.38f, 0.38f, 0.17f, 0.1f)) return new Color(1f, 0.7f, 0.75f); // つや
        return Neon.Red;
    }

    // 回復(ショップ用): 白い十字の入ったハート
    static Color Heal(float u, float v)
    {
        if (!Heart(u, v, 1f)) return Clear;
        if (Box(u, v, -0.12f, -0.5f, 0.12f, 0.45f) || Box(u, v, -0.42f, -0.12f, 0.42f, 0.12f)) return White;
        return new Color(1f, 0.35f, 0.5f);
    }

    // 翼(緑): 付け根から扇状に広がる3枚の羽
    static Color Wings(float u, float v)
    {
        var g = Neon.Green;
        Vector2 root = new Vector2(-0.7f, -0.6f);
        Vector2[] tips = { new Vector2(0.85f, 0.75f), new Vector2(0.95f, 0.25f), new Vector2(0.8f, -0.25f) };
        foreach (var t in tips)                                                       // つや(各羽の中心線)
            if (Seg(u, v, root.x + 0.2f, root.y + 0.15f, t.x * 0.85f, t.y * 0.85f, 0.04f)) return new Color(0.85f, 1f, 0.9f);
        foreach (var t in tips)                                                       // 羽
            if (Seg(u, v, root.x, root.y, t.x, t.y, 0.17f)) return g;
        if (Ell(u, v, root.x, root.y, 0.22f, 0.22f)) return Dim(g, 0.6f);             // 付け根
        return Clear;
    }

    // ハイパーブーツ(オレンジ): 黄色いラインの入ったブーツ
    static Color Boots(float u, float v)
    {
        var o = Neon.Orange;
        if (Box(u, v, -0.35f, 0.3f, 0.2f, 0.45f)) return Neon.Yellow;                 // ライン
        if (Box(u, v, -0.4f, 0.75f, 0.25f, 0.9f)) return new Color(1f, 0.8f, 0.5f);   // 履き口
        if (Box(u, v, -0.4f, -0.88f, 0.95f, -0.62f)) return Dim(o, 0.45f);            // 靴底
        if (Ell(u, v, 0.55f, -0.38f, 0.4f, 0.27f)) return o;                          // つま先
        if (Box(u, v, -0.35f, -0.65f, 0.6f, -0.1f)) return o;                         // 足
        if (Box(u, v, -0.35f, -0.1f, 0.2f, 0.85f)) return o;                          // 筒
        return Clear;
    }

    // レールスコープ(シアン): 照準器
    static Color Scope(float u, float v)
    {
        var c = Neon.Cyan;
        if (Ell(u, v, 0f, 0f, 0.07f, 0.07f)) return Neon.Red;                         // 中心の点
        if (Box(u, v, -0.04f, -0.95f, 0.04f, -0.2f) || Box(u, v, -0.04f, 0.2f, 0.04f, 0.95f)
            || Box(u, v, -0.95f, -0.04f, -0.2f, 0.04f) || Box(u, v, 0.2f, -0.04f, 0.95f, 0.04f)) return c;   // 十字線
        if (Ell(u, v, 0f, 0f, 0.85f, 0.85f) && !Ell(u, v, 0f, 0f, 0.68f, 0.68f)) return c;                  // 外枠
        if (Ell(u, v, 0f, 0f, 0.68f, 0.68f)) return new Color(0.2f, 0.95f, 1f, 0.15f);                       // レンズ
        return Clear;
    }

    // ------------------------------------------------------------------ マップのテレポートアイコン

    // 光る輪と、中心のひし形(白)。マップの小さな部屋マスの上でも目立つよう、はっきりした形にしてある
    static Color TeleportIcon(float u, float v)
    {
        float d = Mathf.Abs(u) + Mathf.Abs(v);
        if (d < 0.42f) return White;                                             // 中心のひし形
        if (d < 0.6f) return Neon.Cyan;                                          // ひし形のふち
        if (Ell(u, v, 0f, 0f, 0.92f, 0.92f) && !Ell(u, v, 0f, 0f, 0.74f, 0.74f)) return Neon.Cyan;   // 外側の輪
        return Clear;
    }

    // ------------------------------------------------------------------ ボスの絵(64x64。正面向き)

    // ハイブ(ボス2・オレンジ): 赤い複眼、しま模様の体、大きな羽、触角、針
    static Color Hive(float u, float v)
    {
        var o = Neon.Orange;
        if (Ell(u, v, -0.5f, 0.92f, 0.07f, 0.07f) || Ell(u, v, 0.5f, 0.92f, 0.07f, 0.07f)) return Neon.Yellow;   // 触角の先
        if (Seg(u, v, -0.2f, 0.6f, -0.5f, 0.9f, 0.04f) || Seg(u, v, 0.2f, 0.6f, 0.5f, 0.9f, 0.04f)) return Dim(o, 0.6f);   // 触角
        if (Ell(u, v, -0.27f, 0.22f, 0.2f, 0.2f)) return Ell(u, v, -0.32f, 0.28f, 0.05f, 0.05f) ? White : Neon.Red;     // 左の複眼
        if (Ell(u, v, 0.27f, 0.22f, 0.2f, 0.2f)) return Ell(u, v, 0.22f, 0.28f, 0.05f, 0.05f) ? White : Neon.Red;       // 右の複眼
        if (Seg(u, v, -0.15f, -0.1f, -0.3f, -0.42f, 0.06f) || Seg(u, v, 0.15f, -0.1f, 0.3f, -0.42f, 0.06f)) return Dim(o, 0.5f);   // 大あご
        if (Seg(u, v, 0f, -0.62f, 0f, -1f, 0.1f)) return Dim(o, 0.6f);                                           // 針
        if (Ell(u, v, 0f, 0f, 0.66f, 0.66f))                                                                     // 体(下半分はしま模様)
        {
            if (v < -0.2f && (int)Mathf.Floor((v + 1f) * 6f) % 2 == 0) return Dim(o, 0.45f);
            return o;
        }
        if (Ell(u, v, -0.74f, 0.3f, 0.24f, 0.58f) || Ell(u, v, 0.74f, 0.3f, 0.24f, 0.58f)) return new Color(1f, 0.9f, 0.6f, 0.7f);   // 羽
        return Clear;
    }

    // タイラント(ボス3・紫): 黄色いバイザーの頭、ピンクに光る胸のコア、肩と腕、どっしりした脚
    static Color Tyrant(float u, float v)
    {
        var p = Neon.Purple;
        var metal = Dim(p, 0.7f);
        var dark = Dim(p, 0.45f);
        if (Ell(u, v, 0f, 0.05f, 0.1f, 0.1f)) return White;                                                      // コアの中心
        if (Ell(u, v, 0f, 0.05f, 0.22f, 0.22f)) return Neon.Pink;                                                // コア
        if (Box(u, v, -0.28f, 0.68f, 0.28f, 0.78f)) return Neon.Yellow;                                          // バイザー
        if (Box(u, v, -0.36f, 0.55f, 0.36f, 0.92f)) return metal;                                                // 頭
        if (Ell(u, v, -0.85f, 0.4f, 0.2f, 0.2f) || Ell(u, v, 0.85f, 0.4f, 0.2f, 0.2f)) return p;                 // 肩
        if (Box(u, v, -1f, -0.9f, -0.62f, -0.5f) || Box(u, v, 0.62f, -0.9f, 1f, -0.5f)) return dark;             // 拳
        if (Box(u, v, -0.95f, -0.5f, -0.7f, 0.35f) || Box(u, v, 0.7f, -0.5f, 0.95f, 0.35f)) return metal;        // 腕
        if (Box(u, v, -0.7f, -0.3f, 0.7f, -0.26f) || Box(u, v, -0.7f, -0.55f, 0.7f, -0.51f)) return dark;        // 胴体の継ぎ目
        if (Box(u, v, -0.7f, -0.6f, 0.7f, 0.55f)) return p;                                                      // 胴体
        if (Box(u, v, -0.5f, -1f, -0.12f, -0.6f) || Box(u, v, 0.12f, -1f, 0.5f, -0.6f)) return dark;             // 脚
        return Clear;
    }

    // ------------------------------------------------------------------ 武器の絵(右向き。x: -1.5〜1.5 / y: -0.5〜0.5)

    // ピストル(シアン)
    static Color Pistol(float x, float y)
    {
        var c = Neon.Cyan;
        if (Box(x, y, -0.95f, 0.2f, 0.8f, 0.27f)) return new Color(0.8f, 1f, 1f);                             // 上面のつや
        if (Box(x, y, 0.7f, 0.3f, 0.8f, 0.4f)) return Dim(c, 0.6f);                                           // 照星
        if (Box(x, y, 0.8f, 0.02f, 1.3f, 0.25f)) return Dim(c, 0.7f);                                         // 銃身
        if (Box(x, y, -1.0f, 0.0f, 0.8f, 0.3f)) return c;                                                     // スライド
        if (Box(x, y, -0.9f, -0.5f, -0.4f, 0.0f)) return Dim(c, 0.55f);                                       // グリップ
        if (Seg(x, y, -0.15f, 0.0f, -0.15f, -0.2f, 0.04f) || Seg(x, y, -0.15f, -0.2f, -0.45f, -0.2f, 0.04f))
            return Dim(c, 0.55f);                                                                             // トリガーガード
        return Clear;
    }

    // マシンガン(黄): 長い銃身、弾倉、ストック
    static Color MachineGun(float x, float y)
    {
        var c = Neon.Yellow;
        if (Box(x, y, -0.6f, 0.3f, 0.4f, 0.4f)) return Dim(c, 0.6f);                                          // 照準器
        if (Box(x, y, -0.3f, -0.5f, 0.05f, -0.1f)) return Dim(c, 0.45f);                                      // 弾倉
        if (Box(x, y, -0.9f, -0.4f, -0.65f, -0.1f)) return Dim(c, 0.55f);                                     // グリップ
        if (Box(x, y, 0.7f, 0.05f, 1.5f, 0.2f)) return Dim(c, 0.75f);                                         // 銃身
        if (Box(x, y, -1.2f, -0.1f, 0.7f, 0.3f)) return c;                                                    // 本体
        if (Box(x, y, -1.5f, -0.05f, -1.2f, 0.25f)) return Dim(c, 0.6f);                                      // ストック
        return Clear;
    }

    // ライフル(紫): 長い銃身とスコープ
    static Color Rifle(float x, float y)
    {
        var c = Neon.Purple;
        if (Ell(x, y, 0.3f, 0.31f, 0.06f, 0.1f)) return Neon.Cyan;                                            // スコープのレンズ
        if (Box(x, y, -0.4f, 0.22f, 0.3f, 0.4f)) return Dim(c, 0.5f);                                         // スコープ
        if (Box(x, y, -0.8f, -0.35f, -0.6f, -0.05f)) return Dim(c, 0.55f);                                    // グリップ
        if (Box(x, y, 0.6f, 0.03f, 1.5f, 0.14f)) return Dim(c, 0.7f);                                         // 長い銃身
        if (Box(x, y, -0.9f, -0.05f, 0.6f, 0.22f)) return c;                                                  // 本体
        if (Box(x, y, -1.5f, -0.2f, -0.9f, 0.2f)) return Dim(c, 0.6f);                                        // ストック
        return Clear;
    }

    // ショットガン(オレンジ): 太い銃身、ポンプ、木のストック
    static Color Shotgun(float x, float y)
    {
        var c = Neon.Orange;
        var wood = new Color(0.6f, 0.4f, 0.2f);
        if (Box(x, y, 1.35f, 0.0f, 1.5f, 0.35f)) return Dim(c, 0.4f);                                         // 銃口
        if (Box(x, y, 0.2f, -0.2f, 0.8f, 0.0f)) return wood;                                                  // ポンプ
        if (Box(x, y, -0.2f, 0.0f, 1.5f, 0.35f)) return c;                                                    // 太い銃身
        if (Box(x, y, -1.5f, -0.25f, -0.2f, 0.25f)) return wood;                                              // ストック
        return Clear;
    }

    // ソード(白水色): 刃、金の鍔、柄、柄頭
    static Color Sword(float x, float y)
    {
        var blade = new Color(0.85f, 1f, 1f);
        var gold = new Color(1f, 0.85f, 0.3f);
        var brown = new Color(0.55f, 0.35f, 0.2f);
        if (Ell(x, y, -1.05f, 0f, 0.12f, 0.12f)) return gold;                                                 // 柄頭
        if (Box(x, y, -0.32f, -0.38f, -0.15f, 0.38f)) return gold;                                            // 鍔
        if (Box(x, y, -1.0f, -0.07f, -0.32f, 0.07f)) return brown;                                            // 柄
        if (Box(x, y, -0.1f, -0.025f, 1.1f, 0.025f)) return Neon.Cyan;                                        // 刃の中心線
        bool tip = x > 1.1f && x < 1.5f && Mathf.Abs(y) < 0.1f * (1.5f - x) / 0.4f;                           // 先端のとがり
        if ((x >= -0.15f && x <= 1.1f && Mathf.Abs(y) < 0.1f) || tip) return blade;                           // 刃
        return Clear;
    }
}
#endif
