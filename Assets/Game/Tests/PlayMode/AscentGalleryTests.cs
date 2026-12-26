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

    static IEnumerator Capture(string name)
    {
        string folder=Environment.GetEnvironmentVariable("ASCENT_SHOTS");
        if(string.IsNullOrEmpty(folder)) yield break;
        yield return new WaitForSecondsRealtime(.38f);
        ScreenCapture.CaptureScreenshot(Path.Combine(folder,"Shop-"+name+".png"));
        yield return null;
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
        int writes=0;
        bool enabled=false;
        string small="$0.49";
        Func<string,string> price=id=>id.EndsWith(".500") ? small : id.EndsWith(".2600") ? "$2.49" : "$4.99";
        Func<string,string> reply=request=>{
            if(!request.Contains("\"action\":\"read\""))
            {
                writes++;
                Assert.IsTrue(request.Contains("\"action\":\"intent\"") && request.Contains("com.alvin.entropy.shards.500"));
            }
            string offers=enabled ? "[\"com.alvin.entropy.shards.500\",\"com.alvin.entropy.shards.2600\",\"com.alvin.entropy.shards.5300\"]" : "[]";
            return "{\"token\":\"fixture\",\"remaining\":[5,3,1,1],\"owned\":[],\"earned\":830,\"offers\":"+offers+"}";
        };
        try
        {
            exchange.SetValue(null,reply);
            prices.SetValue(null,price);
            panel.GetMethod("Install").Invoke(null,new object[]{root.transform});
            var view=root.GetComponentInChildren(panel);
            panel.GetMethod("Open").Invoke(view,null);
            Tap(view,"SHOP");
            Tap(view,"SOLMOLT");
            Tap(view,"GET SHARDS");
            string[] Labels()=>view.GetComponentsInChildren(Label).Select(Text).ToArray();
            CollectionAssert.Contains(Labels(),"FREE REWARDS");
            CollectionAssert.Contains(Labels(),"BUY SHARDS");
            CollectionAssert.DoesNotContain(Labels(),"UNAVAILABLE");
            CollectionAssert.Contains(Labels(),"UP TO 9 SHARDS PER GAME");
            Assert.IsFalse(Labels().Any(s=>s.StartsWith("BUY   /")));
            yield return Capture("Wallet-Offline");
            enabled=true;
            Tap(view,"REFRESH");
            yield return null;
            CollectionAssert.Contains(Labels(),"BUY   /   $4.99");
            CollectionAssert.Contains(Labels(),"BUY   /   $2.49");
            yield return Capture("Wallet");
            Tap(view,"BUY   /   $0.49");
            Assert.IsTrue(Labels().Any(s=>s.Contains("1,330 Shards")));
            yield return Capture("Wallet-Confirm");
            Tap(view,"CANCEL");
            Assert.AreEqual(0,writes);
            Tap(view,"BUY   /   $0.49");
            small="$0.59";
            Tap(view,"CONTINUE TO APP STORE");
            Assert.AreEqual(0,writes,"Amount changed during checkout");
            Tap(view,"BUY   /   $0.59");
            var prior=owner.GetValue(null);
            owner.SetValue(null,"other-account");
            Tap(view,"CONTINUE TO APP STORE");
            Assert.AreEqual(0,writes,"An account change must invalidate a previous confirmation");
            CollectionAssert.DoesNotContain(Labels(),"BALANCE UNAVAILABLE");
            Assert.IsFalse(Labels().Any(x=>x.StartsWith("BUY   /")));
            owner.SetValue(null,prior);
            Tap(view,"REFRESH");
            Tap(view,"BUY   /   $0.59");
            var pay=view.GetComponentsInChildren(Label).Single(x=>Text(x)=="CONTINUE TO APP STORE").GetComponentInParent(Button);
            Tap(pay); Tap(pay);
            Assert.AreEqual(1,writes);
            Tap(view,"BACK");
            Assert.IsTrue(Labels().Any(x=>x.Contains("Free at 50,000 trophies")));
            Tap(view,"GET SHARDS");
            Tap(view,"VIEW TROPHY ROAD");
            CollectionAssert.Contains(Labels(),"NEXT REWARD");
            Assert.AreEqual(1,writes);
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
    public IEnumerator CardsMatchCatalogAndRoadShortcutFollowsOwnership()
    {
        var client=Runtime("AscentClient");
        var exchange=client.GetProperty("EditorExchange",Hidden);
        var owner=client.GetField("owner",Hidden);
        var state=client.GetField("state",Hidden);
        object oldExchange=exchange.GetValue(null),oldOwner=owner.GetValue(null),oldState=state.GetValue(null);
        var root=new GameObject("Shop simulation",typeof(RectTransform),typeof(Canvas));
        if(!UnityEngine.Object.FindFirstObjectByType<AudioListener>()) root.AddComponent<AudioListener>();
        root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        string owned="[]";
        int writes=0,balance=5830;
        int oldMotion=PlayerPrefs.GetInt("ascent.motion",-1);
        string purchase=null;
        Func<string,string> reply=request=>{
            if(!request.Contains("\"action\":\"read\""))
            {
                writes++;
                purchase=request;
                if(request.Contains("\"action\":\"buy\"") && request.Contains("\"id\":\"sun_ducker\"") &&
                    request.Contains("\"price\":5000") && balance>=5000)
                {
                    balance-=5000;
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
            for(int i=0;i<10;i++) yield return null;
            var grid=Named(view,"EZ Cards");
            string[] labels=grid.GetComponentsInChildren(Label).Select(Text).ToArray();
            Assert.AreEqual(7,grid.GetComponentsInChildren(Runtime("SkinPreview3D")).Length);
            Assert.IsFalse(labels.Contains("APP STORE"));
            Assert.IsFalse(labels.Contains("CAPSULES"));
            var catalog=Runtime("AscentCatalog");
            var skins=(Array)catalog.GetField("skins").GetValue(catalog.GetMethod("Load").Invoke(null,null));
            foreach(var skin in skins)
            {
                var type=skin.GetType();
                int price=(int)type.GetField("amount").GetValue(skin);
                int at=(int)type.GetField("at").GetValue(skin);
                string name=((string)type.GetField("name").GetValue(skin)).ToUpperInvariant();
                var card=grid.GetComponentsInChildren(Label).Single(x=>Text(x)==name).transform.parent;
                var tags=card.GetComponentsInChildren(Label).Select(Text).ToArray();
                if(price>0) CollectionAssert.Contains(tags,$"{price:N0} SHARDS",name);
                if(name!="BEARD") Assert.Greater(price,0,name);
                if(at>0) CollectionAssert.Contains(tags,$"FREE AT {at:N0} T",name);
                Tap(card.GetComponent(Button));
                Assert.AreEqual(1,view.GetComponentsInChildren<Transform>().Count(x=>x.name=="EZ Preview"),name);
            }
            Tap(view,"TURTLE");
            yield return Capture("Early-Turtle");
            Tap(view,"SUN DUCKER");
            yield return Capture("Skins");
            Tap(DetailButton(view,$"{5000:N0} SHARDS"));
            Assert.IsTrue(DetailButton(view,$"SPEND {5000:N0} SHARDS?"));
            Tap(view,"CANCEL");
            Assert.AreEqual(0,writes);
            Tap(view,"FLIPSHRED");
            Assert.IsTrue(view.GetComponentsInChildren(Label).Any(x=>Text(x).Contains("Need 9,170 more")));
            yield return Capture("ShardShortfall");
            Tap(view,"SOLMOLT");
            Assert.IsNull(DetailButton(view,$"{15000:N0} SHARDS"),"Insufficient Shards must block checkout");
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
            var swipe=view.GetComponentInChildren(Runtime("SkinCarouselSwipe"));
            swipe.GetType().GetMethod("SwipeFromPreview").Invoke(swipe,new object[]{-100f});
            Assert.IsTrue(view.GetComponentsInChildren(Label).Any(x=>Text(x)=="SOLAR EPIC"));
            for(int i=0;i<9;i++) yield return null;
            Tap(view,"SOLAR EPIC");
            yield return Capture("Suits");
            Tap(view,"EMOTES");
            Tap(view,"TIDAL EMOTE");
            Tap(Named(view,"EZ Try emote").GetComponent(Button));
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
            Tap(view,"SUN DUCKER");
            Tap(DetailButton(view,$"{5000:N0} SHARDS"));
            var confirm=DetailButton(view,$"SPEND {5000:N0} SHARDS?");
            Tap(confirm);
            Tap(confirm); // A queued duplicate click must not create another debit.
            Assert.AreEqual(1,writes,purchase);
            Assert.IsTrue(view.GetComponentsInChildren(Label).Any(x=>Text(x)=="830  SHARDS"),purchase);
            Tap(view,"REFRESH");
            Tap(view,"SUN DUCKER");
            Assert.IsNull(DetailButton(view,$"{5000:N0} SHARDS"));
            Assert.IsTrue(view.GetComponentsInChildren(Label).Any(x=>Text(x)=="In your collection"));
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
