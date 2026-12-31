using System;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Item = AscentCatalog.Item;

public sealed partial class AscentPanel : MonoBehaviour
{
    static TMP_FontAsset displayFace;
    static readonly Color Ink = new(.023f,.041f,.09f);
    static readonly Color Panel = new(.065f,.102f,.18f);
    static readonly Color Mist = new(.68f,.77f,.9f);
    static readonly Color Blue = new Color32(78,184,255,255);
    static readonly Color Selected = new Color32(22,64,115,255);
    // Keep model indexes aligned with the character catalog even if the road is reordered.
    static Item[] originalItems;
    static Item[] Originals => originalItems ??= SkinAssetCatalog.Skins.Select(s =>
        AscentCatalog.Load().Character(s.id) ?? new Item {id=s.id,name=s.name+" skin"}).ToArray();
    // Old receipts and multiplayer looks can still resolve retired suit IDs.
    Item[] MarketItems => Originals.Concat(catalog.shop.Where(x=>!x.Skin)).ToArray();
    static int OriginalIndex(Item item) => item == null ? -1 : SkinShopUI.CharacterIndex(item.id);
    static int SkinPrice(Item item) => item == null ? 0 : AscentCatalog.Load().Character(item.id)?.amount ?? 0;
    static bool OwnsOriginal(Item item) => item.id=="beard" || AscentClient.State?.Owns(item.id)==true ||
        (FirebaseManager.I && FirebaseManager.I.IsOwnedSkin(item.id));
    static bool WearingOriginal(Item item) => !SkinShopUI.AscentOverridesSkin && (FirebaseManager.I ? FirebaseManager.I.SelectedSkin : "beard")==item.id;
    static readonly Color Gold = new(1f,.8f,.38f);
    static readonly Color Snow = Color.white;
    const int Pitch = 118;
    readonly Row[] rows = new Row[8];
    class Row
    {
        public RectTransform root;
        public Image face, jewel, track;
        public SkinPreview3D portrait;
        public AscentShopArt capsule;
        public Image[] dots;
        public TMP_Text index, title, status;
        public int data = -1;
    }
    RectTransform overlay, page, content, detail, safe, wallet;
    TMP_Text message, walletLabel;
    ScrollRect scroll;
    Item[] list;
    AscentCatalog catalog;
    AscentProgress user;
    // Return to the first unclaimed reward, including at the trophy cap.
    int NextRoadReward()
    {
        int ready=Array.FindIndex(catalog.road,x=>user.Ready(x) || user.RoadDrop(x.id)!=null);
        return ready>=0 ? ready : catalog.Next(user.trophies);
    }
    int tab, selected;
    bool busy, confirming, offline;
    string observedUid;
    // A cached receipt can be reopened during an outage. Purchases still require a fresh wallet.
    bool CurrentWallet => user!=null && AscentClient.State==user;
    bool WalletReady => CurrentWallet && !offline;
    string WalletStatus => busy ? "Checking your Shards..." :
        AscentClient.ReadError ?? (AscentClient.Uid==null ? "Sign in to load your Shards." : "Refresh to load your Shards.");
    string GoalStatus => busy ? "Loading your goals..." :
        AscentClient.ReadError ?? (AscentClient.Uid==null ? "Sign in to load your goals." : "Refresh to load your goal progress.");
    static readonly string[] Tabs = {"ROAD","SHOP","GOALS","LOCKER"};
    const int PickReward=4; // Only reachable from the locker with an earned selection.
    string GoalKey => AscentClient.Uid==null ? null : "ascent.goal."+Hash128.Compute(AscentClient.Uid);
    Item SuggestedGoal => catalog.mastery.FirstOrDefault(x=>!user.Claimed(x) || user.RoadDrop(x.id)!=null);
    Item TrackedGoal
    {
        get
        {
            string key=GoalKey;
            if(key==null) return null;
            string id=PlayerPrefs.GetString(key,"");
            return id=="hidden" ? null : Array.Find(catalog.mastery,x=>x.id==id) ?? SuggestedGoal;
        }
    }

    void ChangeGoal(string id)
    {
        string key=GoalKey;
        if(key==null || AscentClient.State!=user) return;
        if(id==null) PlayerPrefs.DeleteKey(key);
        else PlayerPrefs.SetString(key,id);
        PlayerPrefs.Save();
        SyncProgress();
        Show(2,-1);
    }

    static RectTransform Box(Transform parent,string name,float x,float y,float w,float h)
    {
        var rt = (RectTransform)new GameObject(name,typeof(RectTransform)).transform;
        rt.SetParent(parent,false);
        EZ.Center(rt,new Vector2(w,h),new Vector2(x,y));
        return rt;
    }

    static Image Art(Transform parent,Sprite sprite,Color color,float x,float y,float w,float h)
    {
        var img = EZ.Img(parent,"EZ Art",sprite,color,sprite == EZSprites.Rounded);
        EZ.Center(img.rectTransform,new Vector2(w,h),new Vector2(x,y));
        return img;
    }

    static TMP_Text Text(Transform parent,string value,float size,Color color,float x,float y,float w,float h,
        TextAlignmentOptions align=TextAlignmentOptions.Center)
    {
        var t = EZ.Txt(parent,"EZ Label",value,size,color,align,size>=32);
        EZ.Center(t.rectTransform,new Vector2(w,h),new Vector2(x,y));
        if(!displayFace) displayFace=Resources.Load<TMP_FontAsset>("Fonts & Materials/Anton SDF");
        if(size>=25 && displayFace)
        {
            t.font=displayFace;
            t.fontStyle=FontStyles.Normal;
            t.characterSpacing=1.3f;
            EZRestyle.CleanMaterial(t);
        }
        else EZRestyle.SetupAbilityName(t);
        t.enableAutoSizing = true;
        t.fontSizeMax = size;
        t.fontSizeMin = size*.7f;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Ellipsis;
        return t;
    }

    static Button Action(Image face,UnityEngine.Events.UnityAction onTap,bool browse=false)
    {
        face.raycastTarget = true;
        var button = face.gameObject.AddComponent<Button>();
        button.targetGraphic = face;
        if(browse) button.onClick.AddListener(SfxManager.PlayAscentBrowse);
        else button.onClick.AddListener(SfxManager.PlayAscentClick);
        button.onClick.AddListener(onTap);
        return button;
    }

    static TMP_Text ButtonAt(Transform root,string label,float x,float y,float w,float h,bool primary,UnityEngine.Events.UnityAction click)
    {
        var face = Art(root,EZSprites.Rounded,primary ? Blue : Panel,x,y,w,h);
        Action(face,click);
        if(GalleryMotion)
            face.gameObject.AddComponent<EZButtonFX>().Configure(primary,face,null,null,face.color,Color.Lerp(face.color,Snow,.18f),Blue);
        return Text(face.transform,label,23,primary ? Ink : Snow,0,0,w-22,h-4);
    }

    public static void Install(RectTransform main)
    {
        if (main.Find("EZ Ascent")) return;
        var holder = Box(main,"EZ Ascent",0,0,0,0);
        EZ.Stretch(holder);
        holder.gameObject.AddComponent<SafeAreaFitter>();
        var view = holder.gameObject.AddComponent<AscentPanel>();
        view.catalog = AscentCatalog.Load();
        // The Menu scene retains its serialized button and navigation references.
        var entry=main.Find("SkinButton")?.GetComponent<Button>();
        if(entry)
        {
            SfxManager.BindButton(entry);
            entry.onClick.AddListener(view.Open);
        }
        view.SyncProgress();
    }

    void OnEnable()
    {
        AscentClient.Changed += OnAccountChanged;
        if (FirebaseManager.I) FirebaseManager.I.SkinDataChanged += StoreChanged;
        if (SkinPurchaseManager.I) SkinPurchaseManager.I.Changed += StoreChanged;
        if (Application.isPlaying) StartCoroutine(WatchAccount());
    }

    System.Collections.IEnumerator WatchAccount()
    {
        var wait = new WaitForSecondsRealtime(2);
        observedUid = null;
        while (true)
        {
            if (observedUid != AscentClient.Uid)
            {
                observedUid = AscentClient.Uid;
                Close();
                SyncProgress();
                if (observedUid != null) _ = Refresh();
            }
            yield return wait;
        }
    }

    void OnDisable()
    {
        AscentClient.Changed -= OnAccountChanged;
        if (FirebaseManager.I) FirebaseManager.I.SkinDataChanged -= StoreChanged;
        if (SkinPurchaseManager.I) SkinPurchaseManager.I.Changed -= StoreChanged;
        Close();
    }

    Item pendingAppleSkin;
    string pendingAppleAccount;
    void StoreChanged()
    {
        if (!overlay || busy) return;
        if(pendingAppleSkin!=null && SkinPurchaseManager.I && !SkinPurchaseManager.I.PurchaseBusy)
        {
            var purchase=pendingAppleSkin;
            string product=SkinAssetCatalog.Skins[OriginalIndex(purchase)].product;
            if(pendingAppleAccount==AscentClient.Uid && SkinPurchaseManager.I.StatusForProduct(product)=="OWNED" && OwnsOriginal(purchase))
            {
                pendingAppleSkin=null;
                Show(tab,selected);
                RewardShow(new[]{purchase});
                return;
            }
        }
        if(wallet) { OpenWallet(); return; }
        if(tab!=1 && tab!=3) return;
        // Ownership can change during a restore. Keep the selected item even when the locker grows.
        string id=list.Length>0 ? list[selected].id : null;
        Show(tab,selected);
        int index=Array.FindIndex(list,x=>x.id==id);
        if(index>=0 && index!=selected) { Select(index); if(tab!=1) Center(); }
    }

    void OnAccountChanged()
    {
        var before=user;
        offline=false;
        SyncProgress();
        if (before != null && user != null && !string.IsNullOrEmpty(before.token) && observedUid == AscentClient.Uid &&
            AscentCatalog.Chapter(user.trophies) > AscentCatalog.Chapter(before.trophies))
            SfxManager.Cue(Fx.Chapter,.42f);
        if(!overlay || busy) return;
        Show(tab,selected);
        if(before!=null && !string.IsNullOrEmpty(before.token) && observedUid==AscentClient.Uid &&
           user.paid>before.paid && user.Balance>before.Balance)
        {
            var stage=wallet?wallet:page;
            Cue(stage,"Shards");
            StartCoroutine(WalletFlow(stage,walletLabel,new Vector2(330,30),new Vector2(457,375),before.Balance,user.Balance));
        }
    }

    void SyncProgress() => user=AscentClient.State ?? new AscentProgress();

    Task refreshing;
    Task Refresh(bool inventory=false)
    {
        if(busy) return refreshing ?? Task.CompletedTask;
        return refreshing=RefreshWallet(inventory);
    }

    async Task RefreshWallet(bool inventory)
    {
        busy = true;
        var account=AscentClient.Uid;
        bool firstSync = AscentClient.State == null;
        if(wallet) OpenWallet();
        if(inventory && SkinPurchaseManager.I && !SkinPurchaseManager.I.PurchaseBusy)
        {
#if UNITY_EDITOR
            if(AscentClient.EditorExchange==null)
#endif
                SkinPurchaseManager.I.RefreshPrices();
        }
        if(inventory && FirebaseManager.I && FirebaseManager.I.IsReady && FirebaseManager.I.CurrentUser?.UserId==account)
        {
            try { await FirebaseManager.I.RefreshSkinDataAsync(); }
            catch(Exception) { if(message) message.text="Skin refresh unavailable. Try again later."; }
        }
        bool ok = this && account==AscentClient.Uid && await AscentClient.Send();
        if (!this) return;
        busy = false;
        if (account!=AscentClient.Uid) { Close(); SyncProgress(); if(AscentClient.Uid!=null) _=Refresh(); return; }
        offline = !ok;
        SyncProgress();
        if (overlay) Show(tab,firstSync && tab==0 && selected==0 ? -1 : selected);
    }

    void Close()
    {
        if (overlay) { overlay.gameObject.SetActive(false); Destroy(overlay.gameObject); }
        overlay = wallet = null;
        pendingAppleSkin=null;
    }

    public void Open() => OpenAt(0);

    internal void OpenShop() => OpenAt(1);

    // Older menu layouts use exactly the same account, price and confirmation checks.
    internal void OpenCharacter(string id) => OpenAt(1,Array.FindIndex(Originals,x=>x.id==id));

    void OpenAt(int section,int initial=-1)
    {
        if (overlay) return;
        SyncProgress();
        overlay = Art(transform,null,Ink,0,0,0,0).rectTransform;
        EZ.Stretch(overlay,-500,-500,-500,-500);
        overlay.GetComponent<Image>().raycastTarget=true;
        var canvas = overlay.gameObject.AddComponent<Canvas>();
        canvas.overrideSorting=true;
        canvas.sortingOrder=180;
        overlay.gameObject.AddComponent<GraphicRaycaster>();
        safe = Box(overlay,"EZ Frame",0,0,1540,850);
        Fit();
        int index=initial>=0 ? initial : section==1 ? Array.FindIndex(Originals,WearingOriginal) : -1;
        Show(section,index);
        if (Application.isPlaying) _ = Refresh(section==1);
    }

    void Fit()
    {
        var area = ((RectTransform)transform).rect;
        safe.localScale = Vector3.one*Mathf.Min(area.width/1580f,area.height/890f);
    }

    void OnRectTransformDimensionsChange() { if (overlay && safe) Fit(); }

    static void Clear(RectTransform target)
    {
        if (!target) return;
        // Destroy is deferred. A finished capsule must not block the next one this frame.
        if(target.name==RevealName || target.name==SealName) target.name="EZ Closed reveal";
        target.gameObject.SetActive(false);
        if (Application.isPlaying) Destroy(target.gameObject);
        else DestroyImmediate(target.gameObject);
    }

    void Show(int section,int index)
    {
        Clear(page);
        bool canPick=user.choices>0 && Array.Exists(catalog.choices,x=>!user.Owns(x.id));
        tab=section==PickReward && !canPick ? 3 : section;
        confirming=false;
        page=Box(safe,"EZ Ascent page",0,0,1540,850);
        if(tab==1)
        {
            Art(page,EZSprites.SoftGlow,new Color(.04f,.36f,1f,.56f),-364,102,1950,1500);
            Art(page,EZSprites.SoftGlow,new Color(.36f,.08f,.92f,.43f),612,-164,1610,1450);
        }
        list = tab switch {
            0 => catalog.road, 1 => MarketItems, 2 => catalog.mastery,
            PickReward => Array.FindAll(catalog.choices,x=>!user.Owns(x.id)),
            _ => user.owned.Select(catalog.Find).Where(x=>x!=null && !x.Skin).Concat(Originals.Where(OwnsOriginal)).ToArray()
        };
        if(tab==3) LockerSections();
        int next=NextRoadReward();
        if(tab==2 && index<0) index=Array.IndexOf(list,TrackedGoal);
        selected=Mathf.Clamp(index<0 && tab==0 ? (next<0 ? list.Length-1 : next) : index,0,Math.Max(0,list.Length-1));
        Text(page,"ASCENT",50,Snow,-650,379,220,75,TextAlignmentOptions.Left);
        var badge=catalog.Find(string.IsNullOrEmpty(user.Banner) ? user.equipped : user.Banner);
        if(badge!=null)
        {
            var insignia=Box(page,"EZ Equipped",-480,380,180,180);
            insignia.localScale=Vector3.one*(badge.id==user.Banner ? .52f : .38f);
            Emblem(insignia,badge);
        }
        for(int i=0;i<Tabs.Length;i++)
        {
            int n=i;
            ButtonAt(page,Tabs[i],-295+i*174,380,162,58,i==tab || (i==3 && tab==PickReward),()=>{ if(n==3) lockerGroup=0; Show(n,-1); });
        }
        var balance=Art(page,EZSprites.Rounded,Panel,475,380,252,58);
        Action(balance,OpenWallet);
        walletLabel=Text(balance.transform,WalletReady ? $"{user.Balance:N0}  SHARDS" : "GET SHARDS",23,Gold,-18,0,202,48);
        Text(balance.transform,"+",32,Blue,99,1,42,48);
        ButtonAt(page,"BACK",688,380,148,58,false,()=>{if(tab==PickReward) Show(3,0); else Close();});
        Art(page,null,Panel,0,325,1520,2);
        if(tab==1) Gallery();
        else Track();
        Detail();
        Footer(next);
        // The wallet is a sibling of the rebuilt page. Keep it open after a
        // balance refresh, purchase or account link, discarding stale quotes.
        if(wallet) OpenWallet();
    }

    static readonly string[] LockerGroups={"ALL","SKINS","TINTS","TRAILS","EMOTES","BANNERS","VICTORY POSES",
        "KNOCKOUTS","CRESTS","ICONS","BADGES","FRAMES","INSIGNIAS","PENNANTS"};
    int lockerGroup;
    static int LockerGroup(Item item)
    {
        if(OriginalIndex(item)>=0 || item.Skin) return 1;
        if(AscentStyle.Pose(item.id)>0) return 6;
        if(item.id=="road-400") return 7;
        if(item.id=="road-20") return 9;
        if(item.id=="road-50") return 2;
        if(item.id=="road-800") return 11;
        return AscentStyle.Slot(item.id) switch {
            1=>3, 2=>4, 3=>5,
            _=>item.id.Split('-')[0] switch {
                "mastery"=>8, "icon"=>9, "tint"=>2, "frame"=>11, "insignia"=>12, "pennant"=>13, _=>10
            }
        };
    }

    void LockerSections()
    {
        int[] counts=new int[LockerGroups.Length];
        counts[0]=list.Length;
        foreach(var item in list) counts[LockerGroup(item)]++;
        for(int i=0;i<LockerGroups.Length;i++)
        {
            int group=i;
            float y=292-i*47;
            var face=Art(page,EZSprites.Rounded,i==lockerGroup ? Selected : Panel,-653,y,220,42);
            Action(face,()=>{ lockerGroup=group; Show(3,0); });
            Text(face.transform,LockerGroups[i],19,i==lockerGroup ? Snow : Mist,-12,0,172,38,TextAlignmentOptions.Left);
            Text(face.transform,counts[i].ToString(),18,i==lockerGroup ? Gold : Blue,83,0,40,38);
        }
        if(lockerGroup!=0) list=Array.FindAll(list,x=>LockerGroup(x)==lockerGroup);
    }

    void Track()
    {
        string title=tab switch {
            0 => $"{user.trophies:N0} OF 50,000 TROPHIES",
            2 => "RANKED 1V1 MASTERY",
            PickReward => $"PICK A REWARD   ({user.choices} LEFT)",
            _ => $"{list.Length} COLLECTED"
        };
        Text(page,title,24,Mist,tab==3?-395:-545,278,tab==3?263:416,50,TextAlignmentOptions.Left);
        // Daily and legacy receipts have already paid out. Never mix them with Road claims.
        if(tab==3 && user.pending.Length>0)
            ButtonAt(page,"OPEN",623,-390,266,53,true,()=>{
                if(CurrentWallet && user.pending.Length>0) Reveal(safe,user.pending[0]);
            });
        if(tab==3 && user.choices>0 && Array.Exists(catalog.choices,x=>!user.Owns(x.id)))
            ButtonAt(page,$"FREE PICKS ({user.choices})",-119,278,258,53,true,()=>Show(PickReward,0));
        var viewport=Art(page,null,new Color(0,0,0,.01f),-433,-49,662,594);
        if(tab==3)
        {
            viewport.rectTransform.anchoredPosition=new Vector2(-250,-49);
            viewport.rectTransform.localScale=Vector3.one*.84f;
        }
        viewport.raycastTarget=true;
        viewport.gameObject.AddComponent<RectMask2D>();
        scroll=viewport.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal=false;
        scroll.movementType=ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity=44;
        scroll.viewport=viewport.rectTransform;
        content=Box(viewport.transform,"EZ Track",0,0,650,Math.Max(594,list.Length*Pitch));
        content.anchorMin=content.anchorMax=content.pivot=new Vector2(.5f,1);
        scroll.content=content;
        for(int i=0;i<rows.Length;i++)
        {
            var r=rows[i]=new Row();
            r.root=Box(content,"EZ Reward",0,0,650,Pitch);
            r.root.anchorMin=r.root.anchorMax=new Vector2(.5f,1);
            r.track=Art(r.root,null,Panel,-292,0,4,Pitch);
            r.jewel=Art(r.root,null,Blue,-292,0,23,23);
            r.jewel.rectTransform.localRotation=Quaternion.Euler(0,0,45);
            r.face=Art(r.root,EZSprites.Rounded,Panel,36,0,574,101);
            Action(r.face,()=>Select(r.data),true);
            r.index=Text(r.root,"",25,Gold,-176,0,128,52);
            if(tab==0)
            {
                r.capsule=AscentShopArt.Draw(r.root,AscentShopArt.Design.Capsule,Blue,267,8,78,78)
                    .GetComponent<AscentShopArt>();
                r.dots=CapsuleDots(r.capsule.transform,9);
            }
            r.title=Text(r.root,"",29,Snow,79,14,369,47,TextAlignmentOptions.Left);
            r.status=Text(r.root,"",18,Mist,tab==0?55:79,-21,tab==0?326:374,31,TextAlignmentOptions.Left);
        }
        if(list.Length==0) Text(viewport.transform,"Your first rewards will appear here.",26,Mist,0,0,590,60);
        scroll.onValueChanged.AddListener(_=>Bind(false));
        Center();
    }

    const string RoadHint="More dots guarantee more Shards. Capsules can upgrade as you open them.";
    void Footer(int next)
    {
        ButtonAt(page,tab==0?"NEXT REWARD":"REFRESH",-620,-390,273,56,false,()=>{
            if(tab==0) { Select(next<0 ? list.Length-1 : next); Center(); }
            else _=Refresh(tab==1 || tab==3);
        });
        message=Text(page,!WalletReady ? WalletStatus :
            tab==0 ? RoadHint :
            "Earn 9 Shards per win and 5 per loss. Up to 20 games daily and 10 per opponent.",20,Mist,34,-391,986,53);
        if(tab==3) message.rectTransform.sizeDelta=new Vector2(916,53);
        if(tab==1)
        {
            int collected=list.Count(x=>OriginalIndex(x)>=0 ? OwnsOriginal(x) : user.Owns(x.id));
            message.text=$"{collected} OF {list.Length} COLLECTED";
            if(!WalletReady) message.text=WalletStatus;
            ButtonAt(page,"GET SHARDS",632,-390,246,56,true,OpenWallet);
            message.rectTransform.anchoredPosition+=Vector2.up*9;
            Art(page,EZSprites.Rounded,Panel,34,-407,664,9);
            float width=664f*collected/list.Length;
            Art(page,EZSprites.Rounded,Blue,-298+width*.5f,-407,width,9);
        }
        else if(tab==2) message.text="Ranked Find Match duels count toward your goals. Practice and team games give no progress.";
        else if(tab==PickReward) message.text="Choose an item, then tap SELECT REWARD. Each pick costs 0 Shards.";
        else if(tab==3 && !offline && AscentClient.State!=null)
        {
            int remaining=10-user.boxes%10;
            message.text=!Array.Exists(catalog.choices,x=>!user.Owns(x.id)) ? "All free picks collected" :
                user.choices>0 ? "Tap FREE PICKS to choose a cosmetic." :
                remaining==1 ? "Next free pick in 1 gameplay capsule" : $"Next free pick in {remaining} gameplay capsules";
        }
        if(tab==0) ButtonAt(page,"REFRESH",652,-390,210,56,false,()=>_=Refresh(true));
    }

    void Center()
    {
        scroll.StopMovement();
        content.anchoredPosition = new Vector2(0,Mathf.Clamp((selected-2)*Pitch,0,content.rect.height-594));
        Bind(true);
    }

    void Bind(bool force)
    {
        int first=Mathf.Max(0,Mathf.FloorToInt(content.anchoredPosition.y/Pitch)-1);
        for(int i=0;i<rows.Length;i++)
        {
            Row r=rows[i];
            int n=first+i;
            if(!force && r.data==n) continue;
            r.data=n;
            r.root.gameObject.SetActive(n<list.Length);
            if(n>=list.Length) continue;
            var item=list[n];
            int original=OriginalIndex(item);
            bool owned=original>=0 ? OwnsOriginal(item) : (tab==0 || tab==2) ? user.Claimed(item) : user.Owns(item.id);
            r.root.anchoredPosition=new Vector2(0,-(n+.5f)*Pitch);
            r.face.color=n==selected ? Selected : Panel;
            r.track.color=owned ? Blue : Panel;
            bool ready=(tab==0 || tab==2) && user.Ready(item);
            r.jewel.color=n==selected || ready ? Gold : owned ? Blue : Mist;
            r.status.color=ready ? Gold : Mist;
            r.title.text=catalog.Character(item.skin)?.Label ?? item.Label;
            if(tab==2)
            {
                r.index.text=AscentClient.State==null ? "—" : $"{Math.Min(item.amount,user.mastery.Count(item.id))} OF {item.amount}";
                r.title.text=item.goal;
                r.status.text=user.RoadDrop(item.id)!=null ? "OPENING SAVED" : owned ? "CAPSULE COLLECTED" :
                    ready ? "CAPSULE READY" : WalletReady && TrackedGoal==item ? "TRACKED GOAL" : "MYSTERY CAPSULE";
                continue;
            }
            if(original>=0)
            {
                r.index.text=item.id=="beard" ? "FREE" : "OWNED";
                r.status.text=WearingOriginal(item) ? "EQUIPPED" : "SKIN COLLECTED";
                continue;
            }
            r.index.text=tab==0 ? item.at.ToString("N0") : (n+1).ToString("00");
            r.status.text=owned ? (user.Equipped(item.id) ? "EQUIPPED" : "COLLECTED") :
                tab==0 ? (n==catalog.Next(user.trophies) ? "NEXT REWARD" : AscentCatalog.Chapters[AscentCatalog.Chapter(item.at)].ToUpperInvariant()) :
                "FREE PICK";
            if(tab==0)
            {
                bool capsule=item.capsule;
                r.capsule.gameObject.SetActive(capsule);
                if(capsule)
                {
                    int dots=RoadDots(item);
                    var level=catalog.capsuleLevels[dots-1];
                    var color=TierColors[dots-1];
                    r.capsule.SetCapsule(dots,color);
                    SetDots(r.dots,dots,13,-44);
                    string minimum=level.shards+(dots==TierColors.Length?"":"+")+" SHARDS";
                    bool standalone=item.name=="Capsule";
                    if(standalone) r.title.text=level.name+" capsule";
                    r.title.color=standalone?Color.Lerp(color,Snow,.43f):Snow;
                    string extra=string.IsNullOrEmpty(item.skin)?"":"BADGE + ";
                    string reward=standalone ? minimum : extra+level.name.ToUpperInvariant()+" CAPSULE";
                    r.status.text=owned ? "COLLECTED" : ready ? "READY   •   "+reward : reward;
                    if(user.RoadDrop(item.id)!=null) r.status.text="OPENING SAVED";
                }
                else
                {
                    r.title.color=Snow;
                    if(ready) r.status.text="READY TO COLLECT";
                }
                if(!string.IsNullOrEmpty(item.crest)) r.status.text+="   +   CREST";
            }
        }
    }

    int RoadDots(Item item)
    {
        var saved=user.RoadDrop(item.id);
        return saved==null ? item.dots : Mathf.Clamp(saved.tier+1,1,item.dots);
    }

    string CapsuleBonuses()
    {
        bool crest=catalog.mastery.Any(x=>!user.Owns(x.id));
        var skin=catalog.Character("sun_ducker");
        bool duck=skin!=null && !OwnsOriginal(skin);
        if(!crest && !duck) return "All bonus cosmetics unlocked";
        return "Bonus chance   "+(crest?"10% crest":"")+(crest && duck?"   •   ":"")+(duck?"1% Sun Ducker":"");
    }

    internal static Fx ItemSound(string id) => id switch
    {
        "beard" => Fx.Visor, "turtle" => Fx.Shell, "sun_ducker" => Fx.Blade,
        "stripes" => Fx.Ignition, "burponaut" => Fx.Valve, "flipshred" => Fx.Fold, "solmolt" => Fx.Wing,
        "nova" => Fx.NovaSettle, "ember" => Fx.EmberLand,
        "road-250" => Fx.Clasp, "road-1000" => Fx.Cable,
        "rare-1" => Fx.Nova, "rare-2" => Fx.Solar, "rare-3" => Fx.Tidal, "rare-4" => Fx.Ember,
        "epic-1" => Fx.NovaEpic, "epic-2" => Fx.SolarEpic,
        "mastery-1" => Fx.Ignite, "mastery-2" => Fx.Orbit, "mastery-3" => Fx.Return,
        _ => id == "road-50" || id.StartsWith("tint-", StringComparison.Ordinal) ? Fx.Swatch : Fx.Equip
    };

    void Select(int n)
    {
        if(n<0 || n>=list.Length) return;
        if (n != selected && (tab == 1 || tab == 3))
        {
            var item = list[n];
            var sound = ItemSound(item.id);
            if (sound != Fx.Equip && !item.id.StartsWith("mastery-", StringComparison.Ordinal))
                SfxManager.Cue(sound,.26f, user.Equipped(item.id) ? 1.09f : Have(item) ? 1f : .91f);
        }
        if(tab==0 && n!=selected && message && WalletReady)
        {
            message.text=RoadHint;
            message.color=Mist;
        }
        selected=n;
        confirming=false;
        if(tab==1) SelectCard();
        else Bind(true);
        Detail();
    }

    static void Skyline(RectTransform hero,int zone,Color accent)
    {
        Art(hero,EZSprites.SoftGlow,accent*.52f,0,18,820,760);
        Art(hero,EZSprites.RingThin,new Color(1,1,1,.28f),0,20,285,285);
        Art(hero,EZSprites.RingThin,new Color(1,1,1,.13f),0,20,348,348);
        var rng=new System.Random(119+zone);
        for(int i=0;i<42;i++)
        {
            int size=rng.Next(2,6);
            Art(hero,EZSprites.Dot,Mist,rng.Next(-390,390),rng.Next(-88,165),size,size);
        }
        for(int layer=0;layer<2;layer++)
        for(int i=0;i<25;i++)
        {
            float h=rng.Next(30,90)+Mathf.Abs(i-12)*rng.Next(6,15);
            var tower=Art(hero,null,layer==0 ? Color.Lerp(Ink,accent,.16f) : Ink,(i-12)*34,-195+h*.5f,35,h);
            if(i%3==0)
            {
                Art(tower.transform,null,accent,0,h*.5f-9,16,3);
                Art(tower.transform,null,layer==0?Panel:Ink,3,h*.5f+13,3,30);
                Art(tower.transform,EZSprites.Dot,Gold,3,h*.5f+28,5,5);
            }
            if(layer==1) for(int j=0;j<4;j++)
                Art(tower.transform,null,Color.Lerp(Ink,accent,rng.Next(2,6)*.1f),-6,h*.5f-22-j*12,10,3);
        }
    }

    static void Emblem(RectTransform root,Item item)
    {
        var mark=AscentMark.Draw(root,item);
        mark.rectTransform.localScale=Vector3.one*Mathf.Min(1,root.rect.width/240,root.rect.height/210);
        if(item.at>=2000)
            Text(root,(item.at/1000).ToString(),44,Snow,0,0,90,90);
    }

    void Detail()
    {
        Clear(detail);
        detail=DetailPanel();
        if(tab==3)
        {
            detail.anchoredPosition=new Vector2(405,-20);
            detail.localScale=Vector3.one*.86f;
        }
        var item=list.Length>0 ? list[selected] : null;
        int zone=AscentCatalog.Chapter(tab==0 ? item.at : user.trophies);
        int original=OriginalIndex(item);
        Color accent=tab==0 ? Color.HSVToRGB(Mathf.Repeat(.49f+zone*.072f,1),.55f,1) : Blue;
        int dots=tab==0 && item.capsule ? RoadDots(item) : 0;
        var level=dots>0 ? catalog.capsuleLevels[dots-1] : null;
        if(tab==1) accent=CardColor(item);
        else if(dots>0) accent=TierColors[dots-1];
        var hero=Box(detail,"EZ Skyline",0,55,tab==1?588:820,390);
        hero.gameObject.AddComponent<RectMask2D>();
        if(tab==1) Spotlight(hero,accent);
        else Skyline(hero,zone,accent);
        bool hasFeatures=(tab==1 || tab==3) && original>=0 && !confirming;
        if(tab==3) ButtonAt(detail,"HISTORY",-311,284,168,51,false,History);
        if(hasFeatures) Features(item);
        if(dots>0)
        {
            string minimum=level.shards+(dots==TierColors.Length ? " SHARDS GUARANTEED" : " SHARDS MINIMUM");
            Text(detail,$"{level.name.ToUpperInvariant()}   •   {dots} {(dots==1?"DOT":"DOTS")}   •   {minimum}",
                25,Color.Lerp(accent,Snow,.32f),0,287,793,49);
            if(dots<item.dots) Text(detail,"Saved from the previous Road",19,Mist,0,244,780,35);
            else if(dots<TierColors.Length) Text(detail,"SHARDS     "+RoadOdds(item),19,Mist,0,244,791,34);
            else Text(detail,"SINGULARITY AT 50,000 TROPHIES",19,Gold,0,244,775,35);
        }
        else Text(detail,tab==0 ?
             $"SECTOR {(zone+1):00}   •   {AscentCatalog.Chapters[zone].ToUpperInvariant()}" :
             original>=0 ? "DRAG TO ROTATE" :
             tab==2 ? "GOAL CAPSULE" : tab==PickReward ? "FREE LOCKER PICK" : tab==1 ? CategoryLabel(item) : "YOUR COLLECTION",23,Color.Lerp(accent,Snow,.26f),hasFeatures && tab!=3 ? -94 : 0,284,tab==3?437:hasFeatures?358:tab==1?565:790,54);
        if(item==null)
        {
            Text(detail,"NO "+LockerGroups[lockerGroup]+" YET",34,Snow,0,-109,765,54);
            ButtonAt(detail,"TROPHY ROAD",-162,-216,302,62,true,()=>Show(0,-1));
            ButtonAt(detail,"SHOP",162,-216,302,62,false,()=>Show(1,-1));
            return;
        }
        var character=catalog.Character(item.skin);
        if(character!=null || item.Skin || AscentStyle.Pose(item.id)>0 || item.name.EndsWith("tint",StringComparison.OrdinalIgnoreCase))
        {
            var model=Box(hero,"EZ Preview",0,39,tab==1?220:202,tab==1?293:268);
            model.gameObject.AddComponent<RawImage>();
            var preview=model.gameObject.AddComponent<SkinPreview3D>();
            preview.Initialize(character?.id ?? item.id,true);
            if(tab==1 && GalleryMotion && Application.isPlaying) preview.StartCoroutine(FocusPreview(model));
        }
        else if(tab==2 || item.name=="Capsule") CapsuleArt(hero,tab==2?TierColors[0]:accent,tab==2?0:dots-1,0,30,.83f,dots>0);
        else Emblem(Box(hero,"EZ Emblem",0,34,240,210),item);
        if(dots>0 && item.name!="Capsule")
            CapsuleArt(hero,accent,dots-1,222,35,.65f,true);
        string title=tab==2 ? "MYSTERY CAPSULE" : item.name=="Capsule" ? level.name+" capsule" : character?.Label ?? item.Label;
        Text(detail,title.ToUpperInvariant(),40,Snow,0,tab==1 ? -99 : -109,tab==1?565:790,67);
        if(original>=0)
        {
            OriginalDetail(item,original);
            return;
        }
        if(tab==0)
        {
            float fraction=Mathf.Clamp01((float)user.trophies/item.at);
            ProgressBar(fraction,accent);
            bool reached=user.trophies>=item.at;
            var pending=user.RoadDrop(item.id);
            bool ready=user.Ready(item);
            if(ready || pending!=null)
            {
                string collectLabel=pending!=null || item.capsule ? "OPEN" : "COLLECT";
                if(WalletReady || (item.capsule && CurrentWallet))
                    ButtonAt(detail,collectLabel,0,-258,546,72,true,()=>{
                        if(!CurrentWallet || tab!=0 || list[selected]!=item) return;
                        if(pending!=null) Reveal(safe,pending);
                        else CollectRoad(item);
                    });
                else Text(detail,"Connect to collect this reward",24,Mist,0,-258,720,54);
                string collectHint=character!=null ? character.name+"   +   "+item.name :
                    item.name=="Capsule" ? $"{item.at:N0} TROPHIES" : item.name;
                if(!string.IsNullOrEmpty(item.crest)) collectHint+="   +   "+catalog.Find(item.crest).name;
                if(dots>0 && item.name!="Capsule") collectHint+="   +   "+level.name+" capsule";
                Text(detail,collectHint,21,Gold,0,-206,770,33);
                if(item.capsule)
                    Text(detail,pending==null?CapsuleBonuses():"Your reward is saved. Resume the opening.",18,Mist,0,-311,770,28);
                return;
            }
            string status=reached ? "COLLECTED" : $"{item.at-user.trophies:N0} trophies to go";
            if(!string.IsNullOrEmpty(item.crest)) status+="   •   "+catalog.Find(item.crest).name;
            Text(detail,status,24,accent,0,-211,750,44);
            if(item.name=="Capsule")
            {
                Text(detail,$"{AscentCatalog.Chapters[zone].ToUpperInvariant()}   •   {item.at:N0} TROPHIES",20,Snow,0,-254,783,41);
                if(!reached) Text(detail,CapsuleBonuses(),19,Mist,0,-300,789,36);
            }
            else if(character!=null)
            {
                bool have=OwnsOriginal(character);
                Text(detail,have ? $"Skin owned. {item.name} "+(reached ? "earned" : $"at {item.at:N0} trophies") :
                    $"Free with {item.name} or unlock early for {character.amount:N0} Shards",21,Mist,0,-251,795,35);
                if(have) ButtonAt(detail,"VIEW IN LOCKER",0,-297,453,48,true,()=>ViewLocker(character));
                else if(!reached) ButtonAt(detail,"VIEW IN SHOP",0,-297,453,48,true,()=>Show(1,OriginalIndex(character)));
            }
            else if(user.Owns(item.id))
                ButtonAt(detail,"VIEW IN LOCKER",0,-277,460,55,true,()=>ViewLocker(item));
            else
                Text(detail,"Collect on the Road to add it to your Locker",22,Mist,0,-273,780,52);
            return;
        }
        if(tab==2)
        {
            int count=Math.Min(item.amount,user.mastery.Count(item.id));
            Text(detail,item.goal+"   •   10–500 Shards",23,Snow,0,-149,785,39);
            if(!CurrentWallet || (offline && !user.Ready(item) && user.RoadDrop(item.id)==null))
            {
                Text(detail,GoalStatus,22,Mist,0,-211,764,54);
                if(!busy) ButtonAt(detail,"RETRY",0,-277,388,56,true,()=>_=Refresh());
                return;
            }
            ProgressBar((float)count/item.amount,Gold);
            var pending=user.RoadDrop(item.id);
            if(pending!=null || user.Ready(item))
                ButtonAt(detail,"OPEN",0,-224,502,54,true,()=>{
                    if(!CurrentWallet || tab!=2 || list[selected]!=item) return;
                    if(pending!=null) Reveal(safe,pending);
                    else CollectRoad(item);
                });
            else if(user.Claimed(item))
                Text(detail,"CAPSULE COLLECTED",24,Gold,0,-224,502,54);
            else
                ButtonAt(detail,TrackedGoal==item ? $"TRACKING   {count} OF {item.amount}" : "TRACK GOAL",0,-224,502,54,TrackedGoal!=item,()=>ChangeGoal(item.id));
            ButtonAt(detail,"STOP TRACKING",-135,-289,254,48,false,()=>ChangeGoal("hidden"));
            ButtonAt(detail,"RESET GOAL",135,-289,254,48,false,()=>ChangeGoal(null));
            return;
        }
        string hint=Usage(item);
        if(tab==3 || tab==PickReward)
            Text(detail,hint ?? (tab==3 ? "Your trail, emote and banner each have their own slot" : "Pick this cosmetic for your Locker"),22,Mist,0,-177,782,50);
        if(tab==1 && hint!=null) Text(detail,hint,18,Blue,0,-136,558,32);
        if(tab==1)
        {
            Text(detail,user.Owns(item.id) ? "In your collection" :
                !WalletReady ? $"{item.amount:N0} Shards   •   {WalletStatus}" :
                $"{item.amount:N0} Shards   •   "+
                (user.Balance>=item.amount ? $"{user.Balance-item.amount:N0} left after purchase" : $"Need {item.amount-user.Balance:N0} more"),22,Mist,0,-171,564,42);
        }
        bool owned=user.Owns(item.id);
        string action=owned?"equip":tab==PickReward?"choose":"buy";
        bool equipped=user.Equipped(item.id);
        if(equipped) action="clear";
        bool available=AscentClient.State!=null && !offline && (owned || (tab==PickReward ? user.choices>0 : user.Balance>=item.amount));
        string label=owned ? equipped ? "UNEQUIP" : "EQUIP" :
            tab==PickReward ? user.choices>0 ? "SELECT REWARD" : "EARN A CHOICE" :
            confirming ? $"SPEND {item.amount:N0} SHARDS?" : "BUY WITH SHARDS";
        float y=tab==1?-228:-264;
        if(available)
            ButtonAt(detail,label,0,y,510,60,true,()=>{
                if(action=="buy" && !confirming) { confirming=true; Detail(); return; }
                Commit(action,item);
            });
        else if(tab==1 && !owned)
            ButtonAt(detail,"GET SHARDS",0,y,510,60,true,OpenWallet);
        else Text(detail,owned || tab==PickReward ? label : WalletStatus,23,Mist,0,y,555,56);
        if(tab==1)
        {
            int at=Shelf(item) switch { 1=>50, 2=>150, 3=>AscentStyle.Pose(item.id)>0 ? 500 : 100, 5=>200, _=>0 };
            if(at==0) return;
            int index=Array.FindIndex(catalog.road,x=>x.at==at);
            if(index<0) return;
            var starter=catalog.road[index];
            bool collected=user.Owns(starter.id);
            string name=starter.name.ToUpperInvariant();
            ButtonAt(detail,collected ? $"VIEW {name} IN LOCKER" : $"FREE AT {at} TROPHIES   •   {name}",0,-293,510,48,false,()=>{
                if(collected) ViewLocker(starter);
                else Show(0,index);
            });
        }
    }

    void OriginalDetail(Item item,int index)
    {
        var skin=SkinAssetCatalog.Skins[index];
        var store=SkinPurchaseManager.I;
        bool owned=OwnsOriginal(item);
        bool equipped=owned && WearingOriginal(item);
        int cost=SkinPrice(item);
        bool road=item.at>0;
        bool reached=road && user.trophies>=item.at;
        string account=AscentClient.Uid;
        var snapshot=user;
        var source=detail;
        bool waiting=store && store.PurchaseBusy;
        bool affordable=cost>0 && WalletReady && user.Balance>=cost;
        bool canBuy=!owned && !reached && cost>0 && !waiting;
        // A verified character inventory remains authoritative if the separate
        // Shard service is offline. Never infer a shortfall from a cached zero.
        bool AppleEligible() => !busy && account!=null && FirebaseManager.I && FirebaseManager.I.IsReady &&
            FirebaseManager.I.CurrentUser?.UserId==account && FirebaseManager.I.HasCurrentSkinInventory &&
            (!WalletReady || user.Balance<cost);
        string price=canBuy && store && Application.platform==RuntimePlatform.IPhonePlayer && AppleEligible() ?
            store.AvailablePrice(skin.product) : null;
        bool apple=!string.IsNullOrWhiteSpace(price);
        string status=store && skin.product!=null ? store.StatusForProduct(skin.product) : null;
        string recovery=store && !confirming ? store.RestoreMessage : null;
        string caption=!string.IsNullOrEmpty(recovery) ? recovery :
            owned ? (skin.product==null ? "Free starter skin" :
                FirebaseManager.I && FirebaseManager.I.HasAppleSkin(item.id) ? "App Store purchase" :
                FirebaseManager.I && FirebaseManager.I.HasGameSkin(item.id) ? "Unlocked in game" : "In your collection") :
            reached ? "Collect your free skin on the Trophy Road." :
            !string.IsNullOrEmpty(status) ? status :
            !WalletReady ? $"{cost:N0} Shards   •   {WalletStatus}" :
            road ? $"{cost:N0} Shards now or free at {item.at:N0} trophies" :
            !affordable ? $"{cost:N0} Shards   •   Need {cost-user.Balance:N0} more" :
            $"{user.Balance-cost:N0} Shards left after purchase";
        Text(detail,caption,22,Mist,0,-162,554,46);
        bool CurrentOffer() => source && source==detail && source.gameObject.activeInHierarchy && !busy &&
            account!=null && account==AscentClient.Uid && user==snapshot && !OwnsOriginal(item) &&
            (!road || user.trophies<item.at) && SkinPrice(item)==cost && (!store || !store.PurchaseBusy);
        void ViewRoad() => Show(0,Array.FindIndex(catalog.road,x=>x.at==item.at));
        bool restore=store && Application.platform==RuntimePlatform.IPhonePlayer && !waiting;
        if(equipped) Text(detail,"EQUIPPED",25,Blue,0,-224,540,54);
        else if(owned && FirebaseManager.I)
            ButtonAt(detail,"EQUIP",0,-224,510,60,true,()=>EquipOriginal(item));
        else if(!owned && reached)
            ButtonAt(detail,"COLLECT ON ROAD",0,-224,530,60,true,ViewRoad);
        else if(!owned && waiting)
            Text(detail,string.IsNullOrEmpty(recovery) ? "Checking your purchase..." : "Please wait",22,Blue,0,-224,550,52);
        else if(!owned && cost>0)
        {
            // Prefer an affordable Shard checkout. Only a current, localized
            // quote can open the separate Apple confirmation.
            if(canBuy && affordable)
                ButtonAt(detail,confirming ? $"SPEND {cost:N0} SHARDS?" : $"{cost:N0} SHARDS",0,-224,530,60,true,()=>{
                    if(!CurrentOffer() || !WalletReady || user.Balance<cost) { SfxManager.Cue(WalletReady ? Fx.Denied : Fx.Unavailable); return; }
                    if(!confirming) { SfxManager.Cue(Fx.Page); confirmApple=false; confirming=true; Detail(); return; }
                    if(!confirmApple) { confirming=false; Commit("buy",item); }
                });
            else
            {
                if(!confirming) ButtonAt(detail,"GET SHARDS",apple ? -140 : 0,-224,apple?270:530,60,true,()=> { SfxManager.Cue(Fx.Denied,.28f); OpenWallet(); });
                if(apple && (!confirming || confirmApple))
                    ButtonAt(detail,confirming ? $"CONTINUE TO APP STORE FOR {price}" : $"BUY FOR {price}",
                        confirming ? 0 : 140,-224,confirming ? 530 : 270,60,confirming,()=>{
                        if(!CurrentOffer() || !AppleEligible() || !store || store.AvailablePrice(skin.product)!=price)
                        { StoreChanged(); return; }
                        if(!confirming) { confirmApple=true; confirming=true; Detail(); return; }
                        if(confirmApple)
                        {
                            confirming=false;
                            pendingAppleSkin=item;
                            pendingAppleAccount=account;
                            store.PurchaseSkin(skin.product);
                        }
                    });
            }
        }
        if(confirming)
        {
            ButtonAt(detail,"CANCEL",0,-293,340,50,false,()=>{ confirming=false; Detail(); });
            return;
        }
        bool viewRoad=road && !owned && !reached;
        if(viewRoad) ButtonAt(detail,"VIEW TROPHY ROAD",restore?-140:0,-293,restore?270:450,50,false,ViewRoad);
        if(restore) ButtonAt(detail,"RESTORE PURCHASES",viewRoad?140:0,-293,viewRoad?270:360,50,false,store.RestorePurchases);
    }
    bool confirmApple;

    async void EquipOriginal(Item item)
    {
        if(busy || !OwnsOriginal(item)) return;
        busy=true;
        EZTextRoll.Set(message,"Equipping...");
        string account=AscentClient.Uid;
        bool ok=await SkinShopUI.EquipOriginal(item.id);
        if(!this) return;
        busy=false;
        if(!overlay || account!=AscentClient.Uid) return;
        Show(tab,selected);
        if(ok) { SfxManager.PlayAscentEquip(); Celebrate(item); }
        else SfxManager.Cue(Fx.Reject);
        message.text=ok ? item.name+" equipped" : "Could not equip this skin. Refresh and try again.";
    }

    void ProgressBar(float fraction,Color accent)
    {
        Art(detail,null,Ink,0,-179,710,10);
        Art(detail,null,accent,-355+355*fraction,-179,710*fraction,10);
    }

    void ViewLocker(Item reward)
    {
        lockerGroup=LockerGroup(reward);
        Show(3,0);
        int target=Array.FindIndex(list,x=>x.id==reward.id);
        if(target>=0) { Select(target); Center(); }
    }

    static string Usage(Item item)
    {
        if(item.Skin && OriginalIndex(item)<0) return "Full character model. Replaces your current skin or tint.";
        if(item.id.StartsWith("mastery-",StringComparison.Ordinal)) return "Equip this crest to show it in the Ascent header";
        if(item.id=="road-150" || item.id.StartsWith("emote-",StringComparison.Ordinal))
            return "Auto-plays at entry and after a rival knockout";
        if(AscentStyle.Pose(item.id)>0) return "Plays in the victory cinematic when you win";
        if(item.id=="road-400") return "Appears where you knock out an opponent";
        if(AscentStyle.Slot(item.id)==1) return "Leaves a ribbon as you move. Watch the screen edges.";
        if(AscentStyle.Slot(item.id)==3) return "Shown in Ascent and beside your name before duels";
        if(item.id=="road-50" || item.id.StartsWith("tint-",StringComparison.Ordinal)) return "Recolors Beard only. Replaces your current skin.";
        return null;
    }

    // The wallet lives above the current shelf. A refresh cancels stale confirmation
    // controls, including when a restore or a new account changes the balance.
    // Collapse towards the source first along the short axis. The controls
    // on a moving panel must never intercept a tap intended for the shelf.
    static System.Collections.IEnumerator Genie(RectTransform panel,Vector3 source,bool closing)
    {
        var group=panel.GetComponent<CanvasGroup>();
        if(!group) group=panel.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts=false;
        Vector3 rest=panel.localPosition;
        Vector3 origin=panel.parent.InverseTransformPoint(source);
        Vector3 scale=panel.localScale;
        bool horizontal=Mathf.Abs(origin.x-rest.x)>Mathf.Abs(origin.y-rest.y);
        for(float t=0;t<1 && panel && GalleryMotion;t+=Time.unscaledDeltaTime/(closing?.20f:.29f))
        {
            float u=closing?1-t:t;
            float along=EZ.EaseOutCubic(u);
            float across=Mathf.SmoothStep(0,1,u);
            panel.localPosition=Vector3.Lerp(origin,rest,along)+Vector3.up*(58*Mathf.Sin(u*Mathf.PI));
            float wide=.08f+.92f*along;
            float narrow=.04f+.96f*across;
            panel.localScale=Vector3.Scale(scale,horizontal?new Vector3(wide,narrow,1):new Vector3(narrow,wide,1));
            group.alpha=Mathf.Clamp01(u*3);
            yield return null;
        }
        if(!panel) yield break;
        if(closing) { Clear(panel); yield break; }
        panel.localPosition=rest;
        panel.localScale=scale;
        group.alpha=1;
        group.blocksRaycasts=true;
    }

    void CloseWallet()
    {
        var closing=wallet;
        wallet=null;
        Show(tab,selected);
        if(closing && Application.isPlaying && GalleryMotion)
        {
            closing.SetAsLastSibling();
            StartCoroutine(Genie(closing,walletLabel.transform.parent.position,true));
        }
        else Clear(closing);
    }

    bool PackOffered(string id) => WalletReady && !busy && !user.review &&
        !(SkinPurchaseManager.I && SkinPurchaseManager.I.PurchaseBusy) &&
        user.storeState!="disabled" && user.storeState!="link" && user.MatchesPack(id) &&
        user.offers!=null && Array.IndexOf(user.offers,id)>=0;

    string PackPrice(string id) => PackOffered(id) ? StorePrice(id) : null;

    string StorePrice(string id)
    {
#if UNITY_EDITOR
        if(AscentClient.EditorExchange!=null) return EditorPackPrice?.Invoke(id);
#endif
#if UNITY_IOS && !UNITY_EDITOR
        var store=SkinPurchaseManager.I;
        return store ? store.AvailablePrice(id) : null;
#else
        return null;
#endif
    }

#if UNITY_EDITOR
    // Disposable PlayMode accounts exercise the controls without contacting StoreKit.
    internal static Func<string,string> EditorPackPrice { get; set; }
#endif

    void OpenWallet()
    {
        if(!overlay) return;
        bool entering=!wallet;
        bool opening=entering && Application.isPlaying && GalleryMotion;
        Vector3 origin=opening ? walletLabel.transform.parent.position : Vector3.zero;
        Clear(wallet);
        page.gameObject.SetActive(false);
        var source=wallet=Box(safe,"EZ Shard wallet",0,0,1540,850);
        if(opening) StartCoroutine(Genie(wallet,origin,false));
        Art(wallet,EZSprites.SoftGlow,new Color(.03f,.31f,.93f,.43f),-316,110,1880,1400);
        Text(wallet,"GET SHARDS",49,Snow,-540,366,432,76,TextAlignmentOptions.Left);
        if(WalletReady) walletLabel=Text(wallet,$"{user.Balance:N0} SHARDS",25,Gold,352,366,410,62,TextAlignmentOptions.Right);
        ButtonAt(wallet,"BACK",670,366,155,61,false,CloseWallet);

        var earn=Art(wallet,EZSprites.Rounded,Panel,-382,-24,730,636).rectTransform;
        Text(earn,"FREE REWARDS",35,Blue,0,255,664,65);
        void Row(int i,string label,string amount,string tip)
        {
            int y=177-i*89;
            Art(earn,EZSprites.Rounded,Ink,0,y,665,82);
            Text(earn,label,22,Snow,-150,y+17,308,38,TextAlignmentOptions.Left);
            Text(earn,amount,23,Gold,150,y+17,310,38,TextAlignmentOptions.Right);
            Text(earn,tip,19,Mist,0,y-17,608,34,TextAlignmentOptions.Left);
        }
        Row(0,"DAILY CAPSULE","10–40 SHARDS","Open a free capsule each day in the shop’s Daily tab.");
        Row(1,"RANKED 1V1","UP TO 9 SHARDS PER GAME","9 for a win, 5 for a loss. First 20 daily, up to 10 per opponent.");
        Row(2,"DAILY MATCH BONUS","+20   →   +10   →   CAPSULE","Match 3 adds a capsule worth 10–100 Shards, win or lose.");
        Row(3,"TROPHY ROAD",$"{catalog.road.Count(x=>x.capsule)} CAPSULES","More dots guarantee more Shards. Eclipse or higher every 5,000.");
        var sunDucker=catalog.Character("sun_ducker");
        Row(4,"ROAD + GOAL CAPSULES","10–500 SHARDS",sunDucker!=null && OwnsOriginal(sunDucker) ?
            "10% chance of a bonus crest until you own all three." :
            "Until owned, 10% chance of a crest and 1% of Sun Ducker.");
        ButtonAt(earn,"VIEW TROPHY ROAD",0,-257,660,62,true,()=>{
            Clear(wallet); wallet=null; Show(0,-1);
        });

        var shop=Art(wallet,EZSprites.Rounded,Panel,382,-24,730,636).rectTransform;
        Text(shop,user.sandboxStore ? "BUY SHARDS (SANDBOX)" : "BUY SHARDS",35,Gold,0,255,660,65);
        var store=SkinPurchaseManager.I;
        bool link=WalletReady && (user.storeState=="link" || (string.IsNullOrEmpty(user.storeState) &&
            FirebaseManager.I && FirebaseManager.I.CurrentUser?.IsAnonymous==true));
        bool changed=false;
        int available=0;
        for(int i=0;i<AscentClient.Packs.Length;i++)
        {
            string pack=AscentClient.Packs[i];
            string price=StorePrice(pack);
            int amount=AscentClient.PackAmounts[i];
            bool vault=amount==AscentClient.VaultShards;
            int y=173-i*94;
            if(vault) Art(shop,EZSprites.Rounded,Gold,0,y,665,88);
            Art(shop,EZSprites.Rounded,vault ? NightBlue : Ink,0,y,vault?659:665,84);
            DrawPack(shop,i,y);
            Text(shop,$"{amount:N0} SHARDS",29,vault?Gold:Snow,-83,y+(vault?12:0),280,43,TextAlignmentOptions.Left);
            if(vault) Text(shop,"SHARD VAULT",17,IceBlue,-83,y-20,280,26,TextAlignmentOptions.Left);
            // Keep the catalog stable while the wallet and StoreKit load independently.
            if(link || !PackOffered(pack) || string.IsNullOrWhiteSpace(price))
            {
                string reason;
                if(busy || (store && store.PurchaseBusy)) reason="CHECKING...";
                else if(!WalletReady) reason="WALLET OFFLINE";
                else if(link) reason="LINK TO BUY";
                else if(user.storeState=="disabled") reason="SALES PAUSED";
                else if(user.review) reason="UNDER REVIEW";
                else if(!user.MatchesPack(pack)) { reason="PACK CHANGED"; changed=true; }
                else if(!PackOffered(pack)) reason="NOT AVAILABLE";
                else reason="PRICE UNAVAILABLE";
                bool quoted=!string.IsNullOrWhiteSpace(price);
                if(quoted) Text(shop,price,23,Snow,185,y+15,244,34);
                Text(shop,reason,19,Mist,185,y-(quoted?16:0),244,32);
                continue;
            }
            available++;
            ButtonAt(shop,"BUY FOR "+price,185,y,244,61,true,()=>{
                if(source && wallet==source && PackPrice(pack)==price) ConfirmPack(pack,price);
            });
        }
        string note;
        if(busy) note="Checking your account and store prices...";
        else if(!WalletReady) note=WalletStatus;
        else if(store && store.PurchaseBusy) note="Checking your purchase...";
        else if(changed) note="Some packs are temporarily unavailable while their Shard amounts update.";
        else if(available>0) note=user.sandboxStore ? "Apple sandbox test. No real charge." : "One-time purchases. Shards are saved to your game account.";
        else if(link) note="Link your guest account to buy Shards.";
        else if(user.storeState=="disabled") note="Shard sales are turned off. You can still earn Shards by playing.";
        else if(Application.platform!=RuntimePlatform.IPhonePlayer) note="Apple purchases are available in the iOS app.";
        else if(user.review) note="Your purchases are under review. Contact support for help.";
        else if(user.offers==null || user.offers.Length==0) note="No Shard packs are available for this account right now.";
        else note="Apple prices have not loaded. Refresh to request them again.";
        if(WalletReady && !busy && store && !link && user.storeState!="disabled")
            foreach(string pack in AscentClient.Packs)
            {
                string status=store.StatusForProduct(pack);
                if(!string.IsNullOrEmpty(status)) { note=status; break; }
            }
        Text(shop,note,21,Mist,0,-189,673,65).textWrappingMode=TextWrappingModes.Normal;
        float refreshX=0,refreshWidth=660;
#if UNITY_IOS && !UNITY_EDITOR
        var account=AscentClient.Uid;
        if(link && !busy && FirebaseManager.I)
        {
            refreshX=170;
            refreshWidth=320;
            ButtonAt(shop,"LINK ACCOUNT",-170,-257,320,62,true,()=>{
                if(source && source==wallet && WalletReady && account==AscentClient.Uid && FirebaseManager.I)
                    FirebaseManager.I.OpenAccount(true);
            });
        }
#endif
        ButtonAt(shop,busy ? "CHECKING..." : "REFRESH",refreshX,-257,refreshWidth,62,false,()=>_=Refresh(true));
        Text(wallet,"Play ranked 1v1 through Find Match. Daily rewards reset at midnight UTC. Practice and 2v2 give no rewards.",
            21,Mist,0,-381,1470,58);
        // Recheck a cached quote once on entry. Rebuilding the open wallet must never loop
        // or start checkout when the server disagrees with the advertised payout.
        if(entering && changed && user.offers?.Length>0) _=Refresh();
    }

    void ConfirmPack(string pack,string price)
    {
        if(!wallet || string.IsNullOrWhiteSpace(price) || PackPrice(pack)!=price) return;
        Clear(wallet);
        var source=wallet=Box(safe,"EZ Confirm Shards",0,0,1540,850);
        var card=Art(wallet,EZSprites.Rounded,Panel,0,0,842,602).rectTransform;
        var account=AscentClient.Uid;
        var snapshot=user;
        int index=Array.IndexOf(AscentClient.Packs,pack);
        int amount=AscentClient.PackAmounts[index];
        if(amount==AscentClient.VaultShards) DrawPack(card,index,211,true);
        else AscentShopArt.Draw(card,AscentShopArt.Design.Shard,Blue,0,212,90,108);
        Text(card,$"{amount:N0} SHARDS",45,Gold,0,112,740,75);
        Text(card,user.sandboxStore ? $"Sandbox test for {price}. No real charge." : $"One-time payment of {price}",28,Snow,0,40,750,62);
        Text(card,$"Your balance     {user.Balance:N0}    →    {user.Balance+amount:N0} Shards",24,Mist,0,-25,750,58);
        ButtonAt(card,"CONTINUE TO APP STORE",0,-120,635,76,true,()=>{
            if(!source || wallet!=source || !source.gameObject.activeSelf) return;
            if(account!=AscentClient.Uid || user!=snapshot || PackPrice(pack)!=price)
            { OpenWallet(); return; }
            OpenWallet();
#if UNITY_EDITOR
            if(AscentClient.EditorExchange!=null) { _=AscentClient.Send("intent",pack); return; }
#endif
            SkinPurchaseManager.I.PurchaseShards(pack,price);
        });
        ButtonAt(card,"CANCEL",0,-214,400,62,false,OpenWallet);
    }

    // Older wallets paid these exact milestones directly. Animate only a verified
    // transition. There is no pending receipt to acknowledge on those builds.
    static int PreviousGrant(int at) => at switch {
        5=>50, 30=>100, 125=>150, 300 or 450=>200, 700=>300,
        >=1250 and <20000 => (at%1000) switch {250=>50,750=>100,_=>0},
        _=>0
    };

    async void CollectRoad(Item item)
    {
        bool capsule=item.capsule || !string.IsNullOrEmpty(item.goal);
        if(!CurrentWallet || !user.Ready(item) || !safe || safe.Find(SealName) || safe.Find(RevealName)) return;
        bool syncing=refreshing is { IsCompleted:false };
        if((!capsule && !WalletReady) || (busy && !(capsule && syncing))) return;
        string account=AscentClient.Uid;
        var current=overlay;
        var before=user;
        var seal=capsule ? OpeningSeal(safe,item.dots) : null;
        if(syncing)
        {
            await refreshing;
            if(!this || !overlay || current!=overlay || account!=AscentClient.Uid) return;
        }
        busy=true;
        if(!capsule) message.text="Collecting "+item.Label+"...";
        bool ok=user.Claimed(item) || await AscentClient.Collect(item.id);
        if(!this) return;
        busy=false;
        if(seal) Clear(seal.rectTransform);
        if(!overlay || current!=overlay || account!=AscentClient.Uid) return;
        bool same=(tab==0 || tab==2) && list[selected]==item;
        Show(tab,selected);
        if(!same && !capsule) return;
        if(!ok || !user.Claimed(item))
        {
            SfxManager.Cue(Fx.Reject);
            message.text=AscentClient.ReadError ?? (capsule
                ? "Couldn’t confirm this opening. Tap OPEN to retry the same capsule."
                : "Couldn’t confirm this reward. Tap COLLECT to retry.");
            message.color=Gold;
            return;
        }
        var drop=user.RoadDrop(item.id);
        if(drop!=null) Reveal(safe,drop,prior:before);
        else if(capsule)
        {
            int grant=PreviousGrant(item.at);
            if(grant>0 && before.token==user.token && user.earned-before.earned==grant &&
                before.paid==user.paid && before.boxes==user.boxes)
                PlayOpening(safe,new AscentProgress.Capsule{id=item.id,shards=grant,tier=item.dots-1},null,before,false);
            else message.text="Already opened on this account.";
        }
        else
        {
            var rewards=new[]{item,Lookup(item.crest)}.Where(x=>x!=null && user.Owns(x.id) && !before.Owns(x.id)).ToArray();
            if(rewards.Length>0) RewardShow(rewards);
            message.text=item.Label+" collected";
        }
        if((!string.IsNullOrEmpty(item.skin) || !string.IsNullOrEmpty(drop?.skin)) && FirebaseManager.I && FirebaseManager.I.IsReady &&
            FirebaseManager.I.CurrentUser?.UserId==account)
        {
            try { await FirebaseManager.I.RefreshSkinDataAsync(); }
            catch(Exception) { if(message) message.text="Reward saved. Refresh to sync your Locker."; }
        }
    }

    async void Commit(string action,Item item)
    {
        if (busy) return;
        if (AscentClient.State == null || AscentClient.State != user) { SfxManager.Cue(Fx.Unavailable); return; }
        if ((action == "buy" || action == "choose") && Have(item)) { SfxManager.Cue(Fx.End); return; }
        string account=AscentClient.Uid;
        busy=true;
        if (action == "buy") SfxManager.Cue(Fx.Pending);
        EZTextRoll.Set(message,action=="equip" ? "Equipping..." : action=="buy" ? "Purchasing..." : "Saving...");
        int before=user.Balance;
        bool ok=action=="clear" ? await AscentClient.Send("unequip",item.id) : await AscentClient.Send(action,item.id,item.amount);
        bool refreshFailed=false;
        if(ok && action=="buy" && OriginalIndex(item)>=0 && account==AscentClient.Uid &&
            FirebaseManager.I && FirebaseManager.I.IsReady && FirebaseManager.I.CurrentUser?.UserId==account)
        {
            try { await FirebaseManager.I.RefreshSkinDataAsync(); }
            catch(Exception) { refreshFailed=true; }
        }
        if(!this) return;
        busy=false;
        if(AscentClient.Uid!=account) { Close(); SyncProgress(); if(AscentClient.Uid!=null) _=Refresh(); return; }
        if(!overlay) return;
        if(ok && action=="choose") ViewLocker(item);
        else Show(tab,selected);
        if(ok && action=="equip" && list.Length>0) Celebrate(item);
        if(ok)
        {
            if(action=="buy" || action=="choose")
            {
                if(Have(item)) RewardShow(new[]{item},Math.Max(0,before-user.Balance));
            }
            else SfxManager.Cue(action == "clear" ? Fx.Remove : ItemSound(item.id));
        }
        else SfxManager.Cue(Fx.Reject);
        EZTextRoll.Set(message,refreshFailed ? "Skin unlocked. Refresh before equipping." :
            ok ? item.name+(action=="clear"?" removed":action=="equip"?" equipped":" added to locker") : "Could not save. Refresh and try again.");
    }
}

internal static class AscentStyle
{
    internal static int Slot(string id)
    {
        if(string.IsNullOrEmpty(id)) return -1;
        if(id=="road-100" || id.StartsWith("trail-",StringComparison.Ordinal)) return 1;
        if(id=="road-150" || id.StartsWith("emote-",StringComparison.Ordinal)) return 2;
        if(id=="road-200" || id.StartsWith("banner-",StringComparison.Ordinal)) return 3;
        return 0;
    }

    internal static Color Tint(string id)
    {
        if(id=="road-50") return new Color(.36f,.49f,.65f);
        if(id=="road-400") return new Color(.35f,1,.95f);
        if(id.StartsWith("road-",StringComparison.Ordinal))
        {
            if(!int.TryParse(id.Substring(5),out int at)) return Color.white;
            return Color.HSVToRGB(Mathf.Repeat(.48f+at*.00037f,1),.61f,1);
        }
        return id[^1] switch {
            '1'=>new Color(.73f,.51f,1), '2'=>new Color(1,.76f,.23f),
            '3'=>new Color(.17f,.87f,.98f), '4'=>new Color(1,.32f,.20f),
            '5'=>new Color(1,.38f,.73f), '6'=>new Color(.37f,1,.65f),
            '7'=>new Color(1,.92f,.67f), _=>new Color(.49f,.56f,1)
        };
    }

    internal static int Pose(string id) => id switch {
        "pose-1"=>1, "pose-2"=>2, "pose-3"=>3, "road-500"=>4, _=>0
    };

    // The shop and the arena sample the same landing, somersault, surf and orbit curves.
    internal static void Victory(int pose,float t,out Vector3 offset,out Quaternion rotation)
    {
        t=Mathf.Clamp01(t);
        float arc=4*t*(1-t), turn=360*Mathf.SmoothStep(0,1,t);
        offset=Vector3.zero;
        rotation=Quaternion.identity;
        switch(pose)
        {
            case 1:
                float leap=Mathf.Clamp01(t*1.42f);
                float recoil=Mathf.Sin(Mathf.Clamp01((t-.704f)*3.5f)*Mathf.PI);
                offset.y=2.6f*leap*(1-leap)-.105f*recoil;
                rotation=Quaternion.Euler(-19*arc+26*recoil,turn,0);
                break;
            case 2:
                offset.y=.72f*arc;
                rotation=Quaternion.Euler(-turn,0,14*arc);
                break;
            case 3:
                float sway=Mathf.Sin(2*Mathf.PI*t);
                offset=new Vector3(.4f*sway,.13f*(1-Mathf.Cos(4*Mathf.PI*t)),0);
                rotation=Quaternion.Euler(0,39*sway,-34*sway);
                break;
            case 4:
                offset=new Vector3(.32f*Mathf.Sin(t*Mathf.PI*2),arc*.36f,.33f*arc);
                rotation=Quaternion.Euler(0,-turn,28*arc);
                break;
        }
    }
}
