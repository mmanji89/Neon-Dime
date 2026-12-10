using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>1つのアイテム(強化)の定義。名前・説明・色・アイコン・効果を持つ。</summary>
public class Upgrade
{
    public readonly string Id;              // アイコンのファイル名に使う英語の名前(Assets/Resources/Icons/Item_<Id>.png)
    public readonly string Name, Desc;      // 表示名と説明
    public readonly Color Color;            // アイコンが無いときの色、パーティクルの色など
    public readonly Action<Player> Apply;   // 取得時にプレイヤーへ適用する処理

    Sprite icon;
    bool iconLoaded;

    /// <summary>アイテムのアイコン(Resources/Icons から名前で読み込む)。無ければ null。</summary>
    public Sprite Icon
    {
        get
        {
            if (!iconLoaded) { icon = Resources.Load<Sprite>("Icons/Item_" + Id); iconLoaded = icon != null; }
            return icon;
        }
    }

    public Upgrade(string id, string name, string desc, Color color, Action<Player> apply)
    {
        Id = id; Name = name; Desc = desc; Color = color; Apply = apply;
    }
}

/// <summary>
/// 全アイテムの一覧。新しいアイテムはここに1行足すだけで追加できる
/// (アイコンは IconSprites.cs に絵を足して、Id と同じ名前の PNG を作る)。
/// (Pickup の upgradeIndex はこのリストの番号を指す)
/// </summary>
public static class Upgrades
{
    public static readonly List<Upgrade> All = new List<Upgrade>
    {
        // 名前と説明は日本語(宝部屋の表示・取得時の通知・リザルト画面に使われる)
        new Upgrade("Damage",   "ネオン弾",           "ダメージ +40%",                 Neon.Pink,   p => p.damageMul *= 1.4f),
        new Upgrade("FireRate", "オーバークロック",   "連射速度 +30%",                 Neon.Yellow, p => p.fireIntervalMul *= 0.77f),
        new Upgrade("Twin",     "ツインバレル",       "弾が1発増える(銃のみ)",       Neon.Cyan,   p => p.extraPellets += 1),
        new Upgrade("Pierce",   "貫通弾",             "弾が敵を1体貫通する(銃のみ)", Neon.Purple, p => p.extraPierce += 1),
        new Upgrade("Heart",    "ハートの器",         "最大HP +2、HPを2回復",          Neon.Red,    p => { p.Health.max += 2; p.Health.Heal(2); }),
        new Upgrade("Wings",    "翼",                 "空中ジャンプ +1回",             Neon.Green,  p => p.extraJumps += 1),
        new Upgrade("Boots",    "ハイパーブーツ",     "移動速度 +20%",                 Neon.Orange, p => p.moveSpeed *= 1.2f),
        new Upgrade("Scope",    "レールスコープ",     "弾速アップ、ブレ半減",          Neon.Cyan,   p => { p.bulletSpeedMul *= 1.3f; p.spreadMul *= 0.5f; }),
    };

    /// <summary>重複しないアイテムを count 個ランダムに選んで返す(宝部屋用)。</summary>
    public static List<Upgrade> PickDistinct(int count)
    {
        var pool = new List<Upgrade>(All);
        var result = new List<Upgrade>();
        while (result.Count < count && pool.Count > 0)
        {
            int i = UnityEngine.Random.Range(0, pool.Count);
            result.Add(pool[i]);
            pool.RemoveAt(i);      // 選んだものは候補から外す
        }
        return result;
    }
}
