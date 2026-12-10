using System;
using UnityEngine;

/// <summary>
/// 体力コンポーネント。プレイヤーにも敵にも付ける。
/// ダメージ処理、無敵時間、被弾時の白点滅、死亡イベントを担当する。
/// </summary>
public class Health : MonoBehaviour
{
    public float max = 3f;          // 最大体力
    public float current = 3f;      // 現在の体力(開始時に max と同じになる)
    public bool isPlayer;           // プレイヤー陣営か(弾の当たり判定の敵味方判定に使う)
    [Tooltip("ダメージを受けた後の無敵時間(秒)")]
    public float invulnTime;
    [Tooltip("被弾した瞬間に全スプライトへ乗せる色。色付きのスプライトでは白だと変化が見えないので、敵は赤にする")]
    public Color flashColor = Color.white;

    public bool Dead { get; private set; }                              // 死亡済みか
    public bool Invulnerable => Time.time < invulnUntil;                // 無敵中か
    public event Action<float> Damaged;                                 // ダメージを受けた時に通知(引数はダメージ量)

    /// <summary>どの体力でもダメージを受けた時に通知される(テストプレイのダメージ計測用)。</summary>
    public static event Action<Health, float> AnyDamaged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { AnyDamaged = null; }
    public event Action Died;                                           // 死亡した時に通知

    float invulnUntil, flashUntil;     // 無敵の終了時刻 / 白点滅の終了時刻
    SpriteRenderer[] rends;            // 点滅対象(自分と子の全スプライト)
    Color[] saved;                     // 点滅前の色(元に戻すため)
    bool flashing;

    // 体力が未設定(0以下)のときだけ最大値で初期化する。
    // (ステージをまたいで引き継いだHPを、Awake の順序によって上書きしないため)
    void Awake() { if (current <= 0f) current = max; }

    /// <summary>指定秒数だけ無敵にする(すでに長い無敵があればそちらを優先)。</summary>
    public void Invuln(float t) => invulnUntil = Mathf.Max(invulnUntil, Time.time + t);

    /// <summary>ダメージを与える。実際にダメージが入ったら true。</summary>
    public bool TakeDamage(float dmg)
    {
        if (Dead || Invulnerable) return false;
        current -= dmg;
        if (invulnTime > 0f) Invuln(invulnTime);
        Flash();
        Damaged?.Invoke(dmg);
        AnyDamaged?.Invoke(this, dmg);
        if (current <= 0f)
        {
            current = 0f;
            Dead = true;
            Died?.Invoke();
        }
        return true;
    }

    /// <summary>体力を回復する(最大値を超えない)。</summary>
    public void Heal(float amount) => current = Mathf.Min(max, current + amount);

    // 被弾時に全スプライトを一瞬白くする
    void Flash()
    {
        flashUntil = Time.time + 0.08f;
        if (flashing) return;                              // すでに点滅中なら終了時刻だけ延長
        rends = GetComponentsInChildren<SpriteRenderer>();
        saved = new Color[rends.Length];
        for (int i = 0; i < rends.Length; i++)
        {
            saved[i] = rends[i].color;
            rends[i].color = flashColor;
        }
        flashing = true;
    }

    void Update()
    {
        // 点滅時間が終わったら元の色に戻す
        if (flashing && Time.time >= flashUntil)
        {
            for (int i = 0; i < rends.Length; i++)
                if (rends[i] != null) rends[i].color = saved[i];
            flashing = false;
        }
    }
}
