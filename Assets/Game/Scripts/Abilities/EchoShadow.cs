using System.Collections.Generic;
using UnityEngine;

public sealed class EchoShadow : MonoBehaviour
{
    private readonly List<Mesh> baked = new();
    private readonly Dictionary<Material, Material> materials = new();
    private float fade;

    public static EchoShadow Create(Transform fighter)
    {
        var shadow = new GameObject("Echo shadow").AddComponent<EchoShadow>();
        shadow.transform.SetPositionAndRotation(fighter.position, fighter.rotation);
        var shader = Resources.Load<Shader>("Echo/Shadow");
        shadow.CopyParts(fighter.Find("Visual"), shader);
        shadow.CopyParts(fighter.Find("eye"), shader);
        shadow.enabled = false;
        return shadow;
    }

    private void CopyParts(Transform root, Shader shader)
    {
        if (!root || !root.gameObject.activeInHierarchy) return;
        foreach (var source in root.GetComponentsInChildren<Renderer>())
        {
            if (source.GetComponentInParent<PlayerOutlineCloneMarker>() ||
                source.GetComponentInParent<PlayerHitFlashCloneMarker>()) continue;
            Mesh mesh;
            if (source is SkinnedMeshRenderer skin)
            {
                mesh = new Mesh();
                skin.BakeMesh(mesh);
                baked.Add(mesh);
            }
            else if (source is MeshRenderer && source.TryGetComponent<MeshFilter>(out var filter))
                mesh = filter.sharedMesh;
            else continue;
            if (!mesh) continue;
            var part = new GameObject(source.name);
            part.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            part.transform.localScale = source.transform.lossyScale;
            part.transform.SetParent(transform, true);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var slots = source.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                var original = slots[i];
                if (!original) continue;
                if (!materials.TryGetValue(original, out var light))
                {
                    light = new Material(shader);
                    string texture = original.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
                    if (original.HasProperty(texture))
                    {
                        light.mainTexture = original.GetTexture(texture);
                        light.mainTextureScale = original.GetTextureScale(texture);
                        light.mainTextureOffset = original.GetTextureOffset(texture);
                    }
                    light.color = original.HasProperty("_BaseColor") ? original.GetColor("_BaseColor") :
                        original.HasProperty("_Color") ? original.GetColor("_Color") : Color.white;
                    materials.Add(original, light);
                }
                slots[i] = light;
            }
            renderer.sharedMaterials = slots;
        }
    }

    public void Finish(bool dissolve)
    {
        if (!dissolve) { Destroy(gameObject); return; }
        fade = 1;
        enabled = true;
    }

    private void Update()
    {
        fade = Mathf.Max(0, fade - Time.deltaTime * 3);
        foreach (var material in materials.Values) material.SetFloat("_Fade", fade);
        if (fade <= 0) Destroy(gameObject);
    }

    private void OnDestroy()
    {
        foreach (var mesh in baked) Destroy(mesh);
        foreach (var material in materials.Values) Destroy(material);
    }
}
