using UnityEngine;

/// <summary>
/// 弾。プレイヤーと敵の両方が使う。
/// プレハブ構成: SpriteRenderer + CircleCollider2D(トリガー) + Rigidbody2D(Kinematic) + このスクリプト。
/// </summary>
public class Bullet : MonoBehaviour
{
    float damage;       // 当たったときのダメージ
    bool fromPlayer;    // true: プレイヤーの弾(敵に当たる) / false: 敵の弾(プレイヤーに当たる)
    int pierce;         // 残り貫通回数

    public bool FromPlayer => fromPlayer;   // プレイヤーの弾か(剣で斬れるのは敵の弾だけ、の判定に使う)
    public Enemy Owner { get; private set; }   // この弾を撃った敵(敵が倒れたら、その敵の弾を消すために覚えておく)

    /// <summary>弾を消す(小さな火花つき)。敵が倒れたときに、その敵が撃った弾を片付けるのに使う。</summary>
    public void Vanish()
    {
        Particle.Burst(transform.position, GetComponent<SpriteRenderer>().color, 4, 3f, 0.12f);
        Destroy(gameObject);
    }

    /// <summary>弾を生成して発射する。</summary>
    public static Bullet Spawn(Vector2 pos, Vector2 dir, float speed, float damage, bool fromPlayer, Color color, float size = 0.3f, int pierce = 0, Enemy owner = null)
    {
        var b = Instantiate(GameManager.I.bulletPrefab, pos, Quaternion.identity);
        b.transform.localScale = Vector3.one * size;
        b.GetComponent<SpriteRenderer>().color = color;
        b.GetComponent<Rigidbody2D>().linearVelocity = dir.normalized * speed;
        b.damage = damage;
        b.fromPlayer = fromPlayer;
        b.pierce = pierce;
        b.Owner = owner;

        // 弾の後ろに、色付きの尾を引かせる(だんだん細く、透明になる)
        var trail = b.gameObject.AddComponent<TrailRenderer>();
        trail.sharedMaterial = Fx.SpriteMat;
        trail.time = 0.16f;
        trail.startWidth = size * 0.9f;
        trail.endWidth = 0f;
        trail.startColor = color;
        trail.endColor = new Color(color.r, color.g, color.b, 0f);
        trail.minVertexDistance = 0.1f;
        trail.sortingOrder = 5;

        Destroy(b.gameObject, 2.5f);   // 2.5秒で自動消滅
        return b;
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        // トリガー(部屋の判定領域など)と、下から通り抜けられる足場は無視する
        if (other.isTrigger || other.usedByEffector) return;

        var h = other.GetComponentInParent<Health>();
        if (h != null)
        {
            // 味方(同じ陣営)や死亡済みの相手には当たらない
            if (h.isPlayer == fromPlayer || h.Dead) return;
            // ダメージが通り、かつ貫通回数が残っていれば弾は消えずに進み続ける
            if (h.TakeDamage(damage) && pierce-- > 0) return;
        }
        // 壁・ドア・敵などに当たったら火花を出して消える
        // 着弾: 火花を飛ばし、小さな輪を出す
        var col = GetComponent<SpriteRenderer>().color;
        Audio.Sfx("impact", 0.35f);
        Particle.Burst(transform.position, col, 6, 5f, 0.14f);
        RingFx.Spawn(transform.position, col, 0.7f, 0.18f, 0.12f);
        Destroy(gameObject);
    }
}
