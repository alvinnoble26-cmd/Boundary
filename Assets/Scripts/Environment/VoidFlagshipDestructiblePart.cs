using UnityEngine;

[DisallowMultipleComponent]
public sealed class VoidFlagshipDestructiblePart : MonoBehaviour
{
    // Alphabetical module order in the authored prefab is the persistent two-bit slot.
    [SerializeField] internal int slot;
    [SerializeField] internal MeshFilter skin;
    [SerializeField] internal MeshRenderer armor;
    [SerializeField] internal MeshCollider surface;
    [SerializeField] internal Mesh[] stages;
    [SerializeField] internal Vector3[] stageOffsets;
    [SerializeField] internal Mesh[] fragments;
    [SerializeField] internal Vector3[] fragmentOffsets;

    private static readonly int DamageTier = Shader.PropertyToID("_DamageTier");
    internal ColiseumSurfaceBatches Batches { get; set; }
    private float damage;
    public int Tier { get; private set; }
    internal Vector3 SeamPosition => transform.TransformPoint(fragmentOffsets[2]);

    internal int Accumulate(float amount)
    {
        if (amount > 0f)
            damage = Mathf.Min(90, damage + Mathf.Min(30, amount));
        return Mathf.FloorToInt(damage / 30);
    }

    internal void Present(int tier, MaterialPropertyBlock properties, bool visuals)
    {
        Tier = tier;
        if (tier == 0) damage = 0;
        surface.enabled = tier < 3;
        armor.enabled = visuals && tier < 3;
        if (tier == 3)
        {
            if (Batches) Batches.RefreshSource(armor);
            return;
        }
        skin.sharedMesh = stages[tier];
        skin.transform.localPosition = stageOffsets[tier];
        if (!visuals) return;
        properties.SetFloat(DamageTier, tier);
        armor.SetPropertyBlock(tier == 0 ? null : properties);
        if (Batches) Batches.RefreshSource(armor);
    }
}
