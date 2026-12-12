using System.Collections.Generic;
using QuoridorOnline;
using UnityEngine;
using UnityEngine.SceneManagement;

// 메인 메뉴의 "온라인" 버튼과 온라인 로비 (접속 → 방 목록 → 방).
// 씬 파일은 바꾸지 않고, MainUI 씬이 열릴 때 코드로 붙는다.
// 방장이 시작을 누르면 OnlineClient 가 양쪽 모두 게임 씬으로 넘긴다.
public class OnlineLobbyUI : MonoBehaviour
{
    private const string MenuSceneName = "MainUI";
    private const float ContentWidth = 1400f;

    private OnlineClient client;
    private bool open;
    private List<Canvas> hiddenCanvases;
    private bool buttonCloned;
    private static OnlineLobbyUI instance;

    // 메인 메뉴가 직접 "온라인" 항목을 그릴 때 쓴다
    public static bool IsOpen { get { return instance != null && instance.open; } }
    public static void OpenFromMenu() { if (instance != null) instance.Open(); }

    // 접속 화면
    private string nickname = "";

    // 방 만들기 / 코드로 참가
    private string newTitle = "";
    private string newPassword = "";
    private NetRoomSettings newSettings = new NetRoomSettings();
    private string joinCode = "";
    private string joinPassword = "";
    private string roomQuery = "";

    private string notice = "";      // 화면 아래에 보여 주는 안내 (서버 오류는 client.LastError)
    private string chatInput = "";
    private Vector2 listScroll, chatScroll;
    private int chatSeen;

    private static readonly string[] FirstLabels = { "무작위", "방장", "참가자" };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        SceneManager.sceneLoaded += (scene, mode) => Attach(scene);
        Attach(SceneManager.GetActiveScene());
    }

    static void Attach(Scene scene)
    {
        if (scene.name != MenuSceneName) return;
        if (FindObjectOfType<OnlineLobbyUI>() != null) return;
        new GameObject("Online lobby").AddComponent<OnlineLobbyUI>();
    }

    void Start()
    {
        MainMenuManager menu = FindObjectOfType<MainMenuManager>();
        if (menu != null && !string.IsNullOrEmpty(menu.gameSceneName)) OnlineClient.GameSceneName = menu.gameSceneName;

        nickname = OnlineClient.SavedNickname;
        if (LooksLikeAddress(nickname)) nickname = ""; // 예전에 닉네임 칸에 주소를 적어 둔 경우

        // Rule 버튼 아래에 같은 모양의 버튼을 하나 더 둔다 (메뉴 글꼴에 한글이 없어 영어로 적는다)
        // 블록 메뉴(SoftMainMenu)는 온라인 항목을 스스로 그리므로 버튼을 따로 만들지 않는다
        instance = this;
        if (FindObjectOfType<SoftMainMenu>() != null) buttonCloned = true;
        else buttonCloned = QuoridorGUI.CloneButton("PVPButton", new Vector2(0f, -262f), "온라인", Open) != null;

        // 게임이 끝나고 대기실로 돌아왔거나, 방에 들어가 있는 채로 메뉴에 왔으면 바로 연다
        bool inRoom = OnlineClient.Exists && OnlineClient.Instance.InRoom;
        // (게임이 끝나고 기록 창을 보러 온 경우에는 기록 창이 먼저다. 그 창을 닫으면 대기실이 열린다)
        if ((OnlineSession.OpenLobbyOnMenu || inRoom) && !MenuPagesUI.ShowsPage) Open();
        OnlineSession.OpenLobbyOnMenu = false;
    }

    void Open()
    {
        if (open) return;
        open = true;
        client = OnlineClient.Instance;
        notice = "";
        chatSeen = -1;
        hiddenCanvases = QuoridorGUI.HideCanvases();
        Input.imeCompositionMode = IMECompositionMode.On; // 닉네임·채팅에 한글 입력
        if (client.Status == OnlineClient.State.Online && !client.InRoom) client.Send(Net.Rooms);
        else if (client.Status == OnlineClient.State.Offline && !string.IsNullOrWhiteSpace(nickname))
            client.ConnectToLab(nickname);
    }

    // 로비를 닫는다. 방에 있으면 방에서 나간다 (연결은 유지: 다시 열면 바로 목록이 보인다)
    void Close()
    {
        if (!open) return;
        if (client != null && client.InRoom) client.LeaveRoom();
        open = false;
        Input.imeCompositionMode = IMECompositionMode.Auto;
        QuoridorGUI.ShowCanvases(hiddenCanvases);
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
        Input.imeCompositionMode = IMECompositionMode.Auto;
    }

    void Update()
    {
        if (!open) return;
        if (Input.GetKeyDown(KeyCode.Escape) && (client == null || !client.InRoom)) Close();
    }

    // ---------------------------------------------------------
    // 그리기
    // ---------------------------------------------------------
    void OnGUI()
    {
        Matrix4x4 old;

        if (!open)
        {
            // 메뉴 버튼을 복제하지 못했을 때만 직접 그린다
            if (!buttonCloned)
            {
                QuoridorGUI.BeginCanvas(out old);
                if (GUI.Button(new Rect(760f, 767f, 400f, 70f), "온라인", QuoridorGUI.Button)) Open();
                QuoridorGUI.End(old);
            }
            return;
        }

        float vw = QuoridorGUI.Begin(out old);
        GUI.depth = -30;
        QuoridorGUI.Dim(vw); // 뒤의 메뉴 배경이 비쳐 보인다 (게임 설정 창과 같은 방식)

        bool connected = client.Status == OnlineClient.State.Online;
        if (!client.InRoom && !connected)
        {
            DrawConnect(vw); // 작은 창 하나
            QuoridorGUI.End(old);
            return;
        }

        float w = Mathf.Min(ContentWidth, vw - 150f);
        Rect area = new Rect((vw - w) / 2f, 62f, w, QuoridorGUI.RefHeight - 124f);
        QuoridorGUI.Window(new Rect(area.x - 44f, 24f, area.width + 88f, QuoridorGUI.RefHeight - 48f));

        if (client.InRoom) DrawRoom(area);
        else DrawList(area);

        // 아래쪽: 오류 / 안내
        string error = client.LastError;
        string line = !string.IsNullOrEmpty(error) ? error : notice;
        if (!string.IsNullOrEmpty(line))
        {
            Color color = !string.IsNullOrEmpty(error) ? QuoridorGUI.WarnColor : QuoridorGUI.AccentColor;
            QuoridorGUI.Label(new Rect(area.x, area.yMax - 34f, area.width - 420f, 34f), line, QuoridorGUI.Text, color);
        }

        QuoridorGUI.End(old);
    }

    void Header(Rect area, string title, string sub)
    {
        QuoridorGUI.Cell(new Rect(area.x, area.y, area.width, 50f), title, QuoridorGUI.TextColor, 36);
        if (!string.IsNullOrEmpty(sub))
            QuoridorGUI.Label(new Rect(area.x, area.y + 52f, area.width, 30f), sub, QuoridorGUI.Text, QuoridorGUI.MutedColor);
    }

    // The deployed lab server is selected by the client, never by a player-entered address.
    void DrawConnect(float vw)
    {
        bool busy = client.Status == OnlineClient.State.Connecting || client.Reconnecting;
        string error = client.LastError;
        string line = !string.IsNullOrEmpty(error) ? error : notice;
        Rect panel = new Rect((vw - 760f) / 2f, (QuoridorGUI.RefHeight - 440f) / 2f, 760f, 440f);
        QuoridorGUI.Window(panel);
        if (QuoridorGUI.WindowHeader(panel, "온라인"))
        {
            if (busy) client.Disconnect();
            Close();
            return;
        }

        float x = panel.x + 48f, w = panel.width - 96f;
        GUI.enabled = !busy;
        QuoridorGUI.Label(new Rect(x, panel.y + 126f, w, 38f), "닉네임",
            QuoridorGUI.Heading, QuoridorGUI.TextColor, TextAnchor.MiddleLeft);
        nickname = GUI.TextField(new Rect(x, panel.y + 172f, w, 56f), nickname,
            Net.MaxNameLength, QuoridorGUI.Field);
        if (!string.IsNullOrEmpty(line))
            QuoridorGUI.Label(new Rect(x, panel.y + 240f, w, 60f), line, QuoridorGUI.Small,
                !string.IsNullOrEmpty(error) ? QuoridorGUI.WarnColor : QuoridorGUI.AccentColor);

        float half = (w - 16f) / 2f;
        if (GUI.Button(new Rect(x, panel.y + 316f, half, 64f), busy ? "연결 중" : "접속", QuoridorGUI.PrimaryButton))
        {
            string name = nickname.Trim();
            if (name.Length == 0 || LooksLikeAddress(name)) notice = "닉네임을 입력해 주세요.";
            else
            {
                notice = "";
                client.ConnectToLab(name);
            }
        }
        GUI.enabled = true;
        if (GUI.Button(new Rect(x + half + 16f, panel.y + 316f, half, 64f), busy ? "취소" : "뒤로", QuoridorGUI.Button))
        {
            if (busy) client.Disconnect();
            Close();
        }
    }

    // 닉네임 칸에 주소를 적은 것 같은가 (192.168.0.5, localhost:5300, ws://...)
    static bool LooksLikeAddress(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        string t = s.Trim().ToLowerInvariant();
        if (t.StartsWith("localhost") || t.Contains("://")) return true;
        int digits = 0, dots = 0;
        foreach (char ch in t)
        {
            if (ch >= '0' && ch <= '9') digits++;
            else if (ch == '.') dots++;
            else if (ch != ':') return false;
        }
        return digits > 0 && dots >= 2;
    }

    // ---- 방 목록 ----
    void DrawList(Rect area)
    {
        Header(area, "온라인", client.Nickname);

        float top = area.y + 100f;
        float bottom = area.yMax - 110f;
        float rightW = 480f;
        float leftW = area.width - rightW - 30f;

        // 왼쪽: 공개 방 목록
        Rect left = new Rect(area.x, top, leftW, bottom - top);
        QuoridorGUI.Fill(left, QuoridorGUI.PanelLightColor);
        QuoridorGUI.Label(new Rect(left.x + 20f, left.y + 14f, 120f, 34f), "방 목록", QuoridorGUI.Heading, QuoridorGUI.TextColor);
        QuoridorGUI.Label(new Rect(left.x + 144f, left.y + 14f, 48f, 34f), "검색", QuoridorGUI.Small, QuoridorGUI.MutedColor);
        string query = GUI.TextField(new Rect(left.x + 202f, left.y + 12f, left.width - 372f, 38f), roomQuery, 30, QuoridorGUI.Field);
        if (query != roomQuery) { roomQuery = query; listScroll = Vector2.zero; }
        if (GUI.Button(new Rect(left.xMax - 150f, left.y + 12f, 130f, 36f), "새로고침", QuoridorGUI.SmallButton)) client.Send(Net.Rooms);

        string search = roomQuery.Trim();
        List<NetRoomSummary> rooms = search.Length == 0 ? client.Rooms : client.Rooms.FindAll(room =>
            (room.title ?? "").IndexOf(search, System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            (room.id ?? "").IndexOf(search, System.StringComparison.OrdinalIgnoreCase) >= 0);
        const float rowH = 86f;
        Rect view = new Rect(left.x + 12f, left.y + 60f, left.width - 24f, left.height - 72f);
        Rect content = new Rect(0f, 0f, view.width - 24f, Mathf.Max(view.height, rooms.Count * rowH));
        listScroll = GUI.BeginScrollView(view, listScroll, content);
        if (rooms.Count == 0)
        {
            QuoridorGUI.Label(new Rect(10f, 20f, content.width - 20f, 60f),
                search.Length == 0 ? "방 없음" : "검색 결과 없음", QuoridorGUI.Text, QuoridorGUI.MutedColor);
        }
        for (int i = 0; i < rooms.Count; i++)
        {
            NetRoomSummary r = rooms[i];
            Rect row = new Rect(0f, i * rowH, content.width, rowH - 8f);
            QuoridorGUI.Fill(row, QuoridorGUI.PanelColor);

            string title = (r.locked ? "[잠금] " : "") + r.title;
            QuoridorGUI.Cell(new Rect(row.x + 14f, row.y + 8f, row.width - 280f, 32f), title, QuoridorGUI.TextColor, 22);

            string status = r.status == Net.StatusPlaying ? "게임 중" : (r.status == Net.StatusEnded ? "게임 끝" : "대기 중");
            string info = "코드 " + r.id + "  ·  방장 " + r.host + "  ·  " + r.players + "/2명"
                          + (r.spectators > 0 ? " (관전 " + r.spectators + ")" : "")
                          + "  ·  " + status + "  ·  " + r.settings.timeMinutes + "분"
                          + (r.settings.allowHints ? "  ·  AI 추천" : "");
            QuoridorGUI.Cell(new Rect(row.x + 14f, row.y + 44f, row.width - 280f, 28f), info, QuoridorGUI.MutedColor, 17);

            bool canPlay = r.players < 2 && r.status != Net.StatusPlaying;
            GUI.enabled = canPlay;
            if (GUI.Button(new Rect(row.xMax - 250f, row.y + 16f, 110f, 46f), "참가", QuoridorGUI.SmallButton)) JoinFromList(r, false);
            GUI.enabled = r.settings.allowSpectators;
            if (GUI.Button(new Rect(row.xMax - 130f, row.y + 16f, 110f, 46f), "관전", QuoridorGUI.SmallButton)) JoinFromList(r, true);
            GUI.enabled = true;
        }
        GUI.EndScrollView();

        // 오른쪽 위: 방 만들기
        float x = area.xMax - rightW;
        Rect create = new Rect(x, top, rightW, 470f);
        QuoridorGUI.Fill(create, QuoridorGUI.PanelLightColor);
        float cx = create.x + 20f, cy = create.y + 14f, cw = create.width - 40f;
        QuoridorGUI.Label(new Rect(cx, cy, cw, 34f), "생성", QuoridorGUI.Heading, QuoridorGUI.TextColor);
        cy += 48f;

        QuoridorGUI.Label(new Rect(cx, cy + 6f, 130f, 34f), "제목", QuoridorGUI.Text, QuoridorGUI.TextColor);
        newTitle = GUI.TextField(new Rect(cx + 130f, cy, cw - 130f, 44f), newTitle, Net.MaxTitleLength, QuoridorGUI.Field);
        cy += 56f;

        QuoridorGUI.Label(new Rect(cx, cy + 6f, 130f, 34f), "비밀번호", QuoridorGUI.Text, QuoridorGUI.TextColor);
        newPassword = Digits(GUI.TextField(new Rect(cx + 130f, cy, 130f, 44f), newPassword, 4, QuoridorGUI.Field));
        cy += 60f;

        cy = DrawSettings(cx, cy, cw, newSettings, true, null);

        if (GUI.Button(new Rect(cx, cy + 6f, cw, 56f), "생성", QuoridorGUI.PrimaryButton))
        {
            if (newPassword.Length != 0 && newPassword.Length != 4) notice = "비밀번호는 숫자 4자리여야 합니다.";
            else
            {
                notice = "";
                client.ClearError();
                string title = newTitle.Trim().Length > 0 ? newTitle.Trim() : client.Nickname + "의 방";
                client.CreateRoom(title, newPassword, newSettings.Clone());
            }
        }

        // 오른쪽 아래: 코드로 참가 (비공개 방, 목록에서 고른 잠긴 방)
        Rect join = new Rect(x, create.yMax + 20f, rightW, bottom - create.yMax - 20f);
        QuoridorGUI.Fill(join, QuoridorGUI.PanelLightColor);
        float jx = join.x + 20f, jy = join.y + 14f, jw = join.width - 40f;
        QuoridorGUI.Label(new Rect(jx, jy, jw, 34f), "코드 참가", QuoridorGUI.Heading, QuoridorGUI.TextColor);
        jy += 42f;
        float fieldWidth = (jw - 16f) / 2f;
        QuoridorGUI.Cell(new Rect(jx, jy, fieldWidth, 32f), "방 코드", QuoridorGUI.MutedColor, 17);
        QuoridorGUI.Cell(new Rect(jx + fieldWidth + 16f, jy, fieldWidth, 32f), "비밀번호", QuoridorGUI.MutedColor, 17);
        jy += 36f;
        joinCode = GUI.TextField(new Rect(jx, jy, fieldWidth, 44f), joinCode, 4, QuoridorGUI.Field).ToUpperInvariant();
        joinPassword = Digits(GUI.TextField(new Rect(jx + fieldWidth + 16f, jy, fieldWidth, 44f), joinPassword, 4, QuoridorGUI.Field));
        jy += 60f;
        GUI.enabled = joinCode.Trim().Length == 4;
        if (GUI.Button(new Rect(jx, jy, jw / 2f - 8f, 50f), "참가", QuoridorGUI.Button)) Join(joinCode, joinPassword, false);
        if (GUI.Button(new Rect(jx + jw / 2f + 8f, jy, jw / 2f - 8f, 50f), "관전", QuoridorGUI.Button)) Join(joinCode, joinPassword, true);
        GUI.enabled = true;

        // 아래 버튼
        float by = area.yMax - 92f;
        if (GUI.Button(new Rect(area.xMax - 400f, by, 190f, 52f), "연결 해제", QuoridorGUI.Button))
        {
            client.Disconnect();
            notice = "";
        }
        if (GUI.Button(new Rect(area.xMax - 190f, by, 190f, 52f), "뒤로", QuoridorGUI.Button)) Close();
    }

    void JoinFromList(NetRoomSummary r, bool spectate)
    {
        if (r.locked && !(joinCode == r.id && joinPassword.Length == 4))
        {
            // 잠긴 방: 코드를 채워 주고 비밀번호를 받는다
            joinCode = r.id;
            joinPassword = "";
            client.ClearError();
            notice = "잠긴 방입니다. 오른쪽 아래에 비밀번호를 넣고 참가를 누르세요.";
            return;
        }
        Join(r.id, r.locked ? joinPassword : "", spectate);
    }

    void Join(string code, string password, bool spectate)
    {
        notice = "";
        client.ClearError();
        client.JoinRoom(code.Trim().ToUpperInvariant(), password, spectate);
    }

    static string Digits(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        foreach (char ch in s) if (ch >= '0' && ch <= '9') sb.Append(ch);
        return sb.ToString();
    }

    // 방 설정 줄들. editable 이 아니면 값만 보여 준다. 바뀌면 onChanged 를 부른다. 다음 y 를 돌려준다.
    float DrawSettings(float x, float y, float w, NetRoomSettings s, bool editable, System.Action onChanged)
    {
        bool changed = false;
        bool wasEnabled = GUI.enabled;
        float labelW = 130f;

        // 제한 시간
        QuoridorGUI.Label(new Rect(x, y + 6f, labelW, 34f), "제한 시간", QuoridorGUI.Text, QuoridorGUI.TextColor);
        GUI.enabled = wasEnabled && editable;
        if (GUI.Button(new Rect(x + labelW, y, 50f, 44f), "-", QuoridorGUI.Button)) { s.timeMinutes = StepTime(s.timeMinutes, -1); changed = true; }
        GUI.enabled = wasEnabled;
        QuoridorGUI.Label(new Rect(x + labelW + 50f, y + 6f, 110f, 34f), s.timeMinutes + "분", QuoridorGUI.Text, Color.white, TextAnchor.UpperCenter);
        GUI.enabled = wasEnabled && editable;
        if (GUI.Button(new Rect(x + labelW + 160f, y, 50f, 44f), "+", QuoridorGUI.Button)) { s.timeMinutes = StepTime(s.timeMinutes, 1); changed = true; }
        GUI.enabled = wasEnabled;
        y += 54f;

        // 선공
        QuoridorGUI.Label(new Rect(x, y + 6f, labelW, 34f), "선공", QuoridorGUI.Text, QuoridorGUI.TextColor);
        GUI.enabled = wasEnabled && editable;
        int first = GUI.SelectionGrid(new Rect(x + labelW, y, w - labelW, 44f), s.firstPlayer, FirstLabels, 3, QuoridorGUI.SmallButton);
        if (first != s.firstPlayer) { s.firstPlayer = first; changed = true; }
        y += 54f;

        // 켜고 끄는 설정
        bool hints = QuoridorGUI.Toggle(new Rect(x, y, w, 36f), s.allowHints, "AI 추천");
        if (hints != s.allowHints) { s.allowHints = hints; changed = true; }
        y += 40f;
        bool spectators = QuoridorGUI.Toggle(new Rect(x, y, w, 36f), s.allowSpectators, "관전 허용");
        if (spectators != s.allowSpectators) { s.allowSpectators = spectators; changed = true; }
        y += 44f;
        GUI.enabled = wasEnabled;

        if (changed && onChanged != null) onChanged();
        return y;
    }

    private static readonly int[] TimeSteps = { 1, 2, 3, 5, 10, 15, 20, 30, 45, 60 };

    static int StepTime(int minutes, int direction)
    {
        int index = 0;
        for (int i = 0; i < TimeSteps.Length; i++) if (TimeSteps[i] <= minutes) index = i;
        index = Mathf.Clamp(index + direction, 0, TimeSteps.Length - 1);
        return TimeSteps[index];
    }

    // ---- 방 ----
    void DrawRoom(Rect area)
    {
        NetRoom room = client.Room;
        NetMember me = client.Me;
        bool host = me != null && me.host;
        bool playing = room.status == Net.StatusPlaying;

        Header(area, (room.locked ? "[잠금] " : "") + room.title,
            "코드 · " + room.id);

        float top = area.y + 100f;
        float bottom = area.yMax - 110f;
        float leftW = 620f;

        // 왼쪽 위: 참가자
        Rect members = new Rect(area.x, top, leftW, 330f);
        QuoridorGUI.Fill(members, QuoridorGUI.PanelLightColor);
        QuoridorGUI.Label(new Rect(members.x + 20f, members.y + 14f, 300f, 34f), "참가자", QuoridorGUI.Heading, QuoridorGUI.TextColor);

        float my = members.y + 58f;
        NetMember p1 = null, p2 = null;
        int spectatorCount = 0;
        foreach (NetMember m in room.members)
        {
            if (m.seat == 0) p1 = m;
            else if (m.seat == 1) p2 = m;
            else spectatorCount++;
        }
        my = DrawSeat(members, my, "Player 1 (아래쪽)", p1, room, host);
        my = DrawSeat(members, my, "Player 2 (위쪽)", p2, room, host);

        if (spectatorCount > 0)
        {
            QuoridorGUI.Label(new Rect(members.x + 20f, my + 4f, 200f, 30f), "관전 " + spectatorCount + "명", QuoridorGUI.Small, QuoridorGUI.MutedColor);
            float sx = members.x + 130f;
            foreach (NetMember m in room.members)
            {
                if (m.seat >= 0) continue;
                string label = m.name + (m.host ? " (방장)" : "") + (m.id == room.you ? " (나)" : "");
                float lw = QuoridorGUI.Small.CalcSize(new GUIContent(label)).x + 14f;
                if (sx + lw > members.xMax - 20f) break;
                QuoridorGUI.Label(new Rect(sx, my + 4f, lw, 30f), label, QuoridorGUI.Small, m.connected ? QuoridorGUI.TextColor : QuoridorGUI.MutedColor);
                if (host && m.id != room.you)
                {
                    if (GUI.Button(new Rect(sx + lw - 6f, my + 4f, 26f, 26f), "x", QuoridorGUI.SmallButton)) Kick(m);
                    lw += 28f;
                }
                sx += lw + 8f;
            }
        }

        // 왼쪽 아래: 방 설정
        Rect settings = new Rect(area.x, members.yMax + 20f, leftW, bottom - members.yMax - 20f);
        QuoridorGUI.Fill(settings, QuoridorGUI.PanelLightColor);
        QuoridorGUI.Label(new Rect(settings.x + 20f, settings.y + 14f, settings.width - 40f, 34f),
            "방 설정", QuoridorGUI.Heading, QuoridorGUI.TextColor);
        DrawSettings(settings.x + 20f, settings.y + 62f, settings.width - 40f, room.settings, host && !playing,
            () => client.Send(new NetMessage(Net.Settings) { settings = room.settings.Clone() }));

        // 오른쪽: 채팅
        Rect chat = new Rect(area.x + leftW + 30f, top, area.width - leftW - 30f, bottom - top);
        QuoridorGUI.Fill(chat, QuoridorGUI.PanelLightColor);
        QuoridorGUI.Label(new Rect(chat.x + 20f, chat.y + 14f, 300f, 34f), "채팅", QuoridorGUI.Heading, QuoridorGUI.TextColor);
        DrawChat(new Rect(chat.x + 16f, chat.y + 58f, chat.width - 32f, chat.height - 74f));

        // 아래 버튼
        float by = area.yMax - 92f;
        float bx = area.x;
        if (playing)
        {
            // 게임이 진행 중인데 로비에 있다 (관전하다 돌아옴 등): 다시 들어간다
            if (GUI.Button(new Rect(bx, by, 300f, 56f), "관전", QuoridorGUI.Button)) client.Send(Net.Sync);
        }
        else if (host)
        {
            bool ready = p1 != null && p2 != null && p1.connected && p2.connected;
            GUI.enabled = ready;
            string start = room.status == Net.StatusEnded ? "재대결" : "시작";
            if (GUI.Button(new Rect(bx, by, 300f, 56f), start, QuoridorGUI.PrimaryButton))
            {
                client.ClearError();
                client.Send(Net.Start);
            }
            GUI.enabled = true;
            if (!ready)
                QuoridorGUI.Label(new Rect(bx + 316f, by + 14f, 500f, 30f), "참가 대기", QuoridorGUI.Small, QuoridorGUI.MutedColor);
        }
        else
        {
            string wait = me != null && me.seat < 0 ? "관전 대기" : "시작 대기";
            QuoridorGUI.Label(new Rect(bx, by + 12f, 700f, 30f), wait, QuoridorGUI.Text, QuoridorGUI.AccentColor);
        }

        if (GUI.Button(new Rect(area.xMax - 220f, by, 220f, 56f), "퇴장", QuoridorGUI.Button))
        {
            client.LeaveRoom();
            client.ClearError();
            client.Send(Net.Rooms);
            notice = "";
        }
    }

    // 자리 한 줄: 누가 앉아 있는지, 비어 있으면 관전자가 앉을 수 있다
    float DrawSeat(Rect panel, float y, string seatName, NetMember m, NetRoom room, bool host)
    {
        Rect row = new Rect(panel.x + 12f, y, panel.width - 24f, 84f);
        QuoridorGUI.Fill(row, QuoridorGUI.PanelColor);
        QuoridorGUI.Label(new Rect(row.x + 14f, row.y + 8f, 300f, 26f), seatName, QuoridorGUI.Small, QuoridorGUI.MutedColor);

        if (m == null)
        {
            QuoridorGUI.Label(new Rect(row.x + 14f, row.y + 38f, 300f, 34f), "비어 있음", QuoridorGUI.Heading, QuoridorGUI.MutedColor);
            NetMember me = client.Me;
            if (me != null && me.seat < 0 && room.status != Net.StatusPlaying)
            {
                if (GUI.Button(new Rect(row.xMax - 170f, row.y + 18f, 150f, 48f), "참가", QuoridorGUI.SmallButton))
                {
                    client.ClearError();
                    client.Send(Net.Sit);
                }
            }
        }
        else
        {
            string name = m.name + (m.host ? "  (방장)" : "") + (m.id == room.you ? "  (나)" : "");
            QuoridorGUI.Label(new Rect(row.x + 14f, row.y + 38f, row.width - 320f, 34f), name, QuoridorGUI.Heading, QuoridorGUI.TextColor);
            if (!m.connected)
                QuoridorGUI.Label(new Rect(row.xMax - 330f, row.y + 28f, 150f, 30f), "연결 끊김", QuoridorGUI.Small, QuoridorGUI.WarnColor);
            if (host && m.id != room.you)
            {
                if (GUI.Button(new Rect(row.xMax - 170f, row.y + 18f, 150f, 48f), "추방", QuoridorGUI.SmallButton)) Kick(m);
            }
        }
        return y + 92f;
    }

    void Kick(NetMember m)
    {
        client.ClearError();
        client.Send(new NetMessage(Net.Kick) { memberId = m.id });
    }

    void DrawChat(Rect r)
    {
        // Enter 로 보내기 (입력칸이 그려지기 전에 먼저 본다)
        Event e = Event.current;
        bool enter = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                     && GUI.GetNameOfFocusedControl() == "LobbyChat";
        if (enter)
        {
            SendChat();
            e.Use();
        }

        List<string> log = client.ChatLog;
        const float lineH = 28f;
        Rect view = new Rect(r.x, r.y, r.width, r.height - 60f);
        Rect content = new Rect(0f, 0f, view.width - 24f, Mathf.Max(view.height, log.Count * lineH));
        if (log.Count != chatSeen)
        {
            chatSeen = log.Count;
            chatScroll.y = content.height; // 새 글이 오면 맨 아래로
        }
        chatScroll = GUI.BeginScrollView(view, chatScroll, content);
        if (log.Count == 0)
            QuoridorGUI.Label(new Rect(4f, 4f, content.width, 30f), "대화 없음", QuoridorGUI.Small, QuoridorGUI.MutedColor);
        for (int i = 0; i < log.Count; i++)
            QuoridorGUI.Cell(new Rect(4f, i * lineH, content.width - 8f, lineH), log[i], QuoridorGUI.TextColor, 17);
        GUI.EndScrollView();

        GUI.SetNextControlName("LobbyChat");
        chatInput = GUI.TextField(new Rect(r.x, r.yMax - 48f, r.width - 120f, 46f), chatInput, Net.MaxChatLength, QuoridorGUI.Field);
        if (GUI.Button(new Rect(r.xMax - 110f, r.yMax - 48f, 110f, 46f), "전송", QuoridorGUI.SmallButton)) SendChat();
    }

    void SendChat()
    {
        if (chatInput.Trim().Length == 0) return;
        client.SendChat(chatInput);
        chatInput = "";
    }
}
