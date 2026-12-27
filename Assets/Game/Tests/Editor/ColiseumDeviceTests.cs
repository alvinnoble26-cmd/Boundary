using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class ColiseumDeviceTests
{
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
