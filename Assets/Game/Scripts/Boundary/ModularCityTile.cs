using UnityEngine;

// Meshes are authored in metres and normalized once at import so the existing
// collider frame, panel IDs and networked support coordinates stay stable.
public sealed class ModularCityTile : MonoBehaviour
{
    public Mesh[] fragments;
    public Vector3[] centers;
    public Vector3[] spans;

    public static GameObject Create(ModularCityTile prefab, bool visuals)
    {
        if (visuals) return Instantiate(prefab).gameObject;
        var root = new GameObject(prefab.name, typeof(BoxCollider));
        var tile = root.AddComponent<ModularCityTile>();
        tile.fragments = prefab.fragments;
        tile.centers = prefab.centers;
        tile.spans = prefab.spans;
        return root;
    }
}
