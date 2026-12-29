using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Firebase;
using Firebase.Firestore;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;

public class FirebaseLobbyManager : MonoBehaviour
{
    internal const string LobbyCollection = "coliseumLobbies117";
    internal const string Protocol = "coliseum-dyson-1";
    internal const string ClientVersion = "1.17";
    internal const string ServerVersion = "v22";
    internal static bool Compatible(string protocol, string clientVersion, string serverVersion) =>
        protocol == Protocol && clientVersion == ClientVersion && serverVersion == ServerVersion;

    private const int LobbyMinutesUntilExpire = 10;

    public static FirebaseLobbyManager I { get; private set; }

    [Header("Edgegap Automation")]
    [SerializeField] private string createDeploymentUrl =
        "https://us-central1-entropy-7c113.cloudfunctions.net/createEdgegapDeployment";
    [SerializeField] private float serverReadyTimeoutSeconds = 180f;

    [Header("UI")]
    [SerializeField] private TMP_InputField codeInput;
    [SerializeField] private TMP_Text hostCodeText;
    [SerializeField] private TMP_Text errorText;

    [Header("Lobby Settings")]
    [SerializeField] private int codeLength = 4;

    private FirebaseFirestore db;
    private ListenerRegistration lobbyListener;

    private string currentLobbyCode = "";
    private bool matchStarted;
    private bool joinInProgress;
    private bool createInProgress;
    private Coroutine hostPollRoutine;
    private Coroutine deploymentRequestRoutine;

    [Serializable]
    private class DeploymentRequest
    {
        public string lobbyCode;
        public string protocol = Protocol;
        public string clientVersion = Application.version;
        public string serverVersion = ServerVersion;
    }

    private void Awake()
    {
        if (I != null && I != this)
        {
            Destroy(gameObject);
            return;
        }

        I = this;

        if (errorText != null)
            errorText.gameObject.SetActive(false);

        if (codeInput != null)
        {
            codeInput.characterLimit = codeLength;
            codeInput.contentType = TMP_InputField.ContentType.IntegerNumber;
            codeInput.onValueChanged.AddListener(OnCodeTyped);
        }
    }

    private void Start()
    {
#if DEVELOPMENT_BUILD && UNITY_STANDALONE && !BOUNDARY_LEGACY_STADIUM
        if (MetroLoopbackSmoke.Rendered) return;
#endif
 db = FirebaseFirestore.DefaultInstance;

try
{
    db.Settings.PersistenceEnabled = false;
    Debug.Log("[FirebaseLobby] Firestore ready. Persistence disabled.");
}
catch (System.InvalidOperationException)
{
    Debug.LogWarning("[FirebaseLobby] Firestore settings already locked. Continuing.");
}
    }

    private void OnDestroy()
    {
        StopLobbyListener();

        if (hostPollRoutine != null)
        {
            StopCoroutine(hostPollRoutine);
            hostPollRoutine = null;
        }

        if (deploymentRequestRoutine != null)
        {
            StopCoroutine(deploymentRequestRoutine);
            deploymentRequestRoutine = null;
        }

        if (codeInput != null)
            codeInput.onValueChanged.RemoveListener(OnCodeTyped);
    }

    private bool startRequested, canStart;
    private string roomAttempt;
    internal void StartFullRoom()
    {
        if (!canStart || roomAttempt == null) return;
        canStart = false;
        startRequested = true;
    }

    private async Task RunRoom(bool hosting, string code)
    {
        string id = Guid.NewGuid().ToString("N");
        roomAttempt = id;
        canStart = startRequested = false;
        HideError();
        var view = hostCodeText.GetComponentInParent<LobbyPresentation>(true);
        int size = ColiseumMatchSearch.SelectedSize;
        string gameMode = ColiseumMatchSearch.RiftSelected ? "rift" : "dyson";
        if (hosting)
        {
            hostCodeText.text = "····";
            view.ShowRoom("Creating room…", false, 0);
        }
        else
        {
            codeInput.interactable = false;
            ShowError("Joining room…");
        }
        string token = null;
        int heardCount = -1;
        bool connecting = false;
        bool Visible() => this && roomAttempt == id &&
            (hosting ? hostCodeText.gameObject.activeInHierarchy : codeInput.gameObject.activeInHierarchy);
        void Status(string message, bool ready = false, float progress = 0)
        {
            if (hosting) view.ShowRoom(message, ready, progress);
            else ShowError(message);
        }
        try
        {
            token = await ColiseumMatchSearch.SignIn();
            string action = hosting ? "host" : "enter";
            int retries = 0;
            while (Visible())
            {
                if (hosting && startRequested)
                {
                    action = "start";
                    startRequested = false;
                    Status("Checking players…");
                }
                ColiseumMatchSearch.Reply reply;
                try { reply = await ColiseumMatchSearch.Send(token, id, action, size, code, gameMode); }
                catch (System.IO.IOException) when (++retries < 4)
                {
                    await Task.Delay(500);
                    continue;
                }
                if (reply.status == "collision" && action == "host" && ++retries < 12) continue;
                retries = 0;
                if (!string.IsNullOrEmpty(reply.code)) code = reply.code;
                if (!string.IsNullOrEmpty(reply.mode)) gameMode = reply.mode;
                if (!Visible()) return;
                if (reply.status == "paired")
                {
                    connecting = true;
                    Status("Connecting…", false, 1);
                    AscentClient.Slot = reply.ascentSlot;
                    GameManager.I.JoinAllocation(reply.size, reply.seat, reply.host, reply.port, false, gameMode == "rift", hosting);
                    return;
                }
                if (reply.status != "waiting" && reply.status != "starting" &&
                    !(reply.status == "busy" && action == "start"))
                {
                    SfxManager.Cue(Fx.Reject);
                    Status(reply.status == "full" ? "Room full" : "Room unavailable · Check the code");
                    return;
                }
                size = reply.size;
                if (hosting) hostCodeText.text = code;
                bool launching = reply.status == "starting";
                canStart = hosting && !launching && reply.count == size;
                if (heardCount != reply.count)
                {
                    if (canStart) SfxManager.Cue(Fx.Ready);
                    else if (heardCount >= 0 || !hosting) SfxManager.Cue(reply.count > heardCount ? Fx.Join : Fx.Leave);
                    heardCount = reply.count;
                }
                string mode = (gameMode == "rift" ? "Rift Rings " : "Dyson ") + (size == 4 ? "2v2" : "1v1");
                string detail = launching ? "Starting server…" : !hosting ? "Waiting for host" :
                    reply.status == "busy" ? "Servers busy · Retry" : canStart ? "Ready" : "Waiting";
                if (reply.count == 2 && reply.size == 2 && reply.pairLeft >= 0) detail += $"   ·   {reply.pairLeft} rewarded duels left today";
                Status($"{mode}   ·   {reply.count}/{size} players   ·   {detail}", canStart, (float)reply.count / size);
                action = "room";
                for (int i = 0; i < 12 && Visible() && !startRequested; i++) await Task.Delay(100);
            }
        }
        catch (Exception e)
        {
            if (Visible()) Status(e is NotSupportedException ? "Update required" : "Room unavailable · Retry");
        }
        finally
        {
            if (this && roomAttempt == id)
            {
                if (!hosting && !Visible()) HideError();
                roomAttempt = null;
                canStart = false;
                if (!hosting && codeInput)
                {
                    codeInput.interactable = true;
                    if (!connecting) codeInput.SetTextWithoutNotify("");
                }
            }
            if (!connecting && !string.IsNullOrEmpty(token) && !string.IsNullOrEmpty(code))
                try { await ColiseumMatchSearch.Send(token, id, "leave", size, code, gameMode); }
                catch (Exception) { /* A lost leave is covered by the membership lease. */ }
        }
    }

    public async void CreateLobby()
    {
        if (ColiseumMap.Selected) { await RunRoom(true, ""); return; }
        if (createInProgress)
            return;

        HideError();
        createInProgress = true;

        try
        {
            Firebase.Auth.FirebaseUser account = FirebaseManager.I != null
                ? await FirebaseManager.I.EnsureSignedInAsync()
                : null;
            if (account == null)
                throw new InvalidOperationException("Player account is not ready.");

            if (db == null)
                db = FirebaseFirestore.DefaultInstance;

            matchStarted = false;
            joinInProgress = false;

            string code = GenerateLobbyCode();

            if (string.IsNullOrEmpty(code))
            {
                ShowError("Could not create lobby. Try again.");
                return;
            }

            DocumentReference lobbyRef = db.Collection(LobbyCollection).Document(code);
            DateTime expiresAtUtc = DateTime.UtcNow.AddMinutes(LobbyMinutesUntilExpire);

            Dictionary<string, object> lobbyData = new Dictionary<string, object>
            {
                { "code", code },
                { "protocol", Protocol },
                { "clientVersion", Application.version },
                { "serverVersion", ServerVersion },
                { "hostUid", account.UserId },
                { "joinerUid", "" },
                { "status", "waiting" },
                { "players", 1 },
                { "serverStatus", "deploying" },
                { "serverHost", "" },
                { "serverPort", 0 },
                { "serverError", "" },
                { "deploymentRequestId", "" },
                { "deploymentClaimed", false },
                { "createdAt", Timestamp.GetCurrentTimestamp() },
                { "expiresAt", Timestamp.FromDateTime(expiresAtUtc) },
                { "matchEnded", false },
                { "loserRole", "" },
                { "endReason", "" },
                { "hostRematchReady", false },
                { "joinerRematchReady", false },
                { "rematchRound", 0 }
            };

            bool created = false;
            for (int attempt = 0; attempt < 20; attempt++)
            {
                code = attempt == 0 ? code : GenerateLobbyCode();
                currentLobbyCode = code;
                lobbyRef = db.Collection(LobbyCollection).Document(code);
                lobbyData["code"] = code;

                try
                {
                    await lobbyRef.SetAsync(lobbyData);
                    created = true;
                    break;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[FirebaseLobby] Lobby code create attempt failed: " + e.Message);
                }
            }

            if (!created)
                throw new InvalidOperationException("Could not create a unique lobby code.");

            if (GameManager.I != null)
                GameManager.I.SetLobbyInfo(code, "host");

            Debug.Log("[FirebaseLobby] Created lobby: " + code);

            if (hostCodeText != null)
            {
                hostCodeText.text = code;
                hostCodeText.color = Color.white;
                hostCodeText.enableVertexGradient = false;
                hostCodeText.outlineColor = Color.black;
                hostCodeText.outlineWidth = 0.08f;
            }

            deploymentRequestRoutine = StartCoroutine(RequestEdgegapDeployment(code));
            StartListeningForLobbyFull(code);
            StartHostPolling(code);
        }
        catch (Exception e)
        {
            Debug.LogError("[FirebaseLobby] Failed to create lobby: " + e);

            bool permissionDenied = e.Message.IndexOf(
                "permission",
                StringComparison.OrdinalIgnoreCase) >= 0;

            ShowError(permissionDenied
                ? "Lobby access denied. Check Firestore rules."
                : "Failed to create lobby. Check the Console.");
        }
        finally
        {
            createInProgress = false;
        }
    }

    private static string GenerateLobbyCode()
    {
        // Rejection sampling keeps all existing four-digit codes equally likely.
        using var random = System.Security.Cryptography.RandomNumberGenerator.Create();
        var bytes = new byte[2];
        int sample;
        do
        {
            random.GetBytes(bytes);
            sample = bytes[0] | (bytes[1] << 8);
        } while (sample >= 60000);
        return (sample % 10000).ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
    }

    private void OnCodeTyped(string value)
    {
        HideError();

        if (string.IsNullOrEmpty(value))
            return;

        if (value.Length < codeLength)
            return;

        if (joinInProgress)
            return;

        if (ColiseumMap.Selected)
        {
            if (roomAttempt == null) _ = RunRoom(false, value);
            return;
        }
        TryJoinLobby(value);
    }

    private async void TryJoinLobby(string code)
    {
        if (db == null)
            db = FirebaseFirestore.DefaultInstance;

        joinInProgress = true;
        HideError();

        Debug.Log("[FirebaseLobby] Trying to join lobby: " + code);

        DocumentReference lobbyRef = db.Collection(LobbyCollection).Document(code);

        try
        {
            Firebase.Auth.FirebaseUser account = FirebaseManager.I != null
                ? await FirebaseManager.I.EnsureSignedInAsync()
                : null;
            if (account == null)
                throw new InvalidOperationException("Player account is not ready.");

            Dictionary<string, object> updates = new Dictionary<string, object>
            {
                { "players", 2 },
                { "status", "full" },
                { "joinerUid", account.UserId },
                { "joinProtocol", Protocol },
                { "joinVersion", Application.version }
            };

            await lobbyRef.UpdateAsync(updates);

            Debug.Log("[FirebaseLobby] Joined lobby successfully: " + code);

            currentLobbyCode = code;
            if (GameManager.I != null)
                GameManager.I.SetLobbyInfo(code, "joiner");

            StartMatch();
        }
        catch (Exception e)
        {
            Debug.LogWarning("[FirebaseLobby] Join rejected: " + e.Message);
            ShowError("Lobby unavailable. Check the code and make sure both players use 1.17.");
            joinInProgress = false;
        }
    }

    private void StartListeningForLobbyFull(string code)
    {
        StopLobbyListener();

        Debug.Log("[FirebaseLobby] Host listening for lobby full: " + code);

        DocumentReference lobbyRef = db.Collection(LobbyCollection).Document(code);

        lobbyListener = lobbyRef.Listen(snapshot =>
        {
            if (matchStarted)
                return;

            if (!snapshot.Exists)
                return;

            if (!snapshot.ContainsField("status"))
                return;

            string status = snapshot.GetValue<string>("status");

            Debug.Log("[FirebaseLobby] Listener status=" + status);

            if (status == "full")
            {
                Debug.Log("[FirebaseLobby] Listener detected full lobby.");
                StartMatch();
            }
        });
    }

    private void StartHostPolling(string code)
    {
        if (hostPollRoutine != null)
        {
            StopCoroutine(hostPollRoutine);
            hostPollRoutine = null;
        }

        hostPollRoutine = StartCoroutine(PollLobbyUntilFull(code));
    }

    private IEnumerator PollLobbyUntilFull(string code)
    {
        Debug.Log("[FirebaseLobby] Host polling for lobby full: " + code);

        while (!matchStarted)
        {
            if (db == null)
                db = FirebaseFirestore.DefaultInstance;

            Task<DocumentSnapshot> task = db.Collection(LobbyCollection).Document(code).GetSnapshotAsync();

            yield return new WaitUntil(() => task.IsCompleted);

            if (task.IsFaulted || task.IsCanceled)
            {
                Debug.LogError("[FirebaseLobby] Poll failed: " + task.Exception);
            }
            else
            {
                DocumentSnapshot snapshot = task.Result;

                if (snapshot.Exists && snapshot.ContainsField("status"))
                {
                    string status = snapshot.GetValue<string>("status");

                    Debug.Log("[FirebaseLobby] Poll status=" + status);

                    if (status == "full")
                    {
                        Debug.Log("[FirebaseLobby] Poll detected full lobby.");
                        StartMatch();
                        yield break;
                    }
                }
            }

            yield return new WaitForSeconds(1f);
        }
    }

    private void StartMatch()
    {
        if (matchStarted)
            return;

        matchStarted = true;
        joinInProgress = false;

        Debug.Log("[FirebaseLobby] StartMatch CALLED. Code=" + currentLobbyCode + " Platform=" + Application.platform);

        StopLobbyListener();

        if (hostPollRoutine != null)
        {
            StopCoroutine(hostPollRoutine);
            hostPollRoutine = null;
        }

        if (GameManager.I == null)
        {
            Debug.LogError("[FirebaseLobby] GameManager.I is NULL. Cannot connect client.");
            return;
        }

        Debug.Log("[FirebaseLobby] Waiting for server info before connecting...");
        StartCoroutine(WaitForServerInfoThenConnect(currentLobbyCode));
       
    }
  private IEnumerator WaitForServerInfoThenConnect(string code)
{
    Debug.Log("[FirebaseLobby] WaitForServerInfoThenConnect START. Code=" + code);

    if (string.IsNullOrEmpty(code))
    {
        Debug.LogError("[FirebaseLobby] Cannot wait for server info. Lobby code is empty.");
        yield break;
    }

    float timeout = Mathf.Max(60f, serverReadyTimeoutSeconds);
    float timer = 0f;

    while (timer < timeout)
    {
        Debug.Log("[FirebaseLobby] Reading lobby server info... Code=" + code);

        var task = db.Collection(LobbyCollection).Document(code).GetSnapshotAsync();

        yield return new WaitUntil(() => task.IsCompleted);

        if (task.IsFaulted || task.IsCanceled)
        {
            Debug.LogError("[FirebaseLobby] Failed to read server info: " + task.Exception);
        }
        else
        {
            DocumentSnapshot snapshot = task.Result;

            if (!snapshot.Exists)
            {
                Debug.LogError("[FirebaseLobby] Lobby snapshot does not exist.");
            }
            else
            {
                if (!snapshot.ContainsField("protocol") || !snapshot.ContainsField("clientVersion") ||
                    !snapshot.ContainsField("serverVersion") ||
                    !Compatible(snapshot.GetValue<string>("protocol"), snapshot.GetValue<string>("clientVersion"),
                        snapshot.GetValue<string>("serverVersion")) || Application.version != ClientVersion)
                {
                    ShowError("Incompatible lobby. Both players need version 1.17.");
                    yield break;
                }
                bool hasServerHost = snapshot.ContainsField("serverHost");
                bool hasServerPort = snapshot.ContainsField("serverPort");
                bool hasServerStatus = snapshot.ContainsField("serverStatus");

                Debug.Log("[FirebaseLobby] Snapshot exists. " +
                          "hasServerHost=" + hasServerHost +
                          " hasServerPort=" + hasServerPort +
                          " hasServerStatus=" + hasServerStatus);

                string serverStatus = hasServerStatus ? snapshot.GetValue<string>("serverStatus") : "";
                string serverHost = hasServerHost ? snapshot.GetValue<string>("serverHost") : "";
                int serverPort = hasServerPort ? snapshot.GetValue<int>("serverPort") : 0;

                Debug.Log("[FirebaseLobby] serverStatus=" + serverStatus +
                          " serverHost=" + serverHost +
                          " serverPort=" + serverPort);

                if (string.Equals(serverStatus, "error", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(serverStatus, "terminated", StringComparison.OrdinalIgnoreCase))
                {
                    string serverError = snapshot.ContainsField("serverError")
                        ? snapshot.GetValue<string>("serverError")
                        : "";
                    Debug.LogError("[FirebaseLobby] Edgegap server unavailable. Status=" +
                                   serverStatus + " Error=" + serverError);
                    ShowError(string.IsNullOrEmpty(serverError)
                        ? "Server failed to start."
                        : "Server failed to start: " + serverError);
                    yield break;
                }

                if (string.Equals(serverStatus, "ready", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(serverHost) && serverPort > 0)
                {
                    Debug.Log("[FirebaseLobby] Server info valid. Connecting to " + serverHost + ":" + serverPort);

                    if (GameManager.I == null)
                    {
                        Debug.LogError("[FirebaseLobby] GameManager.I is NULL.");
                        yield break;
                    }

                    GameManager.I.ConnectClientToServer(serverHost, serverPort);
                    yield break;
                }
            }
        }

        timer += 1f;
        yield return new WaitForSeconds(1f);
    }

    Debug.LogError("[FirebaseLobby] Timed out waiting for Edgegap server info.");
    ShowError("Server failed to start.");
} 

    private IEnumerator RequestEdgegapDeployment(string code)
    {
        if (string.IsNullOrWhiteSpace(createDeploymentUrl))
        {
            Debug.LogError("[FirebaseLobby] Edgegap deployment function URL is empty.");
            ShowError("Server automation is not configured.");
            deploymentRequestRoutine = null;
            yield break;
        }

        Task<string> tokenTask = FirebaseManager.I != null
            ? FirebaseManager.I.GetIdTokenAsync()
            : Task.FromResult("");
        yield return new WaitUntil(() => tokenTask.IsCompleted);

        string idToken = tokenTask.Status == TaskStatus.RanToCompletion
            ? tokenTask.Result
            : "";

        if (string.IsNullOrWhiteSpace(idToken))
        {
            Debug.LogError("[FirebaseLobby] Firebase sign-in returned no ID token.");
            ShowError("Could not authenticate for server creation.");
            deploymentRequestRoutine = null;
            yield break;
        }

        string json = JsonUtility.ToJson(new DeploymentRequest { lobbyCode = code });
        byte[] body = Encoding.UTF8.GetBytes(json);

        using (UnityWebRequest request = new UnityWebRequest("https://us-central1-entropy-7c113.cloudfunctions.net/createColiseumDeployment", UnityWebRequest.kHttpVerbPOST))
        {
            request.uploadHandler = new UploadHandlerRaw(body);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", "Bearer " + idToken);
            request.timeout = Mathf.CeilToInt(Mathf.Max(60f, serverReadyTimeoutSeconds));

            Debug.Log("[FirebaseLobby] Requesting automatic Edgegap deployment for lobby " + code);
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError("[FirebaseLobby] Deployment function failed. HTTP=" +
                               request.responseCode + " Error=" + request.error +
                               " Body=" + request.downloadHandler.text);

                if (request.responseCode > 0 && request.responseCode != 500)
                    ShowError("Could not request a game server.");
            }
            else
            {
                Debug.Log("[FirebaseLobby] Edgegap deployment function completed: " +
                          request.downloadHandler.text);
            }
        }

        deploymentRequestRoutine = null;
    }

    private void StopLobbyListener()
    {
        if (lobbyListener != null)
        {
            lobbyListener.Stop();
            lobbyListener = null;
        }
    }

    private void ShowError(string message)
    {
        if (errorText == null)
            return;

        errorText.text = message;
        errorText.fontSize = 32f;
        errorText.enableVertexGradient = false;
        errorText.gameObject.SetActive(true);
        if (!ColiseumMap.Selected)
        {
            errorText.outlineColor = Color.black;
            errorText.outlineWidth = 0.08f;
        }
    }

    public void ReportConnectionFailure(string message)
    {
        joinInProgress = false;
        matchStarted = false;
        ShowError(message);
    }

    private void HideError()
    {
        if (errorText != null)
            errorText.gameObject.SetActive(false);
    }
}
