using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using Firebase;
using Firebase.Auth;
using Firebase.Firestore;
using UnityEngine.Networking;

public class FirebaseManager : MonoBehaviour
{
    public static FirebaseManager I { get; private set; }

    public FirebaseFirestore Db { get; private set; }
    public FirebaseAuth Auth { get; private set; }
    public FirebaseUser CurrentUser => initialAuthRead?.Status == TaskStatus.RanToCompletion
        ? Auth.CurrentUser : null;
    public bool IsReady => CurrentUser != null && Db != null;

    private Task initialAuthRead;
#if !UNITY_IOS || UNITY_EDITOR
    private Task<FirebaseUser> signInTask;
#endif
    private const string RecordResultUrl =
        "https://us-central1-entropy-7c113.cloudfunctions.net/recordMatchResult";
    private const string VerifyPurchaseUrl =
        "https://us-central1-entropy-7c113.cloudfunctions.net/verifyAppleSkinPurchase";
    private const string DeleteAccountUrl =
        "https://us-central1-entropy-7c113.cloudfunctions.net/deletePlayerAccount";
    private const string SelectedSkinPreferenceKey = "entropy.selectedSkin";
    private const string PendingSkinSyncPreferenceKey = "entropy.selectedSkin.pendingSync";

    public string SelectedSkin { get; private set; } = "beard";
    private readonly HashSet<string> ownedSkins = new();
    // A skin can be both earned and Apple-owned. Only server-verified Apple
    // records can confirm StoreKit delivery, never general Locker ownership.
    private readonly HashSet<string> appleSkins = new();
    private readonly HashSet<string> gameSkins = new();
    internal bool HasAppleSkin(string id) => HasCurrentSkinInventory && appleSkins.Contains(id);
    internal bool HasGameSkin(string id) => HasCurrentSkinInventory && gameSkins.Contains(id);
    private string skinInventoryOwner;
    internal bool HasCurrentSkinInventory => skinInventoryOwner != null && skinInventoryOwner == CurrentUser?.UserId;
    private int skinSelectionRevision;
    public bool OwnsSunDucker => IsOwnedSkin("sun_ducker");
    public bool OwnsTurtle => IsOwnedSkin("turtle");
    public bool OwnsStripes => IsOwnedSkin("stripes");
    public event Action SkinDataChanged;
#if UNITY_EDITOR
    private readonly HashSet<string> editorPreviews = new();
    private bool editorSkinSelectionActive;
#endif
    private bool hasPendingSkinSync;

    [Serializable]
    private class MatchResultRequest
    {
        public string lobbyCode;
        public int round;
    }

    private void Awake()
    {
        if (I != null && I != this)
        {
            Destroy(gameObject);
            return;
        }

        I = this;
        DontDestroyOnLoad(gameObject);

        SelectedSkin = NormalizeSkinId(PlayerPrefs.GetString(
            SelectedSkinPreferenceKey, "beard"));
        hasPendingSkinSync = PlayerPrefs.GetInt(PendingSkinSyncPreferenceKey, 0) == 1;
    }

    private async void Start()
    {
        if (IsServerBuild())
        {
            Debug.Log("[FirebaseManager] Server build detected. Skipping Firebase initialization.");
            return;
        }

        DependencyStatus status = await FirebaseApp.CheckAndFixDependenciesAsync();

        if (status != DependencyStatus.Available)
        {
            Debug.LogError("[FirebaseManager] Firebase dependencies not available: " + status);
            return;
        }

        Db = FirebaseFirestore.DefaultInstance;
        Auth = FirebaseAuth.DefaultInstance;

        try
        {
            Db.Settings.PersistenceEnabled = false;
            Debug.Log("[FirebaseManager] Firebase ready. Firestore persistence disabled.");
        }
        catch (System.InvalidOperationException)
        {
            Debug.LogWarning("[FirebaseManager] Firestore settings were already locked. Continuing.");
        }

#if UNITY_IOS && !UNITY_EDITOR
        initialAuthRead = Task.Run(() => { _ = Auth.CurrentUser; });
        await initialAuthRead;
        Application.deepLinkActivated += EntropyGoogleURL;
        OpenAccount(false);
#else
        try
        {
            FirebaseUser user = await EnsureSignedInAsync();
            await EnsurePlayerProfileAsync(user);
            await RefreshSkinDataAsync();
            Debug.Log("[FirebaseManager] Player account ready. Guest=" + user.IsAnonymous);
        }
        catch (Exception e)
        {
            Debug.LogError("[FirebaseManager] Could not initialize player account: " + e);
        }
#endif
    }

#if UNITY_IOS && !UNITY_EDITOR
    private delegate void AccountCallback(int result);
    private delegate void NameCallback(int index, IntPtr name);
    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern IntPtr UnityGetGLViewController();
    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern void EntropyAccount(IntPtr parent, int settings, AccountCallback callback);
    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern void EntropyGoogleURL(string url);
    [System.Runtime.InteropServices.DllImport("__Internal")]
    internal static extern void EntropyPrepareRoster(string lobby, string seat);
    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern void EntropyRoster(IntPtr parent, string lobby, string seat, NameCallback publish);

    internal static void ShowMatchNames(bool playing, string lobby, string seat)
    {
        Array.Clear(matchNames, 0, matchNames.Length);
        EntropyRoster(UnityGetGLViewController(), playing ? lobby ?? "" : "", playing ? seat ?? "" : "", ReceiveName);
    }

    [AOT.MonoPInvokeCallback(typeof(NameCallback))]
    private static void ReceiveName(int index, IntPtr name)
    {
        // The account service accepts only ASCII letters, digits and underscores.
        string value = System.Runtime.InteropServices.Marshal.PtrToStringAnsi(name);
        if (index == -1) localName = value;
        else if ((uint)index < matchNames.Length) matchNames[index] = value;
    }

    private string previousUid;
    internal void OpenAccount(bool settings)
    {
        previousUid = CurrentUser?.UserId;
        EntropyAccount(UnityGetGLViewController(), settings ? 1 : 0, AccountFinished);
    }

    [AOT.MonoPInvokeCallback(typeof(AccountCallback))]
    private static void AccountFinished(int result)
    {
        if (I != null) I.FinishAccountAsync();
    }

    private async void FinishAccountAsync()
    {
        FirebaseUser user = CurrentUser;
        if (user == null) { OpenAccount(false); return; }
        if (previousUid != user.UserId)
        {
            skinInventoryOwner = null;
            ownedSkins.Clear();
            appleSkins.Clear();
            gameSkins.Clear();
            SaveSelectedSkinLocally("beard", false, true);
        }
        try
        {
            await EnsurePlayerProfileAsync(user);
            await RefreshSkinDataAsync();
        }
        catch (Exception)
        {
            Debug.LogWarning("[Account] Profile unavailable. Retry when connected.");
            OpenAccount(true);
            return;
        }
        if (CurrentUser?.UserId != user.UserId) return;
        // Linking a guest can keep the same UID but change its purchase eligibility.
        if (previousUid == user.UserId) _ = AscentClient.Send();
        if (GameManager.I.State == GameManager.GameState.Boot)
            GameManager.I.EnterAccountMenu();
        else if (previousUid != user.UserId)
            UnityEngine.SceneManagement.SceneManager.LoadScene(GameManager.I.menuSceneName);
    }

    private void OnDestroy()
    {
        if (I == this) Application.deepLinkActivated -= EntropyGoogleURL;
    }
#endif

    private static string localName = "";
    private static readonly string[] matchNames = new string[4];

    internal static string FighterName(BoundaryPlayerState fighter)
    {
        // CPU input authority is server-local. The remote client identifies
        // the reserved rival by the signed orange seat and allocation metadata.
        if (GameManager.I && GameManager.I.CpuOpponentName != null && (fighter.IsCpu || fighter.Seat == -1))
            return GameManager.I.CpuOpponentName;
        if (fighter.IsCpu) return GameManager.I && GameManager.I.Entry == GameManager.MatchEntry.Public ? "Guest" : "CPU";
        if (fighter.isOwner) return string.IsNullOrEmpty(localName) ? "You" : localName;
        int index = RosterIndex(fighter.Seat);
        if (index >= 0) return string.IsNullOrEmpty(matchNames[index]) ? "Guest" : matchNames[index];
        // Legacy duels have no signed seat. The service omits the caller.
        if (GameManager.I && !GameManager.I.TeamMatch)
            return !string.IsNullOrEmpty(matchNames[0]) ? matchNames[0] :
                !string.IsNullOrEmpty(matchNames[1]) ? matchNames[1] : "Guest";
        return "Guest";
    }

    private static int RosterIndex(int seat) => seat switch
    {
        1 => 0, -1 => 1, 2 => 2, -2 => 3, _ => -1
    };

    public async Task<FirebaseUser> EnsureSignedInAsync()
    {
        if (IsServerBuild())
            return null;

        if (Auth == null)
            Auth = FirebaseAuth.DefaultInstance;

        // The first SDK lookup can synchronously wait for credential restoration. Create
        // Auth on the Unity thread, but share that initial wait without stalling rendering.
        if (initialAuthRead == null || initialAuthRead.IsFaulted || initialAuthRead.IsCanceled)
        {
            FirebaseAuth auth = Auth;
            initialAuthRead = Task.Run(() => { _ = auth.CurrentUser; });
        }
        await initialAuthRead;
        FirebaseUser user = CurrentUser;
        if (user != null) return user;

#if UNITY_IOS && !UNITY_EDITOR
        // Only Continue as guest may create a new anonymous identity.
        return null;
#else
        if (signInTask == null || signInTask.IsFaulted || signInTask.IsCanceled)
            signInTask = SignInGuestAsync();

        return await signInTask;
#endif
    }

    private async Task<FirebaseUser> SignInGuestAsync()
    {
        AuthResult result = await Auth.SignInAnonymouslyAsync();
        if (result == null || result.User == null)
            throw new InvalidOperationException("Firebase anonymous sign-in returned no user.");
        return result.User;
    }

    public async Task<string> GetIdTokenAsync()
    {
        FirebaseUser user = await EnsureSignedInAsync();
        return user == null ? "" : await user.TokenAsync(false);
    }

    private async Task EnsurePlayerProfileAsync(FirebaseUser user)
    {
        if (user == null || Db == null)
            return;

        DocumentReference profile = Db.Collection("players").Document(user.UserId);
        DocumentSnapshot snapshot = await profile.GetSnapshotAsync();

        if (!snapshot.Exists)
        {
            await profile.SetAsync(new Dictionary<string, object>
            {
                { "uid", user.UserId },
                { "accountType", user.IsAnonymous ? "guest" : "registered" },
                { "wins", 0 },
                { "losses", 0 },
                { "matchesPlayed", 0 },
                { "selectedSkin", "beard" },
                { "createdAt", FieldValue.ServerTimestamp },
                { "lastSeenAt", FieldValue.ServerTimestamp }
            });

            await profile.Collection("skins").Document("beard").SetAsync(
                new Dictionary<string, object>
                {
                    { "owned", true },
                    { "acquisitionType", "default" },
                    { "acquiredAt", FieldValue.ServerTimestamp }
                });
        }
        else
        {
            Dictionary<string, object> updates = new Dictionary<string, object>
            {
                { "lastSeenAt", FieldValue.ServerTimestamp },
                { "accountType", user.IsAnonymous ? "guest" : "registered" }
            };

            if (!snapshot.ContainsField("uid"))
                updates["uid"] = user.UserId;
            if (!snapshot.ContainsField("selectedSkin"))
                updates["selectedSkin"] = "beard";
            if (!snapshot.ContainsField("createdAt"))
                updates["createdAt"] = FieldValue.ServerTimestamp;

            await profile.UpdateAsync(updates);

            DocumentReference defaultSkin = profile.Collection("skins").Document("beard");
            DocumentSnapshot skinSnapshot = await defaultSkin.GetSnapshotAsync();
            if (!skinSnapshot.Exists)
            {
                await defaultSkin.SetAsync(new Dictionary<string, object>
                {
                    { "owned", true },
                    { "acquisitionType", "default" },
                    { "acquiredAt", FieldValue.ServerTimestamp }
                });
            }
        }
    }

    // A profile read or write may finish after another equip or an account switch.
    private static bool CurrentSkinRequest(string owner, string active, int request, int latest) =>
        !string.IsNullOrEmpty(owner) && owner == active && request == latest;

    public async Task RefreshSkinDataAsync()
    {
        int revision = skinSelectionRevision;
        FirebaseUser user = await EnsureSignedInAsync();
        if (user == null || Db == null) return;

        DocumentReference profile = Db.Collection("players").Document(user.UserId);
        DocumentSnapshot profileSnapshot = await profile.GetSnapshotAsync();
        string remoteSelected = profileSnapshot.Exists && profileSnapshot.ContainsField("selectedSkin")
            ? profileSnapshot.GetValue<string>("selectedSkin") : "beard";
        remoteSelected = NormalizeSkinId(remoteSelected);

        // Read the owner's collection once rather than serializing one request per card.
        QuerySnapshot inventory = await profile.Collection("skins").GetSnapshotAsync();
        if (!CurrentSkinRequest(user.UserId, CurrentUser?.UserId, revision, skinSelectionRevision)) return;
        skinInventoryOwner = inventory.Metadata.IsFromCache ? null : user.UserId;
        ownedSkins.Clear();
        appleSkins.Clear();
        gameSkins.Clear();
        foreach (DocumentSnapshot item in inventory.Documents)
            if (item.ContainsField("owned") && item.GetValue<bool>("owned") &&
                SkinAssetCatalog.Normalize(item.Id) == item.Id)
            {
                ownedSkins.Add(item.Id);
                if (item.ContainsField("ascentOwned") && item.GetValue<bool>("ascentOwned"))
                    gameSkins.Add(item.Id);
                if (item.ContainsField("acquisitionType") && item.ContainsField("productId") &&
                    item.ContainsField("transactionId") && IsAppleSkinRecord(item.Id,
                        item.GetValue<string>("acquisitionType"), item.GetValue<string>("productId"),
                        item.GetValue<string>("transactionId")))
                    appleSkins.Add(item.Id);
            }
        string selected = hasPendingSkinSync ? SelectedSkin : remoteSelected;
#if UNITY_EDITOR
        if (editorSkinSelectionActive && editorPreviews.Contains(SelectedSkin))
        {
            SkinDataChanged?.Invoke();
            return;
        }
#endif
        if (!IsOwnedSkin(selected))
        {
            selected = "beard";
            hasPendingSkinSync = false;
        }

        if (hasPendingSkinSync)
        {
            try
            {
                await profile.UpdateAsync(new Dictionary<string, object>
                    { { "selectedSkin", selected } });
                if (!CurrentSkinRequest(user.UserId, CurrentUser?.UserId, revision, skinSelectionRevision)) return;
                hasPendingSkinSync = false;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[FirebaseManager] Equipped skin is active locally but still " +
                                 "waiting to sync: " + e.Message);
            }
        }

        if (CurrentSkinRequest(user.UserId, CurrentUser?.UserId, revision, skinSelectionRevision))
            SaveSelectedSkinLocally(selected, hasPendingSkinSync, true);
    }

#if UNITY_EDITOR
    public void PreviewSunDuckerInEditor() => PreviewSkinInEditor("sun_ducker");
    public void PreviewTurtleInEditor() => PreviewSkinInEditor("turtle");
    public void PreviewStripesInEditor() => PreviewSkinInEditor("stripes");

    internal void PreviewSkinInEditor(string skinId)
    {
        if (NormalizeSkinId(skinId) != skinId || skinId == "beard") return;
        editorPreviews.Add(skinId);
        editorSkinSelectionActive = true;
        SelectedSkin = skinId;
        SkinDataChanged?.Invoke();
    }
#endif

    public async Task<bool> EquipSkinAsync(string skinId)
    {
        skinId = NormalizeSkinId(skinId);
#if UNITY_EDITOR
        if (editorPreviews.Contains(skinId))
        {
            PreviewSkinInEditor(skinId);
            return true;
        }
#endif
        if (!IsOwnedSkin(skinId)) return false;

        string account = CurrentUser?.UserId;
        int revision = ++skinSelectionRevision;
        SaveSelectedSkinLocally(skinId, true, true);

        try
        {
            FirebaseUser user = await EnsureSignedInAsync();
            if (user == null || Db == null)
            {
                Debug.LogWarning("[FirebaseManager] Skin equipped locally; cloud sync will retry later.");
                return account == CurrentUser?.UserId && revision == skinSelectionRevision;
            }

            if (!CurrentSkinRequest(account, user.UserId, revision, skinSelectionRevision) ||
                account != CurrentUser?.UserId) return false;
            await Db.Collection("players").Document(account).UpdateAsync(
                new Dictionary<string, object> { { "selectedSkin", skinId } });
            if (!CurrentSkinRequest(account, CurrentUser?.UserId, revision, skinSelectionRevision)) return false;
            SaveSelectedSkinLocally(skinId, false, false);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[FirebaseManager] Skin equipped locally; cloud sync will retry later: " +
                             e.Message);
        }

        return account == CurrentUser?.UserId && revision == skinSelectionRevision;
    }

    private static bool IsAppleSkinRecord(string skin, string source, string product, string transaction) =>
        source == "apple_iap" && !string.IsNullOrWhiteSpace(transaction) &&
        !string.IsNullOrEmpty(skin) && SkinAssetCatalog.SkinForProduct(product) == skin;

    [Serializable]
    private sealed class SkinVerification
    {
        public string skinId = "";
        public bool owned = false, revoked = false;
    }

    private static bool ConfirmedAppleSkin(string productId, string json)
    {
        string skin = SkinAssetCatalog.SkinForProduct(productId);
        if (skin == null || string.IsNullOrWhiteSpace(json)) return false;
        SkinVerification result;
        try { result = JsonUtility.FromJson<SkinVerification>(json); }
        catch (ArgumentException) { return false; }
        return result != null && result.owned && !result.revoked && result.skinId == skin;
    }

    public async Task<bool> VerifyAppleSkinPurchaseAsync(string receipt, string productId, string appleJws = null)
    {
        string skin = SkinAssetCatalog.SkinForProduct(productId);
        if (skin == null || (string.IsNullOrWhiteSpace(receipt) && string.IsNullOrWhiteSpace(appleJws))) return false;
        string account = CurrentUser?.UserId;
        if (string.IsNullOrEmpty(account)) return false;
        string token = await GetIdTokenAsync();
        if (account != CurrentUser?.UserId) return false;
        string escaped = (receipt ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"")
            .Replace("\n", "\\n").Replace("\r", "\\r");
        string escapedJws = (appleJws ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"")
            .Replace("\n", "\\n").Replace("\r", "\\r");
        string escapedProductId = productId.Replace("\\", "\\\\").Replace("\"", "\\\"");
        bool confirmed;
        using (UnityWebRequest request = new UnityWebRequest(
                   VerifyPurchaseUrl, UnityWebRequest.kHttpVerbPOST))
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(
                "{\"receipt\":\"" + escaped + "\",\"jws\":\"" + escapedJws +
                "\",\"productId\":\"" + escapedProductId + "\"}"));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", "Bearer " + token);
            request.timeout = 45;
            UnityWebRequestAsyncOperation operation = request.SendWebRequest();
            while (!operation.isDone) await Task.Yield();
            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError("[FirebaseManager] Purchase verification failed: " +
                               request.responseCode + " " + request.downloadHandler.text);
                return false;
            }
            confirmed = ConfirmedAppleSkin(productId, request.downloadHandler.text);
        }
        if (account != CurrentUser?.UserId) return false;
        // Refresh even on revocation. An independent Road or Shard unlock can survive.
        await RefreshSkinDataAsync();
        return confirmed && account == CurrentUser?.UserId && HasAppleSkin(skin);
    }

    public async Task DeletePlayerAccountAsync()
    {
        string token = await GetIdTokenAsync();
        using (UnityWebRequest request = new UnityWebRequest(
                   DeleteAccountUrl, UnityWebRequest.kHttpVerbPOST))
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes("{}"));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", "Bearer " + token);
            request.timeout = 60;
            UnityWebRequestAsyncOperation operation = request.SendWebRequest();
            while (!operation.isDone) await Task.Yield();
            if (request.result != UnityWebRequest.Result.Success)
                throw new InvalidOperationException("Account deletion failed: " +
                    request.responseCode + " " + request.downloadHandler.text);
        }

        skinInventoryOwner = null;
        ownedSkins.Clear();
        appleSkins.Clear();
        gameSkins.Clear();
#if UNITY_EDITOR
        editorPreviews.Clear();
        editorSkinSelectionActive = false;
#endif
        SaveSelectedSkinLocally("beard", false, true);
        Auth?.SignOut();
#if !UNITY_IOS || UNITY_EDITOR
        signInTask = null;
        FirebaseUser replacement = await EnsureSignedInAsync();
        await EnsurePlayerProfileAsync(replacement);
        await RefreshSkinDataAsync();
#else
        OpenAccount(false);
#endif
    }

    private static string NormalizeSkinId(string skinId) => SkinAssetCatalog.Normalize(skinId);

    internal bool IsOwnedSkin(string skinId)
    {
#if UNITY_EDITOR
        if (editorPreviews.Contains(skinId)) return true;
#endif
        return skinId == "beard" || ownedSkins.Contains(skinId);
    }

    private void SaveSelectedSkinLocally(string skinId, bool pendingSync, bool notify)
    {
        SelectedSkin = NormalizeSkinId(skinId);
        hasPendingSkinSync = pendingSync;
        PlayerPrefs.SetString(SelectedSkinPreferenceKey, SelectedSkin);
        PlayerPrefs.SetInt(PendingSkinSyncPreferenceKey, pendingSync ? 1 : 0);
        PlayerPrefs.Save();
        if (notify)
            SkinDataChanged?.Invoke();
    }

    public async void RecordMatchResult(string lobbyCode, int round)
    {
        if (string.IsNullOrWhiteSpace(lobbyCode) || IsServerBuild())
            return;

        try
        {
            string idToken = await GetIdTokenAsync();
            string json = JsonUtility.ToJson(new MatchResultRequest
            {
                lobbyCode = lobbyCode,
                round = Mathf.Max(0, round)
            });

            using (UnityWebRequest request = new UnityWebRequest(
                       RecordResultUrl, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("Authorization", "Bearer " + idToken);
                request.timeout = 30;

                UnityWebRequestAsyncOperation operation = request.SendWebRequest();
                while (!operation.isDone)
                    await Task.Yield();

                if (request.result != UnityWebRequest.Result.Success)
                    Debug.LogError("[FirebaseManager] Result recording failed: " +
                                   request.responseCode + " " + request.downloadHandler.text);
                else
                    Debug.Log("[FirebaseManager] Match result recorded for account.");
            }
        }
        catch (Exception e)
        {
            Debug.LogError("[FirebaseManager] Could not record match result: " + e);
        }
    }

    private static bool IsServerBuild()
    {
#if DEVELOPMENT_BUILD && UNITY_STANDALONE && !BOUNDARY_LEGACY_STADIUM
        if (MetroLoopbackSmoke.Rendered) return true;
#endif
        return Application.isBatchMode ||
               SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;
    }
}
