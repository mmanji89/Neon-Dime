using UnityEngine;

/// <summary>1つの武器の定義(データだけ)。性能は Player 側の補正(アイテムの効果)と掛け合わされる。</summary>
public class WeaponDef
{
    public string Id;               // アイコンのファイル名に使う英語の名前(Assets/Resources/Icons/Weapon_<Id>.png)
    public string Name, Desc;       // 表示名と説明
    public Color Color;             // 弾・銃身・ショップ表示の色
    public int Price;               // ショップでの値段(クリスタル)
    public bool Melee;              // true: 近接武器(弾を撃たず、前方を斬る)

    // --- 銃の性能 ---
    public float Damage = 1f;       // 弾1発(近接なら1振り)のダメージ
    public float Interval = 0.2f;   // 発射(攻撃)間隔(秒)
    public float BulletSpeed = 24f; // 弾の速度
    public float Spread = 2f;       // 弾のブレ(度)
    public int Pellets = 1;         // 1回で出る弾数
    public float Fan = 8f;          // 複数弾の扇の広がり。Pellets が1なら「弾が1発増えるごとの角度」、複数なら「基本の弾数での全体の角度」
    public int Pierce = 0;          // 貫通できる敵の数
    public float BulletSize = 0.3f; // 弾の大きさ

    // --- 近接武器の性能 ---
    public float Range = 2.4f;      // 攻撃の届く距離
    public float Arc = 120f;        // 攻撃の範囲(扇の角度)

    // --- 見た目と手応え ---
    public float BarrelLen = 0.85f, BarrelThick = 0.22f;   // 銃身(剣なら刃)の長さと太さ
    public float Shake = 0.02f;                            // 攻撃時の画面の揺れ

    Sprite icon;
    bool iconLoaded;

    /// <summary>
    /// 武器のアイコン(Resources/Icons から名前で読み込む)。無ければ null。
    /// 右向きの横長(3x1ユニット)の絵で、手に持った表示・落ちている武器・ショップ・HUD に使う。
    /// </summary>
    public Sprite Icon
    {
        get
        {
            if (!iconLoaded) { icon = Resources.Load<Sprite>("Icons/Weapon_" + Id); iconLoaded = icon != null; }
            return icon;
        }
    }
}

/// <summary>
/// 全武器の一覧(5種類)。番号は 0〜4。プレイヤーが持てる武器は1つだけで、
/// ショップで買ったり落ちている武器を拾うと持ち替わり、それまでの武器はその場に落ちる。
/// 新しい武器はここに足すだけで、ショップの品揃えにも入る。
/// </summary>
public static class Weapons
{
    public static readonly WeaponDef[] All =
    {
        // 0: 初期装備。バランス型
        new WeaponDef { Id = "Pistol", Name = "ピストル", Desc = "初期装備。扱いやすい標準の銃", Color = Neon.Cyan, Price = 0,
            Damage = 1f, Interval = 0.22f, BulletSpeed = 24f, Spread = 2f, Fan = 8f, BulletSize = 0.3f,
            BarrelLen = 0.85f, BarrelThick = 0.22f, Shake = 0.02f },

        // 1: 連射ができる銃。1発は弱いが手数で押す
        new WeaponDef { Id = "MachineGun", Name = "マシンガン", Desc = "高速連射。1発は弱い", Color = Neon.Yellow, Price = 30,
            Damage = 0.6f, Interval = 0.08f, BulletSpeed = 26f, Spread = 6f, Fan = 8f, BulletSize = 0.22f,
            BarrelLen = 1.0f, BarrelThick = 0.2f, Shake = 0.012f },

        // 2: 一発の威力が高く貫通できる銃。連射は遅い
        new WeaponDef { Id = "Rifle", Name = "ライフル", Desc = "高威力で敵を貫通。連射は遅い", Color = Neon.Purple, Price = 40,
            Damage = 4f, Interval = 0.65f, BulletSpeed = 38f, Spread = 0.5f, Fan = 8f, Pierce = 3, BulletSize = 0.4f,
            BarrelLen = 1.4f, BarrelThick = 0.14f, Shake = 0.06f },

        // 3: 弾が散弾する銃。近距離で強い
        new WeaponDef { Id = "Shotgun", Name = "ショットガン", Desc = "弾が散らばる。近距離で強い", Color = Neon.Orange, Price = 35,
            Damage = 0.8f, Interval = 0.7f, BulletSpeed = 20f, Spread = 4f, Pellets = 5, Fan = 36f, BulletSize = 0.25f,
            BarrelLen = 0.7f, BarrelThick = 0.34f, Shake = 0.07f },

        // 4: 近接攻撃の剣。前方の扇形を斬り、範囲内の敵弾も消せる
        new WeaponDef { Id = "Sword", Name = "ソード", Desc = "近接攻撃。敵の弾も斬れる", Color = new Color(0.8f, 1f, 1f), Price = 25, Melee = true,
            Damage = 3f, Interval = 0.4f, Range = 2.4f, Arc = 120f,
            BarrelLen = 1.3f, BarrelThick = 0.14f, Shake = 0.04f },
    };
}
