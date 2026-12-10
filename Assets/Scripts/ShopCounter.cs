using System.Collections.Generic;
using UnityEngine;

/// <summary>ショップの商品の種類。</summary>
public enum ShopKind
{
    Weapon,     // 武器(1つのショップに1つ。買うと売り切れ)
    Upgrade,    // アイテム(1つのショップに1つ。買うと売り切れ)
    Heal,       // 回復(何回でも買える)
}

/// <summary>
/// ショップの商品棚。ショップ部屋に3つ置かれ(武器・アイテム・回復)、
/// 近づいて E キーを押すとクリスタルを払って購入する。
/// 武器とアイテムは実行時にランダムで決まる。武器は、まだ持っていないものから選ばれる。
/// 名前・説明・値段は GameManager が画面に表示する。
/// プレハブ構成: ShopCounter + 子に "Visual"(商品の見た目のスプライト)。
/// </summary>
public class ShopCounter : MonoBehaviour
{
    /// <summary>有効なすべての商品棚(HUDの表示と、近くの棚の検索に使う)。</summary>
    public static readonly List<ShopCounter> All = new List<ShopCounter>();

    const int UpgradePrice = 30;    // アイテムの値段
    const int HealPrice = 10;       // 回復の値段
    const float HealAmount = 2f;    // 1回の購入で回復するHP

    public ShopKind kind;
    public Transform visual;        // 商品の見た目(ふわふわ揺らす)

    // 表示用の情報(GameManager が読む)
    public string Title { get; private set; }
    public string Desc { get; private set; }
    public int Price { get; private set; }
    public Color Tint { get; private set; } = Color.white;
    public bool Sold { get; private set; }          // 売り切れか(回復は常に false)

    int weaponIndex = -1;           // 売っている武器の番号
    Upgrade upgrade;                // 売っているアイテム
    float baseY, bobSeed;

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    void Start()
    {
        if (visual == null) visual = transform;
        baseY = visual.localPosition.y;
        bobSeed = Random.value * 6f;
        Stock();
    }

    // 売る商品を決める
    void Stock()
    {
        switch (kind)
        {
            case ShopKind.Weapon:
                // 今持っている武器と、ピストル以外からランダムに1つ
                var player = GameManager.I.Hero;
                var candidates = new List<int>();
                for (int i = 1; i < Weapons.All.Length; i++)
                    if (i != player.CurrentWeapon) candidates.Add(i);
                if (candidates.Count == 0) { SoldOut("売り切れ"); return; }
                weaponIndex = candidates[Random.Range(0, candidates.Count)];
                var w = Weapons.All[weaponIndex];
                Title = w.Name; Desc = w.Desc; Price = w.Price; Tint = w.Color;
                SetVisual(w.Icon, 0.6f);                 // 武器は横長の絵なので小さめの倍率(3ユニット幅 × 0.6)
                break;

            case ShopKind.Upgrade:
                upgrade = Upgrades.All[Random.Range(0, Upgrades.All.Count)];
                Title = upgrade.Name; Desc = upgrade.Desc; Price = UpgradePrice; Tint = upgrade.Color;
                SetVisual(upgrade.Icon, 1.1f);
                break;

            case ShopKind.Heal:
                Title = "回復"; Desc = $"HPを{HealAmount:0}回復(何回でも買える)"; Price = HealPrice; Tint = Neon.Red;
                SetVisual(Resources.Load<Sprite>("Icons/Item_Heal"), 1.1f);
                break;
        }
    }

    void SoldOut(string title)
    {
        Sold = true;
        Title = title; Desc = ""; Price = 0;
        if (visual != null && visual != transform) visual.gameObject.SetActive(false);   // 商品の見た目を消す
    }

    // 商品の見た目をアイコンにする。アイコンが無ければ、従来どおり商品の色の四角のまま
    void SetVisual(Sprite icon, float scale)
    {
        var sr = visual != null ? visual.GetComponent<SpriteRenderer>() : null;
        if (sr == null) return;
        if (icon != null)
        {
            sr.sprite = icon;
            sr.color = Color.white;
            visual.rotation = Quaternion.identity;          // プレハブの45度回転した四角を、まっすぐに戻す
            visual.localScale = Vector3.one * scale;
        }
        else sr.color = Tint;
    }

    void Update()
    {
        // 商品をふわふわ揺らす
        if (!Sold && visual != null && visual != transform)
            visual.localPosition = new Vector3(0f, baseY + Mathf.Sin(Time.time * 3f + bobSeed) * 0.12f, 0f);
    }

    /// <summary>購入を試みる(E キーで GameManager が呼ぶ)。クリスタルが足りなければ買えない。</summary>
    public void TryBuy(Player hero)
    {
        var gm = GameManager.I;
        if (Sold) { gm.Toast("売り切れです"); Audio.Sfx("error", 0.6f); return; }

        // 回復は、HPが満タンなら買わせない(お金を払わせない)
        if (kind == ShopKind.Heal && hero.Health.current >= hero.Health.max)
        {
            gm.Toast("HPは満タンです");
            Audio.Sfx("error", 0.6f);
            return;
        }
        // 売っている武器と同じものを、すでに持っている場合は買わせない(お金を払わせない)
        if (kind == ShopKind.Weapon && hero.CurrentWeapon == weaponIndex)
        {
            gm.Toast("その武器はすでに持っています");
            Audio.Sfx("error", 0.6f);
            return;
        }
        if (!hero.TrySpend(Price))
        {
            gm.Toast("クリスタルが足りません");
            Audio.Sfx("error", 0.6f);
            return;
        }

        Audio.Sfx("buy", 0.8f);   // 購入できた(お金を払った)

        switch (kind)
        {
            case ShopKind.Heal:
                hero.Health.Heal(HealAmount);
                gm.Toast($"HPを{HealAmount:0}回復した");
                Particle.Burst(hero.transform.position, Neon.Red, 15, 5f, 0.2f);
                break;

            case ShopKind.Weapon:
                hero.SwapWeapon(weaponIndex);                 // 買って持ち替える。今まで持っていた武器は足元に落ちる
                RunData.Items.Add($"武器: {Title}");
                gm.Toast($"{Title}を購入した! 前の武器は足元に落ちた(E で拾える)");
                Particle.Burst(transform.position, Tint, 25, 8f, 0.25f);
                SoldOut("売り切れ");
                break;

            case ShopKind.Upgrade:
                upgrade.Apply(hero);
                RunData.Items.Add(upgrade.Name);              // リザルト画面用
                gm.Collected.Add(upgrade);                    // マップの「取得アイテム」一覧用
                gm.Toast($"{Title}: {Desc}");
                Particle.Burst(transform.position, Tint, 25, 8f, 0.25f);
                SoldOut("売り切れ");
                break;
        }
    }
}
