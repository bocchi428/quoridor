using UnityEngine;

// 게임 중 메뉴(일시정지/항복/나가기)와 게임 종료 결과 창을 그리는 UI.
// GameManager가 Awake에서 자동으로 붙이므로 씬에 따로 배치할 필요가 없다.
[DefaultExecutionOrder(-200)]
public class GameMenuUI : MonoBehaviour
{
    private enum Panel { None, Pause, ConfirmSurrender, Settings }

    private const float RefHeight = 1080f; // 이 높이를 기준으로 화면 크기에 맞춰 확대/축소

    private Panel panel = Panel.None;

    private GUIStyle titleStyle;
    private GUIStyle textStyle;
    private GUIStyle buttonStyle;
    private GUIStyle fieldStyle;
    private GUIStyle primaryStyle;
    private string playMinutes;
    private int firstPlayer;
    private int difficulty;

    void Update()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.IsGameEnded) return;
        if (ReplaySession.IsReplaying) return; // 리플레이 중에는 리플레이 화면이 조작을 맡는다
        if (OnlineMatch.ChatOpen) return;      // 채팅 입력 중의 ESC 는 채팅창만 닫는다

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (panel == Panel.None) OpenPanel(Panel.Pause);
            else if (panel == Panel.ConfirmSurrender || panel == Panel.Settings) OpenPanel(Panel.Pause);
            else ClosePanel();
        }
    }

    void OpenPanel(Panel p)
    {
        if (p == Panel.Settings)
        {
            playMinutes = GameSettings.PlayTimeMinutes.ToString();
            firstPlayer = GameSettings.FirstPlayer;
            difficulty = (int)GameSettings.Difficulty;
        }
        panel = p;
        GameManager.Instance.SetPaused(true);
    }

    void ClosePanel()
    {
        panel = Panel.None;
        GameManager.Instance.SetPaused(false);
    }

    void OnGUI()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null) return;
        if (ReplaySession.IsReplaying) return;

        EnsureStyles();
        GUI.depth = -10; // 플레이어 정보 HUD보다 위에 그린다

        float scale = Mathf.Min(Screen.height / RefHeight, Screen.width / 720f);
        float vw = Screen.width / scale;
        Matrix4x4 oldMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3(0, (Screen.height - RefHeight * scale) / 2f, 0), Quaternion.identity, new Vector3(scale, scale, 1f));

        if (gm.IsGameEnded)
        {
            DrawResult(gm, vw);
        }
        else if (panel == Panel.Pause)
        {
            DrawPause(gm, vw);
        }
        else if (panel == Panel.ConfirmSurrender)
        {
            DrawConfirmSurrender(gm, vw);
        }
        else if (panel == Panel.Settings)
        {
            DrawSettings(vw);
        }
        else
        {
            if (GUI.Button(new Rect(vw / 2f - 90f, 20f, 180f, 50f), "메뉴", buttonStyle))
                OpenPanel(Panel.Pause);
        }

        GUI.matrix = oldMatrix;
    }

    // ---------------------------------------------------------
    // 게임 종료 결과 창
    // ---------------------------------------------------------
    void DrawResult(GameManager gm, float vw)
    {
        if (gm.gameMode == GameManager.GameMode.ONLINE)
        {
            DrawOnlineResult(gm, vw);
            return;
        }

        Rect r = BeginPanel(vw, 600f, 555f);

        // PVP: "Player N 승리!" + 사유 / PVE: "승리!" 또는 "패배..." + 승자와 사유
        string title = gm.winnerName + " 승리!";
        string detail = gm.endReason;
        if (gm.gameMode == GameManager.GameMode.PVE)
        {
            title = (gm.winnerName == "Player 1") ? "승리!" : "패배...";
            detail = gm.winnerName + " 승리 (" + gm.endReason + ")";
        }

        GUI.Label(new Rect(r.x, r.y + 30f, r.width, 70f), title, titleStyle);
        GUI.Label(new Rect(r.x, r.y + 105f, r.width, 45f), detail, textStyle);

        float bx = r.x + 100f, bw = r.width - 200f;
        float by = r.y + 180f;
        // 플레이 기록 창으로: 방금 끝난 게임을 다시 보거나, AI 코칭을 켜서 평가를 받을 수 있다
        if (GUI.Button(new Rect(bx, by, bw, 65f), "기록", primaryStyle)) gm.GoToRecords();
        by += 85f;
        if (GUI.Button(new Rect(bx, by, bw, 65f), "재시작", buttonStyle)) gm.RestartGame();
        if (GUI.Button(new Rect(bx, by + 85f, bw, 65f), "메인", buttonStyle)) gm.GoToMainMenu();
        if (GUI.Button(new Rect(bx, by + 170f, bw, 65f), "종료", buttonStyle)) gm.QuitGame();
    }

    // 온라인: 내 자리 기준으로 승패를 보여주고, 다음 판은 방(대기실)에서 방장이 시작한다
    void DrawOnlineResult(GameManager gm, float vw)
    {
        bool inRoom = OnlineClient.Exists && OnlineClient.Instance.InRoom;
        int buttons = 3 + (inRoom ? 1 : 0);
        Rect r = BeginPanel(vw, 600f, 215f + buttons * 85f);

        int winner = (gm.winnerName == "Player 1") ? 1 : 2;
        string winnerNick = OnlineSession.NameOf(winner);
        int local = OnlineSession.LocalPlayer; // 관전이면 0
        string title = (local == 0) ? winnerNick + " 승리!" : (local == winner ? "승리!" : "패배...");

        GUI.Label(new Rect(r.x, r.y + 30f, r.width, 70f), title, titleStyle);
        GUI.Label(new Rect(r.x, r.y + 105f, r.width, 45f), winnerNick + " 승리 (" + gm.endReason + ")", textStyle);

        float bx = r.x + 100f, bw = r.width - 200f;
        float by = r.y + 180f;
        if (GUI.Button(new Rect(bx, by, bw, 65f), "기록", primaryStyle)) gm.GoToRecords();
        by += 85f;
        if (inRoom)
        {
            if (GUI.Button(new Rect(bx, by, bw, 65f), "대기실", buttonStyle)) gm.GoToOnlineRoom();
            by += 85f;
        }
        if (GUI.Button(new Rect(bx, by, bw, 65f), "퇴장", buttonStyle)) gm.GoToMainMenu();
        if (GUI.Button(new Rect(bx, by + 85f, bw, 65f), "종료", buttonStyle)) gm.QuitGame();
    }

    // ---------------------------------------------------------
    // 일시정지 메뉴
    // ---------------------------------------------------------
    void DrawPause(GameManager gm, float vw)
    {
        if (gm.gameMode == GameManager.GameMode.ONLINE)
        {
            DrawOnlinePause(gm, vw);
            return;
        }

        Rect r = BeginPanel(vw, 600f, 675f);

        GUI.Label(new Rect(r.x, r.y + 30f, r.width, 70f), "일시정지", titleStyle);

        float bx = r.x + 100f, bw = r.width - 200f;
        if (GUI.Button(new Rect(bx, r.y + 130f, bw, 65f), "계속", buttonStyle)) ClosePanel();
        if (GUI.Button(new Rect(bx, r.y + 215f, bw, 65f), "설정", buttonStyle)) OpenPanel(Panel.Settings);
        if (GUI.Button(new Rect(bx, r.y + 300f, bw, 65f), "항복", buttonStyle)) panel = Panel.ConfirmSurrender;
        if (GUI.Button(new Rect(bx, r.y + 385f, bw, 65f), "재시작", buttonStyle)) gm.RestartGame();
        if (GUI.Button(new Rect(bx, r.y + 470f, bw, 65f), "메인", buttonStyle)) gm.GoToMainMenu();
        if (GUI.Button(new Rect(bx, r.y + 555f, bw, 65f), "종료", buttonStyle)) gm.QuitGame();
    }

    // 온라인: 게임은 멈추지 않는다 (시계는 서버에서 계속 간다). 설정 변경과 다시 시작은 없다
    void DrawOnlinePause(GameManager gm, float vw)
    {
        bool canResign = OnlineMatch.Instance != null && OnlineMatch.Instance.CanResign;
        Rect r = BeginPanel(vw, 600f, canResign ? 545f : 460f);

        GUI.Label(new Rect(r.x, r.y + 30f, r.width, 70f), "메뉴", titleStyle);
        GUI.Label(new Rect(r.x, r.y + 95f, r.width, 40f), "온라인 대전은 멈추지 않습니다", textStyle);

        float bx = r.x + 100f, bw = r.width - 200f;
        float by = r.y + 155f;
        if (GUI.Button(new Rect(bx, by, bw, 65f), "계속", buttonStyle)) ClosePanel();
        by += 85f;
        if (canResign)
        {
            if (GUI.Button(new Rect(bx, by, bw, 65f), "항복", buttonStyle)) panel = Panel.ConfirmSurrender;
            by += 85f;
        }
        string leave = canResign ? "퇴장" : "퇴장";
        if (GUI.Button(new Rect(bx, by, bw, 65f), leave, buttonStyle)) gm.GoToMainMenu();
        if (GUI.Button(new Rect(bx, by + 85f, bw, 65f), "종료", buttonStyle)) gm.QuitGame();
    }

    void DrawSettings(float vw)
    {
        bool pve = GameManager.Instance.gameMode == GameManager.GameMode.PVE;
        Rect r = BeginPanel(vw, 660f, pve ? 620f : 540f);
        GUI.Label(new Rect(r.x, r.y + 20, r.width, 65), "설정", titleStyle);
        GUI.Label(new Rect(r.x + 30, r.y + 120, 260, 55), "선공", textStyle);
        firstPlayer = GUI.SelectionGrid(new Rect(r.x + 300, r.y + 120, 330, 55), firstPlayer - 1,
            new[] { "Player 1", "Player 2" }, 2, buttonStyle) + 1;
        GUI.Label(new Rect(r.x + 30, r.y + 200, 260, 55), "제한 시간 (분)", textStyle);
        playMinutes = GUI.TextField(new Rect(r.x + 300, r.y + 200, 330, 55), playMinutes, 2, fieldStyle);
        if (pve)
        {
            GUI.Label(new Rect(r.x + 30, r.y + 280, 260, 55), "AI 난이도", textStyle);
            difficulty = GUI.SelectionGrid(new Rect(r.x + 300, r.y + 280, 330, 55), difficulty,
                new[] { "쉬움", "보통", "어려움" }, 3, buttonStyle);
        }
        float by = r.y + (pve ? 360 : 280);
        if (GUI.Button(new Rect(r.x + 80, by, 500, 56),
            Screen.fullScreen ? "창모드" : "전체화면", buttonStyle))
            QuoridorDisplay.Toggle();
        if (GUI.Button(new Rect(r.x + 80, by + 76, 500, 60), "저장", buttonStyle))
        {
            int minutes;
            if (!int.TryParse(playMinutes, out minutes)) minutes = GameSettings.PlayTimeMinutes;
            GameSettings.PlayTimeMinutes = minutes;
            GameSettings.FirstPlayer = firstPlayer;
            GameSettings.Difficulty = (GameSettings.AIDifficulty)difficulty;
            GameSettings.Save();
            panel = Panel.Pause;
        }
        if (GUI.Button(new Rect(r.x + 80, by + 152, 500, 60), "취소", buttonStyle)) panel = Panel.Pause;
    }

    // ---------------------------------------------------------
    // 항복 확인 창
    // ---------------------------------------------------------
    void DrawConfirmSurrender(GameManager gm, float vw)
    {
        Rect r = BeginPanel(vw, 600f, 330f);

        if (gm.gameMode == GameManager.GameMode.ONLINE)
        {
            // 온라인: 내가 항복한다. 결과는 서버가 양쪽에 알려 준다
            GUI.Label(new Rect(r.x, r.y + 30f, r.width, 70f), "항복", titleStyle);
            GUI.Label(new Rect(r.x, r.y + 110f, r.width, 45f), "이 판을 항복하시겠습니까?", textStyle);
            if (GUI.Button(new Rect(r.x + 80f, r.y + 215f, 200f, 65f), "항복", buttonStyle))
            {
                if (OnlineMatch.Instance != null) OnlineMatch.Instance.Resign();
                ClosePanel();
            }
            if (GUI.Button(new Rect(r.xMax - 280f, r.y + 215f, 200f, 65f), "취소", buttonStyle))
                panel = Panel.Pause;
            return;
        }

        // PVE에서는 사람(Player 1)이, PVP에서는 현재 턴인 플레이어가 항복한다.
        bool p1Surrenders = gm.gameMode == GameManager.GameMode.PVE
                            || gm.currentTurn == GameManager.TurnState.Player1;
        string loser = p1Surrenders ? "Player 1" : "Player 2";
        string winner = p1Surrenders ? "Player 2" : "Player 1";

        GUI.Label(new Rect(r.x, r.y + 30f, r.width, 70f), "항복", titleStyle);
        GUI.Label(new Rect(r.x, r.y + 110f, r.width, 45f), loser + "이(가) 항복하시겠습니까?", textStyle);

        float bw = 200f;
        if (GUI.Button(new Rect(r.x + 80f, r.y + 215f, bw, 65f), "항복", buttonStyle))
        {
            panel = Panel.None;
            gm.EndGame(winner, "항복");
        }
        if (GUI.Button(new Rect(r.xMax - 80f - bw, r.y + 215f, bw, 65f), "취소", buttonStyle))
            panel = Panel.Pause;
    }

    // 화면을 어둡게 덮고 가운데에 패널 배경을 그린 뒤 그 영역을 돌려준다.
    Rect BeginPanel(float vw, float w, float h)
    {
        QuoridorGUI.Dim(vw);
        Rect r = new Rect((vw - w) / 2f, (RefHeight - h) / 2f, w, h);
        QuoridorGUI.Window(r); // 설정 창과 같은 틀
        return r;
    }

    void EnsureStyles()
    {
        QuoridorGUI.Ensure();
        if (titleStyle != null && titleStyle.font != null) return;

        titleStyle = new GUIStyle(GUI.skin.label);
        titleStyle.font = QuoridorUIFont.Get();
        titleStyle.fontSize = 48;
        titleStyle.fontStyle = FontStyle.Bold;
        titleStyle.alignment = TextAnchor.MiddleCenter;
        titleStyle.normal.textColor = QuoridorGUI.TextColor;

        textStyle = new GUIStyle(GUI.skin.label);
        textStyle.font = QuoridorUIFont.Get();
        textStyle.fontSize = 26;
        textStyle.alignment = TextAnchor.MiddleCenter;
        textStyle.normal.textColor = QuoridorGUI.MutedColor;

        buttonStyle = new GUIStyle(QuoridorGUI.Button) { fontSize = 26 };
        fieldStyle = new GUIStyle(QuoridorGUI.Field) { fontSize = 26, alignment = TextAnchor.MiddleCenter };
        primaryStyle = new GUIStyle(QuoridorGUI.PrimaryButton) { fontSize = 26 };
        QuoridorGUI.CenterButtonText(buttonStyle);
        QuoridorGUI.CenterButtonText(primaryStyle);
    }
}
