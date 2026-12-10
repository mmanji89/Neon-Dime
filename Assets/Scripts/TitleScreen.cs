using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// タイトル画面。Enter / Space / クリックでゲーム開始、Esc で終了。
/// 背景(カメラ・グリッド)は Title シーン内のオブジェクト、文字は OnGUI で描画する。
/// </summary>
public class TitleScreen : MonoBehaviour
{
    GUIStyle big, mid, small;

    void Start()
    {
        Cursor.visible = true;   // ゲーム中は隠しているので、タイトルでは表示する
        Audio.Bgm("title");      // タイトルのBGM
    }

    void Update()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;

        bool start = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                  || (mouse != null && mouse.leftButton.wasPressedThisFrame);
        if (start)
        {
            Audio.Sfx("ui_ok", 1f);
            RunData.NewRun();                          // ステージ1から新しいプレイを始める
            SceneManager.LoadScene(SceneNames.Game);
        }

        if (kb != null && kb.escapeKey.wasPressedThisFrame)
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;   // エディタでは再生停止
#else
            Application.Quit();                                // ビルドではアプリ終了
#endif
        }
    }

    void MakeStyles()
    {
        big = new GUIStyle(GUI.skin.label) { fontSize = 140, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
        mid = new GUIStyle(big) { fontSize = 44 };
        small = new GUIStyle(big) { fontSize = 26 };
    }

    void OnGUI()
    {
        if (big == null) MakeStyles();

        // 画面の高さを 1080 として座標を扱う
        float s = Screen.height / 1080f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        float sw = Screen.width / s;

        // 背景: 下から昇る光の粒
        GuiFx.Drift(sw, 1080f, Time.time, 90, true);

        // タイトルロゴ: シアンとピンクの影が左右にずれて揺れ、その上にゆっくり色が変わる本体を重ねる(色ずれの効果)
        float wobble = 6f + 3f * Mathf.Sin(Time.time * 2.3f);
        float bounce = 6f * Mathf.Sin(Time.time * 2f);                       // 上下にゆっくり弾む
        big.normal.textColor = new Color(Neon.Cyan.r, Neon.Cyan.g, Neon.Cyan.b, 0.7f);
        GUI.Label(new Rect(-wobble, 230 + bounce, sw, 180), "NEON DIME", big);
        big.normal.textColor = new Color(Neon.Pink.r, Neon.Pink.g, Neon.Pink.b, 0.7f);
        GUI.Label(new Rect(wobble, 230 + bounce, sw, 180), "NEON DIME", big);
        big.normal.textColor = Color.Lerp(Color.white, Neon.Yellow, 0.5f + 0.5f * Mathf.Sin(Time.time * 1.5f));
        GUI.Label(new Rect(0, 230 + bounce, sw, 180), "NEON DIME", big);

        // 点滅するスタート案内
        if ((int)(Time.time * 2f) % 2 == 0)
        {
            mid.normal.textColor = Color.white;
            GUI.Label(new Rect(0, 500, sw, 60), "PRESS ENTER / CLICK TO START", mid);
        }

        // ベスト記録
        small.normal.textColor = Neon.Yellow;
        GUI.Label(new Rect(0, 650, sw, 40), $"BEST CRYSTALS {RunData.BestCoins}     CLEARS {RunData.Wins}", small);
    }
}
