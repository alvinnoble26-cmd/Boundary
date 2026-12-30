#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class AscentPlayTests
{
    const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic;
    const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic;
    static Type Game(string name)=>Type.GetType(name+", Assembly-CSharp",true);

    GameObject listener;
    [SetUp] public void EnsureListener()
    {
        if(!UnityEngine.Object.FindFirstObjectByType<AudioListener>())
            listener=new GameObject("Ascent test audio",typeof(AudioListener));
    }

    [TearDown] public void RemoveListener()
    {
        if(listener) UnityEngine.Object.DestroyImmediate(listener);
    }

    [Serializable] sealed class Transcript { public Step[] trace = null, manual = null; }
    [Serializable] sealed class Step
    {
        public string action="", id="", response="";
        public int price=0;
    }

    static void Tap(Component panel,string caption)
    {
        foreach(var label in panel.GetComponentsInChildren(GameText,true))
        {
            if(!label.gameObject.activeInHierarchy || (string)GameText.GetProperty("text").GetValue(label)!=caption) continue;
            var button=label.transform.parent.GetComponent("Button");
            if (!button) continue;
            ((UnityEngine.Events.UnityEvent)button.GetType().GetProperty("onClick").GetValue(button)).Invoke();
            return;
        }
        Assert.Fail("Missing active button "+caption);
    }

    static Type GameText=>Type.GetType("TMPro.TMP_Text, Unity.TextMeshPro",true);

    static string[] Labels(Component panel)=>panel.GetComponentsInChildren(GameText)
        .Select(x=>(string)GameText.GetProperty("text").GetValue(x)).ToArray();

    static IEnumerator WaitForButton(Component view,string name)
    {
        float end=Time.realtimeSinceStartup+7;
        while(Time.realtimeSinceStartup<end && !Labels(view).Contains(name)) yield return null;
        CollectionAssert.Contains(Labels(view),name);
    }

    // Dispatch Unity's actual EndDrag event in screen coordinates through the modal.
    internal static void Swipe(Component panel,Vector2 delta)
    {
        var stage=(RectTransform)panel.GetComponentsInChildren<Transform>().Single(x=>x.name=="EZ Capsule stage");
        var eventType=Type.GetType("UnityEngine.EventSystems.PointerEventData, UnityEngine.UI",true);
        var data=Activator.CreateInstance(eventType,new object[]{null});
        eventType.GetProperty("pressPosition").SetValue(data,RectTransformUtility.WorldToScreenPoint(null,stage.position));
        eventType.GetProperty("position").SetValue(data,RectTransformUtility.WorldToScreenPoint(null,stage.TransformPoint(delta)));
        var trigger=stage.parent.GetComponent(Type.GetType("UnityEngine.EventSystems.EventTrigger, UnityEngine.UI",true));
        trigger.GetType().GetMethod("OnEndDrag").Invoke(trigger,new[]{data});
    }

    [UnityTest]
    public IEnumerator SummitUsesOneExistingDropAndReducedMotionKeepsTheSameReceipt()
    {
        var client=Game("AscentClient");
        var exchange=client.GetProperty("EditorExchange",Static);
        var owner=client.GetField("owner",Static);
        var state=client.GetField("state",Static);
        object oldOwner=owner.GetValue(null),oldState=state.GetValue(null),oldExchange=exchange.GetValue(null);
        var type=Game("AscentPanel");
        var host=new GameObject("Summit",typeof(RectTransform),typeof(Canvas));
        host.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        string shots=Environment.GetEnvironmentVariable("ASCENT_SHOTS");
        int motion=PlayerPrefs.GetInt("ascent.motion",-1);
        int shake=PlayerPrefs.GetInt("settings.damageScreenShake",-1);
        int opened=0;
        Func<string,string> reply=json=>{
            var cmd=JsonUtility.FromJson<Step>(json);
            if(cmd.action!="read")
            {
                Assert.AreEqual("opened",cmd.action);
                Assert.AreEqual("road-50000",cmd.id);
                opened++;
            }
            string drop=opened>0?"":"{\"id\":\"road-50000\",\"tier\":4,\"shards\":500}";
            return "{\"token\":\"test\",\"remaining\":[5,3,1,1],\"earned\":9550,\"trophies\":50000,\"manualRoad\":true,"+
                "\"owned\":[\"solmolt\",\"road-50000\"],\"roadClaims\":[\"road-50000\"],\"roadReveals\":["+drop+"]}";
        };
        try
        {
            exchange.SetValue(null,reply);
            type.GetMethod("Install").Invoke(null,new object[]{host.transform});
            var view=host.GetComponentInChildren(type);
            for(int pass=0;pass<2;pass++)
            {
                PlayerPrefs.SetInt("ascent.motion",1);
                PlayerPrefs.SetInt("settings.damageScreenShake",pass);
                type.GetMethod("Open").Invoke(view,null);
                var road=(Array)type.GetField("list",Instance).GetValue(view);
                type.GetMethod("Show",Instance).Invoke(view,new object[]{0,road.Length-1});
                Tap(view,"OPEN");
                yield return null;
                var camera=Resources.FindObjectsOfTypeAll<Camera>().Single(x=>x && x.enabled && x.targetTexture && x.targetTexture.name=="Ascent reactor");
                Vector3 position=camera.transform.position;
                yield return new WaitForSecondsRealtime(.24f);
                Assert.AreEqual(pass==0,position==camera.transform.position);
                CollectionAssert.Contains(Labels(view),"SUPERNOVA CAPSULE");
                foreach(Vector2 dir in new[]{Vector2.right,Vector2.up,Vector2.left,Vector2.down,Vector2.up})
                {
                    Swipe(view,dir*156);
                    if(pass==1) yield return new WaitForSecondsRealtime(.23f);
                }
                CollectionAssert.Contains(Labels(view),"SINGULARITY");
                if(pass==1 && !string.IsNullOrEmpty(shots))
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(shots,"Summit.png"));
                    yield return null;
                }
                yield return WaitForButton(view,"CONTINUE");
                CollectionAssert.Contains(Labels(view),"+500 SHARDS");
                Tap(view,"CONTINUE");
                CollectionAssert.Contains(Labels(view),"SOLMOLT");
                if(pass==1 && !string.IsNullOrEmpty(shots))
                {
                    yield return new WaitForSecondsRealtime(1.05f);
                    ScreenCapture.CaptureScreenshot(Path.Combine(shots,"Solmolt.png"));
                    yield return null;
                }
                Tap(view,"CONTINUE");
                Tap(view,"SUMMARY");
                CollectionAssert.Contains(Labels(view),"9,550 SHARDS");
                Assert.AreEqual(0,opened,"Preview pages cannot acknowledge the drop");
                if(pass==1) Tap(view,"DONE");
                type.GetMethod("Close",Instance).Invoke(view,null);
                yield return null;
            }
            Assert.AreEqual(1,opened);
        }
        finally
        {
            if(motion<0) PlayerPrefs.DeleteKey("ascent.motion"); else PlayerPrefs.SetInt("ascent.motion",motion);
            if(shake<0) PlayerPrefs.DeleteKey("settings.damageScreenShake"); else PlayerPrefs.SetInt("settings.damageScreenShake",shake);
            host.SetActive(false);
            UnityEngine.Object.Destroy(host);
            exchange.SetValue(null,oldExchange);
            owner.SetValue(null,oldOwner);
            state.SetValue(null,oldState);
        }
    }


    [UnityTest]
    public IEnumerator LockerSectionsAndGoalCapsule()
    {
        var client=Game("AscentClient");
        var exchange=client.GetProperty("EditorExchange",Static);
        var owner=client.GetField("owner",Static);
        var state=client.GetField("state",Static);
        object oldOwner=owner.GetValue(null),oldState=state.GetValue(null),oldExchange=exchange.GetValue(null);
        var type=Game("AscentPanel");
        var host=new GameObject("Locker sections",typeof(RectTransform),typeof(Canvas));
        host.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        int collected=0,opened=0;
        Func<string,string> reply=json=>{
            var cmd=JsonUtility.FromJson<Step>(json);
            if(cmd.action=="collect") { Assert.AreEqual("mastery-1",cmd.id); collected++; }
            if(cmd.action=="opened") { Assert.AreEqual("mastery-1",cmd.id); opened++; }
            return "{\"token\":\"fixture\",\"remaining\":[5,3,1,1],\"manualRoad\":true,\"trophies\":50000,\"earned\":30000,"+
                "\"choices\":2,\"boxes\":20,\"mastery\":{\"dyson\":3},\"goalClaims\":["+(collected>0?"\"mastery-1\"":"")+"],"+
                "\"owned\":[\"road-50\",\"road-100\",\"road-150\",\"road-200\",\"road-400\",\"road-500\",\"mastery-2\",\"turtle\",\"sun_ducker\"],"+
                "\"roadReveals\":["+(collected>opened?"{\"id\":\"mastery-1\",\"tier\":0,\"shards\":10,\"crest\":\"mastery-3\"}":"")+"]}";
        };
        try
        {
            exchange.SetValue(null,reply);
            type.GetMethod("Install").Invoke(null,new object[]{host.transform});
            var view=host.GetComponentInChildren(type);
            type.GetMethod("Open").Invoke(view,null);
            yield return null;
            Tap(view,"LOCKER");
            Tap(view,"SKINS");
            var folder=Environment.GetEnvironmentVariable("ASCENT_SHOTS");
            if(!string.IsNullOrEmpty(folder))
            {
                yield return new WaitForSecondsRealtime(.35f);
                ScreenCapture.CaptureScreenshot(Path.Combine(folder,"Locker.png"));
                yield return null;
            }
            foreach(var group in new[]{"TINTS","TRAILS","EMOTES","BANNERS","KNOCKOUTS","VICTORY POSES","CRESTS","ICONS","BADGES","FRAMES","INSIGNIAS","PENNANTS"})
            {
                Tap(view,group);
                var items=(Array)type.GetField("list",Instance).GetValue(view);
                Assert.AreEqual(Array.IndexOf(new[]{"ICONS","BADGES","FRAMES","INSIGNIAS","PENNANTS"},group)>=0?0:1,items.Length,group);
            }
            Tap(view,"FREE PICKS (2)");
            CollectionAssert.Contains(Labels(view),"SELECT REWARD");
            Tap(view,"GOALS");
            type.GetMethod("Select",Instance).Invoke(view,new object[]{0});
            Tap(view,"OPEN");
            Swipe(view,Vector2.right*160); Swipe(view,Vector2.up*160); Swipe(view,Vector2.left*160);
            yield return WaitForButton(view,"CONTINUE");
            Tap(view,"CONTINUE");
            Assert.IsTrue(Labels(view).Any(x=>x.Contains("RETRIEVER CREST")));
            Tap(view,"SUMMARY");
            Tap(view,"DONE");
            Assert.AreEqual(1,collected);
            Assert.AreEqual(1,opened);
        }
        finally
        {
            host.SetActive(false);
            UnityEngine.Object.Destroy(host);
            exchange.SetValue(null,oldExchange);
            owner.SetValue(null,oldOwner);
            state.SetValue(null,oldState);
        }
    }


    [UnityTest]
    public IEnumerator MaxRoadClaimsOnlyChosenItemsAndResumesCapsule()
    {
        var client=Game("AscentClient");
        var exchange=client.GetProperty("EditorExchange",Static);
        var owner=client.GetField("owner",Static);
        var state=client.GetField("state",Static);
        object oldOwner=owner.GetValue(null),oldState=state.GetValue(null),oldExchange=exchange.GetValue(null);
        var type=Game("AscentPanel");
        var host=new GameObject("Manual Road",typeof(RectTransform),typeof(Canvas));
        host.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        var claims=new System.Collections.Generic.List<string>();
        int writes=0,acknowledged=0;
        string pending=null;
        Func<string,string> reply=json=>{
            var cmd=JsonUtility.FromJson<Step>(json);
            if(cmd.action=="collect" && json.Contains("\"manualRoad\":true"))
            {
                writes++;
                claims.Add(cmd.id);
                if(cmd.id=="road-21000" || cmd.id=="road-5") pending=cmd.id;
            }
            if(cmd.action=="opened") { acknowledged++; if(cmd.id==pending) pending=null; }
            int balance=15000+(claims.Contains("road-30")?100:0)+(claims.Contains("road-5")?50:0)+(claims.Contains("road-21000")?125:0);
            string claimed=string.Join(",",claims.Select(x=>"\""+x+"\""));
            string drop=pending=="road-5" ? "{\"id\":\"road-5\",\"shards\":50,\"tier\":2}" :
                pending=="road-21000" ? "{\"id\":\"road-21000\",\"shards\":125,\"tier\":3}" : "";
            return "{\"token\":\"fixture\",\"remaining\":[5,3,1,1],\"trophies\":50000,\"manualRoad\":true,"+
                "\"owned\":["+(claims.Contains("road-20")?"\"road-20\"":"")+"],\"earned\":"+balance+
                ",\"roadClaims\":["+claimed+"],\"roadReveals\":["+drop+"]}";
        };
        try
        {
            exchange.SetValue(null,reply);
            type.GetMethod("Install").Invoke(null,new object[]{host.transform});
            var view=host.GetComponentInChildren(type);
            type.GetMethod("Open").Invoke(view,null);
            yield return null;
            Assert.IsFalse(Labels(view).Any(x=>x.StartsWith("OPEN ")));
            CollectionAssert.Contains(Labels(view),"OPEN");
            CollectionAssert.Contains(Labels(view),"NOVA CAPSULE");
            Assert.IsTrue(Labels(view).Any(x=>x.Contains("3 DOTS") && x.Contains("50 SHARDS MINIMUM")));
            string folder=Environment.GetEnvironmentVariable("ASCENT_SHOTS");
            if(!string.IsNullOrEmpty(folder))
            {
                yield return new WaitForSecondsRealtime(.3f);
                ScreenCapture.CaptureScreenshot(Path.Combine(folder,"ManualRoad.png"));
                yield return null;
            }
            Assert.AreEqual(0,writes);
            Tap(view,"OPEN");
            var active=view.GetComponentsInChildren<Transform>().Single(t=>t.name=="EZ Opening rank");
            Assert.AreEqual(3,active.Cast<Transform>().Count(t=>t.gameObject.activeSelf));
            foreach(var dir in new[]{Vector2.right,Vector2.up,Vector2.left,Vector2.down}) Swipe(view,dir*160);
            yield return WaitForButton(view,"DONE");
            CollectionAssert.Contains(Labels(view),"+50 SHARDS");
            Tap(view,"DONE");
            Assert.IsTrue(Labels(view).Any(x=>x.Contains("15,050")));
            Tap(view,"NEXT REWARD");
            Tap(view,"COLLECT");
            Assert.IsTrue(Labels(view).Contains("VIEW IN LOCKER"));
            Tap(view,"DONE");
            var road=((Array)type.GetField("list",Instance).GetValue(view)).Cast<object>().ToArray();
            void Inspect(int at)=>type.GetMethod("Show",Instance).Invoke(view,new object[]{0,
                Array.FindIndex(road,x=>(int)x.GetType().GetField("at").GetValue(x)==at)});
            foreach(var (at,dots,name) in new[]{(30,1,"ION"),(1500,2,"PRISM"),(14000,3,"NOVA"),
                (20000,4,"ECLIPSE"),(35000,4,"ECLIPSE"),(49000,3,"NOVA"),(50000,5,"SUPERNOVA"),(21000,2,"PRISM")})
            {
                Inspect(at);
                yield return null;
                var labels=Labels(view);
                Assert.IsTrue(labels.Any(x=>x.StartsWith(name) && x.Contains(dots+" DOT")),at.ToString());
                CollectionAssert.DoesNotContain(labels,"MYSTERY CAPSULE");
                var seal=view.GetComponentsInChildren<Transform>().Single(t=>t.name=="EZ Capsule");
                Assert.AreEqual(dots,seal.Cast<Transform>().Count(t=>t.name=="EZ Tier dot" && t.gameObject.activeSelf));
                if(!string.IsNullOrEmpty(folder))
                {
                    yield return new WaitForSecondsRealtime(.18f);
                    ScreenCapture.CaptureScreenshot(Path.Combine(folder,"Road-"+at+".png"));
                    yield return null;
                }
            }
            Tap(view,"OPEN");
            Assert.IsTrue(Labels(view).Contains("SWIPE RIGHT"));
            type.GetMethod("Close",Instance).Invoke(view,null);
            yield return null;
            type.GetMethod("Open").Invoke(view,null);
            Inspect(21000);
            Tap(view,"OPEN");
            CollectionAssert.Contains(Labels(view),"PRISM CAPSULE");
            foreach(var dir in new[]{Vector2.right,Vector2.up,Vector2.left,Vector2.down}) Swipe(view,dir*160);
            CollectionAssert.Contains(Labels(view),"ECLIPSE CAPSULE");
            yield return WaitForButton(view,"DONE");
            CollectionAssert.Contains(Labels(view),"+125 SHARDS");
            Tap(view,"DONE");
            Inspect(21000);
            CollectionAssert.Contains(Labels(view),"COLLECTED");
            Inspect(50000);
            CollectionAssert.Contains(Labels(view),"OPEN");
            CollectionAssert.AreEqual(new[]{"road-5","road-20","road-21000"},claims);
            Assert.AreEqual(3,writes);
            // A previous wallet returns the exact fixed credit without a pending drop.
            Inspect(30);
            Tap(view,"OPEN");
            CollectionAssert.Contains(Labels(view),"SWIPE RIGHT");
            foreach(var dir in new[]{Vector2.right,Vector2.up,Vector2.left}) Swipe(view,dir*160);
            yield return WaitForButton(view,"DONE");
            CollectionAssert.Contains(Labels(view),"+100 SHARDS");
            Tap(view,"DONE");
            Assert.AreEqual(4,writes);
            Assert.AreEqual(2,acknowledged,"Never acknowledge a nonexistent legacy receipt");

            // An older wallet may reject a new ID. Keep Open available, with no invented reward.
            int refused=0;
            Inspect(75);
            exchange.SetValue(null,(Func<string,string>)(json=>{
                if(JsonUtility.FromJson<Step>(json).action=="read") return reply(json);
                refused++;
                return "{}";
            }));
            Tap(view,"OPEN");
            Assert.AreEqual(2,refused);
            Assert.AreEqual(4,writes);
            CollectionAssert.DoesNotContain(Labels(view),"SWIPE RIGHT");
            CollectionAssert.Contains(Labels(view),"OPEN");
            Assert.IsTrue(Labels(view).Any(x=>x.Contains("retry the same capsule")));
            Assert.IsFalse(view.GetComponentsInChildren<Transform>().Any(t=>t.name=="EZ Opening seal"));
            type.GetMethod("Select",Instance).Invoke(view,new object[]{1});
            Assert.IsFalse(Labels(view).Any(x=>x.Contains("retry the same capsule")));
        }
        finally
        {
            host.SetActive(false);
            UnityEngine.Object.Destroy(host);
            exchange.SetValue(null,oldExchange);
            owner.SetValue(null,oldOwner);
            state.SetValue(null,oldState);
        }
    }


    [UnityTest]
    public IEnumerator OriginalSkinShardCheckoutRequiresConfirmationAndProtectsRoadSkins()
    {
        var client=Game("AscentClient");
        var exchange=client.GetProperty("EditorExchange",Static);
        var owner=client.GetField("owner",Static);
        var state=client.GetField("state",Static);
        object oldExchange=exchange.GetValue(null),oldOwner=owner.GetValue(null),oldState=state.GetValue(null);
        var type=Game("AscentPanel");
        var host=new GameObject("Skin checkout test",typeof(RectTransform),typeof(Canvas));
        host.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        var purchases=new System.Collections.Generic.List<Step>();
        int balance=79750;
        Func<string,string> reply=json=>{
            var request=JsonUtility.FromJson<Step>(json);
            if(request.action!="read")
            {
                purchases.Add(request);
                balance-=request.price;
            }
            string inventory=string.Join(",",purchases.Select(x=>"\""+x.id+"\""));
            return "{\"token\":\"fixture\",\"remaining\":[5,3,1,1],\"earned\":"+balance+",\"owned\":["+inventory+"]}";
        };
        try
        {
            exchange.SetValue(null,reply);
            type.GetMethod("Install").Invoke(null,new object[]{host.transform});
            var view=host.GetComponentInChildren(type);
            type.GetMethod("Open").Invoke(view,null);
            Tap(view,"SHOP");
            yield return null;
            Component Detail()=>(Component)type.GetField("detail",Instance).GetValue(view);
            void Inspect(string id)
            {
                var items=((Array)type.GetField("list",Instance).GetValue(view)).Cast<object>().ToArray();
                int index=Array.FindIndex(items,x=>(string)x.GetType().GetField("id").GetValue(x)==id);
                Assert.GreaterOrEqual(index,0,id+" missing");
                type.GetMethod("Select",Instance).Invoke(view,new object[]{index});
            }
            foreach(var road in new[]{"turtle","solmolt"})
            {
                Inspect(road);
                var labels=Labels(Detail());
                CollectionAssert.Contains(labels,"VIEW TROPHY ROAD");
                CollectionAssert.Contains(labels,road=="turtle"?"2,250 SHARDS":"22,500 SHARDS");
                Assert.IsFalse(labels.Any(x=>x.Contains("APP STORE") || x.StartsWith("BUY") || x.StartsWith("SPEND")));
            }
            Assert.IsEmpty(purchases);
            foreach(var (id,price) in new[]{("sun_ducker",7500),("turtle",2250),("solmolt",22500),
                ("stripes",7500),("burponaut",15000),("flipshred",22500),("nova",1000),("ember",1000)})
            {
                Inspect(id);
                int before=balance;
                int writes=purchases.Count;
                string cost=$"{price:N0} SHARDS";
                Tap(Detail(),cost);
                Tap(Detail(),"CANCEL");
                Assert.AreEqual(writes,purchases.Count);
                Assert.AreEqual(before,balance);
                Tap(Detail(),cost);
                Assert.AreEqual(writes,purchases.Count);
                string confirm=$"SPEND {cost}?";
                var button=Detail().GetComponentsInChildren(GameText).Single(t=>(string)GameText.GetProperty("text").GetValue(t)==confirm)
                    .GetComponentInParent(Type.GetType("UnityEngine.UI.Button, UnityEngine.UI",true));
                var click=(UnityEngine.Events.UnityEvent)button.GetType().GetProperty("onClick").GetValue(button);
                click.Invoke();
                click.Invoke(); // A second already-dispatched tap cannot buy the same skin again.
                yield return null;
                Assert.AreEqual(writes+1,purchases.Count);
                Assert.AreEqual("buy",purchases[^1].action);
                Assert.AreEqual(id,purchases[^1].id);
                Assert.AreEqual(price,purchases[^1].price);
                Assert.AreEqual(before-price,balance);
                CollectionAssert.Contains(Labels(Detail()),"In your collection");
            }
            Tap(view,"LOCKER");
            foreach(var purchase in purchases)
            {
                Inspect(purchase.id);
                CollectionAssert.Contains(Labels(Detail()),"In your collection");
            }
            Assert.AreEqual(8,purchases.Count);
            Assert.AreEqual(500,balance);
        }
        finally
        {
            host.SetActive(false);
            UnityEngine.Object.Destroy(host);
            exchange.SetValue(null,oldExchange);
            owner.SetValue(null,oldOwner);
            state.SetValue(null,oldState);
        }
    }

    [UnityTest]
    public IEnumerator EarnedCapsulesRequireThreeToFiveGuidedSwipesAndAcknowledgeOnce()
    {
        var client=Game("AscentClient");
        var exchange=client.GetProperty("EditorExchange",Static);
        var owner=client.GetField("owner",Static);
        var state=client.GetField("state",Static);
        object oldOwner=owner.GetValue(null), oldState=state.GetValue(null);
        var type=Game("AscentPanel");
        var host=new GameObject("Capsule test",typeof(RectTransform),typeof(Canvas));
        host.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        const string account="{\"token\":\"fixture\",\"remaining\":[5,3,1,1],\"owned\":[\"stripes\"],\"earned\":705,\"mastery\":{\"dyson\":2},\"pending\":[";
        string[] pending={
            "{\"id\":\"a\",\"tier\":0,\"shards\":10}",
            "{\"id\":\"b\",\"tier\":1,\"shards\":20}",
            "{\"id\":\"c\",\"tier\":2,\"shards\":50}",
            "{\"id\":\"d\",\"tier\":3,\"shards\":125}",
            "{\"id\":\"e\",\"tier\":4,\"shards\":500,\"skin\":\"stripes\"}"
        };
        int acknowledged=0;
        Func<string,string> replay=json=>{
            var request=JsonUtility.FromJson<Step>(json);
            if(request.action=="opened")
            {
                Assert.AreEqual(new[]{"a","b","c","d","e"}[acknowledged],request.id);
                acknowledged++;
            }
            else Assert.AreEqual("read",request.action);
            return account+string.Join(",",pending.Skip(acknowledged))+"]}";
        };
        string key=null, oldGoal=null;
        try
        {
            exchange.SetValue(null,replay);
            type.GetMethod("Install").Invoke(null,new object[]{host.transform});
            var view=host.GetComponentInChildren(type);
            type.GetMethod("Open").Invoke(view,null);
            yield return null;
            key=(string)type.GetProperty("GoalKey",Instance).GetValue(view);
            oldGoal=PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
            Tap(view,"GOALS");
            type.GetMethod("Select",Instance).Invoke(view,new object[]{1});
            if(Labels(view).Contains("TRACK GOAL")) Tap(view,"TRACK GOAL");
            Assert.AreEqual("mastery-2",PlayerPrefs.GetString(key));
            Tap(view,"STOP TRACKING");
            Assert.AreEqual("hidden",PlayerPrefs.GetString(key));
            Tap(view,"RESET GOAL");
            Assert.IsFalse(PlayerPrefs.HasKey(key));
            Assert.IsTrue(Labels(view).Any(x=>x.Contains("2 OF 3")));
            string shots=Environment.GetEnvironmentVariable("ASCENT_SHOTS");
            IEnumerator Capture(string name)
            {
                if(string.IsNullOrEmpty(shots)) yield break;
                yield return new WaitForSecondsRealtime(.52f);
                ScreenCapture.CaptureScreenshot(Path.Combine(shots,name+".png"));
                yield return null;
            }
            yield return Capture("GOALS");
            Tap(view,"ROAD");
            var road=((Array)type.GetField("list",Instance).GetValue(view)).Cast<object>().ToArray();
            int Index(string field,object value)=>Array.FindIndex(road,x=>value.Equals(x.GetType().GetField(field).GetValue(x)));
            type.GetMethod("Select",Instance).Invoke(view,new object[]{Index("at",20000)});
            Assert.IsTrue(Labels(view).Any(x=>x.StartsWith("ECLIPSE") && x.Contains("4 DOTS") && x.Contains("125 SHARDS MINIMUM")));
            Assert.IsTrue(Labels(view).Any(x=>x.Contains("125  (90%)") && x.Contains("500  (10%)")));
            Assert.IsTrue(Labels(view).Contains("TURTLE"));
            yield return Capture("ROAD-20000");
            type.GetMethod("Select",Instance).Invoke(view,new object[]{Index("name","Capsule")});
            Assert.IsTrue(Labels(view).Any(x=>x.Contains("10% crest") && x.Contains("1% Sun Ducker")));
            yield return Capture("ROAD");
            var guides=new[]{Vector2.right,Vector2.up,Vector2.left,Vector2.down,Vector2.up};
            var tiers=new[]{"ION","PRISM","NOVA","ECLIPSE","SUPERNOVA"};
            var directions=new[]{"SWIPE RIGHT","SWIPE UP","SWIPE LEFT","SWIPE DOWN","SWIPE UP"};
            Tap(view,"LOCKER");
            for(int n=0;n<pending.Length;n++)
            {
                Tap(view,"OPEN");
                yield return null;
                var before=Labels(view);
                Assert.IsFalse(before.Any(x=>x.Contains("MOTION ") || x.StartsWith("SOUND ") || x=="SKIP / BACK" || x=="PREVIEW OPENING"));
                Assert.IsTrue(before.Contains("SWIPE RIGHT"));
                Assert.IsTrue(before.Contains("SEALED CAPSULE"));
                Assert.IsFalse(before.Contains(tiers[n]+" CAPSULE"));
                yield return Capture(n==4 ? "CAPSULE" : "CAPSULE-"+tiers[n]);
                Swipe(view,Vector2.left*140);
                Swipe(view,Vector2.right*20);
                Assert.IsTrue(Labels(view).Contains("SWIPE RIGHT"));
                for(int i=0;i<3+n/2;i++)
                {
                    Assert.AreEqual(n,acknowledged);
                    Assert.IsTrue(Labels(view).Contains(directions[i]));
                    Swipe(view,guides[i]*160);
                    if(i>0 && i<2+n/2 && n>=2) yield return Capture("TRANSFORM-"+tiers[n]+"-"+i);
                }
                Swipe(view,Vector2.up*160);
                yield return WaitForButton(view,n==4?"CONTINUE":"DONE");
                Assert.AreEqual(n,acknowledged);
                if(n==4)
                {
                    Tap(view,"CONTINUE");
                    yield return new WaitForSecondsRealtime(1.05f);
                    yield return Capture("CAPSULE-PRIZE");
                    Tap(view,"SUMMARY");
                }
                Assert.IsTrue(Labels(view).Contains("DONE"));
                Assert.IsTrue(Labels(view).Any(x=>x.Contains("SHARDS")));
                if(n==4)
                {
                    Assert.IsTrue(Labels(view).Any(x=>x.ToUpperInvariant().Contains("STRIPES")));
                    CollectionAssert.Contains(Labels(view),"+500 SHARDS");
                }
                yield return null;
                Tap(view,"DONE");
                Assert.AreEqual(n+1,acknowledged);
                yield return null;
            }
            Assert.IsFalse(Labels(view).Any(x=>x.StartsWith("OPEN  ")));
        }
        finally
        {
            if(key!=null) { if(oldGoal==null) PlayerPrefs.DeleteKey(key); else PlayerPrefs.SetString(key,oldGoal); }
            host.SetActive(false);
            UnityEngine.Object.Destroy(host);
            exchange.SetValue(null,null);
            owner.SetValue(null,oldOwner);
            state.SetValue(null,oldState);
        }
    }

    [UnityTest,Timeout(180000)]
    public IEnumerator EveryManualRoadCapsuleStartsOnceAfterLostReplies()
    {
        var path=Environment.GetEnvironmentVariable("ASCENT_UNITY_TRACE");
        if(string.IsNullOrEmpty(path)) Assert.Ignore("Set ASCENT_UNITY_TRACE to the output of functions/ascent-unity.cjs");
        var steps=JsonUtility.FromJson<Transcript>(File.ReadAllText(path)).manual;
        Assert.AreEqual(114,steps.Length);
        var client=Game("AscentClient");
        var exchange=client.GetProperty("EditorExchange",Static);
        var owner=client.GetField("owner",Static);
        var state=client.GetField("state",Static);
        object oldOwner=owner.GetValue(null),oldState=state.GetValue(null),oldExchange=exchange.GetValue(null);
        var type=Game("AscentPanel");
        var host=new GameObject("All manual capsules",typeof(RectTransform),typeof(Canvas));
        host.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        int committed=0,attempts=0;
        Func<string,string> reply=json=>{
            var cmd=JsonUtility.FromJson<Step>(json);
            if(cmd.action=="read") return steps[committed].response;
            if(cmd.action!="collect" || cmd.id!=steps[committed+1].id) return "{}";
            attempts++;
            if(attempts==1) return "{}"; // First request never reached the wallet.
            committed++;
            if(committed==2) return "{}"; // Second reward settled but its reply was lost.
            return steps[committed].response;
        };
        try
        {
            exchange.SetValue(null,reply);
            type.GetMethod("Install").Invoke(null,new object[]{host.transform});
            var view=host.GetComponentInChildren(type);
            type.GetMethod("Open").Invoke(view,null);
            var road=((Array)type.GetField("list",Instance).GetValue(view)).Cast<object>().ToArray();
            var id=road[0].GetType().GetField("id");
            var dots=road[0].GetType().GetField("dots");
            var reactor=Game("SkinPreview3D");
            var rank=reactor.GetField("reactorTier",Instance);
            var names=new[]{"ION","PRISM","NOVA","ECLIPSE","SUPERNOVA"};
            var shots=Environment.GetEnvironmentVariable("ASCENT_SHOTS");
            for(int i=1;i<steps.Length;i++)
            {
                int index=Array.FindIndex(road,x=>(string)id.GetValue(x)==steps[i].id);
                type.GetMethod("Select",Instance).Invoke(view,new object[]{index});
                int level=(int)dots.GetValue(road[index])-1;
                var eye=view.GetComponentsInChildren(reactor).Single(m=>m.name=="EZ Capsule eye");
                Assert.AreEqual(level,rank.GetValue(eye),steps[i].id);
                bool capture=!string.IsNullOrEmpty(shots) &&
                    new[]{"road-175","road-900","road-5000","road-6000","road-50000"}.Contains(steps[i].id);
                if(capture)
                {
                    type.GetMethod("Center",Instance).Invoke(view,null);
                    yield return new WaitForSecondsRealtime(.22f);
                    ScreenCapture.CaptureScreenshot(Path.Combine(shots,steps[i].id+".png"));
                    yield return null;
                }
                CollectionAssert.DoesNotContain(Labels(view),"COLLECT + OPEN");
                Tap(view,"OPEN");
                Assert.AreEqual(i,committed,steps[i].id);
                Assert.AreEqual(i+1,attempts,steps[i].id);
                Assert.AreEqual(1,Labels(view).Count(x=>x=="SWIPE RIGHT"),steps[i].id);
                var stage=view.GetComponentsInChildren<Transform>().Single(t=>t.name=="EZ Capsule stage");
                CollectionAssert.Contains(Labels(stage),names[level]+" CAPSULE",steps[i].id);
                var core=stage.GetComponentInChildren(reactor);
                Assert.AreEqual(level,rank.GetValue(core),steps[i].id);
                if(capture)
                {
                    yield return new WaitForSecondsRealtime(.24f);
                    ScreenCapture.CaptureScreenshot(Path.Combine(shots,steps[i].id+"-open.png"));
                    yield return null;
                }
                Swipe(view,Vector2.right*160);
                Assert.GreaterOrEqual((int)rank.GetValue(core),level);
                CollectionAssert.Contains(Labels(view),"SWIPE UP",steps[i].id);
                var parent=type.GetField("safe",Instance).GetValue(view);
                type.GetMethod("CloseReveal",Static).Invoke(null,new[]{parent});
                yield return null;
            }
        }
        finally
        {
            host.SetActive(false);
            UnityEngine.Object.Destroy(host);
            exchange.SetValue(null,oldExchange);
            owner.SetValue(null,oldOwner);
            state.SetValue(null,oldState);
        }
    }

    [UnityTest,Timeout(300000)]
    public IEnumerator EmulatorReceiptsDriveEveryMilestonePurchaseAndEquip()
    {
        var path=Environment.GetEnvironmentVariable("ASCENT_UNITY_TRACE");
        if(string.IsNullOrEmpty(path)) Assert.Ignore("Set ASCENT_UNITY_TRACE to the output of functions/ascent-unity.cjs");
        var steps=JsonUtility.FromJson<Transcript>(File.ReadAllText(path)).trace;
        var client=Game("AscentClient");
        var exchange=client.GetProperty("EditorExchange",Static);
        var state=client.GetProperty("State",Static);
        var type=Game("AscentPanel");
        var catalog=Game("AscentCatalog");
        var data=catalog.GetMethod("Load").Invoke(null,null);
        var host=new GameObject("Ascent transcript",typeof(RectTransform),typeof(Canvas));
        Step expected=steps[0],sent=null;
        string reply=expected.response;
        Func<string,string> replay=json=>{
            sent=JsonUtility.FromJson<Step>(json);
            return reply;
        };
        var ownerField=client.GetField("owner",Static);
        var stateField=client.GetField("state",Static);
        var oldOwner=ownerField.GetValue(null);
        var oldState=stateField.GetValue(null);
        var slot=client.GetField("Slot",Static);
        var oldSlot=slot.GetValue(null);
        try
        {
            slot.SetValue(null,null);
            exchange.SetValue(null,replay);
            ((RectTransform)host.transform).sizeDelta=new Vector2(1600,900);
            type.GetMethod("Install").Invoke(null,new object[]{host.transform});
            var view=host.GetComponentInChildren(type);
            var show=type.GetMethod("Show",Instance);
            var select=type.GetMethod("Select",Instance);
            var list=type.GetField("list",Instance);
            var user=type.GetField("user",Instance);
            var open=type.GetMethod("Open");
            open.Invoke(view,null);
            yield return null;
            int previous=0, milestones=0, purchases=0, selections=0, equips=0;
            var road=(Array)catalog.GetField("road").GetValue(data);
            var itemType=road.GetType().GetElementType();
            var at=itemType.GetField("at");
            var id=itemType.GetField("id");
            var progress=Game("AscentProgress");
            int Value(string field)=>(int)progress.GetField(field).GetValue(user.GetValue(view));
            int Balance()=>Value("earned")+Value("paid");
            foreach(var step in steps)
            {
                expected=step;
                reply=expected.response;
                sent=null;
                int before=Balance();
                if(step.action=="read" || step.action=="losses")
                {
                    var task=(Task<bool>)client.GetMethod("Send",Static).Invoke(null,new object[]{"read","",0,null});
                    Assert.IsTrue(task.Result);
                    Assert.AreSame(state.GetValue(null),user.GetValue(view));
                    if(step.action=="losses")
                    {
                        Assert.AreEqual(9,Value("trophies"));
                        Assert.GreaterOrEqual(Balance(),105);
                        continue;
                    }
                    int trophies=Value("trophies");
                    Assert.GreaterOrEqual(trophies,previous);
                    if(trophies==10) { Assert.AreEqual(1,Value("boxes")); Assert.That(Balance(),Is.InRange(79,529)); }
                    if(trophies==30)
                    {
                        Assert.AreEqual(3,Value("boxes"));
                        Assert.That(Balance(),Is.InRange(127,1557));
                        var r=progress.GetField("last").GetValue(user.GetValue(view));
                        slot.SetValue(null,r.GetType().GetField("slot").GetValue(r));
                        var line=new GameObject("Duel receipt",typeof(RectTransform),
                            Type.GetType("TMPro.TextMeshProUGUI, Unity.TextMeshPro",true));
                        line.transform.SetParent(host.transform,false);
                        var label=line.GetComponent(GameText);
                        var loadResult=(Task)client.GetMethod("LoadResult",Static).Invoke(null,new object[]{label});
                        Assert.IsTrue(loadResult.IsCompletedSuccessfully);
                        string text=(string)GameText.GetProperty("text").GetValue(label);
                        StringAssert.Contains("+10 trophies",text);
                        StringAssert.Contains("Capsules +",text);
                        StringAssert.Contains("TAP TO OPEN",text);
                        var button=line.GetComponent("Button");
                        var click=(UnityEngine.Events.UnityEvent)button.GetType().GetProperty("onClick").GetValue(button);
                        int credited=Balance();
                        click.Invoke();
                        click.Invoke();
                        Assert.AreEqual(credited,Balance());
                        Assert.AreEqual(1,host.transform.Cast<Transform>().Count(x=>x.name=="EZ Capsule reveal"));
                        // Interrupt before swipe completion. The untouched receipt remains on the road.
                        type.GetMethod("CloseReveal",Static).Invoke(null,new object[]{host.transform});
                        UnityEngine.Object.Destroy(line);
                        slot.SetValue(null,null);
                        show.Invoke(view,new object[]{0,0});
                        Tap(view,"LOCKER");
                        Assert.IsTrue(Labels(view).Contains("OPEN"));
                        Tap(view,"ROAD");
                    }
                    while(milestones<road.Length && (int)at.GetValue(road.GetValue(milestones))<=trophies)
                    {
                        select.Invoke(view,new object[]{milestones});
                        Assert.AreEqual(milestones,type.GetField("selected",Instance).GetValue(view));
                        var receipt=progress.GetField("last").GetValue(user.GetValue(view));
                        var grants=(string[])receipt.GetType().GetField("grants").GetValue(receipt);
                        CollectionAssert.Contains(grants,id.GetValue(road.GetValue(milestones)));
                        milestones++;
                    }
                    previous=trophies;
                }
                else
                {
                    int tab=step.action=="buy"?1:step.action=="choose"?4:3;
                    if((int)type.GetField("tab",Instance).GetValue(view)!=tab) show.Invoke(view,new object[]{tab,0});
                    if(tab==3 && (int)type.GetField("lockerGroup",Instance).GetValue(view)!=0) Tap(view,"ALL");
                    var items=((Array)list.GetValue(view)).Cast<object>().ToArray();
                    string selected=step.id.Length==0 ? (string)progress.GetField("equipped").GetValue(user.GetValue(view)) : step.id;
                    int n=Array.FindIndex(items,x=>(string)id.GetValue(x)==selected);
                    Assert.GreaterOrEqual(n,0,selected);
                    select.Invoke(view,new object[]{n});
                    if(tab==1)
                    {
                        Tap(view,"BUY WITH SHARDS");
                        Assert.IsNull(sent,"Confirmation debited the preview");
                        Tap(view,$"SPEND {step.price:N0} SHARDS?");
                        purchases++;
                    }
                    else if(tab==4) { Tap(view,"SELECT REWARD"); selections++; }
                    else { Tap(view,step.action=="unequip"?"UNEQUIP":"EQUIP"); if(step.action=="equip") equips++; }
                    if(tab==1 || tab==4)
                    {
                        Tap(view,"DONE");
                        if(Labels(view).Contains("COLLECTION COMPLETE")) Tap(view,"DONE");
                    }
                    Assert.NotNull(sent);
                    Assert.AreEqual(step.action,sent.action);
                    Assert.AreEqual(step.id,sent.id);
                    Assert.AreEqual(step.price,sent.price);
                    Assert.AreEqual(before-(tab==1?step.price:0),Balance());
                    if(tab==3) Assert.AreEqual(step.action=="equip",progress.GetMethod("Equipped").Invoke(user.GetValue(view),new object[]{step.id}));
                }
                yield return null;
            }
            CollectionAssert.AreEqual(new[]{122,33,12,83},new[]{milestones,purchases,selections,equips});
            Assert.AreEqual(50000,previous);
            Assert.AreEqual(613,Value("boxes"));
            Assert.AreEqual(0,Value("choices"));
            var locker=((Array)list.GetValue(view)).Cast<object>().Select(x=>(string)id.GetValue(x)).ToArray();
            CollectionAssert.Contains(locker,"beard");
            CollectionAssert.Contains(locker,"turtle");
            CollectionAssert.Contains(locker,"solmolt");
            CollectionAssert.Contains(Labels(view),"All free picks collected");
            CollectionAssert.IsSubsetOf(steps.Where(s=>s.action=="equip" && s.id.Length>0).Select(s=>s.id).ToArray(),locker);
            Assert.AreEqual(locker.Length,locker.Distinct().Count());
            Tap(view,"BACK");
            yield return null;
            open.Invoke(view,null);
            Assert.AreEqual(road.Length-1,type.GetField("selected",Instance).GetValue(view));
        }
        finally
        {
            host.SetActive(false);
            UnityEngine.Object.Destroy(host);
            exchange.SetValue(null,null);
            slot.SetValue(null,oldSlot);
            ownerField.SetValue(null,oldOwner);
            stateField.SetValue(null,oldState);
        }
    }

    [UnityTest]
    public IEnumerator EmotesKnockoutAndTrailsAreVisualOnlyAndCleanUp()
    {
        var catalog=Game("AscentCatalog");
        var data=catalog.GetMethod("Load").Invoke(null,null);
        var type=Game("AscentAppearance");
        var mark=Game("AscentMark");
        var apply=type.GetMethod("Apply",Instance);
        var hit=type.GetMethod("OnOpponentEliminated",Instance);
        var respawn=type.GetMethod("SetRespawning",Instance);
        var root=new GameObject("Cosmetics test");
        var victim=new GameObject("Other fighter");
        victim.transform.SetParent(root.transform);
        try
        {
            foreach(string id in new[]{"road-150","emote-1","emote-2","emote-3","emote-4","emote-5","emote-6",
                                       "road-400","road-100","trail-1","trail-2","trail-3","trail-4"})
            {
                var fighter=new GameObject(id);
                fighter.transform.SetParent(root.transform);
                var style=fighter.AddComponent(type);
                object item=catalog.GetMethod("Find").Invoke(data,new object[]{id});
                apply.Invoke(style,new[]{item,false});
                apply.Invoke(style,new[]{item,false});
                hit.Invoke(style,new object[]{victim.transform});
                if(id.StartsWith("trail-") || id=="road-100")
                {
                    var trails=fighter.GetComponentsInChildren<TrailRenderer>();
                    Assert.That(trails.Length,Is.InRange(1,3));
                    respawn.Invoke(style,new object[]{true});
                    Assert.IsTrue(trails.All(x=>!x.emitting && x.positionCount==0));
                    respawn.Invoke(style,new object[]{false});
                    Assert.IsTrue(trails.All(x=>x.emitting));
                }
                else
                {
                    var anchor=id=="road-400"?victim:fighter;
                    Assert.AreEqual(1,anchor.GetComponentsInChildren(mark).Length,id);
                    var art=anchor.GetComponentInChildren(mark);
                    Assert.IsFalse((bool)mark.GetProperty("raycastTarget").GetValue(art));
                    Assert.AreEqual(RenderMode.WorldSpace,art.GetComponentInParent<Canvas>().renderMode);
                    yield return null;
                    Assert.IsTrue(art);
                }
                Assert.IsEmpty(fighter.GetComponentsInChildren<Collider>(true));
            }
            Assert.AreEqual(8,root.GetComponentsInChildren(mark).Length);
            yield return new WaitForSecondsRealtime(2.3f);
            yield return null;
            Assert.IsEmpty(root.GetComponentsInChildren(mark));
        }
        finally { UnityEngine.Object.Destroy(root); }
    }

    [UnityTest]
    public IEnumerator NewCharactersRotateOnDragAndPerformIndependentVictoryPoses()
    {
        var previewType=Game("SkinPreview3D");
        var art=Game("CharacterSkinArt");
        var pose=Game("ArenaVictoryPose");
        var eventType=Type.GetType("UnityEngine.EventSystems.PointerEventData, UnityEngine.UI",true);
        var pointer=Activator.CreateInstance(eventType,new object[]{null});
        eventType.GetProperty("delta").SetValue(pointer,new Vector2(125,12));
        Quaternion? first=null;
        foreach(string id in new[]{"nova","ember"})
        {
            var root=new GameObject(id);
            var target=new RenderTexture(128,128,16);
            try
            {
                var preview=new GameObject("Preview",typeof(RectTransform),Type.GetType("UnityEngine.UI.RawImage, UnityEngine.UI",true));
                preview.transform.SetParent(root.transform,false);
                var component=preview.AddComponent(previewType);
                previewType.GetMethod("Initialize",Instance).Invoke(component,new object[]{id,true,false});
                var pivot=(GameObject)previewType.GetField("modelPivot",Instance).GetValue(component);
                var start=pivot.transform.rotation;
                foreach(string method in new[]{"OnPointerDown","OnDrag","OnPointerUp"})
                    previewType.GetMethod(method).Invoke(component,new[]{pointer});
                Assert.Greater(Quaternion.Angle(start,pivot.transform.rotation),10f,id);
                var winner=new GameObject("Winner").transform;
                winner.SetParent(root.transform,false);
                var visual=new GameObject("Visual").transform;
                visual.SetParent(winner,false);
                var tilt=new GameObject("Tilt").transform;
                tilt.SetParent(visual,false);
                var model=(GameObject)art.GetMethod("Create",Static).Invoke(null,new object[]{id,tilt});
                Assert.IsNotNull(model);
                Assert.IsEmpty(model.GetComponentsInChildren<Collider>());
                var stage=root.AddComponent(pose);
                pose.GetMethod("Initialize",Instance).Invoke(stage,new object[]{id,winner,target,0});
                var actor=root.transform.Find("Winner pose");
                Assert.IsTrue(actor.Find("EquippedSkin/Crest"));
                pose.GetMethod("Pose",Instance).Invoke(stage,new object[]{1.04f});
                Assert.Greater(actor.position.y,.4f);
                if(first.HasValue) Assert.Greater(Quaternion.Angle(first.Value,actor.rotation),20f);
                first=actor.rotation;
                pose.GetMethod("Pose",Instance).Invoke(stage,new object[]{2.1f});
                Assert.Less(actor.position.magnitude,.001f);
                Assert.AreEqual(Vector3.zero,winner.position);
                Assert.AreEqual(Quaternion.identity,winner.rotation);
            }
            finally
            {
                root.SetActive(false);
                UnityEngine.Object.Destroy(root);
                UnityEngine.Object.Destroy(target);
            }
            yield return null;
        }
    }

    [UnityTest]
    public IEnumerator GalleryCoversSkinsAndShardStockWithoutStandaloneCapsules()
    {
        var type=Game("AscentPanel");
        var host=new GameObject("Gallery test",typeof(RectTransform),typeof(Canvas));
        var oldSound=PlayerPrefs.GetInt("ascent.sound",-1);
        var oldMotion=PlayerPrefs.GetInt("ascent.motion",-1);
        var shots=Environment.GetEnvironmentVariable("ASCENT_SHOTS");
        void Capture(string name)
        {
            if(!string.IsNullOrEmpty(shots)) ScreenCapture.CaptureScreenshot(Path.Combine(shots,name+".png"));
        }
        void Restore(string key,int value)
        {
            if(value==-1) PlayerPrefs.DeleteKey(key);
            else PlayerPrefs.SetInt(key,value);
        }
        try
        {
            PlayerPrefs.SetInt("ascent.sound",1);
            PlayerPrefs.SetInt("ascent.motion",1);
            host.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            type.GetMethod("Install").Invoke(null,new object[]{host.transform});
            var view=host.GetComponentInChildren(type);
            type.GetMethod("Open").Invoke(view,null);
            Tap(view,"SHOP");
            var items=((Array)type.GetField("list",Instance).GetValue(view)).Cast<object>().ToArray();
            string Id(object x)=>(string)x.GetType().GetField("id").GetValue(x);
            Assert.AreEqual(42,items.Select(Id).Distinct().Count());
            CollectionAssert.AreEqual(new[]{"beard","turtle","sun_ducker","stripes","burponaut","flipshred","solmolt","nova","ember"},
                items.Take(9).Select(Id).ToArray());
            var visited=new System.Collections.Generic.HashSet<string>();
            foreach(string group in new[]{"SKINS","EMOTES","TRAILS + POSES","ICONS","TINTS","BANNERS"})
            {
                Tap(view,group);
                string starter=group switch {
                    "EMOTES"=>"WAVE EMOTE", "TRAILS + POSES"=>"ION TRAIL", "TINTS"=>"SLATE TINT",
                    "BANNERS"=>"SKYLINE BANNER", _=>null
                };
                if(starter!=null)
                    Assert.IsTrue(Labels(view).Any(x=>x.StartsWith("FREE AT ") && x.EndsWith(starter)),starter);
                var grid=(Transform)type.GetField("content",Instance).GetValue(view);
                if(group=="SKINS")
                {
                    foreach(var item in items.Take(9))
                    {
                        string name=Id(item).Replace('_',' ').ToUpperInvariant();
                        yield return AscentGalleryTests.CenterSkin(view,name);
                        int index=(int)type.GetField("selected",Instance).GetValue(view);
                        Assert.IsTrue(visited.Add(Id(items[index])),name);
                    }
                    yield return null;
                    yield return null;
                    Assert.AreEqual(3,grid.GetComponentsInChildren(Game("SkinPreview3D")).Length);
                    Assert.IsTrue(grid.GetComponentsInChildren(Game("SkinPreview3D")).Cast<Behaviour>().All(x=>!x.enabled));
                    Capture(group);
                    yield return null;
                    continue;
                }
                for(int i=0;i<10;i++) yield return null;
                foreach(Transform card in grid)
                {
                    if(!card.gameObject.activeSelf) continue;
                    var button=card.GetComponentInChildren(Type.GetType("UnityEngine.UI.Button, UnityEngine.UI",true));
                    Assert.IsNotNull(button);
                    ((UnityEngine.Events.UnityEvent)button.GetType().GetProperty("onClick").GetValue(button)).Invoke();
                    var selected=(int)type.GetField("selected",Instance).GetValue(view);
                    Assert.IsTrue(visited.Add(Id(items[selected])),Id(items[selected]));
                }
                if(group=="EMOTES")
                {
                    yield return null;
                    Capture(group);
                    yield return null;
                }
            }
            Assert.AreEqual(42,visited.Count);
            Tap(view,"SKINS");
            var labels=Labels(view);
            Assert.IsTrue(labels.Contains("SKINS"));
            Assert.IsFalse(labels.Any(x=>x=="APP STORE" || x=="SUITS" || x=="SHARDS" || x=="TRY" || x=="ORIGINALS" || x=="CAPSULES" || x.StartsWith("SOUND ")));
            CollectionAssert.Contains(labels,"FREE AT 20,000 T");
            Assert.IsTrue(labels.Any(x=>x.Contains("2,250 SHARDS")));
            yield return AscentGalleryTests.CenterSkin(view,"TURTLE");
            Assert.IsTrue(Labels(view).Any(x=>x.Contains("7,500 SHARDS")));
            yield return AscentGalleryTests.CenterSkin(view,"BEARD");
            yield return AscentGalleryTests.CenterSkin(view,"EMBER");
            yield return AscentGalleryTests.CenterSkin(view,"NOVA");
            CollectionAssert.Contains(Labels(view),"FREE AT 50,000 T");
            Assert.IsFalse(labels.Any(x=>x.Contains("Connect to see purchase options")));
            Tap(view,"ROAD");
            Assert.IsFalse(Labels(view).Any(x=>x.Contains("OPEN") || x.Contains("REPLAY")));
            Tap(view,"GOALS");
            Assert.IsTrue(Labels(view).Contains("GOAL CAPSULE"));
            Tap(view,"LOCKER");
            var locker=((Array)type.GetField("list",Instance).GetValue(view)).Cast<object>().Select(Id);
            CollectionAssert.Contains(locker,"beard");
        }
        finally
        {
            Restore("ascent.sound",oldSound);
            Restore("ascent.motion",oldMotion);
            host.SetActive(false);
            UnityEngine.Object.Destroy(host);
        }
    }

    [UnityTest]
    public IEnumerator RoadReusesRowsAndSurvivesReopening()
    {
        var type=Type.GetType("AscentPanel, Assembly-CSharp", true);
        var host=new GameObject("Ascent test",typeof(RectTransform),typeof(Canvas));
        try
        {
            var root=(RectTransform)host.transform;
            root.sizeDelta=new Vector2(1600,900);
            var install=type.GetMethod("Install");
            install.Invoke(null,new object[]{root});
            install.Invoke(null,new object[]{root});
            Assert.AreEqual(1,root.childCount);
            var view=host.GetComponentInChildren(type);
            var open=type.GetMethod("Open");
            var show=type.GetMethod("Show",BindingFlags.NonPublic|BindingFlags.Instance);
            open.Invoke(view,null);
            yield return null;
            for(int tab=0;tab<4;tab++)
            {
                show.Invoke(view,new object[]{tab,tab==0?int.MaxValue:0});
                yield return null;
                var content=(Transform)type.GetField("content",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(view);
                Assert.AreEqual(tab==1?3:8,content.childCount);
                Assert.IsFalse(Labels(view).Any(text=>text.Contains("/")), "Slash on Ascent tab "+tab);
            }
            root.GetChild(0).gameObject.SetActive(false);
            yield return null;
            root.GetChild(0).gameObject.SetActive(true);
            open.Invoke(view,null);
            yield return null;
            Assert.AreEqual(1,host.GetComponentsInChildren(type).Length);
        }
        finally { UnityEngine.Object.Destroy(host); }
    }
}
#endif
