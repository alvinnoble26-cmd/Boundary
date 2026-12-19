#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class VoidFlagshipVerificationTests
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private GameObject ship;

    [SetUp]
    public void Install()
    {
        var prefab = Resources.Load<GameObject>("Boundary/VoidFlagship");
        Assert.IsNotNull(prefab, "Map resource variant");
        ship = Object.Instantiate(prefab);
        ship.transform.position = Vector3.up * 29;
        var controller = ship.GetComponent("VoidFlagshipController");
        controller.GetType().GetMethod("Configure",Instance).Invoke(controller,new object[]{true});
        Physics.SyncTransforms();
    }

    [TearDown]
    public void Cleanup() => Object.DestroyImmediate(ship);

    [Test]
    public void ImportedAssetsAndTriangleBudget()
    {
        foreach (var node in ship.GetComponentsInChildren<Transform>(true))
            Assert.AreEqual(0,GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(node.gameObject),node.name);
        int triangles = 0;
        foreach (var mesh in ship.GetComponentsInChildren<MeshFilter>())
        {
            Assert.IsNotNull(mesh.sharedMesh,mesh.name);
            triangles += (int)mesh.sharedMesh.GetIndexCount(0)/3;
        }
        Assert.That(triangles,Is.InRange(1000,31999));
        var parts = ship.GetComponentsInChildren<MonoBehaviour>().Where(p=>p.GetType().Name=="VoidFlagshipDestructiblePart").ToArray();
        Assert.AreEqual(24,parts.Length);
        Assert.AreEqual(12,parts.Count(p=>p.name.Contains("Orbit") || p.name.Contains("Containment")));
        foreach (var part in parts)
        {
            var data=new SerializedObject(part);
            foreach (string name in new[]{"stages","fragments"})
            {
                var prop=data.FindProperty(name);
                Assert.AreEqual(name=="stages" ? 3 : 5,prop.arraySize);
                for(int i=0;i<prop.arraySize;i++)
                    Assert.IsNotNull(prop.GetArrayElementAtIndex(i).objectReferenceValue,part.name);
            }
        }
        foreach(var renderer in ship.GetComponentsInChildren<Renderer>(true))
            foreach(var material in renderer.sharedMaterials)
            {
                Assert.IsNotNull(material,renderer.name);
                Assert.IsFalse(ShaderUtil.ShaderHasError(material.shader),material.name);
            }
        var armor = ship.GetComponentInChildren<MeshRenderer>().sharedMaterial;
        foreach(string map in new[]{"_BaseMap","_BumpMap","_MetallicGlossMap","_EmissionMap"})
        {
            var image=armor.GetTexture(map);
            Assert.NotNull(image,map);
            Assert.AreEqual(2048,image.width);
            Assert.AreEqual(2048,image.height);
        }
        TestContext.WriteLine($"Active intact flagship triangles: {triangles}");
    }

    [Test]
    public void GrappleRangeAndAbsorptionOpening()
    {
        var cores = ship.GetComponentsInChildren<MeshCollider>().Where(c=>c.name.StartsWith("Core_")).ToArray();
        Assert.IsTrue(cores.All(c=>c.convex && c.CompareTag("Wall") && c.gameObject.layer==3));
        // Reach the permanent prow from a real landing slab at the rim, within the 50 m cast.
        var approach = new Vector3(0,-8,55);
        var keel=cores.Single(c=>c.name.EndsWith("_Keel"));
        float z=keel.bounds.center.z+keel.bounds.extents.z*.85f;
        var target=new Vector3(0,keel.bounds.center.y,z);
        Assert.IsTrue(keel.Raycast(new Ray(approach,target-approach),out var hit,50));
        Assert.Greater(hit.point.y,-10);
        var focus=ship.transform.Find("Dyson absorption focus").position;
        Assert.IsFalse(Physics.CheckSphere(focus,4.84f,1<<3,QueryTriggerInteraction.Ignore));
        Assert.IsFalse(Physics.SphereCast(new Vector3(101,3,24),.68f,Vector3.back,out _,48,1<<3));
    }

    [Test]
    public void RuntimeMapInstallsOneShipAndBindsTheScoringView()
    {
        Object.DestroyImmediate(ship);
        ship = new GameObject("Flagship map test");
        var map = Type.GetType("ColiseumMap, Assembly-CSharp",true);
        var build = map.GetMethod("Build");
        build.Invoke(null,new object[]{ship.transform,true});
        build.Invoke(null,new object[]{ship.transform,true});
        var ships = ship.GetComponentsInChildren(Type.GetType("VoidFlagshipController, Assembly-CSharp",true));
        Assert.AreEqual(1,ships.Length);
        Assert.AreEqual(Vector3.up*29,ships[0].transform.position);
        var view=ship.GetComponentInChildren(Type.GetType("DysonObjectiveView, Assembly-CSharp",true));
        var focus = (Transform)view.GetType().GetField("flagshipCore",Instance).GetValue(view);
        Assert.AreEqual(ships[0].transform.Find("Dyson absorption focus"),focus);
        Assert.IsFalse(ships[0].transform.parent.Find("Central void flagship"));
        // A ray from the inner landing towards the keel must hit a real grapple surface.
        var origin=new Vector3(0,-8,55);
        var target=ships[0].transform.Find("Core_Indestructible_Keel").GetComponent<Collider>().bounds;
        var aim=new Vector3(0,target.center.y,target.max.z-4)-origin;
        Assert.IsTrue(Physics.Raycast(origin,aim.normalized,out var hit,50,1<<3));
        Assert.IsTrue(hit.collider.transform.IsChildOf(ships[0].transform),hit.collider.name);
        Assert.IsTrue(hit.collider.CompareTag("Wall"));
    }

    [UnityTest]
    public IEnumerator ServerFractureSnapshotResetAndPool()
    {
        // Test assemblies cannot reference the project's predefined Assembly-CSharp.
        var fixture=Type.GetType("VoidFlagshipNetworkFixture, Assembly-CSharp-Editor",true);
        yield return (IEnumerator)fixture.GetMethod("Run").Invoke(null,new object[]{ship});
    }
}
#endif
