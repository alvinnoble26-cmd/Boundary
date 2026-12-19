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
        if (modules.Length != tiles.Length) return;
        for (int i = 0; i < modules.Length; i++)
        {
            var pose = root.worldToLocalMatrix * modules[i].transform.localToWorldMatrix;
            if (pose != tiles[i].localPose || modules[i].GetComponent<MeshFilter>().sharedMesh != tiles[i].mesh)
                return;
        }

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
            var renderer = modules[i].GetComponent<MeshRenderer>();
            renderer.lightmapIndex = indices[tiles[i].map];
            renderer.lightmapScaleOffset = tiles[i].atlas;
        }
    }
}
