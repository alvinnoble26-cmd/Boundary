using NUnit.Framework;
using UnityEngine;

public sealed class ModularCityTileTests
{
    [TestCase("FloorSlab")]
    [TestCase("WallPanel")]
    [TestCase("AtriumGlass")]
    [TestCase("TrimLedge")]
    [TestCase("Pillar")]
    [TestCase("RingBridge")]
    public void ImportedTileHasMatchingSolidAndEightAuthoredPieces(string name)
    {
        var prefab = Resources.Load<GameObject>("ModularCity/" + name);
        Assert.IsNotNull(prefab);
        var mesh = prefab.GetComponent<MeshFilter>().sharedMesh;
        var box = prefab.GetComponent<BoxCollider>();
        Assert.IsFalse(box.isTrigger);
        Assert.Less((mesh.bounds.size-box.size).magnitude,.001f);
        Assert.Less((mesh.bounds.center-box.center).magnitude,.001f);
        Assert.AreEqual(mesh.vertexCount,mesh.uv2.Length);
        var material = prefab.GetComponent<MeshRenderer>().sharedMaterial;
        Assert.AreEqual("CityAtlas",material.GetTexture("_BaseMap").name);
        if (name=="AtriumGlass") Assert.Less(material.GetColor("_BaseColor").a,1);
        var tile = prefab.GetComponent<ModularCityTile>();
        Assert.AreEqual(8,tile.fragments.Length);
        Assert.AreEqual(8,tile.spans.Length);
        Assert.AreEqual(8,tile.centers.Length);
        for (int i=0; i<8; i++)
        {
            Assert.IsNotNull(tile.fragments[i]);
            for (int axis=0; axis<3; axis++)
            {
                Assert.Greater(tile.spans[i][axis],0);
                Assert.LessOrEqual(Mathf.Abs(tile.centers[i][axis])+tile.spans[i][axis]*.5f,.515f);
            }
        }
    }
}
