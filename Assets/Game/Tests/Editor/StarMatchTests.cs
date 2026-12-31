#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;

public class StarMatchTests
{
    [Test]
    public void PickupHintMatchesRangeAndPhysicalCover()
    {
        var origin = new Vector3(3000, 3000, 3000);
        var target = origin + Vector3.forward * 6;
        var hint = typeof(StarMatchState).GetMethod("PickupHint", System.Reflection.BindingFlags.Static |
            System.Reflection.BindingFlags.NonPublic);
        string Message(Vector3 end) => (string)hint.Invoke(null, new object[] {origin, end});
        Assert.AreEqual("Move closer", Message(origin + Vector3.forward * 12));
        Assert.IsNull(Message(target));
        Assert.IsTrue(StarMatchState.CanReachBall(origin, target));
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            wall.layer = 3;
            wall.transform.position = (origin + target) * .5f;
            Physics.SyncTransforms();
            Assert.AreEqual("Blocked by cover", Message(target));
            Assert.IsFalse(StarMatchState.CanReachBall(origin, target));
        }
        finally { Object.DestroyImmediate(wall); }
    }

    [Test] public void StarGrabReachIsNineAndThreeEighthsUnits() => Assert.AreEqual(9.375f,StarMatchState.PickupRadius);

    [TestCase(0f)]
    [TestCase(.5f)]
    [TestCase(10f)]
    public void ShotFollowsCrosshairAtFixedSpeed(float hold)
    {
        foreach (var aim in new[] { Vector3.up, Vector3.down, Vector3.forward, new Vector3(3,4,-5), new Vector3(-2,-5,7) })
            Assert.Less(Vector3.Distance(aim.normalized * 25f, StarMatchState.BowVelocity(aim, hold, Vector3.zero)), .0001f);
    }

    [TestCase(0f)]
    [TestCase(.575f)]
    [TestCase(1.15f)]
    public void SolarShotInheritsTwentyPercentOfCappedCarrierMotion(float duration)
    {
        float speed=StarMatchState.ChargedSpeed(duration);
        foreach (Vector3 motion in new[] {new Vector3(4,11,23),new Vector3(-6,-9,-30),Vector3.back*300f})
        {
            Vector3 aim = new Vector3(.6f,0,.8f);
            Vector3 velocity = StarMatchState.BowVelocity(aim,duration,motion);
            const float cap = 42f;
            Vector3 expected = aim*speed + Vector3.ClampMagnitude(motion,cap)*.2f;
            Assert.Less(Vector3.Distance(velocity,expected),.001f);
        }
        Assert.AreEqual(Vector3.up*speed,StarMatchState.BowVelocity(Vector3.up,duration,Vector3.zero));
    }

    [Test] public void AnnularButtonRejectsTheCenterAndAdjacentSector()
    {
        var obj=new GameObject("Sector",typeof(RectTransform),typeof(ColiseumTouchArc));
        try
        {
            var arc=obj.GetComponent<ColiseumTouchArc>();
            arc.inner=40;arc.outer=90;arc.angle=90;arc.span=43;
            Assert.IsTrue(arc.IsRaycastLocationValid(Vector2.up*65,null));
            Assert.IsFalse(arc.IsRaycastLocationValid(Vector2.up*20,null));
            Assert.IsFalse(arc.IsRaycastLocationValid(Vector2.up*95,null));
            Assert.IsFalse(arc.IsRaycastLocationValid(new Vector2(-45,45),null));
        }
        finally { Object.DestroyImmediate(obj); }
    }

    [Test] public void LobbyCodesKeepTheReleasedFourDigitFormat()
    {
        var generate = typeof(FirebaseLobbyManager).GetMethod("GenerateLobbyCode",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(generate);
        for (int i = 0; i < 64; i++)
            StringAssert.IsMatch("^[0-9]{4}$", (string)generate.Invoke(null, null));
    }

    [TestCase(0d, false, false, "join")]
    [TestCase(119.999d, true, false, "poll")]
    [TestCase(120d, true, false, "timeout")]
    [TestCase(120d, true, true, "cancel")]
    public void QueueFallbackSelectsTheCorrectOperation(double elapsed, bool joined, bool cancelling, string expected)
    {
        var next = typeof(ColiseumMatchSearch).GetMethod("NextAction",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(next);
        Assert.AreEqual(expected, next.Invoke(null, new object[] { elapsed, joined, cancelling }));
    }

    [TestCase(0, 401L, "text/html; charset=UTF-8", true)]
    [TestCase(1, 401L, "Text/Html", true)]
    [TestCase(2, 401L, "text/html", false)]
    [TestCase(0, 401L, "application/json", false)]
    [TestCase(0, 401L, null, false)]
    [TestCase(0, 409L, "text/html", false)]
    public void OnlyRetryTransientQueueGatewayRejections(int retry, long status, string type, bool expected)
    {
        var check = typeof(ColiseumMatchSearch).GetMethod("RetryGateway",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(check);
        Assert.AreEqual(expected, check.Invoke(null, new object[] { retry, status, type }));
    }

    [TestCase(699, SeasonProgressionRules.Tier.Bronze)]
    [TestCase(700, SeasonProgressionRules.Tier.Silver)]
    [TestCase(1000, SeasonProgressionRules.Tier.Gold)]
    [TestCase(1300, SeasonProgressionRules.Tier.Platinum)]
    [TestCase(1600, SeasonProgressionRules.Tier.Diamond)]
    [TestCase(2000, SeasonProgressionRules.Tier.Apex)]
    public void RankedTierThresholdsAreOrdered(int rating, SeasonProgressionRules.Tier expected)
    {
        Assert.AreEqual(expected, SeasonProgressionRules.TierForRating(rating));
    }

    [Test]
    public void WeeklyChallengesAndSeasonsRollOverInUtc()
    {
        var monday = new System.DateTimeOffset(2026, 1, 5, 0, 0, 0, System.TimeSpan.Zero);
        Assert.AreEqual(SeasonProgressionRules.SkillChallenge.Score,
            SeasonProgressionRules.ChallengeForWeek(monday.AddTicks(-1)));
        Assert.AreEqual(SeasonProgressionRules.SkillChallenge.Grapple,
            SeasonProgressionRules.ChallengeForWeek(monday));
        Assert.AreEqual(SeasonProgressionRules.SkillChallenge.ChargeThrow,
            SeasonProgressionRules.ChallengeForWeek(monday.AddDays(7)));
        Assert.AreEqual(20261, SeasonProgressionRules.SeasonKey(monday));
        Assert.AreEqual(20262, SeasonProgressionRules.SeasonKey(monday.AddMonths(3)));
    }

    [Test] public void ObjectiveArrowUsesTheInsetAndTurnsForTargetsBehindTheCamera()
    {
        var size = new Vector2(1920f, 1080f);
        Assert.IsFalse(BoundaryHUD.TryObjectiveEdge(new Vector3(.5f, .5f, 1f), size, size, 66f, out _, out _));
        Assert.IsTrue(BoundaryHUD.TryObjectiveEdge(new Vector3(1.2f, .5f, 1f), size, size, 66f, out var right, out var edge));
        Assert.AreEqual(Vector2.right, right);
        Assert.AreEqual(new Vector2(894f, 0f), edge);
        Assert.IsTrue(BoundaryHUD.TryObjectiveEdge(new Vector3(1.2f, .5f, -1f), size, size, 66f, out var left, out _));
        Assert.AreEqual(Vector2.left, left);
        Assert.IsTrue(BoundaryHUD.TryObjectiveEdge(new Vector3(.5f, .5f, -1f), size, size, 66f, out var back, out _));
        Assert.AreEqual(Vector2.down, back);
    }

    [Test] public void DysonDetectsFastShotsAcrossTheFullSphere()
    {
        Assert.IsTrue(StarMatchState.CrossesDyson(Vector3.left * 18, Vector3.right * 18));
        Assert.IsTrue(StarMatchState.CrossesDyson(Vector3.up * 4 + Vector3.left * 18, Vector3.up * 4 + Vector3.right * 18));
        Assert.IsFalse(StarMatchState.CrossesDyson(Vector3.up * 5 + Vector3.left * 18, Vector3.up * 5 + Vector3.right * 18));
        Assert.IsTrue(StarMatchState.CrossesDyson(Vector3.zero, Vector3.zero));
    }

    [Test] public void StarFallsAtTenUnitsPerSecondSquared()
    {
        Assert.AreEqual(Vector3.down * 10f, StarMatchState.BallGravity);
        var drop = StarMatchState.BallisticDisplacement(Vector3.zero, StarMatchState.BallGravity, 1f);
        Assert.AreEqual(Vector3.down * 5f,drop);
    }

    [Test] public void BallisticStepMatchesTwoHalfSteps()
    {
        var velocity = new Vector3(13f, 3f, -8f);
        var gravity = Vector3.down * 25f;
        const float dt = .02f;
        var full = StarMatchState.BallisticDisplacement(velocity, gravity, dt);
        var first = StarMatchState.BallisticDisplacement(velocity, gravity, dt / 2f);
        var second = StarMatchState.BallisticDisplacement(velocity + gravity * (dt / 2f), gravity, dt / 2f);
        Assert.Less((full - first - second).magnitude, .00001f);
    }

    [Test] public void BounceRetainsTangentAndOnlyReflectsAnIncomingNormal()
    {
        var incoming = new Vector3(10f, -5f, 0f);
        Assert.Less((new Vector3(8.8f, 2.4f, 0f) -
            StarMatchState.BounceVelocity(incoming, Vector3.up, .48f)).magnitude, .00001f);
        Assert.AreEqual(Vector3.up, StarMatchState.BounceVelocity(Vector3.up, Vector3.up, .48f));
    }

    [Test] public void ThrowAimReachesAnElevatedCoreAndRejectsOutOfRange()
    {
        Vector3 gravity=Vector3.down*25;
        Vector3 target=new Vector3(24,8,-9);
        Assert.IsTrue(StarMatchState.TryAim(target,gravity,out Vector3 aim,out float flight));
        Vector3 arrival=aim*StarMatchState.ThrowSpeed*flight+gravity*(.5f*flight*flight);
        Assert.Less(Vector3.Distance(target,arrival),.001f);
        Assert.IsFalse(StarMatchState.TryAim(Vector3.forward*100,gravity,out _,out _));
    }

    [Test] public void CutFacesPreserveSourceTextureAndPaletteCoordinates()
    {
        var root=new GameObject("Fracture texture sample");
        var filter=root.AddComponent<MeshFilter>();
        var type=typeof(CityFractureWorld).Assembly.GetType("CityFractureEffects",true);
        var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        var effects=System.Activator.CreateInstance(type,flags,null,new object[]{root.transform},null);
        try
        {
            var triangle=new[]{Vector3.zero,Vector3.right*3,Vector3.up*2};
            var uv=new System.Collections.Generic.List<Vector4>{
                new Vector4(4,8,0,3),new Vector4(6,8,0,3),new Vector4(4,9,0,3)};
            type.GetMethod("StyleFace",flags).Invoke(effects,new object[]{filter,triangle,new[]{0,1,2},uv,Vector3.zero,3,15});
            var actual=new System.Collections.Generic.List<Vector4>();
            filter.sharedMesh.GetUVs(0,actual);
            Assert.AreEqual(72,actual.Count);
            Assert.Less(Vector4.Distance((uv[0]+uv[1]+uv[2])/3,actual[0]),.0001f);
            foreach (var v in actual)
            {
                Assert.That(v.x,Is.InRange(4,6));
                Assert.That(v.y,Is.InRange(8,9.13));
                Assert.AreEqual(3,v.w);
            }
        }
        finally
        {
            type.GetMethod("Dispose",flags|System.Reflection.BindingFlags.Public)?.Invoke(effects,null);
            Object.DestroyImmediate(root);
        }
    }

    [Test] public void ArenaAndAimRejectPitAndInvalidVectors()
    {
        Assert.IsFalse(StarMatchState.InArena(Vector3.zero));
        Assert.IsTrue(StarMatchState.InArena(Vector3.forward*144));
        Assert.IsFalse(StarMatchState.InArena(Vector3.forward*240));
        Assert.IsFalse(StarMatchState.InArena(new Vector3(-97,-12.62f,36)));
        Assert.IsTrue(StarMatchState.InArena(new Vector3(0,-3,101)));
        Assert.IsTrue(StarMatchState.InArena(new Vector3(0,12,187)));
        Assert.IsTrue(StarMatchState.InArena(new Vector3(0,75,187)));
        Assert.IsFalse(StarMatchState.InArena(new Vector3(0,75.01f,187)));
        Assert.IsTrue(StarMatchState.InArena(new Vector3(0,5,187)));
        Assert.IsFalse(StarMatchState.InArena(new Vector3(0,4.99f,187)));
        Assert.IsFalse(StarMatchState.ValidAim(new Vector3(float.NaN,0,0)));
        Assert.IsFalse(StarMatchState.ValidAim(Vector3.positiveInfinity));
        Assert.IsTrue(StarMatchState.ValidAim(Vector3.up));
    }
}

public static partial class ColiseumPlayScenarios
{
    public static IEnumerator BlasterTracksOnlyCurrentCarrier()
    {
        yield return StartHost(liveCombat:true);
        var match=BoundaryMatchController.Instance;
        yield return Until(()=>match.Stars.active,"Waiting for star",4);
        var owner=rider.GetComponent<BoundaryPlayerState>();
        Assert.IsTrue(BoundaryPlayerState.TryGetOpponent(owner,out var rival));
        var camera=rider.GetComponentInChildren<Cam>(true).GameplayCamera;
        bool Visible(BoundaryPlayerState fighter)
        {
            var bow=fighter.transform.Find("Solar blaster");
            return bow && bow.gameObject.activeInHierarchy;
        }
        void Check(bool local,bool remote)
        {
            Assert.AreEqual(local,Visible(owner),"Local blaster");
            Assert.AreEqual(remote,Visible(rival),"Other fighter's blaster");
            var arms=camera.GetComponent<FirstPersonArmPresentation>();
            if(local) Assert.IsNotNull(arms);
            if(arms) Assert.AreEqual(local,typeof(FirstPersonArmPresentation).GetField("starActive",PrivateInstance).GetValue(arms),
                "First-person arm override did not follow possession");
        }
        void Catch(BoundaryPlayerState fighter)
        {
            var body=fighter.GetComponent<Rigidbody>();
            body.position=fighter.transform.position=match.Stars.ball;
            body.linearVelocity=Vector3.zero;
            Physics.SyncTransforms();
            Assert.IsTrue((bool)Server(match,"ServerStarAction",fighter,false,Vector3.forward,false));
        }

        Check(false,false);
        Catch(owner);
        yield return null;
        Check(true,false);
        var view=Object.FindFirstObjectByType<DysonObjectiveView>();
        view.enabled=false;
        Check(false,false);
        view.enabled=true;
        yield return null;
        Check(true,false);
        Assert.IsTrue((bool)Server(match,"ServerStarAction",owner,true,Vector3.up,false));
        yield return null;
        Check(false,false);
        Catch(rival);
        yield return null;
        Check(false,true);
        Assert.IsTrue((bool)Server(match,"ServerStarAction",rival,true,Vector3.up,false));
        yield return null;
        Check(false,false);
        yield return new WaitForSeconds(.8f);
        Check(false,false);
    }

    public static IEnumerator StarBowCatchDrawAndReturn()
    {
        yield return StartHost(liveCombat:true);
        var match = BoundaryMatchController.Instance;
        yield return Until(() => match.Stars.active, "Waiting for star", 4);
        var owner = rider.GetComponent<BoundaryPlayerState>();
        Assert.IsTrue(BoundaryPlayerState.TryGetOpponent(owner,out var defender));
        var eye = rider.GetComponentInChildren<Cam>(true).GameplayCamera;
        int priorSound = -1;
        for (int shot = 0; shot < 10; shot++)
        {
            rider.rb.position = rider.transform.position = match.Stars.ball;
            rider.rb.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();
            Assert.IsTrue((bool)Server(match,"ServerStarAction",owner,false,Vector3.forward,false), $"Catch {shot}: carrier={match.Stars.carrier}, active={match.Stars.active}, respawning={owner.Respawning}, distance={Vector3.Distance(owner.transform.position,match.Stars.ball)}");
            Place(rider, ColiseumGeometry.Polar(165f,188f,14f));
            float duration = shot == 1 ? .575f : shot == 2 ? 1.2f : shot == 3 ? .8f : .02f;
            Server(match,"StartStarCharge",owner);
            Assert.Greater(match.Stars.chargeStarted,0);
            double began = match.Stars.chargeStarted;
            yield return Until(() => match.NetworkTime-began >= duration,"Draw timeline",4);
            if (shot == 3)
            {
                Server(match,"CancelStarCharge",defender);
                Assert.Greater(match.Stars.chargeStarted,0,"Another fighter canceled the carrier's draw");
                Server(match,"CancelStarCharge",owner);
                Assert.AreEqual(0,match.Stars.chargeStarted);
                yield return new WaitForSeconds(.26f);
                Assert.IsTrue(match.CarryingStar(owner));
                Server(match,"StartStarCharge",owner);
            }
            Assert.IsTrue((bool)Server(match,"ServerStarAction",owner,true,eye.transform.forward,false));
            Assert.IsFalse(match.CarryingStar(owner));
            Assert.AreEqual(0,match.Stars.chargeStarted);
            var gun = rider.transform.Find("Solar blaster").GetComponent("StarBowView");
            int sound = (int)gun.GetType().GetField("lastShot",PrivateInstance).GetValue(gun);
            Assert.That(sound,Is.InRange(0,3));
            Assert.AreNotEqual(priorSound,sound,"Consecutive shots repeated their discharge sample");
            priorSound = sound;
            double launched = match.NetworkTime;
            yield return Until(() => match.NetworkTime-launched >= 1.01,"Release lock",3);
        }
        yield return null;
    }

    public static IEnumerator EquippedSkinColorsTheBlockArmsAndBow()
    {
        yield return StartHost(liveCombat:true);
        var match = BoundaryMatchController.Instance;
        var owner = rider.GetComponent<BoundaryPlayerState>();
        var kit = rider.GetComponent<PlayerAbilities>();
        yield return Until(() => match.Stars.active,"Waiting for star",4);
        rider.rb.position = rider.transform.position = match.Stars.ball;
        Physics.SyncTransforms();
        Assert.IsTrue((bool)Server(match,"ServerStarAction",owner,false,Vector3.forward,false));
        var finishes = new System.Collections.Generic.HashSet<Mesh>();
        foreach (string skin in new[] { "beard","turtle","sun_ducker","stripes" })
        {
            kit.ConfigurePracticeDummySkin(skin);
            yield return null;
            yield return null;
            var bow = rider.transform.Find("Solar blaster");
            Assert.IsNotNull(bow);
            var forearm = bow.Find("Trigger forearm");
            Assert.IsNotNull(forearm);
            Assert.AreEqual("Cube",forearm.GetComponent<MeshFilter>().sharedMesh.name);
            Assert.IsNull(bow.Find("Trigger upper arm"));
            Assert.IsNull(bow.Find("Support upper arm"));
            Assert.IsFalse(bow.Find("Support forearm").gameObject.activeSelf);
            Assert.IsTrue(bow.Find("Fire switch").gameObject.activeSelf);
            var material = forearm.GetComponent<MeshRenderer>().sharedMaterial;
            if (skin == "stripes") Assert.AreSame(SkinAssetCatalog.Load().stripesBodyMaterial.mainTexture,material.mainTexture);
            if (skin == "turtle") Assert.Greater(material.color.g,material.color.r);
            if (skin == "sun_ducker") Assert.AreEqual(Color.black,material.color);
            if (skin == "beard") Assert.AreEqual(Color.white,material.color);
            Assert.IsTrue(finishes.Add(bow.Find("Receiver").GetComponentInChildren<MeshFilter>().sharedMesh),"Duplicate bow finish: "+skin);
        }
    }

    public static IEnumerator DamageFumblesStarAwayFromImpact()
    {
        yield return StartHost(liveCombat:true);
        var match = BoundaryMatchController.Instance;
        var carrier = rider.GetComponent<BoundaryPlayerState>();
        yield return Until(() => match.Stars.active && !carrier.IsServerInvulnerable, "Waiting for vulnerable carrier", 6);
        Assert.IsTrue(BoundaryPlayerState.TryGetOpponent(carrier, out var attacker));
        rider.rb.position = rider.transform.position = match.Stars.ball;
        Physics.SyncTransforms();
        Assert.IsTrue((bool)Server(match, "ServerStarAction", carrier, false, Vector3.forward, false));
        rider.rb.position = rider.transform.position = new Vector3(0,65,144);
        Physics.SyncTransforms();
        yield return null;
        var bow=rider.transform.Find("Solar blaster");
        Assert.IsTrue(bow && bow.gameObject.activeInHierarchy);
        Vector3 incoming = -carrier.transform.forward;
        var hit = typeof(BoundaryPlayerState).GetMethod("ServerTryApplyCityHit", PrivateInstance,
            null, new[] { typeof(BoundaryPlayerState), typeof(float), typeof(Vector3) }, null);
        Assert.IsTrue((bool)hit.Invoke(carrier, new object[] { attacker, 3f, incoming * 8f }));
        Assert.IsFalse(match.CarryingStar(carrier));
        var velocity = (Vector3)typeof(BoundaryMatchController).GetField("ballVelocity",PrivateInstance).GetValue(match);
        Assert.Less(Vector3.Distance(incoming * 10f, velocity), .001f);
        yield return null;
        Assert.IsFalse(bow.gameObject.activeInHierarchy,"Fumble left blaster equipped");
    }

    public static IEnumerator MovingStarRelease()
    {
        yield return StartHost(liveCombat:true);
        var match = BoundaryMatchController.Instance;
        var owner = rider.GetComponent<BoundaryPlayerState>();
        yield return Until(() => match.Stars.active, "Waiting for star", 4);
        rider.rb.position = rider.transform.position = match.Stars.ball;
        Physics.SyncTransforms();
        Assert.IsTrue((bool)Server(match,"ServerStarAction",owner,false,Vector3.forward,false));
        rider.rb.position = rider.transform.position = new Vector3(0,65,144);
        rider.rb.linearVelocity = Vector3.right * 25f;
        Physics.SyncTransforms();
        Server(rider.GetComponent<PlayerAbilities>(), "StarButton", true, new Vector3(0,-.6f,.8f), false);
        Assert.IsFalse(match.CarryingStar(owner));
        var velocity = (Vector3)typeof(BoundaryMatchController).GetField("ballVelocity",PrivateInstance).GetValue(match);
        // 25 units/s along (0, -.6, .8), plus 20% of the lateral carrier velocity.
        Assert.Less(Vector3.Distance(new Vector3(5,-15,20), velocity), .001f,
            "The shot must inherit lateral velocity on the frame Fire is released.");
        var launch = match.Stars.ball;
        yield return new WaitForFixedUpdate();
        yield return new WaitForFixedUpdate();
        Assert.Greater(match.Stars.ball.x, launch.x);
        Assert.Greater(match.Stars.ball.z, launch.z);
    }

    public static IEnumerator PointBlankStarRebounds()
    {
        yield return StartHost(liveCombat:true);
        var match = BoundaryMatchController.Instance;
        var owner = rider.GetComponent<BoundaryPlayerState>();
        yield return Until(() => match.Stars.active, "Waiting for star", 4);
        rider.rb.position = rider.transform.position = match.Stars.ball;
        Physics.SyncTransforms();
        Assert.IsTrue((bool)Server(match,"ServerStarAction",owner,false,Vector3.forward,false));
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            Vector3 origin = new Vector3(0,65,144);
            wall.layer = 3;
            wall.transform.position = origin + Vector3.right;
            wall.transform.localScale = new Vector3(1,8,8);
            rider.rb.position = rider.transform.position = origin;
            rider.rb.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();
            Server(rider.GetComponent<PlayerAbilities>(), "StarButton", true, Vector3.right, false);
            Assert.IsFalse(match.CarryingStar(owner), "Host fire releases in the input frame");
            float releaseX = match.Stars.ball.x;
            Assert.LessOrEqual(releaseX + StarMatchState.BallRadius, origin.x + .501f);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.Less(match.Stars.ball.x, releaseX - .1f, "Rebound must move away from the wall");
        }
        finally { Object.Destroy(wall); }
    }

    public static IEnumerator SolarBlasterCarriesBeyondOneStationDiameter()
    {
        yield return StartHost(liveCombat:true);
        var match=BoundaryMatchController.Instance;
        var owner=rider.GetComponent<BoundaryPlayerState>();
        yield return Until(() => match.Stars.active,"Waiting for star",4);
        rider.rb.position=rider.transform.position=match.Stars.ball;
        Physics.SyncTransforms();
        Assert.IsTrue((bool)Server(match,"ServerStarAction",owner,false,Vector3.forward,false));
        var deck=GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            deck.layer=3;
            deck.transform.position=new Vector3(8,73,144);
            deck.transform.localScale=new Vector3(80,.5f,10);
            Place(rider,deck.transform.position+new Vector3(39,.25f,0));
            Server(match,"StartStarCharge",owner);
            yield return Until(() => match.NetworkTime-match.Stars.chargeStarted >= StarMatchState.ChargeSeconds,"Charge",3);
            Vector3 origin=rider.transform.position;
            Assert.IsTrue((bool)Server(match,"ServerStarAction",owner,true,Vector3.right,false));
            float oldLimit = 2f * ColiseumLandmarks.StationRadius;
            yield return Until(() => match.Stars.ball.x > origin.x + oldLimit,
                "Shot did not cross the former range limit", 3);
            float crossedAt = match.Stars.ball.x;
            yield return Until(() => match.Stars.ball.x > crossedAt + 5f,
                "Shot lost forward momentum after crossing the former limit", 1);
        }
        finally { Object.Destroy(deck); }
    }

    public static IEnumerator MissedBowShotBouncesOnce()
    {
        yield return StartHost(liveCombat:true);
        var match = BoundaryMatchController.Instance;
        var owner = rider.GetComponent<BoundaryPlayerState>();
        yield return Until(() => match.Stars.active,"Waiting for star",4);
        rider.rb.position = rider.transform.position = match.Stars.ball;
        Physics.SyncTransforms();
        Assert.IsTrue((bool)Server(match,"ServerStarAction",owner,false,Vector3.forward,false));
        var deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            deck.layer = 3;
            deck.transform.position = new Vector3(0,54,144);
            deck.transform.localScale = new Vector3(16,.5f,16);
            Place(rider,deck.transform.position+Vector3.up*.25f);
            Server(match,"StartStarCharge",owner);
            Assert.IsTrue((bool)Server(match,"ServerStarAction",owner,true,Vector3.up,false));
            float previous = match.Stars.ball.y;
            bool descending = false;
            int rebounds = 0;
            for (int tick=0;tick<300;tick++)
            {
                yield return new WaitForFixedUpdate();
                float height = match.Stars.ball.y;
                if (height < previous-.002f) descending = true;
                if (descending && height > previous+.002f) { rebounds++; descending = false; }
                previous = height;
            }
            Assert.AreEqual(1,rebounds);
            Assert.That(previous,Is.EqualTo(deck.transform.position.y+.25f+StarMatchState.BallRadius).Within(.08f));
            rider.rb.position = rider.transform.position = match.Stars.ball;
            Physics.SyncTransforms();
            Assert.IsTrue((bool)Server(match,"ServerStarAction",owner,false,Vector3.forward,false));
        }
        finally { Object.Destroy(deck); }
    }

    public static IEnumerator KeyboardGrabsAndThrowsStarBall()
    {
        yield return StartHost(liveCombat: true);
        var match = BoundaryMatchController.Instance;
        yield return Until(() => match.Stars.active, "No objective spawn", 4);
        var state = rider.GetComponent<BoundaryPlayerState>();
        var settings = UnityEngine.InputSystem.InputSystem.settings;
        var oldBackground = settings.backgroundBehavior;
        var oldFocus = settings.editorInputBehaviorInPlayMode;
        settings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
        settings.editorInputBehaviorInPlayMode = UnityEngine.InputSystem.InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
        UnityEngine.InputSystem.InputSystem.EnableDevice(keyboard);
        try
        {
            void SetKey(bool down)
            {
                var keys = down
                    ? new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.T)
                    : new UnityEngine.InputSystem.LowLevel.KeyboardState();
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, keys);
            }

            Place(rider, match.Stars.ball + Vector3.forward * 2f);
            SetKey(true);
            yield return Until(() => match.CarryingStar(state), "Pressing T did not grab the Star Ball", 2);
            SetKey(false);
            yield return null;
            yield return null;
            Assert.IsTrue(match.CarryingStar(state), "Releasing the grab press should keep the ball.");

            SetKey(true);
            yield return null;
            yield return null;
            Assert.IsTrue(match.CarryingStar(state));
            SetKey(false);
            yield return Until(() => !match.CarryingStar(state), "Releasing T did not fire", 2);

        }
        finally
        {
            UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
            settings.editorInputBehaviorInPlayMode = oldFocus;
            settings.backgroundBehavior = oldBackground;
        }
    }

    public static IEnumerator RiftRooftopsRelocate()
    {
        yield return StartHost(liveCombat:true, rift:true);
        var match = BoundaryMatchController.Instance;
        yield return Until(() => match.Rings.active, "No Rift site", 5f);
        Object.FindFirstObjectByType<BoundaryCpuController>().enabled = false;
        var field = typeof(BoundaryMatchController).GetField("ringRoof", PrivateInstance);
        var sites = new System.Collections.Generic.HashSet<Vector3>();
        for (int group = 0; group < 4; group++)
        {
            int roofs = 0;
            for (int i = 0; i < 5; i++)
            {
                if (group != 0 || i != 0) Server(match, "AnnounceRing", match.NetworkTime, false);
                Assert.IsTrue(sites.Add(match.Rings.site), "Repeated site");
                if (!(field.GetValue(match) is Collider roof)) continue;
                roofs++;
                Assert.IsTrue(Physics.Raycast(match.Rings.site, Vector3.down, out var floor, 2f, Ground));
                Assert.AreSame(roof, floor.collider);
                Assert.Greater(floor.point.y, 20f);
            }
            Assert.AreEqual(2, roofs);
        }
        var city = CityFractureWorld.InScene(match.gameObject.scene);
        for (int i = 0; i < 5 && !((Collider)field.GetValue(match)); i++)
            Server(match, "AnnounceRing", match.NetworkTime, false);
        foreach (bool open in new[] { false, true })
        {
            var before = match.Rings;
            var support = (Collider)field.GetValue(match);
            Assert.IsTrue(support);
            if (open)
            {
                before.opensAt = match.NetworkTime;
                typeof(BoundaryMatchController).GetField("rings", PrivateInstance).SetValue(match, before);
                Place(rider, before.site - Vector3.up * 1.35f);
            }
            Server(city, "SurgeMagnetar", before.site, before.site + Vector3.up, 14f);
            yield return Until(() => match.Rings.sequence > before.sequence, "Broken roof kept its ring", 2f);
            Assert.IsFalse(support && support.enabled && support.gameObject.activeInHierarchy);
            Assert.AreNotEqual(before.site, match.Rings.site);
            Assert.IsTrue((Collider)field.GetValue(match));
            Assert.Greater(match.Rings.opensAt, match.NetworkTime);
            Assert.Zero(match.Rings.Cyan);
        }
    }

    public static IEnumerator DysonFallsAndRelocates()
    {
        yield return StartHost(liveCombat:true);
        var match = BoundaryMatchController.Instance;
        yield return Until(() => match.Stars.active, "No Dyson", 5f);
        Object.FindFirstObjectByType<BoundaryCpuController>().enabled = false;
        bool OnDistrictRoof()
        {
            foreach (var top in ColiseumUndercity.DistrictRoofs)
                if ((match.Stars.ship - top - Vector3.up * 4.96f).sqrMagnitude < .04f) return true;
            return false;
        }
        for (int i = 0; i < 40 && !OnDistrictRoof(); i++) Server(match, "SpawnStars");
        Assert.IsTrue(OnDistrictRoof());
        var start = match.Stars;
        Server(CityFractureWorld.InScene(match.gameObject.scene), "SurgeMagnetar",
            start.ship, start.ship + Vector3.up, 16f);
        yield return Until(() => match.Stars.ship.y < start.ship.y - .45f, "Dyson did not fall", 2f);
        Assert.Less(start.ship.y - match.Stars.ship.y, 2f);
        // Place a lower ledge in the gap, then break that support too.
        var ledge = new GameObject("Lower Dyson landing") { layer = 3 };
        try
        {
            ledge.transform.position = match.Stars.ship - Vector3.up * 6f;
            var surface = ledge.AddComponent<BoxCollider>();
            surface.size = new Vector3(14f, 1f, 14f);
            Physics.SyncTransforms();
            var support = typeof(BoundaryMatchController).GetField("dysonSupport", PrivateInstance);
            yield return Until(() => ReferenceEquals(support.GetValue(match), surface), "Dyson missed lower ledge", 2f);
            float resting = match.Stars.ship.y;
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(resting, match.Stars.ship.y, .001f);
            surface.enabled = false;
            yield return Until(() => match.Stars.ship.y < resting, "Second fall did not start", 2f);
        }
        finally { Object.Destroy(ledge); }
        var nearVoid = match.Stars;
        nearVoid.ship.y = StarMatchState.LowerLimitAt(nearVoid.ship) + 6f;
        nearVoid.cyanScore = 1;
        nearVoid.carrier = 1;
        nearVoid.bubble = false;
        typeof(BoundaryMatchController).GetField("round", PrivateInstance).SetValue(match, nearVoid);
        yield return Until(() => match.Stars.ship.y > 20f, "Dyson did not relocate", 2f);
        Assert.Greater(Vector3.ProjectOnPlane(match.Stars.ship - start.ship, Vector3.up).magnitude, 15f);
        Assert.AreEqual(1, match.Stars.cyanScore);
        Assert.Zero(match.Stars.orangeScore);
        Assert.AreEqual(1, match.Stars.carrier);
        Assert.IsFalse(match.Stars.energized);
    }

    public static IEnumerator DysonSpawnsOnDistantRoofsAtDifferentHeights()
    {
        yield return StartHost(liveCombat: true);
        var match = BoundaryMatchController.Instance;
        yield return Until(() => match.Stars.active, "No scoring ship", 4f);
        Vector3 station = match.Stars.ball;
        Vector3 previous = default;
        bool selectedNewRoof = false;
        for (int round = 0; round < 24; round++)
        {
            Vector3 ship = match.Stars.ship;
            Assert.That(Vector3.ProjectOnPlane(ship - station, Vector3.up).magnitude, Is.GreaterThanOrEqualTo(140f));
            Assert.IsTrue(StarMatchState.InArena(ship));
            Assert.IsTrue(Physics.Raycast(ship, Vector3.down, out var roof, 6f, 1 << 3,
                QueryTriggerInteraction.Ignore));
            Assert.That(roof.point.y, Is.GreaterThanOrEqualTo(20f));
            if (round > 0)
            {
                Assert.That(Vector3.ProjectOnPlane(ship - previous, Vector3.up).magnitude, Is.GreaterThanOrEqualTo(55f));
                Assert.That(Mathf.Abs(ship.y - previous.y), Is.GreaterThanOrEqualTo(8f));
            }
            foreach (Vector3 center in ColiseumUndercity.DistrictRoofs)
                if ((roof.point - center).sqrMagnitude < .04f) selectedNewRoof = true;
            previous = ship;
            Server(match, "SpawnStars");
        }
        Assert.IsTrue(selectedNewRoof, "The Dyson never selected a new district rooftop.");
    }

    public static IEnumerator StarBallRound() => PlayStarBallRound("beard");
    public static IEnumerator StripesWinsFromDyson() => PlayStarBallRound("stripes");
    public static IEnumerator BurponautWinsInArena() => PlayStarBallRound("burponaut");
    public static IEnumerator FlipshredWinsInArena() => PlayStarBallRound("flipshred");
    public static IEnumerator SolmoltWinsInArena() => PlayStarBallRound("solmolt");

    public static IEnumerator TurtleWinsInArena() => PlayStarBallRound("turtle");
    public static IEnumerator SunDuckerWinsInArena() => PlayStarBallRound("sun_ducker");

    public static IEnumerator TeamVictorySplitScreen()
    {
        using var viewport = new PhoneViewport(1950, 900);
        yield return StartHost(liveCombat:true);
        var local = typeof(FirebaseManager).GetField("localName",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        var priorName = local.GetValue(null);
        var priorSafe = SafeAreaFitter.SimulatedSafeArea;
        try
        {
            local.SetValue(null,"MidnightMaverick");
            SafeAreaFitter.SimulatedSafeArea = new Rect(84,28,1782,872);
            yield return CheckVictoryPerformers();
        }
        finally
        {
            local.SetValue(null,priorName);
            SafeAreaFitter.SimulatedSafeArea = priorSafe;
        }
    }

    private static IEnumerator CheckVictoryPerformers()
    {
        var (kit, other, secondKit) = ArrangeFighters();
        var second = other.GetComponent<BoundaryPlayerState>();
        var type = typeof(GameManager).Assembly.GetType("VictoryCinematic");
        var begin = type.GetMethod("TryBegin", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var output = System.IO.Path.Combine(Application.dataPath, "../Artifacts/ColiseumCaptures");
        System.IO.Directory.CreateDirectory(output);
        var cpuName = (string)typeof(GameManager).GetProperty("CpuOpponentName",PrivateInstance).GetValue(GameManager.I) ?? "CPU";
        void CheckPlate(Transform film, bool right, string username, params string[] art)
        {
            var plate = (RectTransform)film.Find(right ? "Winner names/Right winner" : "Winner names/Left winner");
            var label = plate.Find("Username").GetComponent<TMPro.TMP_Text>();
            Assert.AreEqual(username,label.text);
            Assert.IsFalse(label.isTextTruncated || label.raycastTarget);
            foreach (var item in art) Assert.IsTrue(plate.Find(item),item);
            Assert.AreEqual(2 + art.Length,plate.childCount,"Unexpected cosmetics");
            var corners = new Vector3[4];
            plate.GetWorldCorners(corners);
            var safe = SafeAreaFitter.SimulatedSafeArea.Value;
            Assert.That(corners[0].x,Is.GreaterThan(safe.xMin));
            Assert.That(corners[2].x,Is.LessThan(safe.xMax));
            Assert.That(corners[2].y,Is.LessThan(safe.yMax));
            Assert.That(corners[0].y,Is.GreaterThan(Screen.height * .88f));
            if (right) Assert.Greater(corners[0].x,Screen.width * .7f);
            else Assert.Less(corners[2].x,Screen.width * .3f);
        }
        var solo = (MonoBehaviour)begin.Invoke(null,new object[]{GameManager.I.transform,"beard","Menu",other.transform,null});
        yield return null;
        CheckPlate(solo.transform,false,cpuName,"EZ Cup");
        Assert.IsNull(solo.transform.Find("Winner names/Right winner"));
        Server(solo,"Cancel");
        yield return null;

        void Dress(Transform actor, string banner, string emote)
        {
            var look = actor.GetComponent<AscentAppearance>() ?? actor.gameObject.AddComponent<AscentAppearance>();
            Server(look,"Apply",AscentCatalog.Load().Find(banner),false);
            Server(look,"Apply",AscentCatalog.Load().Find(emote),false);
        }
        Dress(rider.transform,"road-200","road-150");
        Dress(other.transform,"banner-1","emote-2");
        foreach (var pair in new[] { ("burponaut", "solmolt"), ("flipshred", "sun_ducker"), ("nova", "ember"), ("turtle", "stripes") })
        {
            Server(kit,"ApplySkinVisual",pair.Item1);
            Server(secondKit,"ApplySkinVisual",pair.Item2);
            yield return null;
            var args = new object[] { GameManager.I.transform, pair.Item1, "Menu", rider.transform, second };
            var film = (MonoBehaviour)begin.Invoke(null,args);
            Assert.IsTrue(film);
            Assert.IsNull(begin.Invoke(null,args), "Duplicate results started a second film");
            var views = film.GetComponentsInChildren<UnityEngine.UI.RawImage>();
            Assert.AreEqual(2,views.Length);
            Assert.AreEqual(new Vector2(.5f,1),views[0].rectTransform.anchorMax);
            Assert.AreEqual(new Vector2(.5f,0),views[1].rectTransform.anchorMin);
            Assert.AreNotSame(views[0].texture,views[1].texture);
            var left = film.transform.Find("Left winner");
            var right = film.transform.Find("Right winner");
            Assert.IsFalse(left.GetComponent<AudioSource>().ignoreListenerVolume);
            Assert.IsFalse(right.GetComponent<AudioSource>().ignoreListenerVolume);
            var rightProp = right.GetComponentInChildren<Renderer>();
            var leftCamera = left.GetComponentInChildren<Camera>();
            Assert.AreEqual(0,leftCamera.cullingMask & (1 << rightProp.gameObject.layer));
            Assert.AreEqual(views[0].texture.width / (float)views[0].texture.height, leftCamera.aspect, .001f);
            yield return new WaitForSecondsRealtime(pair.Item1 == "turtle" ? 1.1f : 2.5f);
            yield return new WaitForEndOfFrame();
            CheckPlate(film.transform,false,"MidnightMaverick","Ascent Skyline banner","Ascent Wave emote");
            CheckPlate(film.transform,true,cpuName,"Ascent Nova Banner","Ascent Solar Emote");
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output, "team-victory-"+pair.Item1+".png"));
            if (pair.Item1 == "turtle")
            {
                Assert.IsTrue(left.Find("Winner pose") && right.Find("Stripes diver"));
                var body = left.Find("Winner pose").GetComponentInChildren<Renderer>();
                var center = leftCamera.WorldToViewportPoint(body.bounds.center);
                Assert.That(center.y, Is.InRange(.15f,.85f), "Turtle jumped out of the frame");
                yield return new WaitForSecondsRealtime(3f);
                Assert.IsTrue(views[0].enabled && views[1].enabled, "The shorter dance ended both shots early");
                Assert.IsTrue(film.transform.Find("Winner names").gameObject.activeInHierarchy);
                yield return Until(() => !views[0].enabled && !views[1].enabled, "Shared victory fade never ended", 5);
                Assert.IsFalse(film.transform.Find("Winner names").gameObject.activeInHierarchy);
                foreach (var lens in film.GetComponentsInChildren<Camera>()) Assert.IsFalse(lens.enabled);
            }
            Server(film,"Cancel");
            yield return null;
            Assert.IsFalse(film);
            Assert.IsFalse(leftCamera);
        }
        Server(kit,"ApplySkinVisual","beard");
        Server(rider.GetComponent<AscentAppearance>(),"Apply",AscentCatalog.Load().Find("pose-1"),false);
        yield return null;
        var pose = (MonoBehaviour)begin.Invoke(null,new object[]{GameManager.I.transform,"beard","Menu",rider.transform,null});
        yield return new WaitForSecondsRealtime(1.2f);
        CheckPlate(pose.transform,false,"MidnightMaverick","Ascent Skyline banner","Ascent Wave emote");
        Assert.IsNull(pose.transform.Find("Winner names/Right winner"));
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output, "solo-victory.png"));
        yield return new WaitForEndOfFrame();
        Server(pose,"Cancel");
        yield return null;
    }

    private static IEnumerator PlayStarBallRound(string skin)
    {
        yield return StartHost(liveCombat:true);
        var match = BoundaryMatchController.Instance;
        yield return Until(()=>match.Stars.active,"No objective spawn",4);
        Assert.IsTrue(StarMatchState.InArena(match.Stars.ship) && StarMatchState.InArena(match.Stars.ball));
        Assert.Greater(Vector3.Distance(match.Stars.ball,match.Stars.ship),29);
        var stationSpawn=match.Stars.ball;
        var state = rider.GetComponent<BoundaryPlayerState>();
        var kit = rider.GetComponent<PlayerAbilities>();
        Server(kit,"ApplySkinVisual",skin);
        int WingStage() => (int)typeof(PlayerAbilities).GetProperty("SolmoltStage",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(kit);
        if (skin == "solmolt") Assert.AreEqual(0, WingStage());
        Assert.IsTrue(BoundaryPlayerState.TryGetOpponent(state,out var rival));
        bool Act(bool throwing,Vector3 aim) => (bool)Server(match,"ServerStarAction",state,throwing,aim,false);
        void At(Vector3 center)
        {
            rider.rb.position=rider.transform.position=center;
            rider.rb.linearVelocity=Vector3.zero;
            Physics.SyncTransforms();
        }
        At(match.Stars.ball + Vector3.forward * (StarMatchState.PickupRadius + .1f));
        Assert.IsFalse(Act(false,Vector3.forward));
        At(match.Stars.ball + Vector3.forward * (StarMatchState.PickupRadius - .1f));
        Assert.IsTrue(Act(false,Vector3.forward));
        Assert.IsTrue(match.CarryingStar(state) && kit.CityCastLocked);
        if (skin == "solmolt")
        {
            yield return null;
            Assert.AreEqual(1, WingStage());
        }
        var enemyBody=rival.GetComponent<PlayerMovement>();
        enemyBody.rb.position=enemyBody.transform.position=match.Stars.ball;
        Physics.SyncTransforms();
        Assert.IsFalse((bool)Server(match,"ServerStarAction",rival,false,Vector3.forward,false));
        Assert.IsFalse(Act(true,new Vector3(float.NaN,0,0)));
        Assert.IsTrue(Act(true,Vector3.up));
        Assert.IsFalse(kit.CityCastLocked);
        double releasedAt = match.NetworkTime;
        float startY=match.Stars.ball.y;
        yield return new WaitForSeconds(.18f);
        Assert.Greater(match.Stars.ball.y,startY+2);
        var stateField = typeof(BoundaryMatchController).GetField("round",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var beforeVoidCrossing = match.Stars;
        var airborne = beforeVoidCrossing;
        airborne.ball = new Vector3(0f, 24f, 50f);
        stateField.SetValue(match, airborne);
        yield return new WaitForFixedUpdate();
        Assert.IsFalse(match.Stars.bubble, "Crossing above the inner void reset a live ball");
        stateField.SetValue(match, beforeVoidCrossing);
        At(match.Stars.ball);
        Assert.IsFalse(Act(false,Vector3.forward));
        yield return Until(() => match.NetworkTime >= releasedAt + 1, "Throw cooldown", 2);
        At(match.Stars.ball);
        Assert.IsTrue(Act(false,Vector3.forward));
        yield return Until(()=>!state.IsServerInvulnerable,"Spawn protection never ended",4);
        Assert.IsTrue(state.ServerTryApplyCityHit(rival,3));
        Assert.IsFalse(match.CarryingStar(state));
        At(match.Stars.ball);
        Assert.IsFalse(Act(false,Vector3.forward));
        yield return new WaitForSeconds(.6f);
        At(match.Stars.ball);
        Assert.IsFalse(Act(false,Vector3.forward));
        yield return new WaitForSeconds(.42f);
        for (int goal=1;goal<=2;goal++)
        {
            At(match.Stars.ball);
            Assert.IsTrue(Act(false,Vector3.forward));
            Vector3 ship=match.Stars.ship;
            At(ship + Vector3.up * 5 + Vector3.right * 3);
            Assert.IsTrue(Act(true,Vector3.down));
            yield return Until(()=>match.Stars.energized,"Off-center shot missed the Dyson sphere",3);
            Assert.AreEqual(goal,match.Stars.cyanScore+match.Stars.orangeScore);
            if (goal==1)
            {
                yield return Until(()=>!match.Stars.energized,"No restart after first ignition",4);
                if (skin == "solmolt") Assert.AreEqual(2, WingStage());
                Assert.Less(Vector3.Distance(match.Stars.ball,stationSpawn),.01f);
                Assert.IsTrue(match.Stars.bubble);
                Assert.Greater(Vector3.Distance(ship, match.Stars.ship), 19f);
                Assert.Greater(Mathf.Abs(ship.y - match.Stars.ship.y), 3f);
                Assert.Greater(Vector3.Distance(match.Stars.ship,match.Stars.ball),29);
            }
        }
        yield return Until(()=>GameManager.I.State==GameManager.GameState.GameOver,"No result after final zoom",6);
        Assert.AreEqual(GameManager.MatchResult.Win,GameManager.I.lastMatchResult);
        if (skin=="stripes")
        {
            var camera = GameManager.I.GetComponentInChildren<Camera>();
            Assert.IsNotNull(camera);
            Assert.AreEqual("Stripes chase camera",camera.name);
            var actor = camera.transform.parent.Find("Stripes diver");
            yield return new WaitForSecondsRealtime(.40f);
            Assert.That(Vector3.Distance(actor.position,match.Stars.ship),Is.LessThan(8f));
            yield return new WaitForSecondsRealtime(2.4f);
            Assert.That(Vector3.Distance(actor.position,Vector3.up*ColiseumVortex.CoreY),Is.LessThan(52f));
            yield return new WaitForSecondsRealtime(.8f);
            Assert.IsTrue(camera.transform.parent.Find("Core shockwave").GetComponent<LineRenderer>().enabled);
            var towardCore = (Vector3.up*ColiseumVortex.CoreY - actor.position).normalized;
            Assert.Greater(Vector3.Dot(actor.forward,towardCore),.85f);
            foreach (var point in new[] { actor.position, Vector3.up*ColiseumVortex.CoreY })
            {
                Vector3 screen = camera.WorldToViewportPoint(point);
                Assert.That(screen.x,Is.InRange(.05f,.95f));
                Assert.That(screen.y,Is.InRange(.05f,.95f));
                Assert.Greater(screen.z,0f);
            }
            yield return new WaitForSecondsRealtime(2.15f);
            Assert.Less(Vector3.Dot(actor.forward,towardCore),-.4f);
        }
        else if (skin is "burponaut" or "flipshred" or "solmolt")
        {
            var film = GameManager.I.transform.Find("Victory Cinematic");
            Assert.IsNotNull(film);
            Assert.IsNotNull(film.Find("Victory stage/Victory performer/" + skin));
            Assert.AreEqual(2,film.GetComponentsInChildren<Camera>().Length);
            yield return new WaitForSecondsRealtime(.5f);
            Assert.IsTrue(film.GetComponent<AudioSource>().isPlaying,"Missing character sound");
        }
        else if (!Application.isBatchMode)
        {
            var film = GameManager.I.transform.Find("Victory Cinematic");
            Assert.IsNotNull(film);
            var camera = film.GetComponentInChildren<Camera>();
            Assert.IsNotNull(camera.targetTexture);
            Assert.That(Vector3.Distance(film.Find("Winner pose").position,rider.transform.position),Is.LessThan(4f));
            yield return new WaitForSecondsRealtime(2.05f);
            Assert.IsTrue(film.GetComponent<AudioSource>().isPlaying,"Missing timed winner sound");

        }
    }

    public static IEnumerator FirstMenuTutorialWalksThroughLoadoutAndPractice()
    {
        if (Application.isBatchMode) Assert.Ignore("The walkthrough runs against the graphical Menu.");
        using var viewport = new PhoneViewport(2000, 900);
        yield return EnterPracticeMenu();
        yield return Until(() => Screen.width == 2000 && Screen.height == 900, "Tutorial menu viewport", 5);

        Transform main = Object.FindFirstObjectByType<MainMenu>().transform;
        var entry = main.Find("EZ Tutorial Entry/Tutorial")?.GetComponent<UnityEngine.UI.Button>();
        yield return Until(() =>
        {
            entry = main.Find("EZ Tutorial Entry/Tutorial")?.GetComponent<UnityEngine.UI.Button>();
            return entry && entry.isActiveAndEnabled;
        }, "Tutorial button never appeared on Main Menu", 5);

        Rect? previousSafeArea = SafeAreaFitter.SimulatedSafeArea;
        try
        {
            var safe = new Rect(Screen.width * .10f, Screen.height * .09f,
                Screen.width * .8f, Screen.height * .82f);
            SafeAreaFitter.SimulatedSafeArea = safe;
            yield return null;
            Canvas.ForceUpdateCanvases();
            var corners = new Vector3[4];
            Rect Bounds(UnityEngine.UI.Button button)
            {
                ((RectTransform)button.transform).GetWorldCorners(corners);
                return new Rect(corners[0], corners[2] - corners[0]);
            }
            Rect entryBounds = Bounds(entry);
            Assert.That(entryBounds.xMin, Is.GreaterThanOrEqualTo(safe.xMin));
            Assert.That(entryBounds.xMax, Is.LessThanOrEqualTo(safe.xMax));
            Assert.That(entryBounds.yMin, Is.GreaterThanOrEqualTo(safe.yMin));
            Assert.That(entryBounds.yMax, Is.LessThanOrEqualTo(safe.yMax));
            foreach (var button in main.GetComponentsInChildren<UnityEngine.UI.Button>())
                if (button != entry)
                    Assert.IsFalse(entryBounds.Overlaps(Bounds(button)), button.name);
        }
        finally
        {
            SafeAreaFitter.SimulatedSafeArea = previousSafeArea;
        }
        entry.onClick.Invoke();
        var choices = main.parent.Find("EZ First Match/Choices");
        foreach (var id in new[] { "Learn Dyson", "Learn Rift", "Play now", "Back", "Menu tour" })
            Assert.IsTrue(choices.Find(id).GetComponent<UnityEngine.UI.Button>().isActiveAndEnabled, id);
        choices.Find("Back").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        yield return null;
        Assert.IsTrue(main.gameObject.activeInHierarchy);
        entry.onClick.Invoke();
        main.parent.Find("EZ First Match/Choices/Menu tour").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();

        var start = main.parent.Find("StartMenu");
        var abilities = main.parent.Find("AbilitiesMenu");
        var multiplayer = main.parent.Find("MuiltiplayerMenu");
        Assert.IsTrue(start.gameObject.activeInHierarchy);
        start.Find("AbilitiesButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        Assert.IsTrue(abilities.gameObject.activeInHierarchy);
        yield return Until(() => abilities.Find("EZ Cosmic loadout/Tactical abilities/Cards") != null,
            "Tactical slots did not load", 4);

        var selected = LoadoutManager.I.GetSelectedAbilities();
        try
        {
            LoadoutManager.I.Clear();
            var walkthrough = main.parent.Find("EZ Tutorial Walkthrough");
            var next = walkthrough.Find("Tutorial safe area/Continue Tutorial").GetComponent<UnityEngine.UI.Button>();
            void Tap(Transform control)
            {
                var rect = (RectTransform)control;
                var pointer = new PointerEventData(EventSystem.current)
                {
                    position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center))
                };
                var hits = new System.Collections.Generic.List<RaycastResult>();
                Canvas.ForceUpdateCanvases();
                EventSystem.current.RaycastAll(pointer, hits);
                Assert.IsNotEmpty(hits, control.name);
                Assert.AreEqual(control.gameObject,
                    ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject), control.name);
                ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler);
            }

            yield return Until(() => next.isActiveAndEnabled, "Missing base kit Continue button", 3);
            Tap(next.transform);
            yield return null;

            var instructions = walkthrough.Find("Tutorial safe area/Alien transmission/Instructions").GetComponent<TMPro.TMP_Text>();
            StringAssert.Contains("Press Dash", instructions.text);
            StringAssert.Contains("Release to use Slice", instructions.text);
            Tap(next.transform);
            yield return null;
            var card = abilities.Find("EZ Cosmic loadout/Tactical abilities/Cards").GetChild(0);
            Tap(card);
            Assert.AreEqual(1, LoadoutManager.I.GetSelectedAbilities().Length);
            Tap(card);
            Assert.IsEmpty(LoadoutManager.I.GetSelectedAbilities());
            Tap(card);
            var tutorialPick = LoadoutManager.I.GetSelectedAbilities()[0];
            Tap(next.transform);
            yield return null;

            var back = System.Array.Find(abilities.GetComponentsInChildren<UnityEngine.UI.Button>(),
                button => button.name.StartsWith("Back"));
            Assert.NotNull(back);
            back.onClick.Invoke();
            Assert.IsTrue(start.gameObject.activeInHierarchy);
            start.Find("ServerSelectorButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            multiplayer.Find("PracticeButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            var launch = GameObject.Find("Practice Mode/Tutorial")?.GetComponent<UnityEngine.UI.Button>();
            Assert.NotNull(launch, "The existing Practice Tutorial button is still the launch action");
            launch.onClick.Invoke();
            Assert.IsFalse(launch.interactable);
            startedPractice = true;
            yield return Until(() => GameManager.I.State == GameManager.GameState.Playing &&
                BoundaryMatchController.Instance && BoundaryMatchController.Instance.Stars.active,
                "Menu walkthrough did not start the local tutorial", 48);
            CollectionAssert.AreEqual(new[] { tutorialPick }, LoadoutManager.I.GetSelectedAbilities());
        }
        finally
        {
            if (LoadoutManager.I)
            {
                LoadoutManager.I.Clear();
                foreach (var ability in selected) LoadoutManager.I.Toggle(ability);
            }
        }
    }

    public static IEnumerator QuickDysonLessonExplainsLockedAbilities()
    {
        yield return StartHost(liveCombat: true, tutorial: true, quickLesson: true);
        var match = BoundaryMatchController.Instance;
        var owner = rider.GetComponent<BoundaryPlayerState>();
        var coach = GameObject.Find("Guided movement and Star Ball");
        Assert.NotNull(coach);
        bool Shows(string lesson) => System.Array.Exists(coach.GetComponentsInChildren<UnityEngine.UI.Text>(),
            text => text.text.Contains(lesson));
        yield return Until(() => Shows("01 / 05"), "Missing direct lesson", 4);
        var camera = rider.GetComponentInChildren<Cam>(true);
        Server(camera, "UpdateFirstPersonPose", new Vector2(150f, 0f));
        yield return Until(() => Shows("02 / 05"), "Expected movement prompt", 2);
        rider.SetPracticeAutopilot(true);
        rider.SetCpuInput(Vector3.ProjectOnPlane(match.Stars.ship - rider.transform.position, Vector3.up).normalized, false);
        yield return Until(() => Shows("03 / 05"), "Quick tutorial must bypass optional traversal drills", 4);
        rider.SetPracticeAutopilot(false);
        yield return Until(() => StarMatchState.CanReachBall(rider.transform.position, match.Stars.ball),
            "No reachable lesson star", 6);
        Assert.IsTrue((bool)Server(match, "ServerStarAction", owner, false, Vector3.forward, false));
        yield return Until(() => Shows("04 / 05"), "Accepted pickup did not advance", 2);
        var dash = GameObject.Find("Universal Base Kit/Dash").GetComponent<AbilityReleaseButton>();
        var pointer = new PointerEventData(EventSystem.current) { pointerId = 2 };
        dash.OnPointerDown(pointer);
        dash.OnPointerUp(pointer);
        Assert.IsFalse(dash.IsHolding);
        Assert.IsTrue(match.CarryingStar(owner));
        var hint = GameObject.Find("Action feedback").GetComponent<UnityEngine.UI.Text>();
        Assert.AreEqual("Throw the star first", hint.text);
        Assert.IsTrue(BoundaryPlayerState.TryGetOpponent(owner, out var opponent));
        typeof(BoundaryHUD).GetMethod("ActionHint", System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Static).Invoke(null, new object[] {opponent, "Remote", null});
        Assert.AreEqual("Throw the star first", hint.text, "A remote fighter overwrote owner feedback");
        yield return Until(() => !hint.gameObject.activeSelf, "Owner hint did not fade", 3);
        coach.transform.Find("Tutorial safe area/Escape Tutorial").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        yield return Until(() => GameManager.I.State == GameManager.GameState.Menu, "Quick lesson skip failed", 10);
        Assert.IsFalse(GameObject.Find("Guided movement and Star Ball"));
    }

    public static IEnumerator RiftLessonRestartsClockAfterEqualizer()
    {
        yield return StartHost(liveCombat: true, tutorial: true, rift: true);
        var match = BoundaryMatchController.Instance;
        var local = rider.GetComponent<BoundaryPlayerState>();
        yield return Until(() => match.Rings.active, "Rift lesson did not start", 4);
        int seat = match.RingSeat(local);
        Assert.AreEqual(9, match.Rings.Count(seat));
        Assert.AreEqual(9, match.Rings.Count(-seat));
        void PickUp(float offset)
        {
            rider.rb.position = rider.transform.position = match.Rings.site + Vector3.forward * offset;
            rider.rb.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();
        }
        PickUp(3.5f);
        yield return Until(() => match.Rings.leader == seat, "First ring did not start clock", 9);
        double originalEnd = match.Rings.endsAt;
        yield return Until(() => match.Rings.leader == 0 && match.Rings.Count(-seat) == 10,
            "Practice equalizer did not stop clock", 6);
        Assert.Zero(match.Rings.endsAt);
        PickUp(2.2f);
        yield return Until(() => match.Rings.leader == seat && match.Rings.Count(seat) == 11,
            "Second pickup did not restore lead", 7);
        Assert.Greater(match.Rings.endsAt, originalEnd + 3);
        yield return Until(() => match.Rings.winner == seat && GameObject.Find("Replay lesson"),
            "Rift tutorial completion missing", 25);
        Assert.AreEqual(GameManager.MatchResult.None, GameManager.I.lastMatchResult);
        GameObject.Find("Replay lesson").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        yield return Until(() => BoundaryMatchController.Instance && BoundaryMatchController.Instance != match &&
            BoundaryMatchController.Instance.Rings.active, "Lesson replay failed", 48);
        Assert.AreEqual(9, BoundaryMatchController.Instance.Rings.Cyan);
        Assert.AreEqual(9, BoundaryMatchController.Instance.Rings.Orange);
        yield return Until(() => GameObject.Find("Escape Tutorial"), "Missing tutorial exit", 4);
        GameObject.Find("Escape Tutorial").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        yield return Until(() => GameManager.I.State == GameManager.GameState.Menu, "Skip did not restore Home", 10);
    }

    public static IEnumerator StarTutorialCompletesAfterTwoDysonGoals()
    {
        yield return StartHost(liveCombat: true, tutorial: true);
        using var viewport = new PhoneViewport(2000, 900);
        yield return Until(() => Screen.width == 2000 && Screen.height == 900, "Tutorial viewport", 5);
        var match = BoundaryMatchController.Instance;
        var local = rider.GetComponent<BoundaryPlayerState>();
        Assert.IsTrue(BoundaryPlayerState.TryGetOpponent(local, out var opponent));
        string Step() => typeof(BoundaryMatchController)
            .GetProperty("TutorialStep", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .GetValue(match).ToString();
        bool Act(bool throwing, Vector3 aim) =>
            (bool)Server(match, "ServerStarAction", local, throwing, aim, false);
        void Position(Vector3 point)
        {
            rider.rb.position = rider.transform.position = point;
            rider.rb.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();
        }

        yield return Until(() => Step() == "Grapple", "Tutorial did not start", 3);
        var coach = GameObject.Find("Guided movement and Star Ball");
        Assert.NotNull(coach);
        bool Shows(string lesson) => System.Array.Exists(coach.GetComponentsInChildren<UnityEngine.UI.Text>(),
            text => text.text.Contains(lesson));
        yield return Until(() => Shows("01 / 08"), "Missing initial look step", 2);
        var camera = rider.GetComponentInChildren<Cam>(true);
        Server(camera, "UpdateFirstPersonPose", new Vector2(150f, 0f));
        yield return Until(() => Shows("02 / 08"), "Turning the camera did not advance to Move", 2);
        Assert.IsTrue(Shows("left joystick"));
        if (UnityEngine.InputSystem.Keyboard.current != null && !Application.isMobilePlatform)
            Assert.IsTrue(Shows("WASD"));
        Vector3 movementStart = rider.rb.position;
        rider.SetPracticeAutopilot(true);
        Vector3 towardShip = Vector3.ProjectOnPlane(match.Stars.ship - movementStart, Vector3.up).normalized;
        rider.SetCpuInput(towardShip, false);
        yield return Until(() => Shows("03 / 08"), "Walking did not advance to Jump", 3);
        System.IO.Directory.CreateDirectory(EvidenceDir);
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(EvidenceDir, "tutorial-jump-spotlight.png"));
        rider.SetPracticeAutopilot(false);
        Place(rider, Vector3.Lerp(ColiseumSkybridge.InnerGate, ColiseumSkybridge.OuterGate, .5f));
        yield return new WaitForFixedUpdate();
        yield return Until(() => rider.IsStableGrounded && !rider.ColiseumRideActive,
            "Fighter never settled on the bridge for the jump lesson", 2);
        Server(rider, "RequestJump");
        yield return Until(() => Shows("04 / 08"), "Ground jump did not advance to Dash", 2);
        Server(rider.GetComponent<PlayerAbilities>(), "BasePress", AbilityId.Dash);
        yield return Until(() => Shows("05 / 08"), "Dash did not advance to Grapple", 2);
        yield return SamplePhoneFrames("tutorial");
        double lessonStart = match.NetworkTime;
        Server(match, "TutorialGrappleAccepted", opponent);
        Assert.AreEqual("Grapple", Step());
        Server(match, "TutorialGrappleAccepted", local);
        Assert.AreEqual("ChargeThrow", Step());
        Position(match.Stars.ball);
        Assert.IsTrue(Act(false, Vector3.up));
        // Miss above the arena, clear of the Dyson and the void during the pickup lock.
        Position(match.Stars.ship + Vector3.up * 30f);
        Assert.IsTrue(Act(true, Vector3.up));
        Assert.AreEqual("Score", Step());
        double pickupAt = match.NetworkTime + 1.05d; // One-second pickup lock plus one network tick.
        yield return Until(() => match.NetworkTime >= pickupAt, "Pickup cooldown did not expire", 3);
        Assert.IsFalse(match.CarryingStar(opponent));
        Assert.IsTrue(Shows("07 / 08"));
        Position(match.Stars.ball);
        Assert.IsTrue(Act(false, Vector3.up), $"Retry denied: {local.State}, hp {local.CurrentHealth}, carrier {match.Stars.carrier}, position {rider.transform.position}, star {match.Stars.ball}");
        const string unlock = "cosmetics.first_ignition";
        int priorUnlock = PlayerPrefs.GetInt(unlock, -1);
        try
        {
            Position(match.Stars.ship + Vector3.up * 4f);
            Assert.IsTrue(Act(true, Vector3.down));
            yield return Until(() => match.Stars.energized, "First goal did not register", 3);
            Assert.AreEqual("Score", Step());
            Assert.AreEqual(1, match.Stars.cyanScore + match.Stars.orangeScore);
            yield return Until(() => !match.Stars.energized && Shows("08 / 08"), "Missing second goal lesson", 6);
            Assert.IsFalse(Shows("CONGRATULATIONS!"));
            Position(match.Stars.ball);
            Assert.IsTrue(Act(false, Vector3.up));
            Position(match.Stars.ship + Vector3.up * 4f);
            Assert.IsTrue(Act(true, Vector3.down));
            yield return Until(() => Step() == "Complete", "Tutorial did not detect the score", 3);
            yield return Until(() => Shows("CONGRATULATIONS!"), "Missing completion prompt after absorption", 4);
            var hud = coach.GetComponentInParent<BoundaryHUD>();
            var banner = (UnityEngine.UI.Image)typeof(BoundaryHUD)
                .GetField("bannerPanel", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .GetValue(hud);
            Assert.IsFalse(banner.gameObject.activeInHierarchy, "Ignition banner duplicates the tutorial prompt");
            double lessonSeconds = match.NetworkTime - lessonStart;
            Assert.Less(lessonSeconds, 30d);
            System.IO.File.WriteAllText(System.IO.Path.Combine(EvidenceDir, "tutorial-flow-metrics.txt"),
                System.FormattableString.Invariant($"duration_seconds={lessonSeconds:F2} goals={match.Stars.cyanScore + match.Stars.orangeScore}"));
            Assert.AreEqual(2, match.Stars.cyanScore + match.Stars.orangeScore);
            Assert.NotNull(coach.transform.Find("Tutorial safe area/Replay lesson"));
            Assert.NotNull(coach.transform.Find("Tutorial safe area/Practice duel"));
            var feat = typeof(GameManager).GetProperty("HasStarTutorialFeat",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsTrue((bool)feat.GetValue(GameManager.I));
            Assert.AreEqual(1, PlayerPrefs.GetInt(unlock));
            var view = Object.FindFirstObjectByType<DysonObjectiveView>();
            Assert.NotNull(view);
            var trail = view.GetComponentInChildren<TrailRenderer>(true);
            Assert.NotNull(trail);
            yield return Until(() => trail.startColor.b > .95f && trail.startColor.r < .95f,
                "The earned Star Ball trail was not applied", 2);
            var rim = view.transform.Find("Dyson scoring ship/Dyson outer outline").GetComponent<LineRenderer>();
            Assert.That(rim.sharedMaterial.GetColor("_Color").r, Is.EqualTo(.42f).Within(.01f));
            var exit = coach.transform.Find("Tutorial safe area/Escape Tutorial").GetComponent<UnityEngine.UI.Button>();
            exit.onClick.Invoke();
            yield return Until(() => GameManager.I.State == GameManager.GameState.Menu,
                "Exit Tutorial did not return to the menu", 8);
        }
        finally
        {
            if (priorUnlock == -1) PlayerPrefs.DeleteKey(unlock);
            else PlayerPrefs.SetInt(unlock, priorUnlock);
            PlayerPrefs.Save();
        }
    }

    public static IEnumerator DysonTeamPractice() => TeamPracticeRound(false);
    public static IEnumerator RiftTeamPractice() => TeamPracticeRound(true);

    private static IEnumerator TeamPracticeRound(bool rift)
    {
        using var viewport = new PhoneViewport(1530,875);
        yield return StartHost(liveCombat:true,autonomous:true,rift:rift,teams:true);
        var match=BoundaryMatchController.Instance;
        yield return Until(() => rift ? match.Rings.active : match.Stars.active,"Practice objective did not start",6);
        Assert.AreEqual(rift, GameObject.Find("Rift landing") != null);
        Assert.AreEqual(4,GameManager.I.RequiredPlayerObjects);
        Assert.AreEqual(1,PurrNet.NetworkManager.main.playerCount);
        var roster=Object.FindObjectsByType<BoundaryPlayerState>(FindObjectsSortMode.None);
        Assert.AreEqual(4,roster.Length);
        Assert.AreEqual(3,Object.FindObjectsByType<BoundaryCpuController>(FindObjectsSortMode.None).Length);
        var me=rider.GetComponent<BoundaryPlayerState>();
        Assert.Greater(Vector3.Dot(rider.transform.up,Vector3.up),.9999f,"Slanted initial spawn");
        Assert.AreEqual(1,match.RingSeat(me));
        BoundaryPlayerState Seat(int id) => System.Array.Find(roster,p => match.RingSeat(p)==id);
        var friend=Seat(2);
        var rival=Seat(-1);
        Assert.IsTrue(friend && rival && Seat(-2));
        Assert.IsTrue(BoundaryCpuController.TrySpawn(rider));
        Assert.AreEqual(3,Object.FindObjectsByType<BoundaryCpuController>(FindObjectsSortMode.None).Length);
        var output=System.IO.Path.Combine(Application.dataPath,"../Artifacts/ColiseumCaptures");
        foreach (var player in roster)
        {
            Assert.AreEqual(player==me,player.isOwner);
            Assert.AreEqual(player!=me,player.IsCpu);
            Assert.IsTrue(player.GetComponent<PlayerMovement>().HasSimulationAuthority);
            if (player==me) continue;
            Assert.IsFalse(player.hasOwner);
            Assert.IsTrue(BoundaryPlayerState.TryGetOpponent(player,out var target));
            Assert.Less(match.RingSeat(player)*match.RingSeat(target),0);
            foreach(var cam in player.GetComponentsInChildren<Camera>(true)) Assert.IsFalse(cam.enabled);
            foreach(var listener in player.GetComponentsInChildren<AudioListener>(true)) Assert.IsFalse(listener.enabled);
            var movement=player.GetComponent<PlayerMovement>();
            yield return Until(() => movement.moveInput.sqrMagnitude>.01f,"Missing CPU movement "+match.RingSeat(player),5);
            player.GetComponent<BoundaryCpuController>().enabled=false;
            movement.SetCpuInput(Vector3.zero,false);
        }
        yield return Until(() => match.PhaseElapsed>2.25f,"Spawn protection did not expire",6);
        if (rift)
        {
            var snapshot = typeof(BoundaryMatchController).GetField("rings", PrivateInstance);
            var original = match.Rings;
            var state = original;
            state.cyan1 = 7;
            state.cyan2 = 3;
            state.orange1 = state.orange2 = 0;
            state.Resolve(match.NetworkTime);
            snapshot.SetValue(match, state);
            yield return null;
            AssertRiftOutline(friend, 1);
            AssertRiftOutline(rival, -1);
            AssertRiftOutline(Seat(-2), -1);
            AssertRiftOutline(me, 0);
            state.Take(2);
            state.Resolve(match.NetworkTime);
            snapshot.SetValue(match, state);
            yield return null;
            AssertRiftOutline(friend, 0);
            AssertRiftOutline(rival, 0);
            snapshot.SetValue(match, original);
        }
        Assert.IsFalse(me.ServerTryApplyCityHit(friend,1),"Friendly fire");
        Server(rider.GetComponent<PlayerAbilities>(),"ApplySkinVisual","beard");
        rider.rb.rotation=rider.transform.rotation=Quaternion.Euler(14,65,42);
        Assert.IsTrue(me.ServerTryApplyCityHit(rival,1000),"Enemy damage");
        Assert.IsTrue(me.Respawning);
        Assert.Greater(Vector3.Dot(rider.transform.up,Vector3.up),.9999f);
        yield return Until(() => me.RespawnRemaining<.55f,"Landing did not start",9);
        var pod=GameObject.Find("Alien rematerializer/Skin reconstruction/Capsule");
        Assert.NotNull(pod,"Skin reconstruction missing");
        Assert.Greater(Vector3.Dot(pod.transform.up,Vector3.up),.9999f,"Slanted rematerialization");
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output,rift ? "rift-return.png" : "dyson-return.png"));
        yield return Until(() => !me.Respawning,"Failed to respawn",3);
        Assert.Greater(Vector3.Dot(rider.transform.up,Vector3.up),.9999f,"Slanted landing");
        yield return new WaitForSecondsRealtime(.45f);
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output,rift ? "rift-team-hud.png" : "dyson-team-hud.png"));
        yield return new WaitForEndOfFrame();
        // Snapshot a genuinely tilted winner with an additional hit flinch on the model.
        Server(rider.GetComponent<PlayerAbilities>(),"ApplySkinVisual","beard");
        rider.transform.rotation=Quaternion.Euler(10,124,42);
        rider.transform.Find("Visual/Tilt").localRotation=Quaternion.Euler(-6,0,12);
        Server(GameManager.I,"EndConfirmedMatch",true,rift ? "Rift Rings (Cyan 11, Orange 10)" : "Dyson ignition (Cyan 2, Orange 1)",me);
        var film=GameManager.I.transform.Find("Victory Cinematic");
        Assert.NotNull(film);
        Assert.AreEqual(2,film.GetComponentsInChildren<UnityEngine.UI.RawImage>().Length);
        var body=film.Find("Left winner/Winner pose/Capsule");
        Assert.NotNull(body);
        Assert.Greater(Vector3.Dot(body.up,Vector3.up),.9999f,"Captured wall lean or hit flinch");
        yield return new WaitForSecondsRealtime(1.2f);
        Assert.Greater(Vector3.Dot(body.up,Vector3.up),.9999f);
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output,"upright-victory.png"));
        yield return Until(() => GameManager.I.State==GameManager.GameState.Menu && !film,"Victory did not return to Menu",18);
        GameManager.I.RequestPlayAgain();
        yield return Until(() => GameManager.I.State==GameManager.GameState.Playing && BoundaryMatchController.Instance &&
            (rift ? BoundaryMatchController.Instance.Rings.active : BoundaryMatchController.Instance.Stars.active),"Practice rematch lost mode",45);
        Assert.AreEqual(rift, GameObject.Find("Rift landing") != null);
        Assert.AreEqual(4,GameManager.I.RequiredPlayerObjects);
        Assert.AreEqual(3,Object.FindObjectsByType<BoundaryCpuController>(FindObjectsSortMode.None).Length);
    }

    public static IEnumerator RiftLandingsSurviveFlare()
    {
        yield return StartHost(liveCombat:true,rift:true);
        var match = BoundaryMatchController.Instance;
        yield return Until(() => match.Rings.active, "No Rift objective", 5);
        var kit = rider.GetComponent<PlayerAbilities>();
        var site = match.Rings.site;
        var top = site - Vector3.up * 1.35f;
        Assert.Greater(match.ServerFracture(CityImpactKind.Hollow, site, Vector3.down, 105, null, 8), 0,
            "The surrounding terrace must still fracture");
        yield return new WaitForSeconds(.5f);
        Assert.IsTrue(Physics.Raycast(site, Vector3.down, out var hit, 2, Ground, QueryTriggerInteraction.Ignore));
        Assert.AreEqual("Rift landing", hit.collider.name);
        Assert.IsTrue(hit.collider.GetComponent<MeshRenderer>().enabled);
        object[] ray = { top + Vector3.up * 3 + Vector3.right * 2, Vector3.down, 5f, null };
        Assert.IsTrue((bool)Server(kit, "GrappleRay", ray));
        Assert.AreSame(hit.collider, ((RaycastHit)ray[3]).collider);
        object[] anchor = { ray[3], false, null, null };
        Assert.IsTrue((bool)Server(kit, "TryResolveGrappleTarget", anchor));
        Assert.IsFalse((bool)anchor[1], "The grapple should attach to a static surface");
        Place(rider, top + Vector3.right * 3.5f);
        yield return Until(() => rider.IsGrounded, "Could not stand on the exposed landing", 2);
        yield return Until(() => match.Rings.Cyan == 1, "Ring unreachable after a flare", 7);
        Assert.IsTrue(hit.collider.enabled && rider.IsGrounded, "Pickup removed the landing");
    }

    private static void AssertRiftOutline(BoundaryPlayerState fighter, int expectedSide)
    {
        var clones = fighter.GetComponentsInChildren<PlayerOutlineCloneMarker>(true);
        Assert.IsNotEmpty(clones);
        var outline = clones[0].GetComponent<Renderer>().sharedMaterial;
        if (expectedSide == 0)
        {
            Assert.Zero(outline.GetFloat("_RiftPixels"));
            Assert.AreEqual(4f, outline.GetFloat("_ZTest"));
            return;
        }
        Assert.IsTrue(System.Array.Exists(clones, clone => clone.gameObject.activeInHierarchy &&
            clone.GetComponent<Renderer>().enabled));
        Assert.AreEqual(8f, outline.GetFloat("_ZTest"));
        Assert.GreaterOrEqual(outline.GetFloat("_RiftPixels"), 2f);
        Color tint = outline.GetColor("_OutlineColor");
        Assert.Greater(expectedSide > 0 ? tint.b : tint.r, 1f);
        Assert.AreEqual(expectedSide > 0, tint.b > tint.r);
    }

    public static IEnumerator RiftVictoryNeedsFullHold()
    {
        yield return StartHost(liveCombat:true, rift:true);
        var match=BoundaryMatchController.Instance;
        yield return Until(()=>match.Rings.active,"No Rift round",5);
        Object.FindFirstObjectByType<BoundaryCpuController>().enabled=false;
        var field=typeof(BoundaryMatchController).GetField("rings",PrivateInstance);
        var state=match.Rings;
        state.cyan1=10;
        state.orange1=9;
        state.Resolve(match.NetworkTime-19.9);
        state.orange1=10;
        state.Resolve(match.NetworkTime);
        state.opensAt=match.NetworkTime+.35;
        field.SetValue(match,state);
        Place(rider,state.site-Vector3.up*1.35f);
        double before=match.NetworkTime;
        yield return Until(()=>match.Rings.leader==1,"No fresh lead after tie",3);
        double deadline=match.Rings.endsAt;
        Assert.GreaterOrEqual(deadline-before,20d);
        Assert.LessOrEqual(deadline-match.NetworkTime,20d);
        yield return Until(()=>
        {
            Assert.AreEqual(deadline,match.Rings.endsAt);
            if (match.NetworkTime<deadline)
            {
                Assert.Zero(match.Rings.winner);
                Assert.AreEqual(GameManager.MatchResult.None,GameManager.I.lastMatchResult);
            }
            return match.Rings.winner!=0;
        },"No victory at the end of the hold",25);
        Assert.AreEqual(1,match.Rings.winner);
        Assert.That(match.NetworkTime-deadline,Is.InRange(0d,.5d));
    }

    public static IEnumerator RiftRingRound()
    {
        using var viewport = new PhoneViewport(1950,900);
        yield return StartHost(liveCombat:true,rift:true);
        var match=BoundaryMatchController.Instance;
        yield return Until(() => match.Rings.active && GameObject.Find("Rift location"),"Rift HUD",5);
        Assert.IsFalse(match.Stars.active);
        Assert.IsNull(GameObject.Find("Grab or throw Star Ball"));
        var owner=rider.GetComponent<BoundaryPlayerState>();
        Assert.AreEqual(1,match.RingSeat(owner));
        Assert.IsTrue(BoundaryPlayerState.TryGetOpponent(owner,out var enemy));
        var bot=enemy.GetComponent<PlayerMovement>();
        var brain=enemy.GetComponent<BoundaryCpuController>();
        var directory=System.IO.Path.Combine(Application.dataPath,"../Artifacts/ColiseumCaptures");
        System.IO.Directory.CreateDirectory(directory);
        IEnumerator CaptureRift(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(directory,name+".png"));
            yield return null;
        }
        void LookAtRing(Vector3 aim)
        {
            var view=rider.GetComponentInChildren<Cam>(true);
            var direction=(aim-view.GameplayCamera.transform.position).normalized;
            typeof(Cam).GetField("yaw",PrivateInstance).SetValue(view,Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg);
            typeof(Cam).GetField("pitch",PrivateInstance).SetValue(view,-Mathf.Asin(direction.y)*Mathf.Rad2Deg);
        }
        var sites=(Vector3[])typeof(BoundaryMatchController).GetField("ringSites",PrivateInstance).GetValue(match);
        foreach (var point in sites)
        {
            Assert.IsTrue(Physics.Raycast(point,Vector3.down,out var floor,2,Ground,QueryTriggerInteraction.Ignore),
                $"Missing deck under {point}");
            Assert.Greater(floor.normal.y,.8f);
            Assert.AreEqual("Rift landing", floor.collider.name);
            Assert.AreEqual("Rift jade alloy", floor.collider.GetComponent<Renderer>().sharedMaterial.name);
            Assert.AreEqual(1.35f, floor.distance, .01f);
            float radius = floor.collider.bounds.extents.x;
            int Contact(float r) => (int)Server(match, "TouchingRing", point, r);
            Place(rider, floor.point + Vector3.forward * (radius - .05f));
            Assert.AreEqual(1, Contact(radius), $"Missed rim at {point}");
            Assert.AreNotEqual(1, Contact(0f), "Loose rings must still require contact");
            Place(rider, floor.point + Vector3.forward * (radius + .05f));
            Assert.AreNotEqual(1, Contact(radius), "Picked up outside the platform");
            Place(rider, floor.point - Vector3.up * 4f);
            Assert.AreNotEqual(1, Contact(radius), "Picked up from underneath");
            Place(rider, floor.point + Vector3.up * 3f);
            Assert.AreNotEqual(1, Contact(radius), "Picked up too high above the platform");
            for (int angle = 0; angle < 360; angle += 45)
            {
                var edge = point + ColiseumGeometry.Polar(angle, 3.35f, 0);
                Assert.IsTrue(Physics.Raycast(edge, Vector3.down, out var support, 2, Ground, QueryTriggerInteraction.Ignore));
                Assert.AreSame(floor.collider, support.collider, $"Blocked or missing landing at {edge}");
            }
            Assert.IsFalse(Physics.CheckSphere(point,1.05f,Ground,QueryTriggerInteraction.Ignore),$"Blocked site {point}");
        }
        var field=typeof(BoundaryMatchController).GetField("rings",PrivateInstance);
        var start=match.Rings;
        AssertRiftOutline(enemy, 0);
        start.opensAt=match.NetworkTime+RiftRound.PreviewSeconds;
        field.SetValue(match,start);
        Place(rider,Quaternion.AngleAxis(4,Vector3.up)*start.site-Vector3.up*1.35f);
        yield return new WaitForSecondsRealtime(.2f);
        LookAtRing(start.site);
        yield return new WaitForSecondsRealtime(.3f);
        yield return CaptureRift("rift-preview");
        // Screenshot encoding can consume the preview on a slow editor.
        start.opensAt=match.NetworkTime+RiftRound.PreviewSeconds;
        field.SetValue(match,start);
        Place(rider,start.site-Vector3.up*1.35f+Vector3.forward*3.5f);
        yield return new WaitForSecondsRealtime(.45f);
        Assert.Zero(match.Rings.Cyan,"Collected during preview");
        yield return Until(() => match.Rings.Cyan==1,"No automatic pickup",7);
        Assert.GreaterOrEqual(match.NetworkTime,start.opensAt);
        Assert.AreEqual(2,match.Rings.sequence);
        Assert.AreNotEqual(start.site,match.Rings.site);
        Assert.That(match.Rings.opensAt-match.NetworkTime,Is.InRange(4.5,5.01));
        // Give the actual CPU a short approach to a fresh site and leave its input uncontrolled.
        var goal=match.Rings.site;
        var approach=Quaternion.AngleAxis(2.4f,Vector3.up)*goal;
        Place(bot,approach-Vector3.up*1.35f);
        brain.enabled=true;
        yield return Until(() => match.Rings.Orange==1,"CPU failed to collect the second ring",15);
        brain.enabled=false;
        bot.SetCpuInput(Vector3.zero,false);
        var state=match.Rings;
        state.cyan1=state.orange1=9;
        state.opensAt=match.NetworkTime;
        field.SetValue(match,state);
        Place(rider,state.site-Vector3.up*1.35f);
        yield return Until(() => match.Rings.leader==1,"No hold at ten",3);
        yield return new WaitForSecondsRealtime(1.4f);
        AssertRiftOutline(enemy, -1);
        AssertRiftOutline(owner, 0);
        yield return CaptureRift("rift-hold");
        var objective=GameObject.Find("Rift Rings/Objective").GetComponent<UnityEngine.UI.Text>();
        var dial=objective.transform.parent.Find("Hold dial/Countdown").GetComponent<UnityEngine.UI.Text>();
        var alarm=objective.transform.parent.Find("Final seconds").GetComponent<AudioSource>();
        Assert.AreEqual("HOLD THE LEAD",objective.text);
        Assert.IsFalse(alarm.isActiveAndEnabled);
        int regularSize=dial.fontSize;
        var deadline=match.Rings.endsAt;
        Assert.Greater(deadline-match.NetworkTime, 17);
        foreach(int second in new[]{10,5})
        {
            yield return Until(()=>match.NetworkTime>=deadline-second,"Missing Rift warning "+second,12);
            yield return null;
            Assert.AreEqual(second.ToString(),dial.text);
            Assert.Greater(dial.fontSize,regularSize);
            Assert.IsTrue(alarm.isActiveAndEnabled);
            Assert.AreEqual(second==10 ? "Rift ten seconds" : "Rift five seconds",alarm.clip.name);
            Assert.AreEqual(deadline,match.Rings.endsAt);
            yield return CaptureRift("rift-warning-"+second);
            yield return Until(()=>match.NetworkTime>=deadline-second+1,"Warning did not finish",2);
            yield return null;
            Assert.AreEqual(regularSize,dial.fontSize);
            Assert.IsFalse(alarm.isActiveAndEnabled);
        }
        float pitch=0;
        for(int second=3;second>=1;second--)
        {
            yield return Until(()=>match.NetworkTime>=deadline-second,"Hold did not reach "+second,6);
            yield return null;
            Assert.AreEqual(second.ToString(),dial.text);
            AssertRiftOutline(enemy, -1);
            Assert.Greater(dial.fontSize,regularSize);
            Assert.IsTrue(alarm.isActiveAndEnabled);
            Assert.AreEqual("Rift final alarm",alarm.clip.name);
            Assert.Greater(alarm.pitch,pitch);
            pitch=alarm.pitch;
            Assert.AreEqual(deadline,match.Rings.endsAt,"The presentation cannot change the hold");
            yield return CaptureRift("rift-final-"+second);
        }
        yield return new WaitForSecondsRealtime(.38f);
        Place(bot,match.Rings.site-Vector3.up*1.35f);
        yield return Until(() => match.Rings.Orange==10,"No tie",7);
        Assert.Zero(match.Rings.leader);
        Assert.Zero(match.Rings.endsAt);
        yield return null;
        Assert.AreEqual("BREAK THE TIE",GameObject.Find("Rift Rings/Objective").GetComponent<UnityEngine.UI.Text>().text);
        Assert.IsFalse(alarm.isActiveAndEnabled);
        Assert.IsFalse(alarm.isPlaying);
        Assert.AreEqual(regularSize,dial.fontSize);
        Assert.AreEqual("=",dial.text);
        AssertRiftOutline(enemy, 0);
        yield return CaptureRift("rift-tie");
        var position=match.Rings.site;
        Place(rider,Quaternion.AngleAxis(4,Vector3.up)*position-Vector3.up*1.35f);
        Place(bot,Quaternion.AngleAxis(7,Vector3.up)*position-Vector3.up*1.35f);
        yield return new WaitForSecondsRealtime(.3f);
        LookAtRing(bot.transform.position);
        yield return new WaitForSecondsRealtime(.3f);
        yield return CaptureRift("rift-orbit");
        var marker=(RectTransform)GameObject.Find("Rift location").transform;
        float halfHeight=((RectTransform)marker.parent).rect.height*.5f;
        if (Mathf.Abs(marker.anchoredPosition.x)<405)
            Assert.That(marker.anchoredPosition.y,Is.InRange(117-halfHeight,halfHeight-214),"Marker covers health or score");
        LookAtRing(position);
        yield return Until(() => match.NetworkTime>match.Rings.opensAt,"Waiting for live marker",7);
        yield return new WaitForSecondsRealtime(.15f);
        yield return CaptureRift("rift-open");

        // Join an opposing hold mid-beat, then interrupt it before the sound ends.
        state=match.Rings;
        state.Add(-1,1);
        state.Resolve(match.NetworkTime-RiftRound.HoldSeconds+2.7);
        state.opensAt=match.NetworkTime+5;
        bool motion=EZTheme.MotionEnabled;
        try
        {
            EZTheme.MotionEnabled=false;
            field.SetValue(match,state);
            yield return null;
            Assert.AreEqual("STOP THE HOLD",objective.text);
            AssertRiftOutline(enemy, -1);
            Assert.AreEqual(5f, enemy.GetComponentInChildren<PlayerOutlineCloneMarker>().GetComponent<Renderer>().sharedMaterial.GetFloat("_RiftPixels"));
            Assert.AreEqual("3",dial.text);
            Assert.AreEqual(Vector3.one,dial.transform.localScale);
            Assert.IsTrue(alarm.isActiveAndEnabled);
            Assert.IsFalse(objective.transform.parent.Find("Hold dial/Impact wave").GetComponent<UnityEngine.UI.Image>().enabled);
            yield return CaptureRift("rift-final-defend");
            state.Add(1,1);
            state.Resolve(match.NetworkTime);
            field.SetValue(match,state);
            yield return null;
            Assert.IsFalse(alarm.isPlaying);
            Assert.IsFalse(alarm.isActiveAndEnabled);
            Assert.AreEqual("BREAK THE TIE",objective.text);
        }
        finally { EZTheme.MotionEnabled=motion; }
    }

    public static IEnumerator ResultRequeuesOnceWithModeSizeAndFreshAttempt()
    {
        using var viewport = new PhoneViewport(1950,900);
        yield return EnterPracticeMenu();
        yield return Until(()=>EZRunner.Main && EZRunner.Main.enabled, "Menu did not finish styling",8);
        var game=GameManager.I;
        var ui=Object.FindFirstObjectByType<MenuUIController>();
        var panel=(RectTransform)GameObject.Find("Canvas").transform.Find("MuiltiplayerMenu");
        panel.gameObject.SetActive(true);
        yield return null;
        Canvas.ForceUpdateCanvases();
        EZLayouts.Apply(panel);
        var search=panel.GetComponent<ColiseumMatchSearch>();
        var calls=new System.Collections.Generic.List<string>();
        var ids=new System.Collections.Generic.HashSet<string>();
        System.Func<System.Threading.Tasks.Task<string>> login=()=>System.Threading.Tasks.Task.FromResult("local");
        System.Func<string,string,string,System.Threading.Tasks.Task<string>> send=(_,id,action)=>{
            calls.Add(action);
            ids.Add(id);
            return System.Threading.Tasks.Task.FromResult(action=="cancel" ? "cancelled" : "waiting");
        };
        System.Func<double> time=()=>0;
        Server(search,"SetLocalTestQueue",login,send,time);
        int expected=0;
        foreach(bool rift in new[]{false,true})
        foreach(int size in new[]{2,4})
        {
            calls.Clear();
            typeof(GameManager).GetField("onlineCapacity",PrivateInstance).SetValue(game,size);
            typeof(GameManager).GetProperty("RiftMatch",PrivateInstance).SetValue(game,rift);
            // The previous result may have been a CPU duel or free practice.
            typeof(GameManager).GetProperty("LastMatchWasCpu").SetValue(game,!rift);
            typeof(GameManager).GetProperty("LastMatchWasPlayground").SetValue(game,rift);
            typeof(GameManager).GetProperty("lastMatchResult").SetValue(game,GameManager.MatchResult.Win);
            Server(game,"RememberAllocation",true,false);
            Assert.IsFalse(game.LastMatchWasCpu || game.LastMatchWasPlayground);
            Server(ui,"ShowWin",rift ? "Rift Rings (Cyan 11, Orange 10)" : "Dyson ignition (Cyan 2, Orange 1)");
            var again=GameObject.Find("Canvas/Won/PlayAgainButton").GetComponent<UnityEngine.UI.Button>();
            StringAssert.Contains(size==2?"1v1":"2v2",again.GetComponentInChildren<TMPro.TMP_Text>(true).text);
            var drill=GameObject.Find("Canvas/Won/EZ Result lesson").GetComponent<UnityEngine.UI.Button>();
            StringAssert.Contains(rift?"RIFT":"STAR",drill.GetComponentInChildren<TMPro.TMP_Text>(true).text);
            if (size==4 && rift)
            {
                var fact = typeof(GameManager).GetProperty("LastHighlight",PrivateInstance);
                fact.SetValue(game,"Cyan tied at 10, stopped the clock and took the lead to win.");
                Server(ui,"ShowRematchStatus","");
                yield return new WaitForSecondsRealtime(.5f);
                var text=GameObject.Find("Canvas/Won/ResultCard/RematchStatus").GetComponent<TMPro.TMP_Text>();
                Assert.AreEqual(fact.GetValue(game),text.text);
                Assert.IsFalse(text.isTextTruncated);
                System.IO.Directory.CreateDirectory(EvidenceDir);
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(EvidenceDir,"result-highlight.png"));
                yield return new WaitForEndOfFrame();
            }
            again.onClick.Invoke();
            again.onClick.Invoke();
            Assert.IsFalse(again.interactable);
            Assert.AreEqual(GameManager.MatchResult.None,game.lastMatchResult);
            Assert.IsTrue(panel.gameObject.activeInHierarchy);
            Assert.AreEqual(rift?"rift":"dyson",typeof(ColiseumMatchSearch).GetField("searchMode",PrivateInstance).GetValue(search));
            Assert.AreEqual(size,typeof(ColiseumMatchSearch).GetField("searchSize",PrivateInstance).GetValue(search));
            CollectionAssert.AreEqual(new[]{"join"},calls);
            Assert.AreEqual(++expected,ids.Count);
            var active=panel.Find(size==2?"Random Match":"Team Match").GetComponent<UnityEngine.UI.Button>();
            StringAssert.Contains("Cancel",active.GetComponentInChildren<TMPro.TMP_Text>().text);
            active.onClick.Invoke();
            yield return Until(()=>calls.Contains("cancel") && active.interactable,"Could not cancel the new attempt",5);
            Assert.AreEqual(expected,ids.Count);
        }
        // Private guests must be returned to code entry without a public ticket.
        calls.Clear();
        typeof(GameManager).GetProperty("lastMatchResult").SetValue(game,GameManager.MatchResult.Loss);
        Server(game,"RememberAllocation",false,false);
        Server(ui,"ShowLose","Rift Rings (Cyan 10, Orange 11)");
        GameObject.Find("Canvas/Lost/PlayAgainButton (1)").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        yield return null;
        Assert.IsNotNull(GameObject.Find("Canvas/JoinLobbyPanel"));
        Assert.IsEmpty(calls);
        GameObject.Find("Canvas/JoinLobbyPanel").SetActive(false);
        Server(ui,"ShowMainMenu");
        // Exercise the private host route without allocating a real room.
        var host=(UnityEngine.UI.Button)typeof(ColiseumMatchSearch).GetField("host",PrivateInstance).GetValue(search);
        var createRoom=host.onClick;
        int hostRequests=0;
        try
        {
            host.onClick=new UnityEngine.UI.Button.ButtonClickedEvent();
            host.onClick.AddListener(()=>hostRequests++);
            typeof(GameManager).GetProperty("lastMatchResult").SetValue(game,GameManager.MatchResult.Win);
            Server(game,"RememberAllocation",false,true);
            Server(ui,"ShowWin","Rift Rings (Cyan 11, Orange 10)");
            var create=GameObject.Find("Canvas/Won/PlayAgainButton").GetComponent<UnityEngine.UI.Button>();
            StringAssert.Contains("CREATE ROOM",create.GetComponentInChildren<TMPro.TMP_Text>(true).text);
            create.onClick.Invoke();
            create.onClick.Invoke();
            Assert.AreEqual(1,hostRequests);
            Assert.IsEmpty(calls);
        }
        finally { host.onClick=createRoom; }
        // An account change while a result is visible must retire the old receipt and route.
        typeof(GameManager).GetProperty("lastMatchResult").SetValue(game,GameManager.MatchResult.Win);
        Server(game,"RememberAllocation",true,false);
        Server(ui,"ShowWin","Rift Rings (Cyan 11, Orange 10)");
        typeof(GameManager).GetField("allocationOwner",PrivateInstance).SetValue(game,"previous-profile");
        yield return Until(()=>game.lastMatchResult==GameManager.MatchResult.None,"Old account still owns the result card",3);
        Assert.IsNull(GameObject.Find("Canvas/Won/PlayAgainButton"));
        Assert.IsEmpty(calls);
        typeof(GameManager).GetField("onlineCapacity",PrivateInstance).SetValue(game,2);
        typeof(GameManager).GetProperty("RiftMatch",PrivateInstance).SetValue(game,false);
        yield return null;
    }

    public static IEnumerator PracticeMatchesMultiplayerButtons()
    {
        yield return EnterPracticeMenu();
        yield return Until(() => EZRunner.Main && EZRunner.Main.enabled, "Menu styling did not finish", 8);
        var canvas = GameObject.Find("Canvas").transform;
        var panel = (RectTransform)canvas.Find("MuiltiplayerMenu");
        canvas.Find("MainMenu").gameObject.SetActive(false);
        canvas.Find("StartMenu").gameObject.SetActive(false);
        panel.gameObject.SetActive(true);
        var output = System.IO.Path.Combine(Application.dataPath, "../Artifacts/ColiseumCaptures");
        System.IO.Directory.CreateDirectory(output);
        foreach (var size in new[] { new Vector2Int(1950, 900), new Vector2Int(1200, 900) })
        {
            using var viewport = new PhoneViewport(size.x, size.y);
            // Let the multiplayer panel finish its staggered button entrance.
            yield return new WaitForSecondsRealtime(1.25f);
            Canvas.ForceUpdateCanvases();
            EZLayouts.Apply(panel);
            Vector2 Pixels(Transform parent, string name) =>
                ((RectTransform)parent.Find(name)).rect.size * parent.GetComponentInParent<Canvas>().scaleFactor;
            var pairs = new[] { ("Dyson","Dyson"), ("Grab","Grab"), ("Random Match","CPU"),
                ("Team Match","CPU 2v2"), ("JOIN","Playground"), ("BackButton (4)","Back") };
            var expected = System.Array.ConvertAll(pairs, pair => Pixels(panel, pair.Item1));
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output, $"multiplayer-{size.x}.png"));
            yield return null;
            panel.Find("PracticeButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            yield return new WaitForSecondsRealtime(.5f);
            var practice = GameObject.Find("Practice Mode").transform;
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output, $"practice-{size.x}.png"));
            yield return null;
            for (int i = 0; i < pairs.Length; i++)
            {
                var name = pairs[i].Item2;
                var actual = Pixels(practice, name);
                Assert.Less(Vector2.Distance(expected[i], actual), 1f, $"{size} {name}: {expected[i]} vs {actual}");
                Assert.IsFalse(practice.Find(name).GetComponentInChildren<TMPro.TMP_Text>().isTextTruncated, name);
            }
            practice.Find("Back").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            yield return null;
            Assert.IsTrue(panel.gameObject.activeInHierarchy);
        }
    }

    public static IEnumerator TeamModeMenu()
    {
        using var viewport = new PhoneViewport(1950, 900);
        yield return EnterPracticeMenu();
        yield return Until(() => EZRunner.Main && EZRunner.Main.enabled, "Menu styling did not finish", 8);
        var canvas = GameObject.Find("Canvas").transform;
        var panel = (RectTransform)canvas.Find("MuiltiplayerMenu");
        var host = (RectTransform)canvas.Find("HostLobbyPanel");
        var view = host.GetComponent<LobbyPresentation>();
        foreach (Transform child in canvas)
            if (child.name == "MainMenu" || child.name == "StartMenu") child.gameObject.SetActive(false);
        panel.gameObject.SetActive(true);
        yield return new WaitForSecondsRealtime(.5f);
        EZLayouts.Apply(panel);
        UnityEngine.UI.Button Button(string name) => panel.Find(name).GetComponent<UnityEngine.UI.Button>();
        var one = Button("Random Match");
        var two = Button("Team Match");
        var mode = Button("Grab");
        var duelHost = Button("Host 1v1");
        var teamHost = Button("Host 2v2");
        var join = (RectTransform)canvas.Find("JoinLobbyPanel");
        string Label(UnityEngine.UI.Button button) => button.GetComponentInChildren<TMPro.TMP_Text>().text;
        Assert.AreEqual("RIFT RINGS", Label(mode));
        Assert.AreEqual("Find 1v1 Match", Label(one));
        Assert.AreEqual("Find 2v2 Match", Label(two));
        Assert.AreEqual("Host 1v1", Label(duelHost));
        Assert.AreEqual("Host 2v2", Label(teamHost));
        Assert.IsFalse(Button("HOST").gameObject.activeSelf);
        Assert.IsFalse(panel.Find("JOIN/StyleCaption").gameObject.activeSelf);
        Assert.AreEqual(1, panel.GetComponentsInChildren<ColiseumMatchSearch>().Length);
        Assert.AreEqual(4, panel.GetComponentsInChildren<MatchMenuGlyph>().Length);
        var output = System.IO.Path.Combine(Application.dataPath, "../Artifacts/ColiseumCaptures");
        System.IO.Directory.CreateDirectory(output);
        IEnumerator Snapshot(string name)
        {
            yield return new WaitForSecondsRealtime(.45f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output, name + ".png"));
            yield return null;
        }
        void CheckActions()
        {
            var pointer = new PointerEventData(EventSystem.current);
            var hits = new System.Collections.Generic.List<RaycastResult>();
            foreach (var button in new[] { one, two, duelHost, teamHost, Button("Dyson"), mode,
                         Button("PracticeButton"), Button("JOIN"), Button("BackButton (4)") })
            {
                Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(), button.name);
                var title = button.GetComponentInChildren<TMPro.TMP_Text>();
                Assert.IsFalse(title.isTextTruncated, button.name);
                pointer.position = RectTransformUtility.WorldToScreenPoint(null, button.transform.position);
                EventSystem.current.RaycastAll(pointer, hits);
                Assert.IsNotEmpty(hits, button.name);
                Assert.AreEqual(button, hits[0].gameObject.GetComponentInParent<UnityEngine.UI.Button>(), button.name);
            }
        }
        yield return Snapshot("dyson-menu");
        CheckActions();
        using (new PhoneViewport(1530, 875))
        {
            yield return null;
            Canvas.ForceUpdateCanvases();
            EZLayouts.Apply(panel);
            yield return Snapshot("multiplayer-editor");
            CheckActions();
        }
        yield return null;
        Canvas.ForceUpdateCanvases();
        EZLayouts.Apply(panel);

        var queue = panel.GetComponent<ColiseumMatchSearch>();
        double clock = 0;
        System.Func<System.Threading.Tasks.Task<string>> login = () => System.Threading.Tasks.Task.FromResult("local");
        System.Func<string, string, string, System.Threading.Tasks.Task<string>> send = (_, _, action) =>
            System.Threading.Tasks.Task.FromResult(action == "cancel" ? "cancelled" : action == "timeout" ? "timeout" : "waiting");
        System.Func<double> time = () => clock;
        Server(queue, "SetLocalTestQueue", login, send, time);

        // Leaving the menu during an active search or its short CPU notice must
        // unlock every action, even when the panel is still hidden at completion.
        foreach (bool timedOut in new[] { false, true })
        {
            one.onClick.Invoke();
            yield return Until(() => Label(one).Contains("Searching"), "Missing search timer", 3);
            if (timedOut)
            {
                clock += ColiseumMatchSearch.TimeoutSeconds;
                yield return Until(() => Label(one).Contains("Match found · Unranked"), "Missing unranked notice", 4);
            }
            panel.gameObject.SetActive(false);
            // Reopen during the delay. A stale timeout must not launch Practice.
            if (timedOut) panel.gameObject.SetActive(true);
            yield return Until(() => one.interactable && two.interactable && teamHost.interactable,
                "Leaving search kept the menu locked", 4);
            panel.gameObject.SetActive(true);
            yield return null;
            Assert.AreEqual("Find 1v1 Match", Label(one));
            Assert.AreEqual(GameManager.GameState.Menu, GameManager.I.State);
            clock = 0;
        }

        // Exercise the actual serialized host navigation without calling a live project.
        var create = Button("HOST").onClick;
        Assert.AreEqual("CreateLobby", create.GetPersistentMethodName(2));
        create.SetPersistentListenerState(2, UnityEngine.Events.UnityEventCallState.Off);
        var capacity = typeof(ColiseumMatchSearch).GetProperty("SelectedSize",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        foreach (var card in new[] { Button("Dyson"), mode })
        {
            card.onClick.Invoke();
            if (card == mode)
            {
                yield return new WaitForSecondsRealtime(.55f);
                yield return Snapshot("rift-menu");
                CheckActions();
            }
            foreach (var action in new[] { one, two })
            {
                int size = action == one ? 2 : 4;
                action.onClick.Invoke();
                yield return Until(() => Label(action).Contains("1/" + size), "Incorrect queue size", 2);
                Assert.AreEqual(card==mode ? "rift" : "dyson",typeof(ColiseumMatchSearch)
                    .GetField("searchMode",PrivateInstance).GetValue(queue));
                Assert.IsFalse((action == one ? two : one).interactable);
                Assert.IsFalse(mode.interactable || teamHost.interactable || duelHost.interactable);
                Assert.IsTrue(action.interactable);
                Assert.IsTrue(Button("PracticeButton").interactable);
                StringAssert.DoesNotContain("CPU", Label(action));
                if (card == mode && action == two)
                {
                    yield return Snapshot("team-search");
                    clock = 90;
                    yield return Until(() => Label(two).Contains("1:30"), "Missing elapsed time", 2);
                    Assert.IsTrue(two.interactable, "Must be able to cancel before allocation");
                    clock = 120;
                    yield return Until(() => Label(two).Contains("2v2 timed out"), "Unavailable server did not offer retry", 4);
                }
                else
                {
                    action.onClick.Invoke();
                    yield return Until(() => Label(action).StartsWith("Find "), "Cancel did not restore the queue", 3);
                }
                Assert.IsTrue(one.interactable && two.interactable && duelHost.interactable && teamHost.interactable);
            }
            foreach (var action in new[] { duelHost, teamHost })
            {
                action.onClick.Invoke();
                Assert.AreEqual(action == duelHost ? 2 : 4, capacity.GetValue(null));
                Assert.IsTrue(host.gameObject.activeInHierarchy);
                Assert.IsFalse(panel.gameObject.activeSelf);
                host.gameObject.SetActive(false);
                panel.gameObject.SetActive(true);
                yield return null;
            }
        }
        create.SetPersistentListenerState(2, UnityEngine.Events.UnityEventCallState.RuntimeOnly);
        Button("PracticeButton").onClick.Invoke();
        Assert.IsFalse(panel.gameObject.activeSelf);
        GameObject.Find("Practice Mode/Back").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        yield return new WaitForSecondsRealtime(1);
        Assert.IsTrue(panel.gameObject.activeSelf);
        Assert.AreEqual(4, panel.GetComponentsInChildren<MatchMenuGlyph>().Length);
        panel.gameObject.SetActive(false);
        host.gameObject.SetActive(true);
        host.Find("Text (TMP) (1)").GetComponent<TMPro.TMP_Text>().text = "4971";
        Server(view, "ShowRoom", "2v2   ·   3/4 players   ·   Waiting", false, .75f);
        yield return new WaitForSecondsRealtime(.5f);
        var start = host.Find("Start match").GetComponent<UnityEngine.UI.Button>();
        Assert.IsFalse(start.interactable);
        Server(view, "ShowRoom", "2v2   ·   4/4 players   ·   Ready", true, 1f);
        Assert.IsTrue(start.interactable);
        yield return new WaitForSecondsRealtime(.5f);
        Assert.IsFalse(host.Find("LobbyPresentationContent/WaitingRadar").gameObject.activeSelf);
        Assert.IsFalse(host.Find("LobbyPresentationContent/OpponentJoined").gameObject.activeSelf);
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output, "team-host.png"));
        yield return null;
        host.gameObject.SetActive(false);
        panel.gameObject.SetActive(true);
        Button("JOIN").onClick.Invoke();
        Assert.IsTrue(join.gameObject.activeInHierarchy);
        Assert.IsFalse(panel.gameObject.activeSelf);
        yield return new WaitForSecondsRealtime(.5f);
        Server(FirebaseLobbyManager.I, "ShowError", "2v2   ·   3/4 players   ·   Waiting for host");
        var status = join.Find("ERROR TEXT").GetComponent<TMPro.TMP_Text>();
        Assert.AreEqual(Vector3.one, status.transform.localScale);
        yield return new WaitForEndOfFrame();
        Assert.IsFalse(status.isTextTruncated);
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output, "team-join.png"));
        yield return null;
        join.gameObject.SetActive(false);
        panel.gameObject.SetActive(true);
    }

    public static IEnumerator PracticeDuringSearchCancels() => SearchInPractice(false);
    public static IEnumerator PlaygroundHandsOffToDuel() => SearchInPractice(true);
    public static IEnumerator PlaygroundHandsOffToServer() => SearchInPractice(true, paired: true);

    private static IEnumerator SearchInPractice(bool playground, bool paired = false)
    {
        using var viewport = new PhoneViewport(1950, 900);
        yield return EnterPracticeMenu();
        yield return Until(() => EZRunner.Main && EZRunner.Main.enabled, "Menu styling", 8);
        var game = GameManager.I;
        var panel = (RectTransform)GameObject.Find("Canvas").transform.Find("MuiltiplayerMenu");
        panel.gameObject.SetActive(true);
        yield return null;
        EZLayouts.Apply(panel);
        var search = panel.GetComponent<ColiseumMatchSearch>();
        var actions = new System.Collections.Generic.List<string>();
        var ids = new System.Collections.Generic.HashSet<string>();
        double clock = 0;
        bool useServer = int.TryParse(System.Environment.GetEnvironmentVariable("BOUNDARY_TEST_DUEL_PORT"), out int port);
        if (!useServer) port = 49983;
        System.Func<System.Threading.Tasks.Task<string>> login = () => System.Threading.Tasks.Task.FromResult("local");
        System.Func<string,string,string,System.Threading.Tasks.Task<string>> send = (_, id, action) =>
        {
            actions.Add(action);
            ids.Add(id);
            if (paired && clock >= 80 && action == "poll")
                return System.Threading.Tasks.Task.FromResult(
                    "{\"status\":\"paired\",\"mode\":\"rift\",\"size\":2,\"host\":\"127.0.0.1\",\"port\":" + port +
                    ",\"seat\":\"" + new string('a',48) + "\",\"rankedCpu\":true,\"cpuName\":17}");
            return System.Threading.Tasks.Task.FromResult(action == "cancel" ? "cancelled" :
                action == "timeout" ? "timeout" : "waiting");
        };
        System.Func<double> time = () => clock;
        Server(search, "SetLocalTestQueue", login, send, time);
        void Press(Transform parent, string path) => parent.Find(path).GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        Press(panel, "Grab");
        Press(panel, playground ? "Random Match" : "Team Match");
        var practice = panel.Find("PracticeButton").GetComponent<UnityEngine.UI.Button>();
        Assert.IsTrue(practice.IsInteractable());
        practice.onClick.Invoke();
        Press(GameObject.Find("Practice Mode").transform, "Back");
        yield return null;
        Assert.IsTrue(panel.gameObject.activeInHierarchy);
        practice.onClick.Invoke();
        var selection = GameObject.Find("Practice Mode").transform;
        Press(selection, "Dyson");
        startedPractice = true;
        Press(selection, playground ? "Playground" : "CPU");
        yield return Until(() => game.State == GameManager.GameState.Playing && Time.timeScale > 0f &&
            !GameObject.Find("EZ Match loading") && BoundaryMatchController.Instance, "Practice did not start", 40);
        Assert.AreEqual(playground, game.IsPlayground);
        clock = 73;
        var button = GameObject.Find("Find Match").GetComponent<UnityEngine.UI.Button>();
        var label = button.GetComponentInChildren<TMPro.TMP_Text>();
        yield return Until(() => label.text.Contains("1:13") && actions.Contains("poll"), "Ticket stopped in Game", 4);
        yield return new WaitForSecondsRealtime(.3f);
        Assert.IsFalse(label.isTextTruncated);
        StringAssert.DoesNotContain("CPU",label.text);
        var pointer = new PointerEventData(EventSystem.current);
        var rect = (RectTransform)button.transform;
        pointer.position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        var hits = new System.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        Assert.IsNotEmpty(hits);
        Assert.AreSame(button, hits[0].gameObject.GetComponentInParent<UnityEngine.UI.Button>());
        Assert.Less(pointer.position.x, Screen.width*.4f);
        Assert.Greater(pointer.position.y, Screen.height*.7f);
        System.IO.Directory.CreateDirectory(EvidenceDir);
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(EvidenceDir, playground ? "queue-playground.png" : "queue-practice.png"));
        yield return new WaitForEndOfFrame();
        Assert.AreEqual(1, ids.Count);
        Assert.AreEqual(1, actions.FindAll(a=>a=="join").Count);
        Assert.IsFalse(actions.Contains("cancel"));
        if (!playground)
        {
            button.onClick.Invoke();
            button.onClick.Invoke();
            yield return Until(() => !button, "Cancel did not dismiss the timer", 4);
            Assert.AreEqual(1, actions.FindAll(a=>a=="cancel").Count);
            Assert.IsTrue(game.IsCpuPractice && game.State == GameManager.GameState.Playing);
            yield break;
        }
        if (paired)
        {
            var starts = typeof(GameManager).GetProperty("LocalMatchesStarted", PrivateInstance);
            int before = (int)starts.GetValue(game);
            clock = 80;
            var net = PurrNet.NetworkManager.main;
            yield return Until(() => !game.IsPracticeMode && !net.isServer &&
                (net.clientState == PurrNet.Transports.ConnectionState.Connecting || net.isClient),
                "Local host did not yield to the allocated client", 25);
            Assert.IsFalse(button);
            Assert.IsFalse(actions.Contains("timeout"));
            if (!useServer)
            {
                net.StopClient();
                yield return Until(() => game.State == GameManager.GameState.Menu && net.isOffline,
                    "Interrupted transfer did not restore Menu", 12);
                yield break;
            }
            yield return Until(() => game.State == GameManager.GameState.Playing && Time.timeScale > 0 &&
                BoundaryMatchController.Instance && BoundaryMatchController.Instance.Rings.active,
                "Allocated Rift duel did not start", 40);
            Assert.AreEqual(before + 1, (int)starts.GetValue(game), "Allocated duel started twice");
            Assert.AreEqual(2, Object.FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None).Length);
            Assert.IsFalse(net.isServer);
            foreach (var text in Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None))
                StringAssert.DoesNotContain("CPU", text.text ?? "");
            game.SendMessage("OnApplicationPause", true);
            game.SendMessage("OnApplicationPause", false);
            yield return new WaitForSecondsRealtime(9);
            Assert.IsTrue(net.isClient && !net.isServer, "Healthy session lost on resume");
            yield break;
        }
        clock = 120;
        yield return Until(() => game.IsCpuPractice && game.State == GameManager.GameState.Playing &&
            BoundaryMatchController.Instance && BoundaryMatchController.Instance.Rings.active, "Queued Rift duel did not replace Playground", 45);
        Assert.IsFalse(button);
        Assert.AreEqual(1, actions.FindAll(a=>a=="timeout").Count);
        Assert.AreEqual(2, Object.FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None).Length);
        Assert.AreEqual(1, Object.FindObjectsByType<BoundaryCpuController>(FindObjectsSortMode.None).Length);
        Assert.AreEqual(1, Object.FindObjectsByType<GameManager>(FindObjectsSortMode.None).Length);
    }

    public static IEnumerator RandomSearchCpuFallback() => CheckCpuFallback(false);
    public static IEnumerator RiftSearchCpuFallback() => CheckCpuFallback(true);

    private static IEnumerator CheckCpuFallback(bool rift)
    {
        if (Application.isBatchMode)
            Assert.Ignore("The CPU match launch requires the graphical Boot and Menu host.");
        bool liveEmulator = System.Environment.GetEnvironmentVariable("BOUNDARY_COLISEUM_EMULATOR") == "1";
        yield return EnterPracticeMenu();
        var panel=Resources.FindObjectsOfTypeAll<RectTransform>();
        RectTransform multiplayer=null;
        foreach (var rect in panel)
            if(rect.name=="MuiltiplayerMenu" && rect.gameObject.scene==UnityEngine.SceneManagement.SceneManager.GetActiveScene())
                multiplayer=rect;
        Assert.NotNull(multiplayer);
        multiplayer.gameObject.SetActive(true);
        EZLayouts.Apply(multiplayer);
        multiplayer.Find(rift ? "Grab" : "Dyson").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        var find=multiplayer.Find("Random Match").GetComponent<UnityEngine.UI.Button>();
        var label=find.GetComponentInChildren<TMPro.TMP_Text>();
        var search = find.GetComponentInParent<ColiseumMatchSearch>();
        double clock = 0;
        var actions = new System.Collections.Generic.List<string>();
        if (!liveEmulator)
        {
            System.Func<System.Threading.Tasks.Task<string>> signIn =
                () => System.Threading.Tasks.Task.FromResult("local-test");
            System.Func<string, string, string, System.Threading.Tasks.Task<string>> send = (_, _, action) =>
            {
                actions.Add(action);
                string status = action == "timeout" ? "timeout" : action == "cancel" ? "cancelled" : "waiting";
                return System.Threading.Tasks.Task.FromResult(status);
            };
            System.Func<double> now = () => clock;
            Server(search, "SetLocalTestQueue", signIn, send, now);
        }
        find.onClick.Invoke();
        yield return Until(()=>label.text.Contains("Searching"),"Timer did not start",2);
        find.onClick.Invoke();
        yield return Until(()=>label.text=="Find 1v1 Match","Cancel never left the online queue",8);
        find.onClick.Invoke();
        if (!liveEmulator)
        {
            clock = 119;
            yield return Until(() => label.text.Contains("1:59"), "Search did not reach 119 seconds", 4);
            Assert.IsFalse(actions.Contains("timeout"), "Queue timed out before 120 seconds");
            Assert.Contains("cancel", actions);
            clock = 120;
        }
        else
        {
            yield return Until(() => label.text.Contains("0:01"), "No live elapsed timer", 4);
            if (System.Environment.GetEnvironmentVariable("BOUNDARY_REAL_TIMEOUT") != "1")
            {
                var ticket = typeof(ColiseumMatchSearch).GetField("ticket", PrivateInstance).GetValue(search);
                ticket.GetType().GetField("started",PrivateInstance)
                    .SetValue(ticket, Time.realtimeSinceStartupAsDouble - 120);
            }
        }
        yield return Until(()=>label.text.Contains("Match found · Unranked"),"No unranked fallback notice",124);
        startedPractice=true;
        yield return Until(()=>GameManager.I && GameManager.I.IsCpuPractice && BoundaryMatchController.Instance &&
            (rift ? BoundaryMatchController.Instance.Rings.active : BoundaryMatchController.Instance.Stars.active),
            "Timeout did not launch the selected mode against a CPU",35);
        Assert.NotNull(Object.FindFirstObjectByType<BoundaryCpuController>());
        if (!liveEmulator)
        {
            Assert.AreEqual(1, actions.FindAll(action => action == "timeout").Count);
            System.IO.Directory.CreateDirectory(EvidenceDir);
            System.IO.File.WriteAllText(System.IO.Path.Combine(EvidenceDir, "queue-fallback-metrics.txt"),
                "waiting_at_seconds=119 cpu_fallback_at_seconds=120 timeout_requests=1");
        }
    }

    public static IEnumerator UnderstructureRespawnsOnAReachableDeck()
    {
        yield return StartHost(liveCombat:true);
        var director=BoundaryMatchController.Instance;
        yield return Until(()=>director.Stars.active,"No scoring zone",3);
        var brain=Object.FindFirstObjectByType<BoundaryCpuController>();
        brain.enabled=false;
        var body=brain.GetComponent<Rigidbody>();
        var state=brain.GetComponent<BoundaryPlayerState>();
        var takeoff=ColiseumMap.Spawn(false);
        Assert.IsTrue(Physics.Raycast(takeoff+Vector3.up*3,Vector3.down,out var deck,12,1<<3));
        Place(brain.GetComponent<PlayerMovement>(),deck.point);
        yield return Until(()=>brain.GetComponent<PlayerMovement>().IsStableGrounded,"Missing takeoff ledge",4);
        yield return new WaitForFixedUpdate();
        var ledge=brain.GetComponent<PlayerMovement>().TransitPhysicsFeet;
        body.position=brain.transform.position=new Vector3(ledge.x,BoundarySkyline.HorizonY-2,ledge.z);
        body.linearVelocity=Vector3.zero;
        Physics.SyncTransforms();
        yield return Until(()=>state.Respawning,"Missing void penalty after escape window",5);
        // Move the ship after the penalty starts. The landing must use its new position.
        Vector3 initialShip = director.Stars.ship;
        Server(director, "StarImpulse", rider.GetComponent<BoundaryPlayerState>(), initialShip,
            Vector3.up, 0f, 14f, 22f, false, false, false);
        yield return Until(() => !state.Respawning, "Fighter never reached the Dyson deck", 6f);
        Assert.That(Vector3.Distance(initialShip, director.Stars.ship), Is.GreaterThan(.5f));
        AssertFlagshipRespawn(director, body);
    }

    private static void AssertFlagshipRespawn(BoundaryMatchController match, Rigidbody body)
    {
        Assert.IsTrue(Physics.Raycast(body.position, Vector3.down, out var support, 3f,
            1 << 3, QueryTriggerInteraction.Ignore));
        Assert.NotNull(support.collider.GetComponentInParent<VoidFlagshipController>(),
            "Respawn must land on the central flagship over the void");
    }

    public static IEnumerator SliceLaunchesRubbleAndCutsPanels()
    {
        yield return StartHost(liveCombat:true);
        var (kit,enemy,rival)=ArrangeFighters(32);
        var city=CityFractureWorld.InScene(rider.gameObject.scene);
        var match=BoundaryMatchController.Instance;
        var chunks=(PurrNet.SyncDictionary<int,CityChunkState>)typeof(BoundaryMatchController)
            .GetField("CityChunks",PrivateInstance).GetValue(match);
        for (int shot=0;shot<2;shot++)
        {
            bool wave=shot==1;
            Vector3 axis=wave ? Vector3.left : Vector3.right;
            Vector3 origin=rider.transform.position+Vector3.up*(wave ? .45f : 0);
            var pane=GameObject.CreatePrimitive(PrimitiveType.Cube);
            pane.layer=3;
            pane.transform.position=origin+axis*(wave ? 18 : 6);
            pane.transform.localScale=new Vector3(.3f,3,4);
            var wall=pane.GetComponent<BoxCollider>();
            city.RegisterPanel(1,wall,pane.GetComponent<Renderer>());
            Physics.SyncTransforms();
            if (wave)
            {
                Server(kit,"BasePress",AbilityId.Slice);
                yield return Until(()=>(bool)typeof(PlayerAbilities).GetField("serverSliceHoldActive",PrivateInstance)
                    .GetValue(kit),"Hold input never reached the server",1);
                yield return new WaitForSeconds(CityCombatKit.WaveHold+.08f);
            }
            int slot=CityFractureRules.ChunkCap-1-shot;
            chunks[slot]=new CityChunkState {motion=CityChunkMotion.Stasis,origin=origin+axis*(wave ? 8 : 3),
                rotation=Quaternion.identity,size=Vector3.one,startedAt=match.NetworkTime};
            Server(kit,"ServerSlice",axis,-1);
            yield return Until(()=>chunks.TryGetValue(slot,out var chunk) && chunk.motion==CityChunkMotion.Barrage &&
                Vector3.Dot(chunk.velocity,axis)>15,"Slice did not bat the loose slab forward",1);
            yield return Until(()=>!wall.enabled,"Slice did not carve the wall",1);
            Object.Destroy(pane);
            yield return new WaitForSeconds(1.1f);
        }
    }

    public static IEnumerator FullPoolKeepsFloorIntact()
    {
        yield return StartHost(liveCombat:true);
        var director=BoundaryMatchController.Instance;
        var city=CityFractureWorld.InScene(rider.gameObject.scene);
        var chunks=(PurrNet.SyncDictionary<int,CityChunkState>)typeof(BoundaryMatchController).GetField("CityChunks",PrivateInstance).GetValue(director);
        for(int i=0;i<CityFractureRules.ChunkCap;i++)
            chunks[i]=new CityChunkState{origin=rider.transform.position+Vector3.up*45,rotation=Quaternion.identity,
                size=Vector3.one,motion=CityChunkMotion.Barrage,startedAt=director.NetworkTime,velocity=Vector3.forward};
        var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position=rider.transform.position+Vector3.up*35;
        floor.layer = 3;
        floor.transform.localScale=new Vector3(7,.8f,5);
        var surface=floor.GetComponent<BoxCollider>();
        city.RegisterPanel(0,surface,floor.GetComponent<Renderer>());
        Physics.SyncTransforms();
        var contact = surface.bounds.center + Vector3.up * surface.bounds.extents.y;
        Assert.AreEqual(0,director.ServerFracture(CityImpactKind.Slam,contact,Vector3.down,84,null,0));
        Assert.IsTrue(surface.enabled);
        chunks.Remove(0);
        Assert.Greater(director.ServerFracture(CityImpactKind.Slam,contact,Vector3.down,84,null,0),0);
        Assert.IsFalse(surface.enabled);
        Assert.AreEqual(CityFractureRules.ChunkCap,chunks.Count);
        Object.Destroy(floor);
    }
}
#endif
