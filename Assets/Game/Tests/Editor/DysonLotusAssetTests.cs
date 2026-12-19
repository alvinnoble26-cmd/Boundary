using NUnit.Framework;
using System;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class DysonLotusAssetTests
{
    [Test]
    public void ResourceContainsNineUvMappedVisualPartsWithinTheTriangleBudget()
    {
        var prefab = Resources.Load<GameObject>("Boundary/AlienDysonLotus");
        Assert.NotNull(prefab);
        Assert.IsEmpty(prefab.GetComponentsInChildren<Collider>(true));
        Assert.IsEmpty(prefab.GetComponentsInChildren<Rigidbody>(true));
        string[] parts =
        {
            "Lotus_Petals_Primary", "Lotus_Petals_Secondary", "Core_Aperture_Ring",
            "Solar_Core_Inner", "Solar_Core_Corona", "Gyro_Ring_Equatorial",
            "Gyro_Ring_DiagA", "Gyro_Ring_DiagB", "Base_Emitter_Pedestal"
        };
        long triangles = 0;
        foreach (string name in parts)
        {
            var part = prefab.transform.Find(name);
            Assert.NotNull(part, name);
            var mesh = part.GetComponent<MeshFilter>().sharedMesh;
            Assert.IsTrue(mesh.HasVertexAttribute(VertexAttribute.TexCoord0), name);
            Assert.IsTrue(mesh.HasVertexAttribute(VertexAttribute.Normal), name);
            for (int i = 0; i < mesh.subMeshCount; i++)
                triangles += mesh.GetIndexCount(i) / 3;
        }
        Assert.That(triangles, Is.InRange(1L, 8000L));
    }

    [Test]
    public void WarmedLotusAnimationDoesNotAllocateManagedMemory()
    {
        var parent = new GameObject("Dyson allocation check");
        try
        {
            var type = Type.GetType("DysonLotusPresentation, Assembly-CSharp", true);
            var presentation = type.GetMethod("Create").Invoke(null, new object[] { parent.transform, false });
            Assert.NotNull(presentation);
            var render = (Action<float, double, bool, float, Color?>)Delegate.CreateDelegate(
                typeof(Action<float, double, bool, float, Color?>), presentation, type.GetMethod("Render"));
            var petals = parent.GetComponentInChildren<MeshRenderer>();
            Assert.NotNull(petals);
            var first = parent.transform.GetChild(0);
            Assert.That(first.Find("Lotus_Petals_Primary").GetComponent<MeshRenderer>().bounds.size.y,
                Is.InRange(8f, 10f), "FBX must import in Unity metres and Y-up");
            Assert.IsFalse(first.Find("Base_Emitter_Pedestal").gameObject.activeSelf);

            for (int i = 0; i < 64; i++) render(.016f, 0, i % 2 == 0, i * .01f, Color.cyan);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 128; i++) render(.016f, 1, i % 2 == 0, i * .01f, Color.cyan);
            Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.That(first.Find("Lotus_Petals_Primary").GetComponent<MeshRenderer>().bounds.size.y,
                Is.InRange(8f, 10f), "Animation must retain the FBX import scale");
            AssertEmission(first.Find("Core_Aperture_Ring"), "Mat_Dyson_GoldTrim", Color.cyan * .10f);
            AssertEmission(first.Find("Gyro_Ring_Equatorial"), "Mat_Dyson_OrbitalViolet", Color.cyan);
        }
        finally { UnityEngine.Object.DestroyImmediate(parent); }
    }

    private static void AssertEmission(Transform part, string materialName, Color expected)
    {
        var renderer = part.GetComponent<Renderer>();
        int slot = Array.FindIndex(renderer.sharedMaterials, material => material.name == materialName);
        Assert.GreaterOrEqual(slot, 0);
        var block = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(block, slot);
        Assert.That(Vector4.Distance(expected, block.GetColor("_EmissionColor")), Is.LessThan(.0001f));
    }
}
