using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Item=AscentCatalog.Item;
using Design=AscentShopArt.Design;

public sealed partial class AscentPanel
{
    static readonly string[] MarketSections={"FEATURED","DAILY","SKINS","SUITS","TINTS","EMOTES","TRAILS + POSES","ICONS","BANNERS","SHARDS"};
    const int Departments=2;
    bool Have(Item item) => OriginalIndex(item)>=0?OwnsOriginal(item):user.Owns(item.id);
    bool Complete(AscentCatalog.Bundle set) => Array.TrueForAll(set.items,id=>Have(Lookup(id)));

    void MarketRail(Transform root,int current,Action<int> navigate)
    {
        for(int i=0;i<MarketSections.Length;i++)
        {
            int n=i;
            float y=271-i*62;
            var face=Art(root,EZSprites.Rounded,n==current?Blue:Panel,-671,y,184,54);
            Action(face,()=>navigate(n),true);
            Text(face.transform,MarketSections[i],18,n==current?Ink:Snow,0,0,166,40);
            if(i==1 && WalletReady && user.dailyGift!=null && user.dailyGift.SecondsRemaining>0 && (user.dailyGift.amount==0 || user.ShopDrop!=null))
            {
                var badge=Art(face.transform,EZSprites.Rounded,Gold,65,18,60,22);
                Text(badge.transform,user.ShopDrop==null?"FREE":"SAVED",14,Ink,0,0,56,22);
            }
        }
    }

    void Navigate(int n)
    {
        if(n<Departments) { Market(n); return; }
        if(n==MarketSections.Length-1) { OpenWallet(); return; }
        Show(1,Array.FindIndex(Originals.Concat(catalog.shop).ToArray(),x=>Shelf(x)==n-Departments));
    }

    static IEnumerator Bob(RectTransform obj,float offset,float height)
    {
        var origin=obj.anchoredPosition;
        while(obj && obj.gameObject.activeInHierarchy)
        {
            float angle=Time.unscaledTime*2.1f+offset;
            obj.anchoredPosition=origin+Vector2.up*(height*Mathf.Sin(angle));
            yield return null;
        }
        if(obj) obj.anchoredPosition=origin;
    }

    void Market(int section)
    {
        if(!overlay || busy) return;
        var modal=Curtain(safe,"EZ Supply deck");
        var screen=Box(modal.transform,"EZ Storefront",0,0,1540,850);
        var account=AscentClient.Uid;
        var snapshot=user;
        void Exit() => Clear(modal.rectTransform);
        Text(screen,"SUPPLY DECK",48,Snow,-519,376,482,65,TMPro.TextAlignmentOptions.Left);
        Text(screen,"SWIPE TO BROWSE",21,Mist,-80,376,400,45);
        ButtonAt(screen,$"{user.Balance:N0} SHARDS",435,377,265,56,false,()=>{ Exit(); OpenWallet(); });
        ButtonAt(screen,"BACK",677,377,163,56,false,Exit);
        var view=Art(screen,null,Ink,98,-12,1330,658);
        view.raycastTarget=true;
        view.gameObject.AddComponent<RectMask2D>();
        var strip=view.gameObject.AddComponent<ScrollRect>();
        strip.viewport=view.rectTransform;
        strip.vertical=false;
        strip.scrollSensitivity=80;
        strip.movementType=ScrollRect.MovementType.Clamped;
        strip.decelerationRate=.06f;
        const int width=1330;
        var track=Box(view.transform,"EZ Offers",0,0,width*Departments,650);
        track.anchorMin=track.anchorMax=track.pivot=new Vector2(0,.5f);
        strip.content=track;
        var turn=view.gameObject.AddComponent<SkinCarouselSwipe>();
        var flags=new Image[Departments];
        for(int i=0;i<Departments;i++)
            flags[i]=Art(screen,EZSprites.Rounded,Panel,(i-.5f)*75+95,-387,58,9);
        int started=section;
        void Jump(int n)
        {
            if(n>=Departments) { Exit(); Navigate(n); return; }
            strip.StopMovement();
            track.anchoredPosition=Vector2.left*width*n;
            started=n;
        }
        var rail=Box(screen,"EZ Departments",0,0,1,1);
        int active=-1;
        void Section()
        {
            if(!track || !modal) return;
            int n=Mathf.Clamp(Mathf.RoundToInt(-track.anchoredPosition.x/width),0,Departments-1);
            if(n==active) return;
            active=n;
            foreach(Transform row in rail) Clear((RectTransform)row);
            MarketRail(rail,n,Jump);
            for(int i=0;i<Departments;i++) flags[i].color=i==n?Blue:Panel;
        }
        void Inspect(Item item)
        {
            if(!modal || account!=AscentClient.Uid) return;
            Exit();
            int n=Array.FindIndex(Originals.Concat(catalog.shop).ToArray(),x=>x.id==item.id);
            if(n>=0) Show(1,n);
        }
        var features=new[]{Lookup("sun_ducker"),Lookup("burponaut"),Lookup("flipshred")};
        var sections=new RectTransform[Departments];
        for(int i=0;i<Departments;i++)
        {
            var zone=sections[i]=Box(track,MarketSections[i],width*(i+.5f),0,width,648);
            zone.anchorMin=zone.anchorMax=new Vector2(0,.5f);
            Text(zone,MarketSections[i],39,Snow,-316,277,652,66,TMPro.TextAlignmentOptions.Left);
            Text(zone,i==0?"ORIGINAL SKINS":"RESETS AT 00:00 UTC",22,IceBlue,323,277,627,50,TMPro.TextAlignmentOptions.Right);
        }
        // Only instantiate the models for a visible department. Rebuild if it scrolls back in.
        RectTransform[] display=new RectTransform[Departments];
        IEnumerator Visible()
        {
            float check=0;
            while(modal && modal.isActiveAndEnabled)
            {
                if(Time.unscaledTime>=check)
                {
                    check=Time.unscaledTime+.5f;
                    if(account!=AscentClient.Uid || snapshot!=user) { Exit(); yield break; }
                }
                for(int i=0;i<Departments;i++)
                {
                    bool visible=Mathf.Abs(track.anchoredPosition.x+i*width)<width-1;
                    if(!visible && display[i]) { Clear(display[i]); display[i]=null; }
                    if(!visible || display[i]) continue;
                    var root=display[i]=Box(sections[i],"EZ Department",0,-37,1300,550);
                    if(i==0)
                    {
                        Offer(root,features[0],-365,550);
                        Offer(root,features[1],112,375);
                        Offer(root,features[2],480,304);
                    }
                    else DailyCapsule(root,modal);
                }
                yield return null;
            }
        }
        void Offer(RectTransform root,Item item,float x,float w)
        {
            var face=OfferFace(root,x,w,CardColor(item));
            var card=face.transform;
            Text(card,item.Label.ToUpperInvariant(),w>400?43:32,Snow,0,214,w-37,56);
            Atmosphere(card,item,w,1.8f);
            MerchantModel(card,item,Mathf.Min(w*.8f,260));
            Text(card,"ORIGINAL SKIN",21,IceBlue,0,-161,w-48,40);
            Price(card,Have(item)?WearingOriginal(item)?"EQUIPPED":"OWNED":$"{item.amount:N0} SHARDS",w-44);
            Action(face,()=>Inspect(item));
        }
        // Snap the live scroll to a department. Continue into the catalog from the last panel.
        turn.Initialize(()=>Jump(Math.Max(0,started-1)),()=>Jump(started+1));
        Jump(section);
        Section();
        strip.onValueChanged.AddListener(_=>Section());
        modal.StartCoroutine(Visible());
    }

    static Image OfferFace(RectTransform root,float x,float width,Color tone)
    {
        var card=Art(root,EZSprites.Rounded,tone,x,0,width,548);
        if(GalleryMotion) card.gameObject.AddComponent<EZButtonFX>().Configure(false,null,null,null,Ink,Blue,Blue);
        Art(card.transform,EZSprites.Rounded,NightBlue,0,0,width-8,540);
        AscentShopArt.Draw(card.transform,Design.Card,tone,0,0,width-14,530);
        Art(card.transform,EZSprites.SoftGlow,Color.Lerp(tone,Snow,.15f),0,54,width-20,410);
        for(int i=0;i<6;i++)
        {
            var spark=Art(card.transform,i%2==0?EZSprites.Flare:EZSprites.Dot,i%2==0?Snow:tone,
                (i%2==0?1:-1)*width*(.31f+.03f*(i%3)),i*51-95,14,14);
            if(GalleryMotion) spark.StartCoroutine(Bob(spark.rectTransform,i*1.47f,15));
        }
        return card;
    }

    static void Price(Transform card,string label,float width)
    {
        var plate=Art(card,EZSprites.Rounded,Gold,0,-222,width,61);
        Text(plate.transform,label,26,Ink,0,0,width-22,48);
    }

    static void MerchantModel(Transform root,Item item,float width)
    {
        var model=Model(root,item,0,20,width,width*1.33f);
        model.GetComponent<RawImage>().raycastTarget=false;
        if(GalleryMotion) model.StartCoroutine(Pose());
        IEnumerator Pose()
        {
            while(model && model.gameObject.activeInHierarchy && GalleryMotion)
            {
                for(float t=0;t<1;t+=Time.unscaledDeltaTime)
                {
                    model.Entrance(t,item.id);
                    yield return null;
                }
                model.Entrance(1,item.id);
                yield return new WaitForSecondsRealtime(4.5f);
            }
        }
    }

    void DailyCapsule(RectTransform root,Image modal)
    {
        var snapshot=user;
        var account=AscentClient.Uid;
        var gift=user.dailyGift;
        var drop=user.ShopDrop;
        bool claimed=gift!=null && gift.amount>0 && drop==null;
        var rim=Art(root,EZSprites.Rounded,claimed?Blue:IceBlue,0,0,1280,544);
        var face=Art(rim.transform,EZSprites.Rounded,NightBlue,0,0,1270,534);
        var field=Box(face.transform,"EZ Daily field",-305,0,640,520);
        field.gameObject.AddComponent<RectMask2D>();
        AscentShopArt.Draw(field,Design.Stage,new Color32(28,93,212,255),0,0,640,518);
        Art(field,EZSprites.SoftGlow,Blue,0,0,689,638);
        Art(field,EZSprites.RingThin,EZTheme.WithAlpha(IceBlue,.65f),0,0,454,454);
        Art(field,EZSprites.RingThin,EZTheme.WithAlpha(Blue,.74f),0,0,492,492);
        var motion=GalleryMotion;
        for(int i=0;i<10;i++)
        {
            float a=i*Mathf.PI*.2f;
            var chip=AscentShopArt.Draw(field,i%2==0?Design.Shard:Design.Spark,i%2==0?Gold:Snow,
                248*Mathf.Cos(a),214*Mathf.Sin(a),i%2==0?32:18,i%2==0?39:18);
            chip.localRotation=Quaternion.Euler(0,0,Mathf.Cos(a)*20);
            if(motion) face.StartCoroutine(Bob(chip,i*2,10));
        }
        var model=Box(field,"EZ Daily core",0,0,449,449).gameObject.AddComponent<SkinPreview3D>();
        model.BuildReactor(8);
        face.StartCoroutine(Idle());
        IEnumerator Idle()
        {
            while(model && model.isActiveAndEnabled)
            {
                float t=Time.unscaledTime;
                model.Charge(t,.16f,0,0,Vector2.zero,claimed?Blue:Color.Lerp(Blue,IceBlue,motion?.5f+.45f*Mathf.Sin(t*2):.5f),motion);
                if(!motion) yield break;
                yield return null;
            }
        }
        const int x=318;
        var badge=Art(face.transform,EZSprites.Rounded,claimed?Selected:IceBlue,x,192,316,46);
        Text(badge.transform,claimed?"CLAIMED":drop!=null?"SAVED":"FREE EVERY DAY",23,claimed?Snow:Ink,0,0,298,41);
        Text(face.transform,"DAILY CAPSULE",62,Snow,x,108,584,88);
        Text(face.transform,claimed?$"+{gift.amount} SHARDS":"10–40 SHARDS",47,Gold,x,23,569,67);
        var hint=Text(face.transform,drop!=null?"Your reward is saved. Finish opening it.":
            claimed?"Added to your wallet":"Open once a day for a random Shard reward.",23,Mist,x,-49,584,55);
        var clock=Text(face.transform,"Resets at 00:00 UTC",21,IceBlue,x,-215,581,39);
        bool available=CurrentWallet && gift!=null && !string.IsNullOrEmpty(gift.id);
        if(!available)
            hint.text=WalletReady?"Daily rewards need an updated wallet.":WalletStatus;
        var action=ButtonAt(face.transform,!available?"REFRESH":"OPEN",
            x,-138,481,78,true,()=>{
                if(account==AscentClient.Uid && (snapshot==user || gift?.id==user.dailyGift?.id)) ClaimDaily(modal);
            });
        action.fontSizeMax=30;
        if(claimed)
        {
            var check=Art(face.transform,EZSprites.Disc,IceBlue,x,-135,75,75);
            AscentShopArt.Draw(check.transform,Design.Check,Ink,0,0,44,44);
            check.transform.SetSiblingIndex(action.transform.parent.GetSiblingIndex());
        }
        if(available)
        {
            action.transform.parent.gameObject.SetActive(!claimed);
            face.StartCoroutine(Countdown());
        }
        IEnumerator Countdown()
        {
            var wait=new WaitForSecondsRealtime(1);
            while(clock)
            {
                int remaining=gift.SecondsRemaining;
                if(remaining==0)
                {
                    clock.text="A new day has started";
                    action.text="REFRESH DAILY";
                    action.transform.parent.gameObject.SetActive(true);
                    yield break;
                }
                clock.text=(claimed?"Next capsule in ":"Resets in ")+$"{remaining/3600:00}:{remaining/60%60:00}:{remaining%60:00}";
                yield return wait;
            }
        }
    }

    async void ClaimDaily(Image modal)
    {
        if(busy || !modal || !modal.isActiveAndEnabled || !overlay) return;
        var account=AscentClient.Uid;
        var parent=safe;
        var prior=user;
        var gift=prior.dailyGift;
        var pending=prior.ShopDrop;
        bool current=CurrentWallet && gift!=null && !string.IsNullOrEmpty(gift.id) && gift.SecondsRemaining>0;
        Clear(modal.rectTransform);
        void ReturnToDaily()
        {
            if(this && parent && parent==safe && overlay && account==AscentClient.Uid) Market(1);
        }
        if(current && pending!=null) { Reveal(parent,pending,ReturnToDaily); return; }
        bool collect=current && gift.amount==0;
        busy=true;
        var blocker=collect ? OpeningSeal(parent,1) : Curtain(parent,"EZ Daily request");
        if(!collect) Text(blocker.transform,"CHECKING DAILY REWARD...",38,IceBlue,0,0,1200,80);
        bool ok=collect ? await AscentClient.Collect(gift.id) : await AscentClient.Send();
        if(!this) return;
        busy=false;
        if(blocker) Clear(blocker.rectTransform);
        if(!parent || parent!=safe || account!=AscentClient.Uid || !overlay) return;
        if(ok) offline=false;
        Show(tab,selected);
        if(!ok)
        {
            message.text=AscentClient.ReadError ?? "Daily capsule unavailable. Check the current day and try again.";
            return;
        }
        var saved=collect ? Array.Find(user.pending,c=>c.id==gift.id) : null;
        if(saved!=null) Reveal(parent,saved,ReturnToDaily,prior);
        else ReturnToDaily();
    }

}
