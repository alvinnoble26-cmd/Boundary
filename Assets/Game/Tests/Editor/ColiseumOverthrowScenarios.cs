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
        GameObject.Find("EZ First Match/Choices/Play now")?.GetComponent<Button>().onClick.Invoke();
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
        yield return new WaitForEndOfFrame();
        Assert.IsFalse(rider.transform.Find("Opponent Health Bar").GetComponent<Canvas>().enabled,
            "The owner nameplate must not obscure upward first-person aim");
        Assert.IsTrue(BoundaryPlayerState.TryGetOpponent(rider.GetComponent<BoundaryPlayerState>(), out var rival));
        Assert.IsTrue(rival.transform.Find("Opponent Health Bar").GetComponent<Canvas>().enabled,
            "The other fighter should keep their identifying health bar");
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

    // Opt-in soak. Unlike the short cinematic fixtures, no fighter, ball,
    // scoring state, roof or release is staged for any match.
    public static IEnumerator AutonomousScoringMatrix() => RunScoringMatrix(false);

    public static IEnumerator WestRoofScoringMatrix() => RunScoringMatrix(true);

    private static IEnumerator RunScoringMatrix(bool westOpening)
    {
        string config = System.Environment.GetEnvironmentVariable("BOUNDARY_CPU_MATRIX");
        if (string.IsNullOrWhiteSpace(config)) Assert.Ignore("Set BOUNDARY_CPU_MATRIX=30,30,10 for passive, contested and mixed 2v2 matches.");
        var counts = config.Split(',');
        Assert.AreEqual(3, counts.Length);
        int seed = int.TryParse(System.Environment.GetEnvironmentVariable("BOUNDARY_CPU_SEED"), out var first) ? first : 703;
        int rate = int.TryParse(System.Environment.GetEnvironmentVariable("BOUNDARY_CPU_SPEED"), out var speed)
            ? Mathf.Clamp(speed, 1, 8) : 1;
        Directory.CreateDirectory(EvidenceDir);
        string report = Path.Combine(EvidenceDir, "autonomous-matrix.csv");
        string positions = Path.Combine(EvidenceDir, "cpu-positions.csv");
        string rosters = Path.Combine(EvidenceDir, "cpu-rosters.csv");
        File.WriteAllText(rosters, "mode,seed,seat,x,y,z,kit\n");
        File.WriteAllText(positions, "mode,seed,seconds,side,x,y,z,carrier,ballX,ballY,ballZ,shipX,shipY,shipZ,role,goalX,goalY,goalZ\n");
        var kitField = typeof(BoundaryCpuController).GetField("loadout", PrivateInstance);
        var taskField = typeof(BoundaryCpuController).GetField("objectiveTask", PrivateInstance);
        var goalField = typeof(BoundaryCpuController).GetField("navigationGoal", PrivateInstance);
        File.WriteAllText(report, "mode,seed,seconds,firstGoal,cyan,orange,shipX,shipY,shipZ,wonOnTime,fixedStep,clockDrift,wallSeconds,firstPickup,firstLossOfPossession,possessions\n");
        var random = Random.state;
        float captureStep = Time.captureDeltaTime;
        int renderInterval = UnityEngine.Rendering.OnDemandRendering.renderFrameInterval;
        var failures = new System.Collections.Generic.List<string>();
        yield return EnterPracticeMenu();
        var original = LoadoutManager.I.GetSelectedAbilities();
        try
        {
            for (int mode = 0; mode < 3; mode++)
            {
                string label = mode == 0 ? "passive" : mode == 1 ? "contested" : "teams";
                int count = int.Parse(counts[mode]);
                Assert.That(count, Is.InRange(0, 100));
                int passed = 0;
                bool checkedResult = false;
                for (int run = 0; run < count; run++, seed++)
                {
                    Random.InitState(seed);
                    yield return StartHost(liveCombat: true, autonomous: true, teams: mode == 2,
                        tactical: new[] {AbilityId.Hollow, AbilityId.AttractThrow, AbilityId.Echo});
                    var match = BoundaryMatchController.Instance;
                    yield return Until(() => match.Stars.active && Time.timeScale > 0, "No active Star round", 6);
                    if (westOpening)
                    {
                        var round = match.Stars;
                        Assert.IsTrue(round.bubble && round.carrier == 0 && round.cyanScore + round.orangeScore == 0);
                        round.ship = new Vector3(-135f, 68.96f, -105f);
                        typeof(BoundaryMatchController).GetField("round", PrivateInstance).SetValue(match, round);
                        Server(match, "PublishStars");
                    }
                    var local = rider.GetComponent<BoundaryPlayerState>();
                    Assert.IsTrue(BoundaryPlayerState.TryGetOpponent(local, out var enemy));
                    if (mode != 0) Assert.NotNull(BoundaryCpuController.CreatePracticeAutopilot(rider, enemy.GetComponent<PlayerMovement>()));
                    var pilots = Object.FindObjectsByType<BoundaryCpuController>(FindObjectsSortMode.None);
                    Assert.AreEqual(mode == 0 ? 1 : mode == 1 ? 2 : 4, pilots.Length);
                    var seats = new System.Collections.Generic.HashSet<int>();
                    foreach (var pilot in pilots)
                    {
                        var body = pilot.GetComponent<BoundaryPlayerState>();
                        int seat = match.RingSeat(body);
                        Assert.IsTrue(seat != 0 && seats.Add(seat), "Unassigned or duplicate CPU seat");
                        var kit = (AbilityId[])kitField.GetValue(pilot);
                        var p = pilot.transform.position;
                        string line = System.FormattableString.Invariant(
                            $"{label},{seed},{seat},{p.x:F2},{p.y:F2},{p.z:F2},{string.Join("|", kit)}");
                        File.AppendAllText(rosters, line + "\n");
                    }
                    float start = Time.time, firstGoal = -1f, nextSample = 0f;
                    var ship = match.Stars.ship;
                    float deadline = mode == 0 ? 120f : 180f;
                    float pickup = -1, release = -1;
                    int possessions = 0, previousCarrier = 0;
                    double networkStart = match.NetworkTime;
                    double realtime = Time.realtimeSinceStartupAsDouble;
                    // Unity's capture clock advances physics but not unscaledTime.
                    // In accelerated local tests only, schedule PurrNet's real host
                    // and client tick callbacks using that same amount of elapsed time.
                    // Neither tick counts nor match state are written by the test.
                    var manager = PurrNet.NetworkManager.main;
                    var tick = manager.tickModule;
                    manager.TryGetModule<PurrNet.Modules.TickManager>(false, out var clientTick);
                    var lastTick = typeof(PurrNet.Modules.TickManager).GetField("_lastTickTime", PrivateInstance);
                    double frameOffset = Time.timeAsDouble - Time.unscaledTimeAsDouble;
                    if (rate > 1)
                    {
                        Assert.IsTrue(manager.isServer && GameManager.I.IsCpuPractice);
                        Assert.NotNull(lastTick);
                        // PurrNet delivers at most five normal tick callbacks per frame.
                        Time.captureDeltaTime = Mathf.Min(rate / 60f, 4f / tick.tickRate);
                        UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 3;
                    }
                    StarMatchState score = match.Stars;
                    while (match && GameManager.I.State == GameManager.GameState.Playing && Time.time - start < deadline)
                    {
                        score = match.Stars;
                        int total = score.cyanScore + score.orangeScore;
                        if (Time.time >= nextSample || score.carrier != previousCarrier)
                        {
                            foreach (var pilot in pilots)
                            {
                                if (!pilot) continue;
                                var body = pilot.GetComponent<BoundaryPlayerState>();
                                int side = match.RingSeat(body);
                                var xyz = pilot.transform.position;
                                var goal = (Vector3)goalField.GetValue(pilot);
                                string point = System.FormattableString.Invariant(
                                    $"{label},{seed},{Time.time - start:F2},{side},{xyz.x:F1},{xyz.y:F1},{xyz.z:F1},{score.carrier},{score.ball.x:F1},{score.ball.y:F1},{score.ball.z:F1},{score.ship.x:F1},{score.ship.y:F1},{score.ship.z:F1},{taskField.GetValue(pilot)},{goal.x:F1},{goal.y:F1},{goal.z:F1}");
                                File.AppendAllText(positions, point + "\n");
                            }
                            nextSample = Time.time + 8f;
                        }
                        if (score.carrier != previousCarrier)
                        {
                            if (score.carrier != 0)
                            {
                                possessions++;
                                if (pickup < 0) pickup = Time.time - start;
                            }
                            else if (release < 0) release = Time.time - start;
                            previousCarrier = score.carrier;
                        }
                        if (total > 3 || score.cyanScore < 0 || score.orangeScore < 0)
                            Assert.Fail("Impossible score during simulation");
                        if (total > 0 && firstGoal < 0) firstGoal = Time.time - start;
                        if (score.cyanScore >= 2 || score.orangeScore >= 2) break;
                        yield return null;
                        if (rate > 1)
                        {
                            double offset = Time.timeAsDouble - Time.unscaledTimeAsDouble;
                            float advance = (float)(offset - frameOffset);
                            frameOffset = offset;
                            lastTick.SetValue(tick, (float)lastTick.GetValue(tick) - advance);
                            if (clientTick != null && clientTick != tick)
                                lastTick.SetValue(clientTick, (float)lastTick.GetValue(clientTick) - advance);
                        }
                    }
                    float elapsed = Time.time - start;
                    double drift = System.Math.Abs(match.NetworkTime - networkStart - elapsed);
                    double wallTime = Time.realtimeSinceStartupAsDouble - realtime;
                    Time.captureDeltaTime = captureStep;
                    UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = renderInterval;
                    bool won = Mathf.Max(score.cyanScore, score.orangeScore) == 2 && elapsed <= deadline;
                    if (won && mode == 0)
                        Assert.AreEqual(2, match.Side(local) == 1 ? score.orangeScore : score.cyanScore, "Passive player won");
                    if (won) passed++;
                    var row = System.FormattableString.Invariant(
                        $"{label},{seed},{elapsed:F2},{firstGoal:F2},{score.cyanScore},{score.orangeScore},{ship.x:F2},{ship.y:F2},{ship.z:F2},{won},{Time.fixedDeltaTime:F4},{drift:F3},{wallTime:F2},{pickup:F2},{release:F2},{possessions}");
                    File.AppendAllText(report, row + "\n");
                    Debug.Log("[CPU matrix] " + row);
                    if (drift > .5)
                    {
                        failures.Add($"{label} {seed} network vs physics drift {drift:F2}s");
                        rate = 1;
                    }
                    if (won && !checkedResult)
                    {
                        yield return Until(() => SceneManager.GetActiveScene().name == "Menu", "Winner did not exit cleanly", 30);
                        Assert.AreNotEqual(GameManager.MatchResult.None, GameManager.I.lastMatchResult);
                        checkedResult = true;
                    }
                    else
                    {
                        // After one full result per mode, use the normal menu exit
                        // once the server has awarded its second goal.
                        GameManager.I.ExitGameToPlayPanel();
                        yield return Until(() => SceneManager.GetActiveScene().name == "Menu", "Match did not exit", 20);
                    }
                    startedPractice = false;
                    rider = null;
                    yield return null;
                }
                int required = mode == 0 ? Mathf.CeilToInt(count * (29f / 30f)) :
                    mode == 1 ? Mathf.CeilToInt(count * .9f) : count;
                if (passed < required) failures.Add($"{label} {passed}/{count} (required {required})");
            }
        }
        finally
        {
            Time.captureDeltaTime = captureStep;
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = renderInterval;
            Random.state = random;
            if (LoadoutManager.I)
            {
                LoadoutManager.I.Clear();
                foreach (var id in original) LoadoutManager.I.Toggle(id);
            }
        }
        Assert.IsEmpty(failures, string.Join(", ", failures));
    }

    public static IEnumerator CpuScoresFromNativeSpawn() => PlayCpuRound(false);

    public static IEnumerator PracticePilotScoresAcrossStation()
    {
        yield return StartHost(liveCombat:true, tactical:new[]{AbilityId.Hollow, AbilityId.AttractThrow, AbilityId.Echo});
        var match = BoundaryMatchController.Instance;
        var cpu = Object.FindFirstObjectByType<BoundaryCpuController>().GetComponent<PlayerMovement>();
        var owner = rider.GetComponent<BoundaryPlayerState>();
        // Reuse a clear station release and a real residential spawn from the duel trace.
        // Set up possession only. The brain must choose, release and bat the shot itself.
        Place(rider, new Vector3(32.1f, 34f, -99f));
        var stars = match.Stars;
        stars.ball = rider.transform.position + Vector3.up * .5f;
        stars.ship = new Vector3(49f, 47.96f, 153f);
        typeof(BoundaryMatchController).GetField("round", PrivateInstance).SetValue(match, stars);
        Assert.IsTrue((bool)Server(match, "ServerStarAction", owner, false, Vector3.forward, false));
        Assert.IsNotNull(BoundaryCpuController.CreatePracticeAutopilot(rider, cpu));
        float priorScale = Time.timeScale;
        try
        {
            Time.timeScale = 3f;
            var deadline = Time.time + 7f;
            bool struck = false;
            var speed = typeof(BoundaryMatchController).GetProperty("ServerBallVelocity", PrivateInstance);
            var tick = new WaitForFixedUpdate();
            while (Time.time < deadline && !match.Stars.energized)
            {
                yield return tick;
                var velocity = (Vector3)speed.GetValue(match);
                struck |= velocity.magnitude > StarMatchState.BlasterSpeed + 10f;
            }
            Assert.IsTrue(struck, "The volley never reached the ball.");
            Assert.IsTrue(match.Stars.energized, "The volley missed the roof.");
            Assert.AreEqual(1, match.Side(owner) > 0 ? match.Stars.cyanScore : match.Stars.orangeScore);
        }
        finally { Time.timeScale = priorScale; }
    }

    public static IEnumerator CarrierClearsBrokenWestBridgeAndScores() => WestBridgeGoal(false);
    public static IEnumerator CarrierClearsMissingJunctionAndScores() => WestBridgeGoal(true);
    public static IEnumerator CarrierTestsDoubleGapAndScores() => WestBridgeGoal(true, true);
    public static IEnumerator CarrierEscapesSeveredWestBridge() => WestBridgeGoal(true, true, true);
    public static IEnumerator CarrierWalksIntactWestBridge() => WestBridgeGoal(true, intact: true);

    private static IEnumerator WestBridgeGoal(bool fromStation, bool doubleGap = false, bool severed = false,
        bool intact = false)
    {
        yield return StartHost(liveCombat:true, autonomous:true);
        var match = BoundaryMatchController.Instance;
        var bot = Object.FindFirstObjectByType<BoundaryCpuController>().GetComponent<PlayerMovement>();
        var fighter = bot.GetComponent<BoundaryPlayerState>();
        yield return Until(() => match.Stars.active, "No active objective", 4f);
        Vector3 inner = ColiseumSkybridge.DeckEnd(true), outer = ColiseumSkybridge.DeckEnd(false);
        Vector3 panel = Vector3.Lerp(inner, outer, (fromStation ? 9.5f : 8.5f) / 31f);
        Vector3 axis = (inner - outer).normalized;
        Assert.IsTrue(Physics.Raycast(panel + Vector3.up, Vector3.down, out var broken, 2, 1 << 3));
        Assert.AreEqual("Solid Amber", broken.collider.name);
        var missing = broken.collider;
        Collider adjacent = null, third = null, fourth = null;
        GameObject blockage = null;
        missing.enabled = intact;
        try
        {
            // Remove a complete slab between the station turn and the recorded
            // release position. Stage only the opening state and possession.
            Place(bot, severed || intact ? new Vector3(-51.7f, 39.25f, -106.1f) :
                doubleGap ? new Vector3(-50.9f, 39.1f, -105.8f) :
                fromStation ? new Vector3(-51.5f, 39.25f, -106.4f) : panel - axis * 5.5f);
            var stars = match.Stars;
            stars.ship = new Vector3(-135f, 68.96f, -105f);
            if (doubleGap)
            {
                Vector3 next = Vector3.Lerp(inner, outer, 8.5f / 31f);
                Assert.IsTrue(Physics.Raycast(next + Vector3.up, Vector3.down, out var gap, 2, 1 << 3));
                Assert.AreEqual("Solid Amber", gap.collider.name);
                adjacent = gap.collider;
                adjacent.enabled = false;
                var brain = bot.GetComponent<BoundaryCpuController>();
                if (severed)
                {
                    Assert.IsTrue(Physics.Raycast(Vector3.Lerp(inner, outer, 7.5f / 31f) + Vector3.up,
                        Vector3.down, out var gap3, 2, 1 << 3));
                    third = gap3.collider;
                    Assert.IsTrue(Physics.Raycast(Vector3.Lerp(inner, outer, 6.5f / 31f) + Vector3.up,
                        Vector3.down, out var gap4, 2, 1 << 3));
                    fourth = gap4.collider;
                    Assert.AreEqual("Solid Amber", third.name);
                    Assert.AreEqual("Solid Amber", fourth.name);
                    third.enabled = fourth.enabled = false;
                    var cable = typeof(BoundaryCpuController).GetMethod("BridgeCable", PrivateInstance);
                    var anchor = Vector3.Lerp(inner, outer, .31f) + axis * 21.3f +
                        Vector3.Cross(Vector3.up, axis).normalized * 1.6f;
                    object[] route = { match, anchor, default(Vector3) };
                    Assert.IsTrue((bool)cable.Invoke(brain, route), "No legal grapple across the severed bridge");
                    blockage = new GameObject("West cable obstruction", typeof(BoxCollider)) { layer = 3 };
                    blockage.transform.position = anchor + Vector3.up;
                    Physics.SyncTransforms();
                    Assert.IsFalse((bool)cable.Invoke(brain, route), "Planner accepted an occupied anchor");
                    blockage.SetActive(false);
                    Physics.SyncTransforms();
                }
                else
                {
                    var leap = typeof(BoundaryCpuController).GetMethod("TryBridgeLeap", PrivateInstance);
                    object[] args = { bot.TransitPhysicsFeet, stars.ship, default(Vector3), 0f, false };
                    Assert.IsTrue((bool)leap.Invoke(brain, args), "No clear route over the double gap");
                    Assert.IsTrue((bool)args[4], "The longer transfer needs a running start");
                    var landing = (Vector3)args[2];
                    Assert.Greater(landing.y, bot.TransitPhysicsFeet.y, "The landing should be uphill");
                    blockage = new GameObject("West landing obstruction", typeof(BoxCollider)) { layer = 3 };
                    blockage.transform.position = landing + Vector3.up;
                    Physics.SyncTransforms();
                    Assert.IsFalse((bool)leap.Invoke(brain, args), "Planner accepted an occupied landing");
                    blockage.SetActive(false);
                    Physics.SyncTransforms();
                }
            }
            stars.ball = bot.transform.position + Vector3.up * .5f;
            stars.cyanScore = stars.orangeScore = 1;
            typeof(BoundaryMatchController).GetField("round", PrivateInstance).SetValue(match, stars);
            Assert.IsTrue((bool)Server(match, "ServerStarAction", fighter, false, Vector3.forward, false));
            var jumps = typeof(PlayerMovement).GetProperty("GroundJumpCount", PrivateInstance);
            uint startJumps = (uint)jumps.GetValue(bot);
            float start = Time.time, sample = -1;
            bool crossed = false, passed = false, hooked = false, recovered = false;
            while (Time.time - start < 16f && !match.Stars.energized)
            {
                var feet = bot.TransitPhysicsFeet;
                passed |= match.Stars.carrier == 0 && !crossed;
                hooked |= passed && bot.MovementSuppressed;
                recovered |= hooked && match.CarryingStar(fighter);
                crossed |= bot.IsGrounded && Vector3.Dot(feet - panel, axis) > (doubleGap ? 8f : 2.7f) && feet.y > 38f;
                if (Time.time >= sample)
                {
                    Debug.Log($"[CPU west] {Time.time-start:F1}s feet {feet:F2} velocity {bot.rb.linearVelocity:F2} Star {match.Stars.ball:F2}");
                    sample = Time.time + .5f;
                }
                yield return null;
            }
            if (severed) Assert.IsTrue(recovered, $"Did not catch the self-pass. Passed {passed}, grappled {hooked}");
            else if (intact) Assert.IsFalse(passed, "An intact junction does not require a self-pass");
            else Assert.Greater((uint)jumps.GetValue(bot), startJumps, "No physical jump at the broken slab");
            Assert.IsTrue(crossed, "Carrier did not land on the far side");
            Assert.IsTrue(match.Stars.energized, "No goal from the western launch lane");
            Assert.AreEqual(2, match.Side(fighter) > 0 ? match.Stars.cyanScore : match.Stars.orangeScore);
        }
        finally
        {
            if (missing) missing.enabled = true;
            if (adjacent) adjacent.enabled = true;
            if (third) third.enabled = true;
            if (fourth) fourth.enabled = true;
            if (blockage) Object.Destroy(blockage);
        }
    }

    public static IEnumerator BotClimbsFromEastPromenade()
    {
        yield return StartHost(liveCombat:true, autonomous:true);
        var bot = Object.FindFirstObjectByType<BoundaryCpuController>().GetComponent<PlayerMovement>();
        var match = BoundaryMatchController.Instance;
        yield return Until(() => match.Stars.active, "No active objective", 4f);
        Place(bot, new Vector3(92.3f, -3f, -38.5f));
        float start = Time.time, sample = -1;
        bool onRamp = false;
        while (Time.time - start < 32f)
        {
            var feet = bot.TransitPhysicsFeet;
            onRamp |= feet.y > 3f;
            if (!onRamp && feet.x < 78f)
                Assert.Fail($"CPU abandoned the east ramp and grappled away from the corner: {feet:F2}");
            if (feet.y > ColiseumLandmarks.StationFloor - 1f &&
                Vector3.Distance(feet, ColiseumLandmarks.Station) < 29f) yield break;
            if (Time.time >= sample)
            {
                var waypoint = ColiseumCpuRoute.NextDeckPoint(feet, match.Stars.ball);
                Debug.Log($"[CPU ramp] {Time.time-start:F1}s feet {feet:F2} -> {waypoint:F2} speed {bot.rb.linearVelocity:F2}");
                sample = Time.time + 1;
            }
            yield return null;
        }
        Assert.Fail($"CPU never climbed the east promenade from the observed stall. Last feet {bot.TransitPhysicsFeet:F2}");
    }

    public static IEnumerator RecoverFromLowStationDeck()
    {
        yield return StartHost(liveCombat:true);
        var bot = Object.FindFirstObjectByType<BoundaryCpuController>(FindObjectsInactive.Include)
            .GetComponent<PlayerMovement>();
        var trapped = new Vector3(32.45f,-4.19f,-92.97f);
        Assert.IsTrue(Physics.Raycast(trapped + Vector3.up * 2f, Vector3.down, out var deck, 1f, 1<<3));
        Assert.That(deck.point.y, Is.EqualTo(-3f).Within(.02f));
        bot.rb.position = bot.transform.position = trapped;
        bot.rb.linearVelocity = Vector3.zero;
        Physics.SyncTransforms();
        yield return Until(() => bot.IsGrounded && Mathf.Abs(bot.TransitPhysicsFeet.y-deck.point.y)<.1f,
            "The stationary fighter stayed pinned between the roof and glass deck", 3f);
        var settled = bot.TransitPhysicsFeet;
        yield return new WaitForSeconds(1.3f);
        Assert.That(Vector3.Distance(bot.TransitPhysicsFeet,settled), Is.LessThan(.15f),
            "Recovery moved an already supported fighter");
    }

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
        yield return StartHost(liveCombat: true, tactical: new[] { AbilityId.AttractThrow });
        var kit = rider.GetComponent<PlayerAbilities>();
        var fields = (PurrNet.SyncDictionary<int, CosmicFieldState>)typeof(PlayerAbilities)
            .GetField("cosmicFields", PrivateInstance).GetValue(kit);
        CosmicFieldState well = default;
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
            if (point == 1)
            {
                Assert.IsTrue((bool)Server(kit, "ServerGravityWell", 0, Vector3.up, false));
                Assert.IsTrue(fields.TryGetValue(8, out well));
            }
            yield return Until(() => match.Stars.energized, "Ignition was not replicated", 2);
            var state = match.Stars;
            var home = state.ship;
            yield return null;
            var frozenPosition = rider.rb.position;
            var frozenVelocity = rider.rb.linearVelocity;
            double clock = match.NetworkTime;
            Assert.IsTrue(rider.GetComponent<PlayerAbilities>().CityCastLocked);
            yield return Until(() => (match.CinematicTime - state.ignitionTime) >= 1.8f, "Siphon never started", 3);
            Assert.AreEqual(0f, Time.timeScale);
            Assert.AreEqual(clock, match.NetworkTime, .003);
            Assert.AreEqual(frozenPosition, rider.rb.position);
            Assert.AreEqual(frozenVelocity, rider.rb.linearVelocity);
            if (point == 1)
            {
                Assert.IsTrue(fields.TryGetValue(8, out var held));
                Assert.AreEqual(well.serial, held.serial);
                Assert.AreEqual(well.started, held.started);
                Assert.IsFalse(held.launched);
                Assert.IsFalse((bool)Server(kit, "ServerGravityWell", 0, well.first.point, true),
                    "Reject a launch during absorption");
            }
            Assert.Greater(hull.position.y, home.y + 2f);
            Assert.Less(hull.localScale.x, .7f);
            Assert.That(camera.fieldOfView, Is.EqualTo(point == 1 ? 58f : 44f).Within(1f));
            Assert.AreEqual(GameManager.GameState.Playing, GameManager.I.State);
            float cameraEnd = point == 1 ? 2.4f : 3.4f;
            yield return Until(() => (match.CinematicTime - state.ignitionTime) >= cameraEnd, "Shot never ended", 3);
            yield return null;
            Assert.That(camera.fieldOfView, Is.EqualTo(gameplayFov).Within(1f));
            if (point == 1)
            {
                yield return Until(() => !match.Stars.energized, "Round did not reset", 2);
                yield return new WaitForEndOfFrame();
                Assert.AreEqual(1f, Time.timeScale);
                Assert.IsTrue(fields.TryGetValue(8, out var resumed));
                Assert.AreEqual(well.serial, resumed.serial, "The active ability must survive the score");
                Assert.That(match.NetworkTime - resumed.started, Is.InRange(0d, .6d));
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
            // Compare with the displayed view, before the next physics tick rotates the rig.
            yield return new WaitForEndOfFrame();
            Assert.IsTrue(match.CarryingStar(owner), "Fired before release");
            Vector3 aim = camera.ViewportPointToRay(new Vector3(.5f, .5f, 0f)).direction;
            Vector3 expected = aim * StarMatchState.BlasterSpeed + Vector3.ClampMagnitude(rider.WorldVelocity, 42f) * .2f;
            var bow=rider.transform.Find("Solar blaster");
            Assert.IsTrue(bow && bow.gameObject.activeInHierarchy);
            Finger(device,2,point,UnityEngine.InputSystem.TouchPhase.Ended);
            yield return Until(() => !match.CarryingStar(owner),"Touch did not fire on release",2);
            var velocity = (Vector3)typeof(BoundaryMatchController).GetField("ballVelocity", PrivateInstance).GetValue(match);
            Assert.Less(Vector3.Distance(expected, velocity), .75f, "Server shot missed the release crosshair");
            yield return null;
            Assert.IsFalse(bow.gameObject.activeInHierarchy,"Touch release left the receiver visible");
            Assert.IsFalse(bow.Find("Support forearm").gameObject.activeInHierarchy);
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
            if (GameObject.Find("EZ First Match/Choices/Play now"))
                yield return TapMenu(device,"EZ First Match/Choices/Play now");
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
        const string layoutKey = "settings.mobileControlLayout.v1";
        string savedLayout = PlayerPrefs.GetString(layoutKey, "");
        try
        {
            PlayerPrefs.DeleteKey(layoutKey);
            using (var menuView = new PhoneViewport(1950,900))
            {
                SafeAreaFitter.SimulatedSafeArea = new Rect(84,28,1782,872);
                yield return EnterPracticeMenu();
                yield return new WaitForSecondsRealtime(1.4f);
                yield return CaptureDomainView("mobile-main-menu");
                var play = GameObject.Find("PlayButton").GetComponent<RectTransform>();
                yield return Tap(device,play);
                if (GameObject.Find("EZ First Match/Choices/Play now"))
                    yield return TapMenu(device,"EZ First Match/Choices/Play now");
                yield return Until(()=>GameObject.Find("AbilitiesButton"),"Touching Play did not expose Abilities",3);
                yield return new WaitForSecondsRealtime(0.6f);
                yield return Tap(device,GameObject.Find("AbilitiesButton").GetComponent<RectTransform>());
                yield return Until(()=>Object.FindFirstObjectByType<ColiseumLoadoutMenu>(),"Touch navigation did not reach loadout",3);
                yield return new WaitForSecondsRealtime(1.1f);
                var loadout = Object.FindFirstObjectByType<ColiseumLoadoutMenu>();
                Assert.AreEqual("Dash · 3.91s", loadout.transform.Find("Base kit controls/Dash base move/Action").GetComponent<TMPro.TMP_Text>().text);
                Assert.AreEqual("Grapple · 4.69s", loadout.transform.Find("Base kit controls/Grapple base move/Action").GetComponent<TMPro.TMP_Text>().text);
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
                        if (arc.inner == 0)
                        {
                            float radius = hitSize * .5f;
                            Assert.That(safe.xMax - rect.center.x - radius, Is.InRange(1f, safe.height * .02f));
                            Assert.That(rect.center.y - radius - safe.yMin, Is.InRange(1f, safe.height * .02f));
                        }
                        else Assert.Greater(hitSize, safe.height * .155f);
                    }
                    smallest=Mathf.Min(smallest,hitSize*millimetres);
                    Assert.IsTrue(safe.Contains(rect.min) && safe.Contains(rect.max),c.name+" outside safe area "+rect);
                    foreach (var previous in occupied) Assert.IsFalse(previous.Overlaps(rect),c.name+" overlaps "+previous+" at "+rect);
                    if(c.name=="Grab or throw Star Ball")
                    {
                        Assert.NotNull(c.GetComponent<CircleGraphic>());
                        Assert.That(rect.center.x, Is.EqualTo(occupied[3].center.x).Within(1f));
                        Assert.Greater(rect.yMin, occupied[3].yMax);
                        Assert.That(hitSize * millimetres, Is.InRange(9.5f, 10.3f));
                    }
                    occupied.Add(rect);
                }
                Assert.GreaterOrEqual(smallest,7f,"Combat touch target below 7 mm");
                var health = GameObject.Find("Health Value").GetComponent<RectTransform>();
                var healthCorners = new Vector3[4];
                health.GetWorldCorners(healthCorners);
                var readout = Rect.MinMaxRect(healthCorners[0].x, healthCorners[0].y, healthCorners[2].x, healthCorners[2].y);
                Assert.IsFalse(occupied[2].Overlaps(readout), "Slice covers the health readout");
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
                yield return Tap(device, dash);
                Assert.IsTrue(director.CarryingStar(human));
                Assert.IsFalse(rider.GetComponent<DashAbility>().IsActive);
                Assert.AreEqual("Throw the star first", GameObject.Find("Action feedback").GetComponent<Text>().text);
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
            if (savedLayout.Length == 0) PlayerPrefs.DeleteKey(layoutKey);
            else PlayerPrefs.SetString(layoutKey, savedLayout);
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
