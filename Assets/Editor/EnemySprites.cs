#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 敵ごとの専用スプライト(ドット絵風 PNG)をコードで描いて Assets/Art に書き出す。
/// 各敵は「右向き」で描いてあり、ゲーム中はプレイヤーの位置に応じて左右反転される。
/// 描き方: 画素ごとに (u, v) = -1〜1 の座標(中心が原点、v は上向き)を渡し、
///        その場所の色を返す関数を敵ごとに用意している。上に見えるパーツから順に判定する。
/// 最後に、透明部分に接している画素を暗い色にして輪郭線をつける。
/// 絵を変えたいときは、ここの関数を直すか、Assets/Art の PNG を自分の絵で上書きすればよい
/// (ただし Build Game Scene を再実行すると、同名の PNG は作り直される)。
/// </summary>
public static class EnemySprites
{
    const string ArtDir = "Assets/Art";

    static readonly Color Clear = new Color(0f, 0f, 0f, 0f);
    static readonly Color White = Color.white;
    static readonly Color Ink = new Color(0.08f, 0.05f, 0.12f);     // 目の黒・口の中など

    /// <summary>敵の種類に合ったスプライトを作り(32px、ボスだけ64px)、読み込んで返す。</summary>
    public static Sprite Create(string name, EnemyKind kind)
    {
        int n = kind == EnemyKind.Boss ? 64 : 32;
        Func<float, float, Color> paint;
        switch (kind)
        {
            case EnemyKind.Walker: paint = Walker; break;
            case EnemyKind.Flyer: paint = Flyer; break;
            case EnemyKind.Shooter: paint = Shooter; break;
            case EnemyKind.Charger: paint = Charger; break;
            case EnemyKind.Bomber: paint = Bomber; break;
            default: paint = Boss; break;
        }

        // 1. 画素ごとに色を決める
        var px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f;
                float v = (y + 0.5f) / n * 2f - 1f;
                px[y * n + x] = paint(u, v);
            }

        // 2. 透明に接している画素を暗くして輪郭にする
        var outlined = (Color[])px.Clone();
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                var c = px[y * n + x];
                if (c.a < 0.01f) continue;
                bool edge = x == 0 || y == 0 || x == n - 1 || y == n - 1
                         || px[y * n + x - 1].a < 0.01f || px[y * n + x + 1].a < 0.01f
                         || px[(y - 1) * n + x].a < 0.01f || px[(y + 1) * n + x].a < 0.01f;
                if (edge) outlined[y * n + x] = new Color(c.r * 0.35f, c.g * 0.35f, c.b * 0.35f, 1f);
            }

        // 3. PNG として保存し、ドット絵らしく補間なし(Point)のスプライトとして読み込む
        string path = $"{ArtDir}/{name}.png";
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        tex.SetPixels(outlined);
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);

        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = n;                        // 1ユニット = 画像1枚分(大きさはスケールで決める)
        imp.filterMode = FilterMode.Point;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    // ------------------------------------------------------------------ 図形の判定
    internal static bool Ell(float u, float v, float cx, float cy, float rx, float ry)
    {
        float a = (u - cx) / rx, b = (v - cy) / ry;
        return a * a + b * b <= 1f;
    }

    internal static bool Box(float u, float v, float x0, float y0, float x1, float y1) =>
        u >= x0 && u <= x1 && v >= y0 && v <= y1;

    // 線分(太さ th)
    internal static bool Seg(float u, float v, float x0, float y0, float x1, float y1, float th)
    {
        var p = new Vector2(u, v);
        var a = new Vector2(x0, y0);
        var ab = new Vector2(x1, y1) - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return (p - (a + ab * t)).magnitude <= th;
    }

    internal static Color Dim(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a);

    // ------------------------------------------------------------------ 各敵の絵

    // ウォーカー(ピンク): 四角い体、怒った目と、歯の見える口、2本の足
    static Color Walker(float u, float v)
    {
        var body = Neon.Pink;
        if (Seg(u, v, -0.75f, 0.68f, -0.12f, 0.48f, 0.07f) || Seg(u, v, 0.75f, 0.68f, 0.12f, 0.48f, 0.07f)) return Ink;   // 眉
        if (Ell(u, v, -0.38f, 0.22f, 0.24f, 0.28f)) return Ell(u, v, -0.31f, 0.17f, 0.10f, 0.14f) ? Ink : White;          // 左目
        if (Ell(u, v, 0.38f, 0.22f, 0.24f, 0.28f)) return Ell(u, v, 0.45f, 0.17f, 0.10f, 0.14f) ? Ink : White;           // 右目
        if (Box(u, v, -0.45f, -0.5f, 0.45f, -0.25f)) return (int)Mathf.Floor((u + 0.45f) / 0.15f) % 2 == 0 ? White : Ink; // 歯
        if (Box(u, v, -0.7f, -1f, -0.25f, -0.72f) || Box(u, v, 0.25f, -1f, 0.7f, -0.72f)) return Dim(body, 0.7f);          // 足
        if (Mathf.Abs(u) < 0.9f && v > -0.8f && v < 0.92f && Mathf.Abs(u) + Mathf.Abs(v - 0.05f) < 1.55f) return body;   // 体
        return Clear;
    }

    // フライヤー(オレンジ): 丸い体、大きな一つ目、半透明の羽、触角、針
    static Color Flyer(float u, float v)
    {
        var body = Neon.Orange;
        if (Ell(u, v, 0f, 0f, 0.14f, 0.17f)) return Ink;                                    // 瞳
        if (Ell(u, v, 0f, 0.05f, 0.32f, 0.38f)) return White;                               // 目
        if (Ell(u, v, -0.2f, 0.92f, 0.09f, 0.09f)) return Neon.Yellow;                      // 触角の先
        if (Seg(u, v, 0f, 0.55f, -0.2f, 0.9f, 0.04f)) return Dim(body, 0.7f);               // 触角
        if (Seg(u, v, 0f, -0.55f, 0f, -0.95f, 0.08f)) return Dim(body, 0.6f);               // 針
        if (Ell(u, v, 0f, 0f, 0.62f, 0.62f)) return body;                                   // 体
        if (Ell(u, v, -0.8f, 0.2f, 0.2f, 0.5f) || Ell(u, v, 0.8f, 0.2f, 0.2f, 0.5f))        // 羽
            return new Color(1f, 0.85f, 0.55f, 0.75f);
        return Clear;
    }

    // シューター(紫): ロボット。黄色いバイザー、胸のランプ、右向きの砲身
    static Color Shooter(float u, float v)
    {
        var body = Neon.Purple;
        if (Box(u, v, -0.45f, 0.35f, 0.35f, 0.55f)) return Neon.Yellow;                     // バイザー
        if (Box(u, v, 0.88f, 0.0f, 1.0f, 0.3f)) return Neon.Orange;                         // 砲口の光
        if (Box(u, v, 0.45f, 0.0f, 0.9f, 0.3f)) return new Color(0.35f, 0.3f, 0.45f);       // 砲身
        if (Box(u, v, -0.45f, -0.2f, -0.3f, -0.05f)) return Neon.Cyan;                      // 胸のランプ
        if (Box(u, v, -0.2f, -0.2f, -0.05f, -0.05f)) return Neon.Pink;
        if (Box(u, v, -0.6f, -1f, -0.15f, -0.82f) || Box(u, v, 0.0f, -1f, 0.45f, -0.82f)) return Dim(body, 0.55f); // 足
        if (Box(u, v, -0.7f, -0.85f, 0.5f, 0.8f) && Mathf.Abs(u + 0.1f) + Mathf.Abs(v) < 1.45f) return body;       // 体
        return Clear;
    }

    // チャージャー(緑): 角のある猛牛。背中のトゲ、赤い目つき。右向き
    static Color Charger(float u, float v)
    {
        var body = Neon.Green;
        var cream = new Color(0.95f, 0.95f, 0.78f);
        if (Ell(u, v, 0.66f, 0.2f, 0.12f, 0.12f)) return Ell(u, v, 0.7f, 0.19f, 0.06f, 0.07f) ? Ink : White;   // 目
        if (Seg(u, v, 0.45f, 0.42f, 0.8f, 0.28f, 0.05f)) return Ink;                                           // 眉
        if (Ell(u, v, 0.95f, -0.05f, 0.04f, 0.05f)) return Ink;                                                // 鼻の穴
        if (Seg(u, v, 0.55f, 0.5f, 0.7f, 0.98f, 0.09f) || Seg(u, v, 0.78f, 0.45f, 0.95f, 0.85f, 0.08f)) return cream; // 角
        if (Ell(u, v, 0.58f, 0.05f, 0.4f, 0.42f)) return new Color(0.45f, 1f, 0.65f);                          // 頭
        if (Seg(u, v, -0.6f, 0.45f, -0.5f, 0.85f, 0.07f) || Seg(u, v, -0.3f, 0.5f, -0.2f, 0.9f, 0.07f)
            || Seg(u, v, 0f, 0.5f, 0.1f, 0.85f, 0.07f)) return Dim(body, 0.6f);                                // 背中のトゲ
        if (Box(u, v, -0.7f, -1f, -0.45f, -0.45f) || Box(u, v, -0.25f, -1f, 0f, -0.45f) || Box(u, v, 0.15f, -1f, 0.4f, -0.45f))
            return Dim(body, 0.6f);                                                                            // 足
        if (Ell(u, v, -0.15f, -0.05f, 0.75f, 0.55f)) return body;                                              // 体
        return Clear;
    }

    // ボマー(黄): UFO。ガラスのドーム、中の宇宙人、縁のランプ、爆弾の投下口
    static Color Bomber(float u, float v)
    {
        var body = Neon.Yellow;
        for (int k = -2; k <= 2; k++)                                                       // 縁のランプ
            if (Ell(u, v, k * 0.35f, -0.12f, 0.09f, 0.09f)) return k % 2 == 0 ? Neon.Red : White;
        if (Ell(u, v, 0f, 0.38f, 0.05f, 0.07f)) return Ink;                                 // 宇宙人の瞳
        if (Ell(u, v, 0f, 0.38f, 0.12f, 0.16f)) return Neon.Green;                          // 宇宙人
        if (Ell(u, v, 0f, 0.25f, 0.42f, 0.5f) && v > 0.1f) return new Color(0.6f, 0.9f, 1f, 0.9f);  // ドーム
        if (Ell(u, v, 0f, -0.82f, 0.12f, 0.12f)) return Ink;                                // 落とす爆弾
        if (Box(u, v, -0.25f, -0.75f, 0.25f, -0.4f)) return Dim(body, 0.4f);                // 投下口
        if (Ell(u, v, 0f, -0.12f, 0.98f, 0.34f)) return body;                               // 円盤
        return Clear;
    }

    // ボス(赤): 角の生えた悪魔の顔。黄色く光る目、ぎざぎざの歯(64px)
    static Color Boss(float u, float v)
    {
        var body = Neon.Red;
        var cream = new Color(0.95f, 0.9f, 0.75f);
        if (Ell(u, v, -0.4f, 0.2f, 0.2f, 0.14f) || Ell(u, v, 0.4f, 0.2f, 0.2f, 0.14f))      // 目
            return Ell(u, v, -0.4f, 0.2f, 0.07f, 0.1f) || Ell(u, v, 0.4f, 0.2f, 0.07f, 0.1f) ? Ink : Neon.Yellow;
        if (Seg(u, v, -0.75f, 0.5f, -0.15f, 0.32f, 0.08f) || Seg(u, v, 0.75f, 0.5f, 0.15f, 0.32f, 0.08f)) return Ink;   // 眉
        if (Box(u, v, -0.6f, -0.65f, 0.6f, -0.25f))                                         // 口と歯
            return v > -0.42f && (int)Mathf.Floor((u + 0.6f) / 0.15f) % 2 == 0 ? White : Ink;
        if (Seg(u, v, -0.6f, 0.7f, -0.8f, 1.0f, 0.13f) || Seg(u, v, 0.6f, 0.7f, 0.8f, 1.0f, 0.13f)) return cream;      // 角
        if (Seg(u, v, -0.8f, -0.05f, -0.55f, -0.1f, 0.04f) || Seg(u, v, 0.8f, -0.05f, 0.55f, -0.1f, 0.04f))
            return Dim(body, 0.5f);                                                         // 頬の模様
        if (Box(u, v, -0.92f, -0.95f, 0.92f, 0.78f) && Mathf.Abs(u) + Mathf.Abs(v) < 1.8f) return body;               // 顔
        return Clear;
    }
}
#endif
