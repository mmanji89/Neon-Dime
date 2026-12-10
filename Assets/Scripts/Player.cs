using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// プレイヤー(横視点のプラットフォーマー・シューター)。
/// 操作:
///   A/D または ←/→ ... 移動
///   Space / W / ↑   ... ジャンプ(空中でもう一度ジャンプ可能)
///   S または ↓      ... 薄い足場の上でなら、すり抜けて降りる
///   Shift           ... ダッシュ(短時間無敵)
///   マウス          ... 照準、左クリック長押しで連射(近接武器なら斬る)
///   E               ... 落ちている武器を拾う(今持っている武器は、その場に落ちる)
/// プレハブ構成: Rigidbody2D + BoxCollider2D + Health + このスクリプト、
/// 子オブジェクトに Body(見た目) / Gun(銃の回転軸。その子が銃身=剣の刃のスプライト)。
/// </summary>
public class Player : MonoBehaviour
{
    [Header("ステータス補正(アイテムで変化する。武器の基本性能に掛け合わせる)")]
    public float moveSpeed = 8f;        // 移動速度
    public float jumpVelocity = 17f;    // ジャンプの初速
    public float damageMul = 1f;        // ダメージの倍率
    public float fireIntervalMul = 1f;  // 攻撃間隔の倍率(小さいほど連射が速い)
    public float bulletSpeedMul = 1f;   // 弾速の倍率
    public float spreadMul = 1f;        // 弾のブレの倍率(小さいほど正確)
    public int extraPellets = 0;        // 1回の射撃で増える弾数
    public int extraPierce = 0;         // 増える貫通回数
    public int extraJumps = 1;          // 空中ジャンプの回数
    public int coins;                   // 所持クリスタル数

    // 他スクリプトから参照するためのプロパティ
    public Health Health { get; private set; }
    public Rigidbody2D Body { get; private set; }
    public Vector2 AimDir { get; private set; } = Vector2.right;   // 現在の照準方向(単位ベクトル)
    public float DashReady => Mathf.Clamp01(1f - (nextDash - Time.time) / DashCooldown); // ダッシュ準備度 0〜1(HUD用)

    // --- 武器 ---
    // 武器は1つだけ持てる。別の武器に持ち替えると、持っていた武器はその場に落ちて、拾い直せる
    public int CurrentWeapon { get; private set; }               // 持っている武器の番号(Weapons.All の番号)
    public WeaponDef Weapon => Weapons.All[CurrentWeapon];       // 持っている武器の定義
    public Sprite BarrelSprite => barrelSquare;                  // 銃身の元の四角いスプライト(武器のアイコンが無い時の代わり)

    // ダッシュと重力の定数
    const float DashCooldown = 0.9f, DashTime = 0.16f, DashSpeed = 24f, GravityScale = 4f;
    const float SwingTime = 0.15f;      // 剣を振るアニメーションの長さ

    [Header("シーン内の参照(プレハブで設定済み)")]
    public Transform gun;               // 照準方向に回転させる銃の軸
    public SpriteRenderer bodyRend;     // 無敵中に点滅させる本体の見た目

    Collider2D col;                                      // プレイヤーの当たり判定(実行時にカプセル型に置き換える)
    Camera cam;
    SpriteRenderer barrel;                               // 手に持った武器のスプライト(武器のアイコンに差し替わる)
    Sprite barrelSquare;                                 // プレハブ元々の四角いスプライト(アイコンが無い時の代わり)
    int jumpsLeft;                                       // 残りの空中ジャンプ回数
    float coyoteUntil, nextFire, dashUntil, nextDash;    // 各種タイマー
    float dashDir = 1f;                                  // ダッシュ方向(+1 右 / -1 左)
    float swingStart = -1f;                              // 剣を振り始めた時刻(振っていなければ -1)
    bool wasGrounded;                                    // 前のフレームで接地していたか(着地の演出用)
    float airVelocityY;                                  // 空中での最後の縦速度(着地の勢いの判定用)
    Collider2D groundCol, ignoredPlatform;               // 足元の地面 / すり抜け中の足場
    static readonly Collider2D[] hits = new Collider2D[8]; // 接地判定用の使い回しバッファ

    void Awake()
    {
        Body = GetComponent<Rigidbody2D>();
        col = MakeCapsuleCollider();
        Health = GetComponent<Health>();
        cam = Camera.main;
        jumpsLeft = extraJumps;

        barrel = gun.GetComponentInChildren<SpriteRenderer>();
        barrelSquare = barrel.sprite;
        Equip(0);                        // 最初はピストル

        RunData.RestorePlayer(this);     // 2ステージ目以降は、前のステージの状態(ステータス・武器・HP・クリスタル)を引き継ぐ
        jumpsLeft = extraJumps;
    }

    /// <summary>
    /// 四角い当たり判定を、同じ大きさのカプセル型(角が丸い)に置き換える。
    /// 四角だと、床や壁の継ぎ目(同じ高さにぴったり並んだ当たり判定のつなぎ目)の角に、足元の角が引っかかって、
    /// 出入口でジャンプしないと進めなくなることがあった。足元が丸ければ、継ぎ目を滑らかに通り抜けられる。
    /// </summary>
    Collider2D MakeCapsuleCollider()
    {
        var box = GetComponent<BoxCollider2D>();
        if (box == null) return GetComponent<Collider2D>();

        var capsule = gameObject.AddComponent<CapsuleCollider2D>();
        capsule.direction = CapsuleDirection2D.Vertical;
        capsule.size = box.size;                       // 幅 0.8 x 高さ 1.3 のまま
        capsule.offset = box.offset;
        capsule.sharedMaterial = box.sharedMaterial;   // 摩擦ゼロの物理マテリアルも引き継ぐ
        Destroy(box);
        return capsule;
    }

    // ------------------------------------------------------------------ 武器の管理
    /// <summary>指定した武器を手に持つ(持っていた武器は何もせず消える。落とすなら SwapWeapon を使う)。銃身(刃)の見た目も武器に合わせる。</summary>
    public void Equip(int index)
    {
        if (index < 0 || index >= Weapons.All.Length) return;
        CurrentWeapon = index;
        var w = Weapons.All[index];
        nextFire = Time.time + 0.15f;    // 切り替え直後に誤射しない

        if (barrel != null)
        {
            var icon = w.Icon;
            if (icon != null)
            {
                // 武器のアイコン(右向き・3:1)を、グリップが体の近くに来るように置く。長さは銃身の長さ+0.3
                float len = w.BarrelLen + 0.3f;
                float scale = len / 3f;
                barrel.sprite = icon;
                barrel.color = Color.white;
                barrel.transform.localScale = new Vector3(scale, scale, 1f);
                barrel.transform.localPosition = new Vector3(0.1f + len / 2f, 0f, 0f);
            }
            else
            {
                // アイコンが無い場合は、従来の色付きの棒で代用する
                barrel.sprite = barrelSquare;
                barrel.color = w.Color;
                barrel.transform.localScale = new Vector3(w.BarrelLen, w.BarrelThick, 1f);
                barrel.transform.localPosition = new Vector3(0.125f + w.BarrelLen / 2f, 0f, 0f);
            }
        }
    }

    /// <summary>
    /// 武器を持ち替える(落ちている武器を拾った時・ショップで買った時に呼ぶ)。
    /// 今持っている武器は足元に落ち、E キーでまた拾える。
    /// </summary>
    public void SwapWeapon(int index)
    {
        if (index == CurrentWeapon) return;
        Pickup.DropWeapon(CurrentWeapon, transform.position,
            GameManager.I.CurrentRoom != null ? GameManager.I.CurrentRoom.transform : null);
        Equip(index);
    }

    /// <summary>指定した秒数、攻撃できなくする(ポーズ画面を閉じたクリックで、弾が出てしまうのを防ぐ)。</summary>
    public void BlockFire(float seconds) => nextFire = Mathf.Max(nextFire, Time.time + seconds);

    /// <summary>クリスタルを使う。足りなければ何もせず false。</summary>
    public bool TrySpend(int amount)
    {
        if (coins < amount) return false;
        coins -= amount;
        return true;
    }

    // ------------------------------------------------------------------ 毎フレーム
    void Update()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb == null || mouse == null || Health.Dead) return;
        if (GameManager.I.MapOpen || GameManager.I.Paused) return;   // マップ・ポーズ画面の間は操作を受け付けない
        if (cam == null) cam = Camera.main;

        // ---------- 照準: マウス位置に向けて銃を回転 ----------
        Vector2 mp = mouse.position.ReadValue();
        Vector3 world = cam.ScreenToWorldPoint(new Vector3(mp.x, mp.y, -cam.transform.position.z));
        Vector2 to = (Vector2)world - (Vector2)gun.position;
        if (to.sqrMagnitude > 0.01f) AimDir = to.normalized;

        // 剣を振っている間は、照準の向きに「振りの角度」を足す(上から下へ振り下ろす)
        float swing = 0f;
        if (swingStart >= 0f)
        {
            float t = (Time.time - swingStart) / SwingTime;
            if (t < 1f) swing = Mathf.Lerp(70f, -70f, t) * (AimDir.x >= 0f ? 1f : -1f);
            else swingStart = -1f;
        }
        gun.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(AimDir.y, AimDir.x) * Mathf.Rad2Deg + swing);
        // 左を向いたときは上下を反転して、武器の絵が逆さまにならないようにする
        gun.localScale = new Vector3(1f, AimDir.x < 0f ? -1f : 1f, 1f);

        // ---------- 入力の読み取り ----------
        float inputX = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f)
                     - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
        bool downPressed = kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame;
        bool jumpPressed = kb.spaceKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame;
        bool jumpReleased = kb.spaceKey.wasReleasedThisFrame || kb.wKey.wasReleasedThisFrame || kb.upArrowKey.wasReleasedThisFrame;

        // ---------- 接地判定とジャンプ ----------
        bool grounded = CheckGround();

        // 高いところから着地したら、砂ぼこりと小さな画面揺れ
        if (!grounded) airVelocityY = Body.linearVelocity.y;
        else if (!wasGrounded && airVelocityY < -12f)
        {
            Particle.Burst(transform.position + Vector3.down * 0.6f, Color.white, 8, 4f, 0.16f);
            RingFx.Spawn(transform.position + Vector3.down * 0.6f, Color.white, 1.2f, 0.22f, 0.12f);
            GameManager.I.Shake(0.06f);
            Audio.Sfx("land", 0.7f);
        }
        wasGrounded = grounded;

        if (grounded)
        {
            coyoteUntil = Time.time + 0.1f;   // コヨーテタイム: 足場から落ちた直後0.1秒はまだジャンプできる
            jumpsLeft = extraJumps;           // 着地で空中ジャンプ回数を回復
        }

        // S(または↓)を押すだけで、乗っている薄い足場をすり抜けて降りる
        if (downPressed && grounded && groundCol != null && groundCol.usedByEffector)
            StartCoroutine(DropThrough(groundCol));

        if (jumpPressed)
        {
            if (Time.time <= coyoteUntil) { Jump(); coyoteUntil = 0f; Audio.Sfx("jump", 0.5f); }   // 通常ジャンプ
            else if (jumpsLeft > 0)                                            // 空中ジャンプ
            {
                jumpsLeft--;
                Jump();
                Audio.Sfx("djump", 0.5f);
                Particle.Burst(transform.position + Vector3.down * 0.6f, Neon.Cyan, 10, 5f, 0.17f);
                RingFx.Spawn(transform.position + Vector3.down * 0.6f, Neon.Cyan, 1.4f, 0.28f, 0.16f);   // 空中ジャンプの輪
            }
        }
        // ジャンプボタンを離したら上昇を弱める(可変ジャンプ高さ)
        if (jumpReleased && Body.linearVelocity.y > 0f)
            Body.linearVelocity = new Vector2(Body.linearVelocity.x, Body.linearVelocity.y * 0.5f);

        // ---------- ダッシュ ----------
        if (kb.leftShiftKey.wasPressedThisFrame && Time.time >= nextDash)
        {
            dashUntil = Time.time + DashTime;
            nextDash = Time.time + DashCooldown;
            // 入力方向へ。入力がなければ照準の向きへ
            dashDir = inputX != 0f ? Mathf.Sign(inputX) : (AimDir.x >= 0f ? 1f : -1f);
            Health.Invuln(DashTime + 0.1f);   // ダッシュ中は無敵

            // ダッシュ開始の演出: 輪と、進行方向と逆向きに散る火花
            RingFx.Spawn(transform.position, Neon.Cyan, 1.8f, 0.25f, 0.2f);
            Particle.Burst(transform.position + Vector3.right * (-dashDir * 0.4f), Neon.Cyan, 12, 7f, 0.2f);
            GameManager.I.Shake(0.08f);
            Audio.Sfx("dash", 0.7f);
        }

        if (Time.time < dashUntil)
        {
            // ダッシュ中: 重力を切って真横に高速移動、残像を出す
            Body.gravityScale = 0f;
            Body.linearVelocity = new Vector2(dashDir * DashSpeed, 0f);
            Particle.Burst(transform.position, Neon.Cyan, 1, 1f, 0.5f);
        }
        else
        {
            // 通常移動: 目標速度へ素早く加減速する
            Body.gravityScale = GravityScale;
            float vx = Mathf.MoveTowards(Body.linearVelocity.x, inputX * moveSpeed, 90f * Time.deltaTime);
            Body.linearVelocity = new Vector2(vx, Body.linearVelocity.y);
        }

        // ---------- 攻撃: 左クリック長押しで連射(近接武器なら斬る) ----------
        if (mouse.leftButton.isPressed && Time.time >= nextFire)
        {
            nextFire = Time.time + Weapon.Interval * fireIntervalMul;
            if (Weapon.Melee) Slash();
            else Fire();
        }

        // 無敵中は本体を点滅させる
        bodyRend.enabled = !(Health.Invulnerable && ((int)(Time.time * 20f) % 2 == 0));
    }

    // 上方向の速度をジャンプ初速にする
    void Jump() => Body.linearVelocity = new Vector2(Body.linearVelocity.x, jumpVelocity);

    /// <summary>装備中の銃で弾を発射する。弾数が複数なら扇状に広げる。</summary>
    void Fire()
    {
        var w = Weapon;
        Vector2 origin = (Vector2)gun.position + AimDir * (0.4f + w.BarrelLen);   // 銃口の位置
        int count = w.Pellets + extraPellets;
        // 扇の全体の広がり: 基本の弾数ぶんが w.Fan。弾が増えたら比例して広げる
        float fan = count > 1 ? w.Fan * (count - 1) / Mathf.Max(1, w.Pellets - 1) : 0f;
        float spread = w.Spread * spreadMul;
        float size = w.BulletSize * Mathf.Min(1.5f, 0.8f + 0.2f * damageMul);       // ダメージが高いほど弾が大きい

        for (int i = 0; i < count; i++)
        {
            float a = count > 1 ? Mathf.Lerp(-fan / 2f, fan / 2f, i / (float)(count - 1)) : 0f;
            a += Random.Range(-spread, spread);                      // ランダムなブレを加える
            Bullet.Spawn(origin, Visuals.Rotate(AimDir, a), w.BulletSpeed * bulletSpeedMul,
                         w.Damage * damageMul, true, w.Color, size, w.Pierce + extraPierce);
        }
        Particle.Burst(origin, w.Color, 5, 7f, 0.15f);               // 銃口の火花
        Particle.Burst(origin, Color.white, 1, 0f, 0.4f);            // 銃口の閃光(大きな白い四角が一瞬光る)
        Audio.Sfx("shoot_" + w.Id.ToLower(), 0.6f);                  // 発射音(武器ごとに違う: shoot_pistol など)
        GameManager.I.Shake(w.Shake);                                // 画面の揺れ(強い銃ほど大きい)
    }

    /// <summary>剣で前方の扇形を斬る。範囲内の敵にダメージを与え、敵の弾は消す。</summary>
    void Slash()
    {
        var w = Weapon;
        swingStart = Time.time;
        Audio.Sfx("swing", 0.7f);
        Vector2 origin = transform.position;
        float halfArc = w.Arc / 2f;
        float dmg = w.Damage * damageMul;
        var damaged = new HashSet<Health>();     // 1回の斬撃で同じ敵に2回当てない

        foreach (var c in Physics2D.OverlapCircleAll(origin, w.Range))
        {
            // 大きな敵でも当たるよう、コライダーの「一番近い点」で向きを判定する
            Vector2 closest = c.ClosestPoint(origin);
            if (Vector2.Angle(AimDir, closest - origin) > halfArc) continue;

            // 敵の弾は斬って消す
            var b = c.GetComponent<Bullet>();
            if (b != null)
            {
                if (!b.FromPlayer)
                {
                    Particle.Burst(b.transform.position, w.Color, 4, 4f, 0.15f);
                    Destroy(b.gameObject);
                }
                continue;
            }

            var h = c.GetComponentInParent<Health>();
            if (h == null || h.isPlayer || h.Dead || !damaged.Add(h)) continue;
            h.TakeDamage(dmg);
        }

        // 斬撃の軌跡: 扇形に沿って光の粒を出す
        for (int i = 0; i <= 6; i++)
        {
            float a = Mathf.Lerp(-halfArc, halfArc, i / 6f);
            Particle.Burst(origin + Visuals.Rotate(AimDir, a) * (w.Range * 0.85f), w.Color, 2, 2f, 0.28f);
        }
        GameManager.I.Shake(w.Shake);
    }

    /// <summary>足元に地面があるか調べる。見つかった地面は groundCol に入る。</summary>
    bool CheckGround()
    {
        groundCol = null;
        if (Body.linearVelocity.y > 0.1f) return false;   // 上昇中は接地扱いにしない(足場の下からの貫通対策)

        var filter = new ContactFilter2D();
        filter.NoFilter();
        filter.useTriggers = false;                       // トリガー(部屋の判定領域など)は無視

        // 足元の細い箱で重なっているコライダーを調べる
        Vector2 p = (Vector2)transform.position + new Vector2(0f, -0.68f);
        int n = Physics2D.OverlapBox(p, new Vector2(0.7f, 0.12f), 0f, filter, hits);
        for (int i = 0; i < n; i++)
        {
            var c = hits[i];
            if (c == col || c.isTrigger || c == ignoredPlatform) continue; // 自分・トリガー・すり抜け中の足場は除外
            groundCol = c;
            return true;
        }
        return false;
    }

    /// <summary>指定した足場との衝突を一時的に無効にして、下に降りる。</summary>
    IEnumerator DropThrough(Collider2D platform)
    {
        ignoredPlatform = platform;
        Physics2D.IgnoreCollision(col, platform, true);
        yield return new WaitForSeconds(0.35f);
        if (platform != null) Physics2D.IgnoreCollision(col, platform, false);
        ignoredPlatform = null;
    }
}
