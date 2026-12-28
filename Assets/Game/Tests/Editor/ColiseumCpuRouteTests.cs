using NUnit.Framework;
using UnityEngine;

public sealed class ColiseumCpuRouteTests
{
    private GameObject city;
    private static readonly Vector3 TestOffset = Vector3.up * 7300f;

    [OneTimeSetUp]
    public void BuildPhysicalDecks()
    {
        city = new GameObject("CPU route verification");
        city.transform.position = TestOffset;
        ColiseumMap.Build(city.transform, false);
        Physics.SyncTransforms();
    }

    [OneTimeTearDown]
    public void CleanUp()
    {
        if (city) Object.DestroyImmediate(city);
    }

    [Test]
    public void PhysicsOnlyCitySupportsExpressTiesTowerTrimAndInnerLift()
    {
        var orbit = typeof(ColiseumHoverBus).GetMethod("ExpressOrbit",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Vector3 middle = (Vector3)orbit.Invoke(null, new object[] { .5f });
        Assert.IsTrue(Physics.Raycast(TestOffset + middle, Vector3.down, out var hit, 1.5f, 1 << 3));
        StringAssert.StartsWith("Hull ", hit.collider.name);
        Assert.That(hit.distance, Is.InRange(1.20f, 1.30f));

        int cladding = 0, cabin = 0;
        foreach (var detail in city.GetComponentsInChildren<MeshCollider>())
        {
            if (detail.name == "Tower cladding") cladding++;
            else if (detail.name.StartsWith("Lift "))
            {
                cabin++;
                Assert.IsTrue(detail.attachedRigidbody && detail.attachedRigidbody.isKinematic);
            }
            else continue;
            Assert.IsTrue(detail.enabled && detail.sharedMesh && !detail.isTrigger);
            Assert.AreEqual(3, detail.gameObject.layer);
            Assert.IsNull(detail.GetComponent<Renderer>());
        }
        Assert.GreaterOrEqual(cladding, 30);
        Assert.AreEqual(3, cabin);
        Assert.IsNotNull(city.GetComponentInChildren<CityFractureWorld>().transform.Find("Inner skybridge lift"));
        Assert.IsNull(city.GetComponentInChildren<CityFractureWorld>().transform.Find("Outer skybridge lift"));
    }

    [Test]
    public void PhysicsOnlyCityKeepsStationWalksAndEastDriftClearOfTowers()
    {
        // Sample the same lanes as the rendered station and first-person traversal tests.
        foreach (string field in new[] { "AdditionalApproaches", "StationGalleries" })
        {
            var paths = (Vector3[][])typeof(ColiseumLandmarks).GetField(field,
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
            foreach (var path in paths)
                for (int i=1;i<path.Length;i++) CheckWalk(path[i-1],path[i]);
        }
        for (int i=1;i<ColiseumLandmarks.ReturnWalkCount;i++)
            CheckWalk(ColiseumLandmarks.ReturnWalkPoint(i-1),ColiseumLandmarks.ReturnWalkPoint(i));
        for (int i=0;i<=100;i++)
        {
            var point = ColiseumMobility.Sample(ColiseumDeviceKind.Drift,1,i/100f);
            Assert.IsFalse(Physics.CheckSphere(TestOffset + point + Vector3.up * 2.4f,
                Cam.DefaultFirstPersonNearClip,1 << 3,QueryTriggerInteraction.Ignore), $"Drift blocked at {point}");
        }

        void CheckWalk(Vector3 a, Vector3 b)
        {
            int steps = Mathf.CeilToInt(Vector3.Distance(a,b));
            for (int i=1;i<=steps;i++)
            {
                var point = Vector3.Lerp(a,b,i/(float)steps);
                Assert.IsFalse(Physics.CheckCapsule(TestOffset + point + Vector3.up * .94f,
                    TestOffset + point + Vector3.up * 2.1f,.44f,1 << 3,QueryTriggerInteraction.Ignore),
                    $"Station walk blocked at {point}");
            }
        }
    }

    [Test]
    public void EveryStationRampHasOneStraightInclineWithThreeClearLanes()
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static |
            System.Reflection.BindingFlags.NonPublic;
        var type = typeof(ColiseumLandmarks);
        Check((Vector3[])type.GetField("ReturnWalk",flags).GetValue(null));
        foreach (string name in new[] { "AdditionalApproaches", "StationGalleries" })
            foreach (var path in (Vector3[][])type.GetField(name,flags).GetValue(null)) Check(path);
        foreach (var path in (Vector3[][])type.GetMethod("SkybridgeConnectors",flags).Invoke(null,null)) Check(path);

        void Check(Vector3[] path)
        {
            int slopes = 0;
            for (int i = 1; i < path.Length; i++)
            {
                Vector3 a = path[i-1], b = path[i];
                if (Mathf.Abs(a.y-b.y)<.01f) continue;
                slopes++;
                var side = Vector3.Cross(Vector3.up,b-a).normalized;
                var normal = Vector3.Cross(b-a,side).normalized;
                Assert.Less(Vector3.Angle(normal,Vector3.up),35f);
                int steps = Mathf.CeilToInt(Vector3.Distance(a,b));
                for (int n=1;n<steps;n++)
                for (int lane=-1;lane<=1;lane++)
                {
                    var point = Vector3.Lerp(a,b,n/(float)steps)+side*(lane*2f);
                    var foot = TestOffset+point;
                    Assert.IsTrue(Physics.Raycast(foot+Vector3.up*.45f,Vector3.down,out var hit,.9f,
                        1<<3,QueryTriggerInteraction.Ignore), $"Gap on station ramp at {point}");
                    Assert.Less(Vector3.Angle(normal,hit.normal),1f,$"Unexpected grade at {point} on {hit.collider.name}");
                    Assert.IsFalse(Physics.CheckCapsule(foot+Vector3.up*.94f,foot+Vector3.up*2.4f,.44f,
                        1<<3,QueryTriggerInteraction.Ignore), $"Blocked station lane at {point}");
                }
            }
            Assert.AreEqual(1,slopes);
        }
    }

    [Test]
    public void ExpressCabinClearsTheSkylineOnReturn()
    {
        Vector3 axis = ColiseumHoverBus.ExpressTerminal(true) - ColiseumHoverBus.ExpressTerminal(false);
        Quaternion yaw = Quaternion.LookRotation(Vector3.Cross(axis, Vector3.up));
        double departure = ColiseumHoverBus.ExpressUpperArrival + ColiseumHoverBus.ExpressDwellSeconds;
        for (double phase = departure; phase < ColiseumHoverBus.ExpressCycleSeconds; phase += .04)
        {
            double time = phase - ColiseumHoverBus.ExpressStartPhase;
            Vector3 point = ColiseumHoverBus.ExpressPoint(time);
            Assert.AreEqual(ColiseumHoverBus.ExpressDock(false),
                ColiseumCpuRoute.InterceptBerth(ColiseumHoverBus.ExpressCar, time));
            foreach (Collider obstacle in Physics.OverlapBox(TestOffset + point + Vector3.up * 2.8f,
                new Vector3(6.9f, 2.65f, 2.68f), yaw, 1 << 3, QueryTriggerInteraction.Ignore))
                if (!obstacle.attachedRigidbody)
                    Assert.Fail($"Express at {point} intersects {obstacle.name} at {obstacle.bounds.center - TestOffset}");
        }
    }

    [Test]
    public void EachVoidPadHasThreeClearRoofsAndFourRecoveryPlatforms()
    {
        var footprints = new System.Collections.Generic.HashSet<Vector2>();
        var directions = new System.Collections.Generic.HashSet<int>();
        void Landing(float angle, float radius, float height)
        {
            Vector3 foot = TestOffset + ColiseumGeometry.Polar(angle, radius, height);
            Assert.IsTrue(Physics.Raycast(foot + Vector3.up, Vector3.down, out var hit, 1.1f,
                1 << 3, QueryTriggerInteraction.Ignore), $"No recovery floor at {angle}°, radius {radius}");
            Assert.AreEqual(height, hit.point.y - TestOffset.y, .03f);
            Assert.Greater(hit.normal.y, .99f);
            Assert.IsFalse(Physics.CheckCapsule(foot + Vector3.up * .6f, foot + Vector3.up * 3f, .5f,
                1 << 3, QueryTriggerInteraction.Ignore), $"Obstructed landing at {angle}°, radius {radius}");
            if (radius == 23f || radius == 32f)
            {
                var size = hit.collider.transform.localScale;
                Assert.IsTrue(footprints.Add(new Vector2(size.x, size.z)), "Repeated void roof dimensions");
                directions.Add(Mathf.RoundToInt(Mathf.DeltaAngle(angle, hit.transform.eulerAngles.y)));
            }
        }

        for (int pad = 0; pad < 4; pad++)
        {
            float angle = 45f + pad * 90f;
            Landing(angle, 14f, -19f);
            Landing(angle, 23f, -16.5f);
            if (pad == 0 || pad == 2)
            {
                var start = TestOffset + ColiseumGeometry.Polar(angle, 23f, -23f);
                var body = System.Array.Find(Physics.OverlapSphere(start, .2f, 1 << 3),
                    c => c is BoxCollider && Vector3.Angle(Vector3.up, c.transform.up) > 16f);
                Assert.IsNotNull(body, "Missing leaning tower below the flat roof");
            }
            foreach (int side in new[] { -1, 1 })
            {
                Landing(angle + side * 16f, 32f, -14.5f);
                Landing(angle + side * 14f, 42f, -12.5f);
            }
            Landing(angle + 11.25f, 48f, -11.75f);
            // Alternating ring slabs have a split ledge. Aim for its inner branch.
            Landing(angle - (pad % 2 == 0 ? 11.25f : 13.5f), 50f, -11f);
        }
        Assert.AreEqual(12, footprints.Count);
        Assert.AreEqual(12, directions.Count);
    }

    [Test]
    public void AnOpponentOnTheMoveIsInterceptedAtTheDestinationBerth()
    {
        for (int stop = 0; stop < ColiseumHoverBus.StopCount; stop++)
        {
            for (int car = 0; car < ColiseumHoverBus.OrbitalCarCount; car++)
            {
                double start = stop * (ColiseumHoverBus.TravelSeconds + ColiseumHoverBus.DwellSeconds)
                    + ColiseumHoverBus.LapSeconds * (1d - car / (double)ColiseumHoverBus.OrbitalCarCount);
                Assert.AreEqual(ColiseumHoverBus.DockPoint(stop), ColiseumCpuRoute.InterceptBerth(car, start + 0.1));
                Assert.AreEqual(ColiseumHoverBus.DockPoint((stop + 1) % ColiseumHoverBus.StopCount),
                    ColiseumCpuRoute.InterceptBerth(car, start + ColiseumHoverBus.DwellSeconds + 1));
            }
        }
        double leg = ColiseumHoverBus.ExpressDwellSeconds + ColiseumHoverBus.ExpressTravelSeconds;
        for (int i = 0; i < ColiseumHoverBus.ExpressCarCount; i++)
        {
            double startWest = ColiseumHoverBus.ExpressCycleSeconds * (1d - i / (double)ColiseumHoverBus.ExpressCarCount)
                - ColiseumHoverBus.ExpressStartPhase;
            int express = ColiseumHoverBus.ExpressCar + i;
            Assert.AreEqual(ColiseumHoverBus.ExpressDock(false), ColiseumCpuRoute.InterceptBerth(express, startWest + 0.1));
            Assert.AreEqual(ColiseumHoverBus.ExpressDock(true), ColiseumCpuRoute.InterceptBerth(express,
                startWest + ColiseumHoverBus.ExpressDwellSeconds + 1));
            Assert.AreEqual(ColiseumHoverBus.ExpressDock(true), ColiseumCpuRoute.InterceptBerth(express, startWest + leg + 0.1));
            Assert.AreEqual(ColiseumHoverBus.ExpressDock(false), ColiseumCpuRoute.InterceptBerth(express,
                startWest + leg + ColiseumHoverBus.ExpressDwellSeconds + 1));
        }
    }

    [Test]
    public void WestStationApproachRoutesUphillTowardTheBall()
    {
        var lower = new Vector3(-98f, 5.12f, -105f);
        var upper = new Vector3(-15f, 34f, -105f);
        Vector3 foot = Vector3.Lerp(lower, upper, .5f);
        var goal = new Vector3(ColiseumLandmarks.Station.x, ColiseumLandmarks.StationFloor, ColiseumLandmarks.Station.z);
        Vector3 next = ColiseumCpuRoute.NextDeckPoint(foot, goal);
        Assert.Greater(next.y, foot.y);
        Assert.Greater(Vector3.Dot((next - foot).normalized, (upper - lower).normalized), .99f);
        Assert.IsTrue(Physics.Raycast(next + TestOffset + Vector3.up * .65f, Vector3.down, out var hit,
            1.3f, 1 << 3, QueryTriggerInteraction.Ignore) && hit.transform.IsChildOf(city.transform));
    }

    [TestCase(-55.11f, 39.52f, -108.39f)]
    [TestCase(-56.29f, 39.58f, -108.23f)]
    [TestCase(-56.40f, 39.60f, -107.97f)]
    public void WestJunctionCommitsToSupportedUphillSpan(float x, float y, float z)
    {
        var feet = new Vector3(x, y, z);
        var next = ColiseumCpuRoute.NextDeckPoint(feet, new Vector3(-135f, 68.96f, -105f));
        Assert.Greater(next.y, feet.y);
        Assert.Greater(next.z, feet.z + 1f);
        Assert.IsTrue(Physics.Raycast(next + TestOffset + Vector3.up * .6f, Vector3.down, out var hit,
            1.2f, 1 << 3, QueryTriggerInteraction.Ignore));
        Assert.AreEqual("Solid Amber", hit.collider.name);
    }

    [TestCase(24f, -6f, -98f)]
    [TestCase(93f, -3f, -38f)]
    [TestCase(92.3f, -3f, -38.5f)]
    [TestCase(92.2f, -3f, -40.7f)]
    [TestCase(95.52f, -3f, -37.5f)]
    public void StationRecoveryUsesUphillApproachFromRecordedStalls(float x, float y, float z)
    {
        var feet = new Vector3(x, y, z);
        var goal = new Vector3(ColiseumLandmarks.Station.x, ColiseumLandmarks.StationFloor, ColiseumLandmarks.Station.z);
        for (int i = 0; i < 420 && (goal - feet).sqrMagnitude > 1; i++)
        {
            Vector3 waypoint = ColiseumCpuRoute.NextDeckPoint(feet, goal);
            Assert.Greater((waypoint - feet).sqrMagnitude, .0001f, $"No path from {feet:F2}");
            feet = Vector3.MoveTowards(feet, waypoint, .65f);
        }
        Assert.LessOrEqual((goal - feet).sqrMagnitude, 1f, $"Did not climb onto the station from {x}, {z}. Ended at {feet:F2}");
    }

    [Test]
    public void DroppedStarKeepsTheStationApproachOpen()
    {
        var feet = new Vector3(92.3f, -3f, -38.5f);
        var loose = new Vector3(28.1f, 34.7f, -126.5f);
        var next = ColiseumCpuRoute.NextDeckPoint(feet, loose);
        Assert.Greater(next.x, 95f, "Round the east apron instead of colliding with its side hull");
    }

    [TestCase(.19f)]
    [TestCase(.31f)]
    [TestCase(.65f)]
    public void BridgeConnectorsReachTheOpeningStarWithoutDescending(float bridgeFraction)
    {
        Vector3 feet = Vector3.Lerp(ColiseumSkybridge.DeckEnd(true), ColiseumSkybridge.DeckEnd(false), bridgeFraction);
        Vector3 goal = ColiseumLandmarks.Station;
        goal.y = ColiseumLandmarks.StationFloor;
        for (int step = 0; step < 240 && Vector3.Distance(feet, goal) > 1f; step++)
        {
            feet = Vector3.MoveTowards(feet, ColiseumCpuRoute.NextDeckPoint(feet, goal), .65f);
            Assert.Greater(feet.y, ColiseumLandmarks.StationFloor - 1f);
        }
        Assert.LessOrEqual(Vector3.Distance(feet, goal), 1f);
    }

    [TestCase("Two terraces")]
    [TestCase("Elevated bridge")]
    [TestCase("Inner threshold")]
    [TestCase("Outer threshold")]
    [TestCase("Station return")]
    [TestCase("Express maintenance walk")]
    [TestCase("Distant inner monolith")]
    public void WaypointsReachTheChosenDeckOverSupportedTerrain(string route)
    {
        (Vector3 start, Vector3 goal) = route switch
        {
            "Two terraces" => (ColiseumGeometry.Polar(19, 144, 5), ColiseumGeometry.Polar(18, 101, -3)),
            "Elevated bridge" => (Vector3.Lerp(ColiseumSkybridge.InnerGate, ColiseumSkybridge.OuterGate, 0.12f),
                Vector3.Lerp(ColiseumSkybridge.InnerGate, ColiseumSkybridge.OuterGate, 0.84f)),
            "Inner threshold" => (ColiseumSkybridge.InnerGate, ColiseumSkybridge.DeckEnd(true)),
            "Outer threshold" => (ColiseumSkybridge.OuterGate, ColiseumSkybridge.DeckEnd(false)),
            "Express maintenance walk" => (ColiseumHoverBus.ExpressDock(false), ColiseumHoverBus.ExpressDock(true)),
            "Station return" => (new Vector3(ColiseumLandmarks.Station.x, ColiseumLandmarks.StationFloor, ColiseumLandmarks.Station.z),
                ColiseumLandmarks.ReturnWalkPoint(ColiseumLandmarks.ReturnWalkCount - 1)),
            _ => (ColiseumGeometry.Polar(10, 187, 12), ColiseumGeometry.Polar(135, 55, -10))
        };
        Vector3 foot = start;
        for (int step = 0; step < 1900 && (foot - goal).sqrMagnitude > 1f; step++)
        {
            Vector3 point = ColiseumCpuRoute.NextDeckPoint(foot, goal);
            Assert.IsTrue((point-foot).sqrMagnitude > 0.0001f, $"{route} stalled at {foot:F2}");
            foot = Vector3.MoveTowards(foot, point, 0.65f);
            Assert.IsTrue(Physics.Raycast(foot + TestOffset + Vector3.up * 0.65f, Vector3.down, out var hit, 1.3f,
                    1 << 3, QueryTriggerInteraction.Ignore) && hit.transform.IsChildOf(city.transform),
                $"{route} tried to cross open space at {foot:F2}");
            if (route == "Two terraces")
            {
                float radius = new Vector2(foot.x, foot.z).magnitude;
                if (radius > 112 && radius < 133)
                    Assert.That(Mathf.Abs(foot.x), Is.LessThan(3.8f), "Follow the north radial bridge across the chasm.");
            }
        }
        Assert.LessOrEqual((foot-goal).magnitude, 1f, route + " failed to reach its target");
    }
}
