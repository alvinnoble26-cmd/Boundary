using System.Collections;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using PurrNet;
using PurrNet.Transports;
using Firebase.Firestore;

public class GameManager : MonoBehaviour
{
    public static GameManager I { get; private set; }

    public enum GameState
    {
        Boot,
        Menu,
        Connecting,
        Loading,
        Playing,
        GameOver
    }

    public GameState State { get; private set; }

    [Header("Scenes")]
    public string menuSceneName = "Menu";
    public string gameSceneName = "Game";

    public enum MatchResult
    {
        None,
        Win,
        Loss
    }

    public MatchResult lastMatchResult { get; private set; } = MatchResult.None;
    public string lastEndReason { get; private set; } = "";
    internal enum MatchEntry { Legacy, Public, Host, Guest }
    internal MatchEntry Entry { get; private set; }
    internal string LastHighlight { get; private set; } = "";
    private string allocationOwner;
    internal bool ResultOwnerChanged => Entry != MatchEntry.Legacy && allocationOwner != AscentClient.Uid;
    internal event Action<MatchEntry, bool, int> RepeatOnline;
    internal event Action PracticeStartFailed;

    public string RematchStatus { get; private set; } = "";
    public event Action<string> RematchStatusChanged;

    [Header("Networking")]
    [SerializeField] private NetworkManager net;
    [SerializeField] private float playerRegistrationTimeoutSeconds = 20f;

    [Header("Transport")]
    [Tooltip("Optional. If empty, GameManager will auto-find the UDPTransport in the scene.")]
    [SerializeField] private MonoBehaviour udpTransport;

    [Header("End Game")]
    [SerializeField] private float returnToMenuDelay = 0.2f;

    private FirebaseFirestore db;
    private ListenerRegistration matchResultListener;
    private ListenerRegistration rematchListener;
    private string currentLobbyCode = "";
    private string localLobbyRole = "";
    private string lastLobbyCode = "";
    private string lastLobbyRole = "";
    private int rematchRound;
    private bool rematchResetInProgress;
    private bool rematchConnecting;
    private Coroutine rematchDeadlineRoutine;

    private bool hasLoadedGameScene;
    private bool receivedMatchResult;
    private bool isBusy;
    private MatchLoadingScreen loadingScreen;

    private void ShowMatchLoading()
    {
        if (IsServerBuild()) return;
        HideMatchLoading();
        string mode = IsStarTutorial ? "TUTORIAL" : IsPlayground ? "PLAYGROUND" :
            (RiftMatch ? "RIFT RINGS" : "DYSON") + (TeamMatch ? "   2v2" : "   1v1");
        loadingScreen = MatchLoadingScreen.Create(mode, isPracticeMode && FallbackCpuTrophies < 0);
    }

    private void HideMatchLoading()
    {
        if (loadingScreen) loadingScreen.Dismiss();
        loadingScreen = null;
    }
    private bool isEndingGame;
    private bool isPracticeMode;
    private bool returnToServerSelector;
    private Coroutine roundStartGateRoutine;
    private bool networkEventsSubscribed;
    private bool reachedMenu;
    private bool returningToMenu;
    private bool checkSession;
    private bool connectionInterrupted;
    private bool suspended;
    internal ColiseumMatchSearch.Ticket Search { get; set; }
    internal bool CanStartSearch => State == GameState.Menu && !isBusy && !returningToMenu &&
        !suspended && (!net || (net.clientState == ConnectionState.Disconnected &&
            net.serverState == ConnectionState.Disconnected));
    internal bool CanLeavePractice => !isBusy && !returningToMenu && !suspended &&
        (State == GameState.Playing || State == GameState.GameOver);

    public bool IsPracticeMode => isPracticeMode;
    public bool IsCpuPractice { get; private set; }
    internal bool IsStarTutorial { get; private set; }
    internal bool HasStarTutorialFeat { get; private set; }
    internal const string StarTutorialFeatPreference = "cosmetics.first_ignition";

    internal void EarnStarTutorialFeat()
    {
        if (!IsStarTutorial || !IsCpuPractice || HasStarTutorialFeat) return;
        HasStarTutorialFeat = true;
        PlayerPrefs.SetInt(StarTutorialFeatPreference, 1);
        PlayerPrefs.Save();
    }
    private bool waitingForRandomOpponent;
    private readonly int[] localAbilityUses = new int[256];
    internal int LocalMatchesStarted { get; private set; }
    internal int LocalMatchesCompleted { get; private set; }
    internal int LocalRepeatStarts => Mathf.Max(0, LocalMatchesStarted - 1);
    internal float LocalMeanFps => sampledSeconds > 0f ? sampledFrames / sampledSeconds : 0f;
    internal float LocalActiveSeconds => sampledSeconds;
    internal int LocalAbilityUses(AbilityId id) => (uint)id < localAbilityUses.Length ? localAbilityUses[(int)id] : 0;
    private int sampledFrames;
    private float sampledSeconds;

    private ITransport resumeTransport;
    private double resumedAt;

    private uint pulseSerial, lastReceipt, resyncSerial;
    private int probes;
    private double nextPulse, lastAlive, returnBy, retryAt;
    private bool resync, reconnecting, pulseSupported;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    internal bool SeatConfirmed => pulseSupported && !reconnecting && !resync;
#endif
    private bool OnlineSeat => net && !net.isServer && !isPracticeMode && !returningToMenu && !isEndingGame &&
        !string.IsNullOrEmpty(ColiseumAdmission.Credential);

    private void ClearPresence()
    {
        resync = reconnecting = pulseSupported = false;
        returnBy = nextPulse = lastAlive = retryAt = 0;
        resyncSerial = lastReceipt = 0;
        probes = 0;
    }

    private void Pulse(byte kind)
    {
        if (!OnlineSeat || !net.isClient || State != GameState.Playing) return;
        // A released server will not acknowledge the optional extension.
        if (!pulseSupported && kind != MatchPulse.Leave && probes++ >= 8) return;
        if (kind == MatchPulse.Resume && resyncSerial == 0) resyncSerial = pulseSerial + 1;
        net.SendToServer(new MatchPulse { serial = ++pulseSerial, kind = kind },
            kind == MatchPulse.Active ? Channel.Unreliable : Channel.ReliableOrdered);
        if (kind == MatchPulse.Away || kind == MatchPulse.Leave)
            net.currentTransport?.SendMessages(0f);
        nextPulse = Time.realtimeSinceStartupAsDouble + .5;
    }

    private void OnReceipt(PlayerID sender, MatchReceipt receipt, bool server)
    {
        if (server || suspended || !OnlineSeat || BoundaryMatchController.SeatExpired(returnBy, Time.realtimeSinceStartupAsDouble) ||
            unchecked((int)(receipt.serial - lastReceipt)) <= 0 ||
            (resync && (resyncSerial == 0 || unchecked((int)(receipt.serial - resyncSerial)) < 0))) return;
        lastReceipt = receipt.serial;
        lastAlive = Time.realtimeSinceStartupAsDouble;
        pulseSupported = true;
        reconnecting = false;
        returnBy = 0;
        StopResumeCheck();
    }

    private void OnCooldowns(PlayerID sender, OwnerCooldowns data, bool server)
    {
        if (server || suspended || !resync || resyncSerial == 0 || !OnlineSeat ||
            unchecked((int)(data.serial - resyncSerial)) < 0) return;
        var me = BoundaryPlayerState.LocalHuman(SceneManager.GetActiveScene());
        if (!me || !me.isSpawned || !me.TryGetComponent<PlayerAbilities>(out var kit)) return;
        kit.RestoreOwnerCooldowns(data);
        resync = false;
        resyncSerial = 0;
    }

    private void OnMotion(PlayerID sender, OwnerMotion data, bool server)
    {
        if (server || suspended || !OnlineSeat || reconnecting) return;
        var me = BoundaryPlayerState.LocalHuman(SceneManager.GetActiveScene());
        if (me && me.isSpawned && me.TryGetComponent<PlayerMovement>(out var movement))
            movement.AcceptOwnerMotion(data);
    }

    private void TickPresence()
    {
        if (!OnlineSeat || suspended) return;
        double now = Time.realtimeSinceStartupAsDouble;
        if (returnBy > 0 && now >= returnBy)
        {
            ClearPresence();
            StopAllCoroutines();
            roundStartGateRoutine = rematchDeadlineRoutine = null;
            StartCoroutine(DisconnectRoutine());
            return;
        }
        if (State == GameState.Playing && net.isClient)
        {
            // A slow second player may spend many seconds loading. Do not consume
            // extension probes while the server is still waiting for the roster.
            var match = BoundaryMatchController.Instance;
            if (now >= nextPulse && (pulseSupported || probes < 8) && match &&
                match.Phase != BoundaryPhase.Waiting && BoundaryPlayerState.LocalHuman(SceneManager.GetActiveScene()))
                Pulse(resync ? MatchPulse.Resume : MatchPulse.Active);
            if (pulseSupported && !reconnecting && now - lastAlive > 2)
            {
                BeginReconnect();
                net.StopClient();
            }
        }
        if (!reconnecting || now < retryAt || net.clientState != ConnectionState.Disconnected ||
            net.playerModule != null) return;
        if (ResultOwnerChanged)
        {
            ClearPresence();
            StartCoroutine(DisconnectRoutine());
            return;
        }
        // Use only the allocation and seat held in this process. Do not requeue.
        retryAt = now + .75;
        Time.timeScale = 1f;
        SetState(GameState.Connecting);
        net.StartClient();
    }

    private void BeginReconnect()
    {
        if (reconnecting) return;
        double now = Time.realtimeSinceStartupAsDouble;
        if (returnBy == 0) returnBy = lastAlive + BoundaryMatchController.ReconnectSeconds;
        retryAt = now + .2;
        reconnecting = resync = true;
        resyncSerial = 0;
        nextPulse = 0;
        StopResumeCheck();
        if (roundStartGateRoutine != null) StopCoroutine(roundStartGateRoutine);
        roundStartGateRoutine = null;
    }

    private void OnApplicationQuit() => Pulse(MatchPulse.Leave);

    private void Update()
    {
        TickPresence();
        if (resumeTransport != null && Time.realtimeSinceStartupAsDouble - resumedAt >= 8)
        {
            StopResumeCheck();
            CheckClientSession(silent: true);
        }
        // Check after PurrNet has processed its callbacks. A disconnect event
        // fires before the transport has marked its scene cleanup in progress.
        if (checkSession)
        {
            checkSession = false;
            CheckClientSession();
            connectionInterrupted = false;
        }
        if (!suspended) Search?.Tick();
        if (Application.isBatchMode || State != GameState.Playing || Time.timeScale <= 0f ||
            !Application.isFocused || Time.unscaledDeltaTime <= 0f) return;
        sampledFrames++;
        sampledSeconds += Time.unscaledDeltaTime;
    }

    private void OnApplicationPause(bool paused)
    {
        bool wasSuspended = suspended;
        suspended = paused;
        StopResumeCheck();
        if (paused)
        {
            ReleaseLocalInput();
            if (OnlineSeat && State == GameState.Playing)
            {
                if (returnBy == 0) returnBy = Time.realtimeSinceStartupAsDouble + BoundaryMatchController.ReconnectSeconds;
                Pulse(MatchPulse.Away);
            }
            return;
        }
        checkSession = true;
        // A mobile socket can still report Connected after a network switch.
        // Listen only on resume, using the normal replication traffic.
        if (!wasSuspended || !net || !net.isClient || net.isServer ||
            (State != GameState.Loading && State != GameState.Playing)) return;
        resumedAt = Time.realtimeSinceStartupAsDouble;
        if (OnlineSeat && State == GameState.Playing)
        {
            var local = BoundaryPlayerState.LocalHuman(SceneManager.GetActiveScene());
            if (local && local.TryGetComponent<PlayerInputReader>(out var reader)) reader.RebindOwner();
            ReleaseLocalInput();
            if (returnBy > 0 && resumedAt >= returnBy) return;
            resync = true;
            resyncSerial = 0;
            lastAlive = resumedAt;
            Pulse(MatchPulse.Resume);
            if (pulseSupported) return;
        }
        resumeTransport = net.currentTransport;
        if (resumeTransport != null) resumeTransport.onDataReceived += OnResumedPacket;
    }

    private void OnResumedPacket(Connection connection, ByteData data, bool asServer)
    {
        // Let buffered packets drain before treating a packet as fresh.
        if (!asServer && !pulseSupported && Time.realtimeSinceStartupAsDouble - resumedAt >= .25)
        {
            returnBy = 0;
            StopResumeCheck();
        }
    }

    private void StopResumeCheck()
    {
        if (resumeTransport == null) return;
        resumeTransport.onDataReceived -= OnResumedPacket;
        resumeTransport = null;
    }

    private void OnApplicationFocus(bool focused)
    {
        if (focused) checkSession = true;
        else if (!suspended) ReleaseLocalInput();
    }

    private void ReleaseLocalInput()
    {
        if (State != GameState.Playing || returningToMenu || IsServerBuild()) return;
        var local = BoundaryPlayerState.LocalHuman(SceneManager.GetActiveScene());
        if (!local || !local.isSpawned) return;
        if (local.TryGetComponent<PlayerInputReader>(out var reader)) reader.ReleaseControls();
        if (local.TryGetComponent<PlayerAbilities>(out var abilities)) abilities.CancelHeldInputForVoidShot();
        BoundaryHUD.CancelStarInput();
    }

    private void OnClientConnectionState(ConnectionState state)
    {
        connectionInterrupted = state == ConnectionState.Disconnected;
        if (connectionInterrupted)
        {
            if (OnlineSeat && pulseSupported && State == GameState.Playing) BeginReconnect();
            checkSession = true;
        }
    }

    private void CheckClientSession(bool silent = false)
    {
        // The first Boot belongs to account startup. Later Boots can be loaded
        // by network cleanup, when the persistent managers won't run Start again.
        if (!reachedMenu || returningToMenu || isEndingGame || IsServerBuild() ||
            (reconnecting && OnlineSeat)) return;
        bool idleMenu = State == GameState.Menu && !isBusy;
        if (idleMenu) Time.timeScale = 1f;
        // StartClient defers opening its socket by one frame. Only an actual
        // disconnect can interrupt that wait, never a focus callback alone.
        bool lostConnection = State == GameState.Connecting && connectionInterrupted && !isPracticeMode;
        bool lostMatch = (State == GameState.Playing || State == GameState.Loading) &&
                         (!net || !net.isClient || (isPracticeMode && !net.isServer) ||
                          (silent && !isPracticeMode && !net.isServer));
        bool staleClient = idleMenu && net && (!net.isOffline || net.clientState == ConnectionState.Connecting);
        if (State != GameState.Boot && !lostConnection && !lostMatch && !staleClient) return;

        Debug.Log("[GameManager] Interrupted session. Returning to Menu.");
        // Invalidate outstanding connection, spawn gate and practice watchdog
        // work before it can write into the next session.
        StopAllCoroutines();
        roundStartGateRoutine = null;
        rematchDeadlineRoutine = null;
        ClearLastResult();
        StopListeningForMatchResult();
        StopListeningForRematch();
        StartCoroutine(DisconnectRoutine());
    }

    internal void RecordLocalAbilityUse(AbilityId id)
    {
        if (State == GameState.Playing && (uint)id < localAbilityUses.Length)
            localAbilityUses[(int)id]++;
    }
    public bool IsPlayground => isPracticeMode && !IsCpuPractice;
    public bool LastMatchWasCpu { get; private set; }
    public bool LastMatchWasPlayground { get; private set; }
    private int onlineCapacity = 2;
    public int RequiredPlayerObjects => isPracticeMode ? onlineCapacity :
        ColiseumAdmission.Capacity > 0 ? ColiseumAdmission.Capacity : onlineCapacity;
    internal bool TeamMatch => RequiredPlayerObjects == 4;
    internal bool TeamPractice => IsCpuPractice && TeamMatch;
    internal string CpuOpponentName { get; private set; }
    internal int FallbackCpuTrophies { get; private set; } = -1;
    private int previousFallbackName = -1;

    internal bool RiftMatch { get; private set; } =
        ColiseumAdmission.Capacity > 0 && System.Environment.GetEnvironmentVariable("BOUNDARY_MODE") == "rift";

    internal void JoinAllocation(int size, string credential, string address, int port, bool queued, bool rift = false,
        bool hosting = false, int cpuName = -1)
    {
        ClearPresence();
        resync = true;
        RiftMatch = rift;
        onlineCapacity = size;
        ColiseumAdmission.Credential = credential;
        SetLobbyInfo("", "");
        RememberAllocation(queued, hosting);
        // Presentation only. Only the server environment reserves seats and sets difficulty.
        if (queued && size == 2) CpuOpponentName = BoundaryCpuRules.DuelName(cpuName);
        ConnectClientToServer(address, port, queued);
    }

    private void RememberAllocation(bool queued, bool hosting)
    {
        // A fresh online seat must never inherit the previous practice replay route.
        LastMatchWasCpu = false;
        LastMatchWasPlayground = false;
        Entry = queued ? MatchEntry.Public : hosting ? MatchEntry.Host : MatchEntry.Guest;
        allocationOwner = AscentClient.Uid;
    }

    private void ClearMatchContext()
    {
        Entry = MatchEntry.Legacy;
        allocationOwner = null;
        LastHighlight = "";
        CpuOpponentName = null;
        FallbackCpuTrophies = -1;
    }

    private void Awake()
    {
        if (I != null && I != this)
        {
            Destroy(gameObject);
            return;
        }

        I = this;
        if (ColiseumAdmission.Capacity == 2 && ColiseumAdmission.CpuCount == 1)
            CpuOpponentName = BoundaryCpuRules.DuelName(ColiseumAdmission.DuelCpuName);
        if (Application.isMobilePlatform) Application.targetFrameRate = 60;
        HasStarTutorialFeat = !IsServerBuild() && PlayerPrefs.GetInt(StarTutorialFeatPreference, 0) == 1;
        DontDestroyOnLoad(gameObject);

        ResolveNetworkManager();
        SubscribeToNetworkEvents();
        ResolveUdpTransport();

        SceneManager.sceneLoaded += OnSceneLoaded;

        isBusy = false;
        isEndingGame = false;
        hasLoadedGameScene = false;
    }

    private void Start()
    {
        SetState(GameState.Boot);
#if DEVELOPMENT_BUILD && UNITY_STANDALONE && !BOUNDARY_LEGACY_STADIUM
        if (MetroLoopbackSmoke.Rendered) return;
#endif

        if (IsServerBuild())
        {
            Debug.Log("[GameManager] Server build detected. Not loading Menu.");
            return;
        }

#if UNITY_IOS && !UNITY_EDITOR
        // FirebaseManager resumes Boot after the native account flow completes.
        return;
#else
        EnterAccountMenu();
#endif
    }

    internal void EnterAccountMenu()
    {
        if (!IsNetworkRunning())
        {
            if (SceneManager.GetActiveScene().name != menuSceneName)
                SceneManager.LoadScene(menuSceneName);
            else
                SetState(GameState.Menu);
        }
    }

    private void OnDestroy()
    {
        StopResumeCheck();
        if (I == this)
        {
            HideMatchLoading();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            UnsubscribeFromNetworkEvents();
            StopListeningForMatchResult();
            StopListeningForRematch();
        }
    }

    private void ResolveNetworkManager()
    {
        if (net != null)
            return;

        net = NetworkManager.main != null
            ? NetworkManager.main
            : FindObjectOfType<NetworkManager>(true);
    }

    private void SubscribeToNetworkEvents()
    {
        if (net == null || networkEventsSubscribed)
            return;

        net.onLocalPlayerReceivedID += OnLocalPlayerReceivedID;
        net.onClientConnectionState += OnClientConnectionState;
        net.Subscribe<MatchReceipt>(OnReceipt, false);
        net.Subscribe<OwnerCooldowns>(OnCooldowns, false);
        net.Subscribe<OwnerMotion>(OnMotion, false);
        networkEventsSubscribed = true;
    }

    private void UnsubscribeFromNetworkEvents()
    {
        if (net == null || !networkEventsSubscribed)
            return;

        net.onLocalPlayerReceivedID -= OnLocalPlayerReceivedID;
        net.onClientConnectionState -= OnClientConnectionState;
        net.Unsubscribe<MatchReceipt>(OnReceipt, false);
        net.Unsubscribe<OwnerCooldowns>(OnCooldowns, false);
        net.Unsubscribe<OwnerMotion>(OnMotion, false);
        networkEventsSubscribed = false;
    }

    private void OnLocalPlayerReceivedID(PlayerID player)
    {
        Debug.Log("[GameManager] PurrNet registered local player ID " + player + ".");
    }

    private void ResolveUdpTransport()
    {
        if (udpTransport != null && udpTransport.GetType().Name.Contains("UDPTransport"))
        {
            Debug.Log("[GameManager] UDPTransport already assigned: " + udpTransport.GetType().FullName);
            return;
        }

        MonoBehaviour[] allBehaviours = FindObjectsOfType<MonoBehaviour>(true);

        foreach (MonoBehaviour behaviour in allBehaviours)
        {
            if (behaviour == null)
                continue;

            string typeName = behaviour.GetType().Name;

            if (typeName.Contains("UDPTransport"))
            {
                udpTransport = behaviour;
                Debug.Log("[GameManager] Auto-found UDPTransport: " + behaviour.GetType().FullName);
                return;
            }
        }

        Debug.LogWarning("[GameManager] UDPTransport not found yet. Will try again before connecting.");
    }

    public void SetLobbyInfo(string lobbyCode, string role)
    {
        StopListeningForMatchResult();

        ClearMatchContext();
        currentLobbyCode = lobbyCode;
        localLobbyRole = role;
        lastLobbyCode = lobbyCode;
        lastLobbyRole = role;
        receivedMatchResult = false;
        isEndingGame = false;
        hasLoadedGameScene = false;
        lastMatchResult = MatchResult.None;
        lastEndReason = "";
        SetRematchStatus("");

        Debug.Log("[GameManager] Lobby info set. Code=" + currentLobbyCode + " Role=" + localLobbyRole);

        StartListeningForMatchResult();
    }

    private void StartListeningForMatchResult()
    {
        // City-enabled peers receive their winner from the authoritative match director.
        if (UsesServerDomainResult) return;
        if (string.IsNullOrEmpty(currentLobbyCode))
        {
            Debug.LogWarning("[GameManager] Cannot listen for match result. No lobby code.");
            return;
        }

        if (string.IsNullOrEmpty(localLobbyRole))
        {
            Debug.LogWarning("[GameManager] Cannot listen for match result. No local role.");
            return;
        }

        if (db == null)
            db = FirebaseFirestore.DefaultInstance;

        StopListeningForMatchResult();

        DocumentReference lobbyRef = db.Collection(FirebaseLobbyManager.LobbyCollection).Document(currentLobbyCode);

        matchResultListener = lobbyRef.Listen(snapshot =>
        {
            if (receivedMatchResult)
                return;

            if (!snapshot.Exists)
                return;

            if (!snapshot.ContainsField("matchEnded"))
                return;

            bool matchEnded = snapshot.GetValue<bool>("matchEnded");

            if (!matchEnded)
                return;

            if (!snapshot.ContainsField("loserRole"))
                return;

            string loserRole = snapshot.GetValue<string>("loserRole");

            Debug.Log("[GameManager] Firebase match result received. LoserRole=" + loserRole + " MyRole=" + localLobbyRole);

            receivedMatchResult = true;

            bool won = loserRole != localLobbyRole;
            EndConfirmedMatch(won, won ? "You are the last player alive." : "You were consumed by the black hole.",
                ResolveLobbyWinner(won));
        });

        Debug.Log("[GameManager] Listening for Firebase match result.");
    }

    private void StopListeningForMatchResult()
    {
        if (matchResultListener != null)
        {
            matchResultListener.Stop();
            matchResultListener = null;
        }
    }

    public async void ReportLocalPlayerLost(string reason = "You were consumed by the black hole.")
    {
        if (UsesServerDomainResult || receivedMatchResult || isEndingGame)
            return;

        if (IsPlayground)
        {
            Debug.Log("[GameManager] Ignoring Playground death: " + reason);
            return;
        }

        if (isPracticeMode)
        {
            EndConfirmedMatch(false, reason, ResolveLobbyWinner(false));
            return;
        }

        if (string.IsNullOrEmpty(currentLobbyCode) || string.IsNullOrEmpty(localLobbyRole))
        {
            Debug.LogWarning("[GameManager] No lobby info. Ending local loss only.");
            EndGameLoss(reason);
            return;
        }

        receivedMatchResult = true;

        if (db == null)
            db = FirebaseFirestore.DefaultInstance;

        bool reported = false;
        try
        {
            DocumentReference lobbyRef = db.Collection(FirebaseLobbyManager.LobbyCollection).Document(currentLobbyCode);

            await lobbyRef.UpdateAsync(new System.Collections.Generic.Dictionary<string, object>
            {
                { "matchEnded", true },
                { "loserRole", localLobbyRole },
                { "endReason", reason },
                { "endedAt", Timestamp.GetCurrentTimestamp() },
                { "hostRematchReady", false },
                { "joinerRematchReady", false }
            });

            Debug.Log("[GameManager] Reported local player lost. Role=" + localLobbyRole);
            reported = true;
        }
        catch (System.Exception e)
        {
            Debug.LogError("[GameManager] Failed to report loss to Firebase: " + e);
        }

        if (reported) EndConfirmedMatch(false, reason, ResolveLobbyWinner(false));
        else EndGameLoss(reason);
    }

    public void ConnectClientToServer(string address, int port) => ConnectClientToServer(address, port, false);

    internal void ConnectRandomMatch(string address, int port) => ConnectClientToServer(address, port, true);

    private void ConnectClientToServer(string address, int port, bool randomMatch)
    {
        if (isBusy) return;
        if (string.IsNullOrEmpty(address))
        {
            Debug.LogError("[GameManager] Cannot connect. Address is empty.");
            return;
        }

        if (port <= 0)
        {
            Debug.LogError("[GameManager] Cannot connect. Port is invalid: " + port);
            return;
        }

        bool transportUpdated = SetTransportAddressAndPort(address, port);

        if (!transportUpdated)
        {
            Debug.LogError("[GameManager] Transport was NOT updated. Not connecting.");
            return;
        }

        Debug.Log("[GameManager] Connecting client to " + address + ":" + port);

#if UNITY_IOS && !UNITY_EDITOR
        FirebaseManager.EntropyPrepareRoster(currentLobbyCode ?? "", ColiseumAdmission.Credential ?? "");
#endif
        waitingForRandomOpponent = randomMatch;
        ConnectClient();
    }

    private bool SetTransportAddressAndPort(string address, int port)
    {
        ResolveUdpTransport();

        if (udpTransport == null)
        {
            Debug.LogError("[GameManager] UDPTransport reference is missing and could not be found.");
            return false;
        }

        Debug.Log("[GameManager] udpTransport reference type = " + udpTransport.GetType().FullName);

        System.Type transportType = udpTransport.GetType();

        bool addressSet = false;
        bool portSet = false;

        string[] addressNames =
        {
            "address",
            "Address",
            "_address",
            "clientAddress",
            "ClientAddress",
            "_clientAddress",
            "clientHost",
            "ClientHost",
            "_clientHost",
            "host",
            "Host",
            "_host",
            "ip",
            "IP",
            "_ip"
        };

        foreach (string name in addressNames)
        {
            var field = transportType.GetField(
                name,
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic
            );

            if (field != null && field.FieldType == typeof(string))
            {
                field.SetValue(udpTransport, address);
                addressSet = true;
                Debug.Log("[GameManager] Set UDPTransport field " + name + " = " + address);
                break;
            }

            var prop = transportType.GetProperty(
                name,
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic
            );

            if (prop != null && prop.CanWrite && prop.PropertyType == typeof(string))
            {
                prop.SetValue(udpTransport, address);
                addressSet = true;
                Debug.Log("[GameManager] Set UDPTransport property " + name + " = " + address);
                break;
            }
        }

        string[] portNames =
        {
            "serverPort",
            "ServerPort",
            "_serverPort",
            "port",
            "Port",
            "_port",
            "listenPort",
            "ListenPort",
            "_listenPort",
            "bindPort",
            "BindPort",
            "_bindPort",
            "clientPort",
            "ClientPort",
            "_clientPort"
        };

        foreach (string name in portNames)
        {
            var field = transportType.GetField(
                name,
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic
            );

            if (field != null)
            {
                if (field.FieldType == typeof(int))
                {
                    field.SetValue(udpTransport, port);
                    portSet = true;
                    Debug.Log("[GameManager] Set UDPTransport field " + name + " = " + port);
                    break;
                }

                if (field.FieldType == typeof(ushort))
                {
                    field.SetValue(udpTransport, (ushort)port);
                    portSet = true;
                    Debug.Log("[GameManager] Set UDPTransport field " + name + " = " + port);
                    break;
                }

                if (field.FieldType == typeof(uint))
                {
                    field.SetValue(udpTransport, (uint)port);
                    portSet = true;
                    Debug.Log("[GameManager] Set UDPTransport field " + name + " = " + port);
                    break;
                }
            }

            var prop = transportType.GetProperty(
                name,
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic
            );

            if (prop != null && prop.CanWrite)
            {
                if (prop.PropertyType == typeof(int))
                {
                    prop.SetValue(udpTransport, port);
                    portSet = true;
                    Debug.Log("[GameManager] Set UDPTransport property " + name + " = " + port);
                    break;
                }

                if (prop.PropertyType == typeof(ushort))
                {
                    prop.SetValue(udpTransport, (ushort)port);
                    portSet = true;
                    Debug.Log("[GameManager] Set UDPTransport property " + name + " = " + port);
                    break;
                }

                if (prop.PropertyType == typeof(uint))
                {
                    prop.SetValue(udpTransport, (uint)port);
                    portSet = true;
                    Debug.Log("[GameManager] Set UDPTransport property " + name + " = " + port);
                    break;
                }
            }
        }

        if (!addressSet)
            Debug.LogError("[GameManager] Could not find UDPTransport address field.");

        if (!portSet)
            Debug.LogError("[GameManager] Could not find UDPTransport port field.");

        if (!addressSet || !portSet)
            DumpTransportMembers(udpTransport);

        return addressSet && portSet;
    }

    private void DumpTransportMembers(MonoBehaviour target)
    {
        if (target == null)
            return;

        System.Type type = target.GetType();

        Debug.Log("[GameManager] Dumping UDPTransport fields/properties for: " + type.FullName);

        var fields = type.GetFields(
            System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.Public |
            System.Reflection.BindingFlags.NonPublic
        );

        foreach (var field in fields)
            Debug.Log("[GameManager] FIELD: " + field.Name + " TYPE: " + field.FieldType.Name);

        var props = type.GetProperties(
            System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.Public |
            System.Reflection.BindingFlags.NonPublic
        );

        foreach (var prop in props)
            Debug.Log("[GameManager] PROPERTY: " + prop.Name + " TYPE: " + prop.PropertyType.Name + " CAN_WRITE=" + prop.CanWrite);
    }

private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
{
    Debug.Log("[GameManager] sceneLoaded => " + scene.name);

#if UNITY_IOS && !UNITY_EDITOR
    if (!IsServerBuild())
        FirebaseManager.ShowMatchNames(scene.name == gameSceneName && !isPracticeMode,
            currentLobbyCode, ColiseumAdmission.Credential);
#endif
    if (scene.name == gameSceneName)
    {
        if (returningToMenu) return;
        Time.timeScale = 0f;
        hasLoadedGameScene = true;
        SetState(GameState.Playing);
        isBusy = false;

        if (roundStartGateRoutine != null)
            StopCoroutine(roundStartGateRoutine);
        roundStartGateRoutine = StartCoroutine(WaitForBothLoadedPlayers());

        return;
    }

    if (scene.name == menuSceneName)
    {
        Time.timeScale = 1f;
        if (IsConnectedToServer())
        {
            Debug.LogWarning("[GameManager] Menu loaded while connected. Ignoring menu state reset.");
            return;
        }

        reachedMenu = true;
        returningToMenu = false;
        SetState(GameState.Menu);
        isBusy = false;
        isEndingGame = false;

        ResolveNetworkManager();
        SubscribeToNetworkEvents();
        ResolveUdpTransport();
        return;
    }

    if (scene.name == "Boot")
    {
        if (IsConnectedToServer())
        {
            Debug.LogWarning("[GameManager] Boot loaded while connected. Ignoring boot/menu reset.");
            return;
        }

        SetState(GameState.Boot);
        if (reachedMenu) checkSession = true;
        return;
    }
}

private IEnumerator WaitForBothLoadedPlayers()
{
    int requiredPlayers = RequiredPlayerObjects;
    Debug.Log("[GameManager] Round paused until " + requiredPlayers + " player object(s) are loaded.");

    double readyDeadline = Time.realtimeSinceStartupAsDouble + ColiseumMatchSearch.TimeoutSeconds;
    while (SceneManager.GetActiveScene().name == gameSceneName)
    {
        ResolveNetworkManager();
        int connectedPlayers = net != null ? net.playerCount : 0;
        PlayerMovement[] players = FindObjectsByType<PlayerMovement>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        bool opponentReady = !isPracticeMode;
        if (ColiseumAdmission.CpuCount > 0 && net && net.isServer && !isPracticeMode)
        {
            int requiredHumans = requiredPlayers - ColiseumAdmission.CpuCount;
            opponentReady = connectedPlayers >= requiredHumans && BoundaryCpuController.FillTeamSeats(net, requiredHumans);
        }
        else if (IsCpuPractice)
        {
            foreach (PlayerMovement player in players)
            {
                if (player.isOwner && !player.IsCpuControlled)
                {
                    opponentReady = BoundaryCpuController.TrySpawn(player);
                    break;
                }
            }
        }
        else if (IsPlayground)
        {
            foreach (PlayerMovement player in players)
            {
                if (player.isOwner && !player.IsCpuControlled)
                {
                    opponentReady = BoundaryPracticeDummy.TrySpawn(player);
                    break;
                }
            }
        }
        int loadedPlayers = players.Length;
        if (loadingScreen) loadingScreen.Waiting(loadedPlayers, requiredPlayers);

        bool namedDuel = requiredPlayers == 2 && CpuOpponentName != null;
        // Only the server knows how many team seats are CPUs. On a joining client
        // the four replicated fighters are sufficient to enter the local preview.
        bool teamClient = requiredPlayers == 4 && net && net.isClient && !net.isServer;
        if (opponentReady && (teamClient || connectedPlayers >= (isPracticeMode || namedDuel ? 1 : requiredPlayers - ColiseumAdmission.CpuCount)) &&
            loadedPlayers >= requiredPlayers)
            break;

        if (!isPracticeMode && net != null && net.isClient && !net.isServer &&
            BoundaryMatchController.Instance && (BoundaryMatchController.Instance.Stars.active || BoundaryMatchController.Instance.Rings.active))
            break; // Rejoining a started round after somebody else left.

        if (!isPracticeMode && net != null && net.isClient && !net.isServer &&
            Time.realtimeSinceStartupAsDouble >= readyDeadline)
        {
            bool fallback = waitingForRandomOpponent && !TeamMatch && string.IsNullOrEmpty(ColiseumAdmission.Credential);
            waitingForRandomOpponent = false;
            roundStartGateRoutine = null;
            Time.timeScale = 1f;
            if (!fallback)
            {
                returnToServerSelector = true;
                yield return DisconnectRoutine();
            }
            else yield return StartPracticeRoutine(true, rift: RiftMatch, matchFallback: true);
            yield break;
        }

        yield return new WaitForSecondsRealtime(0.1f);
    }

    waitingForRandomOpponent = false;
    HideMatchLoading();
    // Clients and the dedicated host share the same paused gate. Never leave a
    // reconnecting player behind a card while the authoritative round is live.
    if ((requiredPlayers == 2 || requiredPlayers == 4) && !IsPlayground && !IsStarTutorial)
    {
        float start = Time.unscaledTime;
        bool presented = IsServerBuild();
        while (Time.unscaledTime - start < DuelOpeningSeconds &&
               SceneManager.GetActiveScene().name == gameSceneName)
        {
            var round = BoundaryMatchController.Instance;
            if (round && round.Phase != BoundaryPhase.Waiting) break;
            if (!presented) presented = BoundaryHUD.ShowDuelOpening(start, requiredPlayers == 4);
            yield return null;
        }
    }
    else yield return new WaitForSecondsRealtime(0.5f);

    if (SceneManager.GetActiveScene().name == gameSceneName)
    {
        Time.timeScale = 1f;
        Debug.Log("[GameManager] Required players loaded. Round started.");
    }

    roundStartGateRoutine = null;
}
internal const float DuelOpeningSeconds = 4f;
private bool IsConnectedToServer()
{
    ResolveNetworkManager();

    if (net == null)
        return false;

    return net.isClient || net.clientState.ToString() == "Connected";
}

    public void ConnectClient()
    {
        if (isBusy)
            return;

        StartCoroutine(ConnectClientRoutine());
    }

    private IEnumerator ConnectClientRoutine()
    {
        isBusy = true;
        SetState(GameState.Connecting);

        ResolveNetworkManager();
        SubscribeToNetworkEvents();

        if (net == null)
        {
            Debug.LogError("[GameManager] NetworkManager not found.");
            ReportConnectionFailure("Game networking is unavailable. Please restart the app.");
            SetState(GameState.Menu);
            isBusy = false;
            yield break;
        }

        if (net.isClient)
        {
            ReportConnectionFailure("Previous connection still active. Please try again.");
            yield return DisconnectRoutine();
            yield break;
        }

        Debug.Log("[GameManager] Starting client...");
        ShowMatchLoading();
        net.StartClient();

        float t = 0f;
        while (t < 8f)
        {
            if (net.clientState.ToString() == "Connected" || net.isClient)
                break;

            t += 0.25f;
            yield return new WaitForSecondsRealtime(0.25f);
        }

        if (!(net.clientState.ToString() == "Connected" || net.isClient))
        {
            Debug.LogError("[GameManager] Failed to connect to server.");
            try { net.StopClient(); } catch (Exception e) { Debug.LogWarning("[GameManager] StopClient failed: " + e.Message); }
            ReportConnectionFailure("Could not connect to the game server. Please try again.");
            SetState(GameState.Menu);
            isBusy = false;
            yield break;
        }

        // A nearby server can finish loading Game during the first transport
        // poll. OnSceneLoaded has already opened the round gate in that case.
        if (hasLoadedGameScene && State == GameState.Playing) yield break;
        Debug.Log("[GameManager] UDP transport connected. Waiting for PurrNet player registration and Game scene.");
        SetState(GameState.Loading);

        float sceneWait = 0f;
        float timeout = Mathf.Max(5f, playerRegistrationTimeoutSeconds);
        while (sceneWait < timeout)
        {
            string activeScene = SceneManager.GetActiveScene().name;

            if (!net.isClient || net.clientState.ToString() == "Disconnected")
            {
                Debug.LogError("[GameManager] Server connection ended before the Game scene was assigned.");
                ReportConnectionFailure("The game server ended the connection. Please try again.");
                SetState(GameState.Menu);
                isBusy = false;
                yield break;
            }

            if (hasLoadedGameScene || activeScene == gameSceneName)
            {
                Debug.Log("[GameManager] Game scene confirmed loaded.");
                hasLoadedGameScene = true;
                if (State != GameState.Playing) SetState(GameState.Playing);
                isBusy = false;
                yield break;
            }

            Debug.Log("[GameManager] Waiting for Game scene. Active scene=" + activeScene +
                      " ClientPlayers=" + net.playerCount +
                      " ConnectionState=" + net.clientState);

            sceneWait += 0.5f;
            yield return new WaitForSecondsRealtime(0.5f);
        }

        Debug.LogError("[GameManager] UDP connected, but PurrNet did not register the player or assign the Game scene within " +
                       timeout + " seconds. Disconnecting to avoid a stuck lobby.");
        try { net.StopClient(); } catch (Exception e) { Debug.LogWarning("[GameManager] StopClient failed: " + e.Message); }

        float disconnectWait = 0f;
        while (net.clientState.ToString() != "Disconnected" && disconnectWait < 5f)
        {
            disconnectWait += Time.unscaledDeltaTime;
            yield return null;
        }

        ReportConnectionFailure("The game server is incompatible or failed to register this player. Please try again.");
        SetState(GameState.Menu);
        isBusy = false;
    }

    private static void ReportConnectionFailure(string message)
    {
        SfxManager.Cue(Fx.Leave);
        if (FirebaseLobbyManager.I != null)
            FirebaseLobbyManager.I.ReportConnectionFailure(message);
    }

    public void PlayPractice()
    {
        if (isBusy)
            return;

        StartCoroutine(StartPracticeRoutine(false));
    }

    public void PlayOffline()
    {
        PlayPractice();
    }

    public void PlayCpuPractice() => PlayCpuMatch(false);

    internal void PlayCpuMatch(bool rift, bool teams = false)
    {
        if (!isBusy)
            StartCoroutine(StartPracticeRoutine(true, rift: rift, teams: teams));
    }

    internal void PlayFallbackCpuMatch(bool rift)
    {
        if (!isBusy) StartCoroutine(StartPracticeRoutine(true, rift: rift, matchFallback: true));
    }

    internal bool ExtendedStarLesson { get; private set; }

    internal void PlayStarTutorial(bool rift = false, bool extended = false)
    {
        if (isBusy || !ColiseumMap.Selected) return;
        ExtendedStarLesson = extended;
        StartCoroutine(StartPracticeRoutine(true, tutorial: true, rift: rift));
    }

    internal void ReplayTutorial(bool versusCpu)
    {
        if (!isBusy && IsCpuPractice && IsStarTutorial)
            StartCoroutine(RestartLesson(versusCpu, RiftMatch));
    }

    private IEnumerator RestartLesson(bool versusCpu, bool rift)
    {
        ClearLastResult();
        yield return DisconnectRoutine();
        // Do not start another host until Menu completed its scene and network reset.
        yield return null;
        if (isBusy || State != GameState.Menu) yield break;
        if (versusCpu) PlayCpuMatch(rift);
        else PlayStarTutorial(rift, ExtendedStarLesson);
    }

    private IEnumerator StartPracticeRoutine(bool cpu, bool tutorial = false, bool rift = false, bool teams = false,
        bool matchFallback = false)
    {
        ClearMatchContext();
        if (cpu && matchFallback && !teams && !tutorial)
        {
            int count = BoundaryCpuRules.NameCount;
            int index = UnityEngine.Random.Range(0, previousFallbackName < 0 ? count : count - 1);
            if (previousFallbackName >= 0 && index >= previousFallbackName) index++;
            previousFallbackName = index;
            RememberAllocation(true, false);
            CpuOpponentName = BoundaryCpuRules.DuelName(index);
            FallbackCpuTrophies = Mathf.Clamp(AscentClient.State?.trophies ?? 0, 0, 50000);
        }
        RiftMatch = cpu && rift;
        onlineCapacity = cpu && teams && !tutorial ? 4 : 2;
        ColiseumAdmission.Credential = null;
        AscentClient.Slot = null;
        IsStarTutorial = tutorial;
        waitingForRandomOpponent = false;
        isBusy = true;
        isEndingGame = false;
        isPracticeMode = true;
        IsCpuPractice = cpu;
        LastMatchWasCpu = false;
        LastMatchWasPlayground = false;
        returnToServerSelector = false;
        hasLoadedGameScene = false;
        receivedMatchResult = false;
        currentLobbyCode = "";
        localLobbyRole = "";
        lastMatchResult = MatchResult.None;
        lastEndReason = "";
        StopListeningForMatchResult();
        StopListeningForRematch();
        SetRematchStatus("");
        SetState(GameState.Connecting);

        ResolveNetworkManager();
        ResolveUdpTransport();

        if (net == null)
        {
            Debug.LogError("[GameManager] Cannot start Practice. NetworkManager was not found.");
            RestoreMenuAfterPracticeStartupFailure();
            yield break;
        }

        if (net.isClient || net.isServer)
        {
            try { net.StopClient(); } catch { }
            try { net.StopServer(); } catch { }
            yield return null;
        }

        int practicePort = 7777;
#if UNITY_EDITOR
        // Parallel Test Runner processes must never join another fixture's local match.
        if (int.TryParse(System.Environment.GetEnvironmentVariable("BOUNDARY_TEST_PRACTICE_PORT"), out int testPort) &&
            testPort >= 1024 && testPort <= 65535) practicePort = testPort;
#endif
        if (!SetTransportAddressAndPort("127.0.0.1", practicePort))
        {
            Debug.LogError("[GameManager] Cannot start Practice. Local transport setup failed.");
            RestoreMenuAfterPracticeStartupFailure();
            yield break;
        }

        Debug.Log("[GameManager] Starting local Practice host on 127.0.0.1:" + practicePort);
        ShowMatchLoading();
        bool hostStarted = false;
        try
        {
            net.StartHost();
            hostStarted = true;
        }
        catch (System.Exception exception)
        {
            Debug.LogError("[GameManager] Practice host failed to start. " + exception.Message);
        }
        if (!hostStarted)
        {
            RestoreMenuAfterPracticeStartupFailure(stopHost: true);
            yield break;
        }

        float startWait = 0f;
        while ((!net.isServer || !net.isClient) && startWait < 8f)
        {
            startWait += 0.1f;
            yield return new WaitForSecondsRealtime(0.1f);
        }

        if (!net.isServer || !net.isClient || net.sceneModule == null)
        {
            Debug.LogError("[GameManager] Practice host failed to start.");
            RestoreMenuAfterPracticeStartupFailure(stopHost: true);
            yield break;
        }

        SetState(GameState.Loading);
        AsyncOperation sceneLoad = null;
        try
        {
            sceneLoad = net.sceneModule.LoadSceneAsync(gameSceneName, LoadSceneMode.Single);
        }
        catch (System.Exception exception)
        {
            Debug.LogError("[GameManager] Practice scene failed to load. " + exception.Message);
        }
        if (sceneLoad == null)
        {
            RestoreMenuAfterPracticeStartupFailure(stopHost: true);
            yield break;
        }
        // Keep an independent recovery path even if a sceneLoaded callback or
        // the spawn coroutine fails while the simulation clock is paused.
        yield return sceneLoad;
        double deadline = Time.realtimeSinceStartupAsDouble + 25;
        while (isPracticeMode && SceneManager.GetActiveScene().name == gameSceneName &&
               (State == GameState.Loading || (State == GameState.Playing && !isBusy)))
        {
            var director = BoundaryMatchController.Instance;
            if (director && director.isSpawned && Time.timeScale > 0f && hasLoadedGameScene &&
                roundStartGateRoutine == null && FindFirstObjectByType<GameExitButton>())
                yield break;
            if (Time.realtimeSinceStartupAsDouble >= deadline)
            {
                Debug.LogWarning("[GameManager] Practice arena startup incomplete. Returning to Menu.");
                if (roundStartGateRoutine != null) StopCoroutine(roundStartGateRoutine);
                roundStartGateRoutine = null;
                Time.timeScale = 1f;
                yield return DisconnectRoutine();
                yield break;
            }
            yield return new WaitForSecondsRealtime(.25f);
        }
    }

    private void RestoreMenuAfterPracticeStartupFailure(bool stopHost = false)
    {
        if (stopHost)
        {
            try { net.StopClient(); } catch { }
            try { net.StopServer(); } catch { }
        }
        isPracticeMode = false;
        IsCpuPractice = false;
        IsStarTutorial = false;
        isBusy = false;
        SetState(GameState.Menu);
        PracticeStartFailed?.Invoke();
    }

    public void DisconnectToMenu()
    {
        if (isBusy)
            return;

        StartCoroutine(DisconnectRoutine(NotifyExit()));
    }

    private bool NotifyExit()
    {
        if (!OnlineSeat || State != GameState.Playing || !net.isClient) return false;
        Pulse(MatchPulse.Leave);
        return true;
    }

    public void ExitGameToPlayPanel()
    {
        if (isBusy)
            return;

        // ClearLastResult also discards the in-memory admission credential.
        bool leaving = NotifyExit();
        ClearLastResult();
        returnToServerSelector = Search != null;
        StopListeningForMatchResult();
        StopListeningForRematch();
        if (rematchDeadlineRoutine != null)
        {
            StopCoroutine(rematchDeadlineRoutine);
            rematchDeadlineRoutine = null;
        }
        SetRematchStatus("");
        StartCoroutine(DisconnectRoutine(leaving));
    }

    private Coroutine pendingMenuReturn;
    private VictoryCinematic victoryCinematic;

    private IEnumerator DisconnectRoutine(bool leaving = false)
    {
        if (returningToMenu) yield break;
        ClearPresence();
        StopResumeCheck();
        returningToMenu = true;
        if (roundStartGateRoutine != null)
        {
            StopCoroutine(roundStartGateRoutine);
            roundStartGateRoutine = null;
        }
        HideMatchLoading();
        waitingForRandomOpponent = false;
        if (pendingMenuReturn != null)
        {
            StopCoroutine(pendingMenuReturn);
            pendingMenuReturn = null;
        }
        if (victoryCinematic) victoryCinematic.Cancel();
        isBusy = true;

        bool wasPractice = isPracticeMode;
        if (leaving) yield return new WaitForSecondsRealtime(.12f);

        if (net != null && net.isServer && (wasPractice || net.isHost))
        {
            try { net.StopServer(); } catch { }

            float serverCleanupWait = 0f;
            while (net.serverState.ToString() != "Disconnected" && serverCleanupWait < 5f)
            {
                serverCleanupWait += Time.unscaledDeltaTime;
                yield return null;
            }

            yield return null;
            yield return null;
        }

        if (net != null && (net.isClient || net.clientState == ConnectionState.Connecting))
        {
            try { net.StopClient(); } catch { }
        }

        // isClient/isServer become false before PurrNet finishes reloading
        // Boot. Loading Menu too early lets that later Boot cover it again.
        double cleanupDeadline = Time.realtimeSinceStartupAsDouble + 5;
        while (net && (net.clientState != ConnectionState.Disconnected ||
                       net.serverState != ConnectionState.Disconnected) &&
               Time.realtimeSinceStartupAsDouble < cleanupDeadline)
            yield return null;
        yield return null;
        Time.timeScale = 1f;
        currentLobbyCode = "";
        localLobbyRole = "";
        receivedMatchResult = false;
        hasLoadedGameScene = false;
        isPracticeMode = false;
        IsCpuPractice = false;
        IsStarTutorial = false;
        SceneManager.LoadScene(menuSceneName);
    }

    public void EndGameWin(string reason = "You won!")
    {
        EndConfirmedMatch(true, reason, ResolveLobbyWinner(true));
    }

    public void EndGameLoss(string reason = "You lost!")
    {
        EndGameInternal(MatchResult.Loss, reason);
    }

    public void EndGame(string reason = "Game Over", bool wasLoss = true)
    {
        if (wasLoss)
            EndGameLoss(reason);
        else
            EndGameWin(reason);
    }

    internal void EndConfirmedMatch(bool won, string reason, BoundaryPlayerState winner)
    {
        if (isEndingGame) return;
        // The original result line is unchanged. A new server may append one
        // human-readable fact, so an older receiver can still display the text.
        int split = reason?.IndexOf('\n') ?? -1;
        LastHighlight = split > 0 ? reason.Substring(split + 1).Trim() : "";
        if (split > 0) reason = reason.Substring(0, split);
        if (!winner) winner = ResolveLobbyWinner(won);
        BoundaryPlayerState teammate = null;
        if (winner && winner.Seat != 0 && TeamMatch)
        {
            var fighters = BoundaryPlayerState.Fighters;
            for (int i = 0; i < fighters.Count; i++)
            {
                var other = fighters[i];
                if (!winner.IsAlly(other) || !other.isSpawned || other.gameObject.scene != winner.gameObject.scene) continue;
                teammate = other;
                if (Mathf.Abs(teammate.Seat) < Mathf.Abs(winner.Seat)) (winner, teammate) = (teammate, winner);
                break;
            }
        }
        EndGameInternal(won ? MatchResult.Win : MatchResult.Loss, reason,
            winnerSkin: VictoryCinematic.SkinFor(winner), winner: winner, teammate: teammate);
    }

    private static BoundaryPlayerState ResolveLobbyWinner(bool won)
    {
        Scene scene = SceneManager.GetActiveScene();
        BoundaryPlayerState me = BoundaryPlayerState.LocalHuman(scene);
        if (won || !me) return me;
        if (!BoundaryPlayerState.TryGetMatchPair(scene, out var first, out var second)) return null;
        return first == me ? second : second == me ? first : null;
    }

    internal void EndPlaygroundVoidFall()
    {
        if (IsPlayground && State == GameState.Playing)
            EndGameInternal(MatchResult.Loss, "You fell into the void.", playgroundFall: true);
    }

    private bool UsesServerDomainResult => ColiseumMap.Selected && !IsPlayground;

    private void EndGameInternal(MatchResult result, string reason, bool playgroundFall = false,
        string winnerSkin = null, BoundaryPlayerState winner = null, BoundaryPlayerState teammate = null)
    {
        if (isEndingGame)
            return;

        isEndingGame = true;

        if (!UsesServerDomainResult && !isPracticeMode && FirebaseManager.I != null && !string.IsNullOrEmpty(currentLobbyCode))
            FirebaseManager.I.RecordMatchResult(currentLobbyCode, rematchRound);

        LastMatchWasCpu = IsCpuPractice && FallbackCpuTrophies < 0;
        LastMatchWasPlayground = playgroundFall;
        if (IsPlayground && !playgroundFall)
        {
            lastMatchResult = MatchResult.None;
            lastEndReason = "";
            returnToServerSelector = true;
        }
        else
        {
            lastMatchResult = result;
            lastEndReason = reason;
        }

        SetState(GameState.GameOver);

        Debug.Log("[GameManager] Match ended. Result=" + result + " Reason=" + reason);

        if (!IsServerBuild())
        {
            victoryCinematic = VictoryCinematic.TryBegin(transform, winnerSkin, menuSceneName, winner ? winner.transform : null, teammate);
            if (result == MatchResult.Loss && !playgroundFall) SfxManager.Cue(Fx.Loss, .43f);
            if (!victoryCinematic && result == MatchResult.Win) SfxManager.PlayWin();
            pendingMenuReturn = StartCoroutine(ReturnToMenuAfterDelay(victoryCinematic));
        }
    }

    private IEnumerator ReturnToMenuAfterDelay(VictoryCinematic cinematic)
    {
        if (cinematic)
        {
            while (cinematic && !cinematic.ReadyForResults) yield return null;
            if (cinematic && !cinematic.Played && lastMatchResult == MatchResult.Win)
                SfxManager.PlayWin();
        }
        else
        {
            yield return new WaitForSecondsRealtime(returnToMenuDelay);
        }

        bool wasPractice = isPracticeMode;

        StopListeningForMatchResult();

        if (net != null && net.isServer && (wasPractice || net.isHost))
        {
            Debug.Log("[GameManager] Stopping local match server.");
            net.StopServer();

            float serverCleanupWait = 0f;
            while (net.serverState.ToString() != "Disconnected" && serverCleanupWait < 5f)
            {
                serverCleanupWait += Time.unscaledDeltaTime;
                yield return null;
            }

            yield return null;
            yield return null;
        }

        if (net != null && net.isClient)
        {
            Debug.Log("[GameManager] Match complete. Disconnecting client before returning to Menu.");
            net.StopClient();

            float disconnectWait = 0f;
            while (net.clientState.ToString() != "Disconnected" && disconnectWait < 5f)
            {
                disconnectWait += Time.unscaledDeltaTime;
                yield return null;
            }

            yield return null;
            yield return null;
        }

        currentLobbyCode = "";
        localLobbyRole = "";
        receivedMatchResult = false;
        hasLoadedGameScene = false;
        isBusy = false;
        isPracticeMode = false;
        IsCpuPractice = false;

        pendingMenuReturn = null;
        ColiseumAdmission.Credential = null;
        SceneManager.LoadScene(menuSceneName);
    }

    public bool ConsumeReturnToServerSelector()
    {
        bool shouldReturn = returnToServerSelector;
        returnToServerSelector = false;
        return shouldReturn;
    }

    public async void RequestPlayAgain()
    {
        if (isBusy || State != GameState.Menu || lastMatchResult == MatchResult.None) return;
        if (LastMatchWasPlayground && lastMatchResult != MatchResult.None)
        {
            PlayPractice();
            return;
        }

        if (LastMatchWasCpu && lastMatchResult != MatchResult.None)
        {
            PlayCpuMatch(RiftMatch,TeamMatch);
            return;
        }

        if (Entry != MatchEntry.Legacy)
        {
            if (RepeatOnline == null) { SetRematchStatus("Reopen Play to start a new match."); return; }
            var entry = ResultOwnerChanged ? MatchEntry.Legacy : Entry;
            bool rift = RiftMatch;
            int size = onlineCapacity;
            ClearLastResult();
            RepeatOnline.Invoke(entry, rift, size);
            return;
        }

        if (lastMatchResult == MatchResult.None ||
            string.IsNullOrEmpty(lastLobbyCode) ||
            string.IsNullOrEmpty(lastLobbyRole))
        {
            SetRematchStatus("No finished match is available.");
            return;
        }

        if (rematchConnecting)
            return;

        if (db == null)
            db = FirebaseFirestore.DefaultInstance;

        try
        {
            DocumentReference lobbyRef = db.Collection(FirebaseLobbyManager.LobbyCollection).Document(lastLobbyCode);
            DocumentSnapshot snapshot = await lobbyRef.GetSnapshotAsync();

            if (!snapshot.Exists || !snapshot.ContainsField("matchEnded") ||
                !snapshot.GetValue<bool>("matchEnded"))
            {
                SetRematchStatus("This match is no longer waiting for a rematch.");
                return;
            }

            if (!IsInsideRematchWindow(snapshot))
            {
                SetRematchStatus("The 1 minute rematch window has expired.");
                return;
            }

            rematchRound = snapshot.ContainsField("rematchRound")
                ? snapshot.GetValue<int>("rematchRound")
                : 0;

            DateTime endedAtUtc = snapshot.GetValue<Timestamp>("endedAt").ToDateTime();

            string readyField = lastLobbyRole == "host"
                ? "hostRematchReady"
                : "joinerRematchReady";

            await lobbyRef.UpdateAsync(new Dictionary<string, object>
            {
                { readyField, true }
            });

            SetRematchStatus("Waiting for the other player... (1 minute limit)");
            StartListeningForRematch(lobbyRef);

            if (rematchDeadlineRoutine != null)
                StopCoroutine(rematchDeadlineRoutine);
            rematchDeadlineRoutine = StartCoroutine(ExpireRematchAt(endedAtUtc.AddMinutes(1)));
        }
        catch (Exception e)
        {
            Debug.LogError("[GameManager] Play Again request failed: " + e);
            SetRematchStatus("Could not request a rematch. Try again.");
        }
    }

    private void StartListeningForRematch(DocumentReference lobbyRef)
    {
        StopListeningForRematch();

        rematchListener = lobbyRef.Listen(snapshot =>
        {
            if (!snapshot.Exists || rematchConnecting)
                return;

            bool matchEnded = snapshot.ContainsField("matchEnded") &&
                              snapshot.GetValue<bool>("matchEnded");
            int round = snapshot.ContainsField("rematchRound")
                ? snapshot.GetValue<int>("rematchRound")
                : 0;

            if (!matchEnded && round > rematchRound)
            {
                BeginRematch(snapshot, round);
                return;
            }

            if (!matchEnded)
                return;

            if (!IsInsideRematchWindow(snapshot))
            {
                StopListeningForRematch();
                SetRematchStatus("The 1 minute rematch window has expired.");
                return;
            }

            bool hostReady = snapshot.ContainsField("hostRematchReady") &&
                             snapshot.GetValue<bool>("hostRematchReady");
            bool joinerReady = snapshot.ContainsField("joinerRematchReady") &&
                               snapshot.GetValue<bool>("joinerRematchReady");

            if (hostReady && joinerReady && lastLobbyRole == "host" && !rematchResetInProgress)
                _ = ResetLobbyForRematch(lobbyRef, round);
        });
    }

    private async Task ResetLobbyForRematch(DocumentReference lobbyRef, int round)
    {
        rematchResetInProgress = true;

        try
        {
            await lobbyRef.UpdateAsync(new Dictionary<string, object>
            {
                { "matchEnded", false },
                { "loserRole", "" },
                { "endReason", "" },
                { "hostRematchReady", false },
                { "joinerRematchReady", false },
                { "rematchRound", round + 1 },
                { "status", "full" }
            });
        }
        catch (Exception e)
        {
            rematchResetInProgress = false;
            Debug.LogError("[GameManager] Failed to reset lobby for rematch: " + e);
            SetRematchStatus("Could not start the rematch. Try again.");
        }
    }

    private void BeginRematch(DocumentSnapshot snapshot, int round)
    {
        if (!snapshot.ContainsField("serverHost") || !snapshot.ContainsField("serverPort"))
        {
            SetRematchStatus("The game server is unavailable.");
            return;
        }

        string serverHost = snapshot.GetValue<string>("serverHost");
        int serverPort = snapshot.GetValue<int>("serverPort");

        if (string.IsNullOrEmpty(serverHost) || serverPort <= 0)
        {
            SetRematchStatus("The game server is unavailable.");
            return;
        }

        rematchConnecting = true;
        rematchRound = round;
        StopListeningForRematch();
        if (rematchDeadlineRoutine != null)
        {
            StopCoroutine(rematchDeadlineRoutine);
            rematchDeadlineRoutine = null;
        }
        SetRematchStatus("Both players are ready. Starting rematch...");
        StartCoroutine(ConnectRematchAfterServerReset(serverHost, serverPort));
    }

    private IEnumerator ConnectRematchAfterServerReset(string serverHost, int serverPort)
    {
        yield return new WaitForSecondsRealtime(1.25f);

        string lobbyCode = lastLobbyCode;
        string lobbyRole = lastLobbyRole;
        ClearLastResult();
        SetLobbyInfo(lobbyCode, lobbyRole);
        ConnectClientToServer(serverHost, serverPort);
    }

    private bool IsInsideRematchWindow(DocumentSnapshot snapshot)
    {
        if (!snapshot.ContainsField("endedAt"))
            return false;

        DateTime endedAtUtc = snapshot.GetValue<Timestamp>("endedAt").ToDateTime();
        return DateTime.UtcNow <= endedAtUtc.AddMinutes(1);
    }

    private void StopListeningForRematch()
    {
        if (rematchListener == null)
            return;

        rematchListener.Stop();
        rematchListener = null;
    }

    private IEnumerator ExpireRematchAt(DateTime deadlineUtc)
    {
        while (DateTime.UtcNow < deadlineUtc && !rematchConnecting)
            yield return new WaitForSecondsRealtime(0.25f);

        rematchDeadlineRoutine = null;

        if (rematchConnecting)
            yield break;

        StopListeningForRematch();
        SetRematchStatus("The 1 minute rematch window has expired.");
    }

    private void SetRematchStatus(string message)
    {
        RematchStatus = message;
        RematchStatusChanged?.Invoke(message);
        if (!string.IsNullOrEmpty(message))
            Debug.Log("[GameManager] Rematch: " + message);
    }

    public void ClearLastResult()
    {
        ClearMatchContext();
        AscentClient.Slot = null;
        ColiseumAdmission.Credential = null;
        SetRematchStatus("");
        LastMatchWasCpu = false;
        LastMatchWasPlayground = false;
        lastMatchResult = MatchResult.None;
        lastEndReason = "";
        isEndingGame = false;
        receivedMatchResult = false;
        rematchResetInProgress = false;
        rematchConnecting = false;
    }

    private bool IsNetworkRunning()
    {
        ResolveNetworkManager();

        if (net == null)
            return false;

        bool notDisconnected = net.clientState.ToString() != "Disconnected";
        return net.isClient || net.isServer || notDisconnected;
    }

    private void SetState(GameState newState)
    {
        if (newState == GameState.Menu)
        {
            IsStarTutorial = false;
            waitingForRandomOpponent = false;
        }
        if (State != newState && !IsStarTutorial)
        {
            if (newState == GameState.Playing) LocalMatchesStarted++;
            if (newState == GameState.GameOver && State == GameState.Playing) LocalMatchesCompleted++;
        }
        if (newState == GameState.Loading && loadingScreen) loadingScreen.Advance(1);
        if (newState == GameState.Menu || newState == GameState.Boot || newState == GameState.GameOver)
            HideMatchLoading();
        State = newState;
        Debug.Log("[GameManager] State => " + newState);
    }

    private static bool IsServerBuild()
    {
        return Application.isBatchMode ||
               SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;
    }
}
