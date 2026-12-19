using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Combine static visual buffers by material and lightmap. Each panel keeps its
// original geometry, collider and fracture registration. A glowing or broken
// panel leaves the shared index buffer until it returns to its intact state.
internal sealed class ColiseumSurfaceBatches : MonoBehaviour
{
    private sealed class Group
    {
        public MeshRenderer draw;
        public Mesh mesh;
        public MeshRenderer[] sources;
        public int[] starts, original, visible;
        public bool dirty;

        public void Refresh()
        {
            int count = 0;
            for (int i = 0; i < sources.Length; i++)
            {
                if (!sources[i] || !sources[i].forceRenderingOff) continue;
                int length = starts[i + 1] - starts[i];
                Array.Copy(original, starts[i], visible, count, length);
                count += length;
            }
            draw.enabled = count > 0;
            mesh.SetIndices(visible, 0, count, MeshTopology.Triangles, 0, false);
            dirty = false;
        }
    }

    private readonly Dictionary<Renderer, Group> owners = new();
    private readonly List<Group> pending = new();
    private readonly List<Group> groups = new();

    public void Build(List<GameObject> surfaces, ColiseumMeshLifetime lifetime)
    {
        var buckets = new Dictionary<(Material, int, Vector2Int, int, uint, bool), List<MeshRenderer>>();
        foreach (var surface in surfaces)
        {
            var renderer = surface.GetComponent<MeshRenderer>();
            var mesh = surface.GetComponent<MeshFilter>().sharedMesh;
            if (!mesh || !mesh.isReadable || mesh.subMeshCount != 1 || !renderer.sharedMaterial ||
                renderer.shadowCastingMode != ShadowCastingMode.Off) continue;
            var center = renderer.bounds.center;
            float size = renderer.sharedMaterial.renderQueue >= (int)RenderQueue.Transparent ? 180f : 300f;
            var cell = renderer.lightmapIndex is >= 0 and < 65534 ? Vector2Int.zero : new Vector2Int(Mathf.FloorToInt(center.x / size), Mathf.FloorToInt(center.z / size));
            var key = (renderer.sharedMaterial, renderer.lightmapIndex, cell, surface.layer,
                renderer.renderingLayerMask, renderer.receiveShadows);
            if (!buckets.TryGetValue(key, out var bucket)) buckets.Add(key, bucket = new());
            bucket.Add(renderer);
        }
        foreach (var bucket in buckets.Values)
        {
            if (bucket.Count < 2) continue;
            var first = bucket[0];
            var group = new Group { sources = bucket.ToArray(), starts = new int[bucket.Count + 1] };
            var combine = new CombineInstance[bucket.Count];
            for (int i = 0; i < bucket.Count; i++)
            {
                var renderer = bucket[i];
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                combine[i] = new CombineInstance { mesh = mesh, transform = transform.worldToLocalMatrix * renderer.localToWorldMatrix,
                    lightmapScaleOffset = renderer.lightmapScaleOffset };
                group.starts[i + 1] = checked(group.starts[i] + (int)mesh.GetIndexCount(0));
            }
            group.mesh = new Mesh { name = "City surface batch", indexFormat = IndexFormat.UInt32 };
            lifetime.Own(group.mesh);
            group.mesh.MarkDynamic();
            group.mesh.CombineMeshes(combine, true, true, first.lightmapIndex is >= 0 and < 65534);
            group.original = group.mesh.GetIndices(0);
            group.visible = new int[group.original.Length];
            var node = new GameObject(group.mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            node.transform.SetParent(transform, false);
            node.layer = first.gameObject.layer;
            node.GetComponent<MeshFilter>().sharedMesh = group.mesh;
            group.draw = node.GetComponent<MeshRenderer>();
            group.draw.enabled = false;
            group.draw.sharedMaterial = first.sharedMaterial;
            group.draw.lightmapIndex = first.lightmapIndex;
            group.draw.lightmapScaleOffset = new Vector4(1, 1, 0, 0);
            group.draw.shadowCastingMode = ShadowCastingMode.Off;
            group.draw.receiveShadows = first.receiveShadows;
            group.draw.renderingLayerMask = first.renderingLayerMask;
            groups.Add(group);
            foreach (var renderer in bucket)
            {
                owners.Add(renderer, group);
                RefreshSource(renderer);
            }
        }
        LateUpdate();
    }

    internal void RefreshSource(Renderer renderer)
    {
        if (!isActiveAndEnabled || !owners.TryGetValue(renderer, out var group)) return;
        bool batched = renderer.enabled && renderer.gameObject.activeInHierarchy && !renderer.HasPropertyBlock();
        if (renderer.forceRenderingOff == batched) return;
        renderer.forceRenderingOff = batched;
        if (group.dirty) return;
        group.dirty = true;
        pending.Add(group);
    }

    private void LateUpdate()
    {
        foreach (var group in pending) group.Refresh();
        pending.Clear();
    }

    private void OnDisable()
    {
        foreach (var group in groups)
        {
            if (group.draw) group.draw.enabled = false;
            foreach (var source in group.sources) if (source) source.forceRenderingOff = false;
        }
    }

    private void OnEnable()
    {
        foreach (var group in groups)
            foreach (var source in group.sources) if (source) RefreshSource(source);
        LateUpdate();
    }
}
