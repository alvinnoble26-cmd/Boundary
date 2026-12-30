using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine.Purchasing;

#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
public static partial class ColiseumPlayScenarios
{
    public static System.Collections.IEnumerator DuelShowsEquippedFlairBeforePlay()
    {
        if(Application.isBatchMode) Assert.Ignore("Needs the rendered practice host.");
        var client=typeof(AscentCatalog).Assembly.GetType("AscentClient");
        const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
        var exchange=client.GetProperty("EditorExchange",flags);
        var owner=client.GetField("owner",flags);
        var state=client.GetField("state",flags);
        var localName=typeof(FirebaseManager).GetField("localName",flags);
        object oldName=localName.GetValue(null);
        object oldExchange=exchange.GetValue(null), oldOwner=owner.GetValue(null), oldState=state.GetValue(null);
        int prior=PlayerPrefs.GetInt("ascent.motion",-1);
        var shots=System.Environment.GetEnvironmentVariable("ASCENT_SHOTS");
        void Shot(string name)
        {
            if(!string.IsNullOrEmpty(shots)) ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shots,name+".png"));
        }
        try
        {
            PlayerPrefs.SetInt("ascent.motion",1);
            const string fixture="{\"token\":\"test\",\"remaining\":[5,3,1,1],\"owned\":[\"road-100\",\"road-150\",\"road-200\"],\"trail\":\"road-100\",\"emote\":\"road-150\",\"banner\":\"road-200\",\"equipped\":\"road-200\"}";
            exchange.SetValue(null,new System.Func<string,string>(_=>fixture));
            yield return EnterPracticeMenu();
            var read=(System.Threading.Tasks.Task<bool>)client.GetMethod("Send",flags).Invoke(null,new object[]{"read","",0,null});
            Assert.IsTrue(read.IsCompletedSuccessfully && read.Result);
            startedPractice=true;
            localName.SetValue(null,"OrbitPilot");
            typeof(GameManager).GetMethod("PlayFallbackCpuMatch",BindingFlags.NonPublic|BindingFlags.Instance)
                .Invoke(GameManager.I,new object[]{false});
            yield return Until(()=>GameObject.Find("Orbital duel"),"No pre-match cards",45);
            var faceoff=GameObject.Find("Orbital duel");
            float begin=Time.unscaledTime;
            yield return new WaitForSecondsRealtime(.82f);
            Assert.AreEqual(0,Time.timeScale);
            Assert.AreEqual(2,faceoff.GetComponentsInChildren<SkinPreview3D>().Length);
            var names=faceoff.GetComponentsInChildren<UnityEngine.UI.Text>().Select(x=>x.text).ToArray();
            CollectionAssert.Contains(names,"OrbitPilot");
            CollectionAssert.Contains(names,typeof(GameManager).GetProperty("CpuOpponentName",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(GameManager.I));
            foreach(var item in new[]{"Wave emote","Ion trail","Skyline banner"})
                Assert.AreEqual(1,faceoff.GetComponentsInChildren<Transform>().Count(x=>x.name=="Ascent "+item),item);
            Shot("MATCHUP");
            yield return Until(()=>!faceoff,"Matchup did not finish",6);
            float elapsed=Time.unscaledTime-begin;
            Debug.Log("Duel opening elapsed seconds "+elapsed);
            Assert.That(elapsed,Is.InRange(3.75f,4.5f));
            yield return Until(()=>GameObject.Find("My auto emote"),"No local Wave",2);
            Assert.Greater(Time.timeScale,0);
            rider=Object.FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None).Single(x=>x.isOwner && !x.IsCpuControlled);
            var trails=rider.GetComponentsInChildren<TrailRenderer>().Where(x=>x.name=="Ascent wake").ToArray();
            Assert.AreEqual(2,trails.Length);
            rider.SetPracticeAutopilot(true);
            rider.SetCpuInput(Vector3.forward,false);
            yield return Until(()=>trails.All(x=>x.emitting && x.enabled && !x.forceRenderingOff &&
                x.sharedMaterial && x.positionCount>2),"Moving fighter has no trail",3);
            yield return new WaitForSecondsRealtime(.25f);
            var edges=GameObject.Find("First-person trail").GetComponent<CanvasGroup>();
            Assert.Greater(edges.alpha,0);
            Assert.IsFalse(edges.blocksRaycasts);
            Shot("WAVE-AND-TRAIL");
            rider.SetPracticeAutopilot(false);
            yield return Until(()=>!GameObject.Find("My auto emote"),"Entry emote never cleared",4);
            var actor=rider.GetComponent<BoundaryPlayerState>();
            Assert.IsTrue(BoundaryPlayerState.TryGetOpponent(actor,out var rival));
            Assert.IsNull(rival.GetComponent<AscentAppearance>());
            typeof(BoundaryPlayerState).GetMethod("BeginColiseumRespawn",BindingFlags.NonPublic|BindingFlags.Instance)
                .Invoke(rival,new object[]{BoundaryMatchController.Instance,false});
            yield return Until(()=>GameObject.Find("My auto emote"),"No reaction to an opponent knockout",2);
            Assert.AreEqual(1,Object.FindObjectsByType<CanvasGroup>(FindObjectsSortMode.None).Count(x=>x.name=="First-person trail"));
        }
        finally
        {
            exchange.SetValue(null,oldExchange);
            localName.SetValue(null,oldName);
            owner.SetValue(null,oldOwner);
            state.SetValue(null,oldState);
            if(prior<0) PlayerPrefs.DeleteKey("ascent.motion"); else PlayerPrefs.SetInt("ascent.motion",prior);
        }
    }

    public static System.Collections.IEnumerator AscentButtonOpensRoadAndShopWithAudio()
    {
        var client=typeof(AscentCatalog).Assembly.GetType("AscentClient");
        const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
        var exchange=client.GetProperty("EditorExchange",flags);
        var owner=client.GetField("owner",flags);
        var state=client.GetField("state",flags);
        object oldExchange=exchange.GetValue(null),oldOwner=owner.GetValue(null),oldState=state.GetValue(null);
        int sound=PlayerPrefs.GetInt("ascent.sound",-1);
        var shots=System.Environment.GetEnvironmentVariable("ASCENT_SHOTS");
        void Capture(string name)
        {
            if(!string.IsNullOrEmpty(shots))
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shots,name+".png"));
        }
        try
        {
            const string fixture="{\"token\":\"menu\",\"remaining\":[5,3,1,1],\"earned\":30000,\"trophies\":50000,\"manualRoad\":true,\"roadClaims\":[],\"owned\":[\"road-200\"],\"banner\":\"road-200\"}";
            exchange.SetValue(null,new System.Func<string,string>(_=>fixture));
            yield return EnterPracticeMenu();
            yield return Until(()=>Object.FindFirstObjectByType<AscentPanel>()!=null,"Ascent menu did not load",15);
            var view=Object.FindFirstObjectByType<AscentPanel>();
            yield return new WaitForSecondsRealtime(1.15f);
            var main=view.transform.parent;
            var entry=main.Find("SkinButton").GetComponent<UnityEngine.UI.Button>();
            var play=main.Find("PlayButton");
            var settings=main.Find("OptionsButton").GetComponent<UnityEngine.UI.Button>();
            var tutorial=main.Find("EZ Tutorial Entry/Tutorial").GetComponent<UnityEngine.UI.Button>();
            var ascentLabel=entry.GetComponentInChildren<TMPro.TMP_Text>();
            var settingsLabel=settings.GetComponentInChildren<TMPro.TMP_Text>();
            Assert.AreEqual("ASCENT",ascentLabel.text);
            Assert.AreEqual("SETTINGS",settingsLabel.text);
            Assert.AreEqual(settingsLabel.fontSize,ascentLabel.fontSize,.01f);
            Assert.IsFalse(ascentLabel.isTextTruncated || settingsLabel.isTextTruncated);
            Assert.AreEqual(1,ascentLabel.textInfo.lineCount);
            Assert.AreEqual(1,settingsLabel.textInfo.lineCount);
            var corners=new Vector3[4];
            Rect Bounds(Transform t)
            {
                ((RectTransform)t).GetWorldCorners(corners);
                return new Rect(corners[0],corners[2]-corners[0]);
            }
            var left=Bounds(entry.transform);
            var right=Bounds(settings.transform);
            var below=Bounds(tutorial.transform);
            Assert.AreEqual((left.xMax+right.xMin)*.5f,below.center.x,1f);
            Assert.AreEqual(Bounds(play).center.x,below.center.x,1f);
            Assert.Less(below.yMax,Mathf.Min(left.yMin,right.yMin));
            Assert.Less(main.InverseTransformPoint(entry.transform.position).y,main.InverseTransformPoint(play.position).y);
            Assert.Less(main.InverseTransformPoint(entry.transform.position).x,main.InverseTransformPoint(play.position).x);
            Assert.IsFalse(view.transform.Find("EZ Career"));
            Assert.IsEmpty(view.GetComponentsInChildren<TMPro.TMP_Text>());
            Assert.IsFalse(main.GetComponentsInChildren<TMPro.TMP_Text>().Any(t=>t.text=="SKINS"));
            Assert.AreEqual(1,main.GetComponentsInChildren<TMPro.TMP_Text>().Count(t=>t.text=="ASCENT"));
            var source=SfxManager.I.GetComponent<AudioSource>();
            PlayerPrefs.SetInt("ascent.sound",0);
            void CheckTarget(UnityEngine.UI.Button button)
            {
                Canvas.ForceUpdateCanvases();
                var canvas=button.GetComponentInParent<Canvas>().rootCanvas;
                var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                var system=UnityEngine.EventSystems.EventSystem.current;
                var pointer=new UnityEngine.EventSystems.PointerEventData(system) {
                    position=RectTransformUtility.WorldToScreenPoint(camera,button.transform.position)
                };
                var hits=new List<UnityEngine.EventSystems.RaycastResult>();
                system.RaycastAll(pointer,hits);
                Assert.IsNotEmpty(hits);
                Assert.AreSame(button,hits[0].gameObject.GetComponentInParent<UnityEngine.UI.Button>(),
                    "Tap intercepted by "+hits[0].gameObject.name);
            }
            void Tap(string text)
            {
                var labels=view.GetComponentsInChildren<TMPro.TMP_Text>();
                Assert.IsFalse(labels.Any(t=>t.text.Contains("/")),"Slash in "+text+" view");
                var button=labels.First(t=>t.text==text).GetComponentInParent<UnityEngine.UI.Button>();
                CheckTarget(button);
                button.onClick.Invoke();
            }
            CheckTarget(entry);
            CheckTarget(settings);
            CheckTarget(tutorial);
            Capture("MENU");
            yield return null;
            source.Stop();
            entry.onClick.Invoke();
            Assert.IsTrue(source.isPlaying,"Ascent should play the menu click");
            yield return new WaitForSecondsRealtime(.55f);
            Assert.IsTrue(view.GetComponentsInChildren<Transform>().Any(t=>t.name=="EZ Track"));
            Assert.IsTrue(view.GetComponentsInChildren<Transform>().Any(t=>t.name=="EZ Equipped"));
            Capture("MENU-ROAD");
            yield return null;
            Tap("SHOP");
            yield return new WaitForSecondsRealtime(.6f);
            Assert.AreEqual(3,view.GetComponentsInChildren<Transform>().Count(t=>t.name=="EZ Portrait"));
            Capture("MENU-SHOP");
            yield return null;
            source.Stop();
            Tap("EMOTES");
            Assert.IsTrue(source.isPlaying,"Dynamically created controls must play audio");
            Assert.IsFalse(view.GetComponentsInChildren<TMPro.TMP_Text>().Any(t=>t.text.StartsWith("SOUND ")));
            // Allow the replacement canvas graphics to render before the next pointer hit test.
            yield return null;
            source.Stop();
            Tap("TINTS");
            Assert.IsTrue(source.isPlaying,"Old shop mute must not silence the shared click");
            yield return null;
            Tap("GOALS");
            yield return null;
            Tap("LOCKER");
            yield return null;
            Tap("BACK");
            yield return null;
            CheckTarget(entry);
            Assert.IsEmpty(view.GetComponentsInChildren<TMPro.TMP_Text>());
        }
        finally
        {
            exchange.SetValue(null,oldExchange);
            owner.SetValue(null,oldOwner);
            state.SetValue(null,oldState);
            if(sound<0) PlayerPrefs.DeleteKey("ascent.sound");
            else PlayerPrefs.SetInt("ascent.sound",sound);
        }
    }
}
#endif

public class AscentTests
{
    [Test]
    public void PartialStoreRefreshKeepsPricesForSuccessfulShardProducts()
    {
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
        const string prefix="com.alvin.entropy.shards.";
        var root=new GameObject("Price refresh fixture");
        root.SetActive(false); // Avoid connecting to the store.
        try
        {
            var store=root.AddComponent<SkinPurchaseManager>();
            var type=typeof(SkinPurchaseManager);
            var prices=(Dictionary<string,string>)type.GetField("localizedPrices",flags).GetValue(store);
            prices[prefix+"500"]="$0.49";
            prices[prefix+"2600"]="$2.49";
            prices[prefix+"5300"]="$4.99";
            prices[prefix+"25000"]="$19.99";
            var missing=new List<ProductDefinition>{new ProductDefinition(prefix+"500",ProductType.Consumable)};
            var failure=System.Activator.CreateInstance(typeof(ProductFetchFailed),flags,null,new object[]{missing,"Partial fetch"},null);
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning,"[SkinShop] Product fetch failed: "+failure);
            type.GetMethod("OnProductsFetchFailed",flags).Invoke(store,new[]{failure});
            Assert.IsFalse(prices.ContainsKey(prefix+"500"));
            Assert.AreEqual("$2.49",prices[prefix+"2600"]);
            Assert.AreEqual("$4.99",prices[prefix+"5300"]);
            Assert.AreEqual("$19.99",prices[prefix+"25000"]);
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void RestoreOnlyAcceptsAppleNonConsumableSkins()
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var canRestore = typeof(SkinPurchaseManager).GetMethod("RestorableSkin", flags);
        var isApple = typeof(FirebaseManager).GetMethod("IsAppleSkinRecord", flags);
        foreach (string id in new[]{"turtle","sun_ducker","stripes","burponaut","flipshred","solmolt","nova","ember"})
        {
            string product = "com.alvin.entropy.skin." + id.Replace("_", "");
            Assert.IsTrue((bool)canRestore.Invoke(null,new object[]{product,true}),id);
            Assert.IsFalse((bool)canRestore.Invoke(null,new object[]{product,false}),id);
            Assert.IsTrue((bool)isApple.Invoke(null,new object[]{id,"apple_iap",product,"tx"}));
            Assert.IsFalse((bool)isApple.Invoke(null,new object[]{id,"apple_iap",product,""}));
            Assert.IsFalse((bool)isApple.Invoke(null,new object[]{id,"apple_iap","com.alvin.entropy.skin.other","tx"}));
            foreach (var source in new[]{"default","road","capsule","shards","ascent","choice","bundle"})
                Assert.IsFalse((bool)isApple.Invoke(null,new object[]{id,source,product,"tx"}),source);
        }
        foreach (var id in new[]{null,"","beard","turtle","emote-1","com.alvin.entropy.skin.beard",
            "com.alvin.entropy.shards.500","com.alvin.entropy.shards.2600","com.alvin.entropy.shards.5300","com.alvin.entropy.shards.25000"})
            Assert.IsFalse((bool)canRestore.Invoke(null,new object[]{id,true}),id);
    }

    [Test]
    public void RestoreRequiresMatchingServerConfirmationAndReportsEmptyOrPartialResults()
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var confirm = typeof(FirebaseManager).GetMethod("ConfirmedAppleSkin", flags);
        const string valid = "{\"owned\":true,\"skinId\":\"turtle\"}";
        Assert.IsTrue((bool)confirm.Invoke(null,new object[]{SkinPurchaseManager.TurtleProductId,valid}));
        Assert.IsFalse((bool)confirm.Invoke(null,new object[]{SkinPurchaseManager.SunDuckerProductId,valid}));
        foreach (string reply in new[]{null,"","broken","{}","{\"owned\":true}",
            "{\"skinId\":\"turtle\",\"owned\":false}","{\"skinId\":\"turtle\",\"owned\":true,\"revoked\":true}"})
            Assert.IsFalse((bool)confirm.Invoke(null,new object[]{SkinPurchaseManager.TurtleProductId,reply}));
        var summary = typeof(SkinPurchaseManager).GetMethod("RecoverySummary", flags);
        Assert.AreEqual("No App Store skin purchases found.",summary.Invoke(null,new object[]{0,0}));
        Assert.AreEqual("2 App Store skins verified.",summary.Invoke(null,new object[]{2,0}));
        StringAssert.Contains("Try again",(string)summary.Invoke(null,new object[]{1,1}));
        StringAssert.Contains("Try again",(string)summary.Invoke(null,new object[]{0,1}));
    }

    [TestCase(0,5)] [TestCase(4,5)] [TestCase(5,20)] [TestCase(9,20)] [TestCase(10,20)]
    [TestCase(999,1000)] [TestCase(1000,1250)] [TestCase(19999,20000)] [TestCase(20000,21000)]
    [TestCase(49999,50000)] [TestCase(50000,-1)] [TestCase(50001,-1)]
    public void NextMilestone(int trophies,int expected)
    {
        var c = AscentCatalog.Load();
        int i = c.Next(trophies);
        Assert.AreEqual(expected,i < 0 ? -1 : c.road[i].at);
    }

    [Test] public void LocalPricesAndExactTopUps()
    {
        decimal[] prices={.49m,2.49m,4.99m};
        CollectionAssert.AreEqual(new[]{3,0,0},SkinPurchaseManager.LowestCost(1500,prices));
        CollectionAssert.AreEqual(new[]{6,0,2},SkinPurchaseManager.LowestCost(15000,prices));
        CollectionAssert.AreEqual(new[]{5,0,0},SkinPurchaseManager.LowestCost(2500,prices));
        CollectionAssert.AreEqual(new[]{10,0,0},SkinPurchaseManager.LowestCost(5000,prices));
        CollectionAssert.AreEqual(new[]{0,1,0},SkinPurchaseManager.LowestCost(2501,prices));
        CollectionAssert.AreEqual(new[]{0,0,1},SkinPurchaseManager.LowestCost(5000,new[]{0m,0m,9.99m}));
    }

    [Test]
    public void VaultIsAConsumableAndUsesActualStorePrices()
    {
        Assert.IsTrue(SkinPurchaseManager.IsSupportedProduct("com.alvin.entropy.shards.25000"));
        Assert.IsFalse(SkinPurchaseManager.IsSupportedProduct("com.alvin.entropy.shards.25001"));
        decimal[] prices={.49m,2.49m,4.99m,19.99m};
        CollectionAssert.AreEqual(new[]{0,0,0,1},SkinPurchaseManager.LowestCost(24750,prices));
        CollectionAssert.AreEqual(new[]{0,0,0,1},SkinPurchaseManager.LowestCost(32000,prices));
        CollectionAssert.AreEqual(new[]{1,0,0,1},SkinPurchaseManager.LowestCost(32001,prices));
        CollectionAssert.AreEqual(new[]{0,0,4,0},SkinPurchaseManager.LowestCost(24000,prices));
        prices[3]=0;
        Assert.AreEqual(0,SkinPurchaseManager.LowestCost(32000,prices)[3]);
        prices[3]=29.99m;
        Assert.AreEqual(0,SkinPurchaseManager.LowestCost(32000,prices)[3]);
    }

    [Test]
    public void EveryThresholdAdvancesOnceAndStopsAfterTheSummit()
    {
        var c=AscentCatalog.Load();
        for(int i=0;i<c.road.Length;i++)
        {
            var node=c.road[i];
            Assert.AreSame(node,c.Find(node.id));
            Assert.AreEqual(i,c.Next(node.at-1));
            Assert.AreEqual(i==c.road.Length-1?-1:i+1,c.Next(node.at));
        }
        Assert.AreEqual(-1,c.Next(50000));
    }

    [Test]
    public void NewHeroesAndLegacyLooksFitRigWithoutPhysicsAndHaveAnimatedGeometry()
    {
        var c=AscentCatalog.Load();
        var shader=Resources.Load<Shader>("AscentEnamel");
        Assert.IsNotNull(shader);
        Assert.IsFalse(ShaderUtil.ShaderHasError(shader));
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Items/Models & Prefabs/Player.prefab");
        var looks=new HashSet<string>();
        foreach(var item in c.shop.Where(x=>x.Skin).Concat(c.skins.Where(x=>x.id=="nova" || x.id=="ember")))
        {
            var player=Object.Instantiate(prefab);
            try
            {
                var count=player.GetComponentsInChildren<Collider>(true).Length;
                var appearance=player.AddComponent<AscentAppearance>();
                typeof(AscentAppearance).GetMethod("Apply",BindingFlags.Instance|BindingFlags.NonPublic)
                    .Invoke(appearance,new object[]{item,true});
                var root=player.transform.Find("Visual/Tilt/EquippedSkin");
                Assert.IsNotNull(root,item.id);
                Assert.IsFalse(player.transform.Find("Visual/Tilt/Capsule").gameObject.activeSelf);
                Assert.IsFalse(player.transform.Find("eye").gameObject.activeSelf);
                Assert.AreEqual(count,player.GetComponentsInChildren<Collider>(true).Length);
                Assert.IsEmpty(root.GetComponentsInChildren<Rigidbody>(true));
                Assert.IsEmpty(root.GetComponentsInChildren<Collider>(true));
                var meshes=root.GetComponentsInChildren<MeshFilter>();
                Assert.AreEqual(3,meshes.Length);
                foreach(var part in meshes)
                {
                    Assert.AreEqual(root.gameObject.layer,part.gameObject.layer);
                    Assert.AreSame(shader,part.GetComponent<Renderer>().sharedMaterial.shader);
                    Assert.Less(part.sharedMesh.vertexCount,12000);
                    Assert.AreEqual(part.sharedMesh.vertexCount,part.sharedMesh.colors32.Length);
                }
                var gear=root.Find("Crest");
                var before=gear.localToWorldMatrix;
                var rig=root.GetComponent("AscentSuit");
                rig.GetType().GetMethod("Sample",BindingFlags.Instance|BindingFlags.NonPublic)
                    .Invoke(rig,new object[]{.31f});
                Assert.AreNotEqual(before,gear.localToWorldMatrix,item.id);
                Assert.IsTrue(looks.Add(string.Join(",",meshes.Select(x=>x.sharedMesh.bounds.ToString("F4")))),item.id);
            }
            finally { Object.DestroyImmediate(player); }
        }
        Assert.AreEqual(8,looks.Count);
    }

    [Test]
    public void FourPoseCurvesAreDistinctAndLandAtRest()
    {
        var method=typeof(AscentAppearance).Assembly.GetType("AscentStyle")
            .GetMethod("Victory",BindingFlags.NonPublic|BindingFlags.Static);
        var mids=new HashSet<Quaternion>();
        for(int pose=1;pose<=4;pose++)
        {
            foreach(float t in new[]{0f,.4f,1f})
            {
                object[] args={pose,t,null,null};
                method.Invoke(null,args);
                if(t==.4f) Assert.IsTrue(mids.Add((Quaternion)args[3]));
                else
                {
                    Assert.That(((Vector3)args[2]).magnitude,Is.LessThan(.001f));
                    Assert.That(Quaternion.Angle(Quaternion.identity,(Quaternion)args[3]),Is.LessThan(.01f));
                }
            }
        }
    }

    [Test] public void EconomyMatchesPlan()
    {
        var c = AscentCatalog.Load();
        Assert.AreEqual(122,c.road.Length);
        Assert.IsTrue(c.road.Select(x=>x.at).SequenceEqual(c.road.Select(x=>x.at).Distinct().OrderBy(x=>x)));
        Assert.IsFalse(c.road.Any(x=>x.name=="Shards"));
        var capsules=c.road.Where(x=>x.capsule).ToArray();
        Assert.AreEqual(113,capsules.Length);
        Assert.AreEqual(68,capsules.Count(x=>x.at<=15000));
        Assert.IsTrue(c.road.All(x=>x.capsule==(x.dots>0)));
        CollectionAssert.AreEqual(new[]{10,20,50,125,500},c.capsuleLevels.Select(x=>x.shards));
        for(int i=0;i<c.capsuleLevels.Length;i++)
        {
            var level=c.capsuleLevels[i];
            Assert.AreEqual(100,level.odds.Sum());
            Assert.IsTrue(level.odds.All(x=>x>=0));
            Assert.AreEqual(0,level.odds.Take(i).Sum());
            Assert.Greater(level.odds[i],0);
        }
        Assert.AreEqual(4380,capsules.Sum(x=>x.Level.shards));
        Assert.AreEqual(611670,capsules.Sum(x=>x.Level.odds.Select((p,i)=>p*c.capsuleLevels[i].shards).Sum()));
        Assert.AreEqual(5,c.road.Last().dots);
        Assert.IsTrue(capsules.Where(x=>x.name=="Capsule").All(x=>x.Label==x.Level.name+" capsule"));
        Assert.AreEqual(52950,c.shop.Sum(x=>x.amount));
        Assert.AreEqual(79250,c.skins.Sum(x=>x.amount));
        Assert.AreEqual(185,c.shop.Concat(c.choices).Concat(c.road).Concat(c.mastery).Concat(c.skins).Select(x=>x.id).Distinct().Count());
        Assert.AreEqual(AscentCatalog.Chapters.Length,AscentCatalog.Thresholds.Length);
        for (int i=0;i<AscentCatalog.Thresholds.Length;i++) Assert.AreEqual(i,AscentCatalog.Chapter(AscentCatalog.Thresholds[i]));
        foreach(var hero in c.skins)
        {
            Assert.IsTrue(hero.Skin);
            Assert.IsNull(c.Find(hero.id),"Original characters must not use the procedural suit renderer");
            if(hero.at>0)
            {
                Assert.AreEqual(hero.id=="turtle"?2250:22500,hero.amount);
                Assert.AreEqual(hero.id,c.road.Single(x=>x.at==hero.at).skin);
            }
        }
        Assert.AreEqual(20000,c.Character("turtle").at);
        Assert.AreEqual(50000,c.Character("solmolt").at);
        Assert.AreEqual(8,c.skins.Count(x=>x.amount>0));
        Assert.AreEqual(0,c.Character("beard").amount);
        CollectionAssert.AreEqual(new[]{7500,7500,15000,22500,1000,1000},
            new[]{"sun_ducker","stripes","burponaut","flipshred","nova","ember"}.Select(id=>c.Character(id).amount));
        CollectionAssert.AreEqual(new[]{3,3,5},c.mastery.Select(x=>x.amount));
        foreach(var crest in c.mastery) Assert.AreSame(crest,c.Find(crest.id));
    }

    [Test]
    public void CollectionsOnlyContainPricedStockAndDeductEveryOwnedSubset()
    {
        var catalog=AscentCatalog.Load();
        var stock=catalog.skins.Concat(catalog.shop).Where(x=>x.amount>0).ToDictionary(x=>x.id);
        var totals=new Dictionary<string,int>{{"solar",12000},{"nova",5500},{"tidal",4650},{"void",1650}};
        CollectionAssert.AreEquivalent(totals.Keys,catalog.bundles.Select(x=>x.id));
        foreach(var set in catalog.bundles)
        {
            Assert.AreEqual(set.items.Length,set.items.Distinct().Count());
            var prices=set.items.Select(id=>stock[id].amount).ToArray();
            for(int mask=0;mask<(1<<prices.Length);mask++)
            {
                int owned=prices.Where((price,i)=>(mask & (1<<i))!=0).Sum();
                int missing=prices.Where((price,i)=>(mask & (1<<i))==0).Sum();
                Assert.AreEqual(totals[set.id]-owned,missing);
            }
        }
    }

    [Test]
    public void CapsuleGesturesRequireDistanceAndDirection()
    {
        var method=typeof(AscentPanel).GetMethod("ValidSwipe",BindingFlags.NonPublic|BindingFlags.Static);
        bool Valid(Vector2 delta,int step)=>(bool)method.Invoke(null,new object[]{delta,step});
        Assert.IsFalse(Valid(Vector2.zero,0));
        Assert.IsFalse(Valid(Vector2.right*55,0));
        Assert.IsFalse(Valid(Vector2.left*200,0));
        Assert.IsFalse(Valid(new Vector2(90,280),0));
        Assert.IsTrue(Valid(new Vector2(100,20),0));
        Assert.IsTrue(Valid(Vector2.up*100,1));
        Assert.IsTrue(Valid(Vector2.left*100,2));
        Assert.IsTrue(Valid(Vector2.down*100,3));
        Assert.IsTrue(Valid(Vector2.up*100,4));
        Assert.IsFalse(Valid(Vector2.up*100,5));
    }
}
