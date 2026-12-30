using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

[Serializable]
public class AscentCatalog
{
    [Serializable] public class Item
    {
        public int at, amount, dots;
        public string name, id, skin, goal, crest;
        public bool capsule;
        public CapsuleLevel Level => capsule ? Load().capsuleLevels[dots-1] : null;
        public string Label => name=="Capsule" ? Level.name+" capsule" : name;
        public bool Skin => name.EndsWith(" skin",StringComparison.Ordinal) || SkinAssetCatalog.Normalize(id)==id;
    }
    [Serializable] public class CapsuleLevel
    {
        public string name;
        public int shards;
        public int[] odds;
    }
    public CapsuleLevel[] capsuleLevels;
    [Serializable] public class Bundle
    {
        public string id,name;
        public string[] items;
    }
    public Bundle[] bundles;
    public Item[] road, shop, choices, skins, mastery;
    static AscentCatalog current;
    public static AscentCatalog Load() => current ??= JsonUtility.FromJson<AscentCatalog>(Resources.Load<TextAsset>("Ascent").text);
    public static readonly int[] Thresholds = {0,250,500,1000,1500,2500,4000,6000,8000,10000,15000,20000,25000,30000,35000,40000,45000,50000};
    public static readonly string[] Chapters = {"Underground","Lower City","Neon District","Skybridge","Coliseum","Upper Metropolis","Storm Zone","Stratosphere","Orbital Station","Void","Event Horizon","Singularity","Starforge","Solar Wind","Helios","Pulsar","Supernova","Zenith"};
    public static int Chapter(int trophies) => Array.FindLastIndex(Thresholds, t => t <= trophies);
    public int Next(int trophies) => Array.FindIndex(road, x => x.at > trophies);
    public Item Find(string id) => Array.Find(road,x=>x.id==id) ?? Array.Find(shop,x=>x.id==id) ?? Array.Find(choices,x=>x.id==id) ?? Array.Find(mastery,x=>x.id==id);
    // Keep original characters separate. Find() is also used to choose the procedural suit renderer.
    public Item Character(string id) => Array.Find(skins,x=>x.id==id);
}

[Serializable]
internal class AscentProgress
{
    [Serializable] public class Capsule
    {
        public string id, skin, crest;
        public int tier, shards;
        public bool ShopDaily => id!=null && id.StartsWith("DailyCapsule",StringComparison.Ordinal);
        public int Swipes => 3+Mathf.Clamp(tier/2,0,2);
    }
    [Serializable] public class Mastery
    {
        public int dyson, rift, recovery;
        public int Count(string id) => id switch {
            "mastery-1" => dyson, "mastery-2" => rift, "mastery-3" => recovery, _ => 0
        };
    }
    [Serializable] public class DailyGift
    {
        public string id;
        public int amount,secondsLeft;
        [NonSerialized] internal double expires;
        public int SecondsRemaining => Math.Max(0,(int)Math.Ceiling(expires-Time.realtimeSinceStartupAsDouble));
    }
    public DailyGift dailyGift;
    public Capsule ShopDrop => string.IsNullOrEmpty(dailyGift?.id) ? null :
        Array.Find(pending,c=>c.id==dailyGift.id);
    public Mastery mastery = new();
    public Capsule[] pending = Array.Empty<Capsule>();
    public bool manualRoad, sandboxStore;
    public int bundleVersion;
    public string[] recent=Array.Empty<string>();
    public string[] goalClaims = Array.Empty<string>();
    public string[] roadClaims = Array.Empty<string>();
    public Capsule[] roadReveals = Array.Empty<Capsule>();
    public Capsule RoadDrop(string id) => roadReveals?.FirstOrDefault(x=>x.id==id);
    public bool Pending(string id) => RoadDrop(id)!=null || (pending!=null && Array.Exists(pending,x=>x.id==id));
    public bool Claimed(AscentCatalog.Item item) => !string.IsNullOrEmpty(item.goal) ?
        (goalClaims!=null && Array.IndexOf(goalClaims,item.id)>=0) : manualRoad ?
        roadClaims!=null && Array.IndexOf(roadClaims,item.id)>=0 : item.at<=trophies;
    public bool Ready(AscentCatalog.Item item) => manualRoad && !Claimed(item) &&
        (string.IsNullOrEmpty(item.goal) ? item.at<=trophies : mastery.Count(item.id)>=item.amount);
    [Serializable] public class Receipt
    {
        public string slot, reason;
        public int trophies, shards, daily, match, milestones, left;
        public int[] drops;
        public Capsule[] capsules;
        public string[] grants;
    }
    public int earned, paid, trophies, daily, boxes, choices;
    public bool review;
    public string token, equipped, storeState, feature, trail, emote, banner;
    public string Feature => Active(0,feature);
    public string Trail => Active(1,trail);
    public string Emote => Active(2,emote);
    public string Banner => Active(3,banner);
    public bool Equipped(string id) => !string.IsNullOrEmpty(id) &&
        (id==Feature || id==Trail || id==Emote || id==Banner);

    string Active(int slot,string value)
    {
        string id=AscentStyle.Slot(equipped)==slot ? equipped : value;
        return AscentStyle.Slot(id)==slot && Owns(id) ? id : "";
    }
    public int[] remaining = {5,3,1,1};
    public string[] owned = Array.Empty<string>(), offers = Array.Empty<string>();
    public int[] packAmounts;
    public bool MatchesPack(string id)
    {
        int index=Array.IndexOf(AscentClient.Packs,id);
        if(index<0) return false;
        // Only the starter pack has the same payout on the previous backend.
        if(packAmounts==null || packAmounts.Length==0) return index==0;
        return index<packAmounts.Length && packAmounts[index]==AscentClient.PackAmounts[index];
    }
    public Receipt last, reveal;
    public int Balance => earned + paid;
    public bool Owns(string id) => owned != null && Array.IndexOf(owned,id) >= 0;
}

internal static class AscentClient
{
    internal static string Slot;
    internal static event Action Changed;
    static string owner;
    static AscentProgress state;
    static int sequence;
    static string errorOwner, readError;
    internal static string ReadError => errorOwner == Uid ? readError : null;
    static Task<bool> reading;
    static string readUid, readSlot;
    static int readTicket;
#if UNITY_EDITOR
    // PlayMode can replay a local emulator transcript without touching a signed-in profile.
    internal static Func<string,string> EditorExchange { get; set; }
#endif
    internal static string Uid
    {
        get
        {
#if UNITY_EDITOR
            if (EditorExchange!=null) return "ascent-editor-fixture";
#endif
            return FirebaseManager.I ? FirebaseManager.I.CurrentUser?.UserId : null;
        }
    }
    internal static AscentProgress State => Uid != null && owner == Uid ? state : null;
    internal const int VaultShards = 32000;
    internal static readonly int[] PackAmounts = {500,2800,6000,VaultShards};
    // The original StoreKit identifiers remain fixed when a pack gains Shards.
    internal static readonly string[] Packs = {
        "com.alvin.entropy.shards.500","com.alvin.entropy.shards.2600",
        "com.alvin.entropy.shards.5300","com.alvin.entropy.shards.25000"
    };
    internal static bool Pack(string id) => Array.IndexOf(Packs,id) >= 0;
    [Serializable] class Request
    {
        public string action, id, slot, jws;
        public int version = 1, price;
        public bool manualRoad = true;
    }

    [Serializable] class Delivery { public bool ok = false; }

    internal static Task<bool> Send(string action = "read",string id = "",int price = 0,string jws = null)
    {
        var uid = Uid;
        if (uid == null) return Task.FromResult(false);
        if (action == "read" && readUid == uid && readSlot == Slot && readTicket == sequence &&
            reading != null && !reading.IsCompleted) return reading;
        int ticket = ++sequence;
        var task = Exchange(uid,ticket,action,id,price,jws);
        if (action == "read" && ticket == sequence)
        {
            readUid = uid;
            readSlot = Slot;
            readTicket = ticket;
            reading = task;
        }
        return task;
    }

    // Collect is idempotent by account and exact milestone/UTC gift ID. A timed-out
    // write may have committed, so look for its receipt before retrying the same ID.
    internal static async Task<bool> Collect(string id)
    {
        var uid=Uid;
        if(uid==null || string.IsNullOrEmpty(id)) return false;
        bool Confirmed() => State is { } p && (p.Pending(id) ||
            Array.IndexOf(p.roadClaims ?? Array.Empty<string>(),id)>=0 ||
            Array.IndexOf(p.goalClaims ?? Array.Empty<string>(),id)>=0 ||
            (p.dailyGift?.id==id && p.dailyGift.amount>0));
        if(await Send("collect",id) && uid==Uid && Confirmed()) return true;
        if(uid!=Uid) return false;
        // Force a fresh, bounded read. A cached request might predate the tap.
        bool synced=await Exchange(uid,++sequence,"read","",0,null,checkingClaim:true);
        if(uid!=Uid) return false;
        if(synced && Confirmed()) return true;
        if(synced && id.StartsWith("DailyCapsule",StringComparison.Ordinal) && State?.dailyGift?.id!=id)
            return false;
        return await Send("collect",id) && uid==Uid && Confirmed();
    }

    static async Task<bool> Exchange(string uid,int ticket,string action,string id,int price,string jws,bool checkingClaim=false)
    {
        bool Fail(string message)
        {
            if (action == "read" && ticket == sequence && Uid == uid)
            {
                errorOwner = uid;
                readError = message;
            }
            return false;
        }
        try
        {
            var payload = new Request {action=action,id=id,price=price,slot=Slot,jws=jws};
            string json = JsonUtility.ToJson(payload);
#if UNITY_EDITOR
            if (EditorExchange!=null) return Receive(uid,EditorExchange(json));
#endif
            var token = await FirebaseManager.I.GetIdTokenAsync();
            for (int attempt=0; ; attempt++)
            {
                if (uid != Uid || string.IsNullOrEmpty(token)) return Fail("Sign in again to load progress.");
                using var req = new UnityWebRequest("https://us-central1-entropy-7c113.cloudfunctions.net/ascentAccount","POST");
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.timeout = checkingClaim ? 5 : action == "verify" ? 35 : action == "collect" ? 8 : 15;
                req.SetRequestHeader("Authorization","Bearer "+token);
                req.SetRequestHeader("Content-Type","application/json");
                // Unity throws on HTTP errors when awaiting the operation directly.
                var operation = req.SendWebRequest();
                while (!operation.isDone) await Task.Yield();
                if (Uid != uid) return false;
                if (req.result != UnityWebRequest.Result.Success)
                {
                    long status = req.responseCode;
                    if ((action == "read" || action == "opened") && attempt == 0 && ticket == sequence &&
                        (status == 401 || (!checkingClaim && (status == 0 || status >= 500))))
                    {
                        if (status == 401) token = await FirebaseManager.I.CurrentUser.TokenAsync(true);
                        else await Task.Delay(800);
                        if (ticket != sequence) return action == "read" && State != null;
                        continue;
                    }
                    return Fail(status switch {
                        401 => "Sign in again to load progress.",
                        403 or 404 => "The game’s progress service is not active yet.",
                        0 => "Can’t connect. Check your connection and retry.",
                        _ => "Couldn’t load progress. Please retry."
                    });
                }
                if (action == "verify")
                {
                    if (JsonUtility.FromJson<Delivery>(req.downloadHandler.text)?.ok != true) return false;
                    _ = Send();
                    return true;
                }
                if (ticket != sequence) return action == "read" ? State != null : await Send();
                return Receive(uid,req.downloadHandler.text) || Fail("Couldn’t sync progress. Please retry.");
            }
        }
        catch (Exception) { return Fail("Couldn’t load progress. Please retry."); }
    }

    static bool Receive(string uid,string json)
    {
        var updated = JsonUtility.FromJson<AscentProgress>(json);
        if (uid!=Uid || updated?.remaining?.Length!=4 || updated.owned==null || string.IsNullOrEmpty(updated.token)) return false;
        updated.mastery ??= new AscentProgress.Mastery();
        updated.pending ??= Array.Empty<AscentProgress.Capsule>();
        if(updated.dailyGift!=null)
            updated.dailyGift.expires=Time.realtimeSinceStartupAsDouble+updated.dailyGift.secondsLeft;
        owner = uid;
        state = updated;
        errorOwner = readError = null;
        Changed?.Invoke();
        return true;
    }

    internal static async Task LoadResult(TMPro.TMP_Text label)
    {
        // A reused result label must never open the previous duel's receipt.
        var oldButton=label.GetComponent<UnityEngine.UI.Button>();
        if(oldButton) oldButton.onClick.RemoveAllListeners();
        label.raycastTarget=false;
        AscentPanel.CloseReveal(label.transform.parent);
        var slot = Slot;
        var account = Uid;
        if (string.IsNullOrEmpty(slot)) { label.text = "Unranked game. No career rewards."; return; }
        label.text = "Confirming duel rewards...";
        for (int i = 0; i < 6 && label && Slot == slot && account==Uid; i++)
        {
            await Send();
            if (!label || Slot != slot || account!=Uid) return;
            var r = State?.last;
            if (r?.slot == slot)
            {
                var catalog=AscentCatalog.Load();
                string limit = r.left < 0 ? "Find Match" : $"{r.left} rewarded games left vs this rival today";
                string summary = !string.IsNullOrEmpty(r.reason) ? r.reason :
                    $"+{r.trophies} trophies    +{r.shards} Shards    {limit}\n" +
                    $"Match {r.match}    Daily {r.daily}    Road {r.milestones}";
                if(r.milestones==0 && string.IsNullOrEmpty(r.reason))
                {
                    string road=State.manualRoad && Array.Exists(catalog.road,State.Ready) ?
                        "Collect on Trophy Road" : "Trophy Road";
                    if(!State.manualRoad && r.drops?.Length>0) road=$"Capsules +{r.drops.Sum()}";
                    summary=summary.Replace("Road 0",road);
                }
                foreach (var id in r.grants ?? Array.Empty<string>())
                {
                    var reward=catalog.Find(id);
                    if (reward!=null && reward.name!="Capsule" && reward.name!="Shards")
                        summary += "   •   " + (catalog.Character(reward.skin)?.Label ?? reward.Label);
                }
                label.text=summary;
                BindCapsules();
                if (AscentPanel.GalleryMotion && string.IsNullOrEmpty(r.reason))
                {
                    string result = label.text;
                    // Only animate the two awarded amounts, never the daily limit or a pending receipt.
                    label.text = result.Replace($"+{r.trophies} trophies    +{r.shards} Shards", "+0 trophies    +0 Shards");
                    EZTextRoll.Set(label, result, true);
                }

                void BindCapsules()
                {
                    if (!label || Slot!=slot || Uid!=account) return;
                    var pending=r.capsules?.FirstOrDefault(x=>State?.Pending(x.id)==true);
                    label.raycastTarget=pending!=null;
                    var button=label.GetComponent<UnityEngine.UI.Button>();
                    if(button) button.onClick.RemoveAllListeners();
                    if (pending==null)
                    {
                        label.text=summary+((State.manualRoad || r.milestones>0) && r.drops?.Length>0 ? $"   •   Capsules +{r.drops.Sum()}" : "");
                        return;
                    }
                    label.text=summary+"   •   TAP TO OPEN";
                    if (!button) button=label.gameObject.AddComponent<UnityEngine.UI.Button>();
                    button.onClick.AddListener(()=>{
                        if(!label || Slot!=slot || Uid!=account || State?.Pending(pending.id)!=true) return;
                        SfxManager.PlayAscentClick();
                        AscentPanel.Reveal((RectTransform)label.transform.parent,pending,BindCapsules);
                    });
                }
                return;
            }
            await Task.Delay(1500);
        }
        if (label && slot == Slot && account==Uid) label.text = "Rewards pending. Check Ascent.";
    }
}
