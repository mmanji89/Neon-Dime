using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// リザルト画面。RunData に入っている直前のプレイ結果を表示する。
/// Enter / クリックでタイトルへ、R でもう一度プレイ。
/// </summary>
public class ResultScreen : MonoBehaviour
{
    GUIStyle big, mid, small;
    float openedAt;     // 表示開始時刻(誤操作で即座に抜けないための待ち時間用)

    void Start()
    {
        Cursor.visible = true;
        openedAt = Time.time;
        Audio.Bgm(RunData.Won ? "title" : "none");   // クリア時はやわらかいBGM、ゲームオーバー時は静かに
    }

    void Update()
    {
        if (Time.time - openedAt < 0.5f) return;   // 表示直後の0.5秒は入力を受け付けない

        var kb = Keyboard.current;
        var mouse = Mouse.current;

        if (kb != null && (kb.rKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
            || (mouse != null && mouse.leftButton.wasPressedThisFrame))
            Audio.Sfx("ui_ok", 1f);

        if (kb != null && kb.rKey.wasPressedThisFrame)
        {
            RunData.NewRun();                               // ステージ1から新しいプレイを始める
            SceneManager.LoadScene(SceneNames.Game);        // リトライ
        }
        else if ((kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
              || (mouse != null && mouse.leftButton.wasPressedThisFrame))
        {
            SceneManager.LoadScene(SceneNames.Title);       // タイトルへ戻る
        }
    }

    void MakeStyles()
    {
        big = new GUIStyle(GUI.skin.label) { fontSize = 120, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
        mid = new GUIStyle(big) { fontSize = 40 };
        small = new GUIStyle(big) { fontSize = 26 };
    }

    void OnGUI()
    {
        if (big == null) MakeStyles();

        float s = Screen.height / 1080f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        float sw = Screen.width / s;

        // 背景: クリアなら上から降る紙吹雪(にぎやかに)、死亡なら下から昇るゆっくりした光の粒
        GuiFx.Drift(sw, 1080f, Time.time, RunData.Won ? 120 : 40, !RunData.Won, RunData.Won ? 2f : 0.7f);

        // 見出し: クリアか死亡か
        big.normal.textColor = RunData.Won ? Neon.Green : Neon.Red;
        GUI.Label(new Rect(0, 140, sw, 160), RunData.Won ? "VICTORY" : "GAME OVER", big);

        // 結果の一覧
        int min = (int)(RunData.Duration / 60f), sec = (int)(RunData.Duration % 60f);
        mid.normal.textColor = Color.white;
        GUI.Label(new Rect(0, 340, sw, 55), $"TIME  {min:00}:{sec:00}", mid);
        GUI.Label(new Rect(0, 400, sw, 55), $"CRYSTALS  {RunData.Coins}", mid);
        GUI.Label(new Rect(0, 460, sw, 55), $"ROOMS CLEARED  {RunData.RoomsCleared} / {RunData.RoomsTotal}", mid);

        // 取得したアイテム
        small.normal.textColor = Neon.Cyan;
        string items = RunData.Items.Count > 0 ? string.Join("  /  ", RunData.Items) : "no items";
        GUI.Label(new Rect(0, 550, sw, 40), "ITEMS", small);
        small.normal.textColor = Color.white;
        GUI.Label(new Rect(0, 590, sw, 40), items, small);

        // 次の操作の案内
        if ((int)(Time.time * 2f) % 2 == 0)
        {
            mid.normal.textColor = Neon.Yellow;
            GUI.Label(new Rect(0, 800, sw, 55), "ENTER: TITLE      R: RETRY", mid);
        }
    }
}
