using UnityEngine;

/// <summary>
/// 演出用の小さな粒子。GameManager.particlePrefab から生成され、
/// 少し飛んでフェードアウトしたら自動で消える。
/// </summary>
public class Particle : MonoBehaviour
{
    Vector2 vel;            // 現在の速度
    float life, t;          // 寿命 / 経過時間
    float startSize;        // 生成時の大きさ(徐々に縮む)
    SpriteRenderer sr;
    Color color;

    /// <summary>pos を中心に count 個の粒子を放射状に飛ばす。</summary>
    public static void Burst(Vector2 pos, Color color, int count, float speed = 6f, float size = 0.22f)
    {
        var prefab = GameManager.I.particlePrefab;
        for (int i = 0; i < count; i++)
        {
            var p = Instantiate(prefab, pos, Quaternion.identity);
            p.Launch(color, size * Random.Range(0.5f, 1.3f),
                Random.insideUnitCircle.normalized * Random.Range(0.3f, 1f) * speed,   // ランダムな方向と速さ
                Random.Range(0.3f, 0.6f));                                              // ランダムな寿命
        }
    }

    // 生成直後の初期設定
    void Launch(Color c, float size, Vector2 velocity, float lifetime)
    {
        sr = GetComponent<SpriteRenderer>();
        color = c; startSize = size; vel = velocity; life = lifetime;
        transform.localScale = Vector3.one * size;
        sr.color = c;
    }

    void Update()
    {
        t += Time.deltaTime;
        if (t >= life) { Destroy(gameObject); return; }

        transform.position += (Vector3)(vel * Time.deltaTime);
        vel *= 1f - 3f * Time.deltaTime;                 // 空気抵抗で減速

        float k = 1f - t / life;                         // 1→0 に減る
        sr.color = new Color(color.r, color.g, color.b, k);          // だんだん透明に
        transform.localScale = Vector3.one * startSize * k;          // だんだん小さく
    }
}
