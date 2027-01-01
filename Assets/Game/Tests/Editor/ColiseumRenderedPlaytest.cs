#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine.Rendering;
using UnityEngine.InputSystem;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;

public static partial class ColiseumPlayScenarios
{
    private static string EvidenceDir => System.Environment.GetEnvironmentVariable("BOUNDARY_PLAYTEST_OUTPUT") ??
        Path.Combine(System.IO.Path.GetTempPath(),"BoundaryRenderedPlaytest");
    private static void Look(Vector3 target)
    {
        var rig=rider.GetComponentInChildren<Cam>(true);
        var aim=(target-rig.GameplayCamera.transform.position).normalized;
        typeof(Cam).GetField("yaw",PrivateInstance).SetValue(rig,Mathf.Atan2(aim.x,aim.z)*Mathf.Rad2Deg);
        typeof(Cam).GetField("pitch",PrivateInstance).SetValue(rig,-Mathf.Asin(aim.y)*Mathf.Rad2Deg);
    }
    private static IEnumerator Photograph(string name)
    {
        Directory.CreateDirectory(EvidenceDir);
        var file=Path.Combine(EvidenceDir,name+".png");
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(file);
        yield return Until(()=>PngFinished(file),"Missing rendered frame "+name,6);
    }

    // A second camera shows the moving contact patch and the actual fighter from outside.
    private static IEnumerator ContactPhoto(string name,Vector3 eye,Vector3 center)
    {
        var rig=rider.GetComponentInChildren<Cam>(true);
        var camera=rig.GameplayCamera;
        var go=new GameObject("Contact review camera",typeof(Camera));
        var other=go.GetComponent<Camera>(); other.CopyFrom(camera);
        other.depth=camera.depth+10; other.cullingMask=~0;
        other.fieldOfView=63; other.nearClipPlane=.07f;
        go.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(center-eye));
        rig.SetLocalVisualVisibility(false);
        try {yield return Photograph(name);}
        finally {rig.SetLocalVisualVisibility(true); Object.Destroy(go);}
    }

    public static IEnumerator ArenaDashSpeedAndDurations()
    {
        yield return StartHost();
        var dash = rider.GetComponentInChildren<DashAbility>(true);
        Assert.IsNotNull(dash);
        rider.moveInput = Vector2.zero;
        rider.rb.linearVelocity = Vector3.zero;
        Assert.IsTrue(dash.StartDash(Vector3.up));
        float still = rider.rb.linearVelocity.y;
        Assert.AreEqual(54f,still,.001f);
        var duration = typeof(DashAbility).GetProperty("BurstDuration",BindingFlags.Instance|BindingFlags.NonPublic);
        var endTime = typeof(DashAbility).GetField("endTime",PrivateInstance);
        Assert.AreEqual(.15f,(float)endTime.GetValue(dash) - Time.time,.0001f);
        Assert.AreEqual(.525f,(float)duration.GetValue(dash),.0001f);
        Assert.AreEqual(28.35f,dash.TravelDistance,.001f);
        Assert.AreEqual(8.1f,still * ((float)endTime.GetValue(dash) - Time.time),.001f);
        Assert.AreEqual(3.90625f,dash.CooldownDuration);
        var ready = typeof(DashAbility).GetField("nextReadyTime", PrivateInstance);
        Assert.AreEqual(dash.CooldownDuration, (float)ready.GetValue(dash) - Time.time, .001f);
        Server(dash,"ResetColiseumDash");
        rider.moveInput = Vector2.up;
        rider.rb.linearVelocity = Vector3.zero;
        Assert.IsTrue(dash.StartDash(Vector3.up));
        Assert.AreEqual(54f,rider.rb.linearVelocity.y,.001f);
        Assert.AreEqual(.525f,(float)endTime.GetValue(dash) - Time.time,.0001f);
    }

    public static IEnumerator StationRampAndWallContacts()
    {
        yield return StartHost();
        var radial = new Vector3(.3f,.85f,.4f).normalized;
        var hull = ColiseumLandmarks.Station + radial * ColiseumLandmarks.StationRadius;
        var advance = typeof(BoundaryMatchController).GetMethod("MoveObjective", PrivateInstance);
        foreach (float side in new[] { -1f, 1f })
        {
            object[] shot = { hull + radial * (side * 3f), -side * radial * 20f,
                StarMatchState.BallRadius, .25f, true };
            advance.Invoke(BoundaryMatchController.Instance, shot);
            Assert.Greater(Vector3.Dot((Vector3)shot[1], radial) * side, 0f,
                "The star should rebound from both sides of the station hull.");
        }
        var line = ColiseumLandmarks.ReturnWalkPoint(1) - ColiseumLandmarks.ReturnWalkPoint(0);
        var mid = ColiseumLandmarks.ReturnWalkPoint(0) + line*.5f;
        Assert.IsTrue(Physics.Raycast(mid+Vector3.up,Vector3.down,out var top,1.4f,1<<3));
        Assert.IsTrue(Physics.Raycast(mid-Vector3.up*3,Vector3.up,out var bottom,1.35f,1<<3));
        Assert.That(top.point.y-bottom.point.y,Is.InRange(2f,2.5f));
        // Probe near each skin of the hanging facade so neighboring trim cannot intercept the ray.
        Vector3 lowLeft = new Vector3(2f, -32f, -171.54f);
        Vector3 highLeft = new Vector3(17f, 15f, -171.94f);
        Vector3 highRight = new Vector3(22.8f, 18f, -170.516f);
        Vector3 face = (lowLeft + highLeft + highRight) / 3f;
        Vector3 rearFace = face + new Vector3(2.2f, -2.7f, 7.4f);
        Assert.IsTrue(Physics.Raycast(face - Vector3.forward * .5f, Vector3.forward, out var front, 1f, 1<<3));
        Assert.IsTrue(Physics.Raycast(rearFace + Vector3.forward * .5f, Vector3.back, out var rear, 1f, 1<<3));
        Assert.Greater(rear.point.z-front.point.z,6f);
        Assert.Less(front.normal.z,-.6f);
        Assert.Greater(rear.normal.z,.6f);
    }

    public static IEnumerator FieldArtPreview()
    {
        yield return StartHost(liveCombat:true);
        yield return new WaitForSeconds(2.5f);
        Vector3 point = new Vector3(25,65,-54);
        var factory = typeof(CosmicFieldVisual).GetMethod("Create",BindingFlags.Static|BindingFlags.NonPublic);
        foreach (var ability in new[] {AbilityId.AttractThrow,AbilityId.AccretionJet})
        {
            var field = new CosmicFieldState { ability=ability, first=new CosmicAttachment{ point=point },
                second=new CosmicAttachment{point=point}, started=1, serial=1 };
            var fx = (CosmicFieldVisual)factory.Invoke(null,new object[]{rider.transform,field});
            try
            {
                if (ability==AbilityId.AttractThrow) Server(fx,"DrawGravityWell",field,4d);
                else Server(fx,"Draw",field,point,point,2.5d,null,null,0f);
                var blade = fx.transform.Find(ability==AbilityId.AttractThrow ? "Attract spiral blades" : "Jet crescents")
                    .GetComponentInChildren<MeshRenderer>();
                Assert.AreEqual("Boundary/Cel Field",blade.sharedMaterial.shader.name);
                Assert.NotNull(blade.sharedMaterial.mainTexture);
                Assert.That(blade.bounds.size.magnitude,Is.InRange(3f,50f));
                var eye = ability==AbilityId.AttractThrow ? new Vector3(12,5.2f,16) : new Vector3(14,8,19);
                var target = point + Vector3.up*(ability==AbilityId.AttractThrow ? .4f : 3f);
                yield return ContactPhoto(ability.ToString(),target+eye,target);
            }
            finally { Object.Destroy(fx.gameObject); }
        }
        var pair = new CosmicFieldState { ability=AbilityId.Magnetar, paired=true, started=1 };
        var magnet = (CosmicFieldVisual)factory.Invoke(null,new object[]{rider.transform,pair});
        try
        {
            var a = point - Vector3.right*15f;
            var b = point + Vector3.right*15f;
            Server(magnet,"Draw",pair,a,b,2.5d,null,null,0f);
            var loop = magnet.transform.Find("Magnetic field line").GetComponent<LineRenderer>();
            Assert.IsTrue(loop.enabled);
            Assert.Less(Vector3.Distance(magnet.transform.Find("South pole").position,b),.01f);
            Assert.IsTrue(magnet.transform.Find("South corona").GetComponent<LineRenderer>().enabled);
            Assert.Less(Vector3.Distance(loop.GetPosition(0),a),.01f);
            Assert.Less(Vector3.Distance(loop.GetPosition(32),b),.01f);
            Assert.Greater(Vector3.Distance(loop.GetPosition(16),point),4f);
            yield return ContactPhoto("Magnetar",point+new Vector3(6,8,31),point);
        }
        finally { Object.Destroy(magnet.gameObject); }

        var flare = rider.GetComponent<HollowAbility>();
        foreach (bool owner in new[] { true, false })
        {
            flare.BeginPresentation(Vector3.forward, false, HollowAbility.ChargeDuration, owner);
            yield return Until(() => GameObject.Find("Hollow Presentation/Purple Blast Aura"), "Missing beam", 3);
            var beam = GameObject.Find("Hollow Presentation/Purple Blast Aura").GetComponent<LineRenderer>();
            Assert.AreEqual(12f,beam.startWidth,.01f);
            Assert.AreEqual(12f,beam.endWidth,.01f);
            if (owner) Assert.Less(beam.startColor.a,beam.endColor.a);
            var gate = beam.transform.parent.Find("Hollow Portal Gate 0/Portal Energy Ring 3").GetComponent<LineRenderer>();
            Assert.AreEqual(6f,gate.GetPosition(0).magnitude,.01f);
            yield return Until(() => !beam, "Beam did not clear", 4);
        }
    }

    public static IEnumerator FloorUndersides()
    {
        yield return StartHost(liveCombat: true);
        var lens = new GameObject("Underfloor inspection").AddComponent<Camera>();
        var target = new RenderTexture(64, 64, 24);
        var sample = new Texture2D(1, 1);
        var previous = RenderTexture.active;
        try
        {
            lens.enabled = false;
            lens.targetTexture = target;
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = Color.black;
            lens.farClipPlane = 2.5f;
            lens.cullingMask = 1 << 3;
            foreach (float angle in new[] { 187f, 91f })
            {
                Vector3 face = ColiseumGeometry.Polar(angle, 100f, -3f);
                lens.transform.SetPositionAndRotation(face - Vector3.up * 2f,
                    Quaternion.LookRotation(Vector3.up, Vector3.forward));
                lens.Render();
                RenderTexture.active = target;
                sample.ReadPixels(new Rect(32, 32, 1, 1), 0, 0);
                sample.Apply();
                Color floor = sample.GetPixel(0, 0);
                Assert.Greater(floor.b, .08f, $"Missing underside at {angle} degrees: {floor}");
                Assert.Greater(floor.b, floor.r, $"Floor lost its blue underside at {angle} degrees");
            }
        }
        finally
        {
            RenderTexture.active = previous;
            lens.targetTexture = null;
            Object.Destroy(lens.gameObject);
            Object.Destroy(target);
            Object.Destroy(sample);
        }
    }

    public static IEnumerator ColiseumEscapeWarning()
    {
        using var viewport = new PhoneViewport(1950,900);
        yield return StartHost(liveCombat:true,rift:true);
        var match = BoundaryMatchController.Instance;
        var player = rider.GetComponent<BoundaryPlayerState>();
        var hud = Object.FindFirstObjectByType<BoundaryHUD>();
        var label = (UnityEngine.UI.Text)typeof(BoundaryHUD).GetField("horizonText",PrivateInstance).GetValue(hud);
        var gradient = (UnityEngine.UI.RawImage)typeof(BoundaryHUD).GetField("damageGradient",PrivateInstance).GetValue(hud);
        var safe = rider.TransitPhysicsFeet;
        var outside = new Vector3(match.RingRadius * 1.6f, 12, 0);
        var constraints = rider.rb.constraints;
        rider.rb.constraints = RigidbodyConstraints.FreezeAll;
        Place(rider, outside);
        Look(Vector3.zero);
        yield return Until(() => player.IsOutOfBounds && label.isActiveAndEnabled, "Missing perimeter warning", 1);
        Assert.AreEqual(4f, player.EscapeWindowSeconds);
        StringAssert.Contains("OUT OF BOUNDS", label.text);
        StringAssert.Contains("4s", label.text);
        Assert.IsFalse(label.raycastTarget || gradient.raycastTarget);
        Assert.Greater(gradient.color.a, .3f);
        yield return Photograph("perimeter-warning");
        yield return new WaitForSeconds(.7f);
        Place(rider, safe);
        yield return Until(() => !label.isActiveAndEnabled && player.EscapeProgress == 0, "Warning did not clear", 1);
        Assert.AreEqual(player.MaximumHealth, player.CurrentHealth);
        Place(rider, outside);
        yield return Until(() => player.IsOutOfBounds, "No fresh window", 1);
        double start = match.NetworkTime - player.EscapeProgress * 4;
        yield return new WaitForSeconds(1.1f);
        Place(rider, new Vector3(0,BoundarySkyline.HorizonY - 3,0));
        Look(new Vector3(25,0,80));
        yield return Until(() => label.text.Contains("IN THE VOID"), "Missing void warning", 1);
        Assert.Greater(player.EscapeProgress, .25f, "Switching hazards restarted the timer");
        yield return Photograph("void-warning");
        yield return Until(() => match.NetworkTime - start >= 3.65, "Clock stopped", 4);
        Assert.IsFalse(player.Respawning);
        Assert.Greater(player.CurrentHealth, 0);
        rider.rb.constraints = constraints;
        yield return Until(() => player.Respawning, "No death at expiry", 1);
        Assert.That(match.NetworkTime - start, Is.InRange(3.99, 4.15));
        Assert.IsTrue(player.VoidRespawn);
        yield return new WaitForEndOfFrame();
        Assert.IsFalse(label.isActiveAndEnabled);
        Assert.Greater(gradient.color.a, .5f);
        yield return Photograph("death-impact");
    }

    public static IEnumerator TimedRescuePods()
    {
        yield return StartHost(liveCombat:true);
        using var phone=new PhoneViewport(1792,828);
        yield return Until(()=>Screen.width==1792 && Screen.height==828,"Phone viewport",5);
        var spawned=BoundaryMatchController.Instance.Stars;
        Assert.IsTrue(spawned.bubble);
        Assert.Less(Vector3.Distance(spawned.ball,new Vector3(ColiseumLandmarks.Station.x,
            ColiseumLandmarks.StationFloor+2.35f,ColiseumLandmarks.Station.z)),.25f);
        Place(rider,spawned.ball+new Vector3(0,1,-5));
        Look(spawned.ball); yield return null; yield return null;
        yield return Photograph("star-bubble-and-hud");
        var controller=BoundaryMatchController.Instance;
        var fighter=rider.GetComponent<BoundaryPlayerState>();
        Assert.IsTrue(StarMatchState.InArena(spawned.ball));
        Place(rider,spawned.ball-Vector3.up*.6f);
        Assert.IsTrue((bool)Server(controller,"ServerStarAction",fighter,false,Vector3.forward,false));
        Assert.IsFalse(controller.Stars.bubble);
        Server(controller,"StartStarCharge",fighter);
        yield return Until(()=>controller.NetworkTime-controller.Stars.chargeStarted>=StarMatchState.ChargeSeconds,"Charge cap",3);
        yield return Photograph("charged-throw");
        var upward=new Vector3(.1f,.96f,-.2f).normalized;
        var expectedVelocity = StarMatchState.BowVelocity(upward,
            (float)(controller.NetworkTime - controller.Stars.chargeStarted), rider.rb.linearVelocity);
        Assert.IsTrue((bool)Server(controller,"ServerStarAction",fighter,true,upward,false));
        var velocity=(Vector3)typeof(BoundaryMatchController).GetField("ballVelocity",PrivateInstance).GetValue(controller);
        Assert.That(Vector3.Distance(velocity, expectedVelocity), Is.LessThan(.01f));
        // Let the released ball reach solid ground before beginning the separate death cases.
        Server(controller,"SpawnStars");
        var (_,enemy,_)=ArrangeFighters();
        var match=BoundaryMatchController.Instance;
        var owner=rider.GetComponent<BoundaryPlayerState>();
        var rival=enemy.GetComponent<BoundaryPlayerState>();
        rider.GetComponent<PlayerAbilities>().ConfigurePracticeDummySkin("turtle");
        enemy.GetComponent<PlayerAbilities>().ConfigurePracticeDummySkin("sun_ducker");
        yield return new WaitForSeconds(2.2f);
        foreach(var body in new[]{rider,enemy})
        foreach(bool fall in new[]{true,false})
        {
            var victim=body.GetComponent<BoundaryPlayerState>();
            var attacker=victim==owner ? rival : owner;
            var kit=body.GetComponent<PlayerAbilities>();
            if(!fall)
            {
                Assert.AreEqual(150f,victim.MaximumHealth);
                float beforeHit=victim.CurrentHealth;
                Assert.IsTrue(victim.ServerTryApplyCityHit(attacker,105f));
                Assert.AreEqual(beforeHit-105f,victim.CurrentHealth);
                Place(body,match.Stars.ball-Vector3.up*PlayerMovement.StandingCenterHeight);
                Assert.IsTrue((bool)Server(match,"ServerStarAction",victim,false,Vector3.forward,false));
                Assert.IsTrue(victim.ServerTryApplyCityHit(attacker,999));
            }
            else
            {
                Place(body,match.Stars.ball-Vector3.up*PlayerMovement.StandingCenterHeight);
                Assert.IsTrue((bool)Server(match,"ServerStarAction",victim,false,Vector3.forward,false),
                    "Expected a carrier before testing the void fumble");
                var takeoff=ColiseumMap.Spawn(true);
                Assert.IsTrue(Physics.Raycast(takeoff+Vector3.up*3,Vector3.down,out var deck,12,1<<3));
                Place(body,deck.point);
                yield return Until(()=>body.IsStableGrounded,"No valid ledge before fall",3);
                yield return new WaitForFixedUpdate();
                Vector3 anchor=body.TransitPhysicsFeet;
                body.rb.position=body.transform.position=new Vector3(anchor.x,-66f,anchor.z);
                yield return new WaitForSeconds(.2f);
                Assert.IsFalse(victim.Respawning,"Old void plane ended the recovery window");
                body.rb.position=body.transform.position=Vector3.up*(BoundarySkyline.HorizonY-1);
                body.rb.linearVelocity=Vector3.down;
            }
            yield return Until(()=>victim.Respawning,"Missing authoritative "+(fall ? "fall" : "elimination")+" penalty on "+body.name, fall ? 5 : 1);
            double deadline=match.NetworkTime+victim.RespawnRemaining;
            Assert.That(victim.RespawnRemaining,Is.EqualTo(fall ? 4f : 6f).Within(.065f));
            Assert.AreEqual(fall,victim.VoidRespawn);
            Assert.IsFalse(match.CarryingStar(victim));
            Assert.IsFalse((bool)Server(match,"ServerStarAction",victim,false,Vector3.forward,false));
            Assert.IsFalse((bool)Server(match,"ServerStarAction",victim,true,Vector3.up,false));
            Vector3 atDeath=body.rb.position;
            Server(kit,"ServerActivateAbility",AbilityId.Dash,body.transform.position,Vector3.forward);
            victim.ServerPushOwner(Vector3.forward*25);
            Assert.AreEqual(RigidbodyConstraints.FreezeAll,body.rb.constraints);
            Assert.AreEqual(0,victim.CurrentHealth);
            Assert.IsTrue(kit.CityCastLocked);
            Assert.IsFalse(body.GetComponent<Collider>().enabled);
            yield return new WaitForEndOfFrame();
            var visible=body.GetComponentsInChildren<Renderer>().Where(r=>r.enabled && !r.forceRenderingOff).ToArray();
            Assert.IsEmpty(visible,"Visible during penalty: "+string.Join(", ",visible.Select(r=>r.name)));
            yield return Until(()=>victim.RespawnRemaining<.58f,"No pod final approach",7);
            Assert.Less((body.rb.position-atDeath).sqrMagnitude,.001f,"Dead fighter moved under input or knockback");
            var pod=GameObject.Find("Alien rematerializer");
            Assert.NotNull(pod);
            Assert.IsFalse(pod.GetComponentsInChildren<Collider>(true).Any(c=>c.enabled));
            var rebuild=pod.GetComponentsInChildren<AudioSource>().SingleOrDefault(s=>s.clip && s.clip.name=="Reassembly");
            if(AudioListener.volume>0)
            {
                Assert.IsTrue(rebuild && rebuild.isPlaying,"Missing reconstruction during the scan");
                Assert.IsFalse(rebuild.loop || rebuild.ignoreListenerVolume);
                Assert.AreEqual(1f,rebuild.spatialBlend);
                Assert.That(rebuild.clip.length,Is.EqualTo(1.25f).Within(.02f));
                Assert.That(rebuild.clip.length-rebuild.time,Is.EqualTo(victim.RespawnRemaining).Within(.2f));
            }
            else Assert.IsFalse(rebuild && rebuild.isPlaying);
            if(body==rider) yield return Photograph(fall ? "void-respawn" : "eliminated-respawn");
            yield return Until(()=>!victim.Respawning,"Fighter stayed locked",1);
            yield return new WaitForEndOfFrame();
            Assert.IsFalse(rebuild && rebuild.isPlaying,"Scan continued past release");
            Assert.That(match.NetworkTime-deadline,Is.InRange(-.025,.10));
            Assert.That(victim.CurrentHealth,Is.EqualTo(victim.MaximumHealth));
            AssertFlagshipRespawn(match, body.rb);
            Assert.IsTrue(body.GetComponent<Collider>().enabled);
            float releaseOffset=(float)(match.NetworkTime-deadline);
            Assert.IsFalse(victim.ServerTryApplyCityHit(attacker,5),"Missing deployment protection");
            if(body==rider && !fall) yield return Photograph("pod-release");
            Debug.Log($"[Rescue pod] {(body==rider ? "owner" : "CPU")} {(fall ? "void 4.00" : "elimination 6.00")} seconds, release error {releaseOffset:F3}s");
            yield return new WaitForSeconds(1);
            Assert.IsTrue(victim.ServerTryApplyCityHit(attacker,1),"Protection did not expire");
        }
    }

    public static IEnumerator RenderedTransitAndTargets()
    {
        yield return StartHost(liveCombat:true);
        var bus=ColiseumHoverBus.Active;
        var car=bus.Car(0);
        Place(rider,car.TransformPoint(Vector3.up*(ColiseumHoverBus.RoofHeight+2)));
        yield return Until(()=>rider.IsStableGrounded && Mathf.Abs(bus.PhysicsLocalPoint(0,rider.TransitPhysicsFeet).y-ColiseumHoverBus.RoofHeight)<.16f,"Did not land on coach roof",4);
        var anchor=bus.PhysicsLocalPoint(0,rider.TransitPhysicsFeet);
        yield return new WaitForSeconds(3);
        Assert.Less(Vector3.Distance(bus.PhysicsLocalPoint(0,rider.TransitPhysicsFeet),anchor),.6f);
        yield return ContactPhoto("coach-roof",car.TransformPoint(new Vector3(-11,9,-10)),rider.transform.position);
        var rail=ColiseumGeometry.Polar(78.75f,ColiseumHoverBus.Radius+1.22f,ColiseumHoverBus.DeckY-1.18f);
        Place(rider,rail+Vector3.up*2.2f);
        yield return new WaitForSeconds(1.1f);
        Assert.IsTrue(rider.IsStableGrounded,"Track failed to support fighter");
        Assert.Less(Mathf.Abs(rider.TransitPhysicsFeet.y-rail.y),.32f);
        yield return ContactPhoto("orbital-track",rail+new Vector3(7,5,-7),rider.transform.position);
        var match = BoundaryMatchController.Instance;
        var eye = rider.GetComponentInChildren<Cam>(true).GameplayCamera;
        var state = match.Stars;
        Assert.IsTrue(state.active);

        // Author a repeatable camera frame above the track. Random match spawn
        // points can be on opposite sides of unrelated station walls.
        var eyePosition = eye.transform.position;
        Vector3 forward = default;
        for (int bearing = 0; bearing < 360; bearing += 15)
        {
            var heading = (Quaternion.Euler(0, bearing, 0) * Vector3.forward + Vector3.up * .42f).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, heading).normalized;
            Vector3 ball = eyePosition + heading * 22f - side * 3.5f;
            Vector3 ship = eyePosition + heading * 28f + side * 6f;
            if (!StarMatchState.InArena(ball) || !StarMatchState.InArena(ship) ||
                Physics.CheckSphere(ball, StarMatchState.BallRadius, Ground, QueryTriggerInteraction.Ignore) ||
                Physics.CheckSphere(ship, 4.84f, Ground, QueryTriggerInteraction.Ignore) ||
                Physics.Linecast(eyePosition, ball, Ground, QueryTriggerInteraction.Ignore) ||
                Physics.Linecast(eyePosition, ship, Ground, QueryTriggerInteraction.Ignore)) continue;
            state.ball = ball;
            state.ship = ship;
            forward = heading;
            break;
        }
        Assert.AreNotEqual(Vector3.zero, forward, "No clear objective frame above the track");
        state.bubble = true;
        state.carrier = 0;
        typeof(BoundaryMatchController).GetField("round", PrivateInstance).SetValue(match, state);
        Server(match, "PublishStars");

        var occluder = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            occluder.name = "Objective visibility test panel";
            occluder.layer = 3;
            occluder.transform.SetPositionAndRotation(eyePosition + forward * 5f, Quaternion.LookRotation(forward));
            occluder.transform.localScale = new Vector3(4f, 3f, .25f);
            foreach (bool blocked in new[] { false, true })
            {
                occluder.SetActive(blocked);
                Physics.SyncTransforms();
                for (int frame = 0; frame < 4; frame++)
                {
                    Look(eye.transform.position + forward * 40f);
                    yield return new WaitForEndOfFrame();
                }
                Assert.AreEqual(blocked, Physics.Linecast(eye.transform.position, state.ball, Ground));
                Assert.AreEqual(blocked, Physics.Linecast(eye.transform.position, state.ship, Ground));
                foreach (var target in new[] { state.ball, state.ship })
                {
                    Vector3 screen = eye.WorldToViewportPoint(target);
                    Assert.IsTrue(screen.z > 0 && screen.x > .03f && screen.x < .97f &&
                        screen.y > .02f && screen.y < .98f, $"Objective projects to {screen}");
                }
                yield return Photograph(blocked ? "objectives-through-walls" : "objectives-open");
            }
        }
        finally
        {
            occluder.SetActive(false);
            Object.Destroy(occluder);
        }

        var hud = Object.FindFirstObjectByType<BoundaryHUD>();
        var starIndicator = hud.transform.Find("Safe Area/Star distance/Edge direction");
        var dysonIndicator = hud.transform.Find("Safe Area/Dyson distance/Edge direction");
        Assert.NotNull(starIndicator);
        Assert.NotNull(dysonIndicator);
        for (int frame = 0; frame < 4; frame++)
        {
            state = BoundaryMatchController.Instance.Stars;
            Vector3 currentEye = eye.transform.position;
            Vector3 towardObjectives = (state.ball-currentEye).normalized + (state.ship-currentEye).normalized;
            Look(currentEye+towardObjectives*40f);
            yield return new WaitForEndOfFrame();
        }
        Assert.IsFalse(starIndicator.gameObject.activeSelf);
        Assert.IsFalse(dysonIndicator.gameObject.activeSelf);
        Vector3 midpoint = (state.ball + state.ship) * .5f;
        Vector3 away = Vector3.ProjectOnPlane(eye.transform.position - midpoint, Vector3.up).normalized;
        for (int frame = 0; frame < 8; frame++)
        {
            Look(eye.transform.position + away * 40f);
            yield return new WaitForEndOfFrame();
        }
        Assert.Less(eye.WorldToViewportPoint(state.ball).z, 0f, "Star Ball must be behind the owner camera");
        Assert.Less(eye.WorldToViewportPoint(state.ship).z, 0f, "Dyson Sphere must be behind the owner camera");
        Assert.IsTrue(starIndicator.gameObject.activeInHierarchy);
        Assert.IsTrue(dysonIndicator.gameObject.activeInHierarchy);
        yield return Photograph("objective-edge-indicators");
    }

    public static IEnumerator ModularTerrainProfile()
    {
        yield return StartHost(liveCombat:true);
        using var viewport = new PhoneViewport(1920,1080);
        yield return Until(()=>Screen.width==1920 && Screen.height==1080,"1920x1080 viewport",6);
        var match = BoundaryMatchController.Instance;
        var tiles = Object.FindObjectsByType<ModularCityTile>(FindObjectsSortMode.None);
        var rays = new List<RaycastHit>(3);
        var sorted = tiles.OrderBy(tile=>(tile.transform.position-rider.transform.position).sqrMagnitude);
        foreach (var tile in sorted)
        {
            var col = tile.GetComponent<BoxCollider>();
            if (!col || !col.enabled || !col.Raycast(new Ray(col.bounds.center+Vector3.up*(col.bounds.extents.y+1),Vector3.down),
                out var hit,col.bounds.size.y+2)) continue;
            if (!Physics.Raycast(hit.point+Vector3.up*.04f, Vector3.down,out var exposed,.08f,1<<3) || exposed.collider!=col) continue;
            rays.Add(hit);
            if (rays.Count==3) break;
        }
        Assert.AreEqual(3,rays.Count);
        Look(rays[0].point);
        yield return null;
        using var batches = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render,"Batches Count");
        using var gc = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory,"GC Allocated In Frame");
        yield return SampleBearings(batches, "whole", "editor-whole-frame-batches.txt");
        long peakArenaBatches = -1;
        yield return MeasureStaticArenaBatches(batches, match.gameObject.scene, peak => peakArenaBatches = peak);
        Look(rays[0].point);
        yield return null;
        const int samples=60;
        int broken=0;
        var panels = (PurrNet.SyncDictionary<int, CityPanelState>)typeof(BoundaryMatchController)
            .GetField("CityPanels", PrivateInstance).GetValue(match);
        int alreadyBroken = panels.Count(pair => pair.Value.broken);
        var frameTimes = new float[samples];
        for (int pass=0; pass<2; pass++)
        {
            bool destruction=pass==1;
            int batchSamples=0, gcSamples=0;
            long draws=0, maxGc=0, peakFractureCallGc=0;
            double start=Time.realtimeSinceStartupAsDouble;
            double lastFrame = start;
            int overBudget = 0;
            double peakStrikeMs = 0;
            float peakImpactFrameMs = 0;
            for (int frame=0; frame<samples; frame++)
            {
                if (destruction && frame%20==0)
                {
                    double strikeStart = Time.realtimeSinceStartupAsDouble;
                    long before = System.GC.GetAllocatedBytesForCurrentThread();
                    broken+=match.ServerFracture(CityImpactKind.Slam,rays[frame/20].point,Vector3.down,120,null,0);
                    long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;
                    peakStrikeMs = System.Math.Max(peakStrikeMs, (Time.realtimeSinceStartupAsDouble - strikeStart) * 1000);
                    peakFractureCallGc = System.Math.Max(peakFractureCallGc, allocated);
                }
                yield return null;
                double now = Time.realtimeSinceStartupAsDouble;
                float frameMs = (float)((now - lastFrame) * 1000);
                if (destruction && frame%20==0) peakImpactFrameMs = Mathf.Max(peakImpactFrameMs, frameMs);
                frameTimes[frame] = frameMs;
                if (frameMs > 16.6f) overBudget++;
                lastFrame = now;
                if (batches.Valid && batches.Count>0) { draws+=batches.LastValue; batchSamples++; }
                if (gc.Valid && gc.Count>0) { maxGc=System.Math.Max(maxGc,gc.LastValue); gcSamples++; }
            }
            double elapsed = lastFrame - start;
            System.Array.Sort(frameTimes);
            float p95 = frameTimes[Mathf.CeilToInt(samples * .95f) - 1];
            var console = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.LogEntries");
            var counts = new object[] {0,0,0};
            var readCounts = console?.GetMethod("GetCountsByType", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            readCounts?.Invoke(null,counts);
            int errors = readCounts==null ? -1 : (int)counts[0];
            Directory.CreateDirectory(EvidenceDir);
            File.WriteAllText(Path.Combine(EvidenceDir,destruction ? "editor-destruction-metrics.txt" : "editor-intact-metrics.txt"),
                System.FormattableString.Invariant($"width={Screen.width} height={Screen.height} samples={samples} broken={broken} editor_console_errors={errors} fps={samples/elapsed:F2} mean_frame_ms={elapsed*1000/samples:F2} p95_frame_ms={p95:F2} max_frame_ms={frameTimes[samples-1]:F2} peak_strike_ms={peakStrikeMs:F3} peak_impact_frame_ms={peakImpactFrameMs:F2} frames_over_16_6ms={overBudget} editor_mean_batches={(batchSamples==0 ? -1 : (double)draws/batchSamples):F1} editor_peak_gc_bytes={(gcSamples==0 ? -1 : maxGc)} main_thread_peak_fracture_call_gc_bytes={peakFractureCallGc}"));
        }
        // A Slam also fractures adjacent exposed panels. Verify every target and
        // reconcile the returned count with the authoritative changes.
        foreach (var hit in rays) Assert.IsFalse(hit.collider.enabled, "A targeted tile survived its Slam");
        Assert.That(broken, Is.InRange(rays.Count, rays.Count * CityFractureRules.Budget(CityImpactKind.Slam)));
        Assert.AreEqual(panels.Count(pair => pair.Value.broken) - alreadyBroken, broken);
        Assert.That(peakArenaBatches, Is.InRange(1L, 150L), "Arena batch budget across eight bearings");
    }

    private static IEnumerator MeasureStaticArenaBatches(Unity.Profiling.ProfilerRecorder batches,
        UnityEngine.SceneManagement.Scene scene, System.Action<long> recordPeak)
    {
        var city = Object.FindFirstObjectByType<ColiseumMap>();
        var geometry = city.transform.Find("Coliseum geometry");
        var ship = geometry.Find("Dyson scoring ship");
        var star = geometry.Find("Star Ball");
        var hiddenRenderers = new List<Renderer>();
        var hiddenCanvases = new List<Canvas>();
        var hud = Object.FindFirstObjectByType<BoundaryHUD>();
        bool restoreHud = hud && hud.enabled;
        try
        {
            if (restoreHud) hud.enabled = false;
            foreach (var renderer in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!renderer.enabled || renderer.gameObject.scene != scene) continue;
                var node = renderer.transform;
                bool staticArena = renderer is MeshRenderer && node.IsChildOf(geometry) &&
                    (!ship || !node.IsChildOf(ship)) && (!star || !node.IsChildOf(star)) &&
                    !node.GetComponentInParent<Rigidbody>();
                if (staticArena) continue;
                renderer.enabled = false;
                hiddenRenderers.Add(renderer);
            }
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!canvas.enabled || canvas.gameObject.scene != scene) continue;
                canvas.enabled = false;
                hiddenCanvases.Add(canvas);
            }

            yield return SampleBearings(batches, "arena", "editor-arena-only-batches.txt", recordPeak);
        }
        finally
        {
            foreach (var renderer in hiddenRenderers) if (renderer) renderer.enabled = true;
            foreach (var canvas in hiddenCanvases) if (canvas) canvas.enabled = true;
            if (restoreHud && hud) hud.enabled = true;
        }
        yield return null;
    }

    private static IEnumerator SampleBearings(Unity.Profiling.ProfilerRecorder batches, string scope, string filename, System.Action<long> recordPeak = null)
    {
        Directory.CreateDirectory(EvidenceDir);
        var sample = new List<string>();
        long maximum = -1;
        for (int bearing = 0; bearing < 360; bearing += 45)
        {
            var eye = rider.GetComponentInChildren<Cam>(true).GameplayCamera;
            Vector3 heading = Quaternion.Euler(0f, bearing, 0f) * Vector3.forward;
            for (int settle = 0; settle < 4; settle++)
            {
                Look(eye.transform.position + heading * 40f);
                yield return null;
            }
            long peak = -1;
            int count = 0;
            for (int i = 0; i < 12; i++)
            {
                yield return null;
                if (!batches.Valid || batches.Count == 0) continue;
                peak = System.Math.Max(peak, batches.LastValue);
                count++;
            }
            if (scope == "arena" && bearing == 0)
            {
                var planes = GeometryUtility.CalculateFrustumPlanes(eye);
                var groups = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                    .Where(r => r.enabled && !r.forceRenderingOff && GeometryUtility.TestPlanesAABB(planes,r.bounds))
                    .GroupBy(r => (r.sharedMaterial ? r.sharedMaterial.name : "none",r.gameObject.name,r.isPartOfStaticBatch,r.HasPropertyBlock()));
                File.WriteAllLines(Path.Combine(EvidenceDir,"arena-renderer-groups.txt"),
                    groups.OrderByDescending(g => g.Count()).Select(g => $"{g.Key} renderers={g.Count()}"));
            }
            Assert.AreEqual(12, count, "Missing render counter samples at bearing " + bearing);
            maximum = System.Math.Max(maximum, peak);
            sample.Add($"bearing={bearing} samples={count} peak_{scope}_frame_batches={peak}");
        }
        sample.Add($"overall_peak_{scope}_frame_batches={maximum}");
        Directory.CreateDirectory(EvidenceDir);
        File.WriteAllLines(Path.Combine(EvidenceDir, filename), sample);
        recordPeak?.Invoke(maximum);
    }

    private static void SetAllocationMeter(System.Type type, bool enabled)
    {
        if (enabled)
        {
            type.GetField("EditorPeakAllocationBytes", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, 0L);
            type.GetField("EditorAllocationSamples", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, 0);
        }
        type.GetField("MeasureEditorAllocations", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, enabled);
    }

    public static IEnumerator PoolingAndLightingProfile()
    {
        yield return StartHost(liveCombat: true, tactical: new[] { AbilityId.BlackThrow });
        var match = BoundaryMatchController.Instance;
        var city = CityFractureWorld.InScene(match.gameObject.scene);
        var tiles = city.GetComponentsInChildren<ModularCityTile>();
        int gi = 0, baked = 0;
        int lightmapCount = LightmapSettings.lightmaps?.Length ?? 0;
        foreach (var tile in tiles)
        {
            if ((UnityEditor.GameObjectUtility.GetStaticEditorFlags(tile.gameObject) &
                UnityEditor.StaticEditorFlags.ContributeGI) != 0) gi++;
            if (tile.TryGetComponent<Renderer>(out var renderer) &&
                renderer.lightmapIndex >= 0 && renderer.lightmapIndex < lightmapCount) baked++;
        }

        Assert.Greater(lightmapCount, 0, "City lightmaps must be loaded");
        Assert.AreEqual(tiles.Length, gi);
        Assert.AreEqual(tiles.Length, baked, "Every modular tile needs a valid baked atlas");
        var pool = city.transform.Find("Stasis debris pool");
        var debris = pool.GetComponentsInChildren<MeshRenderer>(true);
        var shardRenderers = city.GetComponentsInChildren<MeshRenderer>(true)
            .Where(renderer => renderer.name == "City shard burst").ToArray();
        Assert.IsNotEmpty(debris);
        Assert.IsNotEmpty(shardRenderers);
        foreach (var renderer in debris.Concat(shardRenderers))
            Assert.AreEqual(ShadowCastingMode.Off, renderer.shadowCastingMode);
        foreach (var renderer in shardRenderers)
            Assert.IsEmpty(renderer.GetComponentsInChildren<Collider>(true));

        var chunks = (PurrNet.SyncDictionary<int, CityChunkState>)typeof(BoundaryMatchController)
            .GetField("CityChunks", PrivateInstance).GetValue(match);
        var kit = rider.GetComponent<PlayerAbilities>();
        var eye = rider.GetComponentInChildren<Cam>(true).GameplayCamera;
        var debrisType = typeof(CityFractureWorld);
        var projectileType = typeof(NetworkProjectilePhysics);
        long vfxPeak = 0;
        long projectileCastBytes = 0;
        float returnSeconds = 0f;
        SetAllocationMeter(debrisType, true);
        SetAllocationMeter(projectileType, true);
        try
        {
            int broken = 0;
            double fractureTime = match.NetworkTime;
            foreach (var tile in tiles.OrderBy(tile => (tile.transform.position - rider.transform.position).sqrMagnitude))
            {
                var box = tile.GetComponent<BoxCollider>();
                if (!box || !box.enabled || !Physics.Raycast(box.bounds.center + Vector3.up * (box.bounds.extents.y + .1f),
                    Vector3.down, out var hit, .3f, 1 << 3, QueryTriggerInteraction.Ignore) || hit.collider != box)
                    continue;
                broken += match.ServerFracture(CityImpactKind.Slam, hit.point, Vector3.down, 120, null, 0);
                // The split seed varies. Two hits can leave all fragments in
                // persistent slots, or a single hit can break several tiles.
                if (broken >= 2 && chunks.Any(pair => pair.Key >= 8 && pair.Value.motion == CityChunkMotion.Stasis))
                    break;
            }
            Assert.GreaterOrEqual(broken, 2);
            Assert.IsTrue(shardRenderers.Any(renderer => renderer.enabled), "Fracture did not activate a pooled GPU shard burst");
            Assert.IsTrue(chunks.Any(pair => pair.Key >= 8 && pair.Value.motion == CityChunkMotion.Stasis),
                "No expiring debris slot was allocated");
            int mediumSlot = chunks.First(pair => pair.Key >= 8 && pair.Value.motion == CityChunkMotion.Stasis).Key;
            var medium = pool.GetChild(mediumSlot);
            Assert.IsTrue(medium.gameObject.activeSelf);
            // Isolate expiry from the separate below-horizon cleanup. A random
            // launch from the skybridge can miss every lower terrace.
            var timed=chunks[mediumSlot];
            Assert.IsTrue(Physics.Raycast(new Vector3(0,15,193),Vector3.down,out var deck,5,1<<3));
            timed.origin=deck.point+Vector3.up*4;
            timed.velocity=Vector3.down;
            timed.rotation=Quaternion.identity;
            chunks[mediumSlot]=timed;
            AbilityImpactVfx.PlayImpact(AbilityId.Slice, eye.transform.position + eye.transform.forward * 4f);
            var impactPool = GameObject.Find("Ability Impact VFX Pool").transform;
            int impactPoolSize = impactPool.childCount;
            var firstBurst = impactPool.GetChild(0);
            for (int i = 0; i < 60; i++)
            {
                long before = System.GC.GetAllocatedBytesForCurrentThread();
                AbilityImpactVfx.PlayImpact(AbilityId.Slice, eye.transform.position + eye.transform.forward * 4f);
                vfxPeak = System.Math.Max(vfxPeak, System.GC.GetAllocatedBytesForCurrentThread() - before);
                yield return null;
            }
            Assert.AreEqual(impactPoolSize, impactPool.childCount);
            Assert.AreSame(firstBurst, impactPool.GetChild(0));
            yield return Until(() => !chunks.ContainsKey(mediumSlot), "Medium chunk did not return to the pool", 23f);
            returnSeconds = (float)(match.NetworkTime - fractureTime);
            Assert.IsFalse(medium.gameObject.activeSelf);
            Assert.AreSame(medium, pool.GetChild(mediumSlot));
            Assert.IsTrue(shardRenderers.All(renderer => !renderer.enabled), "GPU shard renderers did not return to their inactive pool");
            Assert.That(returnSeconds, Is.InRange(19.5f, 21f));
            var cast = (System.Action<AbilityId, Vector3, Vector3>)kit.GetType()
                .GetMethod("ServerActivateAbility", PrivateInstance)
                .CreateDelegate(typeof(System.Action<AbilityId, Vector3, Vector3>), kit);
            Vector3 launch = rider.transform.position;
            long beforeCast = System.GC.GetAllocatedBytesForCurrentThread();
            cast(AbilityId.BlackThrow, launch, Vector3.up);
            projectileCastBytes = System.GC.GetAllocatedBytesForCurrentThread() - beforeCast;
            yield return new WaitForSeconds(.5f);
        }
        finally
        {
            SetAllocationMeter(debrisType, false);
            SetAllocationMeter(projectileType, false);
        }

        object Meter(System.Type type, string field) =>
            type.GetField(field, BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        Directory.CreateDirectory(EvidenceDir);
        File.WriteAllText(Path.Combine(EvidenceDir, "pooling-lighting-metrics.txt"),
            System.FormattableString.Invariant($"medium_return_seconds={returnSeconds:F3} gpu_shard_slots={shardRenderers.Length} debris_slots={pool.childCount} shadow_casters=0 shards_with_colliders=0 tiles={tiles.Length} contribute_gi={gi} baked_tiles={baked} scene_lightmaps={lightmapCount} debris_tick_samples={Meter(debrisType, "EditorAllocationSamples")} debris_peak_measured_frame_gc_bytes={Meter(debrisType, "EditorPeakAllocationBytes")} projectile_tick_samples={Meter(projectileType, "EditorAllocationSamples")} projectile_peak_measured_frame_gc_bytes={Meter(projectileType, "EditorPeakAllocationBytes")} projectile_cast_gc_bytes={projectileCastBytes} ability_vfx_samples=60 ability_vfx_peak_gc_bytes={vfxPeak}"));
        Assert.Greater((int)Meter(projectileType, "EditorAllocationSamples"), 0, "No live server projectile tick was measured");
        Assert.Greater((int)Meter(debrisType, "EditorAllocationSamples"), 0, "No debris tick was measured");
    }

    public static IEnumerator FlareOnlyBreaksOwnDeckWhenAimingDown()
    {
        yield return StartHost(liveCombat:true, tactical:new[]{AbilityId.Hollow,AbilityId.AttractThrow,AbilityId.Echo});
        var match = BoundaryMatchController.Instance;
        var caster = rider.GetComponent<BoundaryPlayerState>();
        var kit = rider.GetComponent<PlayerAbilities>();
        Assert.IsTrue(Physics.Raycast(new Vector3(0,15,193), Vector3.down, out var floor, 5, 1<<3));
        Place(rider, floor.point);
        yield return new WaitForSeconds(.25f);
        Assert.IsTrue(rider.IsGrounded);
        foreach (var aim in new[] { Vector3.right, (Vector3.right + Vector3.up * .1f).normalized, Vector3.down })
        {
            Vector3 origin = HollowAbility.GetBlastOrigin(rider.transform.position, aim);
            Server(kit, "CarveStarFlare", origin, aim, caster);
            Assert.AreEqual(aim.y >= 0, floor.collider.enabled, "Supporting panel after flare aimed " + aim);
        }
    }

    public static IEnumerator RenderedSlabLanding()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.Hollow,AbilityId.AttractThrow,AbilityId.Echo});
        var city=Object.FindFirstObjectByType<CityFractureWorld>();
        var match=BoundaryMatchController.Instance;
        var eye=rider.GetComponentInChildren<Cam>(true).GameplayCamera;
        var kit=rider.GetComponent<PlayerAbilities>();
        RaycastHit floor=default, wall=default;
        using var viewport = new PhoneViewport(1920,1080);
        yield return Until(()=>Screen.width==1920 && Screen.height==1080,"1920x1080 viewport",6);
        // Pick a real building with a clear firing lane over an actual promenade.
        bool FindLane()
        {
            bool lane=false;
            for(int i=0;i<192 && !lane;i++)
            {
                var top=ColiseumGeometry.Polar(i*360f/192f,193,15);
                if(!Physics.Raycast(top,Vector3.down,out floor,5,1<<3) || floor.normal.y<.95f) continue;
                for(int yaw=0;yaw<32;yaw++)
                {
                    Vector3 aim=Quaternion.Euler(0,yaw*11.25f,0)*Vector3.forward;
                    if(!Physics.Raycast(floor.point+Vector3.up*2f,aim,out wall,43,1<<3) || wall.distance<17 || Mathf.Abs(wall.normal.y)>.3f ||
                        new Vector2(wall.point.x,wall.point.z).magnitude>208 ||
                        !Physics.Raycast(wall.point-wall.normal*.01f+wall.normal*2+Vector3.up,Vector3.down,out var shelf,9,1<<3) ||
                        shelf.normal.y<.8f || wall.collider==floor.collider || !wall.collider.TryGetComponent<Renderer>(out var render) || !render.enabled || !wall.collider.TryGetComponent<ModularCityTile>(out var module)) continue;
                    Vector3 size = Vector3.Scale(module.transform.lossyScale, ((BoxCollider)wall.collider).size);
                    if (!System.Array.Exists(module.spans, span => CityFractureRules.SupportsFighter(Vector3.Scale(size, span)))) continue;
                    lane=true; break;
                }
            }
            return lane;
        }
        Assert.IsTrue(FindLane());
        Place(rider,floor.point); yield return new WaitForSeconds(.25f);
        // Aim level from the actual eye. The lane probe starts at 2 m,
        // slightly below the eye, and a downward cast opts into floor damage.
        var target=wall.point;
        target.y=eye.transform.position.y+.55f;
        Look(target); yield return null;
        yield return Photograph("distant-wall-before");
        Server(kit,"UseSlot",0);
        yield return Until(()=>!wall.collider.enabled,"Real Star Flare did not hit distant wall",4);
        Assert.IsTrue(floor.collider.enabled,$"Firing destroyed {floor.collider.name} at {floor.point} under {rider.TransitPhysicsFeet}, " +
            $"aim={typeof(PlayerAbilities).GetField("serverHollowDirection",PrivateInstance).GetValue(kit)}, " +
            $"body={typeof(PlayerAbilities).GetField("flareFooting",PrivateInstance).GetValue(kit)}");
        yield return Until(()=>rider.IsGrounded && Mathf.Abs(rider.TransitPhysicsFeet.y-floor.point.y)<.4f,
            "Recoil displaced the rider from the supporting floor",.35f);
        yield return Photograph("distant-wall-hit");
        Assert.IsTrue(city.transform.Find("Stasis debris pool").GetComponentsInChildren<MeshRenderer>()
            .Any(renderer=>renderer.enabled),"Star Flare should eject visible debris");
        // Use a separate Slice impact after reset.
        var activeFlare = typeof(PlayerAbilities).GetField("serverHollowRoutine", PrivateInstance);
        yield return Until(() => activeFlare.GetValue(kit) == null, "The previous beam never stopped", HollowAbility.BlastDuration + 2f);
        // Start a fresh fracture round so the first eight persistent slots are available.
        Server(match, "ServerResetFractures");
        Server(city, "ResetChunks"); // An already-empty sync dictionary emits no Clear operation.
        yield return null;
        Assert.IsTrue(wall.collider.enabled, "Wall did not return after round reset");
        Place(rider,floor.point);
        yield return new WaitForSeconds(.25f);
        Look(wall.point);
        yield return null;
        // Use the verified open lane. A perpendicular ray can hit a different
        // cladding panel first and leave only temporary pieces in the pool.
        var approach = (wall.point - (floor.point + Vector3.up * 2f)).normalized;
        var owners=(Dictionary<Collider,int>)typeof(CityFractureWorld).GetField("panelByCollider",PrivateInstance).GetValue(city);
        var panels=(IList)typeof(CityFractureWorld).GetField("panels",PrivateInstance).GetValue(city);
        Assert.Greater(match.ServerFracture(CityImpactKind.Slice, wall.point - approach, approach, 120, null, 4), 0);
        Assert.IsFalse(wall.collider.enabled, "Slice did not fracture the selected modular wall");
        var movingPool=city.transform.Find("Stasis debris pool");
        var settledChunks = (PurrNet.SyncDictionary<int, CityChunkState>)typeof(BoundaryMatchController)
            .GetField("CityChunks", PrivateInstance).GetValue(match);
        MeshCollider airborne=null;
        CosmicAttachment captured=default;
        Vector3 anchoredAt=default;
        yield return Until(()=>
        {
            Vector3 origin=rider.transform.position+Vector3.up*PlayerMovement.ScaleDistance(1.1f);
            foreach(var candidate in movingPool.GetComponentsInChildren<MeshCollider>())
            {
                if(candidate.isTrigger || !candidate.enabled) continue;
                int slot=candidate.transform.GetSiblingIndex();
                if (!settledChunks.TryGetValue(slot,out var flying) || flying.velocity==Vector3.zero) continue;
                Vector3 delta=candidate.bounds.center-origin;
                if(!Physics.Raycast(origin,delta.normalized,out var h,delta.magnitude+2f,(1 << 3) | (1 << LayerMask.NameToLayer("Debris")),QueryTriggerInteraction.Ignore) ||
                    h.collider!=candidate || !GrappleAbility.IsAimWithinServerFacing(rider.CityFacing,delta)) continue;
                Server(kit,"ServerGrapple",origin,h.point,null,-1);
                var sync=(PurrNet.SyncVar<CosmicAttachment>)typeof(PlayerAbilities).GetField("grappleAttachment",PrivateInstance).GetValue(kit);
                if(sync.value.support!=6+slot || !sync.value.TryResolve(rider.transform,null,out anchoredAt)) continue;
                airborne=candidate;
                captured=sync.value;
                return true;
            }
            return false;
        },"No airborne structural slab accepted the grapple",1.5f);
        // Fixed steps can share a single network timestamp during a slow frame.
        yield return Until(()=>captured.TryResolve(rider.transform,null,out var movedAnchor) &&
            (movedAnchor-anchoredAt).magnitude>.015f,"Rope stayed at the original impact point",.5f);
        yield return Photograph("grapple-flying-slab");
        if(rider.MovementSuppressed) Server(kit,"BasePress",AbilityId.Grapple);
        Assert.NotNull(airborne);
        // A random Slice can send all the fragments over the void. For the landing
        // check, drop a real walkable fragment from this breach above the promenade.
        // Preserve its seed, size and mesh. The game must resolve the fall and settle.
        int dropSlot = -1;
        foreach (var pair in settledChunks)
        {
            if (pair.Key >= 8 || !CityFractureRules.SupportsFighter(pair.Value.size)) continue;
            if (pair.Value.seed%panels.Count != owners[wall.collider]) continue;
            if (dropSlot < 0 || pair.Value.size.sqrMagnitude > settledChunks[dropSlot].size.sqrMagnitude)
                dropSlot = pair.Key;
        }
        Assert.GreaterOrEqual(dropSlot, 0, "The wall produced no persistent walkable piece");
        var fragment = movingPool.GetChild(dropSlot).GetComponent<MeshCollider>();
        var drop = settledChunks[dropSlot];
        drop.origin = floor.point + Vector3.up * 6f;
        drop.velocity = Vector3.down * 2f;
        drop.startedAt = match.NetworkTime;
        settledChunks[dropSlot] = drop;
        MeshCollider slab=null; RaycastHit topHit=default;
        // Nearby fragments can still roll into the sweep after a single slab settles.
        yield return new WaitForSeconds(5f);
        yield return Until(()=>
        {
            var col = fragment;
            if (!city.IsSettledHero(col) || col.isTrigger || !col.enabled || col.bounds.size.y>4 || col.transform.position.y<0) return false;
            // Irregular fragments can have empty space at their bounds center.
            for (int x=-1;x<=1;x++)
            for (int z=-1;z<=1;z++)
            {
                var probe=col.bounds.center+Vector3.Scale(col.bounds.extents,new Vector3(.45f*x,1,.45f*z))+Vector3.up;
                if(!col.Raycast(new Ray(probe,Vector3.down),out var h,col.bounds.size.y+2) || h.normal.y<.8f) continue;
                if(!Physics.Raycast(h.point+Vector3.up*1.6f,Vector3.down,out var nearest,2,~0,QueryTriggerInteraction.Ignore) || nearest.collider!=col) continue;
                // Require a clear ball-width lane as well as a point contact for the feet.
                if (!Physics.SphereCast(h.point + Vector3.up * 1.35f, StarMatchState.BallRadius,
                    Vector3.down, out var sphereHit, 1.35f, (1 << 3) | LayerMask.GetMask("Debris"),
                    QueryTriggerInteraction.Ignore) || sphereHit.collider != col) continue;
                slab=col; topHit=h; return true;
            }
            return false;
        },"No solid rubble came to rest above the deck",8);
        Place(rider,topHit.point+Vector3.up*2);
        RaycastHit actual = default;
        int debrisMask = LayerMask.GetMask("Debris");
        yield return Until(() => rider.IsGrounded &&
            Physics.Raycast(rider.TransitPhysicsFeet + Vector3.up * .15f, Vector3.down,
                out actual, .45f, debrisMask, QueryTriggerInteraction.Ignore) &&
            actual.collider == slab, "Failed to land on the selected slab", 4);
        Assert.IsTrue(city.IsSettledHero(actual.collider),"Landing contact must be a settled hero slab");
        Vector3 shotOrigin = topHit.point + Vector3.up * 1.35f;
        object[] sweep = { shotOrigin, StarMatchState.BallRadius, Vector3.down, 1.35f, null };
        Assert.IsTrue((bool)typeof(BoundaryMatchController).GetMethod("CastObjectiveSurface", PrivateInstance)
            .Invoke(match, sweep), "The Star Ball sweep missed the settled slab");
        Assert.AreEqual(slab, ((RaycastHit)sweep[4]).collider,
            "The same settled slab must support the rider and deflect the Star Ball");
        slab = (MeshCollider)actual.collider;
        var settled = slab.attachedRigidbody;
        Assert.NotNull(settled);
        Assert.IsTrue(settled.isKinematic);
        Assert.IsTrue(settledChunks.TryGetValue(slab.transform.GetSiblingIndex(), out var settledState));
        double settledAge = match.NetworkTime - settledState.startedAt;
        var settledPose = settled.position;
        yield return ContactPhoto("landed-debris",rider.transform.position+new Vector3(6,4,-6),rider.TransitPhysicsFeet);
        yield return new WaitForSeconds(20);
        Assert.IsTrue(slab.gameObject.activeInHierarchy && rider.IsGrounded,"Residue disappeared under a standing fighter");
        float drift = Vector3.Distance(settledPose, settled.position);
        Assert.That(drift, Is.LessThan(.01f));
        var caster = rider.GetComponent<BoundaryPlayerState>();
        var level = HollowAbility.GetBlastOrigin(rider.transform.position, Vector3.forward);
        Server(kit, "CarveStarFlare", level, Vector3.forward, caster);
        Server(kit, "DamageStarFlare", level, Vector3.forward, .02f, caster);
        Assert.IsTrue(city.IsSettledHero(slab), "A level flare vaporized the slab under the caster");
        int slot = slab.transform.GetSiblingIndex();
        settledState.origin = Vector3.up * (BoundarySkyline.HorizonY - 4f);
        settledState.velocity = Vector3.down;
        settledState.startedAt = match.NetworkTime;
        settledChunks[slot] = settledState;
        yield return Until(() => !settledChunks.ContainsKey(slot), "Lost slab occupied a permanent slot below the void", 1);
        File.WriteAllText(Path.Combine(EvidenceDir, "hero-slab-metrics.txt"),
            System.FormattableString.Invariant($"is_kinematic={settled.isKinematic} settled_age_at_selection_seconds={settledAge:F3} support_seconds=20 position_delta_m={drift:F4}"));
        Debug.Log($"[Rendered debris] {wall.distance:F1} m shot, caster floor intact, fighter stood on {slab.name} for 20 s.");
    }

    private static void TapStarControl(BoundaryHUD hud)
    {
        // Grab completes on press. Only a press that began with possession can fire.
        if ((bool)Server(hud,"PressStar")) Server(hud,"ReleaseStar");
    }

    public static IEnumerator OperatorCanGrabAndRelease()
    {
        yield return StartHost(liveCombat:true);
        var match = BoundaryMatchController.Instance;
        var hud = Object.FindFirstObjectByType<BoundaryHUD>();
        var owner = rider.GetComponent<BoundaryPlayerState>();
        yield return Until(() => match.Stars.active && GameObject.Find("Grab or throw Star Ball"),
            "Missing Star Ball control",4);
        rider.rb.position = rider.transform.position = match.Stars.ball;
        rider.rb.linearVelocity = Vector3.zero;
        Physics.SyncTransforms();
        TapStarControl(hud);
        yield return Until(() => match.CarryingStar(owner),"Operator did not grab the ball",2);
        TapStarControl(hud);
        yield return Until(() => !match.CarryingStar(owner),"Operator did not release the ball",2);
    }

    // Interactive QA only. The driver steers the owner with a normal Input System stick.
    // Commands can follow a waypoint or trigger an ordinary HUD action. They cannot
    // set the ball, fighters, score, damage, cooldowns or match clock.
    public static IEnumerator RenderedObjectiveDuel()
    {
        var commandPath=System.Environment.GetEnvironmentVariable("BOUNDARY_DUEL_CONTROLS");
        if(string.IsNullOrEmpty(commandPath)) Assert.Ignore("Requires a live playtest operator.");
        yield return StartHost(liveCombat:true,autonomous:true,tactical:new[]{AbilityId.Hollow,AbilityId.AttractThrow,AbilityId.Echo});
        var match=BoundaryMatchController.Instance;
        var owner=rider.GetComponent<BoundaryPlayerState>();
        var cpu=Object.FindFirstObjectByType<BoundaryCpuController>().GetComponent<BoundaryPlayerState>();
        var kit=rider.GetComponent<PlayerAbilities>();
        var hud=Object.FindFirstObjectByType<BoundaryHUD>();
        var camera=rider.GetComponentInChildren<Cam>(true).GameplayCamera;
        var pad=InputSystem.AddDevice<Gamepad>();
        string route="ball", facing="path", last="";
        bool contest=false;
        float nextInteract=0,nextHop=0;
        Vector3 priorFoot=rider.TransitPhysicsFeet;
        var log=new List<string>(); int lastCarrier=0, lastScore=-1;
        float start=Time.time,next=0,frame=0;
        var solver = typeof(StarMatchState).GetMethod("TryBlasterAim", BindingFlags.Static|BindingFlags.NonPublic);
        bool TapAim(Vector3 delta, out Vector3 direction, out float duration)
        {
            object[] args = {delta, StarMatchState.ChargedSpeed(0), Vector3.zero, 0f, false};
            bool solved = (bool)solver.Invoke(null,args);
            direction = (Vector3)args[2];
            duration = (float)args[3];
            return solved;
        }
        void Hit(BoundaryPlayerState source,BoundaryPlayerState target)
        {
            if(target==owner || target==cpu)
                log.Add($"{Time.time-start:F2}s hit {(source==owner ? "owner" : "CPU")} -> {(target==owner ? "owner" : "CPU")}, health {target.CurrentHealth:F0}");
        }
        BoundaryPlayerState.PlaytestCombatHit+=Hit;
        Directory.CreateDirectory(EvidenceDir);
        try
        {
            while(GameManager.I.State==GameManager.GameState.Playing && Time.time-start<780)
            {
                var stars=match.Stars;
                bool carry=match.CarryingStar(owner);
                float elapsed=Time.time-start;
                if(contest) route=carry ? "disk" : "ball";
                Vector3 goal=route=="disk" ? stars.ship : route=="rival" ? cpu.transform.position : stars.ball;
                Vector3 foot=rider.TransitPhysicsFeet;
                Vector3 delta=Vector3.ProjectOnPlane(goal-foot,Vector3.up);
                Vector3 heading=ColiseumCpuRoute.Waypoint(foot+Vector3.up*.65f,goal,0,false,delta.normalized);
                if(delta.magnitude<15 && Mathf.Abs(foot.y-goal.y)<5) heading=delta.normalized;
                Vector3 aim=facing=="disk" ? stars.ship : facing=="rival" ? cpu.transform.position+Vector3.up*.5f :
                    facing=="ball" ? stars.ball : camera.transform.position+heading*10;
                if(facing=="shot" && TapAim(stars.ship-(rider.transform.position+Vector3.up*.5f),out var shot,out _))
                    aim=camera.transform.position+shot*30;
                bool shotClear=false;
                if(contest && carry && TapAim(stars.ship-rider.transform.position-Vector3.up*.5f,out var toss,out var flight))
                {
                    Vector3 from=rider.transform.position+Vector3.up*.5f, lastPoint=from;
                    shotClear=true;
                    for(int sample=1;sample<=12;sample++)
                    {
                        float t=flight*sample/12;
                        var to=from+t*StarMatchState.BowVelocity(toss,0,rider.WorldVelocity)+.5f*t*t*StarMatchState.BallGravity;
                        var step=to-lastPoint;
                        if(Physics.SphereCast(lastPoint,StarMatchState.BallRadius,step.normalized,out _,step.magnitude,1<<3))
                        {shotClear=false;break;}
                        lastPoint=to;
                    }
                    if(shotClear) aim=camera.transform.position+toss*30;
                }
                Look(aim);
                Vector3 right=Vector3.ProjectOnPlane(camera.transform.right,Vector3.up).normalized;
                Vector3 ahead=Vector3.Cross(right,Vector3.up);
                var stick=new Vector2(Vector3.Dot(heading,right),Vector3.Dot(heading,ahead));
                if(route=="hold" || delta.magnitude<1.2f) stick=Vector2.zero;
                InputSystem.QueueDeltaStateEvent(pad.leftStick,stick*.70f);
                if(contest && !owner.Respawning && elapsed>=nextInteract &&
                    ((!carry && stars.carrier==0 && Vector3.Distance(stars.ball,rider.transform.position)<3.3f) || shotClear))
                {
                    nextInteract=elapsed+.3f;
                    TapStarControl(hud);
                }
                if(contest && elapsed>nextHop)
                {
                    nextHop=elapsed+1.2f;
                    if ((foot-priorFoot).sqrMagnitude<1 && delta.magnitude>3)
                        InputSystem.QueueDeltaStateEvent(pad.rightTrigger,1f);
                    priorFoot=foot;
                }
                string cmd=File.Exists(commandPath) ? File.ReadAllText(commandPath).Trim() : "";
                if(cmd!=last)
                {
                    last=cmd;
                    string[] words=cmd.Split(' ');
                    foreach(string word in words)
                    {
                        if(word.StartsWith("go=")) {contest=false; route=word.Substring(3);}
                        if(word=="contest") contest=true;
                        if(word=="autopilot")
                        {
                            contest=false;
                            route="hold";
                            Assert.IsNotNull(BoundaryCpuController.CreatePracticeAutopilot(
                                rider, cpu.GetComponent<PlayerMovement>()), "Practice pilot could not engage");
                        }
                        if(word=="grapple") Server(kit,"BasePress",AbilityId.Grapple);
                        if(word=="dash") Server(kit,"BasePress",AbilityId.Dash);
                        if(word.StartsWith("look=")) facing=word.Substring(5);
                        if(word=="grab" || word=="throw") TapStarControl(hud);
                        if(word=="lob") Server(kit,"StarButton",true,Vector3.up,false);
                        if(word=="drop") Server(kit,"StarButton",true,Vector3.down,false);
                        if(word=="flare") Server(kit,"UseSlot",0);
                        if(word=="pull") Server(kit,"UseSlot",1);
                        if(word=="repel") Server(kit,"UseSlot",2);
                        if(word=="jump") InputSystem.QueueDeltaStateEvent(pad.rightTrigger,1f);
                    }
                    log.Add($"{elapsed:F1} control {cmd}");
                }
                else if(pad.rightTrigger.isPressed) InputSystem.QueueDeltaStateEvent(pad.rightTrigger,0f);
                if(elapsed>=next || lastCarrier!=stars.carrier || lastScore!=stars.cyanScore+stars.orangeScore)
                {
                    next=elapsed+1f;
                    string status=$"{elapsed:F1}s score {stars.cyanScore}-{stars.orangeScore} carrier {stars.carrier} mine {carry} "+
                        $"ball {Vector3.Distance(rider.transform.position,stars.ball):F1}m core {Vector3.Distance(rider.transform.position,stars.ship):F1}m "+
                        $"rival {Vector3.Distance(cpu.transform.position,rider.transform.position):F1}m ship {stars.ship} star {stars.ball} cpu {cpu.transform.position} health {owner.CurrentHealth:F0}/{cpu.CurrentHealth:F0} foot {foot} recovery {(owner.Respawning ? owner.VoidRespawn ? "void" : "eliminated" : "alive")}";
                    File.WriteAllText(Path.Combine(EvidenceDir,"live.txt"),status);
                    log.Add(status);
                    if(lastCarrier!=stars.carrier || lastScore!=stars.cyanScore+stars.orangeScore || elapsed>=frame)
                    {
                        frame=elapsed+12;
                        yield return Photograph("duel-"+Mathf.RoundToInt(elapsed*10).ToString("D4"));
                    }
                    lastCarrier=stars.carrier; lastScore=stars.cyanScore+stars.orangeScore;
                }
                yield return null;
            }
            Assert.AreEqual(GameManager.GameState.GameOver,GameManager.I.State,"Rendered duel did not finish");
            log.Add(GameManager.I.lastMatchResult+" "+GameManager.I.lastEndReason);
            yield return Until(()=>UnityEngine.SceneManagement.SceneManager.GetActiveScene().name=="Menu","Missing result screen",20);
            yield return Photograph("duel-result");
        }
        finally {BoundaryPlayerState.PlaytestCombatHit-=Hit; File.WriteAllLines(Path.Combine(EvidenceDir,"duel.log"),log); InputSystem.RemoveDevice(pad);}
    }

    public static IEnumerator TouchMovementAndJumps()
    {
        var settings = InputSystem.settings;
        var oldFocus = settings.editorInputBehaviorInPlayMode;
        var oldBackground = settings.backgroundBehavior;
        settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        var touch = InputSystem.AddDevice<Touchscreen>();
        GameObject deck = null, wall = null;
        try
        {
            using var view = new PhoneViewport(1950, 900);
            yield return StartHost();
            rider.SetPracticeAutopilot(false);
            var stick = Object.FindObjectsByType<UnityEngine.InputSystem.OnScreen.OnScreenStick>(FindObjectsSortMode.None)
                .Single(control => control.controlPath == "<Gamepad>/leftStick");
            var jump = Object.FindFirstObjectByType<JumpLookButton>().GetComponent<RectTransform>();
            var tick = new WaitForFixedUpdate();
            var origin = new Vector3(0, 150, 0);
            deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
            deck.layer = 3;
            deck.transform.position = origin - Vector3.up;
            deck.transform.localScale = new Vector3(100, 2, 100);
            Place(rider, origin);
            yield return Until(() => rider.IsGrounded && Mathf.Abs(rider.rb.linearVelocity.y) < .1f, "Missing test deck", 2);

            Vector2 center = stick.transform.position;
            Assert.AreEqual(100f, stick.movementRange);
            float radius = stick.movementRange * stick.GetComponentInParent<Canvas>().rootCanvas.scaleFactor;
            Finger(touch, 1, center, UnityEngine.InputSystem.TouchPhase.Began);
            yield return null;
            yield return null;

            float FlatSpeed() => Vector3.ProjectOnPlane(rider.rb.linearVelocity, Vector3.up).magnitude;
            IEnumerator HoldStick(float fraction, float minSpeed, float maxSpeed)
            {
                Finger(touch, 1, center + Vector2.right * radius * fraction, UnityEngine.InputSystem.TouchPhase.Moved);
                yield return null;
                yield return null;
                for (int i = 0; i < 25; i++) yield return tick;
                float speed = FlatSpeed();
                Debug.Log($"[Touch movement] travel={fraction:P0} speed={speed:F2}");
                Assert.That(speed, Is.InRange(minSpeed, maxSpeed), $"Speed at {fraction:P0} travel");
                for (int i = 0; i < 25; i++) yield return tick;
                Assert.AreEqual(speed, FlatSpeed(), .5f, $"Speed drift at {fraction:P0} travel");
            }

            yield return HoldStick(.15f, 0f, .1f);
            yield return HoldStick(.33f, 1f, 4f);
            yield return HoldStick(.5f, 6f, 9f);
            yield return HoldStick(.75f, 15f, 19f);
            Place(rider, origin);
            yield return HoldStick(1f, rider.maxSpeed * .95f, rider.maxSpeed + 1.5f);
            yield return HoldStick(.33f, 1f, 4f);
            var direction = Vector3.ProjectOnPlane(rider.rb.linearVelocity, Vector3.up).normalized;
            Vector3 sideways = Vector3.Cross(Vector3.up, direction);
            rider.ApplyAbilityImpulse(sideways * 10f);
            yield return tick;
            yield return tick;
            Assert.Greater(Vector3.Dot(sideways, rider.rb.linearVelocity), 7f, "Walking clipped knockback");
            Place(rider, origin);
            yield return HoldStick(1f, rider.maxSpeed * .95f, rider.maxSpeed + 1.5f);
            Finger(touch, 1, center - Vector2.right * radius, UnityEngine.InputSystem.TouchPhase.Moved);
            yield return Until(() => Vector3.Dot(direction, rider.rb.linearVelocity) < -1f, "Reversal failed", 1);
            Finger(touch, 1, center - Vector2.right * radius, UnityEngine.InputSystem.TouchPhase.Ended);
            yield return Until(() => rider.moveInput == Vector2.zero && rider.rb.linearVelocity.magnitude < .15f,
                "Stick release did not stop the fighter", 1);

            // The OS may suspend the match without ever sending a finger-up.
            Finger(touch, 1, center, UnityEngine.InputSystem.TouchPhase.Began);
            yield return null;
            yield return null;
            Finger(touch, 1, center + Vector2.right * radius, UnityEngine.InputSystem.TouchPhase.Moved);
            yield return Until(() => rider.input.Move.x > .5f, "Stick did not engage again", 1);
            GameManager.I.SendMessage("OnApplicationPause", true);
            yield return null;
            yield return null;
            Assert.AreEqual(Vector2.zero, rider.input.Move, "Suspension left the stick pressed");
            Assert.Less(Vector2.Distance(center, stick.transform.position), 1f);
            Finger(touch, 1, center, UnityEngine.InputSystem.TouchPhase.Canceled);
            GameManager.I.SendMessage("OnApplicationPause", false);
            yield return null;

            Place(rider, origin);
            yield return Until(() => rider.IsGrounded, "Missing jump deck", 2);
            wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer = 3;
            wall.tag = "Wall";
            wall.transform.position = origin + new Vector3(12, 6, 0);
            wall.transform.localScale = new Vector3(1, 12, 15);
            foreach (bool fromWall in new[] { false, true })
            {
                if (fromWall)
                {
                    Place(rider, origin + new Vector3(10.62f, 4, 0));
                    yield return Until(() => rider.IsWallRunning, "Test wall did not attach", 2);
                }
                var start = rider.rb.position;
                yield return Tap(touch, jump);
                float peak = rider.rb.position.y;
                for (int i = 0; i < 65; i++)
                {
                    yield return tick;
                    peak = Mathf.Max(peak, rider.rb.position.y);
                }
                // Ballistic rise scales with the square of the launch impulse.
                Assert.That(peak - start.y, fromWall ? Is.InRange(4.05f, 5.35f) : Is.InRange(2.84f, 3.48f));
                if (fromWall) Assert.Greater(start.x - rider.rb.position.x, 4f, "Jump failed to clear the wall");
            }
        }
        finally
        {
            if (deck) Object.Destroy(deck);
            if (wall) Object.Destroy(wall);
            InputSystem.RemoveDevice(touch);
            settings.editorInputBehaviorInPlayMode = oldFocus;
            settings.backgroundBehavior = oldBackground;
        }
    }

    public static IEnumerator FighterMovementTuning()
    {
        yield return StartHost();
        Assert.AreEqual(Vector3.down*30f,Physics.gravity);
        Assert.AreEqual(PlayerMovement.DefaultMaxSpeed, rider.maxSpeed);
        Assert.AreEqual(45f,rider.wallJumpUp+rider.wallJumpSide);
        Assert.AreEqual(90f,rider.acceleration);
        Assert.AreEqual(60f,rider.inputSmoothing);
        Assert.AreEqual(22.95f,rider.jumpForce);
        Assert.AreEqual(90f,rider.airborneAcceleration);
        Place(rider,ColiseumLandmarks.Station+Vector3.up*8);
        rider.rb.linearVelocity = Vector3.right * (PlayerMovement.DefaultMaxSpeed + 5f);
        yield return new WaitForFixedUpdate();
        yield return new WaitForFixedUpdate();
        float firstY = rider.rb.linearVelocity.y;
        yield return new WaitForFixedUpdate();
        float damping = 1f - rider.rb.linearDamping * Time.fixedDeltaTime;
        float accelerationY = (rider.rb.linearVelocity.y / damping - firstY) / Time.fixedDeltaTime;
        Assert.AreEqual(-35f, accelerationY, .2f, "Player free-fall acceleration");
        float horizontal=Vector3.ProjectOnPlane(rider.rb.linearVelocity,Vector3.up).magnitude;
        Assert.That(horizontal, Is.InRange(PlayerMovement.DefaultMaxSpeed * .9f, PlayerMovement.DefaultMaxSpeed + .01f),
            "The nominal airborne speed should survive the safety clamp.");
    }

    public static IEnumerator StationRoofJumps()
    {
        yield return StartHost();
        var jumps = new (Vector3 roof, Vector3 deck)[]
        {
            (new(-21,33.5f,-85), new(-24,34.5f,-98)),
            (new(11.3f,32.5f,-75), new(30,34,-69)),
            (new(71,32,-84), new(77,33.3f,-101.5f)),
            (new(14.5f,32,-134), new(31,34,-144)),
            (new(42,33,-151), new(32,34,-147)),
            (new(-8,34,-86), new(-9,34,-101)),
            (new(51.5f,31.5f,-69), new(54,23.3f,-48.7f)),
            (new(64,33.5f,-118), new(70,34,-107)),
            (new(52.5f,35,-145), new(34,34,-145))
        };
        var failures = new List<string>();
        foreach (var (roof,deck) in jumps)
        {
            Place(rider, roof);
            for (int tick=0; tick<10; tick++) yield return PhysicsTick;
            Assert.IsTrue(rider.IsGrounded && Mathf.Abs(Feet.y-roof.y)<.2f, $"No rooftop at {roof}");
            bool airborne=false, landed=false;
            for (int tick=0; tick<75; tick++)
            {
                var delta=Vector3.ProjectOnPlane(deck-Feet,Vector3.up);
                var desired=Vector3.ClampMagnitude(delta*6, rider.maxSpeed);
                var velocity=Vector3.ProjectOnPlane(rider.rb.linearVelocity,Vector3.up);
                rider.SetCpuInput(Vector3.ClampMagnitude((desired-velocity)*.35f,1), tick==0);
                yield return PhysicsTick;
                airborne |= Feet.y>roof.y+.75f;
                if (airborne && rider.IsGrounded && Mathf.Abs(Feet.y-deck.y)<.55f && delta.magnitude<2.5f)
                {
                    landed=true;
                    break;
                }
            }
            if (!landed) failures.Add($"Jump from {roof} to {deck} ended at {Feet}");
        }
        Assert.IsEmpty(failures,string.Join("\n",failures));
    }

    public static IEnumerator FourStationEntrances()
    {
        yield return StartHost();
        Debug.Log($"[Station movement] gravity={Physics.gravity.y} mass={rider.rb.mass} acceleration={rider.acceleration} cap={rider.maxSpeed} wallUp={rider.wallJumpUp} wallSide={rider.wallJumpSide}");
        var paths=(Vector3[][])typeof(ColiseumLandmarks).GetField("AdditionalApproaches",
            BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        var east=new Vector3[ColiseumLandmarks.ReturnWalkCount];
        for(int i=0;i<east.Length;i++) east[i]=ColiseumLandmarks.ReturnWalkPoint(i);
        var problems=new List<string>();
        var center=ColiseumLandmarks.Station;
        center.y=ColiseumLandmarks.StationFloor;
        for (int degrees=0; degrees<360; degrees+=3)
        for (int radius=1; radius<=26; radius++)
        {
            Vector3 probe = center + Quaternion.Euler(0,degrees,0)*Vector3.forward*radius + Vector3.up*.65f;
            Assert.IsTrue(Physics.Raycast(probe,Vector3.down,out var floor,.8f,1<<3) && floor.normal.y>.9f,
                $"Station deck gap at {degrees} degrees, radius {radius}");
        }
        var match=BoundaryMatchController.Instance;
        for(int index=0;index<=paths.Length;index++)
        {
            var path=index==paths.Length ? east : paths[index];
            Vector3 start=center;
            foreach(Vector3 end in path)
            {
                int samples=Mathf.CeilToInt(Vector3.Distance(start,end));
                for(int j=1;j<=samples;j++)
                {
                    Vector3 foot=Vector3.Lerp(start,end,j/(float)samples);
                    bool supported=Physics.Raycast(foot+Vector3.up*.45f,Vector3.down,out var hit,.95f,1<<3)
                        && hit.normal.y>.65f;
                    var obstruction=Physics.OverlapCapsule(foot+Vector3.up*.94f,foot+Vector3.up*2.1f,.44f,1<<3);
                    if(!supported || obstruction.Length>0)
                        problems.Add(index+" "+foot+" "+(supported ? obstruction[0].name : "gap"));
                }
                start=end;
            }
            Assert.IsTrue(Physics.Raycast(center+Vector3.up,Vector3.down,out var before,2,1<<3));
            match.ServerFracture(CityImpactKind.Repel,center,Vector3.up,160);
            match.ServerFracture(CityImpactKind.Slice,path[0],(center-path[0]).normalized,160);
            Assert.IsTrue(Physics.Raycast(center+Vector3.up,Vector3.down,out var after,2,1<<3));
            Assert.AreSame(before.collider,after.collider);
            Assert.IsTrue(Physics.Raycast(path[0]+Vector3.up,Vector3.down,2,1<<3));
        }
        var galleries = (Vector3[][])typeof(ColiseumLandmarks).GetField("StationGalleries",
            BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        Assert.AreEqual(3, galleries.Length);
        foreach (var path in galleries)
        for (int i = 1; i < path.Length; i++)
        {
            int samples = Mathf.CeilToInt(Vector3.Distance(path[i - 1], path[i]));
            for (int sample = 1; sample <= samples; sample++)
            {
                Vector3 foot = Vector3.Lerp(path[i - 1], path[i], sample / (float)samples);
                bool supported = Physics.Raycast(foot + Vector3.up * .45f, Vector3.down, .95f, 1 << 3);
                var obstruction = Physics.OverlapCapsule(foot + Vector3.up * .94f, foot + Vector3.up * 2.1f, .44f, 1 << 3);
                if (!supported || obstruction.Length > 0)
                    problems.Add($"Station gallery at {foot:F2}: {(supported ? obstruction[0].name : "missing deck")}");
            }
        }
        var connectors=(Vector3[][])typeof(ColiseumLandmarks).GetMethod("SkybridgeConnectors",
            BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
        foreach (var path in connectors)
        for (int i=1;i<path.Length;i++)
        {
            int samples=Mathf.CeilToInt(Vector3.Distance(path[i-1],path[i]));
            for (int sample=1;sample<samples;sample++)
            {
                Vector3 foot=Vector3.Lerp(path[i-1],path[i],sample/(float)samples);
                if (!Physics.Raycast(foot+Vector3.up*.4f,Vector3.down,.85f,1<<3) ||
                    Physics.CheckCapsule(foot+Vector3.up*.94f,foot+Vector3.up*2.1f,.44f,1<<3))
                    problems.Add($"Skybridge connector blocked at {foot:F2}");
            }
        }
        Assert.IsEmpty(problems,string.Join("\n",problems));
    }

    public static IEnumerator StructuralCollisionAudit()
    {
        yield return StartHost();
        var world=Object.FindFirstObjectByType<ColiseumMap>();
        AuditArchitecture(world.transform.Find("Coliseum geometry"));
    }

    [UnityEngine.TestTools.UnityTest]
    public static IEnumerator EditorSolidColliderAudit()
    {
        yield return new UnityEngine.TestTools.EnterPlayMode();
        var root = new GameObject("Collider audit");
        try
        {
            ColiseumMap.Build(root.transform, true);
            AuditArchitecture(root.transform.Find("Coliseum geometry"));
        }
        finally { Object.Destroy(root); }
        yield return new UnityEngine.TestTools.ExitPlayMode();
    }

    private static void AuditArchitecture(Transform root)
    {
        Assert.NotNull(root);
        Physics.SyncTransforms();
        int faces=0, missed=0;
        bool buildPatch = System.Environment.GetEnvironmentVariable("BOUNDARY_BUILD_STATIC_COLLIDER_PATCH") == "1";
        var patchPoints = buildPatch ? new List<Vector3>() : null;
        // A clean, pristine generated city is the authoring source. Explicit bake mode
        // exports missing static collision triangles and their original palette UVs.
        string bake=System.Environment.GetEnvironmentVariable("BOUNDARY_BAKE_COLLISIONS");
        using var buffer=new MemoryStream();
        using var writer=new BinaryWriter(buffer);
        int records=0;
        var failures=new List<string>();
        var hits=new RaycastHit[16];
        var ship=root.Find("Dyson scoring ship");
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
        {
            var render=filter.GetComponent<MeshRenderer>();
            if (!render || !render.enabled || !filter.sharedMesh) continue;
            // Particles, projected light and the two game objectives have no architectural surface.

            if ((ship && filter.transform.IsChildOf(ship)) || filter.name=="Star Ball") continue;
            string material=render.sharedMaterial ? render.sharedMaterial.name : "";
            if (material.Contains("corona") || material.Contains("Radiance") || material.Contains("Accretion") ||
                material.Contains("radiance") || material.Contains("Vortex")) continue;
            var solidMesh=filter.GetComponent<MeshCollider>();
            // A static batch stores many source meshes in one visual buffer.
            // Each baked surface still has its original co-located collider mesh.
            var mesh = render.isPartOfStaticBatch && solidMesh && solidMesh.sharedMesh
                ? solidMesh.sharedMesh : filter.sharedMesh;
            bool exactHull=solidMesh && solidMesh.enabled && !solidMesh.isTrigger && solidMesh.sharedMesh==mesh &&
                solidMesh.gameObject.layer==3 && !solidMesh.convex;
            using var data=UnityEditor.MeshUtility.AcquireReadOnlyMeshData(mesh);
            using var points=new NativeArray<Vector3>(mesh.vertexCount,Allocator.Temp);
            data[0].GetVertices(points);
            for (int sub=0;sub<mesh.subMeshCount;sub++)
            {
                using var ix=new NativeArray<int>((int)mesh.GetIndexCount(sub),Allocator.Temp);
                data[0].GetIndices(ix,sub);
                bool batch=filter.name.StartsWith("Alloy (") || filter.name.StartsWith("Glass (");
                using var uv=new NativeArray<Vector4>(mesh.vertexCount,Allocator.Temp);
                if (batch && !string.IsNullOrEmpty(bake)) data[0].GetUVs(0,uv);
                for(int i=0;i+2<ix.Length;i+=3)
                {
                    var a=filter.transform.TransformPoint(points[ix[i]]);
                    var b=filter.transform.TransformPoint(points[ix[i+1]]);
                    var c=filter.transform.TransformPoint(points[ix[i+2]]);
                    var normal=Vector3.Cross(b-a,c-a);
                    var center=(a+b+c)/3;
                    float radius=new Vector2(center.x,center.z).magnitude;
                    // Upward hard faces wide enough for a fighter's foot, inside the playable city.
                    // Test the centre and inset corners; aggregate renderer bounds cannot find a hole in a rail.
                    if(radius<47 || radius>220 || center.y < -16 || center.y>80 || normal.magnitude<.18f ||
                       (!batch && !exactHull && normal.normalized.y<.52f) || normal.magnitude / Mathf.Max((a-b).magnitude,(b-c).magnitude,(c-a).magnitude)<.22f) continue;
                    faces++;
                    if(exactHull) continue; // Identical triangle indices and transform on the ground layer.
                    Vector3 faceNormal=normal.normalized;
                    for(int sample=0;sample<4;sample++)
                    {
                        Vector3 point=sample==0 ? center : Vector3.Lerp(center,sample==1 ? a : sample==2 ? b : c,.65f);
                        int count=Physics.RaycastNonAlloc(point+faceNormal*.17f,-faceNormal,hits,.36f,1<<3,QueryTriggerInteraction.Ignore);
                        bool solid=false;
                        for (int h=0;h<count;h++) if(Vector3.Dot(hits[h].normal,faceNormal)>.35f) {solid=true;break;}
                        if(solid) continue;
                        // Intersecting architecture hides some triangles wholly inside another solid.
                        if(Physics.CheckSphere(point,.04f,1<<3,QueryTriggerInteraction.Ignore)) continue;
                        missed++;
                        if (buildPatch && batch)
                        {
                            patchPoints.Add(root.InverseTransformPoint(a));
                            patchPoints.Add(root.InverseTransformPoint(b));
                            patchPoints.Add(root.InverseTransformPoint(c));
                        }
                        if (batch && !string.IsNullOrEmpty(bake))
                        {
                            writer.Write(filter.name); writer.Write(i/3); records++;
                            for(int corner=0;corner<3;corner++)
                            {
                                int j=ix[i+corner]; var v=points[j]; var u=uv[j];
                                writer.Write(v.x); writer.Write(v.y); writer.Write(v.z);
                                writer.Write(u.x); writer.Write(u.y); writer.Write(u.z); writer.Write(u.w);
                            }
                        }
                        if(failures.Count<20000) failures.Add(filter.name+" | "+material+" | "+point.ToString("F2"));
                        break;
                    }
                }
            }
        }
        if (!string.IsNullOrEmpty(bake))
        {
            using var file=File.Create(bake);
            using var zip=new System.IO.Compression.GZipStream(file,System.IO.Compression.CompressionMode.Compress);
            using var asset=new BinaryWriter(zip);
            asset.Write(1); asset.Write(records); asset.Write(buffer.ToArray());
        }
        if (buildPatch && patchPoints.Count>0)
        {
            var patch = new Mesh { name = "Static Coliseum trim collision" };
            patch.SetVertices(patchPoints);
            patch.SetTriangles(Enumerable.Range(0,patchPoints.Count).ToArray(),0);
            const string path = "Assets/Game/Resources/Boundary/ColiseumStaticTrimHull.asset";
            var existing = UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing)
            {
                UnityEditor.EditorUtility.CopySerialized(patch, existing);
                UnityEditor.EditorUtility.SetDirty(existing);
                Object.Destroy(patch);
            }
            else UnityEditor.AssetDatabase.CreateAsset(patch, path);
            UnityEditor.AssetDatabase.SaveAssets();
        }
        var output=System.Environment.GetEnvironmentVariable("BOUNDARY_PLAYTEST_OUTPUT");
        if (!string.IsNullOrEmpty(output))
        {
            Directory.CreateDirectory(output);
            File.WriteAllLines(Path.Combine(output,"collision-audit.txt"),failures);
            File.WriteAllText(Path.Combine(output,"collider-metrics.txt"),$"architectural_triangles={faces} unsupported={missed}");
        }
        Debug.Log($"[Coliseum audit] {faces} architectural triangles, {missed} unsupported.");
        Assert.Greater(faces,1000);
        if (buildPatch || !string.IsNullOrEmpty(bake)) return;
        Assert.AreEqual(0,missed,string.Join("\n",failures.GetRange(0,Mathf.Min(8,failures.Count))));
    }
}
#endif
