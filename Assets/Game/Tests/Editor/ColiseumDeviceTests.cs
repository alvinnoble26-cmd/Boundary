using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class ColiseumDeviceTests
{
    [TestCase(0d, 50d, false)]
    [TestCase(20d, 19.999d, false)]
    [TestCase(20d, 20d, true)]
    [TestCase(20d, 21d, true)]
    public void ReconnectWindowUsesRealTime(double deadline, double now, bool expired)
    {
        var method = typeof(BoundaryMatchController).GetMethod("SeatExpired",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.AreEqual(expired, method.Invoke(null, new object[] { deadline, now }));
    }

    [Test]
    public void FirstDragDoesNotWaitForPixelThreshold()
    {
        var root = new GameObject("Swipe", typeof(TouchLookHandler));
        try
        {
            var swipe = root.GetComponent<TouchLookHandler>();
            var data = new UnityEngine.EventSystems.PointerEventData(null)
                { pointerId = 2, useDragThreshold = true, delta = Vector2.right };
            swipe.OnInitializePotentialDrag(data);
            Assert.IsFalse(data.useDragThreshold);
            swipe.OnPointerDown(data);
            swipe.OnDrag(data);
            Assert.AreEqual(Vector2.right, swipe.ConsumeLookDelta());
            Assert.AreEqual(Vector2.zero, swipe.ConsumeLookDelta());
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void RepeatedClientProjectileSetupKeepsPhysicsOnTheServer()
    {
        var root = new GameObject("Projectile", typeof(Rigidbody), typeof(NetworkProjectilePhysics));
        try
        {
            var body = root.GetComponent<Rigidbody>();
            var projectile = root.GetComponent<NetworkProjectilePhysics>();
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;
            typeof(NetworkProjectilePhysics).GetField("body", flags).SetValue(projectile, body);
            var setup = typeof(NetworkProjectilePhysics).GetMethod("SetServerSimulation", flags);
            setup.Invoke(projectile, new object[] { false });
            setup.Invoke(projectile, new object[] { false });
            Assert.IsTrue(body.isKinematic);
            Assert.AreEqual(RigidbodyInterpolation.None, body.interpolation);
            setup.Invoke(projectile, new object[] { true });
            Assert.IsFalse(body.isKinematic);
            Assert.AreEqual(RigidbodyInterpolation.Interpolate, body.interpolation);
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void TouchSectorHighlightsImmediatelyAndReleasesOnlyItsOwnPointer()
    {
        var control = new GameObject("Slot", typeof(RectTransform), typeof(UnityEngine.UI.Button),
            typeof(AbilityTouchTransferTarget));
        try
        {
            var child = new GameObject("Touch surface", typeof(RectTransform), typeof(ColiseumTouchArc));
            child.transform.SetParent(control.transform, false);
            var arc = child.GetComponent<ColiseumTouchArc>();
            var target = control.GetComponent<AbilityTouchTransferTarget>();
            int redraws = 0, casts = 0;
            target.Configure(() => casts++);
            arc.RegisterDirtyVerticesCallback(() => redraws++);
            var finger = new UnityEngine.EventSystems.PointerEventData(null) { pointerId = 4 };
            target.OnPointerDown(finger);
            Assert.AreEqual(1, redraws);
            target.OnPointerUp(new UnityEngine.EventSystems.PointerEventData(null) { pointerId = 5 });
            Assert.AreEqual(1, redraws);
            target.OnPointerUp(finger);
            Assert.AreEqual(2, redraws);
            Assert.IsTrue(target.BeginTransferredTouch(6));
            Assert.AreEqual(3, redraws);
            target.CancelTransferredTouch();
            Assert.AreEqual(4, redraws);
            target.ReleaseTransferredTouch(6);
            Assert.AreEqual(0, casts);
        }
        finally { Object.DestroyImmediate(control); }
    }

    [Test]
    public void PacketTailFieldsStayInsideTheirSlice()
    {
        // Match the phone's short final rotation field, including zero-bit deltas.
        const ulong pattern = 0xB62F4DA1CFE59307UL;
        for (int offset=0; offset<8; offset++)
        for (byte width=0; width<=64; width++)
        {
            int bytes = (offset + width + 7) / 8;
            var data = new byte[bytes + 2];
            for (int i=0; i<data.Length; i++) data[i] = 0xA5;
            var expected = (byte[])data.Clone();
            for (int bit=0; bit<width; bit++)
            {
                int index = 1 + (bit + offset) / 8, mask = 1 << ((bit + offset) % 8);
                expected[index] = (byte)(((pattern >> bit) & 1) == 1 ?
                    expected[index] | mask : expected[index] & ~mask);
            }
            using var writer = PurrNet.Packing.BitPackerPool.Get(new PurrNet.Transports.ByteData(data,1,bytes));
            writer.SkipBits(offset);
            writer.WriteBitsWithoutChecks(pattern,width);
            CollectionAssert.AreEqual(expected,data);
            var tight = new byte[bytes];
            System.Array.Copy(data,1,tight,0,bytes);
            using var reader = PurrNet.Packing.BitPackerPool.Get(tight);
            reader.SkipBits(offset);
            Assert.AreEqual(width == 64 ? pattern : pattern & ((1UL << width)-1), reader.ReadBits(width));
            Assert.AreEqual(offset+width,reader.positionInBits);
        }
    }

    [Test]
    public void TruncatedPacketCannotConsumeAdjacentBytes()
    {
        using var packet = PurrNet.Packing.BitPackerPool.Get(new PurrNet.Transports.ByteData(new byte[32],4,1));
        packet.SkipBits(5);
        Assert.Throws<System.IndexOutOfRangeException>(() => packet.ReadBits(4));
        Assert.Throws<System.IndexOutOfRangeException>(() => packet.WriteBitsWithoutChecks(0,4));
        Assert.AreEqual(37,packet.positionInBits);
        Assert.AreEqual(0UL,packet.ReadBits(3));
        Assert.AreEqual(0UL,packet.ReadBits(0));
    }

    [Test]
    public void InfillBuildingsHaveDistinctFootprintsAndMatchingHulls()
    {
        var root = new GameObject("Building test");
        try
        {
            using var geometry = new ColiseumGeometry(root.transform, false);
            typeof(ColiseumUndercity).GetMethod("BuildInfill",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                .Invoke(null, new object[] { geometry });
            var footprints = new System.Collections.Generic.HashSet<Vector2>();
            var heights = new System.Collections.Generic.HashSet<int>();
            var sites = ((float angle, float radius, float y, float tilt)[])typeof(ColiseumUndercity)
                .GetField("Infill", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
            Assert.AreEqual(64, sites.Length);
            for (int i = 50; i < sites.Length; i++)
            {
                var site = sites[i];
                if (i < 54)
                {
                    var roof = ColiseumGeometry.Polar(site.angle, site.radius, ColiseumLandmarks.Station.y);
                    Assert.That(Vector3.Distance(roof, ColiseumLandmarks.Station), Is.InRange(33f, 68f));
                }
                else if (i < 58) Assert.That(site.radius, Is.InRange(70f, 89f));
                else if (i < 61) Assert.That(site.radius, Is.InRange(155f, 178f));
                else Assert.That(site.radius, Is.InRange(220f, 245f));
            }
            int tilted = 0;
            foreach (var shell in root.GetComponentsInChildren<BoxCollider>())
            {
                var t = shell.transform;
                float angle = Vector3.Angle(t.up, Vector3.up);
                Assert.LessOrEqual(angle, 70.001f);
                var basePoint = t.localPosition - t.up * shell.size.y * .5f;
                if (!System.Array.Exists(sites, site => (ColiseumGeometry.Polar(site.angle, site.radius, site.y)
                    - basePoint).sqrMagnitude < .0001f)) continue;
                Assert.IsTrue(footprints.Add(new Vector2(shell.size.x, shell.size.z)));
                if (angle < 1) continue;
                tilted++;
                Assert.Less(Vector3.Dot(Vector3.ProjectOnPlane(basePoint, Vector3.up), t.up), 0);
                heights.Add(Mathf.RoundToInt(basePoint.y));
            }
            Assert.AreEqual(sites.Length, footprints.Count);
            Assert.AreEqual(18, tilted);
            Assert.AreEqual(tilted, heights.Count);
        }
        finally { Object.DestroyImmediate(root); }
    }

    [TestCase(0.00003f, 0)]
    [TestCase(0.1f, 3)]
    public void DecorativeTriangleDriftCannotAbortArenaStartup(float drift, int remainingIndices)
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic;
        var type = typeof(ColiseumGeometry).GetNestedType("FaceBuffer", hidden);
        var buffer = System.Activator.CreateInstance(type, hidden | System.Reflection.BindingFlags.Instance,
            null, new object[] {true}, null);
        var a = new Vector3(150, 3, 120);
        var b = a + Vector3.up;
        var c = a + Vector3.right;
        var methods = hidden | System.Reflection.BindingFlags.Instance;
        type.GetMethod("Add", methods).Invoke(buffer, new object[] {
            a, b, c, Vector3.zero, false, ColiseumFinish.Slate, null
        });
        var omit = type.GetMethod("Omit", methods);
        omit.Invoke(buffer, new object[] {0, a + Vector3.right * drift, b, c});
        omit.Invoke(buffer, new object[] {1, a, b, c});
        var mesh = (Mesh)type.GetMethod("Make", methods).Invoke(buffer, new object[] {"Decoration fixture"});
        try { Assert.AreEqual(remainingIndices, mesh.triangles.Length); }
        finally { Object.DestroyImmediate(mesh); }
    }

    [TestCase(0f)]
    [TestCase(1.28f)]
    public void BreakingSupportDisablesOnlyTheRailAboveIt(float radialOffset)
    {
        var root = new GameObject("Rail support fixture");
        try
        {
            var mobility = root.AddComponent<ColiseumMobility>();
            var floor = root.AddComponent<BoxCollider>();
            floor.size = new Vector3(.5f,1,.5f);
            root.transform.position = ColiseumMobility.Sample(ColiseumDeviceKind.Rail,3,.5f) - Vector3.up*.5f;
            var radial = Vector3.ProjectOnPlane(root.transform.position,Vector3.up).normalized;
            root.transform.position += radial * radialOffset;
            Physics.SyncTransforms();
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var type = typeof(ColiseumMobility);
            type.GetMethod("OnEnable",flags).Invoke(mobility,null);
            int mask = (int)type.GetMethod("FindSupportedRails",flags).Invoke(mobility,new object[]{floor});
            Assert.AreEqual(1 << 3,mask);
            var change = type.GetMethod("ChangeSupport",flags);
            var intact = type.GetMethod("RailIntact",System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            foreach (var delta in new[]{1,1,-1}) change.Invoke(mobility,new object[]{mask,delta});
            Assert.AreEqual(false,intact.Invoke(null,new object[]{3}));
            Assert.AreEqual(true,intact.Invoke(null,new object[]{4}));
            change.Invoke(mobility,new object[]{mask,-1});
            Assert.AreEqual(true,intact.Invoke(null,new object[]{3}));
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void AllEightBoostRailsRepeatTheirOnAndOffWindowForLateJoiners()
    {
        for (int i = 0; i < ColiseumMobility.Count(ColiseumDeviceKind.Rail); i++)
        {
            int activeSamples = 0;
            for (int tick = 0; tick < 400; tick++)
            {
                double seconds = (tick + 0.5d) * 0.02d;
                bool ready = ColiseumMobility.RailPowered(i, seconds);
                if (ready) activeSamples++;
                Assert.AreEqual(ready, ColiseumMobility.RailPowered(i, seconds + 1200d * ColiseumMobility.RailPeriod));
            }
            Assert.AreEqual(250, activeSamples, "Expected five powered seconds in each eight-second cycle.");
        }
    }

#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
    [Test]
    public void ServerSimulatedFighterKeepsItsInitialSnapshotWhenOwnershipRefreshes()
    {
        var fighter = new GameObject("Server simulated fighter");
        fighter.SetActive(false);
        try
        {
            fighter.AddComponent<PlayerMovement>();
            var networkTransform = fighter.AddComponent<PurrNet.NetworkTransform>();
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var type = typeof(PurrNet.NetworkTransform);
            type.GetField("_ownerAuth", flags).SetValue(networkTransform, false);
            var snapshot = type.GetField("_currentData", flags);
            var server = new PurrNet.NetworkTransformData(new Vector3(11, 7, -4), Quaternion.identity, Vector3.one);
            snapshot.SetValue(networkTransform, server);
            type.GetMethod("ApplyInitialOwnerState", flags).Invoke(networkTransform,
                new object[] { default(PurrNet.NetworkTransformData) });
            Assert.AreEqual(server, (PurrNet.NetworkTransformData)snapshot.GetValue(networkTransform));
        }
        finally { Object.DestroyImmediate(fighter); }
    }
#endif
}

#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
public static partial class ColiseumPlayScenarios
{
    public static IEnumerator PhysicalDeviceTrajectories()
    {
        var scene = SceneManager.CreateScene("Coliseum mobility field", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        var root = new GameObject("Local field test");
        SceneManager.MoveGameObjectToScene(root, scene);
        try
        {
            var physics = scene.GetPhysicsScene();
            ColiseumMap.Build(root.transform, false);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Items/Models & Prefabs/Player.prefab");
            var player = new GameObject("Production-sized player capsule");
            SceneManager.MoveGameObjectToScene(player, scene);
            player.transform.SetParent(root.transform, false);
            var capsule = player.AddComponent<CapsuleCollider>();
            var original = prefab.GetComponent<CapsuleCollider>();
            capsule.height = original.height * PlayerMovement.CharacterScale;
            capsule.radius = original.radius * PlayerMovement.CharacterScale;
            var rb = player.AddComponent<Rigidbody>();
            var originalBody = prefab.GetComponent<Rigidbody>();
            rb.linearDamping = originalBody.linearDamping;
            rb.mass = originalBody.mass;
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            float dt = Time.fixedDeltaTime;
            float footOffset = Mathf.Max(0.5f * capsule.height, capsule.radius);

            foreach (ColiseumDeviceKind kind in System.Enum.GetValues(typeof(ColiseumDeviceKind)))
            for (int i = 0; i < ColiseumMobility.Count(kind); i++)
            {
                float duration = ColiseumMobility.Duration(kind);
                Vector3 start = ColiseumMobility.Entry(kind, i), end = ColiseumMobility.Exit(kind, i);
                Assert.IsTrue(physics.Raycast(start + Vector3.up * 0.4f, Vector3.down, 0.6f, 1 << 3), kind + " start " + i);
                Assert.IsTrue(physics.Raycast(end + Vector3.up * 0.4f, Vector3.down, 0.6f, 1 << 3), kind + " end " + i);
                rb.position = start + Vector3.up * (footOffset + 0.012f);
                rb.linearVelocity = Vector3.zero;
                rb.WakeUp();
                Physics.SyncTransforms();
                Vector3 foot = rb.position - Vector3.up * footOffset;
                for (float elapsed = 0; elapsed < duration;)
                {
                    elapsed = Mathf.Min(duration, elapsed + dt);
                    Vector3 target = ColiseumMobility.Sample(kind, i, elapsed / duration);
                    rb.linearVelocity = ColiseumMobility.FieldVelocity(foot, target, rb.linearDamping, dt);
                    physics.Simulate(dt);
                    foot = rb.position - Vector3.up * footOffset;
                    Assert.That(Vector3.Distance(foot, target), Is.LessThan(0.3f),
                        $"{kind} {i} interrupted at {elapsed:F2}s, expected {target:F2}, capsule at {foot:F2}");
                }
                Assert.That(Vector3.Distance(foot, end), Is.LessThan(0.2f), $"{kind} {i} missed its exit.");
            }
        }
        finally
        {
            Object.DestroyImmediate(root);
            SceneManager.UnloadSceneAsync(scene);
        }
        yield return null;
    }
}
#endif
