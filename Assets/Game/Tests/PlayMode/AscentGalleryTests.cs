#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// The runtime assembly is predefined. Exercise its actual controls through the same seam as AscentPlayTests.
public sealed class AscentGalleryTests
{
    const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Static;
    static Type Runtime(string name)=>Type.GetType(name+", Assembly-CSharp",true);
    static readonly Type Label=Type.GetType("TMPro.TMP_Text, Unity.TextMeshPro",true);
    static readonly Type Button=Type.GetType("UnityEngine.UI.Button, UnityEngine.UI",true);
    static string Text(Component label)=>(string)Label.GetProperty("text").GetValue(label);
    static Component Named(Component root,string name)=>root.GetComponentsInChildren<Transform>().First(x=>x.name==name);

    static void Tap(Component button)
    {
        Assert.IsTrue(button);
        ((UnityEngine.Events.UnityEvent)Button.GetProperty("onClick").GetValue(button)).Invoke();
    }

    static void Tap(Component panel,string caption)
    {
        var label=panel.GetComponentsInChildren(Label).FirstOrDefault(x=>Text(x)==caption);
        Assert.IsTrue(label,"Missing "+caption);
        Tap(label.GetComponentInParent(Button));
    }

    static Component DetailButton(Component view,string caption)
    {
        var cards=Named(view,"EZ Cards").transform;
        return view.GetComponentsInChildren(Label).SingleOrDefault(x=>Text(x)==caption &&
            !x.transform.IsChildOf(cards))?.GetComponentInParent(Button);
    }

    internal static IEnumerator CenterSkin(Component view,string name,bool tap=true)
    {
        var grid=Named(view,"EZ Cards");
        if(tap) Tap(grid,name);
        float timeout=Time.realtimeSinceStartup+3;
        RectTransform Center()=>(RectTransform)grid.GetComponentsInChildren(Label)
            .Single(x=>Text(x)==name).transform.parent.parent;
        while(Mathf.Abs(Center().anchoredPosition.x)>.01f && Time.realtimeSinceStartup<timeout)
            yield return null;
        var center=Center();
        Assert.AreEqual(0,center.anchoredPosition.x,.01f,name);
        Assert.AreEqual(3,grid.transform.childCount);
        foreach(Transform card in grid.transform)
            if(card!=center) Assert.Greater(center.localScale.x,card.localScale.x,name);
        string Texture(Component preview)=>((RenderTexture)Runtime("SkinPreview3D")
            .GetField("texture",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(preview)).name;
        var hero=Named(view,"EZ Preview").GetComponent(Runtime("SkinPreview3D"));
        Assert.AreEqual(Texture(center.GetComponentInChildren(Runtime("SkinPreview3D"))),Texture(hero),name);
    }

    static IEnumerator Capture(string name)
    {
        string folder=Environment.GetEnvironmentVariable("ASCENT_SHOTS");
        if(string.IsNullOrEmpty(folder)) yield break;
        yield return new WaitForSecondsRealtime(.38f);
        ScreenCapture.CaptureScreenshot(Path.Combine(folder,"Shop-"+name+".png"));
        yield return null;
    }

    [UnityTest]
    public IEnumerator DailyRequiresServerOfferRefreshesOnRolloverAndAnimatesOneCredit()
    {
        var client=Runtime("AscentClient");
        var exchange=client.GetProperty("EditorExchange",Hidden);
        var owner=client.GetField("owner",Hidden);
        var state=client.GetField("state",Hidden);
        object oldExchange=exchange.GetValue(null),oldOwner=owner.GetValue(null),oldState=state.GetValue(null);
        var panel=Runtime("AscentPanel");
        var root=new GameObject("Daily wallet",typeof(RectTransform),typeof(Canvas));
        if(!UnityEngine.Object.FindFirstObjectByType<AudioListener>()) root.AddComponent<AudioListener>();
        root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        int credits=0,done=0,day=0;
        const string key="DailyCapsule20261227-0";
        Func<string,string> reply=json=>{
            if(json.Contains("\"action\":\"collect\""))
            {
                StringAssert.Contains(key,json);
                credits++;
                return "{}"; // Lost response. The recovery read must resume this exact gift.
            }
            else if(json.Contains("\"action\":\"opened\"")) done++;
            else StringAssert.Contains("\"action\":\"read\"",json);
            string offer=day==0?"":day==1?
                ",\"dailyGift\":{\"id\":\"DailyCapsule20261226-0\",\"amount\":10,\"secondsLeft\":0}":
                ",\"dailyGift\":{\"id\":\""+key+"\",\"amount\":"+(credits*37)+",\"secondsLeft\":39595}";
            return "{\"token\":\"daily\",\"remaining\":[5,3,1,1],\"earned\":"+(1000+credits*37)+",\"owned\":[]"+
                offer+",\"pending\":["+(credits>0 && done==0?"{\"id\":\""+key+"\",\"shards\":37,\"tier\":0}":"")+"]}";
        };
        try
        {
            exchange.SetValue(null,reply);
            panel.GetMethod("Install").Invoke(null,new object[]{root.transform});
            var view=root.GetComponentInChildren(panel);
            panel.GetMethod("Open").Invoke(view,null);
            Tap(view,"SHOP");
            Tap(view,"DAILY");
            var deck=Named(view,"EZ Supply deck");
            CollectionAssert.DoesNotContain(deck.GetComponentsInChildren(Label).Select(Text),"OPEN");
            day=1;
            Tap(deck,"REFRESH");
            yield return null;
            deck=Named(view,"EZ Supply deck");
            day=2;
            Tap(deck,"REFRESH DAILY");
            yield return null;
            deck=Named(view,"EZ Supply deck");
            Assert.AreEqual(0,credits);
            yield return Capture("Daily-Ready");
            Tap(deck,"OPEN");
            yield return null;
            Assert.AreEqual(1,credits);
            Assert.AreEqual(0,done);
            var opening=Named(view,"EZ Capsule reveal");
            yield return Capture("Daily-New");
            foreach(var dir in new[]{Vector2.right,Vector2.up,Vector2.left})
            {
                AscentPlayTests.Swipe(view,dir*160);
                yield return new WaitForSecondsRealtime(.22f);
            }
            float until=Time.realtimeSinceStartup+7;
            while(Time.realtimeSinceStartup<until && !opening.GetComponentsInChildren(Label).Any(x=>Text(x)=="DONE")) yield return null;
            CollectionAssert.Contains(opening.GetComponentsInChildren(Label).Select(Text),"+37 SHARDS");
            yield return new WaitForSecondsRealtime(1.24f);
            CollectionAssert.Contains(opening.GetComponentsInChildren(Label).Select(Text),"1,037 SHARDS");
            Tap(opening,"DONE");
            yield return null;
            deck=Named(view,"EZ Supply deck");
            CollectionAssert.Contains(deck.GetComponentsInChildren(Label).Select(Text),"CLAIMED");
            CollectionAssert.DoesNotContain(deck.GetComponentsInChildren(Label).Select(Text),"OPEN");
            Assert.AreEqual(1,credits);
            Assert.AreEqual(1,done);
            yield return Capture("Daily-Finished");
        }
        finally
        {
            root.SetActive(false);
            UnityEngine.Object.Destroy(root);
            exchange.SetValue(null,oldExchange);
            owner.SetValue(null,oldOwner);
            state.SetValue(null,oldState);
        }
    }


    [UnityTest]
    public IEnumerator DailyCapsuleResumesOnceWithFeaturesAndReadOnlyHistory()
    {
        var client=Runtime("AscentClient");
        var exchange=client.GetProperty("EditorExchange",Hidden);
        var owner=client.GetField("owner",Hidden);
        var state=client.GetField("state",Hidden);
        var panel=Runtime("AscentPanel");
        object oldExchange=exchange.GetValue(null),oldOwner=owner.GetValue(null),oldState=state.GetValue(null);
        var root=new GameObject("Storefront fixture",typeof(RectTransform),typeof(Canvas));
        if(!UnityEngine.Object.FindFirstObjectByType<AudioListener>()) root.AddComponent<AudioListener>();
        root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        int writes=0;
        bool claimed=false,opened=false;
        const string gift="DailyCapsule20261226-0";
        Func<string,string> reply=request=>{
            if(!request.Contains("\"action\":\"read\""))
            {
                writes++;
                StringAssert.Contains(gift,request);
                if(request.Contains("\"action\":\"collect\"")) claimed=true;
                else if(request.Contains("\"action\":\"opened\"")) opened=true;
                else Assert.Fail(request);
            }
            return "{\"token\":\"fixture\",\"remaining\":[5,3,1,1],\"earned\":"+(claimed?7028:7000)+
                ",\"owned\":[\"trail-2\",\"road-400\"],\"recent\":[\"trail-2\",\"road-400\",\"turtle\"],"+
                "\"dailyGift\":{\"id\":\""+gift+"\",\"amount\":"+(claimed?28:0)+",\"secondsLeft\":5332},"+
                "\"pending\":["+(claimed&&!opened?"{\"id\":\""+gift+"\",\"tier\":0,\"shards\":28}":"")+"]}";
        };
        exchange.SetValue(null,reply);

        try
        {
            panel.GetMethod("Install").Invoke(null,new object[]{root.transform});
            var view=root.GetComponentInChildren(panel);
            panel.GetMethod("Open").Invoke(view,null);
            string[] Labels(Component c)=>c.GetComponentsInChildren(Label).Select(Text).ToArray();
            Tap(view,"SHOP");
            CollectionAssert.DoesNotContain(Labels(view),"TRY");
            Tap(view,"FEATURES");
            Assert.IsTrue(Named(view,"EZ Skin features"));
            Tap(view,"FEATURES");
            Tap(view,"FEATURED");
            var store=Named(view,"EZ Supply deck");
            yield return new WaitForSecondsRealtime(.62f);
            yield return Capture("Featured");
            Assert.AreEqual(3,store.GetComponentsInChildren(Runtime("SkinPreview3D")).Length);
            var swipe=store.GetComponentInChildren(Runtime("SkinCarouselSwipe"));
            swipe.GetType().GetMethod("SwipeFromPreview").Invoke(swipe,new object[]{-112f});
            yield return null;
            yield return null;
            CollectionAssert.DoesNotContain(Labels(store),"COLLECTIONS");
            CollectionAssert.DoesNotContain(Labels(store),"TAP TO REVEAL");
            CollectionAssert.Contains(Labels(store),"10–40 SHARDS");
            Assert.IsTrue(Labels(store).Any(x=>x.StartsWith("Resets in ")));
            yield return Capture("Free-Capsule");
            var claim=store.GetComponentsInChildren(Label).Single(x=>Text(x)=="OPEN").GetComponentInParent(Button);
            Tap(claim); Tap(claim);
            Assert.AreEqual(1,writes);
            CollectionAssert.Contains(Labels(view),"SWIPE RIGHT");
            panel.GetMethod("Close",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,null);
            yield return null;
            panel.GetMethod("Open").Invoke(view,null);
            Tap(view,"SHOP");
            Tap(view,"DAILY");
            store=Named(view,"EZ Supply deck");
            CollectionAssert.Contains(Labels(store),"SAVED");
            Tap(store,"OPEN");
            yield return null;
            Assert.AreEqual(1,writes);
            yield return Capture("Daily-Seal");
            foreach(var dir in new[]{Vector2.right,Vector2.up,Vector2.left})
            {
                AscentPlayTests.Swipe(view,dir*162);
                yield return new WaitForSecondsRealtime(.22f);
            }
            CollectionAssert.Contains(Labels(view),"SHARD SURGE");
            yield return Capture("Daily-Surge");
            float timeout=Time.realtimeSinceStartup+6;
            while(!Labels(view).Contains("DONE") && Time.realtimeSinceStartup<timeout) yield return null;
            CollectionAssert.Contains(Labels(view),"+28 SHARDS");
            CollectionAssert.Contains(Labels(view),"DAILY SHARDS");
            CollectionAssert.Contains(Labels(view),"7,028 SHARDS");
            Assert.IsTrue(Named(view,"EZ Daily crystals"));
            Assert.AreEqual(1,writes);
            yield return Capture("Daily-Reward");
            Tap(view,"DONE");
            yield return null;
            store=Named(view,"EZ Supply deck");
            CollectionAssert.Contains(Labels(store),"CLAIMED");
            Assert.IsTrue(Labels(store).Any(x=>x.StartsWith("Next capsule in ")));
            CollectionAssert.Contains(Labels(store),"+28 SHARDS");
            CollectionAssert.DoesNotContain(Labels(store),"FREE");
            CollectionAssert.DoesNotContain(Labels(store),"OPEN");
            Assert.AreEqual(2,writes);
            yield return Capture("Daily-Claimed");
            CollectionAssert.DoesNotContain(Labels(store),"SUITS");
            Tap(Named(store,"EZ Departments"),"TINTS");
            CollectionAssert.Contains(Labels(view),"Recolors Beard only. Replaces your current skin.");
            yield return Capture("Beard-Tint");
            CollectionAssert.DoesNotContain(Labels(view),"COLLECTIONS");

            Tap(view,"LOCKER");
            Tap(view,"HISTORY");
            var archive=Named(view,"EZ History");
            Assert.AreEqual(3,archive.GetComponentsInChildren(Button).Length,"Unowned entries must never replay");
            yield return Capture("History");
            var replay=archive.GetComponentsInChildren(Button)[1];
            Tap(replay);
            var slide=Named(view,"EZ Replay");
            CollectionAssert.Contains(Labels(slide),"LOCKER REPLAY");
            CollectionAssert.DoesNotContain(Labels(slide),"EQUIP NOW");
            Tap(slide,"DONE");
            Assert.AreEqual(2,writes);
            Tap(archive,"BACK");
            Tap(view,"KNOCKOUTS");
            CollectionAssert.DoesNotContain(Labels(view),"TRY");
            Assert.AreEqual(2,writes);
        }
        finally
        {
            root.SetActive(false);
            UnityEngine.Object.Destroy(root);
            exchange.SetValue(null,oldExchange);
            owner.SetValue(null,oldOwner);
            state.SetValue(null,oldState);
        }
    }

    [UnityTest]
    public IEnumerator AllAscentCuesLoadAndPlayAtIndependentPitch()
    {
        var root=new GameObject("Audio fixture",typeof(RectTransform));
        if(!UnityEngine.Object.FindFirstObjectByType<AudioListener>()) root.AddComponent<AudioListener>();
        var cue=Runtime("AscentPanel").GetMethod("Cue",Hidden);
        try
        {
            foreach(string key in "Arrival Swipe Lock Motor Charge Split Collapse Shards Crest Flourish Hum Confirm Ion Prism Nova Eclipse Supernova Singularity".Split(' '))
            {
                var clip=Resources.Load<AudioClip>("Boundary/Ascent"+key);
                Assert.IsTrue(clip,key);
                Assert.That(clip.length,Is.InRange(.06f,2.5f),key);
                cue.Invoke(null,new object[]{root.transform,key,.2f,1.07f});
                var source=root.transform.Find("Ascent "+key).GetComponent<AudioSource>();
                Assert.AreSame(clip,source.clip);
                Assert.AreEqual(1.07f,source.pitch,.01f);
                Assert.IsTrue(source.isPlaying,key);
                source.Stop();
                yield return null;
            }
        }
        finally { UnityEngine.Object.Destroy(root); }
    }

    [UnityTest]
    public IEnumerator ShardWalletShowsEarningsChecksPriceAndSendsOnlyOneIntent()
    {
        var client=Runtime("AscentClient");
        var exchange=client.GetProperty("EditorExchange",Hidden);
        var owner=client.GetField("owner",Hidden);
        var state=client.GetField("state",Hidden);
        var panel=Runtime("AscentPanel");
        var prices=panel.GetProperty("EditorPackPrice",Hidden);
        object oldExchange=exchange.GetValue(null),oldOwner=owner.GetValue(null),oldState=state.GetValue(null);
        object oldPrices=prices.GetValue(null);
        var root=new GameObject("Wallet fixture",typeof(RectTransform),typeof(Canvas));
        if(!UnityEngine.Object.FindFirstObjectByType<AudioListener>()) root.AddComponent<AudioListener>();
        root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        int writes=0,paid=0;
        bool enabled=false,limited=false,smallOnly=false,legacy=true;
        const string big="com.alvin.entropy.shards.5300";
        const string vault="com.alvin.entropy.shards.25000";
        string small="$0.49",large=null,lastIntent=null;
        Func<string,string> price=id=>id==vault ? large : id.EndsWith(".500") ? small : id.EndsWith(".2600") ? "$2.49" : "$4.99";
        Func<string,string> reply=request=>{
            if(!request.Contains("\"action\":\"read\""))
            {
                writes++;
                lastIntent=request;
                Assert.IsTrue(request.Contains("\"action\":\"intent\""));
            }
            string offers=!enabled ? "[]" : smallOnly ? "[\"com.alvin.entropy.shards.500\"]" :
                limited ? "[\"com.alvin.entropy.shards.500\",\"com.alvin.entropy.shards.2600\"]" :
                "[\"com.alvin.entropy.shards.500\",\"com.alvin.entropy.shards.2600\",\""+big+"\",\""+vault+"\"]";
            string payouts=legacy ? "" : "\"packAmounts\":[500,2800,6000,32000],";
            return "{"+payouts+"\"sandboxStore\":"+ (enabled ? "true" : "false") +",\"token\":\"fixture\",\"remaining\":[5,3,1,1],\"owned\":[],\"earned\":830,\"paid\":"+paid+",\"offers\":"+offers+"}";
        };
        try
        {
            exchange.SetValue(null,reply);
            prices.SetValue(null,price);
            panel.GetMethod("Install").Invoke(null,new object[]{root.transform});
            var view=root.GetComponentInChildren(panel);
            panel.GetMethod("Open").Invoke(view,null);
            Tap(view,"SHOP");
            foreach(var name in new[]{"EMBER","NOVA","SOLMOLT"}) yield return CenterSkin(view,name);
            Tap(view,"GET SHARDS");
            string[] Labels()=>view.GetComponentsInChildren(Label).Select(Text).ToArray();
            CollectionAssert.Contains(Labels(),"FREE REWARDS");
            CollectionAssert.Contains(Labels(),"BUY SHARDS");
            CollectionAssert.DoesNotContain(Labels(),"UNAVAILABLE");
            CollectionAssert.Contains(Labels(),"UP TO 9 SHARDS PER GAME");
            CollectionAssert.Contains(Labels(),"Match 3 adds a capsule worth 10–100 Shards, win or lose.");
            CollectionAssert.Contains(Labels(),"ROAD + GOAL CAPSULES");
            CollectionAssert.Contains(Labels(),"10–500 SHARDS");
            CollectionAssert.Contains(Labels(),"10–40 SHARDS");
            foreach(var pack in new[]{"500 SHARDS","2,800 SHARDS","6,000 SHARDS","32,000 SHARDS"})
                Assert.AreEqual(1,Labels().Count(s=>s==pack),pack);
            Assert.IsFalse(Labels().Any(s=>s.StartsWith("BUY FOR ")));
            yield return Capture("Wallet-Offline");
            enabled=true;
            Tap(view,"REFRESH");
            yield return null;
            CollectionAssert.DoesNotContain(Labels(),"REFRESH OFFER");
            Assert.AreEqual(3,Labels().Count(x=>x=="PACK CHANGED"));
            CollectionAssert.Contains(Labels(),"BUY FOR $0.49");
            Assert.AreEqual(1,Labels().Count(x=>x.StartsWith("BUY FOR ")));
            Tap(view,"BACK");
            yield return new WaitForSecondsRealtime(.35f);
            legacy=false;
            Tap(view,"GET SHARDS");
            yield return null;
            Assert.AreEqual(0,writes,"Reopening a stale wallet can read new payouts but must not buy a pack");
            CollectionAssert.DoesNotContain(Labels(),"PACK CHANGED");
            CollectionAssert.Contains(Labels(),"BUY FOR $4.99");
            CollectionAssert.Contains(Labels(),"BUY FOR $2.49");
            CollectionAssert.Contains(Labels(),"BUY SHARDS (SANDBOX)");
            CollectionAssert.Contains(Labels(),"32,000 SHARDS");
            CollectionAssert.Contains(Labels(),"PRICE UNAVAILABLE");
            Assert.AreEqual(3,Labels().Count(x=>x.StartsWith("BUY FOR ")));
            large="$19.99";
            limited=true;
            Tap(view,"REFRESH");
            yield return null;
            foreach(var label in new[]{"6,000 SHARDS","32,000 SHARDS","$4.99","$19.99"})
                CollectionAssert.Contains(Labels(),label);
            Assert.AreEqual(2,Labels().Count(x=>x=="NOT AVAILABLE"));
            CollectionAssert.Contains(Labels(),"BUY FOR $0.49");
            CollectionAssert.Contains(Labels(),"BUY FOR $2.49");
            Assert.AreEqual(2,Labels().Count(x=>x.StartsWith("BUY FOR ")));
            limited=false;
            Tap(view,"REFRESH");
            yield return null;
            Assert.AreEqual(4,Labels().Count(x=>x.StartsWith("BUY FOR ")));
            CollectionAssert.Contains(Labels(),"32,000 SHARDS");
            CollectionAssert.Contains(Labels(),"BUY FOR $19.99");
            Assert.IsFalse(Labels().Any(s=>s.Contains("/")));
            yield return Capture("Wallet");
            Tap(view,"BUY FOR $19.99");
            Assert.IsTrue(Labels().Any(x=>x.Contains("32,830 Shards")));
            Assert.IsTrue(Labels().Any(x=>x.Contains("$19.99") && x.Contains("No real charge")));
            yield return Capture("Vault-Confirm");
            Tap(view,"CANCEL");
            Tap(view,"BUY FOR $0.49");
            Assert.IsTrue(Labels().Any(s=>s.Contains("1,330 Shards")));
            Assert.IsTrue(Labels().Any(s=>s.Contains("No real charge")));
            yield return Capture("Wallet-Confirm");
            Tap(view,"CANCEL");
            Assert.AreEqual(0,writes);
            Tap(view,"BUY FOR $0.49");
            small="$0.59";
            Tap(view,"CONTINUE TO APP STORE");
            Assert.AreEqual(0,writes,"Amount changed during checkout");
            Tap(view,"BUY FOR $0.59");
            var prior=owner.GetValue(null);
            owner.SetValue(null,"other-account");
            Tap(view,"CONTINUE TO APP STORE");
            Assert.AreEqual(0,writes,"An account change must invalidate a previous confirmation");
            CollectionAssert.DoesNotContain(Labels(),"BALANCE UNAVAILABLE");
            Assert.IsFalse(Labels().Any(x=>x.StartsWith("BUY FOR ")));
            owner.SetValue(null,prior);
            small="$0.49";
            Tap(view,"REFRESH");
            Tap(view,"BUY FOR $0.49");
            var pay=view.GetComponentsInChildren(Label).Single(x=>Text(x)=="CONTINUE TO APP STORE").GetComponentInParent(Button);
            Tap(pay); Tap(pay);
            Assert.AreEqual(1,writes);
            StringAssert.Contains("com.alvin.entropy.shards.500",lastIntent);
            // A partial catalog must never become permission to buy a missing product.
            smallOnly=true;
            Tap(view,"REFRESH");
            yield return null;
            CollectionAssert.Contains(Labels(),"2,800 SHARDS");
            CollectionAssert.Contains(Labels(),"$2.49");
            CollectionAssert.DoesNotContain(Labels(),"BUY FOR $2.49");
            Assert.AreEqual(3,Labels().Count(x=>x=="NOT AVAILABLE"));
            smallOnly=false;
            paid=500;
            foreach(var pack in new[]{"$0.49","$2.49","$4.99","$19.99"})
            {
                Tap(view,"REFRESH");
                yield return null;
                Assert.AreEqual(4,Labels().Count(x=>x.StartsWith("BUY FOR ")));
                CollectionAssert.Contains(Labels(),"BUY FOR "+pack);
            }
            Assert.AreEqual(1,writes,"Refresh must not send another intent");
            Tap(view,"BUY FOR $2.49");
            Assert.IsTrue(Labels().Any(x=>x.Contains("4,130 Shards")));
            Tap(view,"CONTINUE TO APP STORE");
            Assert.AreEqual(2,writes);
            StringAssert.Contains("com.alvin.entropy.shards.2600",lastIntent);
            Tap(view,"BUY FOR $4.99");
            Assert.IsTrue(Labels().Any(x=>x.Contains("7,330 Shards")));
            Tap(view,"CONTINUE TO APP STORE");
            Assert.AreEqual(3,writes);
            StringAssert.Contains(big,lastIntent);
            Tap(view,"BUY FOR $19.99");
            pay=view.GetComponentsInChildren(Label).Single(x=>Text(x)=="CONTINUE TO APP STORE").GetComponentInParent(Button);
            Tap(pay); Tap(pay);
            Assert.AreEqual(4,writes);
            StringAssert.Contains(vault,lastIntent);
            Tap(view,"BACK");
            Assert.IsTrue(Labels().Any(x=>x.Contains("Shards now or free at 50,000 trophies")));
            Tap(view,"GET SHARDS");
            Tap(view,"VIEW TROPHY ROAD");
            CollectionAssert.Contains(Labels(),"NEXT REWARD");
            Assert.AreEqual(4,writes);
        }
        finally
        {
            root.SetActive(false);
            UnityEngine.Object.Destroy(root);
            prices.SetValue(null,oldPrices);
            exchange.SetValue(null,oldExchange);
            owner.SetValue(null,oldOwner);
            state.SetValue(null,oldState);
        }
    }

    [UnityTest]
    public IEnumerator RestoreScreenExplainsAccountUnlocksAndReturnsToSettings()
    {
        var root = new GameObject("Purchase settings",typeof(RectTransform),typeof(Canvas));
        var options = new GameObject("Test options",typeof(RectTransform));
        options.transform.SetParent(root.transform,false);
        try
        {
            var panel = root.AddComponent(Runtime("OtherInformationUI"));
            Runtime("OtherInformationUI").GetMethod("Build",BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(panel,new object[]{options});
            Tap(panel,"OTHER INFORMATION");
            yield return null;
            var labels = panel.GetComponentsInChildren(Label).Select(Text).ToArray();
            CollectionAssert.Contains(labels,"RESTORE PURCHASES");
            Assert.IsTrue(labels.Any(x=>x.Contains("bought directly") && x.Contains("game account")));
            Tap(panel,"BACK");
            Assert.IsTrue(options.activeSelf);
        }
        finally { UnityEngine.Object.Destroy(root); }
    }

    [UnityTest]
    public IEnumerator CardsMatchCatalogAndRoadShortcutFollowsOwnership()
    {
        var client=Runtime("AscentClient");
        var exchange=client.GetProperty("EditorExchange",Hidden);
        var owner=client.GetField("owner",Hidden);
        var state=client.GetField("state",Hidden);
        object oldExchange=exchange.GetValue(null),oldOwner=owner.GetValue(null),oldState=state.GetValue(null);
        var root=new GameObject("Shop simulation",typeof(RectTransform),typeof(Canvas));
        if(!UnityEngine.Object.FindFirstObjectByType<AudioListener>()) root.AddComponent<AudioListener>();
        var sound=Runtime("SfxManager");
        var mixer=(Component)sound.GetProperty("I").GetValue(null);
        if(!mixer) mixer=root.AddComponent(sound);
        root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        string owned="[]";
        int writes=0,balance=8330;
        int oldMotion=PlayerPrefs.GetInt("ascent.motion",-1);
        string purchase=null;
        Func<string,string> reply=request=>{
            if(!request.Contains("\"action\":\"read\""))
            {
                writes++;
                purchase=request;
                if(request.Contains("\"action\":\"buy\"") && request.Contains("\"id\":\"sun_ducker\"") &&
                    request.Contains("\"price\":7500") && balance>=7500)
                {
                    balance-=7500;
                    owned="[\"turtle\",\"sun_ducker\"]";
                }
            }
            return "{\"token\":\"local\",\"remaining\":[5,3,1,1],\"earned\":"+balance+",\"trophies\":19100,\"owned\":"+owned+"}";
        };
        try
        {
            PlayerPrefs.SetInt("ascent.motion",1);
            exchange.SetValue(null,reply);
            var panel=Runtime("AscentPanel");
            panel.GetMethod("Install").Invoke(null,new object[]{root.transform});
            var view=root.GetComponentInChildren(panel);
            panel.GetMethod("Open").Invoke(view,null);
            Tap(view,"SHOP");
            var catalog=Runtime("AscentCatalog");
            var skins=(Array)catalog.GetField("skins").GetValue(catalog.GetMethod("Load").Invoke(null,null));
            Assert.IsFalse(view.GetComponentsInChildren(Label).Select(Text).Any(x=>x=="PREV" || x=="NEXT"));
            for(int i=0;i<skins.Length;i++)
            {
                var grid=Named(view,"EZ Cards");
                var skin=skins.GetValue(i);
                var type=skin.GetType();
                int price=(int)type.GetField("amount").GetValue(skin);
                int at=(int)type.GetField("at").GetValue(skin);
                string name=((string)type.GetField("name").GetValue(skin)).ToUpperInvariant();
                var card=grid.GetComponentsInChildren(Label).Single(x=>Text(x)==name).transform.parent;
                var tags=card.GetComponentsInChildren(Label).Select(Text).ToArray();
                if(price>0) CollectionAssert.Contains(tags,$"{price:N0} SHARDS",name);
                if(name!="BEARD") Assert.Greater(price,0,name);
                if(at>0) CollectionAssert.Contains(tags,$"FREE AT {at:N0} T",name);
                yield return CenterSkin(view,name,i>0);
                yield return null;
                yield return null;
                var portraits=grid.GetComponentsInChildren(Runtime("SkinPreview3D"));
                Assert.AreEqual(3,portraits.Length);
                Assert.IsTrue(portraits.Cast<Behaviour>().All(x=>!x.enabled),"Only the large preview stays live");
                var labels=grid.GetComponentsInChildren(Label).Select(Text);
                CollectionAssert.DoesNotContain(labels,"APP STORE");
                CollectionAssert.DoesNotContain(labels,"CAPSULES");
                Assert.IsTrue(Named(view,"EZ Road shortcut"));
                Assert.AreEqual(1,view.GetComponentsInChildren<Transform>().Count(x=>x.name=="EZ Preview"),name);
                if(name=="TURTLE") yield return Capture("Early-Turtle");
            }
            foreach(string hero in new[]{"Nova","Ember"})
            {
                yield return CenterSkin(view,hero.ToUpperInvariant());
                yield return Capture(hero);
                Tap(view,"FEATURES");
                var menu=Named(view,"EZ Skin features");
                CollectionAssert.Contains(menu.GetComponentsInChildren(Label).Select(Text),
                    hero=="Nova"?"Double orbit spin":"Fireball flip");
                yield return Capture(hero+"-Features");
                Tap(view,"FEATURES");
                Assert.IsFalse(view.GetComponentsInChildren<Transform>().Any(x=>x.name=="EZ Skin features"));
            }
            Tap(view,"SKINS");
            yield return CenterSkin(view,"TURTLE");
            yield return CenterSkin(view,"SUN DUCKER");
            yield return Capture("Skins");
            Tap(DetailButton(view,$"{7500:N0} SHARDS"));
            Assert.IsTrue(DetailButton(view,$"SPEND {7500:N0} SHARDS?"));
            Tap(view,"CANCEL");
            Assert.AreEqual(0,writes);
            var pointer=Type.GetType("UnityEngine.EventSystems.PointerEventData, UnityEngine.UI",true);
            void Drag(float cards)
            {
                var grid=Named(view,"EZ Cards").transform;
                var handler=grid.GetComponentInParent(Runtime("SkinCarouselSwipe"));
                var drag=Activator.CreateInstance(pointer,new object[]{null});
                var start=RectTransformUtility.WorldToScreenPoint(null,grid.position);
                var finish=RectTransformUtility.WorldToScreenPoint(null,grid.TransformPoint(Vector3.right*314*cards));
                pointer.GetProperty("delta").SetValue(drag,finish-start);
                pointer.GetProperty("position").SetValue(drag,finish);
                void Send(string method)=>handler.GetType().GetMethod(method).Invoke(handler,new[]{drag});
                Send("OnBeginDrag");
                Send("OnDrag");
                if(Mathf.Abs(cards)<.5f)
                {
                    var nearest=grid.Cast<RectTransform>().Min(x=>Mathf.Abs(x.anchoredPosition.x));
                    Assert.AreEqual(Mathf.Abs(cards)*314,nearest,.1f,"The cards should track the finger before release");
                }
                Send("OnEndDrag");
            }
            Tap(DetailButton(view,$"{7500:N0} SHARDS"));
            Drag(-.08f);
            Assert.IsTrue(DetailButton(view,$"SPEND {7500:N0} SHARDS?"));
            yield return CenterSkin(view,"SUN DUCKER",false);
            Drag(-.35f);
            if(!Application.isBatchMode && AudioListener.volume>0)
            {
                var playing=mixer.GetComponentsInChildren<AudioSource>()
                    .Where(x=>x.isPlaying && x.clip).Select(x=>x.clip.name).ToArray();
                foreach(string cue in new[]{"Grab","Browse","Ignition"})
                    CollectionAssert.Contains(playing,cue,"Sliding to Stripes should play "+cue);
            }
            Assert.IsNull(DetailButton(view,$"SPEND {7500:N0} SHARDS?"),"A new selection cancels checkout");
            yield return CenterSkin(view,"STRIPES",false);
            Assert.AreEqual(0,writes);
            yield return CenterSkin(view,"BURPONAUT");
            yield return CenterSkin(view,"FLIPSHRED");
            Assert.IsTrue(view.GetComponentsInChildren(Label).Any(x=>Text(x).Contains("Need 14,170 more")));
            yield return Capture("ShardShortfall");
            yield return CenterSkin(view,"SOLMOLT");
            Assert.IsNull(DetailButton(view,$"{22500:N0} SHARDS"),"Insufficient Shards must block checkout");
            Tap(view,"VIEW ROAD");
            int Selected()=>(int)panel.GetField("selected",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(view);
            var road=(Array)catalog.GetField("road").GetValue(catalog.GetMethod("Load").Invoke(null,null));
            int Threshold()=>(int)road.GetValue(Selected()).GetType().GetField("at").GetValue(road.GetValue(Selected()));
            Assert.AreEqual(20000,Threshold());
            yield return Capture("Turtle");
            owned="[\"turtle\"]";
            Tap(view,"SHOP");
            Tap(view,"REFRESH");
            Tap(view,"VIEW ROAD");
            Assert.AreEqual(50000,Threshold(),"A prior Turtle purchase should jump to Solmolt");
            Tap(view,"SHOP");
            Drag(1);
            yield return CenterSkin(view,"EMBER",false);
            Drag(-2);
            yield return CenterSkin(view,"TURTLE",false);
            var swipe=view.GetComponentInChildren(Runtime("SkinCarouselSwipe"));
            var wheel=Activator.CreateInstance(pointer,new object[]{null});
            pointer.GetProperty("scrollDelta").SetValue(wheel,Vector2.down);
            swipe.GetType().GetMethod("OnScroll").Invoke(swipe,new[]{wheel});
            yield return CenterSkin(view,"SUN DUCKER",false);
            Tap(view,"REFRESH");
            yield return CenterSkin(view,"SUN DUCKER",false);
            PlayerPrefs.SetInt("ascent.motion",0);
            Tap(Named(view,"EZ Cards"),"TURTLE");
            var centered=Named(view,"EZ Cards").transform.Cast<RectTransform>().Single(x=>x.anchoredPosition.x==0);
            CollectionAssert.Contains(centered.GetComponentsInChildren(Label).Select(Text),"TURTLE");
            PlayerPrefs.SetInt("ascent.motion",1);
            Tap(view,"TINTS");
            Assert.IsTrue(view.GetComponentsInChildren(Label).Any(x=>Text(x)=="NOVA TINT"));
            Tap(view,"EMOTES");
            Tap(view,"TIDAL EMOTE");
            yield return Capture("Emotes");
            PlayerPrefs.SetInt("ascent.motion",0);
            Tap(view,"SOLAR EMOTE");
            Assert.IsFalse(view.GetComponentsInChildren<Transform>().Any(x=>x.name=="EZ Try emote"));
            PlayerPrefs.SetInt("ascent.motion",1);
            Tap(view,"TRAILS + POSES");
            Tap(view,"NOVA POSE");
            yield return Capture("Moves");
            Assert.AreEqual(0,writes,"Browsing, emote previews and Road navigation must not spend or equip");

            Tap(view,"SKINS");
            yield return CenterSkin(view,"TURTLE");
            yield return CenterSkin(view,"SUN DUCKER");
            Tap(DetailButton(view,$"{7500:N0} SHARDS"));
            var confirm=DetailButton(view,$"SPEND {7500:N0} SHARDS?");
            Tap(confirm);
            Tap(confirm); // A queued duplicate click must not create another debit.
            Assert.AreEqual(1,writes,purchase);
            Assert.IsTrue(view.GetComponentsInChildren(Label).Any(x=>Text(x)=="830  SHARDS"),purchase);
            yield return new WaitForSecondsRealtime(.69f);
            yield return Capture("Unlock");
            Tap(view,"DONE");
            Tap(view,"REFRESH");
            Tap(view,"SUN DUCKER");
            Assert.IsNull(DetailButton(view,$"{7500:N0} SHARDS"));
            Assert.IsTrue(view.GetComponentsInChildren(Label).Any(x=>Text(x)=="In your collection"));
            Assert.IsFalse(view.GetComponentsInChildren(Label).Any(x=>Text(x)=="App Store purchase"));
            Assert.AreEqual(1,writes);
        }
        finally
        {
            if(oldMotion<0) PlayerPrefs.DeleteKey("ascent.motion");
            else PlayerPrefs.SetInt("ascent.motion",oldMotion);
            root.SetActive(false);
            UnityEngine.Object.Destroy(root);
            exchange.SetValue(null,oldExchange);
            owner.SetValue(null,oldOwner);
            state.SetValue(null,oldState);
        }
    }
}
#endif
