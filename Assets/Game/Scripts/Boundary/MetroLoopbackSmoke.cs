#if DEVELOPMENT_BUILD && UNITY_STANDALONE && !BOUNDARY_LEGACY_STADIUM
using System;
using System.Collections;
using System.IO;
using PurrNet;
using PurrNet.Transports;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

// Invoked only by tools/test-metro-loopback.py, in a development *player*.
// Boot and Game use the normal prefab, transport, player spawner and match director.
public sealed class MetroLoopbackSmoke : MonoBehaviour
{
    private const string Prefix="[Metro smoke] ";
    // This development-only tool exercises the legacy breakable span and transit interchange.
    internal static bool LegacyQueueFixture { get; private set; }
    internal static bool UsesPreviousMetropolis { get; private set; }
    internal static readonly bool Rendered = Array.IndexOf(Environment.GetCommandLineArgs(),"-overthrow-rendered")>=0 &&
        Array.IndexOf(Environment.GetCommandLineArgs(),"-overthrow-smoke")>=0;
    // Client-only smoke against a dedicated test allocation. No server debug commands.
    private string allocatedHost;
    private bool host;
    private bool overthrow;
    private bool rejoin;
    private ushort port;
    private string peerCheckpoint;
    private NetworkManager net;
    private float deadline;
    private string stage;
    private bool finished;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        if (!Application.isBatchMode && !Rendered) return;
        string[] args=Environment.GetCommandLineArgs();
        int key=Array.IndexOf(args,"-metro-smoke");
        bool overthrow = false;
        if (key < 0) { key = Array.IndexOf(args,"-overthrow-smoke"); overthrow = key >= 0; }
        if (key<0) return;
        if (key+3>=args.Length || (args[key+1]!="host" && args[key+1]!="guest") ||
            !ushort.TryParse(args[key+2],out ushort port) || port<1024)
        {
            Debug.LogError(Prefix+"FAIL expected host|guest and a high loopback port.");
            Application.Quit(2);
            return;
        }
        UsesPreviousMetropolis = !overthrow;
        var runner=new GameObject("Metro loopback smoke").AddComponent<MetroLoopbackSmoke>();
        runner.overthrow=overthrow;
        runner.rejoin=overthrow && Array.IndexOf(args,"-overthrow-rejoin")>=0;
        runner.host=args[key+1]=="host";
        runner.port=port;
        runner.peerCheckpoint=args[key+3];
        runner.deadline=Time.realtimeSinceStartup+90f;
        runner.stage="Boot";
        DontDestroyOnLoad(runner.gameObject);
        SceneManager.sceneLoaded+=runner.ConfigureBoot;
    }

    private void ConfigureBoot(Scene scene,LoadSceneMode mode)
    {
        if (scene.name!="Boot") return;
        SceneManager.sceneLoaded-=ConfigureBoot;
        net=NetworkManager.main;
        if (net==null || !(net.transport is UDPTransport udp))
        {
            Fail("Boot UDP NetworkManager missing");
            return;
        }
        net.startServerFlags=0;
        net.startClientFlags=0;
        if (!host && overthrow && Environment.GetEnvironmentVariable("BOUNDARY_TEST_SIZE") != null)
            allocatedHost=Environment.GetEnvironmentVariable("BOUNDARY_TEST_HOST");
        udp.localValidationOnly=string.IsNullOrEmpty(allocatedHost);
        udp.address="127.0.0.1";
        udp.serverPort=port;
        udp.maxConnections = int.TryParse(Environment.GetEnvironmentVariable("BOUNDARY_TEST_SIZE"), out int n) ? n : 2;
        var driver=FindFirstObjectByType<ServerSceneDriver>();
        if (driver!=null) driver.enabled=false;
        QualitySettings.vSyncCount=0;
        Application.targetFrameRate=80;
        Application.runInBackground=true;
        StartCoroutine(Run());
    }

    private void Update()
    {
        if (!finished && Time.realtimeSinceStartup>deadline)
        {
            var match=BoundaryMatchController.Instance;
            string state=net!=null ? net.serverState+"/"+net.clientState+" players="+net.playerCount : "no transport";
            if (match!=null) state+=" phase="+match.Phase+" time="+match.PhaseElapsed;
            foreach (var fighter in FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None))
                state+=" [owner="+fighter.isOwner+" pose="+fighter.transform.position+" foot="+fighter.GetComponent<Collider>().bounds.min.y+" line="+fighter.OccupiedTransitLine+"]";
            Fail("timeout at "+stage+" "+state);
        }
    }

    private IEnumerator Run()
    {
        yield return null;
        if (overthrow && int.TryParse(Environment.GetEnvironmentVariable("BOUNDARY_TEST_SIZE"), out int size))
        {
            yield return CheckAllocation(size);
            yield break;
        }
        bool queue=overthrow && Environment.GetEnvironmentVariable("BOUNDARY_COLISEUM_EMULATOR")=="1";
        LegacyQueueFixture = queue;
        bool menuJoin=queue && Rendered && !host;
        if (menuJoin)
        {
            stage="Find Match from the multiplayer menu";
            yield return SceneManager.LoadSceneAsync("Menu");
            var play=GameObject.Find("PlayButton");
            if (!play) { Fail("Play control missing from Menu"); yield break; }
            play.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            yield return null;
            var online=GameObject.Find("Canvas/StartMenu/ServerSelectorButton");
            if (!online) { Fail("multiplayer entry missing"); yield break; }
            online.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            GameObject find;
            while (!(find=GameObject.Find("Canvas/MuiltiplayerMenu/Random Match"))) yield return null;
            find.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        }
        else if (queue)
        {
            stage="authenticated random match";
            if (host) Debug.Log(Prefix+"READY queue search");
            var signIn=ColiseumMatchSearch.SignIn();
            while (!signIn.IsCompleted) yield return null;
            if (!signIn.IsCompletedSuccessfully) { Fail("emulator sign-in: "+signIn.Exception?.GetBaseException().Message); yield break; }
            string attempt=Guid.NewGuid().ToString("N"), action="join";
            while (true)
            {
                var pending=ColiseumMatchSearch.Send(signIn.Result,attempt,action);
                while (!pending.IsCompleted) yield return null;
                if (!pending.IsCompletedSuccessfully) { Fail("queue HTTP request: "+pending.Exception?.GetBaseException().Message); yield break; }
                var reply=pending.Result;
                if (reply.status=="paired")
                {
                    if (reply.host!="127.0.0.1" || reply.port!=port) { Fail("wrong isolated allocation"); yield break; }
                    break;
                }
                if (reply.status!="waiting") { Fail("queue returned "+reply.status); yield break; }
                action="poll";
                yield return new WaitForSecondsRealtime(.3f);
            }
        }
        if (host)
        {
            net.StartHost();
            stage="host registration";
            while (!net.isHost || net.playerCount<1 || net.sceneModule==null) yield return null;
            net.sceneModule.LoadSceneAsync("Game",LoadSceneMode.Single);
            stage="director preloading";
            while (BoundaryMatchController.Instance==null) yield return null;
            // Break the orange span before the guest has connected. It must arrive
            // through observer replay on the independent guest process.
            if (!overthrow) BoundaryMatchController.Instance.ServerRegisterPlatformContact(100004);
            Debug.Log(Prefix+"READY restricted UDP loopback "+port);
        }
        else if (!menuJoin)
        {
            stage="joining UDP host";
            net.StartClient();
        }

        stage="two human owners and running round";
        BoundaryMatchController match;
        while ((match=BoundaryMatchController.Instance)==null || match.Phase==BoundaryPhase.Waiting ||
               net.playerCount!=2 || Time.timeScale<=0) yield return null;
        var players=FindObjectsByType<PlayerMovement>(FindObjectsInactive.Exclude,FindObjectsSortMode.None);
        if (players.Length!=2 || players[0].IsCpuControlled || players[1].IsCpuControlled ||
            players[0].isOwner==players[1].isOwner) { Fail("expected one local and one remote human"); yield break; }
        PlayerMovement local=players[0].isOwner ? players[0] : players[1];
        PlayerMovement remote=local==players[0] ? players[1] : players[0];
        var guest=host ? remote : local;
        var hostFighter=(host ? local : remote).GetComponent<BoundaryPlayerState>();
        var guestFighter=guest.GetComponent<BoundaryPlayerState>();
        if (hostFighter.SoulBars!=3 || guestFighter.SoulBars!=3) { Fail("initial Soul Bars"); yield break; }

#if !BOUNDARY_LEGACY_METROPOLIS
        if (overthrow)
        {
            yield return CheckOverthrow(match,hostFighter,guestFighter);
            yield break;
        }
#endif
        var transit=AlienTransit.Active;
        var cabin=transit.transform.Find("Maglev transit/Cyan gondola").GetComponent<Rigidbody>();
        Transform bridge=null;
        foreach (Transform item in transit.GetComponentsInChildren<Transform>(true))
            if (item.name=="Long Orange Skybridge") { bridge=item; break; }
        if (bridge==null) { Fail("orange span missing"); yield break; }
        stage="late-observer bridge and departure epoch";
        uint epoch;
        double seconds;
        while (bridge.gameObject.activeSelf || !match.TryGetTransitTime(out epoch,out seconds)) yield return null;

        // Drive the guest through the same InputAction bound to the mobile
        // thumbstick. Only the server is allowed to integrate its rigidbody.
        stage="remote thumbstick command";
        if (local.HasSimulationAuthority!=host || remote.HasSimulationAuthority!=host ||
            guest.GetComponent<NetworkTransform>().ownerAuth || guest.rb.isKinematic==host)
        { Fail("wrong movement authority"); yield break; }
        Vector3 guestStart=guest.transform.position;
        Gamepad pad=null;
        if (!host)
        {
            pad=InputSystem.AddDevice<Gamepad>();
            InputSystem.QueueStateEvent(pad,new GamepadState {leftStick=Vector2.right});
        }
        float walk=0f;
        bool sawInput=false;
        while (walk<1.2f || !sawInput)
        {
            Vector3 offset=guest.transform.position-guestStart;
            walk=new Vector2(offset.x,offset.z).magnitude;
            if (host) sawInput|=guest.moveInput.x>0.4f && Mathf.Abs(guest.moveInput.y)<0.2f;
            else sawInput|=local.GetComponent<PlayerInputReader>().Move.x>0.8f;
            yield return null;
        }
        if (!host)
        {
            InputSystem.QueueStateEvent(pad,new GamepadState());
            yield return null;
            InputSystem.RemoveDevice(pad);
        }
        while (match.PhaseElapsed<2.7f) yield return null;

        if (host)
        {
            // Fixture placement uses the server's normal remote-player body.
            // Subsequent roof occupancy, displacement and replication are gameplay.
            Vector3 deck=cabin.position+Vector3.up*AlienTransit.RoofHeight;
            var body=guest.rb;
            float footOffset=body.position.y-guest.GetComponent<Collider>().bounds.min.y;
            body.linearVelocity=Vector3.zero;
            body.position=deck+Vector3.up*(footOffset+0.03f);
            guest.transform.position=body.position;
            guest.GetComponent<NetworkTransform>()?.ForceSync();
        }
        else
        {
            // A guest's direct attempts must have no authority.
            guestFighter.ServerApplyAbilityDamage(11,hostFighter);
            if (guestFighter.CurrentHealth!=guestFighter.MaximumHealth) { Fail("client applied its own damage"); yield break; }
        }
        stage="server-validated roof passenger reaching the replicated roof pose";
        Collider passenger=guest.GetComponent<Collider>();
        // PurrNet can deliver the reliable occupancy SyncVar before the remote
        // NetworkTransform has finished interpolating the boarding displacement.
        // Begin measuring *ride* distance only once the remote capsule is actually on the car.
        int settled=0;
        while (settled<3)
        {
            Vector3 feet=passenger.bounds.center;
            feet.y=passenger.bounds.min.y;
            Vector3 offset=feet-cabin.position;
            bool onRoof=guest.OccupiedTransitLine==0 && Mathf.Abs(offset.y-AlienTransit.RoofHeight)<0.25f &&
                        Mathf.Abs(offset.x)<4.4f && Mathf.Abs(offset.z)<2.75f;
            settled=onRoof ? settled+1 : 0;
            yield return new WaitForFixedUpdate();
        }
        Vector3 boarding=guest.transform.position;
        if (host)
        {
            stage="server confirmed health and facade strike";
            while (match.PhaseElapsed<3f || hostFighter.IsServerInvulnerable) yield return null;
            hostFighter.ServerApplyAbilityDamage(7,guestFighter);
            // Server-side injection at an actual world panel exercises fracture,
            // pool and replicated snapshots independently of a chosen loadout.
            var wall=Array.Find(transit.GetComponentsInChildren<BoxCollider>(),c=>c.name=="Breakable pressure glass");
            if (wall==null) { Fail("missing fracture fixture"); yield break; }
            var impact=wall.bounds.center;
            match.ServerFracture(CityImpactKind.Slam,impact,Vector3.forward,130);
        }
        stage="replicated damage, chips and moving rider";
        while (hostFighter.CurrentHealth>=hostFighter.MaximumHealth || match.CityChunks.Count==0 ||
               Vector3.Distance(guest.transform.position,boarding)<5f) yield return null;
        if (guest.OccupiedTransitLine!=0) { Fail("rider left roof while travelling"); yield break; }
        if (Mathf.Abs(hostFighter.MaximumHealth-hostFighter.CurrentHealth-7f)>0.1f) { Fail("unexpected damage on host"); yield break; }
        match.TryGetTransitTime(out epoch,out seconds);
        Vector3 expected=transit.transform.TransformPoint(AlienTransit.PositionAt(0,seconds));
        float poseError=Vector3.Distance(expected,cabin.position);
        if (poseError>1.1f) { Fail("car diverged "+poseError); yield break; }
        Vector3 foot=guest.transform.position;
        foot.y=guest.GetComponent<Collider>().bounds.min.y;
        if (Mathf.Abs(foot.y-cabin.position.y-AlienTransit.RoofHeight)>0.5f)
        { Fail("rider elevation foot="+foot+" cabin="+cabin.position); yield break; }
        float rideDistance=Vector3.Distance(boarding,guest.transform.position);
        float radius=match.RingRadius;
        Debug.Log(Prefix+"CHECK "+(host ? "host" : "guest")+" epoch="+epoch+
            " hp="+hostFighter.CurrentHealth.ToString("F1",System.Globalization.CultureInfo.InvariantCulture)+" chunks="+match.CityChunks.Count);
        stage="other process verifying first health and world state";
        while (!System.IO.File.Exists(peerCheckpoint)) yield return new WaitForSecondsRealtime(0.08f);
        stage="replicated Soul break, ring contraction and train stasis";
        if (host)
        {
            hostFighter.ServerApplyAbilityDamage(SoulStockRules.StockHp,guestFighter);
        }
        while (!match.PhaseBreakFrozen) yield return null;
        yield return new WaitForFixedUpdate();
        Vector3 frozen=cabin.position;
        yield return new WaitForSecondsRealtime(0.09f);
        if (!match.PhaseBreakFrozen || Vector3.Distance(cabin.position,frozen)>0.30f)
        { Fail("gondola moved during Soul freeze"); yield break; }
        while (hostFighter.SoulBars!=2 || match.CityAct!=2 || match.RingRadius>=radius) yield return null;
        yield return CheckGuestAirBrake(match,guest,guestFighter,hostFighter);
        if (finished) yield break;
        Debug.Log(Prefix+"PASS "+(host ? "host" : "guest")+" epoch="+epoch+" humans=2 localOwners=1"+
            " inputTravel="+walk.ToString("F2")+" bars="+hostFighter.SoulBars+" hp="+hostFighter.CurrentHealth+" chunks="+match.CityChunks.Count+
            " roofRide="+rideDistance.ToString("F2")+" poseError="+poseError.ToString("F3")+
            " bridgeReplay=true soulFreeze=true ring="+match.RingRadius.ToString("F2")+
            " airBrake=spent,rejected,refilled guestBars="+guestFighter.SoulBars);
        finished=true;
        // The launcher normally retires both peers together after both PASS lines.
        yield return new WaitForSecondsRealtime(95f);
        Application.Quit(0);
    }

    private IEnumerator CheckGuestAirBrake(BoundaryMatchController match,PlayerMovement guest,
        BoundaryPlayerState guestFighter,BoundaryPlayerState hostFighter)
    {
        stage="guest's first Soul Bar air brake";
        while (match.PhaseBreakFrozen) yield return null;
        if (guestFighter.SoulBars!=3 || !guest.CityAirBrakeReady)
        { Fail("guest air brake was not ready on its first bar"); yield break; }
        Gamepad pad=host ? null : InputSystem.AddDevice<Gamepad>();
        try
        {
            for (int trial=1;trial<=2;trial++)
            {
                stage="server preparing guest fast fall "+trial;
                string trialFile=peerCheckpoint+".fall-"+trial;
                if (host)
                {
                    // This column is above the real central station, within the ring.
                    // Raycast its uppermost solid landing so the zero-input fighter
                    // cannot accidentally die if the test fails to recover them.
                    Vector3 column=AlienTransit.Active.transform.TransformPoint(new Vector3(16.5f,90,0));
                    if (!Physics.Raycast(column,Vector3.down,out var floor,130f,1<<3,QueryTriggerInteraction.Ignore) ||
                        floor.normal.y<0.75f || floor.collider.attachedRigidbody!=null)
                    { Fail("guest fall needs a solid static station landing"); yield break; }
                    Vector3 start=floor.point+Vector3.up*24f;
                    guest.rb.position=start;
                    guest.transform.position=start;
                    guest.rb.linearVelocity=Vector3.down*(PlayerMovement.CityAirBrakeFallSpeed+4f);
                    guest.GetComponent<NetworkTransform>().ForceSync();
                    while (guest.IsGrounded || guestFighter.State!=BoundaryKnockoutState.Airborne ||
                           guest.WorldVelocity.y>-PlayerMovement.CityAirBrakeFallSpeed)
                        yield return new WaitForFixedUpdate();
                    if (guest.CanCityAirBrake!=(trial==1))
                    { Fail("unexpected server air-brake eligibility before trial "+trial); yield break; }
                    File.WriteAllText(trialFile,"falling");
                }
                else
                {
                    while (!File.Exists(trialFile) || guest.WorldVelocity.y>-PlayerMovement.CityAirBrakeFallSpeed)
                        yield return null;
                    // The right trigger is the mobile jump button's control. On
                    // the retry the stick identifies that very input packet on the server.
                    InputSystem.QueueStateEvent(pad,new GamepadState {rightTrigger=1,
                        leftStick=trial==2 ? Vector2.left : Vector2.zero});
                    while (!guest.GetComponent<PlayerInputReader>().IsJumpHeld) yield return null;
                }
                stage="checking guest air-brake command "+trial;
                if (trial==1)
                {
                    // Independent processes must both see the spent bit AND upward
                    // velocity. The client reads the actual replicated motion sample.
                    while (guest.CityAirBrakeReady || guest.WorldVelocity.y<2f) yield return null;
                }
                else if (host)
                {
                    while (guest.moveInput.x>-.5f) yield return new WaitForFixedUpdate();
                    yield return new WaitForFixedUpdate();
                    if (guest.CityAirBrakeReady || guest.IsGrounded || guest.WorldVelocity.y>-PlayerMovement.CityAirBrakeFallSpeed)
                    { Fail("guest's second jump recovered twice on one Soul Bar"); yield break; }
                    File.WriteAllText(trialFile+".rejected","still falling");
                }
                else
                {
                    while (!File.Exists(trialFile+".rejected")) yield return null;
                    if (guest.CityAirBrakeReady || guest.WorldVelocity.y>=0f)
                    { Fail("guest replica did not retain the spent, falling state"); yield break; }
                }
                if (!host)
                {
                    InputSystem.QueueStateEvent(pad,new GamepadState());
                    while (guest.GetComponent<PlayerInputReader>().IsJumpHeld) yield return null;
                    File.WriteAllText(trialFile+".guest","verified");
                }
                else while (!File.Exists(trialFile+".guest")) yield return null;
            }
            stage="checking renewed guest charge after losing a Soul Bar";
            if (host)
            {
                while (guestFighter.IsServerInvulnerable || match.PhaseBreakFrozen) yield return null;
                guestFighter.ServerApplyAbilityDamage(SoulStockRules.StockHp,hostFighter);
            }
            while (guestFighter.SoulBars!=2 || !guest.CityAirBrakeReady) yield return null;
        }
        finally
        {
            if (pad!=null) InputSystem.RemoveDevice(pad);
        }
    }

#if !BOUNDARY_LEGACY_METROPOLIS
    private IEnumerator CheckOverthrow(BoundaryMatchController match,BoundaryPlayerState first,BoundaryPlayerState second)
    {
        stage="server objective spawn";
        while (!match.Stars.active) yield return null;
        if (!match.TryGetTransitTime(out uint epoch,out _)) { Fail("server epoch missing"); yield break; }
        if (!StarMatchState.InArena(match.Stars.ball) || !StarMatchState.InArena(match.Stars.ship))
        { Fail("invalid objective placement"); yield break; }
        var initialShip=match.Stars.ship;
        var kit=second.GetComponent<PlayerAbilities>();
        if (host)
        {
            var move=second.GetComponent<PlayerMovement>();
            move.rb.position=move.transform.position=match.Stars.ball;
            move.rb.linearVelocity=Vector3.zero;
            move.GetComponent<NetworkTransform>().ForceSync();
        }
        stage="guest ownership RPC grab and server carry lock";
        if (!host)
        {
            while ((second.transform.position-match.Stars.ball).sqrMagnitude>9) yield return null;
            kit.StarButton(false,Vector3.forward,false);
        }
        while (!match.CarryingStar(second) || !kit.CityCastLocked) yield return null;
        if(match.Stars.bubble){ Fail("containment persisted after guest catch"); yield break; }
        if(!host) kit.BeginStarCharge();
        while(match.Stars.chargeStarted<=0) yield return null;
        Debug.Log(Prefix+"CHECK "+(host?"host":"guest")+" epoch="+epoch+" carrier="+match.Stars.carrier);
        while (!File.Exists(peerCheckpoint)) yield return null;
        uint priorSnaps = kit.StarReleasePresentations;
        stage = "guest cancel, redraw and release";
        if (!host) kit.CancelStarCharge();
        while (match.Stars.chargeStarted > 0) yield return null;
        if (!match.CarryingStar(second)) { Fail("cancel lost possession"); yield break; }
        if (host) File.WriteAllText(peerCheckpoint+".cancel","observed");
        else
        {
            while (!File.Exists(peerCheckpoint+".cancel")) yield return null;
            kit.BeginStarCharge();
        }
        while (match.Stars.chargeStarted <= 0) yield return null;
        if (!host)
        {
            while (match.NetworkTime - match.Stars.chargeStarted < .575) yield return null;
            kit.StarButton(true,Vector3.up,false);
        }
        while (match.CarryingStar(second)) yield return null;
        if (match.Stars.chargeStarted > 0) { Fail("release retained draw"); yield break; }
        if (Rendered)
        {
            yield return new WaitForSeconds(.08f);
            if (kit.StarReleasePresentations != priorSnaps+1)
            { Fail("expected one bow snap on this peer"); yield break; }
        }
        stage = "guest recatches the released star";
        if (host)
        {
            // Arrange a contested catch on the same tick for both processes.
            // The normal owner grab RPC still has to pass range and lock checks.
            var move = second.GetComponent<PlayerMovement>();
            while (!match.CarryingStar(second))
            {
                move.rb.position = move.transform.position = match.Stars.ball;
                move.rb.linearVelocity = Vector3.zero;
                move.GetComponent<NetworkTransform>().ForceSync();
                yield return new WaitForSeconds(.06f);
            }
        }
        else
        {
            // A vertical lob returns to the launch point. Re-grab outside the
            // shooter's release lock before continuing the existing fumble check.
            yield return new WaitForSeconds(.18f);
            while (!match.CarryingStar(second))
            {
                if (StarMatchState.CanReachBall(second.transform.position,match.Stars.ball))
                    kit.StarButton(false,Vector3.forward,false);
                yield return new WaitForSeconds(.1f);
            }
            kit.BeginStarCharge();
        }
        while (!match.CarryingStar(second) || match.Stars.chargeStarted <= 0) yield return null;
        if (!host) File.WriteAllText(peerCheckpoint+".rearmed","observed");
        if (host)
        {
            while (second.IsServerInvulnerable || !File.Exists(peerCheckpoint+".rearmed")) yield return null;
            if (!second.ServerTryApplyCityHit(first,3) || match.CarryingStar(second) ||
                match.ServerStarAction(second,false,Vector3.forward,false)) { Fail("fumble and pickup lock"); yield break; }
            var ship=match.Stars.ship;
            match.StarImpulse(first,ship,Vector3.up,0,14,70);
            // The scoring ship can spawn above an indestructible promenade.
            // Exercise fracture replication on a registered tile with an exposed face.
            foreach (var tile in FindObjectsByType<ModularCityTile>(FindObjectsSortMode.None))
            {
                if (!tile.TryGetComponent<BoxCollider>(out var box) || !box.enabled) continue;
                var top = box.bounds.center + Vector3.up * (box.bounds.extents.y+.1f);
                if (!Physics.Raycast(top,Vector3.down,out var face,.3f,1<<3,QueryTriggerInteraction.Ignore) ||
                    face.collider != box) continue;
                if (match.ServerFracture(CityImpactKind.Slam,face.point,Vector3.down,120,null,0) > 0) break;
            }
        }
        stage="replicated fumble, ship impulse and fracture";
        while (match.Stars.carrier!=0 || match.CityChunks.Count==0 ||
            Vector3.Distance(initialShip,match.Stars.ship)<.3f) yield return null;
        // Both instances observe the same owner's death, destination and network
        // deadline before allowing the next death (the transport may batch updates).
        foreach(bool fall in new[]{true,false})
        {
            string token=peerCheckpoint+(fall ? ".fall" : ".kill");
            stage=fall ? "void rescue" : "combat rescue";
            if (!host) File.WriteAllText(token+".ready","ready");
            if(host)
            {
                while(!File.Exists(token+".ready") || second.IsServerInvulnerable) yield return null;
                if(fall)
                {
                    var body=second.GetComponent<Rigidbody>();
                    body.position=second.transform.position=Vector3.up*(BoundarySkyline.HorizonY-1);
                    body.linearVelocity=Vector3.down;
                }
                else second.ServerTryApplyCityHit(first,second.MaximumHealth);
            }
            while(!second.Respawning) yield return null;
            if(second.VoidRespawn!=fall || !second.GetComponent<PlayerAbilities>().CityCastLocked)
            {Fail("replicated rescue cause or cast lock");yield break;}
            while(second.RespawnRemaining>.7f) yield return null;
            if (Rendered)
            {
                var pod=FindFirstObjectByType<AlienRematerialization>();
                var view=(host ? first : second).GetComponentInChildren<Camera>();
                if (!pod || !view) {Fail("missing rendered rescue pod");yield break;}
                Camera observer=null;
                if(host)
                {
                    // Show the same remote arrival from outside the pod. The
                    // joining client keeps its real countdown camera and controls.
                    observer=new GameObject("Rescue observation camera").AddComponent<Camera>();
                    observer.CopyFrom(view);
                    observer.depth=view.depth+10;
                    var away=Vector3.ProjectOnPlane(second.RespawnSite-match.Stars.ship,Vector3.up).normalized;
                    observer.transform.position=second.RespawnSite+away*7+Vector3.up*3;
                    observer.transform.LookAt(second.RespawnSite+Vector3.up*2);
                    view=observer;
                }
                yield return new WaitForEndOfFrame();
                var shell=pod.transform.Find("Skin reconstruction");
                Vector3 screen=shell ? view.WorldToViewportPoint(shell.position) : Vector3.back;
                if(!shell || !shell.gameObject.activeInHierarchy || screen.z<=0 || screen.x<0 || screen.x>1 || screen.y<0 || screen.y>1)
                {Fail("pod outside observation frame");yield break;}
                ScreenCapture.CaptureScreenshot(token+(host ? "-host.png" : "-owner.png"));
                yield return null; yield return new WaitForEndOfFrame();
                if(observer) Destroy(observer.gameObject);
            }
            double end=match.NetworkTime+second.RespawnRemaining;
            Vector3 site=second.RespawnSite;
            while(second.Respawning) yield return null;
            if(second.CurrentHealth<=0 || Vector3.Distance(second.transform.position,site)>4f)
            {
                yield return new WaitForSeconds(.2f);
                if(second.CurrentHealth<=0 || Vector3.Distance(second.transform.position,site)>4f)
                {Fail("owner did not exit rescue pod");yield break;}
            }
            Debug.Log(Prefix+"RESCUE "+(host?"host":"guest")+" cause="+(fall?"void":"eliminated")+
                " deadline="+end.ToString("F2")+" site="+site);
            if(!host) File.WriteAllText(token+".seen","released");
            else while(!File.Exists(token+".seen")) yield return null;
        }
        if (rejoin)
        {
            stage="transport reconnect during active fields";
            string leftFile=peerCheckpoint+".left";
            string backFile=peerCheckpoint+".rejoined";
            int startingSide=match.Side(first);
            if (host)
            {
                while (net.playerCount!=1 || second!=null && second.isSpawned) yield return null;
                File.WriteAllText(leftFile,"released");
            }
            else
            {
                net.StopClient();
                while (net.clientState!=ConnectionState.Disconnected || !File.Exists(leftFile)) yield return null;
                net.StartClient();
            }
            PlayerMovement[] pair;
            do
            {
                yield return null;
                match=BoundaryMatchController.Instance;
                pair=FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
            } while (net.playerCount!=2 || match==null || pair.Length!=2 || !pair[0].isSpawned ||
                !pair[1].isSpawned || pair[0].isOwner==pair[1].isOwner);
            first=(pair[0].isOwner==host ? pair[0] : pair[1]).GetComponent<BoundaryPlayerState>();
            second=(pair[0].isOwner==host ? pair[1] : pair[0]).GetComponent<BoundaryPlayerState>();
            kit=first.GetComponent<PlayerAbilities>();
            while (!match.Stars.active || match.Side(first)!=startingSide || match.CityChunks.Count==0) yield return null;
            if (!match.TryGetTransitTime(out uint sameEpoch,out _) || sameEpoch!=epoch)
            { Fail("reconnect restarted the round"); yield break; }
            if (host) { while (!File.Exists(backFile)) yield return null; }
            else File.WriteAllText(backFile,"restored");
            Debug.Log(Prefix+"REJOIN "+(host?"host":"guest")+" epoch="+epoch+" carrier="+match.Stars.carrier);
        }
        for (int score=1;score<=2;score++)
        {
            stage="first to two, goal "+score;
            while (match.Stars.energized) yield return null;
            if (score == 2)
            {
                // Wait for the guest to receive the round reset before arranging
                // an immediate second goal. Snapshots can otherwise coalesce.
                string ready = peerCheckpoint+".next-round";
                if (!host) File.WriteAllText(ready,"ready");
                else while (!File.Exists(ready)) yield return null;
            }
            string observed=peerCheckpoint+".goal"+score;
            if (host)
            {
                var move=first.GetComponent<PlayerMovement>();
                move.rb.position=move.transform.position=match.Stars.ball;
                Physics.SyncTransforms();
                var contender=second.GetComponent<PlayerMovement>();
                contender.rb.position=contender.transform.position=match.Stars.ball+Vector3.right*.8f;
                Physics.SyncTransforms();
                if (!match.ServerStarAction(first,false,Vector3.forward,false) ||
                    match.ServerStarAction(second,false,Vector3.forward,false) || !match.CarryingStar(first))
                { Fail("same-tick contested pickup"); yield break; }
                move.rb.position=move.transform.position=match.Stars.ship+Vector3.up*4;
                Physics.SyncTransforms();
                if (!match.ServerStarAction(first,true,Vector3.down,false)) { Fail("score throw"); yield break; }
                if (score==2)
                {
                    // Star Ball uses one continuous health pool. One lethal hit
                    // starts respawn and subsequent hits must be rejected.
                    if (!first.ServerTryApplyCityHit(second,first.MaximumHealth))
                    { Fail("scorer damage at release"); yield break; }
                    if (!first.Respawning || first.CurrentHealth>0 || first.VoidRespawn || first.RespawnRemaining<5.8f)
                    { Fail("scorer missing six-second elimination penalty"); yield break; }
                }
            }
            while (!match.Stars.energized || match.Stars.cyanScore+match.Stars.orangeScore!=score) yield return null;
            if (Rendered)
            {
                stage="rendering ignition "+score;
                var presentation=FindFirstObjectByType<DysonObjectiveView>();
                var disk=presentation ? presentation.transform.Find("Dyson scoring ship") : null;
                var camera=(host ? first : second).GetComponentInChildren<Camera>();
                while (match.Stars.IgnitionAge(match.CinematicTime) < 1.8f) yield return null;
                yield return new WaitForEndOfFrame();
                float expectedFov = score == 2 ? 44f : 58f;
                if (!disk || !camera || disk.GetComponentsInChildren<Collider>().Length != 0 ||
                    disk.position.y <= match.Stars.ship.y + 2f || disk.localScale.x >= .7f ||
                    Mathf.Abs(camera.fieldOfView - expectedFov) > 1f)
                { Fail("peer missed the synchronized Dyson ascent or local camera shot"); yield break; }
                if (score == 2)
                    ScreenCapture.CaptureScreenshot(peerCheckpoint+(host ? ".host" : ".guest")+"-ignition.png");
            }
            if (!host) File.WriteAllText(observed,"ignition");
            else while (!File.Exists(observed)) yield return null;
        }
        stage="terminal result";
        while (GameManager.I.State != GameManager.GameState.GameOver) yield return null;
        if (GameManager.I.lastMatchResult != (host ? GameManager.MatchResult.Win : GameManager.MatchResult.Loss))
        { Fail("incorrect peer result"); yield break; }
        string reason = GameManager.I.lastEndReason;
        if (reason != "Dyson ignition (Cyan 2, Orange 0)" && reason != "Dyson ignition (Cyan 0, Orange 2)")
        { Fail("the final score did not reach the result screen intact"); yield break; }
        if (Rendered)
        {
            stage="visible result screen";
            string panel=host ? "Canvas/Won" : "Canvas/Lost";
            while (!GameObject.Find(panel)) yield return null;
            yield return new WaitForSecondsRealtime(.5f);
            Debug.Log(Prefix+"DISPLAY "+panel+" final ignition zoom complete");
        }
        Debug.Log(Prefix+"PASS "+(host?"host":"guest")+" epoch="+epoch+" ball ownership, fumble, debris, two ignitions and terminal result");
        finished=true;
        yield return new WaitForSecondsRealtime(2);
        Application.Quit(0);
    }
#endif

    // A separate headless process for every owner and a dedicated server.
    // Each process gets only its production-shaped allocation data.
    private IEnumerator CheckAllocation(int size)
    {
        string role = Environment.GetEnvironmentVariable("BOUNDARY_TEST_ROLE");
        bool server = role == "server";
        bool rift = Environment.GetEnvironmentVariable("BOUNDARY_TEST_RIFT") == "1";
        if (rift) deadline = Time.realtimeSinceStartup + 215;
        int humans = int.TryParse(Environment.GetEnvironmentVariable("BOUNDARY_TEST_HUMANS"), out var n) ? n : size;
        // Exercise an Orange victory with both a human and a CPU scoring.
        int side = size == 4 && humans == 2 ? -1 : 1;
        bool leave = Environment.GetEnvironmentVariable("BOUNDARY_TEST_LEAVE") == "1";
        if (server)
        {
            net.StartServer();
            while (!net.isServer || net.sceneModule == null) yield return null;
            net.sceneModule.LoadSceneAsync("Game",LoadSceneMode.Single);
            while (!BoundaryMatchController.Instance) yield return null;
            Debug.Log(Prefix+"READY dedicated server");
        }
        else
        {
            GameManager.I.JoinAllocation(size, Environment.GetEnvironmentVariable("BOUNDARY_TEST_SEAT"),
                allocatedHost ?? "127.0.0.1", port, true, rift, cpuName: size == 2 && humans == 1 ? 17 : -1);
        }

        stage = "waiting for all assigned owners";
        BoundaryMatchController match;
        while (!(match = BoundaryMatchController.Instance) || !(rift ? match.Rings.active : match.Stars.active))
        {
            if (server && net.playerCount < humans && match && match.Phase != BoundaryPhase.Waiting)
            { Fail("short-handed start"); yield break; }
            yield return null;
        }
        var roster = BoundaryPlayerState.Fighters;
        int mask;
        BoundaryPlayerState mine;
        do
        {
            yield return null;
            mask = 0;
            mine = null;
            for (int i=0; i<roster.Count; i++)
            {
                var player = roster[i];
                if (!player || !player.isSpawned || player.Seat == 0) continue;
                int bit = 1 << ((Mathf.Abs(player.Seat)-1)*2 + (player.Seat < 0 ? 1 : 0));
                if ((mask & bit) != 0) { Fail("duplicate seat"); yield break; }
                mask |= bit;
                if (!player.isOwner) continue;
                if (mine || server) { Fail("incorrect local ownership"); yield break; }
                mine = player;
            }
        } while (mask != (1 << size)-1 || (!server && !mine));
        if (roster.Count != size || net.playerCount != humans ||
            (!server && mine.Seat != int.Parse(role))) { Fail("roster mismatch"); yield break; }
        if (!match.TryGetTransitTime(out uint epoch, out _)) { Fail("missing epoch"); yield break; }
        if (!server)
        {
            for (int i = 0; i < roster.Count; i++)
            {
                var target = roster[i];
                int expected = mine.Seat * target.Seat < 0 ? Math.Sign(target.Seat) : 2;
                if (PlayerOutlinePresentation.TeamHighlight(mine, target) != expected)
                { Fail("incorrect local team outline"); yield break; }
            }
        }
        Debug.Log(Prefix+"ROSTER "+role+" players="+size+" epoch="+epoch);
        File.WriteAllText(peerCheckpoint+role,"ready");
        if (!string.IsNullOrEmpty(allocatedHost))
        {
            stage="hosted roster and replicated movement";
            for (int i=0; i<humans; i++)
            {
                int seat=(i%2==0 ? 1 : -1)*(1+i/2);
                while (!File.Exists(peerCheckpoint+seat)) yield return null;
            }
            var actor=Fighter(1);
            string recovery = Environment.GetEnvironmentVariable("BOUNDARY_TEST_RECOVERY");
            if (!string.IsNullOrEmpty(recovery))
            {
                stage = "session " + recovery;
                string marker = peerCheckpoint + ".suspended";
                var original = actor.id;
                yield return new WaitForSecondsRealtime(1.5f);
                if (mine == actor)
                {
                    double readyBy = Time.realtimeSinceStartupAsDouble + 4;
                    while (!GameManager.I.SeatConfirmed && Time.realtimeSinceStartupAsDouble < readyBy)
                        yield return null;
                    if (!GameManager.I.SeatConfirmed) { Fail("missing server receipt"); yield break; }
                    File.WriteAllText(marker, "away");
                    if (recovery == "exit") GameManager.I.ExitGameToPlayPanel();
                    else if (recovery == "reconnect") net.StopClient();
                    else GameManager.I.SendMessage("OnApplicationPause", true);
                    if (recovery == "timeout" || recovery == "exit")
                    {
                        while (!File.Exists(marker + ".won")) yield return null;
                        Debug.Log(Prefix+"PASS hosted departure "+recovery);
                        finished=true;
                        yield break;
                    }
                    yield return new WaitForSecondsRealtime(3f);
                    if (recovery == "resume") GameManager.I.SendMessage("OnApplicationPause", false);
                    stage = "restoring owner and cooldowns";
                    do
                    {
                        yield return null;
                        match = BoundaryMatchController.Instance;
                        actor = Fighter(1);
                    } while (!match || !actor || !actor.isSpawned || !actor.isOwner ||
                        !GameManager.I.SeatConfirmed || Time.timeScale == 0f);
                    if (roster.Count != size || actor.id != original || !match.TryGetTransitTime(out var restored, out _) ||
                        restored != epoch) { Fail("rejoin replaced actor or restarted match"); yield break; }
                    mine = actor;
                    File.WriteAllText(marker + ".back", "ready");
                    Debug.Log(Prefix + "RESTORED original actor, owner, cooldowns and epoch");
                }
                else
                {
                    while (!File.Exists(marker)) yield return null;
                    double started = Time.realtimeSinceStartupAsDouble;
                    float phase = match.PhaseElapsed;
                    if (recovery == "timeout" || recovery == "exit")
                    {
                        while (GameManager.I.lastMatchResult == GameManager.MatchResult.None) yield return null;
                        double seconds = Time.realtimeSinceStartupAsDouble - started;
                        if (GameManager.I.lastMatchResult != GameManager.MatchResult.Win ||
                            !GameManager.I.lastEndReason.Contains("forfeit") ||
                            (recovery == "timeout" ? seconds < 9.5 || seconds > 12 : seconds > 2))
                        { Fail("incorrect forfeit result or time " + seconds); yield break; }
                        File.WriteAllText(marker + ".won", "confirmed");
                        Debug.Log(Prefix+"PASS hosted "+recovery+" win at "+seconds.ToString("F2")+"s");
                        finished = true;
                        yield break;
                    }
                    while (!File.Exists(marker + ".back")) yield return null;
                    if (match.PhaseElapsed - phase < 2 || roster.Count != size || !actor || actor.id != original)
                    { Fail("simulation paused or duplicate actor"); yield break; }
                }
            }
            var initial=actor.transform.position;
            File.WriteAllText(peerCheckpoint+role+".watch","watching");
            if (mine==actor)
            {
                for (int i=0; i<humans; i++)
                {
                    int seat=(i%2==0 ? 1 : -1)*(1+i/2);
                    while (!File.Exists(peerCheckpoint+seat+".watch")) yield return null;
                }
                var pad=InputSystem.AddDevice<Gamepad>();
                if (Rendered && Environment.GetEnvironmentVariable("BOUNDARY_TEST_RESPONSE") == "1")
                {
                    stage="owner view response";
                    var view=actor.GetComponentInChildren<Cam>(true);
                    var motor=actor.GetComponent<PlayerMovement>();
                    while (!view.DrivesOwnerInput || GameManager.I.State != GameManager.GameState.Playing ||
                           match.PhaseBreakFrozen || BoundaryMatchController.GameplayPaused || Time.timeScale == 0f)
                        yield return null;
                    yield return new WaitForSecondsRealtime(.5f);
                    var eye=view.GameplayCamera.transform;
                    var startEye=eye.position;
                    var startBody=actor.transform.position;
                    uint initialTick = motor.ConfirmedMotionTick;
                    double pressedAt=Time.realtimeSinceStartupAsDouble;
                    double firstEye=-1, firstBody=-1;
                    int sampleFrame=Time.frameCount, firstFrame=-1;
                    InputSystem.QueueStateEvent(pad,new GamepadState {leftStick=Vector2.up});
                    while (Time.realtimeSinceStartupAsDouble-pressedAt<1.2)
                    {
                        yield return new WaitForEndOfFrame();
                        double ms=1000*(Time.realtimeSinceStartupAsDouble-pressedAt);
                        if (firstEye<0 && Vector3.ProjectOnPlane(eye.position-startEye,Vector3.up).magnitude>.01f)
                        {
                            firstEye=ms;
                            firstFrame=Time.frameCount-sampleFrame;
                        }
                        if (firstBody<0 && Vector3.ProjectOnPlane(actor.transform.position-startBody,Vector3.up).magnitude>.01f)
                            firstBody=ms;
                        if ((eye.position-actor.transform.position).sqrMagnitude>16f || !motor.rb.isKinematic)
                        { Fail("owner view escaped its bounds or took physics authority"); yield break; }
                        if (firstBody>=0 && ms>=700) break;
                    }
                    Debug.Log(Prefix+"RESPONSE view_ms="+firstEye.ToString("F1")+" frame="+firstFrame+
                        " body_ms="+firstBody.ToString("F1")+" ack="+(motor.ConfirmedMotionTick != initialTick));
                    if (motor.ConfirmedMotionTick == initialTick) { Fail("no fresh server movement sample"); yield break; }
                    if (firstEye<0 || firstFrame>2 || firstBody<0 || firstEye>=firstBody)
                    { Fail("owner view waited for the server"); yield break; }
                    InputSystem.QueueStateEvent(pad,new GamepadState());
                    yield return new WaitForSecondsRealtime(1.2f);
                    Cursor.lockState=CursorLockMode.None;
                    var facing=eye.forward;
                    view.swipe.SubmitLookDelta(Vector2.right*60f);
                    yield return new WaitForEndOfFrame();
                    float turn=Vector3.Angle(facing,eye.forward);
                    Debug.Log(Prefix+"LOOK degrees="+turn.ToString("F1"));
                    if (turn<2f) { Fail("look did not turn in the input frame"); yield break; }
                }
                InputSystem.QueueStateEvent(pad,new GamepadState {leftStick=Vector2.up});
                yield return new WaitForSecondsRealtime(.8f);
                if (Environment.GetEnvironmentVariable("BOUNDARY_TEST_DASH") == "1")
                {
                    stage="hosted Dash confirmation";
                    var abilities=actor.GetComponent<PlayerAbilities>();
                    int before=GameManager.I.LocalAbilityUses(AbilityId.Dash);
                    double pressed=Time.realtimeSinceStartupAsDouble;
                    abilities.BasePress(AbilityId.Dash);
                    double dispatch=Time.realtimeSinceStartupAsDouble-pressed;
                    var dashVisual = actor.GetComponent<DashAbility>();
                    if (!dashVisual || !dashVisual.PresentingBurst)
                    { Fail("Dash did not respond in the press frame"); yield break; }
                    double lastFrame=pressed, longestFrame=0;
                    while (GameManager.I.LocalAbilityUses(AbilityId.Dash)==before &&
                           Time.realtimeSinceStartupAsDouble-pressed < 3)
                    {
                        yield return null;
                        double now=Time.realtimeSinceStartupAsDouble;
                        longestFrame=Math.Max(longestFrame,now-lastFrame);
                        lastFrame=now;
                    }
                    double elapsed=Time.realtimeSinceStartupAsDouble-pressed;
                    abilities.BasePress(AbilityId.Dash);
                    yield return new WaitForSecondsRealtime(.5f);
                    int casts=GameManager.I.LocalAbilityUses(AbilityId.Dash)-before;
                    Debug.Log(Prefix+"DASH acknowledged_ms="+(elapsed*1000).ToString("F1")+
                        " local=immediate dispatch_ms="+(dispatch*1000).ToString("F1")+" worst_frame_ms="+(longestFrame*1000).ToString("F1")+
                        " rtt_ms="+(net.tickModule.rtt*1000).ToString("F1")+" casts="+casts);
                    if (casts!=1 || elapsed>=3) { Fail("expected one confirmed Dash"); yield break; }
                }
                InputSystem.QueueStateEvent(pad,new GamepadState());
                yield return null;
                InputSystem.RemoveDevice(pad);
            }
            while (Vector3.ProjectOnPlane(actor.transform.position-initial,Vector3.up).sqrMagnitude < 1f) yield return null;
            if (match.Stars.active==rift || match.Rings.active!=rift || !mine.isOwner || net.isServer)
            { Fail("wrong hosted objective or authority"); yield break; }
            Debug.Log(Prefix+"PASS hosted "+role+" epoch="+epoch+" size="+size+" movement and "+(rift ? "Rift Rings" : "Dyson"));
            finished=true;
            yield break;
        }
#if !BOUNDARY_LEGACY_METROPOLIS
        if (Environment.GetEnvironmentVariable("BOUNDARY_TEST_FRACTURE")=="1")
        {
            stage="replicated Gravity Well breach";
            var city=CityFractureWorld.InScene(match.gameObject.scene);
            var wall=new GameObject("Loopback wall");
            wall.layer=3;
            wall.transform.position=new Vector3(42,128,-48);
            var face=wall.AddComponent<BoxCollider>();
            face.size=new Vector3(6,6,.5f);
            city.RegisterPanel(0,face,null);
            Physics.SyncTransforms();
            if (!server) File.WriteAllText(peerCheckpoint+role+".wall","ready");
            if (server)
            {
                for (int i=0;i<humans;i++)
                {
                    int seat=(i%2==0 ? 1 : -1)*(1+i/2);
                    while (!File.Exists(peerCheckpoint+seat+".wall")) yield return null;
                }
                while (match.PhaseElapsed<.4f) yield return null;
                city.ImplodeStructure(wall.transform.position-Vector3.forward*8,Vector3.forward);
            }
            while (face.enabled || match.CityChunks.Count<2) yield return null;
            int pieces=0;
            foreach (var item in match.CityChunks)
            {
                var piece=item.Value;
                if ((piece.origin-wall.transform.position).sqrMagnitude>36f) continue;
                if (piece.velocity.z>=0 || piece.impact!=CityImpactKind.Attract)
                { Fail("wrong replicated debris impulse"); yield break; }
                Debug.Log(Prefix+"FRAGMENT "+item.Key+" seed="+piece.seed+" size="+piece.size.ToString("F3")+
                    " velocity="+piece.velocity.ToString("F3"));
                pieces++;
            }
            if (pieces<2) { Fail("missing replicated fragments"); yield break; }
        }
#endif
        if (server)
        {
            for (int i = 0; i < roster.Count; i++)
            {
                var player = roster[i];
                int index = (Mathf.Abs(player.Seat)-1)*2 + (player.Seat < 0 ? 1 : 0);
                if (player.IsCpu != (index >= humans) || player.hasOwner == player.IsCpu)
                { Fail("incorrect CPU assignment"); yield break; }
                if (!player.IsCpu)
                    while (!File.Exists(peerCheckpoint+player.Seat)) yield return null;
                int allies = 0, rivals = 0;
                for (int j = 0; j < roster.Count; j++)
                {
                    var other = roster[j];
                    if (other == player) continue;
                    if ((player.transform.position - other.transform.position).sqrMagnitude < 2)
                    { Fail("overlapping spawns"); yield break; }
                    if (player.IsAlly(other)) allies++;
                    if (player.IsOpponent(other)) rivals++;
                }
                if (allies != size/2-1 || rivals != size/2) { Fail("incorrect teams"); yield break; }
            }
            if (humans < size)
            {
                stage = "server CPU movement";
                for (int i=0; i<roster.Count; i++)
                {
                    var bot = roster[i];
                    if (!bot.IsCpu) continue;
                    var movement = bot.GetComponent<PlayerMovement>();
                    var brain = bot.GetComponent<BoundaryCpuController>();
                    if (!brain || !movement.HasSimulationAuthority ||
                        !BoundaryPlayerState.TryGetOpponent(bot,out var enemy) || !bot.IsOpponent(enemy))
                    { Fail("CPU authority or opponent"); yield break; }
                    while (movement.moveInput.sqrMagnitude < .01f) yield return null;
                    // Keep the following scripted pickups deterministic after checking live movement.
                    brain.enabled = false;
                    movement.SetCpuInput(Vector3.zero,false);
                }
                Debug.Log(Prefix+"CPU inputs confirmed for "+(size-humans)+" unowned seats");
            }
            while (match.PhaseElapsed < 2.2f) yield return null;
            if (rift)
            {
                yield return CheckRift(match,role,size,humans,epoch);
                yield break;
            }
            var first = Fighter(side);
            var second = Fighter(size == 4 ? side * 2 : side);
            if (size == 4 && first.ServerTryApplyCityHit(second, 10)) { Fail("friendly fire"); yield break; }
            if (!first.ServerTryApplyCityHit(Fighter(-side), 10)) { Fail("enemy damage"); yield break; }
            for (int goal = 1; goal <= 2; goal++)
            {
                stage = "goal "+goal;
                while (match.Stars.energized) yield return null;
                if (leave && goal == 2)
                {
                    while (net.playerCount == size || (Fighter(-2) && Fighter(-2).owner.HasValue)) yield return null;
                    if (rejoin)
                    {
                        File.WriteAllText(peerCheckpoint + ".left", "left");
                        while (net.playerCount != size || !File.Exists(peerCheckpoint + ".rejoined")) yield return null;
                        if (roster.Count != size || !Fighter(-2)) { Fail("rejoin roster"); yield break; }
                    }
                }
                var scorer = goal == 1 ? second : first;
                var move = scorer.GetComponent<PlayerMovement>();
                move.rb.position = move.transform.position = match.Stars.ball;
                Physics.SyncTransforms();
                if (!match.ServerStarAction(scorer,false,Vector3.forward,false) || !match.CarryingStar(scorer))
                { Fail("pickup"); yield break; }
                if (size == 4 && (match.CarryingStar(goal == 1 ? first : second) ||
                    match.ServerStarAction(goal == 1 ? first : second,true,Vector3.up,false)))
                { Fail("teammate stole ball"); yield break; }
                yield return new WaitForSecondsRealtime(.35f);
                move.rb.position = move.transform.position = match.Stars.ship + Vector3.up * 4;
                Physics.SyncTransforms();
                if (!match.ServerStarAction(scorer,true,Vector3.down,false)) { Fail("throw"); yield break; }
                while (!match.Stars.energized) yield return null;
                if (!ExpectedScore(goal))
                { Fail("shared score"); yield break; }
            }
            // Rendered clients disconnect as they return to Menu, shrinking the live roster.
            for (int i=0; i<humans; i++)
            {
                int seat = (i % 2 == 0 ? 1 : -1) * (1 + i / 2);
                if (leave && !rejoin && seat == -2) continue;
                while (!File.Exists(peerCheckpoint+seat+".done")) yield return null;
            }
        }
        else
        {
            if (rift)
            {
                yield return CheckRift(match,role,size,humans,epoch);
                yield break;
            }
            stage = "team result";
            while (match.Stars.cyanScore + match.Stars.orangeScore < 1) yield return null;
            if (Rendered)
            {
                // Let the objective's LateUpdate consume the replicated carrier change.
                yield return null;
                var scorer = Fighter(size == 4 ? side * 2 : side);
                var weapon = scorer ? scorer.transform.Find("Solar blaster") : null;
                if (weapon && weapon.gameObject.activeInHierarchy && !match.CarryingStar(scorer))
                { Fail("blaster still visible on a former carrier"); yield break; }
                // Read the actual observer-side presentation. Only the test server
                // receives the expected inventory, so clients cannot mirror the fixture.
                foreach (var player in roster)
                {
                    if (!player) continue;
                    var appearance = player.GetComponent<AscentAppearance>();
                    Debug.Log(Prefix + "LOOK seat=" + player.Seat + " item=" +
                        (appearance ? appearance.AppliedItemId : ""));
                }
            }
            if (leave && mine.Seat == -2)
            {
                // Hold the automatic reconnect until the server observes the
                // detached actor, even if the score cinematic is still running.
                GameManager.I.SendMessage("OnApplicationPause", true);
                net.StopClient();
                if (!rejoin)
                {
                    Debug.Log(Prefix+"PASS departed player after first goal");
                    finished = true;
                    yield break;
                }
                stage = "reconnect with original seat";
                while (net.clientState != ConnectionState.Disconnected || !File.Exists(peerCheckpoint + ".left"))
                    yield return null;
                GameManager.I.SendMessage("OnApplicationPause", false);
                do
                {
                    yield return null;
                    match = BoundaryMatchController.Instance;
                    mine = Fighter(-2);
                } while (!match || !match.Stars.active || !mine || !mine.isSpawned || !mine.isOwner || roster.Count != size);
                if (match.Stars.cyanScore != 1 || !match.TryGetTransitTime(out uint sameEpoch, out _) || sameEpoch != epoch)
                { Fail("rejoin lost score or epoch"); yield break; }
                File.WriteAllText(peerCheckpoint + ".rejoined", "restored");
                Debug.Log(Prefix+"REJOIN Orange seat -2, same epoch and score");
            }
            if (Rendered && size == 4)
            {
                // Distinct test cosmetics on these clients only, including on the CPU seat.
                Fighter(side).GetComponent<PlayerAbilities>().ConfigurePracticeDummySkin("turtle");
                Fighter(side * 2).GetComponent<PlayerAbilities>().ConfigurePracticeDummySkin("solmolt");
            }
            while (GameManager.I.State != GameManager.GameState.GameOver) yield return null;
            if (GameManager.I.lastMatchResult != (mine.Seat * side > 0 ? GameManager.MatchResult.Win : GameManager.MatchResult.Loss) ||
                !ExpectedScore(2))
            { Fail("incorrect result"); yield break; }
            if (Rendered)
            {
                var film = GameManager.I.transform.Find("Victory Cinematic");
                var panes = film ? film.GetComponentsInChildren<UnityEngine.UI.RawImage>() : null;
                if (panes == null || panes.Length != size/2)
                { Fail("victory pane count"); yield break; }
                if (size == 4 && (!panes[0].texture.name.StartsWith("turtle ") || !panes[1].texture.name.StartsWith("solmolt ")))
                { Fail("wrong winners in split screen"); yield break; }
                yield return new WaitForSecondsRealtime(1.2f);
                ScreenCapture.CaptureScreenshot(peerCheckpoint+role+"-victory.png");
                stage = "victory cleanup and Menu";
                while (film || SceneManager.GetActiveScene().name != "Menu") yield return null;
                if (VictoryCinematic.BlocksMatchInput) { Fail("input blocked after victory"); yield break; }
            }
            File.WriteAllText(peerCheckpoint+role+".done","result");
        }
        Debug.Log(Prefix+"PASS "+role+" epoch="+epoch+" shared score "+(side > 0 ? "2-0" : "0-2"));
        finished=true;

        bool ExpectedScore(int goal) => match.Stars.cyanScore == (side > 0 ? goal : 0) &&
            match.Stars.orangeScore == (side < 0 ? goal : 0);

        BoundaryPlayerState Fighter(int seat)
        {
            for (int i=0;i<roster.Count;i++) if (roster[i].Seat == seat) return roster[i];
            return null;
        }
    }

    // Use genuine server physics and network time. Script only movement and the combat hit.
    private IEnumerator CheckRift(BoundaryMatchController match,string role,int size,int humans,uint epoch)
    {
        if (match.Stars.active) { Fail("two objectives"); yield break; }
        if (role == "server")
        {
            var sites = new System.Collections.Generic.HashSet<Vector3>();
            for (int i=1; i<=21; i++)
            {
                stage = "Rift Ring "+i;
                var state = match.Rings;
                if (state.sequence != i || (i<=20 && !sites.Add(state.site)) ||
                    !Physics.Raycast(state.site,Vector3.down,3f,1<<3,QueryTriggerInteraction.Ignore))
                { Fail("invalid site "+i+" "+state.site+" actual sequence "+state.sequence); yield break; }
                int seat = i <= 7 || i == 21 ? 1 : i <= 9 || i == 20 ? -1 : i <= 12 || size == 2 ? 1 : 2;
                var carrier = Fighter(seat);
                while (carrier.Respawning) yield return null;
                while (match.Rings.sequence == i)
                {
                    if (i==1 || match.NetworkTime >= state.opensAt) Place(carrier,state.site);
                    yield return new WaitForFixedUpdate();
                }
                if (match.NetworkTime < state.opensAt || match.Rings.Count(seat) != state.Count(seat)+1 ||
                    match.Rings.opensAt < match.NetworkTime + 4.5 || match.Rings.site == state.site)
                { Fail("pickup or preview "+i+" "+match.Rings.Cyan+"/"+match.Rings.Orange); yield break; }
                Debug.Log(Prefix+stage+" "+state.site+" score "+match.Rings.Cyan+"/"+match.Rings.Orange);
                if (i==7)
                {
                    stage = "combat spill";
                    if (!carrier.ServerTryApplyCityHit(Fighter(-1),1000) || match.LooseRingCount != 7 || match.Rings.Cyan!=0)
                    { Fail("spill "+match.LooseRingCount); yield break; }
                    yield return new WaitForSecondsRealtime(1);
                    var ally = Fighter(size==4 ? 2 : 1);
                    while (ally.Respawning) yield return null;
                    for (int pass=0; pass<(rejoin ? 2 : 1); pass++)
                    {
                        if (pass==1)
                        {
                            stage = "inventory on disconnect";
                            while (net.playerCount==humans || !Fighter(2) || Fighter(2).owner.HasValue) yield return null;
                            if (match.Rings.Count(2)!=7 || match.LooseRingCount!=0)
                            { Fail("detached actor lost or duplicated inventory"); yield break; }
                            File.WriteAllText(peerCheckpoint+".left","left");
                            while (!File.Exists(peerCheckpoint+".rejoined") || !Fighter(2)) yield return null;
                            ally=Fighter(2);
                        }
                        stage = "recover drops";
                        while (match.LooseRingCount > 0)
                        {
                            Place(ally,match.LooseRing(match.LooseRingCount-1).point+Vector3.up*.6f);
                            yield return new WaitForFixedUpdate();
                        }
                        if (match.Rings.Count(ally.Seat)!=7) { Fail("recovery"); yield break; }
                    }
                    yield return new WaitForSecondsRealtime(.6f);
                    stage = "void transfer";
                    while (!ally.Respawning)
                    {
                        Place(ally,new Vector3(0,BoundarySkyline.HorizonY-5,0));
                        yield return new WaitForFixedUpdate();
                    }
                    var transfer=match.Rings;
                    if (transfer.Cyan!=0 || transfer.Orange!=7 || match.LooseRingCount!=0 ||
                        (size==4 && Mathf.Abs(transfer.orange1-transfer.orange2)!=1))
                    { Fail("void distribution"); yield break; }
                    yield return new WaitForSecondsRealtime(.8f);
                }
                if (i == 19 && (match.Rings.leader != 1 || (size==4 && match.Rings.cyan2!=7)) ||
                    i == 20 && (match.Rings.leader!=0 || match.Rings.endsAt!=0) ||
                    i == 21 && (match.Rings.leader!=1 || match.Rings.endsAt-match.NetworkTime<9.5))
                { Fail("countdown "+i); yield break; }
                // Either of the first two sites in the reshuffled deck can be
                // under an idle fighter. Clear the prior sites before each opens.
                if (i >= RiftRound.SiteCount)
                {
                    for (int index=0; index<size; index++)
                    {
                        int assigned=(index%2==0 ? 1 : -1)*(1+index/2);
                        Place(Fighter(assigned),ColiseumAdmission.SpawnForSeat(index).position);
                    }
                }
            }
            stage="confirm victory";
            while (match.Rings.winner==0)
            {
                if (match.Rings.leader!=1 || match.NetworkTime>match.Rings.endsAt+1)
                { Fail("unresolved hold "+match.Rings.Cyan+"/"+match.Rings.Orange); yield break; }
                yield return null;
            }
            if (match.Rings.winner!=1 || match.NetworkTime<match.Rings.endsAt)
            { Fail("wrong victory"); yield break; }
            for (int i=0; i<humans; i++)
            {
                int seat = (i%2==0 ? 1 : -1)*(1+i/2);
                while (!File.Exists(peerCheckpoint+seat+".done")) yield return null;
            }
        }
        else
        {
            bool spill=false, recovery=false, transfer=false, lead=false, tie=false, restart=false, returned=false;
            stage="observing Rift Rings";
            while (GameManager.I.State!=GameManager.GameState.GameOver)
            {
                var s=match.Rings;
                spill |= match.LooseRingCount==7 && s.Cyan==0;
                recovery |= spill && s.Count(size==4 ? 2 : 1)==7 && s.Orange==0;
                if (rejoin && role=="2" && recovery && !returned)
                {
                    stage="reconnect to retained inventory";
                    GameManager.I.SendMessage("OnApplicationPause", true);
                    net.StopClient();
                    while (net.clientState!=ConnectionState.Disconnected || !File.Exists(peerCheckpoint+".left")) yield return null;
                    GameManager.I.SendMessage("OnApplicationPause", false);
                    do
                    {
                        yield return null;
                        match=BoundaryMatchController.Instance;
                    } while (!match || !match.Rings.active || !Fighter(2) || !Fighter(2).isOwner);
                    if (!match.TryGetTransitTime(out uint restored,out _) || restored!=epoch ||
                        match.Rings.Count(2)!=7 || match.LooseRingCount!=0)
                    { Fail("incorrect state on reconnect"); yield break; }
                    File.WriteAllText(peerCheckpoint+".rejoined","restored");
                    Debug.Log(Prefix+"REJOIN same round, seven retained rings and no duplicates");
                    returned=true;
                }
                transfer |= recovery && s.Orange==7 && s.Cyan==0;
                lead |= s.Cyan==10 && s.Orange==9 && s.leader==1;
                tie |= lead && s.Cyan==10 && s.Orange==10 && s.leader==0 && s.endsAt==0;
                if (!restart && tie && s.Cyan==11 && s.Orange==10 && s.leader==1 && s.endsAt-match.NetworkTime>8)
                {
                    restart=true;
                    if (Rendered) ScreenCapture.CaptureScreenshot(peerCheckpoint+role+"-rift.png");
                }
                yield return null;
            }
            if (!transfer || !restart || (rejoin && role=="2" && !returned) || GameManager.I.lastMatchResult !=
                (int.Parse(role)>0 ? GameManager.MatchResult.Win : GameManager.MatchResult.Loss))
            { Fail($"replication spill={spill} recovery={recovery} transfer={transfer} lead={lead} tie={tie} restart={restart}"); yield break; }
            if (Rendered)
            {
                var film=GameManager.I.transform.Find("Victory Cinematic");
                if (!film || film.GetComponentsInChildren<UnityEngine.UI.RawImage>().Length!=size/2)
                { Fail("Rift victory panels"); yield break; }
                while (film || SceneManager.GetActiveScene().name!="Menu") yield return null;
                if (VictoryCinematic.BlocksMatchInput) { Fail("blocked after victory"); yield break; }
            }
            File.WriteAllText(peerCheckpoint+role+".done","result");
        }
        Debug.Log(Prefix+"PASS "+role+" epoch="+epoch+" Rift Rings 11-10");
        finished=true;

        BoundaryPlayerState Fighter(int seat)
        {
            foreach (var player in BoundaryPlayerState.Fighters) if (player.Seat==seat) return player;
            return null;
        }

        void Place(BoundaryPlayerState player,Vector3 point)
        {
            var body=player.GetComponent<PlayerMovement>().rb;
            body.linearVelocity=Vector3.zero;
            body.position=player.transform.position=point;
            Physics.SyncTransforms();
        }
    }

    private void Fail(string reason)
    {
        if (finished) return;
        finished=true;
        Debug.LogError(Prefix+"FAIL "+reason);
        Application.Quit(1);
    }
}
#endif
