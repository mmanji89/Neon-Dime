using UnityEngine;

/// <summary>
/// 部屋をクリアしたときに出るテレポーターの見た目(床の光る台と、上に伸びる光の柱)。
/// テレポート自体は、マップ(Mキー)でこの部屋をクリックすると行われる。ここは見た目と演出だけ。
/// 専用のプレハブやスプライトは使わず、プレイヤーの銃身の四角いスプライトを伸ばして作る。
/// </summary>
public class TeleportPad : MonoBehaviour
{
    SpriteRenderer beam;        // 光の柱
    float seed, nextSpark;

    /// <summary>pos(ワールド座標。床の上)にテレポーターを作る。</summary>
    public static TeleportPad Create(Transform parent, Vector2 pos, Sprite square)
    {
        var go = new GameObject("Teleporter");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;

        // 床の台
        var pad = new GameObject("Pad");
        pad.transform.SetParent(go.transform, false);
        pad.transform.localPosition = new Vector3(0f, 0.09f, 0f);
        pad.transform.localScale = new Vector3(1.8f, 0.18f, 1f);
        var padSr = pad.AddComponent<SpriteRenderer>();
        padSr.sprite = square; padSr.color = Neon.Cyan; padSr.sortingOrder = 3;

        // 光の柱(半透明。脈打つ)
        var b = new GameObject("Beam");
        b.transform.SetParent(go.transform, false);
        b.transform.localPosition = new Vector3(0f, 1.4f, 0f);
        b.transform.localScale = new Vector3(1.3f, 2.6f, 1f);
        var beamSr = b.AddComponent<SpriteRenderer>();
        beamSr.sprite = square; beamSr.color = new Color(Neon.Cyan.r, Neon.Cyan.g, Neon.Cyan.b, 0.2f); beamSr.sortingOrder = 2;

        var tp = go.AddComponent<TeleportPad>();
        tp.beam = beamSr;
        tp.seed = Random.value * 6f;
        return tp;
    }

    void Update()
    {
        // 柱をゆっくり明滅させる
        float a = 0.15f + 0.12f * (0.5f + 0.5f * Mathf.Sin(Time.time * 3f + seed));
        beam.color = new Color(Neon.Cyan.r, Neon.Cyan.g, Neon.Cyan.b, a);

        // ときどき光の粒を出す
        if (Time.time >= nextSpark)
        {
            nextSpark = Time.time + 0.25f;
            Particle.Burst((Vector2)transform.position + new Vector2(Random.Range(-0.7f, 0.7f), 0.3f), Neon.Cyan, 1, 1.5f, 0.15f);
        }
    }
}
