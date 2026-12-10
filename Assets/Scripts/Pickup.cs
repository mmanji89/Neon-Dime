using System.Collections.Generic;
using UnityEngine;

/// <summary>拾えるものの種類。</summary>
public enum PickupKind
{
    Coin,     // クリスタル(近づくと吸い寄せられる)
    Heart,    // 体力回復
    Item,     // 宝部屋の強化アイテム
    Portal,   // ボス撃破後の出口
    Weapon,   // 落ちている武器(持ち替えで落とした武器。E キーで拾い直せる)
}

/// <summary>
/// コイン・ハート・アイテム・ポータルを兼ねるコンポーネント。
/// 子に "Visual"(見た目のスプライト)を持つ。
/// トリガーコライダーは使わず、プレイヤーとの距離で取得判定を行う。
/// </summary>
public class Pickup : MonoBehaviour
{
    /// <summary>シーン上の全ピックアップ(HUDでアイテム名を表示するために使う)。</summary>
    public static readonly List<Pickup> All = new List<Pickup>();

    public PickupKind kind;
    [Tooltip("Item のみ: Upgrades.All の番号。-1 ならランダム")]
    public int upgradeIndex = -1;
    public Transform visual;            // 見た目(上下にふわふわ揺らす対象)

    public int weaponIndex = -1;                   // Weapon のときの、武器の番号(Weapons.All)
    public WeaponDef WeaponDef => weaponIndex >= 0 ? Weapons.All[weaponIndex] : null;   // Weapon のときの中身

    public Upgrade Upgrade { get; private set; }   // Item のときの中身
    public List<Pickup> Group;                     // 同じ宝部屋の仲間(1つ取ると他は消える)

    Vector2 vel;                        // コインが飛び散る速度
    bool forced;                        // コイン: true なら距離に関係なくプレイヤーへ飛んでいく
    float armAt;                        // この時刻まで取得できない(出現直後の誤取得防止)
    float bobSeed, visualBaseY;         // ふわふわ揺れの位相 / 見た目の基準高さ

    /// <summary>コインまたはハートを指定位置に落とす。</summary>
    public static Pickup Drop(PickupKind k, Vector2 pos, Transform parent)
    {
        var prefab = k == PickupKind.Coin ? GameManager.I.coinPrefab : GameManager.I.heartPrefab;
        var p = Instantiate(prefab, pos, Quaternion.identity, parent);
        // コインはランダムな方向に飛び散らせる
        if (k == PickupKind.Coin) p.vel = Random.insideUnitCircle * 6f + Vector2.up * 3f;
        return p;
    }

    /// <summary>
    /// 武器を地面に落とす(持ち替えた時に、それまで持っていた武器が落ちる)。
    /// 見た目はプレイヤーの銃身のスプライトを、その武器の長さ・色で表示する(専用のプレハブは不要)。
    /// 足元から真下へ調べて、地面(または足場)の上に置く。
    /// </summary>
    public static Pickup DropWeapon(int weaponIndex, Vector2 pos, Transform parent)
    {
        var w = Weapons.All[weaponIndex];

        // 足元の少し下から真下に向けて調べ、地面の上に置く(トリガーは無視)
        var filter = new ContactFilter2D();
        filter.NoFilter();
        filter.useTriggers = false;
        var results = new RaycastHit2D[4];
        int n = Physics2D.Raycast(pos + Vector2.down * 0.75f, Vector2.down, filter, results, 30f);
        if (n > 0) pos = new Vector2(pos.x, results[0].point.y + 0.3f);

        var go = new GameObject($"Weapon_{w.Name}");
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.position = pos;

        var vis = new GameObject("Visual");
        vis.transform.SetParent(go.transform, false);
        var sr = vis.AddComponent<SpriteRenderer>();
        sr.sortingOrder = 4;
        var icon = w.Icon;
        if (icon != null)
        {
            // 武器のアイコン(3:1)を、持っている時より少し大きく表示する
            sr.sprite = icon;
            sr.color = Color.white;
            vis.transform.localScale = Vector3.one * ((w.BarrelLen + 0.6f) / 3f);
        }
        else
        {
            // アイコンが無い場合は、色付きの棒で代用する
            sr.sprite = GameManager.I.Hero.BarrelSprite;
            sr.color = w.Color;
            vis.transform.localScale = new Vector3(w.BarrelLen, w.BarrelThick * 1.4f, 1f);
        }

        var p = go.AddComponent<Pickup>();
        p.kind = PickupKind.Weapon;
        p.weaponIndex = weaponIndex;
        p.visual = vis.transform;
        return p;
    }

    /// <summary>
    /// クリスタルと回復(ハート)専用: 距離に関係なくプレイヤーへ飛んでいって回収される(部屋のクリア時に呼ばれる)。
    /// ハートは、HPが満タンのときは回収しない(その場に残る)。
    /// </summary>
    public void Attract()
    {
        if (kind == PickupKind.Coin) forced = true;
        else if (kind == PickupKind.Heart)
        {
            var h = GameManager.I.Hero;
            if (h != null && h.Health.current < h.Health.max) forced = true;
        }
    }

    /// <summary>
    /// アイテムを取得する(E キーで GameManager が呼ぶ)。
    /// 強化を適用し、記録(リザルト・マップの取得アイテム一覧)に残す。同じ宝部屋の他のアイテムは消える。
    /// </summary>
    public void Take(Player hero)
    {
        // 落ちている武器: 持ち替える(今の武器はその場に落ち、この武器は消える)
        if (kind == PickupKind.Weapon)
        {
            var w = WeaponDef;
            hero.SwapWeapon(weaponIndex);
            GameManager.I.Toast($"{w.Name}を拾った");
            Particle.Burst(transform.position, w.Color, 18, 7f, 0.22f);
            RingFx.Spawn(transform.position, w.Color, 2.4f, 0.35f, 0.22f);
            GameManager.I.Flash(w.Color, 0.15f);
            Audio.Sfx("item", 0.6f);
            Destroy(gameObject);
            return;
        }

        if (kind != PickupKind.Item || Upgrade == null) return;

        Upgrade.Apply(hero);
        RunData.Items.Add(Upgrade.Name);              // リザルト画面用
        GameManager.I.Collected.Add(Upgrade);         // マップの「取得アイテム」一覧用
        GameManager.I.Toast($"{Upgrade.Name}: {Upgrade.Desc}");
        Particle.Burst(transform.position, Upgrade.Color, 40, 10f, 0.28f);
        RingFx.Spawn(transform.position, Upgrade.Color, 4f, 0.5f, 0.35f);
        RingFx.Spawn(transform.position, Color.white, 2.5f, 0.35f, 0.2f);
        GameManager.I.Flash(Upgrade.Color, 0.35f);   // アイテムの色で画面が光る
        Audio.Sfx("item", 1f);
        GameManager.I.Punch(0.4f);

        // 同じ宝部屋の他のアイテムは消える(1つだけ選べる)
        if (Group != null)
            foreach (var other in Group)
                if (other != null && other != this)
                {
                    Particle.Burst(other.transform.position, Color.white, 8, 5f, 0.2f);
                    Destroy(other.gameObject);
                }
        Destroy(gameObject);
    }

    /// <summary>アイテムの中身を設定し、見た目の色をアイテム色にする。</summary>
    public void SetUpgrade(Upgrade u)
    {
        Upgrade = u;
        if (visual == null) return;

        var sr = visual.GetComponent<SpriteRenderer>();
        var icon = u.Icon;
        if (icon != null)
        {
            // アイテム専用のアイコンを表示(プレハブの45度回転した四角は、まっすぐに戻す)
            sr.sprite = icon;
            sr.color = Color.white;
            visual.rotation = Quaternion.identity;
            visual.localScale = Vector3.one * 1.1f;
        }
        else sr.color = u.Color;   // アイコンが無い場合は、従来の色付きの四角のまま
    }

    void Awake()
    {
        if (visual == null) visual = transform;
        armAt = Time.time + 0.5f;
        bobSeed = Random.value * 6f;
    }

    void Start()
    {
        visualBaseY = visual.localPosition.y;
        // 中身が未設定の Item は、指定番号(またはランダム)で決める
        if (kind == PickupKind.Item && Upgrade == null)
            SetUpgrade(upgradeIndex >= 0 && upgradeIndex < Upgrades.All.Count
                ? Upgrades.All[upgradeIndex]
                : Upgrades.All[Random.Range(0, Upgrades.All.Count)]);
    }

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    void Update()
    {
        var hero = GameManager.I.Hero;
        bool alive = hero != null && !hero.Health.Dead;
        Vector2 pos = transform.position;
        Vector2 toHero = alive ? (Vector2)hero.transform.position - pos : Vector2.one * 999f;
        float dist = toHero.magnitude;   // プレイヤーまでの距離

        // ---------- コイン: 飛び散ってから、近づくとプレイヤーに吸い寄せられる ----------
        if (kind == PickupKind.Coin)
        {
            vel = Vector2.MoveTowards(vel, Vector2.zero, 12f * Time.deltaTime);   // 飛び散りが減速
            Vector2 move = vel;
            if (forced && alive)
                move = toHero.normalized * (20f + dist);                          // 強制回収: どんなに遠くても飛んでくる
            else if (Time.time > armAt && dist < 6f)
                move += toHero.normalized * (14f + (6f - dist) * 3f);             // 近いほど強く吸い寄せ
            transform.position += (Vector3)(move * Time.deltaTime);
            if ((forced || Time.time > armAt) && dist < 0.8f)
            {
                hero.coins++;
                Particle.Burst(pos, Neon.Yellow, 4, 4f, 0.13f);   // 取得のきらめき
                Audio.Sfx("coin", 0.5f);
                Destroy(gameObject);
            }
            return;
        }

        // コイン以外は、見た目を上下にふわふわさせる
        if (visual != transform)
            visual.localPosition = new Vector3(0f, visualBaseY + Mathf.Sin(Time.time * 3f + bobSeed) * 0.15f, 0f);
        // 回復(ハート)の強制回収: プレイヤーのところへ飛んでくる。
        // HPが満タンになったら(または最初から満タンなら)、そこで止まって、その場に残る
        if (kind == PickupKind.Heart && forced && alive)
        {
            if (hero.Health.current >= hero.Health.max) forced = false;
            else if (dist > 0.8f) transform.position += (Vector3)(toHero.normalized * (16f + dist) * Time.deltaTime);
        }

        if (!alive || Time.time < armAt) return;

        switch (kind)
        {
            case PickupKind.Heart:
                // 体力が減っているときだけ取れる
                if (dist < 0.9f && hero.Health.current < hero.Health.max)
                {
                    hero.Health.Heal(1f);
                    GameManager.I.Toast("+1 HP");
                    Particle.Burst(pos, Neon.Red, 14, 6f, 0.2f);
                    RingFx.Spawn(pos, Neon.Red, 2.2f, 0.35f, 0.2f);
                    GameManager.I.Flash(Neon.Red, 0.12f);
                    Audio.Sfx("heart", 0.8f);
                    Destroy(gameObject);
                }
                break;

            case PickupKind.Item:
            case PickupKind.Weapon:
                // アイテムと落ちている武器は、近づいてもすぐには取れない。
                // GameManager が「一番近いもの」を調べ、E キーが押されたら Take() を呼ぶ。
                break;

            case PickupKind.Portal:
                // ポータルに触れたらクリア
                if (dist < 1.2f) GameManager.I.ReachExit();
                break;
        }
    }
}
