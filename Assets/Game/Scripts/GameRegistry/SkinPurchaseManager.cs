using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Purchasing;
using Unity.Services.Core;

public sealed class SkinPurchaseManager : MonoBehaviour
{
    public const string SunDuckerProductId = "com.alvin.entropy.skin.sunducker";
    public const string TurtleProductId = "com.alvin.entropy.skin.turtle";
    public const string StripesProductId = "com.alvin.entropy.skin.stripes";
    public static SkinPurchaseManager I { get; private set; }
    public event Action Changed;
    private readonly Dictionary<string, string> localizedPrices = new();
    public string SunDuckerDisplayPrice => PriceForProduct(SunDuckerProductId);
    public string TurtleDisplayPrice => PriceForProduct(TurtleProductId);
    public string StripesDisplayPrice => PriceForProduct(StripesProductId);

    internal string PriceForProduct(string product)
    {
        if (product != null && localizedPrices.TryGetValue(product, out var price)) return price;
        foreach (var skin in SkinAssetCatalog.Skins)
            if (skin.product == product) return skin.fallback;
        return null;
    }

    // Only show a checkout button for a live, localized App Store offer.
    internal string AvailablePrice(string id)
    {
        if (id == null || !localizedPrices.TryGetValue(id, out string price)) return null;
        var product = controller?.GetProductById(id);
        return product != null && product.availableToPurchase ? price : null;
    }

    public string DisplayPrice => SunDuckerDisplayPrice;
    public bool StoreReady => controller != null &&
                              controller.GetProductById(SunDuckerProductId) != null &&
                              controller.GetProductById(TurtleProductId) != null;
    private bool purchasing;
    public bool PurchaseBusy => purchasing || requestedRecovery;
    private string recoveryAccount;
    private string recoveryMessage;
    private float recoveryUntil;
    internal string RestoreMessage => recoveryAccount == AscentClient.Uid &&
        (requestedRecovery || Time.unscaledTime < recoveryUntil) ? recoveryMessage : null;
    public string StatusMessage { get; private set; } = "";

    private StoreController controller;
    private bool connecting, fetchingProducts, ordersRequested;
    private readonly Dictionary<string, PendingOrder> pendingSkinOrders = new Dictionary<string, PendingOrder>();
    private readonly HashSet<string> verifyingProducts = new HashSet<string>();
    // A transaction status belongs to one storefront item. Keeping this with
    // the product prevents a Turtle purchase from changing the Sun Ducker card.
    private string statusProductId;

    public string StatusForProduct(string productId)
    {
        return statusProductId == productId ? StatusMessage : "";
    }

    private void SetStatus(string message, string productId = null)
    {
        StatusMessage = message;
        statusProductId = productId;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Create()
    {
        if (I != null) return;
        DontDestroyOnLoad(new GameObject("SkinPurchaseManager").AddComponent<SkinPurchaseManager>());
    }

    private void Awake()
    {
        if (I != null && I != this) { Destroy(gameObject); return; }
        I = this;
        if (
#if DEVELOPMENT_BUILD && UNITY_STANDALONE && !BOUNDARY_LEGACY_STADIUM
            MetroLoopbackSmoke.Rendered ||
#endif
            Application.isBatchMode ||
            SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            Destroy(gameObject);
            return;
        }

        RefreshPrices();
    }

    internal async void RefreshPrices()
    {
        if (connecting || fetchingProducts || PurchaseBusy) return;
        connecting = true;
        try
        {
            if (controller == null)
            {
                await UnityServices.InitializeAsync();
                if (!this) return;
                AttachStore();
            }
            if (controller.GetConnectionState() != UnityEngine.Purchasing.ConnectionState.Connected)
                await controller.Connect();
            if (this)
            {
                fetchingProducts = true;
                FetchSkinProducts();
            }
        }
        catch (Exception e)
        {
            fetchingProducts = false;
            SetStatus("APP STORE INITIALIZATION FAILED — TRY AGAIN");
            Debug.LogWarning("[SkinShop] Store initialization failed: " + e.Message);
            Changed?.Invoke();
        }
        finally { connecting = false; }
    }

    private void AttachStore()
    {
        controller = UnityIAPServices.StoreController();
        // Process fetched pending orders here as well as new callbacks, so
        // Restore Purchases can retry verification in the same session.
        controller.ProcessPendingOrdersOnPurchasesFetched(false);
        controller.OnStoreDisconnected += OnStoreDisconnected;
        controller.OnProductsFetched += OnProductsFetched;
        controller.OnProductsFetchFailed += OnProductsFetchFailed;
        controller.OnPurchasesFetched += OnPurchasesFetched;
        controller.OnPurchasesFetchFailed += OnPurchasesFetchFailed;
        controller.OnPurchasePending += OnPurchasePending;
        controller.OnPurchaseFailed += OnPurchaseFailed;
        controller.OnPurchaseDeferred += OnPurchaseDeferred;
    }

    private void OnDestroy()
    {
        if (controller == null) return;
        controller.OnStoreDisconnected -= OnStoreDisconnected;
        controller.OnProductsFetched -= OnProductsFetched;
        controller.OnProductsFetchFailed -= OnProductsFetchFailed;
        controller.OnPurchasesFetched -= OnPurchasesFetched;
        controller.OnPurchasesFetchFailed -= OnPurchasesFetchFailed;
        controller.OnPurchasePending -= OnPurchasePending;
        controller.OnPurchaseFailed -= OnPurchaseFailed;
        controller.OnPurchaseDeferred -= OnPurchaseDeferred;
    }

    public void PurchaseSunDucker()
    {
        PurchaseSkin(SunDuckerProductId);
    }

    public void PurchaseTurtle()
    {
        PurchaseSkin(TurtleProductId);
    }

    public void PurchaseStripes()
    {
        PurchaseSkin(StripesProductId);
    }

    public static bool IsSupportedProduct(string productId) =>
        SkinAssetCatalog.SkinForProduct(productId) != null || AscentClient.Pack(productId);

    private void FetchSkinProducts()
    {
        var catalog = new CatalogProvider();
        foreach (var skin in SkinAssetCatalog.Skins)
            if (skin.product != null) catalog.AddProduct(skin.product, ProductType.NonConsumable);
#if UNITY_IOS && !UNITY_EDITOR
        foreach (string pack in AscentClient.Packs) catalog.AddProduct(pack, ProductType.Consumable);
#endif
        catalog.FetchProducts(products => controller.FetchProducts(products));
    }

    internal string CheapestTopUp(int gap,string[] offers)
    {
        if (gap<=0 || controller==null) return "";
        var costs=new decimal[AscentClient.Packs.Length];
        for(int i=0;i<costs.Length;i++)
        {
            string id=AscentClient.Packs[i];
            if(Array.IndexOf(offers,id)<0) continue;
            var product=controller.GetProductById(id);
            if(product!=null && AvailablePrice(id)!=null) costs[i]=product.metadata.localizedPrice;
        }
        var count=LowestCost(gap,costs);
        var lines=new List<string>();
        for(int i=0;i<costs.Length;i++)
            if(count[i]>0) lines.Add(count[i]+" x "+PriceForProduct(AscentClient.Packs[i]));
        return lines.Count==0 ? "" : "Lowest cost   "+string.Join(" + ",lines);
    }

    public static int[] LowestCost(int gap,decimal[] prices)
    {
        // A storefront may only return a subset. Never suggest an unpriced pack.
        var amounts=AscentClient.PackAmounts;
        var count=new int[prices.Length];
        var candidate=new int[prices.Length];
        decimal best=decimal.MaxValue;
        Search(Math.Min(amounts.Length,prices.Length)-1,gap,0);
        return count;

        void Search(int i,int remaining,decimal cost)
        {
            if(cost>=best) return;
            if(remaining<=0)
            {
                best=cost;
                Array.Copy(candidate,count,count.Length);
                return;
            }
            if(i<0) return;
            int limit=prices[i]>0 ? (remaining+amounts[i]-1)/amounts[i] : 0;
            for(int n=limit;n>=0;n--)
            {
                candidate[i]=n;
                Search(i-1,remaining-n*amounts[i],cost+n*prices[i]);
            }
            candidate[i]=0;
        }
    }

    internal async void PurchaseShards(string productId,string price)
    {
#if UNITY_IOS && !UNITY_EDITOR
        var account=AscentClient.Uid;
        var wallet=AscentClient.State;
        if (PurchaseBusy || !AscentClient.Pack(productId) || controller?.AppleStoreExtendedService == null ||
            account==null || wallet?.offers==null || !wallet.MatchesPack(productId) || Array.IndexOf(wallet.offers,productId)<0 ||
            string.IsNullOrEmpty(price) || AvailablePrice(productId)!=price) return;
        if (pendingSkinOrders.TryGetValue(productId, out var pending)) { VerifyAndFinishAsync(pending); return; }
        purchasing = true;
        SetStatus("CHECKING PURCHASE...",productId);
        Changed?.Invoke();
        var ok = await AscentClient.Send("intent",productId);
        purchasing = verifyingProducts.Count>0;
        if (!ok || PurchaseBusy || account!=AscentClient.Uid || wallet.token!=AscentClient.State?.token ||
            AscentClient.State?.MatchesPack(productId)!=true ||
            !Guid.TryParse(wallet.token,out var token) || AvailablePrice(productId)!=price ||
            controller?.AppleStoreExtendedService==null)
        {
            SetStatus("OFFER CHANGED — REFRESH TO TRY AGAIN",productId);
            Changed?.Invoke();
            return;
        }
        try
        {
            controller.AppleStoreExtendedService.SetAppAccountToken(token);
            BeginPurchase(controller.GetProductById(productId));
        }
        catch (Exception)
        {
            purchasing = verifyingProducts.Count > 0;
            SetStatus("COULD NOT OPEN APP STORE — TRY AGAIN",productId);
            Changed?.Invoke();
        }
#else
        await Task.CompletedTask;
#endif
    }

    internal void PurchaseSkin(string productId)
    {
        if (PurchaseBusy || AscentClient.Pack(productId) || !IsSupportedProduct(productId)) return;
        if (pendingSkinOrders.TryGetValue(productId, out PendingOrder pending))
        {
            VerifyAndFinishAsync(pending);
            return;
        }
#if UNITY_IOS && !UNITY_EDITOR
        var id = SkinAssetCatalog.SkinForProduct(productId);
        var skin = AscentCatalog.Load().Character(id);
        var firebase = FirebaseManager.I;
        var wallet = AscentClient.State;
        if (!firebase || !firebase.HasCurrentSkinInventory || skin == null || firebase.IsOwnedSkin(id) ||
            wallet?.Owns(id) == true || (skin.at > 0 && wallet != null && wallet.trophies >= skin.at)) return;
        if (string.IsNullOrEmpty(AvailablePrice(productId)))
        {
            // A delayed catalog callback must never open checkout on a different
            // account or after the player has already earned the skin.
            SetStatus("REFRESHING APP STORE PRICES — TAP AGAIN", productId);
            Changed?.Invoke();
            RefreshPrices();
            return;
        }
        BeginPurchase(controller.GetProductById(productId));
#else
        Debug.LogWarning("[SkinShop] Apple purchases can only be tested in an iOS build " +
                         "with a sandbox/TestFlight Apple account.");
#endif
    }

    private void BeginPurchase(Product product)
    {
        if (PurchaseBusy || product == null || !product.availableToPurchase) return;
        purchasing = true;
        SfxManager.Cue(Fx.Pending);
        SetStatus("PURCHASING...", product.definition.id);
        Changed?.Invoke();
        try { controller.PurchaseProduct(product); }
        catch (Exception)
        {
            purchasing = verifyingProducts.Count > 0;
            SetStatus("COULD NOT OPEN APP STORE — TRY AGAIN",product.definition.id);
            Changed?.Invoke();
        }
    }

    private bool requestedRecovery, fetchingOrders;
    private void FinishRecovery(string message, Fx cue)
    {
        requestedRecovery = false;
        recoveryMessage = message;
        recoveryUntil = Time.unscaledTime + 7f;
        SfxManager.Cue(cue);
        Changed?.Invoke();
        StartCoroutine(ClearRecoveryMessage(recoveryUntil));
    }

    private System.Collections.IEnumerator ClearRecoveryMessage(float until)
    {
        yield return new WaitForSecondsRealtime(7f);
        if (requestedRecovery || recoveryUntil != until) yield break;
        recoveryMessage = null;
        Changed?.Invoke();
    }

    public void RestorePurchases()
    {
        if (PurchaseBusy) return;
        recoveryAccount = AscentClient.Uid;
#if UNITY_IOS && !UNITY_EDITOR
        if (controller == null || fetchingOrders || recoveryAccount == null ||
            controller.GetConnectionState() != UnityEngine.Purchasing.ConnectionState.Connected)
        {
            FinishRecovery("Store or account still loading. Try again.", Fx.Reject);
            RefreshPrices();
            return;
        }
        requestedRecovery = true;
        recoveryMessage = "Checking App Store purchases...";
        SfxManager.Cue(Fx.Pending);
        Changed?.Invoke();
        // Unity IAP 5 calls FetchPurchases itself on success. The callback
        // only reports the sync, not whether any skin was actually restored.
        controller.RestoreTransactions((success, error) =>
        {
            if (!success && requestedRecovery)
                FinishRecovery("Could not restore purchases. Try again.", Fx.Reject);
        });
#else
        FinishRecovery("Open the iOS app to restore purchases.", Fx.Reject);
#endif
    }

    private void OnProductsFetched(List<Product> products)
    {
        fetchingProducts = false;
        if (Application.platform == RuntimePlatform.IPhonePlayer)
        {
            foreach (var product in products)
            {
                if (!IsSupportedProduct(product.definition.id)) continue;
                string price = product.metadata?.localizedPriceString;
                if (product.availableToPurchase && !string.IsNullOrWhiteSpace(price))
                    localizedPrices[product.definition.id] = price;
                else
                    localizedPrices.Remove(product.definition.id);
            }
        }
        // A price refresh need not replay every restored skin transaction.
        if (!requestedRecovery && !fetchingOrders && (!ordersRequested || pendingSkinOrders.Count > 0))
        {
            fetchingOrders = true;
            ordersRequested = true;
            controller.FetchPurchases();
        }
        SetStatus("");
        Changed?.Invoke();
    }

    private void OnProductsFetchFailed(ProductFetchFailed failure)
    {
        fetchingProducts = false;
        // Unity IAP reports the missing subset after delivering the successful products.
        foreach (var product in failure.FailedFetchProducts)
            localizedPrices.Remove(product.id);
        SetStatus("COULD NOT LOAD APP STORE PRICES — REFRESH");
        Debug.LogWarning("[SkinShop] Product fetch failed: " + failure);
        Changed?.Invoke();
    }

    private void OnStoreDisconnected(StoreConnectionFailureDescription failure)
    {
        localizedPrices.Clear();
        fetchingProducts = fetchingOrders = ordersRequested = false;
        if (requestedRecovery) FinishRecovery("App Store disconnected. Try again.", Fx.Reject);
        SetStatus("APP STORE CONNECTION FAILED — TRY AGAIN");
        Debug.LogWarning("[SkinShop] Store disconnected: " + failure);
        Changed?.Invoke();
    }

    private void OnPurchasesFetchFailed(PurchasesFetchFailureDescription failure)
    {
        fetchingOrders = ordersRequested = false;
        if (requestedRecovery) FinishRecovery("Could not check purchases. Try again.", Fx.Reject);
        SetStatus("RECOVERY FAILED — TRY AGAIN");
        Debug.LogWarning("[SkinShop] Purchase recovery fetch failed: " + failure);
        Changed?.Invoke();
    }

    private static bool RestorableSkin(string productId, bool nonConsumable) =>
        nonConsumable && SkinAssetCatalog.SkinForProduct(productId) != null;

    private static string RecoverySummary(int verified, int failed)
    {
        if (failed > 0) return verified > 0 ? $"{verified} verified. Try again for the rest." :
            "Could not verify purchases. Try again.";
        if (verified == 0) return "No App Store skin purchases found.";
        return verified == 1 ? "1 App Store skin verified." : $"{verified} App Store skins verified.";
    }

    private async void OnPurchasesFetched(Orders orders)
    {
        fetchingOrders = false;
        bool manual = requestedRecovery;
        string account = manual ? recoveryAccount : AscentClient.Uid;
        // Unfinished transactions are deliveries, not restorations. A pending
        // Shard order still goes through the wallet's transaction-ID check.
        foreach (PendingOrder order in orders.PendingOrders)
            OnPurchasePending(order);

        var skins = new Dictionary<string, ConfirmedOrder>();
        foreach (ConfirmedOrder order in orders.ConfirmedOrders)
        {
            foreach (var entry in order.CartOrdered.Items())
            {
                var definition = entry?.Product?.definition;
                if (definition != null && RestorableSkin(definition.id, definition.type == ProductType.NonConsumable))
                    skins.TryAdd(definition.id, order);
            }
        }
        int verified = 0;
        foreach (var pair in skins)
        {
            if (account != null && account != AscentClient.Uid) break;
            if (await VerifyRestoredOrderAsync(pair.Value, pair.Key, account)) verified++;
            if (!this) return;
        }
        if (!manual || !requestedRecovery || recoveryAccount != account) return;
        int failed = skins.Count - verified;
        if (account != AscentClient.Uid)
            FinishRecovery("Account changed. Restore again.", Fx.Reject);
        else
            FinishRecovery(RecoverySummary(verified, failed),
                failed > 0 ? Fx.Reject : verified > 0 ? Fx.Confirm : Fx.Empty);
    }

    private void OnPurchasePending(PendingOrder order)
    {
        string productId = GetSupportedProductId(order);
        if (productId == null) return; // Never finalize content this client cannot deliver.
        pendingSkinOrders[productId] = order;
        VerifyAndFinishAsync(order);
    }

    private async void VerifyAndFinishAsync(PendingOrder order)
    {
        string productId = GetSupportedProductId(order);
        if (productId == null) return;
        string key = AscentClient.Pack(productId) ? productId + "/" + order.Info.TransactionID : productId;
        if (!verifyingProducts.Add(key)) return;
        purchasing = true;
        SetStatus("SAVING PURCHASE...", productId);
        Changed?.Invoke();
        try
        {
            FirebaseManager firebase = await WaitForFirebaseAsync();
            bool granted = AscentClient.Pack(productId) ? await AscentClient.Send("verify",productId,0,order.Info.Apple?.jwsRepresentation) :
                           productId != null && firebase != null &&
                           await firebase.VerifyAppleSkinPurchaseAsync(
                               order.Info.Receipt, productId, order.Info.Apple?.jwsRepresentation);
            if (granted)
            {
                // The verification endpoint commits durable ownership before returning.
                // Failed verification keeps the Apple order pending and recoverable.
                controller.ConfirmPurchase(order);
                if (pendingSkinOrders.TryGetValue(productId, out var current) && current.Info.TransactionID == order.Info.TransactionID)
                    pendingSkinOrders.Remove(productId);
                SetStatus(AscentClient.Pack(productId) ? "SHARDS ADDED" : "OWNED", productId);
                SfxManager.PlaySkinPurchase();
                Debug.Log("[SkinShop] Purchase verified and saved: " + productId);
            }
            else
            {
                SetStatus("PURCHASE NEEDS RECOVERY", productId);
                Debug.LogError("[SkinShop] The transaction completed, but secure verification " +
                               "did not finish. Restore Purchases will retry it.");
            }
        }
        catch (Exception e)
        {
            SetStatus("PURCHASE NEEDS RECOVERY", productId);
            Debug.LogError("[SkinShop] Secure purchase verification failed: " + e.Message +
                           ". Restore Purchases will retry it.");
        }
        finally
        {
            verifyingProducts.Remove(key);
            purchasing = verifyingProducts.Count > 0;
            Changed?.Invoke();
        }
    }

    private static async Task<bool> VerifyRestoredOrderAsync(ConfirmedOrder order, string productId, string account)
    {
        try
        {
            FirebaseManager firebase = await WaitForFirebaseAsync();
            if (firebase == null || (account != null && firebase.CurrentUser?.UserId != account)) return false;
            return await firebase.VerifyAppleSkinPurchaseAsync(
                order.Info.Receipt, productId, order.Info.Apple?.jwsRepresentation);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[SkinShop] Unable to verify restored skin: " + e.Message);
            return false;
        }
    }

    // StoreKit may report restored transactions before the Firebase component
    // in the first scene has completed anonymous sign-in. Do not discard those
    // orders; wait briefly for the authenticated entitlement service instead.
    private static async Task<FirebaseManager> WaitForFirebaseAsync()
    {
        const int maxFrames = 900; // about 15 seconds at 60 fps
        for (int frame = 0; frame < maxFrames; frame++)
        {
            FirebaseManager firebase = FirebaseManager.I;
            if (firebase != null && firebase.IsReady) return firebase;
            await Task.Yield();
        }

        Debug.LogWarning("[SkinShop] Firebase was not ready to verify an Apple transaction.");
        return null;
    }

    private void OnPurchaseFailed(FailedOrder order)
    {
        purchasing = verifyingProducts.Count > 0;
        SfxManager.Cue(Fx.Reject);
        SetStatus("PURCHASE CANCELLED OR FAILED — TRY AGAIN", GetSupportedProductId(order));
        Debug.LogWarning("[SkinShop] Purchase failed: " + order.FailureReason + " " + order.Details);
        Changed?.Invoke();
    }

    private void OnPurchaseDeferred(DeferredOrder order)
    {
        purchasing = verifyingProducts.Count > 0;
        SetStatus("WAITING FOR PURCHASE APPROVAL", GetSupportedProductId(order));
        Debug.Log("[SkinShop] Purchase is waiting for approval.");
        Changed?.Invoke();
    }

    private static string GetSupportedProductId(Order order)
    {
        if (order?.CartOrdered?.Items() == null) return null;
        foreach (var item in order.CartOrdered.Items())
        {
            string productId = item?.Product?.definition?.id;
            if (IsSupportedProduct(productId))
                return productId;
        }
        return null;
    }
}
