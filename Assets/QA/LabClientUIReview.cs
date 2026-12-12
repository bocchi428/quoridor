#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using QuoridorOnline;
using UnityEngine;
using UnityEngine.SceneManagement;

// Opt-in player checks without desktop input, so background captures cannot click another application.
public sealed class LabClientUIReview : MonoBehaviour
{
    string output;
    string createdRoom;
    OnlineClient client;
    ClientWebSocket peer;
    int passed;
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        string[] args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-labUIReview");
        if (i < 0 || i + 1 >= args.Length) return;
        var go = new GameObject("Lab client UI review");
        DontDestroyOnLoad(go);
        var review = go.AddComponent<LabClientUIReview>();
        review.output = args[i + 1];
        Directory.CreateDirectory(review.output);
        Application.runInBackground = true;
        SceneManager.sceneLoaded += RemoveCoach;
        review.StartCoroutine(review.Guarded());
    }

    static void RemoveCoach(Scene scene, LoadSceneMode mode)
    {
        if (!ReplaySession.IsReplaying || GameManager.Instance == null) return;
        var coach = GameManager.Instance.GetComponent<CoachReplayUI>();
        if (coach != null) DestroyImmediate(coach); // no coach preference or API requests during layout checks
    }

    IEnumerator Guarded()
    {
        var routines = new Stack<IEnumerator>();
        routines.Push(Run());
        string failure = null;
        while (routines.Count > 0)
        {
            object next;
            try
            {
                var routine = routines.Peek();
                if (!routine.MoveNext()) { routines.Pop(); continue; }
                next = routine.Current;
            }
            catch (Exception e) { failure = e.ToString(); break; }
            if (next is IEnumerator nested) routines.Push(nested);
            else yield return next;
        }
        if (client != null && client.Room != null && client.Room.id == createdRoom)
        {
            client.LeaveRoom();
            yield return new WaitForSecondsRealtime(.5f);
        }
        if (peer != null) { peer.Abort(); peer.Dispose(); }
        SceneManager.sceneLoaded -= RemoveCoach;
        File.WriteAllText(Path.Combine(output, "result.txt"), failure == null
            ? "PASS: " + passed + " checks" : "FAIL: " + failure);
        Debug.Log("LAB_UI_REVIEW: " + (failure == null ? "PASS " + passed : "FAIL " + failure));
        Application.Quit(failure == null ? 0 : 1);
    }

    IEnumerator Run()
    {
        yield return new WaitForSecondsRealtime(1f);
        yield return Capture("main");
        MainMenuManager menu = FindObjectOfType<MainMenuManager>();
        menu.OnClickPVE();
        yield return Capture("settings");
        FindObjectOfType<SettingsPanel>().Close();
        MenuPagesUI.Open(MenuPagesUI.Page.Record);
        yield return Capture("records");
        Call(FindObjectOfType<MenuPagesUI>(), "Close");

        ReplayData replay = null;
        foreach (GameRecord record in GameRecords.Load())
        {
            if (record.turnCount < 22 || !ReplayStorage.Exists(record.gameId)) continue;
            replay = ReplayStorage.Load(record.gameId);
            if (replay != null) break;
        }
        Check(replay != null, "Existing replay available for long-row checks");
        ReplaySession.Begin(replay);
        ReplaySession.AutoPlay = false;
        ReplaySession.PrepareSeek(21);
        yield return SceneManager.LoadSceneAsync("SampleScene");
        float deadline = Time.realtimeSinceStartup + 15f;
        ReplayPlayer player;
        do
        {
            yield return null;
            player = FindObjectOfType<ReplayPlayer>();
        } while ((player == null || player.IsSeeking || player.IsBusy || player.AppliedTurns < 21) && Time.realtimeSinceStartup < deadline);
        Check(player != null && player.AppliedTurns == 21 && !player.IsBusy, "Replay seeks to the long wall-placement turn");
        yield return Capture("replay");
        var ui = FindObjectOfType<ReplayUI>();
        float[] heights = (float[])typeof(ReplayUI).GetField("rowHeights", Private).GetValue(ui);
        Check(heights != null && Array.Exists(heights, height => height > 76f), "Long replay descriptions expand their rows");
        Check(heights != null && Array.TrueForAll(heights, height => height >= 76f), "Replay rows retain readable minimum height");
        Call(ui, "ExitToRecords");
        yield return null;
        yield return new WaitForSecondsRealtime(.5f);
        Call(FindObjectOfType<MenuPagesUI>(), "Close");

        Check(OnlineClient.SavedUrl == OnlineClient.LabServerUrl, "Saved localhost address cannot redirect the lobby");
        client = OnlineClient.Instance;
        // A review process must never resume or overwrite the user's saved online seat.
        typeof(OnlineClient).GetField("persistPreferences", Private).SetValue(client, false);
        OnlineLobbyUI.OpenFromMenu();
        deadline = Time.realtimeSinceStartup + 12f;
        while (client.Status != OnlineClient.State.Online && Time.realtimeSinceStartup < deadline) yield return null;
        Check(client.Status == OnlineClient.State.Online, "Online menu connects automatically to the lab");
        Check(!client.InRoom, "Lab review starts outside existing rooms");
        yield return new WaitForSecondsRealtime(.5f);
        yield return Capture("lab-lobby");

        string title = "UI 확인 " + Guid.NewGuid().ToString("N").Substring(0, 6);
        client.CreateRoom(title, "4387", new NetRoomSettings { allowSpectators = false });
        deadline = Time.realtimeSinceStartup + 8f;
        while (!client.InRoom && Time.realtimeSinceStartup < deadline) yield return null;
        Check(client.InRoom && client.Room.title == title, "Room creation reaches the deployed lab server");
        createdRoom = client.Room.id;
        peer = new ClientWebSocket();
        Task connect = peer.ConnectAsync(new Uri(OnlineClient.LabServerUrl), CancellationToken.None);
        yield return Wait(connect);
        Task hello = Send(new NetMessage(Net.Hello) { name = "연결 확인" });
        yield return Wait(hello);
        Task<NetMessage> welcomed = Receive(Net.Welcome);
        yield return Wait(welcomed);
        Task join = Send(new NetMessage(Net.Join) { roomId = createdRoom, password = "4387" });
        yield return Wait(join);
        Task<NetMessage> joined = Receive(Net.Joined);
        yield return Wait(joined);
        deadline = Time.realtimeSinceStartup + 8f;
        while (client.Room.members.Count < 2 && Time.realtimeSinceStartup < deadline) yield return null;
        Check(client.Room.members.Count == 2, "A second client joins the same lab room");
        yield return Capture("lab-room");
        Task leave = Send(new NetMessage(Net.Leave));
        yield return Wait(leave);
        Task<NetMessage> left = Receive(Net.Left);
        yield return Wait(left);
        client.LeaveRoom();
        client.Send(Net.Rooms);
        yield return new WaitForSecondsRealtime(1f);
        Check(!client.InRoom && !client.Rooms.Exists(room => room.id == createdRoom), "Temporary lab room is cleaned up");
        string nickname = client.Nickname;
        client.ConnectToLab(nickname);
        client.Disconnect();
        client.ConnectToLab(nickname);
        deadline = Time.realtimeSinceStartup + 24f;
        while (client.Status != OnlineClient.State.Online && Time.realtimeSinceStartup < deadline) yield return null;
        Check(client.Status == OnlineClient.State.Online, "Cancel and reconnect uses a fresh socket");
        yield return new WaitForSecondsRealtime(.5f);
        Check(client.Status == OnlineClient.State.Online && string.IsNullOrEmpty(client.LastError), "Cancelled socket errors cannot overwrite the new connection");
        yield return Capture("lab-lobby-final");
    }

    IEnumerator Capture(string name)
    {
        Canvas.ForceUpdateCanvases();
        yield return new WaitForEndOfFrame();
        Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(output, name + ".png"), shot.EncodeToPNG());
        Destroy(shot);
    }

    IEnumerator Wait(Task task)
    {
        float deadline = Time.realtimeSinceStartup + 12f;
        while (!task.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
        Check(task.IsCompleted && !task.IsFaulted && !task.IsCanceled, "Peer WebSocket operation completed");
    }

    Task Send(NetMessage message)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(message));
        return peer.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);
    }

    async Task<NetMessage> Receive(string type)
    {
        byte[] buffer = new byte[16384];
        using (var timeout = new CancellationTokenSource(10000))
        {
            while (true)
            {
                int size = 0;
                WebSocketReceiveResult result;
                do
                {
                    result = await peer.ReceiveAsync(new ArraySegment<byte>(buffer, size, buffer.Length - size), timeout.Token);
                    size += result.Count;
                } while (!result.EndOfMessage);
                NetMessage message = JsonUtility.FromJson<NetMessage>(Encoding.UTF8.GetString(buffer, 0, size));
                if (message.type == type) return message;
                if (message.type == Net.Error) throw new Exception(message.message);
            }
        }
    }

    void Check(bool ok, string description)
    {
        if (!ok) throw new Exception(description);
        passed++;
        Debug.Log("LAB_UI_PASS: " + description);
    }

    static void Call(object target, string method)
    {
        if (target == null) throw new Exception("Missing UI for " + method);
        target.GetType().GetMethod(method, Private).Invoke(target, null);
    }
}
#endif
