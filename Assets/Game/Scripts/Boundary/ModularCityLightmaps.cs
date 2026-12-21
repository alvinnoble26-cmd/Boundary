using System;
using System.Collections.Generic;
using UnityEngine;

// Layout order follows the same procedural builder in the bake scene and the match.
public sealed class ModularCityLightmaps : ScriptableObject
{
    [Serializable]
    public struct Tile
    {
        public Mesh mesh;
        public Matrix4x4 localPose;
        public int map;
        public Vector4 atlas;
    }

    public Texture2D[] colors;
    public Tile[] tiles;

    public void Apply(Transform root)
    {
        var modules = root.GetComponentsInChildren<ModularCityTile>(true);
        // A changed building must not discard the atlas for the rest of the city.
        var baked = new Dictionary<(Mesh, Matrix4x4), Tile>(tiles.Length);
        foreach (var tile in tiles) baked[(tile.mesh, tile.localPose)] = tile;
        var inverse = root.worldToLocalMatrix;

        var maps = new List<LightmapData>(LightmapSettings.lightmaps);
        if (maps.Count == 0) LightmapSettings.lightmapsMode = LightmapsMode.NonDirectional;
        var indices = new int[colors.Length];
        for (int i = 0; i < colors.Length; i++)
        {
            int index = maps.FindIndex(map => map.lightmapColor == colors[i]);
            if (index < 0)
            {
                index = maps.Count;
                maps.Add(new LightmapData { lightmapColor = colors[i] });
            }
            indices[i] = index;
        }
        LightmapSettings.lightmaps = maps.ToArray();
        for (int i = 0; i < modules.Length; i++)
        {
            var mesh = modules[i].GetComponent<MeshFilter>().sharedMesh;
            var pose = inverse * modules[i].transform.localToWorldMatrix;
            if (!baked.TryGetValue((mesh, pose), out var tile)) continue;
            var renderer = modules[i].GetComponent<MeshRenderer>();
            renderer.lightmapIndex = indices[tile.map];
            renderer.lightmapScaleOffset = tile.atlas;
        }
    }
}
