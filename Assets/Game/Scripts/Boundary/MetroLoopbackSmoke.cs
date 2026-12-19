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
    internal static bool UsesPreviousMetropolis { get; private set; }
    internal static readonly bool Rendered = Array.IndexOf(Environment.GetCommandLineArgs(),"-overthrow-rendered")>=0 &&
        Array.IndexOf(Environment.GetCommandLineArgs(),"-overthrow-smoke")>=0;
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
        udp.localValidationOnly=true;
        udp.address="127.0.0.1";
        udp.serverPort=port;
        udp.maxConnections=2;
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
        bool queue=overthrow && Environment.GetEnvironmentVariable("BOUNDARY_COLISEUM_EMULATOR")=="1";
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
                    if (!first.Respawning || first.CurrentHealth>0 || first.VoidRespawn || first.RespawnRemaining<3.8f)
                    { Fail("scorer missing four-second elimination penalty"); yield break; }
                }
            }
            while (!match.Stars.energized || match.Stars.cyanScore+match.Stars.orangeScore!=score) yield return null;
            if (Rendered)
            {
                stage="rendering ignition "+score;
                var presentation=FindFirstObjectByType<DysonObjectiveView>();
                var disk=presentation ? presentation.transform.Find("Dyson scoring ship") : null;
                var camera=(host ? first : second).GetComponentInChildren<Camera>();
                while (match.Stars.IgnitionAge(match.NetworkTime) < 1.8f) yield return null;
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

    private void Fail(string reason)
    {
        if (finished) return;
        finished=true;
        Debug.LogError(Prefix+"FAIL "+reason);
        Application.Quit(1);
    }
}
#endif
