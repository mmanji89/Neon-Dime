using UnityEngine;

/// <summary>演出(エフェクト)で共有するもの。</summary>
public static class Fx
{
    static Material mat;

    /// <summary>線(リング・弾の軌跡)の描画に使う、スプライト用の標準マテリアル。</summary>
    public static Material SpriteMat
    {
        get
        {
            if (mat == null) mat = new Material(Shader.Find("Sprites/Default"));
            return mat;
        }
    }
}

/// <summary>
/// 広がりながら消えていく輪(衝撃波)。爆発・テレポート・部屋クリア・アイテム取得などで使う。
/// ヒットストップやスローモーション中も止まらないよう、実時間(unscaled)で動く。
/// </summary>
public class RingFx : MonoBehaviour
{
    const int Points = 48;

    LineRenderer lr;
    Vector3 center;
    float t, life, maxRadius, width;
    Color color;

    /// <summary>pos を中心に、maxRadius まで広がる輪を出す。</summary>
    public static RingFx Spawn(Vector2 pos, Color color, float maxRadius = 3f, float life = 0.4f, float width = 0.3f)
    {
        var go = new GameObject("Ring");
        var r = go.AddComponent<RingFx>();
        r.lr = go.AddComponent<LineRenderer>();
        r.lr.sharedMaterial = Fx.SpriteMat;
        r.lr.useWorldSpace = true;
        r.lr.loop = true;
        r.lr.positionCount = Points;
        r.lr.sortingOrder = 9;
        r.center = pos;
        r.color = color;
        r.maxRadius = maxRadius;
        r.life = life;
        r.width = width;
        r.Apply(0f);
        return r;
    }

    void Update()
    {
        t += Time.unscaledDeltaTime;
        if (t >= life) { Destroy(gameObject); return; }
        Apply(t / life);
    }

    // k: 0(出現直後)〜1(消える直前)。最初は勢いよく広がり、だんだんゆっくりに。線は細く、透明になる
    void Apply(float k)
    {
        float radius = maxRadius * (1f - (1f - k) * (1f - k));
        for (int i = 0; i < Points; i++)
        {
            float a = i * Mathf.PI * 2f / Points;
            lr.SetPosition(i, center + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius);
        }
        lr.widthMultiplier = width * (1f - k);
        var c = new Color(color.r, color.g, color.b, 1f - k);
        lr.startColor = c;
        lr.endColor = c;
    }
}

/// <summary>タイトル・リザルト画面の背景に使う、OnGUI で描く光の粒。</summary>
public static class GuiFx
{
    static readonly Color[] Palette = { Neon.Cyan, Neon.Pink, Neon.Purple, Neon.Yellow, Neon.Green };

    /// <summary>
    /// 画面全体にただよう四角い光の粒を描く(OnGUI の中で呼ぶ)。
    /// rising が true なら下から上へ昇り、false なら上から下へ降る(紙吹雪)。
    /// 粒の位置は番号と時間から計算するので、状態を持たない。
    /// </summary>
    public static void Drift(float width, float height, float time, int count, bool rising, float speedMul = 1f)
    {
        var old = GUI.color;
        for (int i = 0; i < count; i++)
        {
            float h1 = Frac(Mathf.Sin(i * 12.9898f) * 43758.5453f);
            float h2 = Frac(Mathf.Sin(i * 78.233f) * 12345.678f);
            float h3 = Frac(Mathf.Sin(i * 39.346f) * 9876.54f);

            float p = Frac(h3 + time * (0.05f + 0.15f * h2) * speedMul);          // 進み具合 0〜1
            float y = rising ? height * (1f - p) : height * p;
            float x = width * h1 + Mathf.Sin(time * (0.5f + h2) + i) * 30f;        // ゆらゆら横にゆれる
            float size = 4f + 10f * h3;

            var c = Palette[i % Palette.Length];
            c.a = 0.25f + 0.5f * h2;
            GUI.color = c;
            GUI.DrawTexture(new Rect(x, y, size, size), Texture2D.whiteTexture);
        }
        GUI.color = old;
    }

    static float Frac(float v) => v - Mathf.Floor(v);
}
