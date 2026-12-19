using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Static, repeated opaque tile meshes share one submission per mesh and sector.
// The original renderers own the fracture and material state throughout the match.
[DefaultExecutionOrder(500)]
internal sealed class ModularCityInstances : MonoBehaviour
{
    private const int InstanceLimit = 511;
    private sealed class Group
    {
        internal Mesh mesh;
        internal RenderParams parameters;
        internal MeshRenderer[] renderers;
        internal Matrix4x4[] transforms, visible;
        internal int count;
    }

    private readonly List<Group> groups = new();

    internal void Build(List<MeshRenderer> tiles)
    {
        var buckets = new Dictionary<(Mesh mesh, Material material, int cellX, int cellZ, int layer, uint renderingLayers),
            List<MeshRenderer>>();
        foreach (var renderer in tiles)
        {
            var material = renderer.sharedMaterial;
            var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            if (!material || !material.enableInstancing || !mesh || mesh.subMeshCount != 1 ||
                renderer.lightmapIndex is >= 0 and < 65534) continue;
            Vector3 position = renderer.transform.position;
            var key = (mesh, material, Mathf.FloorToInt(position.x / 96f), Mathf.FloorToInt(position.z / 96f),
                renderer.gameObject.layer, renderer.renderingLayerMask);
            if (!buckets.TryGetValue(key, out var bucket))
                buckets.Add(key, bucket = new List<MeshRenderer>());
            bucket.Add(renderer);
        }

        foreach (var (key, bucket) in buckets)
        {
            if (bucket.Count < 2) continue;
            var group = new Group
            {
                mesh = key.mesh,
                renderers = bucket.ToArray(),
                transforms = new Matrix4x4[bucket.Count],
                visible = new Matrix4x4[bucket.Count],
                parameters = new RenderParams(key.material)
                {
                    layer = key.layer,
                    renderingLayerMask = key.renderingLayers,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = bucket[0].receiveShadows,
                    lightProbeUsage = LightProbeUsage.Off
                }
            };
            Bounds bounds = bucket[0].bounds;
            for (int i = 0; i < group.renderers.Length; i++)
            {
                var renderer = group.renderers[i];
                bounds.Encapsulate(renderer.bounds);
                group.transforms[i] = renderer.localToWorldMatrix;
            }
            group.parameters.worldBounds = bounds;
            groups.Add(group);
        }
    }

    private void LateUpdate()
    {
        foreach (var group in groups)
        {
            group.count = 0;
            for (int i = 0; i < group.renderers.Length; i++)
            {
                var renderer = group.renderers[i];
                if (!renderer) continue;
                bool instance = renderer.enabled && renderer.gameObject.activeInHierarchy && !renderer.HasPropertyBlock();
                if (renderer.forceRenderingOff != instance) renderer.forceRenderingOff = instance;
                if (instance) group.visible[group.count++] = group.transforms[i];
            }
            for (int start = 0; start < group.count; start += InstanceLimit)
                Graphics.RenderMeshInstanced(group.parameters, group.mesh, 0, group.visible,
                    Mathf.Min(InstanceLimit, group.count - start), start);
        }
    }

    private void OnDisable()
    {
        foreach (var group in groups)
        foreach (var renderer in group.renderers)
            if (renderer) renderer.forceRenderingOff = false;
    }
}
