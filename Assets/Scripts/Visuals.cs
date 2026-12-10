using UnityEngine;

/// <summary>
/// ネオン調のカラーパレット。実行時に色を変えるコード(弾の色など)で使う。
/// </summary>
public static class Neon
{
    public static readonly Color Cyan = new Color(0.20f, 0.95f, 1.00f);
    public static readonly Color Pink = new Color(1.00f, 0.25f, 0.65f);
    public static readonly Color Purple = new Color(0.65f, 0.35f, 1.00f);
    public static readonly Color Yellow = new Color(1.00f, 0.90f, 0.25f);
    public static readonly Color Orange = new Color(1.00f, 0.55f, 0.15f);
    public static readonly Color Green = new Color(0.30f, 1.00f, 0.55f);
    public static readonly Color Red = new Color(1.00f, 0.20f, 0.30f);

    /// <summary>色を暗くする(k=0〜1 で明るさの倍率。アルファは1固定)。</summary>
    public static Color Dim(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1f);
}

/// <summary>ちょっとした数学ヘルパー。</summary>
public static class Visuals
{
    /// <summary>2Dベクトルを degrees 度だけ反時計回りに回転させる。</summary>
    public static Vector2 Rotate(Vector2 v, float degrees)
    {
        float r = degrees * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }
}
