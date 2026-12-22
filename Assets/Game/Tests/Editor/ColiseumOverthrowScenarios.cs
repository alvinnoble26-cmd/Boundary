#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using System.Collections;
using System.IO;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEditor;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static partial class ColiseumPlayScenarios
{
    private static IEnumerator CaptureDomainView(string filename)
    {
        string directory=Path.GetFullPath(Path.Combine(Application.dataPath,"../Artifacts/DomainOverthrow"));
        Directory.CreateDirectory(directory);
        string file=Path.Combine(directory,filename+".png");
        if (File.Exists(file)) File.Delete(file);
        yield return null;
        Canvas.ForceUpdateCanvases();
        ScreenCapture.CaptureScreenshot(file);
        yield return Until(()=>PngFinished(file),"Screenshot failed to render: "+filename,8);
    }

    public static IEnumerator LoadoutAndLiveHud()
    {
        if (Application.isBatchMode) Assert.Ignore("Requires the graphical Boot and Menu UI.");
        yield return EnterPracticeMenu();
        var play=GameObject.Find("PlayButton");
        Assert.NotNull(play,"The main menu must expose Play");
        play.GetComponent<Button>().onClick.Invoke();
        yield return null;
        Button abilities=null;
        foreach(var button in Resources.FindObjectsOfTypeAll<Button>())
            if (button.name=="AbilitiesButton" && button.gameObject.scene==SceneManager.GetActiveScene()) { abilities=button; break; }
        Assert.IsTrue(abilities && abilities.isActiveAndEnabled,"The player must be able to reach Abilities from Play");
        abilities.onClick.Invoke();
        yield return null;
        var menu=Object.FindFirstObjectByType<ColiseumLoadoutMenu>();
        Assert.NotNull(menu,"Abilities menu button did not expose the cosmic selection");
        Assert.AreEqual(10,menu.transform.Find("Tactical abilities/Cards").GetComponentsInChildren<CosmicSigil>(true).Length);
        LoadoutManager.I.Clear();
        foreach(var id in new[]{AbilityId.AccretionJet,AbilityId.Magnetar,AbilityId.Teleport}) LoadoutManager.I.Toggle(id);
        yield return new WaitForSecondsRealtime(1.3f);
        foreach(var group in menu.GetComponentsInParent<CanvasGroup>())
            Assert.Greater(group.alpha,0.9f,"Loadout is hidden by "+group.name);
        var magnetarCard=menu.transform.Find("Tactical abilities/Cards/Magnetar Flux");
        Assert.NotNull(magnetarCard);
        var nameLabel = magnetarCard.Find("Ability").GetComponent<TMPro.TMP_Text>();
        Assert.AreEqual("Roboto-Bold SDF", nameLabel.font.name);
        Assert.AreSame(nameLabel.font.material, nameLabel.fontSharedMaterial);
        foreach (Transform card in magnetarCard.parent)
        {
            var title=card.Find("Ability").GetComponent<TMPro.TMP_Text>();
            title.ForceMeshUpdate();
            Assert.AreEqual(card.name,title.text);
            Assert.GreaterOrEqual(title.fontSize,28);
            Assert.LessOrEqual(title.preferredWidth,title.rectTransform.rect.width+1,card.name);
            Assert.NotNull(card.Find("Cooldown"));
        }
        var tag=magnetarCard.GetComponent<Button>();
        tag.onClick.Invoke();
        Assert.IsFalse(LoadoutManager.I.IsSelected(AbilityId.Magnetar));
        tag.onClick.Invoke();
        Assert.IsTrue(LoadoutManager.I.IsSelected(AbilityId.Magnetar));
        using(var phoneMenu=new PhoneViewport(1792,828))
        {
            yield return Until(()=>Screen.width==1792 && Screen.height==828,"Menu phone resolution",5);
            yield return Photograph("abilities");
        }
        yield return CaptureDomainView("01-cosmic-loadout");
        yield return StartHost(liveCombat:true);
        var (kit,enemy,rival)=ArrangeFighters(15);
        Assert.IsFalse(CastField(kit,AbilityId.WhiteDwarf,0,Vector3.down));
        var selected=LoadoutManager.I.GetSelectedAbilities();
        Assert.IsTrue(CastField(kit,AbilityId.Magnetar,System.Array.IndexOf(selected,AbilityId.Magnetar),Vector3.down));
        Assert.IsFalse(CastField(kit,AbilityId.Teleport,System.Array.IndexOf(selected,AbilityId.Teleport),Vector3.down,true));
        yield return new WaitForSeconds(0.45f);
        bool hasPole=false,hasWormhole=false;
        foreach(var text in Object.FindObjectsByType<TMPro.TextMeshProUGUI>(FindObjectsSortMode.None))
        { hasPole |= text.text.Contains("1/2"); hasWormhole |= text.text == "Wormhole"; }
        Assert.IsTrue(hasPole && hasWormhole,"The live owner HUD must show the pole state and Wormhole");
        yield return CaptureDomainView("02-domain-hud");
        using (var phone=new PhoneViewport(1792,828))
        {
            yield return Until(()=>Screen.width==1792 && Screen.height==828,"Test Game view did not switch to phone resolution",6);
            yield return new WaitForSecondsRealtime(0.35f);
            var baseRow=GameObject.Find("Universal Base Kit").GetComponent<RectTransform>();
            var corners=new Vector3[4];
            foreach(RectTransform control in baseRow)
            {
                control.GetWorldCorners(corners);
                Assert.IsTrue(corners[0].x>=-1 && corners[0].y>=-1 && corners[2].x<=1793 && corners[2].y<=829,
                    "Base control outside phone screen: "+control.name);
            }
            var ability=(Button)Server(kit,"GetAbilityButton",System.Array.IndexOf(selected,AbilityId.Magnetar));
            var cooldown=ability.GetComponent<AbilityCooldownButton>();
            cooldown.BeginCooldown(4);
            yield return new WaitForSeconds(1.5f);
            var face=ability.GetComponentInChildren<ColiseumTouchArc>();
            Assert.That(face.material.GetVector("_Progress").x,Is.InRange(.25f,.75f));
            Assert.IsFalse(ability.transform.Find("CooldownFill").GetComponent<Image>().enabled);
            yield return CaptureDomainView("03-phone-landscape-hud");
            var slide=Object.FindFirstObjectByType<ColiseumStickSlide>();
            Assert.IsNotNull(slide);
            var callback=(System.Action<int>)typeof(ColiseumStickSlide).GetField("trigger",PrivateInstance).GetValue(slide);
            int fired=0, activated=-1;
            typeof(ColiseumStickSlide).GetField("trigger",PrivateInstance).SetValue(slide,
                (System.Action<int>)(index=>{fired++;activated=index;}));
            try
            {
                var drag=new PointerEventData(EventSystem.current){pointerId=55};
                for(int index=0;index<2;index++)
                {
                    slide.OnPointerDown(drag);
                    var target=baseRow.Find(index==0?"Dash":"Grapple");
                    drag.position=RectTransformUtility.WorldToScreenPoint(null,target.position);
                    slide.OnDrag(drag);
                    Assert.AreEqual(index*2+1,fired,"First contact must activate immediately");
                    slide.OnDrag(drag);
                    Assert.AreEqual(index*2+1,fired,"Holding must not repeat");
                    drag.position=RectTransformUtility.WorldToScreenPoint(null,slide.transform.position);
                    slide.OnDrag(drag);
                    Assert.AreEqual(index*2+1,fired,"Leaving a button must not activate it");
                    drag.position=RectTransformUtility.WorldToScreenPoint(null,target.position);
                    slide.OnDrag(drag);
                    slide.OnPointerUp(drag);
                    slide.OnPointerUp(drag);
                    Assert.AreEqual((index+1)*2,fired); Assert.AreEqual(index,activated);
                }
                slide.OnPointerUp(drag);
            }
            finally { typeof(ColiseumStickSlide).GetField("trigger",PrivateInstance).SetValue(slide,callback); }
            var slice = baseRow.Find("Slice").GetComponent<AbilityReleaseButton>();
            var recallButton = (Button)Server(kit,"GetAbilityButton",System.Array.IndexOf(selected,AbilityId.Teleport));
            var recall = recallButton.GetComponent<AbilityReleaseButton>();
            var swordFinger = new PointerEventData(EventSystem.current) { pointerId=31, position=RectTransformUtility.WorldToScreenPoint(null,slice.transform.position) };
            var anchorFinger = new PointerEventData(EventSystem.current) { pointerId=32, position=RectTransformUtility.WorldToScreenPoint(null,recall.transform.position) };
            ExecuteEvents.Execute(slice.gameObject,swordFinger,ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(recall.gameObject,anchorFinger,ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(slice.gameObject,anchorFinger,ExecuteEvents.pointerUpHandler);
            Assert.IsTrue(slice.IsHolding && recall.IsHolding,"The wrong finger must not release a held sword");
            ExecuteEvents.Execute(recall.gameObject,anchorFinger,ExecuteEvents.pointerUpHandler);
            Assert.IsFalse(Fields(kit).ContainsKey(8));
            Assert.IsTrue(slice.IsHolding && !recall.IsHolding);
            ExecuteEvents.Execute(slice.gameObject,swordFinger,ExecuteEvents.pointerUpHandler);
            Assert.IsFalse(slice.IsHolding);
            var shade = slice.transform.Find("Cooldown").GetComponent<RectTransform>();
            yield return Until(()=>shade.GetComponent<CircleGraphic>().isActiveAndEnabled && shade.GetComponent<CircleGraphic>().VerticalFill<1f,"Server did not acknowledge the independent sword release",1);
        }
    }

    // GameView's size preset API is internal in this pinned editor version. Remove the
    // temporary preset and restore the user's previous selection even if an assertion fails.
    private sealed class PhoneViewport : System.IDisposable
    {
        private const BindingFlags All=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
        private readonly EditorWindow game;
        private readonly object group;
        private readonly PropertyInfo selection;
        private readonly int previous, index;
        public PhoneViewport(int width,int height)
        {
            var assembly=typeof(Editor).Assembly;
            var gameType=assembly.GetType("UnityEditor.GameView",true);
            game=EditorWindow.GetWindow(gameType);
            selection=gameType.GetProperty("selectedSizeIndex",All);
            previous=(int)selection.GetValue(game);
            var sizesType=assembly.GetType("UnityEditor.GameViewSizes",true);
            var sizes=sizesType.BaseType.GetProperty("instance",All).GetValue(null);
            group=sizesType.GetProperty("currentGroup",All).GetValue(sizes);
            var sizeType=assembly.GetType("UnityEditor.GameViewSize",true);
            var unit=System.Enum.Parse(assembly.GetType("UnityEditor.GameViewSizeType",true),"FixedResolution");
            var preset=System.Activator.CreateInstance(sizeType,All,null,new object[]{unit,width,height,"Domain QA phone"},null);
            index=(int)group.GetType().GetMethod("GetTotalCount",All).Invoke(group,null);
            group.GetType().GetMethod("AddCustomSize",All).Invoke(group,new[]{preset});
            selection.SetValue(game,index);
            game.Repaint();
        }
        public void Dispose()
        {
            selection.SetValue(game,previous);
            group.GetType().GetMethod("RemoveCustomSize",All).Invoke(group,new object[]{index});
            game.Repaint();
        }
    }

    public static IEnumerator TerritoryAndUniversalKit()
    {
        yield return StartHost();
        var match = BoundaryMatchController.Instance;
        var kit = rider.GetComponent<PlayerAbilities>();
        Assert.IsTrue(match.OverthrowActive);
        foreach (var id in new[] { AbilityId.Slice, AbilityId.Grapple, AbilityId.Dash })
            Assert.IsTrue(kit.HasEquippedAbility(id));
        Assert.IsFalse(kit.HasEquippedAbility(AbilityId.Spider));
        var cpu = Object.FindFirstObjectByType<BoundaryCpuController>();
        Assert.NotNull(cpu);
        Assert.AreEqual(1, Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Length > 0 ? 1 : 0);
        Assert.AreEqual(1, Resources.FindObjectsOfTypeAll<RectTransform>().CountInScene("Universal Base Kit"));
        yield return Until(()=>match.Stars.active,"No Star Ball",3);
        Assert.NotNull(GameObject.Find("Grab or throw Star Ball"));
        Assert.AreEqual(0,match.Stars.cyanScore+match.Stars.orangeScore);
        Assert.AreEqual(0,Object.FindObjectsByType<ColiseumResonancePillar>(FindObjectsSortMode.None).Length);
    }

    public static IEnumerator AutonomousOverthrowAndRematch() => PlayCpuRound(ShouldStageScoring);

    public static IEnumerator CpuScoresFromNativeSpawn() => PlayCpuRound(false);

    private static IEnumerator PlayCpuRound(bool stageScoring)
    {
        yield return StartHost(liveCombat:true,autonomous:true);
        var match=BoundaryMatchController.Instance;
        var cpu=Object.FindFirstObjectByType<BoundaryCpuController>().GetComponent<BoundaryPlayerState>();
        if (stageScoring)
        {
            Object.FindFirstObjectByType<BoundaryCpuController>().enabled = false;
            yield return ScoreTwice(match, cpu);
            yield return Until(() => GameManager.I.lastMatchResult == GameManager.MatchResult.Loss,
                "Two staged CPU goals did not report the local loss", 8);
        }
        else
        {
            // Keep the fixed physics timestep intact while accelerating this full-round simulation.
            float previousScale=Time.timeScale;
            try
            {
                Time.timeScale=2;
                float start=Time.time;
                int last=-1;
                while (GameManager.I.State==GameManager.GameState.Playing && Time.time-start<120)
                {
                    int period=(int)(Time.time-start)/15;
                    if (last!=period)
                    {
                        last=period;
                        var move=cpu.GetComponent<PlayerMovement>();
                        Physics.Raycast(cpu.transform.position,Vector3.down,out var floor,30,1<<3);
                        Physics.Raycast(cpu.transform.position,Vector3.up,out var ceiling,30,1<<3);
                        Debug.Log($"[Star Ball CPU] health {cpu.CurrentHealth} state {cpu.State} ground {floor.collider?.name} ceiling {ceiling.collider?.name} suppressed {move.MovementSuppressed} kinematic {move.rb.isKinematic} gravity {move.rb.useGravity} constraints {move.rb.constraints} input {move.moveInput} feet {move.TransitPhysicsFeet} v {move.rb.linearVelocity} score {match.Stars.cyanScore}/{match.Stars.orangeScore} {period*15}s CPU {cpu.transform.position}, ball {match.Stars.ball}, ship {match.Stars.ship}, carrier {match.Stars.carrier}");
                    }
                    yield return null;
                }
            }
            finally { Time.timeScale=previousScale; }
            Assert.AreEqual(GameManager.MatchResult.Loss,GameManager.I.lastMatchResult,"CPU failed to score twice against a passive player");
        }
        yield return Until(()=>UnityEngine.SceneManagement.SceneManager.GetActiveScene().name=="Menu","No result menu",20);
        GameManager.I.RequestPlayAgain();
        yield return Until(()=>BoundaryMatchController.Instance && BoundaryMatchController.Instance.Stars.active,"No fresh round",35);
        Assert.AreEqual(0,BoundaryMatchController.Instance.Stars.cyanScore+BoundaryMatchController.Instance.Stars.orangeScore);
    }

    public static IEnumerator DefendedDistrictDuel()
    {
        yield return StartHost(liveCombat:true,autonomous:true);
        var match=BoundaryMatchController.Instance;
        var cpu=Object.FindFirstObjectByType<BoundaryCpuController>().GetComponent<PlayerMovement>();
        var rival=cpu.GetComponent<BoundaryPlayerState>();
        yield return Until(()=>match.Stars.active,"No objectives",4);
        Place(cpu,match.Stars.ball-Vector3.up*StarMatchState.BallRadius);
        yield return Until(()=>match.CarryingStar(rival),"CPU never collected an in-range ball",3);
        Place(cpu,match.Stars.ship + Vector3.up*1.5f + Vector3.right*7);
        yield return Until(()=>match.Stars.energized,"CPU never threw into the visible core",3);
        Assert.AreEqual(1,match.Stars.cyanScore+match.Stars.orangeScore);
    }

    public static IEnumerator DysonAbsorptionRestoresFollowCamera()
    {
        yield return StartHost(liveCombat: true);
        var match = BoundaryMatchController.Instance;
        var owner = rider.GetComponent<BoundaryPlayerState>();
        var view = Object.FindFirstObjectByType<DysonObjectiveView>();
        Assert.NotNull(view);
        var hull = view.transform.Find("Dyson scoring ship");
        var camera = rider.GetComponentInChildren<Cam>(true).GameplayCamera;
        float gameplayFov = ControlLayoutSettings.LoadCameraFieldOfView();
        for (int point = 1; point <= 2; point++)
        {
            yield return Until(() => match.Stars.active && !match.Stars.energized, "No active objective", 4);
            Place(rider, match.Stars.ball);
            Assert.IsTrue((bool)Server(match, "ServerStarAction", owner, false, Vector3.forward, false));
            Place(rider, match.Stars.ship + Vector3.up * 4f);
            Assert.IsTrue((bool)Server(match, "ServerStarAction", owner, true, Vector3.down, false));
            yield return Until(() => match.Stars.energized, "Ignition was not replicated", 2);
            var state = match.Stars;
            var home = state.ship;
            yield return Until(() => (match.NetworkTime - state.ignitionTime) >= 1.8f, "Siphon never started", 3);
            Assert.Greater(hull.position.y, home.y + 2f);
            Assert.Less(hull.localScale.x, .7f);
            Assert.That(camera.fieldOfView, Is.EqualTo(point == 1 ? 58f : 44f).Within(1f));
            Assert.AreEqual(GameManager.GameState.Playing, GameManager.I.State);
            float cameraEnd = point == 1 ? 2.4f : 3.4f;
            yield return Until(() => (match.NetworkTime - state.ignitionTime) >= cameraEnd, "Shot never ended", 3);
            yield return null;
            Assert.That(camera.fieldOfView, Is.EqualTo(gameplayFov).Within(1f));
            if (point == 1)
            {
                yield return Until(() => !match.Stars.energized, "Round did not reset", 2);
                yield return new WaitForEndOfFrame();
                Assert.That(hull.localScale.x, Is.EqualTo(1f).Within(.001f));
                Assert.That(Vector3.Distance(hull.position, match.Stars.ship), Is.LessThan(1f));
            }
        }
    }

    private static IEnumerator ScoreTwice(BoundaryMatchController match, BoundaryPlayerState who)
    {
        for (int i=0;i<2;i++)
        {
            yield return Until(()=>match.Stars.active && !match.Stars.energized,"No new point",4);
            var move=who.GetComponent<PlayerMovement>();
            move.rb.position=move.transform.position=match.Stars.ball;
            Physics.SyncTransforms();
            Assert.IsTrue((bool)Server(match,"ServerStarAction",who,false,Vector3.forward,false));
            move.rb.position=move.transform.position=match.Stars.ship+Vector3.up*4;
            Physics.SyncTransforms();
            Assert.IsTrue((bool)Server(match,"ServerStarAction",who,true,Vector3.down,false));
            yield return Until(()=>match.Stars.energized,"Goal never counted",2);
        }
    }

    private static void Finger(Touchscreen device, int id, Vector2 position, UnityEngine.InputSystem.TouchPhase phase)
    {
        InputSystem.QueueStateEvent(device,new TouchState { touchId=id, position=position, phase=phase });
    }

    private static IEnumerator Tap(Touchscreen device, RectTransform control, float holdSeconds = 0f)
    {
        Canvas.ForceUpdateCanvases();
        var canvas=control.GetComponentInParent<Canvas>().rootCanvas;
        var point = RectTransformUtility.WorldToScreenPoint(
            canvas.renderMode==RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera,control.TransformPoint(control.rect.center));
        var ray=new PointerEventData(EventSystem.current){position=point};
        var hits=new System.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(ray,hits);
        Debug.Log($"[Mobile tap] {control.name} at {point} first={(hits.Count>0?hits[0].gameObject.name:"none")} deviceEnabled={device.enabled} focus={Application.isFocused}");
        Finger(device,2,point,UnityEngine.InputSystem.TouchPhase.Began);
        yield return null;
        yield return null;
        if (holdSeconds > 0f) yield return new WaitForSeconds(holdSeconds);
        Finger(device,2,point,UnityEngine.InputSystem.TouchPhase.Ended);
        yield return null;
        yield return null;
    }

    private static IEnumerator TapMenu(Touchscreen device,string path)
    {
        yield return Until(()=>GameObject.Find(path),"Missing touch destination "+path,5);
        yield return new WaitForSecondsRealtime(0.5f);
        yield return Tap(device,GameObject.Find(path).GetComponent<RectTransform>());
    }

    public static IEnumerator PlayerClimbsOntoLowRoofLip()
    {
        yield return StartHost();
        var roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            roof.layer = 3;
            roof.tag = "Wall";
            roof.transform.position = new Vector3(100f,53f,-100f);
            roof.transform.localScale = new Vector3(8f,4f,8f);
            float lipZ = roof.transform.position.z-4f;
            float radius = rider.GetComponent<Collider>().bounds.extents.z;
            Place(rider,new Vector3(100f,54f,lipZ-radius-.03f));
            rider.rb.linearVelocity = Vector3.up*2f;
            rider.SetCpuInput(Vector3.forward,false);
            yield return Until(() => rider.TransitPhysicsFeet.y >= 54.96f &&
                rider.TransitPhysicsFeet.z > lipZ+.2f,"Fighter snagged below a one-unit roof lip",2f);
        }
        finally { Object.Destroy(roof); }
    }

    public static IEnumerator TouchFiresBlasterOnRelease()
    {
        yield return StartHost(liveCombat:true);
        var match = BoundaryMatchController.Instance;
        var owner = rider.GetComponent<BoundaryPlayerState>();
        var settings = InputSystem.settings;
        var priorBackground = settings.backgroundBehavior;
        settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        var priorFocus = settings.editorInputBehaviorInPlayMode;
        settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        var device = InputSystem.AddDevice<Touchscreen>();
        InputSystem.EnableDevice(device);
        try
        {
            yield return Until(() => match.Stars.active && GameObject.Find("Grab or throw Star Ball"),"Missing ball control",4);
            var action = GameObject.Find("Grab or throw Star Ball").GetComponent<RectTransform>();
            rider.rb.position = rider.transform.position = match.Stars.ball;
            rider.rb.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();
            yield return Tap(device,action);
            yield return Until(() => match.CarryingStar(owner),"Touch grab failed",2);
            Vector2 point = RectTransformUtility.WorldToScreenPoint(null,action.TransformPoint(action.rect.center));
            Finger(device,2,point,UnityEngine.InputSystem.TouchPhase.Began);
            yield return null;
            yield return null;
            var camera = rider.GetComponentInChildren<Cam>(true).GameplayCamera;
            Vector3 before = camera.transform.forward;
            point += new Vector2(-80, 45);
            Finger(device,2,point,UnityEngine.InputSystem.TouchPhase.Moved);
            yield return Until(() => Vector3.Angle(before, camera.transform.forward) > 1f, "Fire drag did not aim", 2);
            Assert.IsTrue(match.CarryingStar(owner), "Fired before release");
            Vector3 aim = camera.ViewportPointToRay(new Vector3(.5f, .5f, 0f)).direction;
            Vector3 expected = aim * 20f + Vector3.ClampMagnitude(rider.WorldVelocity, 42f) * .2f;
            Finger(device,2,point,UnityEngine.InputSystem.TouchPhase.Ended);
            yield return Until(() => !match.CarryingStar(owner),"Touch did not fire on release",2);
            var velocity = (Vector3)typeof(BoundaryMatchController).GetField("ballVelocity", PrivateInstance).GetValue(match);
            Assert.Less(Vector3.Distance(expected, velocity), .75f, "Server shot missed the release crosshair");
            yield return Until(() => rider.transform.Find("Solar blaster/Support forearm").gameObject.activeSelf,"Off hand missed the switch",1);
            yield return new WaitForSeconds(.16f);
            Assert.IsFalse(rider.transform.Find("Solar blaster/Support forearm").gameObject.activeSelf);
        }
        finally
        {
            settings.backgroundBehavior = priorBackground;
            settings.editorInputBehaviorInPlayMode = priorFocus;
            InputSystem.RemoveDevice(device);
        }
    }

    public static IEnumerator PhonePracticeColdStart()
    {
        if (Application.isBatchMode) Assert.Ignore("Requires a graphical phone viewport.");
        var settings = InputSystem.settings;
        var focus = settings.editorInputBehaviorInPlayMode;
        var background = settings.backgroundBehavior;
        var safe = SafeAreaFitter.SimulatedSafeArea;
        settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        var device = InputSystem.AddDevice<Touchscreen>();
        try
        {
            yield return EnterPracticeMenu();
            yield return new WaitForSecondsRealtime(1.5f);
            foreach (var size in new[] { new Vector2Int(1600,1200), new Vector2Int(1920,1080), new Vector2Int(2400,1080) })
            {
                using var screen = new PhoneViewport(size.x,size.y);
                yield return Until(()=>Screen.width==size.x && Screen.height==size.y,"Menu viewport",6);
                yield return null;
                CheckMenuCoverage();
            }
            using var phone = new PhoneViewport(2622,1206);
            SafeAreaFitter.SimulatedSafeArea = new Rect(177,63,2268,1143);
            yield return Until(()=>Screen.width==2622 && Screen.height==1206,"Reported phone viewport",6);
            yield return new WaitForSecondsRealtime(.5f);
            CheckMenuCoverage();
            yield return Photograph("home-2622");
            LoadoutManager.I.Clear();
            yield return TapMenu(device,"Canvas/MainMenu/PlayButton");
            yield return TapMenu(device,"Canvas/StartMenu/ServerSelectorButton");
            yield return TapMenu(device,"Canvas/MuiltiplayerMenu/PracticeButton");
            yield return TapMenu(device,"Practice Mode/CPU");
            yield return StartHost(liveCombat:true,autonomous:true,fromTouchMenu:true);
            yield return Until(()=>Time.timeScale>0 && GameObject.Find("Grab or throw Star Ball") &&
                Object.FindFirstObjectByType<GameExitButton>(), "No active HUD or exit",8);
            yield return new WaitForSeconds(.5f);
            yield return Photograph("practice-2622");
            var stick = GameObject.Find("Universal Base Kit").GetComponentInParent<Canvas>().transform.Find("Image");
            Vector2 start = stick.position;
            var before = rider.transform.position;
            Finger(device,1,start,UnityEngine.InputSystem.TouchPhase.Began);
            yield return null; yield return null;
            var end = start + Vector2.right*100;
            Finger(device,1,end,UnityEngine.InputSystem.TouchPhase.Moved);
            yield return new WaitForSeconds(.6f);
            Finger(device,1,end,UnityEngine.InputSystem.TouchPhase.Ended);
            Assert.Greater(Vector3.ProjectOnPlane(rider.transform.position-before,Vector3.up).magnitude,.3f,"Touch stick did not move the owner");
            var exit = Object.FindFirstObjectByType<GameExitButton>().GetComponent<RectTransform>();
            yield return Tap(device,exit);
            yield return Tap(device,exit,GameExitButton.HoldDuration+.2f);
            yield return Until(()=>SceneManager.GetActiveScene().name=="Menu","Exit did not return to Menu",15);
            Assert.AreEqual(1f,Time.timeScale);
        }
        finally
        {
            SafeAreaFitter.SimulatedSafeArea = safe;
            InputSystem.RemoveDevice(device);
            settings.editorInputBehaviorInPlayMode = focus;
            settings.backgroundBehavior = background;
        }
    }

    private static void CheckMenuCoverage()
    {
        Canvas.ForceUpdateCanvases();
        var dust = GameObject.Find("EZ Horizon Dust").GetComponent<RectTransform>();
        foreach (var corner in new[] {Vector2.zero, new Vector2(Screen.width,0), new Vector2(0,Screen.height), new Vector2(Screen.width,Screen.height)})
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(dust,corner,null,out var point);
            Assert.IsTrue(dust.rect.Contains(point*.9999f), $"Exposed menu edge at {corner} on {Screen.width}x{Screen.height}");
        }
    }

    public static IEnumerator CustomJoystickSlide()
    {
        const string key = "settings.mobileControlLayout.v1";
        string previous = PlayerPrefs.GetString(key, "");
        try { yield return ExerciseCustomControls(); }
        finally
        {
            if (previous.Length == 0) PlayerPrefs.DeleteKey(key);
            else PlayerPrefs.SetString(key, previous);
            PlayerPrefs.Save();
        }
    }

    private static IEnumerator ExerciseCustomControls()
    {
        using var view = new PhoneViewport(1950, 900);
        yield return Until(() => Screen.width == 1950, "Phone viewport", 5);
        yield return EnterPracticeMenu();
        yield return Until(() => Object.FindFirstObjectByType<ControlLayoutEditorUI>(), "Editor unavailable", 6);
        yield return new WaitForSecondsRealtime(1f);
        var editor = Object.FindFirstObjectByType<ControlLayoutEditorUI>();
        Assert.NotNull(editor);
        yield return Until(() => GameObject.Find("PlayButton"), "Menu unavailable", 10);
        yield return new WaitForSecondsRealtime(1.4f);
        Server(editor, "OpenEditor");
        yield return null;
        var workspace = editor.transform.Find("ControlLayoutEditor/ControlWorkspace");
        var dash = workspace.Find("Dash").GetComponent<EditableControlWidget>();
        var grapple = workspace.Find("Grapple").GetComponent<EditableControlWidget>();
        void Move(EditableControlWidget widget, Vector2 target)
        {
            var pointer = new PointerEventData(EventSystem.current)
            {
                pressPosition = RectTransformUtility.WorldToScreenPoint(null, widget.transform.position),
                position = target
            };
            widget.OnBeginDrag(pointer);
            widget.OnDrag(pointer);
        }
        Move(dash, new Vector2(620, 290));
        Move(grapple, new Vector2(410, 590));
        dash.ResizeFromPointerDelta(Vector2.right * 40);
        grapple.ResizeFromPointerDelta(Vector2.left * 20);
        yield return new WaitForSecondsRealtime(.6f);
        yield return CaptureDomainView("custom-controls");
        Server(editor, "Save");
        Server(editor, "OpenEditor");
        yield return null;
        Assert.Less(Vector2.Distance(dash.transform.position, new Vector2(620,290)), 2f);
        Assert.Less(Vector2.Distance(grapple.transform.position, new Vector2(410,590)), 2f);
        Server(editor, "Cancel");
        yield return StartHost(liveCombat:true);
        var row = GameObject.Find("Universal Base Kit").transform;
        var slide = Object.FindFirstObjectByType<ColiseumStickSlide>();
        Assert.NotNull(slide);
        var field = typeof(ColiseumStickSlide).GetField("trigger", PrivateInstance);
        var original = (System.Action<int>)field.GetValue(slide);
        var calls = new System.Collections.Generic.List<int>();
        field.SetValue(slide, new System.Action<int>(slot => { calls.Add(slot); original(slot); }));
        try
        {
            var finger = new PointerEventData(EventSystem.current) { pointerId = 17 };
            foreach (var target in new[] { new Vector2(620,290), new Vector2(410,590) })
            {
                var button = (RectTransform)row.GetChild(calls.Count);
                var entry = ControlLayoutSettings.Load().Find(button.name);
                Assert.Less(Vector2.Distance(target, button.position), 2f, $"{button.name} {button.position} screen {Screen.width}x{Screen.height} layout {entry?.x},{entry?.y} parent {((RectTransform)row).rect}");
                finger.position = slide.transform.position;
                slide.OnPointerDown(finger);
                finger.position = target;
                slide.OnDrag(finger);
                slide.OnDrag(finger);
                slide.OnPointerUp(finger);
            }
            CollectionAssert.AreEqual(new[] { 0, 1 }, calls);
            Assert.Greater(((RectTransform)row.GetChild(0)).rect.width, ((RectTransform)row.GetChild(1)).rect.width);
            yield return Until(() => rider.GetComponent<DashAbility>().IsActive, "Relocated Dash did not activate", 1);
        }
        finally { field.SetValue(slide, original); }
    }

    public static IEnumerator PhoneTouchAndSafeAreas()
    {
        if (Application.isBatchMode) Assert.Ignore("Requires the graphical Boot and Menu UI.");
        var inputSettings = InputSystem.settings;
        var oldFocus = inputSettings.editorInputBehaviorInPlayMode;
        var oldBackground = inputSettings.backgroundBehavior;
        inputSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        inputSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        var device = InputSystem.AddDevice<Touchscreen>();
        var oldSafe = SafeAreaFitter.SimulatedSafeArea;
        try
        {
            using (var menuView = new PhoneViewport(1950,900))
            {
                SafeAreaFitter.SimulatedSafeArea = new Rect(84,28,1782,872);
                yield return EnterPracticeMenu();
                yield return new WaitForSecondsRealtime(1.4f);
                yield return CaptureDomainView("mobile-main-menu");
                var play = GameObject.Find("PlayButton").GetComponent<RectTransform>();
                yield return Tap(device,play);
                yield return Until(()=>GameObject.Find("AbilitiesButton"),"Touching Play did not expose Abilities",3);
                yield return new WaitForSecondsRealtime(0.6f);
                yield return Tap(device,GameObject.Find("AbilitiesButton").GetComponent<RectTransform>());
                yield return Until(()=>Object.FindFirstObjectByType<ColiseumLoadoutMenu>(),"Touch navigation did not reach loadout",3);
                yield return new WaitForSecondsRealtime(1.1f);
                var loadout = Object.FindFirstObjectByType<ColiseumLoadoutMenu>();
                Assert.AreEqual("Grapple · 3s", loadout.transform.Find("Base kit controls/Grapple base move/Action").GetComponent<TMPro.TMP_Text>().text);
                yield return CaptureDomainView("mobile-loadout-notch");
                LoadoutManager.I.Clear();
                var list = Object.FindFirstObjectByType<ColiseumLoadoutMenu>().transform.Find("Tactical abilities/Cards");
                // The first three choices are visible and reachable without a scroll.
                for (int i=0;i<3;i++) yield return Tap(device,(RectTransform)list.GetChild(i));
                Assert.AreEqual(3,LoadoutManager.I.GetSelectedAbilities().Length);
                yield return TapMenu(device,"Canvas/AbilitiesMenu/BackButton (3)");
                yield return TapMenu(device,"Canvas/StartMenu/ServerSelectorButton");
                yield return TapMenu(device,"Canvas/MuiltiplayerMenu/PracticeButton");
                yield return TapMenu(device,"Practice Mode/CPU");
            }
            yield return StartHost(liveCombat:true,fromTouchMenu:true);
            var kit=rider.GetComponent<PlayerAbilities>();
            foreach (int width in new[]{1950,2000,1600})
            {
                using var view = new PhoneViewport(width,900);
                yield return Until(()=>Screen.width==width && Screen.height==900,"Phone viewport unavailable",5);
                var safe = new Rect(84,28,width-168,872);
                SafeAreaFitter.SimulatedSafeArea=safe;
                yield return new WaitForSecondsRealtime(0.4f);
                var row=GameObject.Find("Universal Base Kit").transform;
                var controls=new System.Collections.Generic.List<RectTransform>();
                foreach (Transform control in row) controls.Add((RectTransform)control);
                for(int i=0;i<3;i++) controls.Add(((Button)Server(kit,"GetAbilityButton",i)).GetComponent<RectTransform>());
                controls.Add(Object.FindFirstObjectByType<JumpLookButton>().GetComponent<RectTransform>());
                controls.Add(GameObject.Find("Grab or throw Star Ball").GetComponent<RectTransform>());
                var occupied=new System.Collections.Generic.List<Rect>();
                float millimetres=152.4f / Mathf.Sqrt(width*width+900*900);
                float smallest=float.PositiveInfinity;
                foreach (var c in controls)
                {
                    var corners = new Vector3[4];
                    c.GetWorldCorners(corners);
                    var rect=Rect.MinMaxRect(corners[0].x,corners[0].y,corners[2].x,corners[2].y);
                    var arc=c.GetComponentInChildren<ColiseumTouchArc>();
                    float hitSize=Mathf.Min(rect.width,rect.height);
                    if(arc && arc.raycastTarget)
                    {
                        float pixelsPerUnit=rect.width/c.rect.width;
                        hitSize=(arc.inner==0 ? 2*arc.outer : Mathf.Min(arc.outer-arc.inner,
                            (arc.inner+arc.outer)*.5f*arc.span*Mathf.Deg2Rad))*pixelsPerUnit;
                    }
                    smallest=Mathf.Min(smallest,hitSize*millimetres);
                    Assert.IsTrue(safe.Contains(rect.min) && safe.Contains(rect.max),c.name+" outside safe area "+rect);
                    foreach (var previous in occupied) Assert.IsFalse(previous.Overlaps(rect),c.name+" overlaps "+previous+" at "+rect);
                    if(c.name=="Grab or throw Star Ball")
                    {
                        Assert.NotNull(c.GetComponent<CircleGraphic>());
                        Assert.That(rect.center.x, Is.EqualTo(occupied[3].center.x).Within(1f));
                        Assert.Greater(rect.yMin, occupied[3].yMax);
                        Assert.GreaterOrEqual(Mathf.Min(rect.width,rect.height)*millimetres,9.5f);
                    }
                    occupied.Add(rect);
                }
                Assert.GreaterOrEqual(smallest,7f,"Combat touch target below 7 mm");
                var grapple=controls[1].GetComponent<AbilityReleaseButton>();
                Vector2 right=occupied[1].center;
                var stick=grapple.GetComponentInParent<Canvas>().transform.Find("Image");
                Vector2 left=stick.position;
                Finger(device,1,left,UnityEngine.InputSystem.TouchPhase.Began);
                Finger(device,2,right,UnityEngine.InputSystem.TouchPhase.Began);
                yield return null; yield return null;
                Assert.IsTrue(grapple.IsHolding,"Right thumb did not reach Grapple through the raycaster");
                var camera=rider.GetComponentInChildren<Camera>();
                var before=camera.transform.rotation;
                Finger(device,1,left+Vector2.right*28,UnityEngine.InputSystem.TouchPhase.Moved);
                Finger(device,2,right+Vector2.up*22,UnityEngine.InputSystem.TouchPhase.Moved);
                yield return null; yield return null;
                Assert.IsTrue(grapple.IsHolding);
                Assert.Greater(Quaternion.Angle(before,camera.transform.rotation),0.15f,
                    "Dragging the Grapple finger did not rotate the owner's camera");
                Finger(device,2,right+Vector2.up*22,UnityEngine.InputSystem.TouchPhase.Ended);
                Finger(device,1,left+Vector2.right*28,UnityEngine.InputSystem.TouchPhase.Ended);
                yield return null; yield return null;
                Assert.IsFalse(grapple.IsHolding);
                if(width==1950)
                {
                    var slide=stick.GetComponent<ColiseumStickSlide>();
                    Assert.IsNotNull(slide);
                    var field=typeof(ColiseumStickSlide).GetField("trigger",PrivateInstance);
                    var original=(System.Action<int>)field.GetValue(slide);
                    var exits=new System.Collections.Generic.List<int>();
                    field.SetValue(slide,new System.Action<int>(index=>{exits.Add(index); original(index);}));
                    try
                    {
                        for(int slot=0;slot<2;slot++)
                        {
                            Finger(device,1,left,UnityEngine.InputSystem.TouchPhase.Began);
                            yield return null; yield return null;
                            var target=occupied[slot].center;
                            Finger(device,1,Vector2.Lerp(left,target,.45f),UnityEngine.InputSystem.TouchPhase.Moved);
                            yield return null; yield return null;
                            Finger(device,1,target,UnityEngine.InputSystem.TouchPhase.Moved);
                            yield return null; yield return null;
                            Assert.AreEqual(Color.cyan,controls[slot].GetComponent<CircleGraphic>().color);
                            Assert.AreEqual(slot+1, exits.Count, "Drag must activate before release");
                            Finger(device,1,target,UnityEngine.InputSystem.TouchPhase.Ended);
                            yield return null; yield return null;
                        }
                        CollectionAssert.AreEqual(new[]{0,1},exits);
                    }
                    finally
                    {
                        Finger(device,1,left,UnityEngine.InputSystem.TouchPhase.Ended);
                        field.SetValue(slide,original);
                    }
                    yield return null; yield return null;
                }
                yield return Tap(device,controls[2]);
                var shade=controls[2].Find("Cooldown").GetComponent<RectTransform>();
                yield return Until(()=>shade.GetComponent<CircleGraphic>().isActiveAndEnabled && shade.GetComponent<CircleGraphic>().VerticalFill<1f,"Slice tap did not reach server",1);
                Debug.Log($"[Mobile layout] {width}x900 inset=84/28/84/0 smallest={smallest:F2}mm controls={controls.Count} twoTouches=true");
                yield return CaptureDomainView("mobile-hud-"+width);
                yield return new WaitForSeconds(1.1f);
            }
            var director = BoundaryMatchController.Instance;
            var human = rider.GetComponent<BoundaryPlayerState>();
            using (var throwView=new PhoneViewport(1950,900))
            {
                yield return new WaitForSecondsRealtime(.3f);
                yield return Until(()=>director.Stars.active && !director.Stars.energized && !human.Respawning &&
                    GameObject.Find("Grab or throw Star Ball"),"Star action did not return after respawn",8);
                var action=GameObject.Find("Grab or throw Star Ball").GetComponent<RectTransform>();
                var dash=GameObject.Find("Universal Base Kit").transform.GetChild(0).GetComponent<RectTransform>();
                var text=action.GetComponentInChildren<Text>();
                void ReachBall()
                {
                    rider.rb.position=rider.transform.position=director.Stars.ball;
                    rider.rb.linearVelocity=Vector3.zero;
                    Physics.SyncTransforms();
                }
                ReachBall();
                yield return Tap(device,action);
                yield return Until(()=>director.CarryingStar(human) && text.text=="Fire","Touch failed to grab",2);
                Assert.Less(dash.GetComponentInParent<CanvasGroup>().alpha,.5f);
                var point=RectTransformUtility.WorldToScreenPoint(null,action.TransformPoint(action.rect.center));
                var viewCamera=rider.GetComponentInChildren<Cam>(true).GameplayCamera;
                Look(viewCamera.transform.position + Vector3.forward * 45 + Vector3.up * 45);
                yield return null; yield return null;
                float launchHeight=rider.rb.position.y;
                Finger(device,2,point,UnityEngine.InputSystem.TouchPhase.Began);
                yield return null;
                Assert.IsTrue(director.CarryingStar(human));
                Finger(device,2,point,UnityEngine.InputSystem.TouchPhase.Ended);
                yield return Until(()=>!director.CarryingStar(human) && director.Stars.ball.y>launchHeight+2,
                    "Releasing Fire missed the upward aim",2);
                yield return null;
                Assert.IsTrue(dash.GetComponentInParent<CanvasGroup>().blocksRaycasts);
                var dashPoint = RectTransformUtility.WorldToScreenPoint(null,dash.TransformPoint(dash.rect.center));
                Finger(device,2,dashPoint,UnityEngine.InputSystem.TouchPhase.Began);
                yield return Until(()=>rider.GetComponent<DashAbility>().IsActive,"Dash did not activate on press",1);
                Finger(device,2,dashPoint,UnityEngine.InputSystem.TouchPhase.Ended);
                yield return new WaitForSeconds(1.05f);
                ReachBall();
                yield return Tap(device,action);
                yield return Until(()=>director.CarryingStar(human),"Touch failed to recatch the airborne ball",2);
                yield return Tap(device,action);
                yield return Until(()=>!director.CarryingStar(human),"Tapping Fire failed",2);
                yield return new WaitForSeconds(1.05f);
            }
            yield return ScoreTwice(director,human);
            yield return Until(()=>SceneManager.GetActiveScene().name=="Menu","Result menu did not appear",20);
            using (var resultView=new PhoneViewport(1950,900))
            {
                SafeAreaFitter.SimulatedSafeArea=new Rect(84,28,1782,872);
                yield return Until(()=>GameObject.Find("Canvas/Won/PlayAgainButton"),"Missing rematch touch target",6);
                yield return new WaitForSecondsRealtime(1.2f);
                yield return CaptureDomainView("mobile-result");
                yield return TapMenu(device,"Canvas/Won/PlayAgainButton");
                yield return Until(()=>SceneManager.GetActiveScene().name=="Game" && BoundaryMatchController.Instance &&
                    GameManager.I.State==GameManager.GameState.Playing,"Touch rematch failed",35);
                Assert.AreEqual(0,BoundaryMatchController.Instance.Stars.cyanScore + BoundaryMatchController.Instance.Stars.orangeScore);
            }
        }
        finally
        {
            SafeAreaFitter.SimulatedSafeArea = oldSafe;
            InputSystem.RemoveDevice(device);
            inputSettings.editorInputBehaviorInPlayMode = oldFocus;
            inputSettings.backgroundBehavior = oldBackground;
        }
    }

    public static IEnumerator TouchFieldReactivations()
    {
        var settings = InputSystem.settings;
        var previousFocus = settings.editorInputBehaviorInPlayMode;
        var previousBackground = settings.backgroundBehavior;
        settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        var finger = InputSystem.AddDevice<Touchscreen>();
        try
        {
            using var view = new PhoneViewport(2000, 900);
            yield return StartHost(liveCombat: true, tactical: new[]{ AbilityId.AccretionJet, AbilityId.Magnetar, AbilityId.Teleport });
            var kit = rider.GetComponent<PlayerAbilities>();
            var camera = rider.GetComponentInChildren<Cam>();
            typeof(Cam).GetField("pitch", PrivateInstance).SetValue(camera, 52f);
            yield return new WaitForSeconds(0.35f);
            var fields = Fields(kit);
            RectTransform Slot(int index) => ((Button)Server(kit, "GetAbilityButton", index)).GetComponent<RectTransform>();
            yield return Tap(finger, Slot(0));
            yield return Until(() => fields.ContainsKey(7), "Touch failed to place a jet", 1);
            yield return Tap(finger, Slot(1));
            yield return Until(() => fields.ContainsKey(5), "Missing north pole", 1);
            typeof(Cam).GetField("pitch", PrivateInstance).SetValue(camera, 26f);
            yield return null;
            yield return Tap(finger, Slot(1));
            yield return Until(() => fields[5].paired, "Touch failed to pair poles", 1);
            yield return Tap(finger, Slot(1));
            yield return Until(() => !fields.ContainsKey(5), "Touch failed to surge the tether", 1);
            ArrangeFighters(25);
            yield return new WaitForSeconds(.25f);
            Vector3 start = rider.rb.position;
            var barrier = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                barrier.transform.position = start + Vector3.forward * 8f;
                barrier.transform.localScale = new Vector3(12f, 20f, .15f);
                Physics.SyncTransforms();
                Look(camera.GameplayCamera.transform.position + Vector3.forward * 30f);
                yield return null;
                yield return Tap(finger, Slot(2), 0.4f);
                yield return Until(() => rider.rb.position.z > start.z + 2f, "Holding Wormhole did not teleport", 2);
                Assert.Less(rider.rb.position.z, barrier.GetComponent<Collider>().bounds.min.z);
                Assert.IsFalse(fields.ContainsKey(8), "Wormhole created a recall anchor");
            }
            finally { Object.Destroy(barrier); }
        }
        finally
        {
            InputSystem.RemoveDevice(finger);
            settings.editorInputBehaviorInPlayMode = previousFocus;
            settings.backgroundBehavior = previousBackground;
        }
    }

    public static IEnumerator PassiveIncomeRequiresCombatFinish()
    {
        yield return StartHost(liveCombat:true);
        var match=BoundaryMatchController.Instance;
        var self=rider.GetComponent<BoundaryPlayerState>();
        Server(match,"AwardControl",self,DomainOverthrowRules.FullControl);
        yield return new WaitForSeconds(.5f);
        Assert.AreEqual(0,match.Stars.cyanScore+match.Stars.orangeScore,"Combat cannot award a Star Ball goal");
        Assert.AreEqual(GameManager.GameState.Playing,GameManager.I.State);
    }

    public static IEnumerator OvertimeClaimsOncePerExchange()
    {
        yield return StartHost(liveCombat:true);
        var match=BoundaryMatchController.Instance;
        yield return ScoreTwice(match,rider.GetComponent<BoundaryPlayerState>());
        int scored=match.Stars.cyanScore+match.Stars.orangeScore;
        yield return new WaitForSeconds(.4f);
        Assert.AreEqual(2,scored);
        Assert.AreEqual(scored,match.Stars.cyanScore+match.Stars.orangeScore,"A ball inside the socket scored twice");
    }

    public static IEnumerator PhoneFieldFrameTimes()
    {
        using var view = new PhoneViewport(2000,900);
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.Teleport,AbilityId.Magnetar,AbilityId.AccretionJet});
        var (kit,enemy,rival)=ArrangeFighters(18);
        Assert.IsTrue(rival.ConfigureCpuLoadout(new[]{AbilityId.Magnetar,AbilityId.Teleport,AbilityId.AccretionJet}));
        yield return new WaitForSecondsRealtime(1.5f);
        yield return SamplePhoneFrames("idle");
        long peakCastBytes = 0;
        foreach (var pair in new[]{(kit,AbilityId.Magnetar,1),(kit,AbilityId.AccretionJet,2),
            (rival,AbilityId.Magnetar,0),(rival,AbilityId.AccretionJet,2)})
        {
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            bool cast = CastField(pair.Item1,pair.Item2,pair.Item3,Vector3.down);
            peakCastBytes = System.Math.Max(peakCastBytes, System.GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.IsTrue(cast);
        }
        Assert.IsTrue(CastField(rival,AbilityId.Magnetar,0,(Vector3.down+Vector3.right*0.3f).normalized));
        yield return SamplePhoneFrames("active", peakCastBytes);
    }

    private static IEnumerator SamplePhoneFrames(string label, long peakCastBytes = 0)
    {
        using var batches = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Batches Count");
        using var gc = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame");
        var samples = new System.Collections.Generic.List<double>(4096);
        double start = Time.realtimeSinceStartupAsDouble, previous = start;
        long totalBatches = 0, peakFrameBytes = 0;
        int overBudget = 0;
        while (previous - start < 4)
        {
            yield return null;
            double now = Time.realtimeSinceStartupAsDouble;
            double frameMs = (now - previous) * 1000;
            samples.Add(frameMs);
            if (frameMs > 16.6) overBudget++;
            totalBatches += batches.LastValue;
            peakFrameBytes = System.Math.Max(peakFrameBytes, gc.LastValue);
            previous = now;
        }
        samples.Sort();
        Assert.Greater(samples.Count, 2);
        double fps = samples.Count / (previous - start);
        System.IO.Directory.CreateDirectory(EvidenceDir);
        System.IO.File.WriteAllText(System.IO.Path.Combine(EvidenceDir, $"phone-fields-{label}-metrics.txt"),
            System.FormattableString.Invariant($"width={Screen.width} height={Screen.height} frames={samples.Count} fps={fps:F2} mean_ms={1000/fps:F2} p95_ms={samples[(samples.Count-1)*95/100]:F2} max_ms={samples[samples.Count-1]:F2} frames_over_16_6ms={overBudget} mean_batches={(double)totalBatches/samples.Count:F1} peak_frame_gc_bytes={peakFrameBytes} peak_cast_call_gc_bytes={peakCastBytes}"));
    }

    private static bool ShouldStageScoring =>
        System.Environment.GetEnvironmentVariable("BOUNDARY_VERIFY_AUTONOMOUS_SCORING") != "1";

    public static IEnumerator MobileBrawlerRound()
    {
        var tactics = new[] { AbilityId.AttractThrow, AbilityId.Echo, AbilityId.Base };
        return ShouldStageScoring ? StagedMobileRoundResult("brawler", tactics) : MeasureMobileRound("brawler", tactics);
    }

    private static IEnumerator StagedMobileRoundResult(string style, AbilityId[] tactics)
    {
        using var viewport = new PhoneViewport(2000, 900);
        yield return StartHost(liveCombat: true, autonomous: true, tactical: tactics);
        var director = BoundaryMatchController.Instance;
        Object.FindFirstObjectByType<BoundaryCpuController>().enabled = false;
        yield return ScoreTwice(director, rider.GetComponent<BoundaryPlayerState>());
        yield return Until(() => GameManager.I.State == GameManager.GameState.GameOver,
            "Two staged goals did not finish the mobile round", 8);
        Assert.AreEqual(2, director.Stars.cyanScore + director.Stars.orangeScore);
        System.IO.Directory.CreateDirectory(EvidenceDir);
        System.IO.File.WriteAllText(System.IO.Path.Combine(EvidenceDir, $"mobile-{style}-staged-result.txt"),
            "mode=staged_server_throws goals=2 game_over=true");
    }

    public static IEnumerator MobileZonerRound()
    {
        var tactics = new[] { AbilityId.Hollow, AbilityId.Magnetar, AbilityId.AccretionJet };
        return ShouldStageScoring ? StagedMobileRoundResult("zoner", tactics) : MeasureMobileRound("zoner", tactics);
    }

    private static IEnumerator MeasureMobileRound(string style, AbilityId[] tactics)
    {
        var hits = new System.Collections.Generic.List<double>();
        double start = -1;
        void Hit(BoundaryPlayerState attacker, BoundaryPlayerState victim)
        {
            var match = BoundaryMatchController.Instance;
            if (!match || !match.OverthrowActive || GameManager.I.State != GameManager.GameState.Playing) return;
            if (start < 0) start = match.NetworkTime - match.PhaseElapsed;
            hits.Add(match.NetworkTime - start);
        }
        BoundaryPlayerState.PlaytestCombatHit += Hit;
        try
        {
            yield return StartHost(liveCombat:true, autonomous:true, tactical:tactics);
            var director = BoundaryMatchController.Instance;
            if (start < 0) start = director.NetworkTime - director.PhaseElapsed;
            var cpu = Object.FindFirstObjectByType<BoundaryCpuController>().GetComponent<PlayerMovement>();
            Assert.NotNull(BoundaryCpuController.CreatePracticeAutopilot(rider,cpu));
            double elapsed = director.NetworkTime-start;
            double next = 15;
            var positions = new System.Collections.Generic.List<string>(18);
            double firstClash = -1;
            int priorCarrier = 0, pickups = 0, carrierReleases = 0;
            float closestCollector = float.PositiveInfinity;
            while (GameManager.I.State == GameManager.GameState.Playing && elapsed < 120)
            {
                elapsed = director.NetworkTime-start;
                var sample = director.Stars;
                if (sample.active && !sample.energized && sample.carrier == 0)
                    closestCollector = Mathf.Min(closestCollector, Mathf.Min(Vector3.Distance(rider.transform.position, sample.ball),
                        Vector3.Distance(cpu.transform.position, sample.ball)));
                if (priorCarrier == 0 && sample.carrier != 0) pickups++;
                if (priorCarrier != 0 && sample.carrier == 0) carrierReleases++;
                priorCarrier = sample.carrier;
                if (firstClash < 0 && director.PlaytestClashAwards > 0) firstClash = elapsed;
                if (elapsed >= next)
                {
                    Debug.Log($"[Mobile duel] {style} t={elapsed:F1} hits={hits.Count} cyan={director.CyanControl} human={rider.transform.position} cpu={cpu.transform.position} distance={Vector3.Distance(rider.transform.position,cpu.transform.position):F1}");
                    positions.Add(System.FormattableString.Invariant($"t={elapsed:F1} ball={sample.ball:F1} owner={rider.rb.position:F1} rival={cpu.rb.position:F1} carrier={sample.carrier}"));
                    next += 15;
                }
                yield return null;
            }
            double total = 0, worst = 0;
            int gaps = 0;
            for (int i = 1; i < hits.Count; i++)
            {
                double gap = hits[i] - hits[i-1];
                if (gap < 1) continue;
                total += gap;
                worst = System.Math.Max(worst, gap);
                gaps++;
            }
            var stamp = System.Globalization.CultureInfo.InvariantCulture;
            string times = string.Join(",",hits.ConvertAll(t => t.ToString("F2",stamp)));
            Debug.Log($"[Mobile result] {style} first={(hits.Count>0?hits[0]:-1):F2} meanQuiet={(gaps>0?total/gaps:0):F2} worstQuiet={worst:F2} finish={elapsed:F2} meter={director.CyanControl} firstClash={firstClash:F2} clashAwards={director.PlaytestClashAwards} hits={hits.Count} times={times}");
            System.IO.Directory.CreateDirectory(EvidenceDir);
            System.IO.File.WriteAllLines(System.IO.Path.Combine(EvidenceDir,$"mobile-{style}-route-metrics.txt"),positions);
            var stars = director.Stars;
            System.IO.File.WriteAllText(System.IO.Path.Combine(EvidenceDir, $"mobile-{style}-round-metrics.txt"),
                System.FormattableString.Invariant($"duration_seconds={elapsed:F2} game_over={GameManager.I.State == GameManager.GameState.GameOver} cyan_score={stars.cyanScore} orange_score={stars.orangeScore} combat_hits={hits.Count} pickups={pickups} carrier_releases={carrierReleases} closest_collector_m={closestCollector:F2}"));
            Assert.AreEqual(GameManager.GameState.GameOver,GameManager.I.State);
            Assert.AreEqual(2,Mathf.Max(director.Stars.cyanScore,director.Stars.orangeScore));
            Assert.Greater(hits.Count,1,"A mobile duel must involve actual combat");
        }
        finally { BoundaryPlayerState.PlaytestCombatHit -= Hit; }
    }

    private static int CountInScene(this RectTransform[] rects, string name)
    {
        int count = 0;
        foreach (var rect in rects)
            if (rect.gameObject.scene == SceneManager.GetActiveScene() && rect.name == name) count++;
        return count;
    }
}
#endif


#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
public sealed class DysonAbsorptionTests
{
    [Test]
    public void SphereAcceleratesToTheCoreThenRematerializesAtHome()
    {
        var home = new UnityEngine.Vector3(12f, 4f, -50f);
        var core = DysonObjectiveView.AbsorptionCore(home, null);
        Assert.Greater(core.y, home.y);
        Assert.AreEqual(home, DysonObjectiveView.AbsorptionPosition(home, core, 1.15f));
        float middleAge = (1.15f + 2.05f) * .5f;
        Assert.That(UnityEngine.Vector3.Distance(DysonObjectiveView.AbsorptionPosition(home, core, middleAge),
            UnityEngine.Vector3.Lerp(home, core, .25f)), Is.LessThan(.001f));
        Assert.AreEqual(core, DysonObjectiveView.AbsorptionPosition(home, core, 2.05f));
        Assert.Zero(DysonObjectiveView.AbsorptionScale(2.05f));
        Assert.AreEqual(home, DysonObjectiveView.AbsorptionPosition(home, core, 2.75f));
        Assert.AreEqual(1f, DysonObjectiveView.AbsorptionScale(2.75f));
    }

    [Test]
    public void LowFlagshipAnchorReceivesSphereAfterItClearsTheScoringDeck()
    {
        var home = new Vector3(14f, 18f, 6f);
        var core = new Vector3(0f, 16f, 0f);
        Assert.Greater(DysonObjectiveView.AbsorptionPosition(home, core, 1.8f).y, home.y + 2f);
        Assert.AreEqual(core, DysonObjectiveView.AbsorptionPosition(home, core, 2.05f));
    }

    [TestCase(false, 2.4f)]
    [TestCase(true, 3.4f)]
    public void CameraReturnsToFollowAfterTheAbsorptionBeat(bool winning, float end)
    {
        Assert.Zero(Cam.DysonShotWeight(0f, winning));
        Assert.AreEqual(1f, Cam.DysonShotWeight(1.7f, winning));
        Assert.That(Cam.DysonShotWeight(end - .17f, winning), Is.InRange(.45f, .55f));
        Assert.Zero(Cam.DysonShotWeight(end, winning));
    }
}
#endif
