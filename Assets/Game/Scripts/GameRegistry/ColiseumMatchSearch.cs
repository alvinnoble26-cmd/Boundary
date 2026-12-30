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
    private int searchSize;
    private string searchMode;
    private Ticket ticket;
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
#if UNITY_EDITOR
    private Func<Task<string>> testSignIn;
    private Func<string, string, string, Task<string>> testSend;
    private Func<double> testClock;
    internal void SetLocalTestQueue(Func<Task<string>> signIn,
        Func<string, string, string, Task<string>> send, Func<double> clock)
    {
        if (ticket != null) throw new InvalidOperationException("A search is already active.");
        testSignIn = signIn;
        testSend = send;
        testClock = clock;
    }
#endif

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
        RestoreSearch();
    }

    // The selection belongs to this menu. GameManager keeps the active match mode for a rematch.
    private void OnDestroy() => RiftSelected = false;

    private void ChooseMode(bool rings)
    {
        if (ticket == null && RiftSelected != rings) SfxManager.Cue(rings ? Fx.Rift : Fx.Dyson);
        SelectMode(rings);
    }

    private void SelectMode(bool grab)
    {
        if (ticket != null) return;
        RiftSelected = grab;
        EZRestyle.SetSelected(Dyson, !grab);
        EZRestyle.SetSelected(Grab, grab);
        MatchMenuGlyph.SetMode(Dyson, false, !grab);
        MatchMenuGlyph.SetMode(Grab, true, grab);
        ResetLabels();
    }

    internal void Repeat(GameManager.MatchEntry entry, bool rift, int size)
    {
        if (!isActiveAndEnabled || ticket != null || !Dyson || (size != 2 && size != 4)) return;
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
        if (ticket != null) return;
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
        if (practice) practice.interactable = !locked || !ticket.Committed;
    }

    private void OnEnable()
    {
        if (Dyson) RestoreSearch();
    }

    private void RestoreSearch()
    {
        if (!GameManager.I || GameManager.I.Search == null) return;
        var current = GameManager.I.Search;
        if (ticket == null) SelectMode(current.Mode == "rift");
        Bind(current);
    }

    private void Bind(Ticket current)
    {
        ticket = current;
        searchSize = current.Size;
        searchMode = current.Mode;
        control = searchSize == 2 ? FindDuel : FindTeams;
        label = control.GetComponentInChildren<TMP_Text>(true);
        LockSelection(true);
        if (!glow) glow = EZEdgeGlow.Show(transform, EZTheme.Accent);
        current.Attach(this);
    }

    private void Press(int size)
    {
        if (ticket != null)
        {
            if (size == searchSize) ticket.Cancel();
            return;
        }
        var game = GameManager.I;
        if (!game || game.Search != null || !game.CanStartSearch) return;
        ResetLabels();
        var current = new Ticket(game, this, size, RiftSelected ? "rift" : "dyson");
        game.Search = current;
        Bind(current);
        SfxManager.Cue(size == 4 ? Fx.Pair : Fx.Pending);
        _ = current.Run();
    }

    private void OnDisable()
    {
        StopGlow();
        if (ticket != null && !ticket.InPractice) ticket.Cancel();
    }

    private void Finish(string message)
    {
        ticket = null;
        StopGlow();
        LockSelection(false);
        ResetLabels();
        if (!string.IsNullOrEmpty(message)) label.text = message;
    }

    private static string NextAction(double elapsed, bool joined, bool cancelRequested)
    {
        if (cancelRequested) return "cancel";
        if (elapsed >= TimeoutSeconds) return "timeout";
        return joined ? "poll" : "join";
    }

    // The persistent GameManager owns one attempt. The selector and practice HUD
    // are disposable views. Neither a scene unload nor Back from Practice rejoins.
    internal sealed class Ticket
    {
        private readonly GameManager game;
        private readonly string id = Guid.NewGuid().ToString("N");
        internal readonly int Size;
        internal readonly string Mode;
        private readonly double started;
        private ColiseumMatchSearch view;
        private GameObject overlay;
        private Button cancel;
        private TMP_Text timer;
        private bool cancelling, allocated, joining, fallback;
        private int count = 1, shown = -1;
        private string account;
        private Reply ready;
        internal bool InPractice => overlay;
        internal bool Committed => allocated || joining;
        private bool Current => game && game.Search == this;
#if UNITY_EDITOR
        private readonly Func<Task<string>> login;
        private readonly Func<string, string, string, Task<string>> send;
        private readonly Func<double> clock;
#endif
        private double Now
        {
            get
            {
#if UNITY_EDITOR
                if (clock != null) return clock();
#endif
                return Time.realtimeSinceStartupAsDouble;
            }
        }

        internal Ticket(GameManager game, ColiseumMatchSearch source, int size, string mode)
        {
            this.game = game;
            Size = size;
            Mode = mode;
#if UNITY_EDITOR
            login = source.testSignIn;
            send = source.testSend;
            clock = source.testClock;
#endif
            started = Now;
            account = AscentClient.Uid;
        }

        internal void Attach(ColiseumMatchSearch menu)
        {
            view = menu;
            RemoveOverlay();
            Refresh();
        }

        internal void ShowInPractice()
        {
            if (overlay || !Current) return;
            overlay = new GameObject("Find Match overlay", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            overlay.transform.SetParent(game.transform, false);
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 31000;
            overlay.AddComponent<ResponsiveCanvasMatch>();
            var safe = new GameObject("Safe area", typeof(RectTransform));
            safe.transform.SetParent(overlay.transform, false);
            safe.AddComponent<SafeAreaFitter>();
            cancel = MakeButton(safe.transform, "Find Match", "", Cancel);
            var rect = (RectTransform)cancel.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0,1);
            // The Exit button expands horizontally when armed.
            rect.anchoredPosition = new Vector2(24,-106);
            rect.sizeDelta = new Vector2(366,68);
            timer = cancel.GetComponentInChildren<TMP_Text>(true);
            timer.rectTransform.offsetMin = new Vector2(16,4);
            timer.rectTransform.offsetMax = new Vector2(-16,-4);
            timer.textWrappingMode = TextWrappingModes.NoWrap;
            timer.fontSizeMax = 27;
            Refresh();
        }

        private void RemoveOverlay()
        {
            if (overlay) { overlay.SetActive(false); Destroy(overlay); }
            overlay = null;
            cancel = null;
            timer = null;
        }

        internal void Cancel()
        {
            if (!Current || Committed || cancelling) return;
            cancelling = true;
            Refresh();
            SfxManager.Cue(Fx.Back);
        }

        private void Refresh() { shown = -1; Tick(); }

        internal void Tick()
        {
            if (joining && Current)
            {
                if (game.CanStartSearch) { EnterMatch(); return; }
                if (game.IsPracticeMode && game.CanLeavePractice) game.ExitGameToPlayPanel();
            }
            int seconds = Mathf.Max(0, (int)(Now - started));
            if (seconds == shown) return;
            shown = seconds;
            string elapsed = $"{seconds/60}:{seconds%60:00}";
            string status = joining ? "Match found" : allocated ? "Starting server…" :
                cancelling ? "Cancelling…" : fallback ? "Match found · Unranked" : null;
            if (view && view.control)
            {
                view.control.interactable = status == null;
                if (view.practice) view.practice.interactable = !Committed;
                view.label.text = status ?? $"Searching {Size/2}v{Size/2}   {count}/{Size}   {elapsed}   Cancel";
            }
            if (cancel)
            {
                cancel.interactable = status == null;
                timer.text = status == null ? $"Find Match   {elapsed}   Cancel" : $"{status}   {elapsed}";
            }
        }

        private Task<string> Login()
        {
#if UNITY_EDITOR
            if (login != null) return login();
#endif
            return SignIn();
        }

        private async Task<Reply> Request(string token, string action)
        {
#if UNITY_EDITOR
            if (send != null)
            {
                string result = await send(token, id, action);
                return result.StartsWith("{", StringComparison.Ordinal) ?
                    JsonUtility.FromJson<Reply>(result) : new Reply { status = result };
            }
#endif
            return await Send(token, id, action, Size, mode: Mode);
        }

        private void Finish(string message = null)
        {
            if (!Current) return;
            game.Search = null;
            RemoveOverlay();
            if (view) view.Finish(message);
            if (!string.IsNullOrEmpty(message)) SfxManager.Cue(Fx.Reject);
        }

        internal async Task Run()
        {
            string token = null;
            bool joined = false;
            int terminalRetries = 0;
            string error = null;
            try
            {
                token = await Login();
                if (string.IsNullOrEmpty(token) || (account != null && account != AscentClient.Uid))
                    throw new InvalidOperationException();
                account = AscentClient.Uid;
                while (Current)
                {
                    if (account != AscentClient.Uid || Now - started > TimeoutSeconds + 185)
                        throw new InvalidOperationException();
                    string action = allocated ? "poll" : NextAction(Now - started, joined, cancelling);
                    Reply reply;
                    try { reply = await Request(token, action); }
                    catch (System.IO.IOException) when (Current)
                    {
                        if ((action == "cancel" || action == "timeout") && ++terminalRetries > 2) throw;
                        await Task.Delay(500);
                        continue;
                    }
                    if (!Current) return;
                    if (account != AscentClient.Uid) throw new InvalidOperationException();
                    if (reply.status == "waiting")
                    {
                        int next = Mathf.Max(1, reply.count);
                        if (next != count) SfxManager.Cue(next > count ? Fx.Join : Fx.Leave);
                        joined = true;
                        count = next;
                        Refresh();
                    }
                    else if (reply.status == "starting")
                    {
                        // The server commits a roster atomically, even if Cancel crossed its response.
                        cancelling = false;
                        allocated = true;
                        Refresh();
                    }
                    else if (reply.status == "paired")
                    {
                        if (reply.size != Size || (reply.mode ?? "dyson") != Mode) throw new NotSupportedException();
                        ready = reply;
                        break;
                    }
                    else if (reply.status == "timeout")
                    {
                        if (cancelling) return;
                        if (Size == 4) { error = "2v2 timed out · Retry"; return; }
                        fallback = true;
                        Refresh();
                        await Task.Delay(850);
                        if (!Current || cancelling || account != AscentClient.Uid) return;
                        break;
                    }
                    else if (reply.status == "cancelled") return;
                    else
                    {
                        error = reply.status == "busy" ? "Already searching · Retry" : "Match unavailable · Retry";
                        return;
                    }
                    for (int i=0; i<10 && Current && !cancelling && (allocated || Now-started<TimeoutSeconds); i++)
                        await Task.Delay(100);
                }
                if (!Current) return;
                joining = true;
                SfxManager.Cue(Fx.Found);
                shown = -1;
            }
            catch (NotSupportedException) { error = "Incompatible version · Update required"; }
            catch (Exception)
            {
                error = "Search unavailable · Retry";
                if (!string.IsNullOrEmpty(token) && !allocated && Current)
                    try { await Request(token, "cancel"); } catch (Exception) { /* The lease also expires. */ }
            }
            finally
            {
                if (!joining) Finish(error);
            }
        }

        private void EnterMatch()
        {
            // Join only after PurrNet has finished tearing down both halves of
            // the local host and its Menu scene has loaded, including on resume.
            Finish();
            if (account != AscentClient.Uid) return;
            if (ready == null) game.PlayFallbackCpuMatch(Mode == "rift");
            else
            {
                AscentClient.Slot = ready.ascentSlot;
                game.JoinAllocation(Size, ready.seat, ready.host, ready.port, true, Mode == "rift",
                    cpuName: ready.rankedCpu ? ready.cpuName : -1);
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
