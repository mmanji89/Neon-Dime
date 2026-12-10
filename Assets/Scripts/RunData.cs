using System.Collections.Generic;
using UnityEngine;

/// <summary>シーン名の一覧(ビルド設定に登録されたシーン名と一致させる)。</summary>
public static class SceneNames
{
    public const string Title = "Title";
    public const string Game = "Game";
    public const string Result = "Result";
    public const string Test = "TestPlay";      // テストプレイ用(武器や敵の確認)
}

/// <summary>ステージをまたいで引き継ぐ、プレイヤーの状態(ステータス・所持品)。</summary>
public class PlayerSnapshot
{
    public int coins;
    public float hpMax, hp;
    public float moveSpeed, jumpVelocity;
    public float damageMul, fireIntervalMul, bulletSpeedMul, spreadMul;
    public int extraPellets, extraPierce, extraJumps;
    public int weapon;         // 持っている武器の番号
}

/// <summary>
/// 1回のプレイ(タイトル → ステージ1〜3 → リザルト)の情報を、シーンをまたいで受け渡すための static データ。
/// ・ステージが変わるときは Game シーンを読み直すので、プレイヤーの状態をここに保存して次のステージで復元する。
/// ・プレイ結果(時間・クリスタル・クリア部屋数など)は全ステージぶんが積み上がり、Result シーンで表示される。
/// ・ベスト記録だけは PlayerPrefs に保存され、次回起動後も残る。
/// </summary>
public static class RunData
{
    public const int MaxStage = 3;                               // ボスは各ステージに1体。3体倒したらクリア

    public static bool Active;                                   // プレイ中か(Title / Result で NewRun() すると true)
    public static int Stage = 1;                                 // 現在のステージ(1〜MaxStage)

    // --- ステージをまたいで引き継ぐ状態 ---
    public static PlayerSnapshot Saved;                          // 保存されたプレイヤーの状態(最初のステージでは null)
    public static readonly List<Upgrade> SavedUpgrades = new List<Upgrade>();   // 取得済みアイテム(マップの一覧用)

    // --- リザルト用の結果(全ステージの合計) ---
    public static bool Won;                                      // クリアしたか(false = 死亡)
    public static int Coins;                                     // 獲得クリスタル数
    public static int RoomsCleared, RoomsTotal;                  // クリアした戦闘部屋数 / 戦闘部屋の総数
    public static float Duration;                                // プレイ時間(秒)
    public static readonly List<string> Items = new List<string>(); // 取得したアイテム・武器の名前

    const string BestCoinsKey = "neon_best_coins";
    const string WinsKey = "neon_wins";

    public static int BestCoins => PlayerPrefs.GetInt(BestCoinsKey, 0);   // 最高クリスタル数
    public static int Wins => PlayerPrefs.GetInt(WinsKey, 0);             // クリア回数

    /// <summary>新しいプレイを始める。ステージ1に戻し、前回の状態と結果をすべて消す。</summary>
    public static void NewRun()
    {
        Active = true;
        Stage = 1;
        Saved = null;
        SavedUpgrades.Clear();
        Won = false; Coins = 0; RoomsCleared = 0; RoomsTotal = 0; Duration = 0f;
        Items.Clear();
    }

    /// <summary>1ステージぶんの成績を、プレイ全体の合計に足す。</summary>
    public static void AddStageStats(int cleared, int total, float seconds)
    {
        RoomsCleared += cleared;
        RoomsTotal += total;
        Duration += seconds;
    }

    /// <summary>プレイヤーの状態を保存する(次のステージへ進む直前に呼ぶ)。</summary>
    public static void SavePlayer(Player p, List<Upgrade> collected)
    {
        var h = p.GetComponent<Health>();
        Saved = new PlayerSnapshot
        {
            coins = p.coins,
            hpMax = h.max, hp = h.current,
            moveSpeed = p.moveSpeed, jumpVelocity = p.jumpVelocity,
            damageMul = p.damageMul, fireIntervalMul = p.fireIntervalMul,
            bulletSpeedMul = p.bulletSpeedMul, spreadMul = p.spreadMul,
            extraPellets = p.extraPellets, extraPierce = p.extraPierce, extraJumps = p.extraJumps,
            weapon = p.CurrentWeapon,
        };
        SavedUpgrades.Clear();
        SavedUpgrades.AddRange(collected);
    }

    /// <summary>保存した状態をプレイヤーに復元する(Player.Awake から呼ばれる)。保存が無ければ何もしない。</summary>
    public static void RestorePlayer(Player p)
    {
        if (Saved == null) return;
        var s = Saved;
        var h = p.GetComponent<Health>();
        h.max = s.hpMax; h.current = s.hp;
        p.coins = s.coins;
        p.moveSpeed = s.moveSpeed; p.jumpVelocity = s.jumpVelocity;
        p.damageMul = s.damageMul; p.fireIntervalMul = s.fireIntervalMul;
        p.bulletSpeedMul = s.bulletSpeedMul; p.spreadMul = s.spreadMul;
        p.extraPellets = s.extraPellets; p.extraPierce = s.extraPierce; p.extraJumps = s.extraJumps;
        p.Equip(s.weapon);
    }

    /// <summary>プレイ終了時に呼んで、ベスト記録を更新して保存する。</summary>
    public static void Commit()
    {
        if (Coins > BestCoins) PlayerPrefs.SetInt(BestCoinsKey, Coins);
        if (Won) PlayerPrefs.SetInt(WinsKey, Wins + 1);
        PlayerPrefs.Save();
    }
}
