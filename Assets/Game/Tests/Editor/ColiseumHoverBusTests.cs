using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class ColiseumHoverBusTests
{
    [Test]
    public void SegmentedDeckAnchorResolvesToTheOriginalHit()
    {
        var root = new GameObject("Segmented deck anchor");
        var caster = new GameObject("Grapple caster");
        try
        {
            ColiseumMap.Build(root.transform,false);
            foreach (var segment in root.GetComponentsInChildren<BoxCollider>())
            {
                if (segment.name != "Ring deck collider") continue;
                Vector3 hit = segment.transform.TransformPoint(segment.center + Vector3.forward*.25f);
                var attachment = CosmicAttachment.Capture(hit,segment,caster.transform,null);
                Assert.GreaterOrEqual(attachment.support,6);
                Assert.IsTrue(attachment.TryResolve(caster.transform,null,out var resolved));
                Assert.Less(Vector3.Distance(hit,resolved),.001f);
                return;
            }
            Assert.Fail("No segmented deck in the generated arena.");
        }
        finally
        {
            Object.DestroyImmediate(caster);
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void ExpressBoardingTilesHaveSolidGroundAtTheOuterEdgeAndJoin()
    {
        var root = new GameObject("Express station landing");
        root.transform.position = Vector3.up * 5000f;
        try
        {
            ColiseumMap.Build(root.transform, false);
            Physics.SyncTransforms();
            // Probe the visible boarding tiles, independently of the collision hull vertices.
            foreach (var tile in new[]
            {
                new Vector3(-7.943f, 34.028f, -113.391f),
                new Vector3(-7.366f, 34.028f, -113.155f),
                new Vector3(-13.483f, 33.925f, -108.172f)
            })
            {
                var point = root.transform.TransformPoint(tile);
                Assert.IsTrue(Physics.Raycast(point + Vector3.up * .2f, Vector3.down, out var hit,
                    .3f, 1 << 3, QueryTriggerInteraction.Ignore), $"Missing boarding surface at {tile:F3}");
                Assert.That(hit.point.y, Is.EqualTo(point.y).Within(.1f));
                Assert.IsTrue(hit.transform.IsChildOf(root.transform));
            }
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void StationRampCladdingBuildsWithBothFinishes()
    {
        var root = new GameObject("Station ramp render test");
        try
        {
            using var geometry = new ColiseumGeometry(root.transform, true);
            var buildApproaches = typeof(ColiseumLandmarks).GetMethod("BuildApproaches",
                BindingFlags.Static | BindingFlags.NonPublic);
            buildApproaches.Invoke(null, new object[] { geometry });
            int count = 0;
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
            {
                if (renderer.name != "Station ramp cladding") continue;
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                // Each ramp exports a pair of single-material meshes for shared draw batches.
                Assert.That(mesh.subMeshCount, Is.EqualTo(1));
                Assert.That(mesh.GetIndexCount(0), Is.GreaterThan(0));
                Assert.That(mesh.uv.Length, Is.EqualTo(mesh.vertexCount));
                Assert.That(renderer.sharedMaterials.Length, Is.EqualTo(1));
                Assert.That(renderer.sharedMaterial.name, Is.EqualTo(count % 2 == 0 ? "Coliseum Obsidian" : "Coliseum Cyan"));
                count++;
            }

            Assert.That(count, Is.EqualTo(10 * 2)); // Nine ramps and the level south threshold.
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void StationConnectorsClearTheSkybridgeDeckAfterTheJoin()
    {
        var root = new GameObject("Station connector clearance");
        root.transform.position = Vector3.up * 5000f;
        try
        {
            ColiseumMap.Build(root.transform, false);
            var connectors = (Vector3[][])typeof(ColiseumLandmarks)
                .GetMethod("SkybridgeConnectors", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, null);
            var edge = typeof(ColiseumLandmarks)
                .GetMethod("WalkwayEdge", BindingFlags.Static | BindingFlags.NonPublic);
            foreach (var path in connectors)
            for (int segment = 0; segment < path.Length - 1; segment++)
            {
                var fromEdge = (Vector3)edge.Invoke(null, new object[] { path, segment, true });
                var toEdge = (Vector3)edge.Invoke(null, new object[] { path, segment + 1, true });
                for (int sample = 2; sample < 24; sample++)
                for (int side = -1; side <= 1; side++)
                {
                    float t = sample / 24f;
                    Vector3 floor = Vector3.Lerp(path[segment], path[segment + 1], t) +
                        Vector3.Lerp(fromEdge, toEdge, t) * (side * .9f);
                    Vector3 probe = root.transform.TransformPoint(floor + Vector3.up * .16f);
                    foreach (var hit in Physics.OverlapSphere(probe, .15f, 1 << 3))
                        Assert.AreNotEqual("Solid Amber", hit.name, $"Deck overlaps connector at {floor:F2}");
                }
            }
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void FourJumpPadsCrossTheVoidAndClearTheOppositePickupZone()
    {
        const ColiseumDeviceKind pad = ColiseumDeviceKind.JumpPad;
        Assert.AreEqual(4, ColiseumMobility.Count(pad));
        var root = new GameObject("Void pad clearance");
        root.transform.position = Vector3.up * 5000f;
        try
        {
            ColiseumMap.Build(root.transform, false);
            for (int i = 0; i < ColiseumMobility.Count(pad); i++)
            {
                Vector3 takeoff = ColiseumMobility.Entry(pad, i);
                Vector3 landing = ColiseumMobility.Exit(pad, i);
                Vector3 oppositePad = ColiseumMobility.Entry(pad, (i + 2) % 4);
                Assert.That(Vector3.Dot(takeoff - Vector3.up * takeoff.y, landing - Vector3.up * landing.y), Is.LessThan(0f));
                Assert.That(Vector3.Distance(landing, oppositePad), Is.GreaterThan(ColiseumMobility.CaptureRadius));
                foreach (var point in new[] { takeoff, landing })
                    Assert.IsTrue(Physics.Raycast(root.transform.TransformPoint(point) + Vector3.up * .45f,
                        Vector3.down, .65f, 1 << 3, QueryTriggerInteraction.Ignore), $"No pad support at {point:F2}");

                for (int step = 1; step < 50; step++)
                {
                    Vector3 foot = root.transform.TransformPoint(ColiseumMobility.Sample(pad, i, step / 50f));
                    Assert.IsFalse(Physics.CheckCapsule(foot + Vector3.up * .53f, foot + Vector3.up * 2.55f,
                        .45f, 1 << 3, QueryTriggerInteraction.Ignore), $"Pad {i} blocked at step {step}");
                }
            }
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void ExpressYawFollowsBothRailCurves()
    {
        var root = new GameObject("Rail alignment");
        try
        {
            ColiseumMap.Build(root.transform, false);
            var bus = ColiseumHoverBus.Active;
            var clock = typeof(ColiseumHoverBus).GetMethod("SetClock", BindingFlags.Instance | BindingFlags.NonPublic);
            for (int i=1; i<=2000; i++)
            {
                double time=i*ColiseumHoverBus.ExpressCycleSeconds/2000;
                clock.Invoke(bus,new object[]{1u,time});
                for (int car=ColiseumHoverBus.ExpressCar; car<ColiseumHoverBus.CarCount; car++)
                {
                    Vector3 delta=ColiseumHoverBus.ExpressPoint(car,time+.005)-ColiseumHoverBus.ExpressPoint(car,time-.005);
                    delta.y=0;
                    if (delta.sqrMagnitude<.0001f) continue;
                    Assert.Greater(Mathf.Abs(Vector3.Dot(bus.Car(car).right,delta.normalized)),.999f);
                    Assert.Greater(bus.Car(car).up.y,.999f);
                }
            }
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void ExpressCabinClearsTheStationAndTrack()
    {
        var root = new GameObject("Express clearance sweep");
        root.transform.position = Vector3.up * 5000f;
        try
        {
            ColiseumMap.Build(root.transform, false);
            var bus = ColiseumHoverBus.Active;
            Vector3 direction = Vector3.ProjectOnPlane(
                ColiseumHoverBus.ExpressTerminal(true) - ColiseumHoverBus.ExpressTerminal(false), Vector3.up);
            Quaternion rotation = Quaternion.LookRotation(Vector3.Cross(direction, Vector3.up));
            void Clear(Vector3 center, Vector3 halfSize, Quaternion yaw, int sample)
            {
                foreach (var hit in Physics.OverlapBox(root.transform.TransformPoint(center), halfSize,
                    yaw, 1 << 3, QueryTriggerInteraction.Ignore))
                {
                    var body = hit.attachedRigidbody;
                    Assert.IsTrue(body && body.transform.IsChildOf(bus.transform),
                        $"Transit intersects {hit.name} at sample {sample}, center {center:F2}");
                }
            }

            var clock = typeof(ColiseumHoverBus).GetMethod("SetClock", BindingFlags.Instance | BindingFlags.NonPublic);
            for (int i = 0; i <= 1000; i++)
            {
                float t = i / 1000f;
                Vector3 express = ColiseumHoverBus.ExpressPoint(t * ColiseumHoverBus.ExpressCycleSeconds);
                Vector3 orbit = ColiseumGeometry.Polar(360f * t, ColiseumHoverBus.Radius, ColiseumHoverBus.DeckY);
                void Cabin(Vector3 center, Quaternion yaw)
                {
                    // Include the overhanging nose as well as the standing room above the roof.
                    Clear(center + yaw * new Vector3(1.625f, .24f, 0), new Vector3(10.21f, .58f, 3.56f), yaw, i);
                    Clear(center + Vector3.up * 2.85f, new Vector3(8.6f, 2.79f, 3.55f), yaw, i);
                }
                clock.Invoke(bus, new object[] { 1u, t * ColiseumHoverBus.ExpressCycleSeconds });
                Cabin(express, bus.Car(ColiseumHoverBus.ExpressCar).rotation);
                Cabin(orbit, Quaternion.Euler(0, t * 360f, 0));
                Clear(ColiseumHoverBus.ExpressWalkPoint(t) + Vector3.up * 1.29f,
                    new Vector3(.05f, 1.17f, 1.84f), rotation, i);
            }
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void CoachesStageBeforeNetworkFightersAndRepeatedPreparationKeepsTheSamePassengerStep()
    {
        static int EffectiveOrder(string path)
        {
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
            Assert.IsNotNull(script, path);
            int imported = MonoImporter.GetExecutionOrder(script);
            if (imported != 0) return imported;
            // PurrNet declares the order on the grandparent, NetworkIdentity.
            for (var t = script.GetClass(); t != null; t = t.BaseType)
            {
                var order = t.GetCustomAttribute<DefaultExecutionOrder>(false);
                if (order != null) return order.order;
            }
            return 0;
        }
        Assert.Less(EffectiveOrder("Assets/Game/Scripts/Boundary/ColiseumHoverBus.cs"),
            EffectiveOrder("Assets/Game/Scripts/Player/PlayerMovement.cs"),
            "A fighter must read this fixed tick's carriage pose");

        var root = new GameObject("Repeated coach physics callback");
        try
        {
            using var geo = new ColiseumGeometry(root.transform, false);
            ColiseumHoverBus.Build(geo);
            var bus = ColiseumHoverBus.Active;
            const BindingFlags methods = BindingFlags.Instance | BindingFlags.NonPublic;
            var prepare = typeof(ColiseumHoverBus).GetMethod("PreparePhysicsStep", methods);
            var clock = typeof(ColiseumHoverBus).GetMethod("SetClock", methods);
            var step = typeof(ColiseumHoverBus).GetMethod("SupportAndStep", methods);
            // Remain within a single native fixed tick. Stage a measurable running
            // interval, then invoke the explicit player-side callback a second time.
            prepare.Invoke(bus, null);
            double moving = ColiseumHoverBus.DwellSeconds + .5d * ColiseumHoverBus.TravelSeconds;
            clock.Invoke(bus, new object[] { 42u, moving });
            Vector3 feet = bus.Car(0).GetComponent<Rigidbody>().position;
            clock.Invoke(bus, new object[] { 42u, moving + .02d });
            object[] first = { feet, Vector3.zero };
            Assert.AreEqual(0, step.Invoke(bus, first), "The staged foot must ride coach zero");
            Assert.Greater(((Vector3)first[1]).magnitude, 0.15f, "The epoch must contain a real moving step");
            prepare.Invoke(bus, null);
            object[] repeated = { feet, Vector3.zero };
            Assert.AreEqual(0, step.Invoke(bus, repeated), "Repeated callbacks must retain support");
            Assert.AreEqual((Vector3)first[1], (Vector3)repeated[1], "A second callback must not consume the rider delta");
            Assert.AreEqual(moving + .02d, bus.ElapsedSeconds, "A repeated callback must not reset the epoch");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void AllOrbitalCoachesDwellAtAllEightBerthsAndRepeatForLateObservers(int car)
    {
        double leg = ColiseumHoverBus.DwellSeconds + ColiseumHoverBus.TravelSeconds;
        for (int hop = 0; hop < ColiseumHoverBus.StopCount; hop++)
        {
            double t = hop * leg + ColiseumHoverBus.LapSeconds * (1d - car / 3d);
            int stop = hop;
            Vector3 dock = ColiseumHoverBus.DockPoint(stop);
            float angle = Mathf.Atan2(dock.x, dock.z) * Mathf.Rad2Deg;
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(ColiseumHoverBus.AngleAt(car, t), angle)), Is.LessThan(0.001f));
            Assert.AreEqual(ColiseumHoverBus.AngleAt(car, t), ColiseumHoverBus.AngleAt(car, t + ColiseumHoverBus.DwellSeconds));
            double mid = t + ColiseumHoverBus.DwellSeconds + ColiseumHoverBus.TravelSeconds * 0.5d;
            Assert.That(Mathf.DeltaAngle(angle, ColiseumHoverBus.AngleAt(car, mid)), Is.EqualTo(22.5f).Within(0.001f));
            Assert.AreEqual(ColiseumHoverBus.AngleAt(car, mid), ColiseumHoverBus.AngleAt(car, mid + 10000d * ColiseumHoverBus.LapSeconds));
        }
    }

    [Test]
    public void AllEightCoachesClearOneAnotherThroughoutBothCycles()
    {
        Assert.AreEqual(3, ColiseumHoverBus.OrbitalCarCount);
        Assert.AreEqual(5, ColiseumHoverBus.ExpressCarCount);
        Assert.AreEqual(2.15f, ColiseumHoverBus.TravelSeconds);
        var centers = new Vector3[ColiseumHoverBus.CarCount];
        float orbit = float.MaxValue, express = float.MaxValue, vertical = float.MaxValue;
        for (double t = 0; t <= System.Math.Max(ColiseumHoverBus.LapSeconds, ColiseumHoverBus.ExpressCycleSeconds); t += .01d)
        {
            for (int i = 0; i < centers.Length; i++)
            {
                bool upper = i >= ColiseumHoverBus.ExpressCar;
                centers[i] = upper ? ColiseumHoverBus.ExpressPoint(i, t) :
                    ColiseumGeometry.Polar(ColiseumHoverBus.AngleAt(i, t), ColiseumHoverBus.Radius, ColiseumHoverBus.DeckY);
                for (int j = 0; j < i; j++)
                {
                    float distance = Vector3.Distance(centers[i], centers[j]);
                    if (!upper) orbit = Mathf.Min(orbit, distance);
                    else if (j >= ColiseumHoverBus.ExpressCar) express = Mathf.Min(express, distance);
                    else vertical = Mathf.Min(vertical, centers[i].y - centers[j].y);
                }
            }
        }
        // Each hull fits inside a 13-unit sphere. The two routes are also separated vertically.
        Assert.Greater(orbit, 28f);
        Assert.Greater(express, 28f);
        Assert.Greater(vertical, 6f);
        Debug.Log($"Coach clearance: orbital {orbit:F1}, express {express:F1}, vertical {vertical:F1}");
    }

    [Test]
    public void StationExpressCirclesMapAndStopsAtBothBerths()
    {
        Vector3 west = ColiseumHoverBus.ExpressTerminal(false), east = ColiseumHoverBus.ExpressTerminal(true);
        double cycle = ColiseumHoverBus.ExpressCycleSeconds;
        Assert.AreEqual(8d / 1.5d, ColiseumHoverBus.ExpressTravelSeconds, .0001);
        Assert.AreEqual(52d / 1.5d + 2 * 2.8d, cycle, .0001);
        double eastStop = ColiseumHoverBus.ExpressUpperArrival - ColiseumHoverBus.ExpressStartPhase;
        double westStop = cycle - ColiseumHoverBus.ExpressStartPhase;
        Assert.That(Vector3.Distance(ColiseumHoverBus.ExpressPoint(0), west) / Vector3.Distance(east, west),
            Is.InRange(.4f, .46f));
        foreach (bool upper in new[] { true, false })
        {
            double stop = upper ? eastStop : westStop;
            Vector3 target = upper ? east : west;
            Assert.Less(Vector3.Distance(target, ColiseumHoverBus.ExpressPoint(stop)), .001f);
            Assert.Less(Vector3.Distance(target, ColiseumHoverBus.ExpressPoint(stop + ColiseumHoverBus.ExpressDwellSeconds - .01)), .001f);
        }
        float sweep = 0;
        Vector3 previous = east;
        for (double t = eastStop + .05; t <= westStop; t += .05)
        {
            Vector3 point = ColiseumHoverBus.ExpressPoint(t);
            Assert.Less(Vector3.Distance(previous, point), 4.5f);
            Assert.Less(Vector3.Distance(point, ColiseumHoverBus.ExpressPoint(t + 2000 * cycle)), .001f);
            sweep += Vector3.SignedAngle(Vector3.ProjectOnPlane(previous, Vector3.up),
                Vector3.ProjectOnPlane(point, Vector3.up), Vector3.up);
            previous = point;
        }
        Assert.Greater(sweep, 360f);
    }

    [Test]
    public void StationChargesBeforeEveryExpressLaunchAndResetsAfterTheBurst()
    {
        var root = new GameObject("Rendered express charger");
        try
        {
            using var geo = new ColiseumGeometry(root.transform, true);
            ColiseumHoverBus.Build(geo);
            var bus = ColiseumHoverBus.Active;
            var clock = typeof(ColiseumHoverBus).GetMethod("SetClock", BindingFlags.Instance | BindingFlags.NonPublic);
            var pad = geo.Root.Find("Sphere induction platform");
            Assert.IsNotNull(pad);
            var pulse = pad.Find("Magnetic pulse");
            var columns = pad.Find("Energy columns");
            var material = pad.Find("Induction coils").GetComponent<MeshRenderer>().sharedMaterial;
            for (int i = 0; i < ColiseumHoverBus.ExpressCarCount; i++)
            {
                int car = ColiseumHoverBus.ExpressCar + i;
                double launch = ColiseumHoverBus.ExpressUpperArrival + ColiseumHoverBus.ExpressDwellSeconds
                    - ColiseumHoverBus.ExpressStartPhase +
                    (1d - i / (double)ColiseumHoverBus.ExpressCarCount) * ColiseumHoverBus.ExpressCycleSeconds;
                void Sample(double relative) => clock.Invoke(bus, new object[] { 1u, launch + relative });
                var lights = bus.Car(car).Find("Cabin lighting").GetComponent<MeshRenderer>();
                Sample(-2);
                Assert.IsFalse(pulse.gameObject.activeSelf);
                float idle = material.GetFloat("_Emission");
                Sample(-1.3);
                Assert.IsTrue(pulse.gameObject.activeSelf);
                float early = columns.localScale.y;
                Sample(-.1);
                Assert.Greater(columns.localScale.y, early);
                Assert.Greater(material.GetFloat("_Emission"), idle);
                Assert.AreSame(material, lights.sharedMaterial);
                Vector3 berth = ColiseumHoverBus.ExpressTerminal(true);
                Assert.Less(Vector3.Distance(berth, bus.Car(car).position), .001f);
                Sample(.25);
                Assert.Greater(bus.Car(car).position.y - berth.y, 9f, "The launch should be a burst, not an elevator ride");
                Assert.IsTrue(pulse.gameObject.activeSelf);
                Sample(.6);
                Assert.IsFalse(columns.gameObject.activeSelf);
                Assert.AreEqual(idle, material.GetFloat("_Emission"));
                Assert.AreNotSame(material, lights.sharedMaterial);
            }
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void OnlyFeetOnDeckRoofOrRampAttach()
    {
        Assert.IsTrue(ColiseumHoverBus.Supports(new Vector3(-6.9f, 0, 2.67f)));
        Assert.IsTrue(ColiseumHoverBus.Supports(new Vector3(-4.3f, ColiseumHoverBus.RoofHeight, -2.2f)));
        for (int i = 0; i <= 20; i++)
        {
            Vector3 onRamp = Vector3.Lerp(ColiseumHoverBus.RampEntrance, ColiseumHoverBus.RampCrest, i / 20f);
            Assert.IsTrue(ColiseumHoverBus.Supports(onRamp), $"Ramp surface {i}/20");
        }
        Assert.IsFalse(ColiseumHoverBus.Supports(new Vector3(0, 1.5f, 0)));
        Assert.IsTrue(ColiseumHoverBus.Supports(new Vector3(-8.5f, 0, -3.5f)));
        Assert.IsTrue(ColiseumHoverBus.Supports(new Vector3(-5.3f, ColiseumHoverBus.RoofHeight, 3f)));
        Assert.IsFalse(ColiseumHoverBus.Supports(new Vector3(0, 0, -3.65f)));
        Assert.IsFalse(ColiseumHoverBus.Supports(new Vector3(12.0f, 0, 0)));
    }

    [Test]
    public void EveryDockHasSupportAndAllEightHeadlessCabinsHaveOpenSidesAndSolidRoofs()
    {
        var root = new GameObject("Eight berth collider check");
        root.transform.position = new Vector3(30, 5000, 40);
        try
        {
            using var geo = new ColiseumGeometry(root.transform, false);
            ColiseumSkybridge.Build(geo);
            int liftCount = root.GetComponentsInChildren<Rigidbody>().Length;
            ColiseumHoverBus.Build(geo);
            ColiseumHoverBus.Build(geo);
            geo.Bake();
            Physics.SyncTransforms();
            Assert.IsEmpty(root.GetComponentsInChildren<Renderer>(), "Headless transit geometry must have no renderers");
            Assert.AreEqual(ColiseumHoverBus.CarCount, root.GetComponentsInChildren<Rigidbody>().Length - liftCount, "Duplicate or missing orbital/express coach");

            for (int stop = 0; stop < ColiseumHoverBus.StopCount; stop++)
            {
                float angle = 22.5f + 45f * stop;
                void ExpectSurface(float radius, float y)
                {
                    Vector3 point = root.transform.TransformPoint(ColiseumGeometry.Polar(angle, radius, y));
                    Assert.IsTrue(Physics.Raycast(point + Vector3.up, Vector3.down, out var hit, 1.04f, 1 << 3),
                        $"Missing surface at berth {stop}, radius {radius}");
                    Assert.That(hit.point.y, Is.EqualTo(point.y).Within(0.02f), $"Step or hole at berth {stop}, radius {radius}");
                }

                // The raised threshold is centered at -3.16 with a 0.38-unit thickness.
                ExpectSurface(110f, -2.97f);
                ExpectSurface((110.25f + 115f) * 0.5f, -5f);
                ExpectSurface(115.6f, ColiseumHoverBus.DeckY);
            }

            foreach (bool high in new[] { false, true })
            {
                Vector3 dock = root.transform.TransformPoint(ColiseumHoverBus.ExpressDock(high));
                Assert.IsTrue(Physics.Raycast(dock + Vector3.up, Vector3.down, out var berth, 1.04f, 1 << 3), $"No ground at express dock, upper={high}, point={dock:F2}");
                Assert.That(berth.point.y, Is.EqualTo(dock.y).Within(0.02f), $"Incorrect express dock height, upper={high}");
            }
            // Sample the actual inclined maintenance deck all the way between the
            // two stop thresholds, including both joints in the elevated approach.
            Vector3 walkFrom = ColiseumHoverBus.ExpressDock(false);
            Vector3 walkTo = ColiseumHoverBus.ExpressDock(true);
            for (int i = 0; i <= 160; i++)
            {
                Vector3 p = root.transform.TransformPoint(ColiseumHoverBus.ExpressWalkPoint(i / 160f));
                Assert.IsTrue(Physics.Raycast(p + Vector3.up * .45f, Vector3.down, out var walk, .95f, 1 << 3),
                    $"Missing express shoulder at sample {i}");
                Assert.That(walk.point.y, Is.EqualTo(p.y).Within(.18f),
                    $"Abrupt ledge on express shoulder at sample {i}");
            }
            Vector3 running = Vector3.ProjectOnPlane(walkTo - walkFrom, Vector3.up).normalized;
            Vector3 across = Vector3.Cross(running, Vector3.up);
            int crossings = 0;
            for (int sample = 0; sample <= 500; sample++)
            {
                Vector3 deck = ColiseumHoverBus.ExpressTrack(sample / 500f);
                foreach (float fore in new[] { -8.6f, 0f, 8.6f, 11.85f })
                foreach (float side in new[] { -3.55f, 0f, 3.55f })
                {
                    Vector3 roof = root.transform.TransformPoint(deck + fore * running + side * across + Vector3.up * ColiseumHoverBus.RoofHeight);
                    if (Physics.Raycast(roof, Vector3.up, out var crossing, 25f, 1 << 3) && !crossing.rigidbody)
                    {
                        if (crossing.collider.name=="Solid Amber") crossings++;
                        Assert.That(crossing.distance, Is.GreaterThan(3.4f),
                            $"{crossing.collider.name} too close to express roof at {sample}/500, local offset {fore}/{side}, y={deck.y:F2}");
                    }
                }
            }
            Assert.That(crossings, Is.GreaterThan(50), "The express must physically pass beneath the orange span");
            for (int i = 0; i < ColiseumHoverBus.CarCount; i++)
            {
                Transform car = ColiseumHoverBus.Active.Car(i);
                var anchor = CosmicAttachment.Capture(car.position, car.GetComponentInChildren<Collider>(),
                    ColiseumHoverBus.Active.Car((i + 1) % ColiseumHoverBus.CarCount), null);
                Assert.AreEqual(new[] { 1, 2, -2, 3, -3, -4, -5, -6 }[i], anchor.support);
                Assert.IsTrue(anchor.TryResolve(null, null, out var resolved));
                Assert.Less(Vector3.Distance(car.position, resolved), .001f);
                var deckSize = car.Find("Cabin deck").GetComponent<BoxCollider>().size;
                Assert.That(deckSize.x * deckSize.z, Is.GreaterThan(144f));
                Vector3 eye = car.position + Vector3.up * 1.5f;
                foreach (int flank in new[] { -1, 1 })
                {
                    Vector3 entrance = eye + car.right * (flank * 1.86f);
                    Assert.IsFalse(Physics.Linecast(entrance - car.forward * 4f, entrance + car.forward * 4f,
                        1 << 3), $"Coach {i} has a blocked boarding lane");
                }
                Assert.IsFalse(Physics.Linecast(eye - car.forward * 4.5f, eye + car.forward * 4.5f, 1 << 3), $"Blocked open side on car {i} at {eye:F2}");
                Assert.IsTrue(Physics.Raycast(eye, Vector3.down, out var deck, 2, 1 << 3), $"No deck on car {i} from eye {eye:F2}, collider={car.GetComponentInChildren<Collider>().bounds}");
                Assert.AreEqual("Cabin deck", deck.collider.name, $"Wrong ground beneath car {i}");
                Assert.IsTrue(Physics.Raycast(car.position + Vector3.up * 4f, Vector3.down, out var roof, 1, 1 << 3), $"No roof over car {i} at {car.position:F2}");
                Assert.AreEqual("Cabin roof", roof.collider.name, $"Wrong overhead surface on car {i}");
                for (int sample = 0; sample <= 10; sample++)
                {
                    Vector3 onRamp = car.TransformPoint(Vector3.Lerp(ColiseumHoverBus.RampEntrance,
                        ColiseumHoverBus.RampCrest, sample / 10f));
                    Assert.IsTrue(Physics.Raycast(onRamp + Vector3.up * 0.35f, Vector3.down, out var surface,
                        0.42f, 1 << 3), $"Missing car {i} ramp contact {sample}/10 at {onRamp:F2}");
                    Assert.That(surface.point.y, Is.EqualTo(onRamp.y).Within(0.04f),
                        $"Abrupt ramp height on car {i}, sample {sample}/10");
                }
                Assert.IsFalse(PlayerMovement.IsWallJumpSurface(roof.collider, Vector3.right, null),
                    "A thin roof edge must not engage wall-run and cancel the rider's jump");
            }
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }
}
