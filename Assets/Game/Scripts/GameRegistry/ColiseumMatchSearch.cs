using System;
using System.Text;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

public sealed class ColiseumMatchSearch : MonoBehaviour
{
    public const int TimeoutSeconds = 120;
    private const int TeamFillSeconds = 90;
    private const string Protocol = "coliseum-teams-1";
    private const string ServerVersion = "v23";
    internal static int SelectedSize { get; private set; } = 2;
    internal static bool RiftSelected { get; private set; }
    internal Button Dyson { get; private set; }
    internal Button Grab { get; private set; }
    internal Button FindDuel { get; private set; }
    internal Button FindTeams { get; private set; }
    internal Button HostDuel { get; private set; }
    internal Button HostTeams { get; private set; }
    private Button host, enter, practice;
    private int searchSize, count;
    private bool allocated;
    [Serializable] private class Payload
    {
        public string protocol = Protocol;
        public string clientVersion = Application.version;
        public string serverVersion = ServerVersion;
        public string attempt, action, code;
        public string mode;
        public int size;
        public bool rankedCpu;
    }
    [Serializable] internal class Reply
    {
        public string status = "", host = "";
        public int port = 0;
        public string protocol, clientVersion, serverVersion, seat, code, mode, ascentSlot;
        public int pairLeft = -1;
        public int size = 0, count = 0, cpuName = -1;
        public bool rankedCpu = false;
    }
    private Button control;
    private EZEdgeGlow glow;

    private void StopGlow()
    {
        if (glow) Destroy(glow.gameObject);
        glow = null;
    }

    private TMP_Text label;
    private string attempt, searchMode;
    private double started;
    private int shown = -1;
    private bool cancelRequested;
#if UNITY_EDITOR
    // A local fixture owns these delegates for the lifetime of this menu component.
    private Func<Task<string>> testSignIn;
    private Func<string, string, string, Task<string>> testSend;
    private Func<double> testClock;

    internal void SetLocalTestQueue(Func<Task<string>> signIn,
        Func<string, string, string, Task<string>> send, Func<double> clock)
    {
        if (attempt != null) throw new InvalidOperationException("A search is already active.");
        testSignIn = signIn;
        testSend = send;
        testClock = clock;
    }
#endif

    private double QueueTime
    {
        get
        {
#if UNITY_EDITOR
            if (testClock != null) return testClock();
#endif
            return Time.realtimeSinceStartupAsDouble;
        }
    }

    private Task<string> SignInForSearch()
    {
#if UNITY_EDITOR
        if (testSignIn != null) return testSignIn();
#endif
        return SignIn();
    }

    private async Task<Reply> SendForSearch(string token, string id, string action)
    {
#if UNITY_EDITOR
        if (testSend != null) return new Reply { status = await testSend(token, id, action) };
#endif
        return await Send(token, id, action, searchSize, mode: searchMode);
    }

    private static string Endpoint
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            string local = Environment.GetEnvironmentVariable("BOUNDARY_COLISEUM_QUEUE_URL");
            if (!string.IsNullOrEmpty(local)) return local;
#endif
            return "https://us-central1-entropy-7c113.cloudfunctions.net/teamMatch";
        }
    }

    internal static Button MakeButton(Transform parent, string name, string caption, UnityEngine.Events.UnityAction action)
    {
        var face = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        face.transform.SetParent(parent,false);
        var button = face.GetComponent<Button>();
        button.targetGraphic = face.GetComponent<Image>();
        button.image.color = new Color(.035f,.09f,.14f,.98f);
        var text = new GameObject("Label", typeof(TextMeshProUGUI));
        text.transform.SetParent(face.transform,false);
        var title = text.GetComponent<TMP_Text>();
        title.rectTransform.anchorMin = Vector2.zero;
        title.rectTransform.anchorMax = Vector2.one;
        title.rectTransform.offsetMin = title.rectTransform.offsetMax = Vector2.zero;
        UIStyle.ApplyText(title,34,Color.white,FontStyles.Bold);
        title.enableAutoSizing = true;
        title.fontSizeMin = 19;
        title.fontSizeMax = 36;
        title.alignment = TextAlignmentOptions.Center;
        title.raycastTarget = false;
        title.text = caption;
        // Configure the selection effect before the first input, even when this
        // panel opens between the UI kit's periodic styling passes.
        EZRestyle.ApplyButton(button, EZRestyle.Variant.Secondary);
        button.onClick.AddListener(action);
        return button;
    }

    internal void Build(Button create, Button join, Button offline)
    {
        if (Dyson) return;
        host = create;
        enter = join;
        practice = offline;
        // Keep the scene's navigation and CreateLobby event together. Either
        // private action supplies its size before invoking that same event.
        host.gameObject.SetActive(false);
        Button Add(string name, string text, UnityEngine.Events.UnityAction click, bool primary = false) =>
            EZRestyle.MakeButton(transform, name, text, Vector2.zero,
                primary ? EZRestyle.Variant.Primary : EZRestyle.Variant.Secondary, click);

        Dyson = Add("Dyson", "DYSON", () => ChooseMode(false));
        Grab = Add("Grab", "RIFT RINGS", () => ChooseMode(true));
        FindDuel = Add("Random Match", "Find 1v1 Match", () => Press(2), true);
        FindTeams = Add("Team Match", "Find 2v2 Match", () => Press(4), true);
        MatchMenuGlyph.SetQueue(FindDuel, false);
        MatchMenuGlyph.SetQueue(FindTeams, true);
        HostDuel = Add("Host 1v1", "Host 1v1", () => Host(2));
        HostTeams = Add("Host 2v2", "Host 2v2", () => Host(4));
        SelectMode(false);
    }

    // The selection belongs to this menu. GameManager keeps the active match mode for a rematch.
    private void OnDestroy() => RiftSelected = false;

    private void ChooseMode(bool rings)
    {
        if (attempt == null && RiftSelected != rings) SfxManager.Cue(rings ? Fx.Rift : Fx.Dyson);
        SelectMode(rings);
    }

    private void SelectMode(bool grab)
    {
        if (attempt != null) return;
        RiftSelected = grab;
        EZRestyle.SetSelected(Dyson, !grab);
        EZRestyle.SetSelected(Grab, grab);
        MatchMenuGlyph.SetMode(Dyson, false, !grab);
        MatchMenuGlyph.SetMode(Grab, true, grab);
        ResetLabels();
    }

    internal void Repeat(GameManager.MatchEntry entry, bool rift, int size)
    {
        if (!isActiveAndEnabled || attempt != null || !Dyson || (size != 2 && size != 4)) return;
        SelectMode(rift);
        SelectedSize = size;
        switch (entry)
        {
            case GameManager.MatchEntry.Public: Press(size); break;
            case GameManager.MatchEntry.Host: Host(size); break;
            case GameManager.MatchEntry.Guest: enter.onClick.Invoke(); break;
        }
    }

    private void ResetLabels()
    {
        // The cancellation reply can arrive after Back has hidden this panel.
        FindDuel.GetComponentInChildren<TMP_Text>(true).text = "Find 1v1 Match";
        FindTeams.GetComponentInChildren<TMP_Text>(true).text = "Find 2v2 Match";
    }

    private void Host(int size)
    {
        if (attempt != null) return;
        SelectedSize = size;
        host.onClick.Invoke();
    }

    private void LockSelection(bool locked)
    {
        MatchMenuGlyph.SetQueue(control, control == FindTeams, locked);
        Dyson.interactable = Grab.interactable = !locked;
        HostDuel.interactable = HostTeams.interactable = !locked;
        FindDuel.interactable = !locked || control == FindDuel;
        FindTeams.interactable = !locked || control == FindTeams;
        if (enter) enter.interactable = !locked;
        if (practice) practice.interactable = !locked;
    }

    private void Update()
    {
        if (attempt == null || allocated || cancelRequested || !control.interactable) return;
        int seconds = Mathf.Min(TimeoutSeconds,(int)(QueueTime-started));
        if (seconds == shown) return;
        shown = seconds;
        string caption;
        if (searchSize == 4)
        {
            // Estimate only. Another player may already have been waiting longer.
            int left = TeamFillSeconds - seconds;
            caption = left > 0 ? $"2v2   {count}/4   CPU in {left/60}:{left%60:00}   Cancel" :
                $"Filling 2v2   {count}/4   Cancel";
        }
        else caption = $"Searching 1v1   {count}/2   {seconds/60}:{seconds%60:00}   Cancel";
        if (seconds == 0) EZTextRoll.Set(label, caption);
        else label.text = caption;
    }

    private void Press(int size)
    {
        if (attempt != null)
        {
            if (size != searchSize || allocated || cancelRequested) return;
            cancelRequested = true;
            control.interactable = false;
            EZTextRoll.Set(label, "Cancelling…");
            SfxManager.Cue(Fx.Back);
            return;
        }
        ResetLabels();
        searchSize = size;
        searchMode = RiftSelected ? "rift" : "dyson";
        control = size == 2 ? FindDuel : FindTeams;
        label = control.GetComponentInChildren<TMP_Text>();
        allocated = false;
        count = 1;
        LockSelection(true);
        glow = EZEdgeGlow.Show(transform, EZTheme.Accent);
        started = QueueTime;
        attempt = Guid.NewGuid().ToString("N");
        shown = -1;
        cancelRequested = false;
        Update();
        SfxManager.Cue(size == 4 ? Fx.Pair : Fx.Pending);
        _ = Search(attempt);
    }

    private void OnDisable()
    {
        StopGlow();
        cancelRequested = true;
    }

    private static string NextAction(double elapsed, bool joined, bool cancelRequested)
    {
        if (cancelRequested) return "cancel";
        if (elapsed >= TimeoutSeconds) return "timeout";
        return joined ? "poll" : "join";
    }

    private async Task Search(string id)
    {
        string token = null;
        bool joined = false;
        int terminalRetries = 0;
        string account = AscentClient.Uid;
        try
        {
            token = await SignInForSearch();
            if (string.IsNullOrEmpty(token) || (account!=null && account!=AscentClient.Uid))
                throw new InvalidOperationException();
            account = AscentClient.Uid;
            while (this && attempt == id)
            {
                if (account!=AscentClient.Uid) throw new InvalidOperationException();
                if (allocated && (!isActiveAndEnabled || QueueTime - started > TimeoutSeconds + 185)) throw new TimeoutException();
                string action = allocated ? "poll" : NextAction(QueueTime - started, joined, cancelRequested);
                Reply reply;
                try
                {
                    reply = await SendForSearch(token,id,action);
                }
                catch (System.IO.IOException) when (this && attempt == id)
                {
                    // Resend the same idempotent operation after a temporary disconnect.
                    if ((action == "cancel" || action == "timeout") && ++terminalRetries > 2) throw;
                    await Task.Delay(500);
                    continue;
                }
                if (!this || attempt != id) return;
                if (account!=AscentClient.Uid) throw new InvalidOperationException();
                if (reply.status == "paired" && (reply.size != searchSize || (reply.mode ?? "dyson") != searchMode)) throw new NotSupportedException();
                if (reply.status == "waiting")
                {
                    int next = Mathf.Max(1,reply.count);
                    if (isActiveAndEnabled && count != next) SfxManager.Cue(next > count ? Fx.Join : Fx.Leave);
                    joined = true;
                    count = next;
                }
                else if (reply.status == "starting")
                {
                    if (!isActiveAndEnabled) return;
                    // A committed roster wins a concurrent cancellation, as on the server.
                    cancelRequested = false;
                    allocated = true;
                    control.interactable = false;
                    EZTextRoll.Set(label, reply.rankedCpu ? "CPU duel · Starting server…" : "Match full · Starting server…");
                }
                else if (reply.status == "paired")
                {
                    if (isActiveAndEnabled)
                    {
                        attempt = null;
                        StopGlow();
                        EZTextRoll.Set(label, "Match found");
                        SfxManager.Cue(Fx.Found);
                        AscentClient.Slot = reply.ascentSlot;
                        GameManager.I.JoinAllocation(reply.size, reply.seat, reply.host, reply.port, true, reply.mode == "rift",
                            cpuName: reply.rankedCpu ? reply.cpuName : -1);
                    }
                    return;
                }
                else if (reply.status == "timeout" && !cancelRequested && isActiveAndEnabled)
                {
                    SfxManager.Cue(searchSize == 4 ? Fx.Reject : Fx.Fallback);
                    if (searchSize == 4) { label.text = "2v2 timed out · Retry"; return; }
                    EZTextRoll.Set(label, "Starting CPU practice · Unranked");
                    control.interactable = false;
                    await Task.Delay(850);
                    // Keep the attempt until finally unlocks the menu. Back during
                    // the notice cancels the handoff even if the panel reopens.
                    if (this && attempt == id && !cancelRequested && isActiveAndEnabled && account==AscentClient.Uid)
                    {
                        ResetLabels();
                        GameManager.I.PlayFallbackCpuMatch(searchMode == "rift");
                    }
                    return;
                }
                else if (reply.status != "waiting")
                {
                    if (reply.status == "cancelled") break;
                    SfxManager.Cue(Fx.Reject);
                    label.text = reply.status == "busy" ? "Already searching · Retry" : "Match unavailable · Retry";
                    return;
                }
                for (int i=0; i<10 && !cancelRequested && (allocated || QueueTime-started<TimeoutSeconds); i++)
                    await Task.Delay(100);
            }
            if (this && !cancelRequested) ResetLabels();
        }
        catch (NotSupportedException)
        {
            if (this) label.text = "Incompatible version · Update required";
        }
        catch (Exception)
        {
            if (this) label.text = "Search unavailable · Retry";
            if (!string.IsNullOrEmpty(token))
                try { await SendForSearch(token,id,"cancel"); } catch (Exception) { /* The heartbeat lease also expires. */ }
        }
        finally
        {
            if (this && attempt == id)
            {
                attempt = null;
                StopGlow();
                LockSelection(false);
                if (cancelRequested) ResetLabels();
            }
        }
    }

    internal static async Task<string> SignIn()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (Uri.TryCreate(Endpoint,UriKind.Absolute,out var endpoint) && endpoint.IsLoopback &&
            Environment.GetEnvironmentVariable("BOUNDARY_COLISEUM_EMULATOR") == "1")
        {
            using var request = new UnityWebRequest("http://127.0.0.1:19099/identitytoolkit.googleapis.com/v1/accounts:signUp?key=demo","POST");
            request.uploadHandler=new UploadHandlerRaw(Encoding.UTF8.GetBytes("{\"returnSecureToken\":true}"));
            request.downloadHandler=new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type","application/json");
            request.timeout=5;
            await request.SendWebRequest();
            if (request.result!=UnityWebRequest.Result.Success) throw new InvalidOperationException("Local guest sign-in failed");
            return JsonUtility.FromJson<Guest>(request.downloadHandler.text).idToken;
        }
#endif
        if (!FirebaseManager.I) throw new InvalidOperationException();
        return await FirebaseManager.I.GetIdTokenAsync();
    }

    [Serializable] private class Guest { public string idToken = ""; }

    internal static async Task<Reply> Send(string token,string id,string action,int size = 2,string code = null,string mode = "dyson")
    {
        var payload = new Payload { attempt = id, action = action, size = size, code = code, mode = mode,
            rankedCpu = size == 2 && (action == "join" || action == "poll" || action == "cancel" || action == "timeout") };
#if DEVELOPMENT_BUILD && UNITY_STANDALONE && !BOUNDARY_LEGACY_STADIUM
        // The original two-process smoke fixture seeds a v22 localhost server.
        // Normal clients and all allocated servers always use the team protocol.
        if (MetroLoopbackSmoke.LegacyQueueFixture && new Uri(Endpoint).IsLoopback)
        {
            payload.protocol = FirebaseLobbyManager.Protocol;
            payload.serverVersion = FirebaseLobbyManager.ServerVersion;
        }
#endif
        byte[] body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));
        for (int retry = 0; ; retry++)
        {
            // A transient gateway rejection returns HTML before teamMatch runs.
            // Reuse the same ticket. A JSON rejection from Firebase is final.
            using var request = new UnityWebRequest(Endpoint,"POST");
            try { return await Post(request, token, body, payload); }
            catch (Exception) when (RetryGateway(retry, request.responseCode, request.GetResponseHeader("Content-Type")))
            {
                await Task.Delay(500 * (retry + 1));
            }
        }
    }

    private static bool RetryGateway(int retry, long status, string contentType) =>
        retry < 2 && status == 401 && contentType != null &&
        contentType.StartsWith("text/html", StringComparison.OrdinalIgnoreCase);

    private static async Task<Reply> Post(UnityWebRequest request, string token, byte[] body, Payload payload)
    {
        request.uploadHandler = new UploadHandlerRaw(body);
        request.downloadHandler = new DownloadHandlerBuffer();
        request.timeout = 6;
        request.SetRequestHeader("Content-Type","application/json");
        request.SetRequestHeader("Authorization","Bearer " + token);
        try { await request.SendWebRequest(); }
        catch (Exception) when (request.responseCode == 409) { throw new NotSupportedException(); }
        catch (Exception error) when (request.responseCode == 0 || request.responseCode >= 500)
        { throw new System.IO.IOException("Temporary queue connection failure",error); }
        if (request.responseCode == 409) throw new NotSupportedException();
        if (request.result != UnityWebRequest.Result.Success)
        {
            if (request.responseCode == 0 || request.responseCode >= 500)
                throw new System.IO.IOException("Temporary queue connection failure");
            throw new InvalidOperationException("Queue request rejected");
        }
        var reply = JsonUtility.FromJson<Reply>(request.downloadHandler.text);
        if (reply.status != "paired") return reply;
        if (reply.protocol != payload.protocol || reply.serverVersion != payload.serverVersion ||
            reply.clientVersion != Application.version ||
            Application.version != FirebaseLobbyManager.ClientVersion || string.IsNullOrWhiteSpace(reply.host) ||
            reply.port < 1 || reply.port > 65535) throw new NotSupportedException();
        if (payload.protocol == Protocol)
        {
            if ((reply.size != 2 && reply.size != 4) || reply.seat?.Length != 48) throw new NotSupportedException();
            if (reply.rankedCpu && (!payload.rankedCpu || reply.size != 2 || reply.cpuName < 0 ||
                reply.cpuName >= 5000 || string.IsNullOrEmpty(reply.ascentSlot))) throw new NotSupportedException();
        }
        else reply.size = 2;
        return reply;
    }
}
