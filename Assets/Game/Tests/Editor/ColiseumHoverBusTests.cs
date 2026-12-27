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
            Quaternion rotation = Quaternion.LookRotation(direction);
            for (int i = 0; i <= 270; i++)
            {
                Vector3 position = root.transform.TransformPoint(ColiseumHoverBus.ExpressTrack(i / 270f));
                foreach (var hit in Physics.OverlapBox(position + Vector3.up * 1.7f,
                    new Vector3(2.48f, 1.55f, 6f), rotation, 1 << 3, QueryTriggerInteraction.Ignore))
                {
                    var body = hit.attachedRigidbody;
                    Assert.IsTrue(body && body.transform.IsChildOf(bus.transform),
                        $"Express cabin intersects {hit.name} at sample {i}");
                }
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
            clock.Invoke(bus, new object[] { 42u, 5.2d });
            Vector3 feet = bus.Car(0).GetComponent<Rigidbody>().position;
            clock.Invoke(bus, new object[] { 42u, 5.22d });
            object[] first = { feet, Vector3.zero };
            Assert.AreEqual(0, step.Invoke(bus, first), "The staged foot must ride coach zero");
            Assert.Greater(((Vector3)first[1]).magnitude, 0.15f, "The epoch must contain a real moving step");
            prepare.Invoke(bus, null);
            object[] repeated = { feet, Vector3.zero };
            Assert.AreEqual(0, step.Invoke(bus, repeated), "Repeated callbacks must retain support");
            Assert.AreEqual((Vector3)first[1], (Vector3)repeated[1], "A second callback must not consume the rider delta");
            Assert.AreEqual(5.22d, bus.ElapsedSeconds, "A repeated callback must not reset the epoch");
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
    public void ThreeCoachesPerLineClearOneAnotherThroughoutBothCycles()
    {
        Assert.AreEqual(3, ColiseumHoverBus.OrbitalCarCount);
        Assert.AreEqual(3, ColiseumHoverBus.ExpressCarCount);
        var centers = new Vector3[ColiseumHoverBus.CarCount];
        float orbit = float.MaxValue, express = float.MaxValue, vertical = float.MaxValue;
        for (double t = 0; t <= ColiseumHoverBus.LapSeconds; t += .01d)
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
        Assert.IsFalse(ColiseumHoverBus.Supports(new Vector3(0, 0, -2.90f)));
        Assert.IsFalse(ColiseumHoverBus.Supports(new Vector3(12.0f, 0, 0)));
    }

    [Test]
    public void EveryDockHasSupportAndAllSixHeadlessCabinsHaveOpenSidesAndSolidRoofs()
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
                ExpectSurface((110.25f + 116.4f) * 0.5f, -5f);
                ExpectSurface(117f, ColiseumHoverBus.DeckY);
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
                foreach (float fore in new[] { -7.1f, 0f, 7.1f, 11.85f })
                foreach (float side in new[] { -2.72f, 0f, 2.72f })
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
                Assert.AreEqual(new[] { 1, 2, -2, 3, -3, -4 }[i], anchor.support);
                Assert.IsTrue(anchor.TryResolve(null, null, out var resolved));
                Assert.Less(Vector3.Distance(car.position, resolved), .001f);
                Vector3 eye = car.position + Vector3.up * 1.5f;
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
