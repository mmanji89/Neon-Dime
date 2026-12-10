using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>敵の種類。種類ごとに動きが違う。</summary>
public enum EnemyKind
{
    Walker,    // 地面を歩いてプレイヤーに近づく(時々ジャンプ)
    Flyer,     // 宙に浮いてふわふわ近づく
    Shooter,   // 一定の距離を保って弾を撃つ
    Charger,   // 予備動作のあと、プレイヤーに向かって一直線に突進する
    Bomber,    // プレイヤーの頭上に陣取って、真下へ爆弾(弾)を落とす
    Boss,      // 大型。ゆっくり近づき、弾幕を撃つ
}

/// <summary>
/// 敵。プレハブ構成: Rigidbody2D + Collider2D + Health + このスクリプト、
/// 子に "Visual"(SpriteRenderer。種類ごとの専用スプライト)。体力・速度などはプレハブのインスペクターで調整する。
/// </summary>
public class Enemy : MonoBehaviour
{
    /// <summary>敵が倒された時に発行されるイベント(RoomController が購読して残数を数える)。</summary>
    public static event Action<Enemy> Killed;
    /// <summary>現在のボス(ボスHPバー表示用)。いなければ null。</summary>
    public static Enemy Boss;

    // ドメインリロード無効の設定でも、再生開始時にstaticを初期化する
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Killed = null; Boss = null; Frozen = false; BossTypeOverride = 0; }

    /// <summary>
    /// 0 以外なら、ボスの種類(1 デーモン / 2 ハイブ / 3 タイラント)をステージではなくこの値で決める。
    /// テストプレイで、好きなボスを出すために使う。通常のゲームでは 0 のまま。
    /// </summary>
    public static int BossTypeOverride;

    /// <summary>true の間、全ての敵が動かず攻撃もしない(テストプレイで的として使うため)。</summary>
    public static bool Frozen;

    [Header("ステータス(プレハブで調整)")]
    public EnemyKind kind;
    public float speed = 3.5f;          // 移動速度(Charger は通常時の速さではなく、突進の速さの目安)
    public float shotInterval = 1.8f;   // 攻撃間隔(Shooter / Bomber / Boss)
    public float contactDamage = 1f;    // 体当たりのダメージ
    public int coinDrop = 2;            // 倒した時に落とすクリスタル数
    [Tooltip("被弾・出現・死亡のパーティクルの色(スプライトは白で表示するので別に持つ)")]
    public Color fxColor = Color.white;

    public Health Hp { get; private set; }

    // Charger の行動の段階
    enum ChargeState { Idle, Windup, Dash, Recover }

    Rigidbody2D rb;
    SpriteRenderer rend;
    Color baseColor;                // スプライトの本来の色(通常は白)
    float nextShot;                 // 次に攻撃する時刻
    float activeAt;                 // この時刻まで行動しない(出現演出中)
    float seed;                     // Flyer / Bomber の揺れ方をずらす乱数
    int pattern;                    // Boss の攻撃パターン番号

    // ボス専用の状態
    int bossType = 1;               // 1 デーモン / 2 ハイブ / 3 タイラント(ステージ番号と同じ)
    int bossPhase;                  // 0 通常 / 1 予備動作(点滅) / 2 実行中(急降下・ジャンプ)
    float phaseUntil;               // いまの段階が終わる時刻
    float spiralUntil, spiralNext, spiralAngle;   // 渦巻き弾・十字弾幕: 撃ち続ける期限 / 次に撃つ時刻 / 現在の角度
    float rainUntil, rainNext;      // 弾の雨: 降らせ続ける期限 / 次に降らせる時刻
    Vector2 diveDir;                // ハイブの急降下の向き
    RoomController room;            // ボスのいる部屋
    List<Collider2D> platforms;     // 部屋の薄い足場(タイラントの踏みつけ中だけ、すり抜ける)
    bool stompFalling;              // 踏みつけのジャンプで、落下が始まったか
    bool revealed;                  // 出現演出が終わったか

    ChargeState chargeState = ChargeState.Idle;   // Charger の現在の段階
    float stateUntil;                             // 段階が終わる時刻
    float dashDir = 1f;                           // 突進の向き(+1 右 / -1 左)

    /// <summary>敵を指定位置に出現させる。</summary>
    public static Enemy Spawn(Enemy prefab, Vector2 pos, Transform parent)
    {
        var e = Instantiate(prefab, pos, Quaternion.identity, parent);
        Particle.Burst(pos, e.fxColor, 10, 5f, 0.2f);   // 出現エフェクト
        Audio.Sfx("spawn", 0.4f);
        return e;
    }

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        Hp = GetComponent<Health>();
        rend = GetComponentInChildren<SpriteRenderer>();

        // ステージが進むほど敵は硬くなる(ステージ1: x1.0 → ステージ2: x1.35 → ステージ3: x1.7)
        int stage = RunData.Stage;
        Hp.max *= 1f + 0.35f * (stage - 1);
        Hp.current = Hp.max;

        // ボスはステージごとに別の敵になる(見た目・大きさ・動き・攻撃が違う)
        if (kind == EnemyKind.Boss) SetupBoss(stage);
        baseColor = rend.color;
        // 出現直後は半透明にして「まだ攻撃してこない」ことを示す
        rend.color = new Color(baseColor.r, baseColor.g, baseColor.b, 0.3f);

        seed = UnityEngine.Random.value * 10f;
        activeAt = Time.time + 0.7f;
        nextShot = Time.time + (kind == EnemyKind.Boss ? 2f : 1.2f);
        stateUntil = Time.time + 1f;
        Hp.Invuln(0.7f);                                  // 出現演出中は無敵
        Hp.flashColor = new Color(1f, 0.35f, 0.35f);      // 被弾時は赤く光る(白いスプライトでも色が変わって見える)
        Hp.Damaged += _ => Particle.Burst(transform.position, fxColor, 6, 6f, 0.17f); // 被弾火花
        Hp.Died += Die;
        if (kind == EnemyKind.Boss) Boss = this;
    }

    // ボスの種類(1〜3 = ステージ番号)ごとに、見た目・大きさ・速さ・重力などを設定する
    void SetupBoss(int stage)
    {
        bossType = Mathf.Clamp(BossTypeOverride > 0 ? BossTypeOverride : stage, 1, 3);
        room = GetComponentInParent<RoomController>();     // ボスが出た部屋(弾の雨の範囲や、床の高さに使う)
        var box = GetComponent<BoxCollider2D>();

        // タイラントの踏みつけ用: 部屋にある薄い足場の当たり判定を集めておく
        if (bossType == 3 && room != null)
        {
            platforms = new List<Collider2D>();
            foreach (var eff in room.GetComponentsInChildren<PlatformEffector2D>())
            {
                var pc = eff.GetComponent<Collider2D>();
                if (pc != null) platforms.Add(pc);
            }
        }

        // 専用のスプライトに差し替える(ボス1は、プレハブの絵=デーモンのまま)
        if (bossType > 1)
        {
            var sprite = Resources.Load<Sprite>("Bosses/Boss_" + bossType);
            if (sprite != null) rend.sprite = sprite;
        }

        switch (bossType)
        {
            case 2: // ハイブ: 空を飛ぶ。やや小さく素早い
                rb.gravityScale = 0f;
                SetBossSize(box, new Vector2(2.6f, 2.6f), 3.6f);
                speed = 5f; shotInterval = 1.6f; contactDamage = 2f;
                fxColor = Neon.Orange;
                break;

            case 3: // タイラント: 地上の重量級。大きくて遅いが、攻撃が広範囲
                SetBossSize(box, new Vector2(3.2f, 3.8f), 4f);
                speed = 1.6f; shotInterval = 2.4f; contactDamage = 2f;
                fxColor = Neon.Purple;
                transform.position += Vector3.up * 0.4f;   // 背が高いので、床にめり込まないよう少し上に出す
                break;

            default: // デーモン: プレハブの設定のまま(speed 2、間隔 2.2 など)
                break;
        }
    }

    // タイラントの踏みつけ中だけ、部屋の薄い足場(一方通行の足場)との衝突を無効にする。
    // こうすると、足場の上からでもすり抜けて、いちばん下の床まで落ちる
    void SetPlatformIgnore(bool ignore)
    {
        var mine = GetComponent<Collider2D>();
        if (mine == null || platforms == null) return;
        foreach (var c in platforms)
            if (c != null) Physics2D.IgnoreCollision(mine, c, ignore);
    }

    // ボスの当たり判定と見た目の大きさを変える(当たり判定 colSize、見た目の高さ visualHeight は正方形の絵を前提に等倍)
    void SetBossSize(BoxCollider2D box, Vector2 colSize, float visualSize)
    {
        if (box != null) box.size = colSize;
        rend.transform.localScale = new Vector3(visualSize, visualSize, 1f);
    }

    void Update()
    {
        // 出現演出が終わったら色を元に戻す
        if (!revealed && Time.time >= activeAt)
        {
            revealed = true;
            rend.color = baseColor;
        }
    }

    void FixedUpdate()
    {
        // 出現演出中は動かない
        if (Time.time < activeAt)
        {
            rb.linearVelocity = Vector2.zero;
            return;
        }

        // AI停止中: その場に留まる(重力のある敵は落下だけする)
        if (Frozen)
        {
            bool flying = kind == EnemyKind.Flyer || kind == EnemyKind.Bomber;
            rb.linearVelocity = new Vector2(0f, flying ? 0f : rb.linearVelocity.y);
            return;
        }

        // プレイヤーがいない/死亡後は横移動だけ止める
        var p = GameManager.I.Hero;
        if (p == null || p.Health.Dead)
        {
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            return;
        }

        Vector2 pos = rb.position;
        Vector2 d = (Vector2)p.transform.position - pos;   // 自分→プレイヤーのベクトル
        float dir = Mathf.Sign(d.x);                       // プレイヤーが右なら+1、左なら-1
        float vy = rb.linearVelocity.y;

        // スプライトは右向きで描いてあるので、プレイヤーが左にいれば左右反転する
        // (Charger は突進中は向きを変えない)
        if (kind != EnemyKind.Charger || chargeState == ChargeState.Idle || chargeState == ChargeState.Windup)
            rend.flipX = dir < 0f;

        switch (kind)
        {
            case EnemyKind.Walker:
                // プレイヤーへ向かって歩く。プレイヤーが上にいるとたまにジャンプ
                rb.linearVelocity = new Vector2(dir * speed, vy);
                if (Mathf.Abs(vy) < 0.05f && d.y > 2f && UnityEngine.Random.value < 0.03f)
                    rb.linearVelocity = new Vector2(dir * speed, 15f);
                break;

            case EnemyKind.Flyer:
                // プレイヤーへ向かって飛ぶ。上下にサイン波で揺れる
                Vector2 desired = d.normalized * speed + new Vector2(0f, Mathf.Sin(Time.time * 3f + seed) * 2f);
                rb.linearVelocity = Vector2.Lerp(rb.linearVelocity, desired, 4f * Time.fixedDeltaTime);
                break;

            case EnemyKind.Shooter:
                // 遠すぎれば近づき、近すぎれば離れ、ちょうどいい距離なら止まって撃つ
                float ax = Mathf.Abs(d.x);
                float vx = ax > 9f ? dir * speed : (ax < 5f ? -dir * speed : 0f);
                rb.linearVelocity = new Vector2(vx, vy);
                if (Time.time >= nextShot && d.magnitude < 16f)
                {
                    nextShot = Time.time + shotInterval;
                    Shoot(pos, d, 9f, 1f, Neon.Purple, 0.4f);
                    Audio.Sfx("enemy_shoot", 0.5f);
                }
                break;

            case EnemyKind.Charger:
                UpdateCharger(dir, vy);
                break;

            case EnemyKind.Bomber:
                UpdateBomber(pos, p.transform.position);
                break;

            case EnemyKind.Boss:
                // ボスはステージごとに別の敵(見た目も攻撃も違う)。bossType = 1, 2, 3
                if (bossType == 1) UpdateDemon(pos, d, dir, vy);
                else if (bossType == 2) UpdateHive(pos, p.transform.position, d, vy);
                else UpdateTyrant(pos, d, dir, vy);
                break;
        }
    }

    // ==================================================================
    // ボス 3 体。どれも Awake で bossType(= ステージ番号)を決め、専用の見た目・大きさ・動きになる
    //   1: ネオンデーモン(赤)  地上を歩く。リング弾 と 扇状弾 を交互に撃つ
    //   2: ハイブ(オレンジ)    空を飛ぶ。回転する渦巻き弾 / 狙い撃ち / 急降下の体当たり
    //   3: タイラント(紫)      重い地上型。ジャンプ踏みつけ(衝撃波) / 天井から弾の雨 / 回転する十字弾幕
    // ==================================================================

    // 敵の弾を撃つ。誰が撃った弾か(owner = this)を弾に覚えさせて、この敵が倒れたときに消せるようにする
    void Shoot(Vector2 pos, Vector2 dir, float speed, float damage, Color color, float size) =>
        Bullet.Spawn(pos, dir, speed, damage, false, color, size, 0, this);

    // 予備動作の点滅(赤と通常色を交互に)。攻撃が来る合図
    void Telegraph() => rend.color = ((int)(Time.time * 14f) % 2 == 0) ? new Color(1f, 0.4f, 0.4f) : baseColor;

    // ----- ボス1: ネオンデーモン。ゆっくり近づきつつ、2種類の攻撃を交互に行う -----
    void UpdateDemon(Vector2 pos, Vector2 d, float dir, float vy)
    {
        rb.linearVelocity = new Vector2(dir * speed, vy);
        if (Time.time < nextShot) return;

        nextShot = Time.time + shotInterval;
        pattern++;
        Audio.Sfx("enemy_shoot", 0.9f, 0.6f);   // ボスの攻撃音(低め)
        if (pattern % 2 == 0)
        {
            // 攻撃A: 全方位に14発のリング弾
            float off = UnityEngine.Random.value * 360f;
            for (int i = 0; i < 14; i++)
                Shoot(pos, Visuals.Rotate(Vector2.right, off + i * (360f / 14f)), 7f, 1f, Neon.Red, 0.45f);
        }
        else
        {
            // 攻撃B: プレイヤーに向けて5発の扇状弾
            for (int i = -2; i <= 2; i++)
                Shoot(pos, Visuals.Rotate(d, i * 10f), 11f, 1f, Neon.Orange, 0.45f);
        }
    }

    // ----- ボス2: ハイブ。プレイヤーの頭上を飛び回り、渦巻き弾 → 狙い撃ち → 急降下 を繰り返す -----
    void UpdateHive(Vector2 pos, Vector2 playerPos, Vector2 d, float vy)
    {
        // 渦巻き弾: 撃っている間(spiralUntil まで)、角度をずらしながら連射し続ける
        if (Time.time < spiralUntil && Time.time >= spiralNext)
        {
            spiralNext = Time.time + 0.07f;
            spiralAngle += 23f;
            Shoot(pos, Visuals.Rotate(Vector2.right, spiralAngle), 8f, 1f, Neon.Orange, 0.42f);
            Shoot(pos, Visuals.Rotate(Vector2.right, spiralAngle + 180f), 8f, 1f, Neon.Yellow, 0.42f);   // 反対側にも1発(2本の渦)
        }

        switch (bossPhase)
        {
            case 0: // 通常: プレイヤーの頭上をゆらゆら飛ぶ
            {
                Vector2 target = new Vector2(playerPos.x + Mathf.Sin(Time.time * 1.3f + seed) * 5f, playerPos.y + 4f);
                Vector2 desired = Vector2.ClampMagnitude((target - pos) * 1.5f, speed);
                rb.linearVelocity = Vector2.Lerp(rb.linearVelocity, desired, 3f * Time.fixedDeltaTime);

                if (Time.time >= nextShot)
                {
                    pattern++;
                    int mode = pattern % 3;
                    Audio.Sfx("enemy_shoot", 0.9f, 0.7f);
                    if (mode == 0)
                    {
                        spiralUntil = Time.time + 1.6f;                       // 攻撃A: 1.6秒間、渦巻き弾
                        nextShot = Time.time + 2.4f;
                    }
                    else if (mode == 1)
                    {
                        for (int i = -3; i <= 3; i++)                         // 攻撃B: プレイヤーへ7発の扇状弾
                            Shoot(pos, Visuals.Rotate(d, i * 11f), 12f, 1f, Neon.Yellow, 0.45f);
                        nextShot = Time.time + shotInterval;
                    }
                    else
                    {
                        bossPhase = 1;                                        // 攻撃C: 急降下(まず予備動作)
                        phaseUntil = Time.time + 0.6f;
                        nextShot = Time.time + 3f;
                    }
                }
                break;
            }
            case 1: // 急降下の予備動作: その場で止まって赤く点滅
                rb.linearVelocity = Vector2.Lerp(rb.linearVelocity, Vector2.zero, 8f * Time.fixedDeltaTime);
                Telegraph();
                if (Time.time >= phaseUntil)
                {
                    bossPhase = 2;
                    phaseUntil = Time.time + 0.7f;
                    diveDir = d.normalized;
                    rend.color = baseColor;
                    Audio.Sfx("dash", 0.9f, 0.6f);
                }
                break;

            case 2: // 急降下: プレイヤーの位置めがけて一直線に突っ込む(体当たりが痛い)
                rb.linearVelocity = diveDir * 17f;
                Particle.Burst(pos, fxColor, 1, 2f, 0.3f);
                if (Time.time >= phaseUntil) bossPhase = 0;
                break;
        }
    }

    // ----- ボス3: タイラント。ゆっくり歩き、踏みつけ → 弾の雨 → 十字弾幕 を繰り返す -----
    void UpdateTyrant(Vector2 pos, Vector2 d, float dir, float vy)
    {
        // 弾の雨: 撃っている間(rainUntil まで)、部屋の天井近くのランダムな位置から弾を降らせる
        if (Time.time < rainUntil && Time.time >= rainNext && room != null)
        {
            rainNext = Time.time + 0.14f;
            var b = room.zone.bounds;
            Vector2 from = new Vector2(UnityEngine.Random.Range(b.min.x + 1f, b.max.x - 1f), b.max.y - 0.6f);
            Shoot(from, Vector2.down, 9f, 1f, Neon.Purple, 0.5f);
        }

        // 十字弾幕: 撃っている間、4方向の弾を、角度をずらしながら連射する
        if (Time.time < spiralUntil && Time.time >= spiralNext)
        {
            spiralNext = Time.time + 0.13f;
            spiralAngle += 12f;
            for (int k = 0; k < 4; k++)
                Shoot(pos, Visuals.Rotate(Vector2.right, spiralAngle + k * 90f), 7f, 1f, Neon.Red, 0.45f);
        }

        switch (bossPhase)
        {
            case 0: // 通常: ゆっくり近づく
                rb.linearVelocity = new Vector2(dir * speed, vy);
                if (Time.time >= nextShot)
                {
                    pattern++;
                    int mode = pattern % 3;
                    Audio.Sfx("enemy_shoot", 1f, 0.5f);
                    if (mode == 0)
                    {
                        bossPhase = 1;                                        // 攻撃A: ジャンプ踏みつけ(まず屈んで予備動作)
                        phaseUntil = Time.time + 0.7f;
                        nextShot = Time.time + 3.2f;
                    }
                    else if (mode == 1)
                    {
                        rainUntil = Time.time + 2.2f;                         // 攻撃B: 2.2秒間、天井から弾の雨
                        nextShot = Time.time + 3f;
                    }
                    else
                    {
                        spiralUntil = Time.time + 2f;                         // 攻撃C: 2秒間、回転する十字弾幕
                        nextShot = Time.time + 3f;
                    }
                }
                break;

            case 1: // 踏みつけの予備動作: 止まって赤く点滅
                rb.linearVelocity = new Vector2(0f, vy);
                Telegraph();
                if (Time.time >= phaseUntil)
                {
                    bossPhase = 2;
                    phaseUntil = Time.time + 0.25f;                           // 念のための時間切れ判定の基準
                    rend.color = baseColor;
                    stompFalling = false;
                    SetPlatformIgnore(true);                                  // 足場をすり抜けて、いちばん下の床まで落ちる
                    rb.linearVelocity = new Vector2(dir * 6f, 23f);           // プレイヤーの方へ高くジャンプ
                    Audio.Sfx("jump", 1f, 0.5f);
                }
                break;

            case 2: // 空中: いちばん下の床に着地したら、床を走る衝撃波を左右に出す
                if (vy < -3f) stompFalling = true;                            // 落下が始まった(上昇の頂点で着地と誤判定しないため)
                if (Time.time > phaseUntil + 4f)                              // 万一いつまでも着地しない場合は、攻撃を打ち切る
                {
                    SetPlatformIgnore(false);
                    bossPhase = 0;
                }
                else if (stompFalling && Mathf.Abs(vy) < 0.5f)
                {
                    SetPlatformIgnore(false);                                 // 足場の当たり判定を元に戻す
                    bossPhase = 0;
                    float floorY = room != null ? room.zone.bounds.min.y + 0.4f : pos.y - 1.5f;
                    Shoot(new Vector2(pos.x, floorY), Vector2.right, 10f, 1f, Neon.Orange, 0.8f);
                    Shoot(new Vector2(pos.x, floorY), Vector2.left, 10f, 1f, Neon.Orange, 0.8f);
                    Particle.Burst(new Vector2(pos.x, floorY), fxColor, 30, 9f, 0.25f);
                    RingFx.Spawn(new Vector2(pos.x, floorY), fxColor, 6f, 0.5f, 0.4f);
                    GameManager.I.Shake(0.6f);
                    Audio.Sfx("land", 1f, 0.5f);
                }
                break;
        }
    }

    // Charger: 待機(プレイヤーの方を向く) → 予備動作(赤く点滅) → 突進 → 硬直 → 待機 ... を繰り返す
    void UpdateCharger(float dirToPlayer, float vy)
    {
        switch (chargeState)
        {
            case ChargeState.Idle:
                rb.linearVelocity = new Vector2(0f, vy);
                if (Time.time >= stateUntil)
                {
                    chargeState = ChargeState.Windup;
                    stateUntil = Time.time + 0.6f;
                    dashDir = dirToPlayer;               // 突進の向きは予備動作の開始時に決める
                    Audio.Sfx("charge", 0.6f);           // 突進の予備動作の音
                }
                break;

            case ChargeState.Windup:
                rb.linearVelocity = new Vector2(0f, vy);
                // 予備動作中は赤と白で素早く点滅して、突進を知らせる
                rend.color = ((int)(Time.time * 14f) % 2 == 0) ? new Color(1f, 0.4f, 0.4f) : baseColor;
                if (Time.time >= stateUntil)
                {
                    chargeState = ChargeState.Dash;
                    stateUntil = Time.time + 0.8f;
                    rend.color = baseColor;
                    rend.flipX = dashDir < 0f;
                    Audio.Sfx("dash", 0.6f, 0.7f);       // 突進開始の音(低め)
                }
                break;

            case ChargeState.Dash:
                float prevVx = rb.linearVelocity.x;            // 壁に止められたか調べるため、設定前の速度を覚えておく
                rb.linearVelocity = new Vector2(dashDir * speed, vy);
                Particle.Burst(transform.position + Vector3.down * 0.3f, fxColor, 1, 1.5f, 0.2f);   // 土煙
                // 時間切れ、または(加速が済んだ後に)壁にぶつかって止まったら硬直へ
                bool blocked = Time.time > stateUntil - 0.7f && Mathf.Abs(prevVx) < 0.5f;
                if (Time.time >= stateUntil || blocked)
                {
                    chargeState = ChargeState.Recover;
                    stateUntil = Time.time + 0.8f;
                }
                break;

            case ChargeState.Recover:
                // 硬直中は急ブレーキ
                rb.linearVelocity = new Vector2(Mathf.MoveTowards(rb.linearVelocity.x, 0f, 40f * Time.fixedDeltaTime), vy);
                if (Time.time >= stateUntil)
                {
                    chargeState = ChargeState.Idle;
                    stateUntil = Time.time + UnityEngine.Random.Range(0.7f, 1.3f);
                }
                break;
        }
    }

    // Bomber: プレイヤーの頭上(5ユニット上)を左右にゆれながら追いかけ、真下に爆弾を落とす
    void UpdateBomber(Vector2 pos, Vector2 playerPos)
    {
        Vector2 target = new Vector2(playerPos.x + Mathf.Sin(Time.time * 1.5f + seed) * 3f, playerPos.y + 5f);
        Vector2 desired = Vector2.ClampMagnitude((target - pos) * 2f, speed);
        rb.linearVelocity = Vector2.Lerp(rb.linearVelocity, desired, 4f * Time.fixedDeltaTime);

        // 真下に近い位置にプレイヤーがいるときだけ落とす
        if (Time.time >= nextShot && Mathf.Abs(playerPos.x - pos.x) < 3f && playerPos.y < pos.y)
        {
            nextShot = Time.time + shotInterval;
            Shoot(pos + Vector2.down * 0.4f, Vector2.down, 8f, 1f, Neon.Yellow, 0.45f);
            Audio.Sfx("bomb", 0.5f);
        }
    }

    // プレイヤーと触れている間、体当たりダメージを与える(無敵時間はHealth側で処理)
    void OnCollisionStay2D(Collision2D c)
    {
        if (Time.time < activeAt) return;
        var p = c.collider.GetComponentInParent<Player>();
        if (p != null) p.Health.TakeDamage(contactDamage);
    }

    // 死亡時の処理: 演出、ドロップ、通知、削除
    void Die()
    {
        Vector2 pos = transform.position;
        bool boss = kind == EnemyKind.Boss;
        var gm = GameManager.I;

        // 爆発: 火花・白い閃光・衝撃波の輪
        Particle.Burst(pos, fxColor, boss ? 120 : 28, boss ? 12f : 9f, 0.28f);
        Particle.Burst(pos, Color.white, boss ? 30 : 8, 5f, 0.3f);
        RingFx.Spawn(pos, fxColor, boss ? 9f : 3.2f, boss ? 0.7f : 0.38f, boss ? 0.6f : 0.3f);
        RingFx.Spawn(pos, Color.white, boss ? 6f : 2f, boss ? 0.5f : 0.28f, boss ? 0.35f : 0.18f);
        if (boss)
        {
            RingFx.Spawn(pos, fxColor, 14f, 1.0f, 0.5f);          // ボスは3重の輪
            gm.SlowMo(1.4f, 0.25f);                                // スローモーション
            gm.Flash(Color.white, 0.8f);                           // 画面全体が白く光る
            gm.Chroma(1.5f);                                       // 色収差
            gm.Punch(1.3f);                                        // カメラがぐっと寄る
        }
        gm.HitStop(boss ? 0.2f : 0.045f);                          // 一瞬止まる(ヒットストップ)
        Audio.Sfx(boss ? "boss_die" : "enemy_die", boss ? 1f : 0.7f);

        // この敵が撃った弾を、すべて消す(倒したあとに、残った弾に当たらないように)
        foreach (var b in FindObjectsByType<Bullet>(FindObjectsSortMode.None))
            if (b.Owner == this) b.Vanish();
        gm.Shake(boss ? 0.9f : 0.2f);

        for (int i = 0; i < coinDrop; i++) Pickup.Drop(PickupKind.Coin, pos, transform.parent);
        // ボス以外は10%の確率でハートを落とす
        if (!boss && UnityEngine.Random.value < 0.10f) Pickup.Drop(PickupKind.Heart, pos, transform.parent);

        if (Boss == this) Boss = null;
        Killed?.Invoke(this);
        Destroy(gameObject);
    }
}
