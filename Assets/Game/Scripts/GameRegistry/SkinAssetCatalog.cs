using UnityEngine;

[CreateAssetMenu(menuName = "Entropy/Skin Asset Catalog")]
public sealed class SkinAssetCatalog : ScriptableObject
{
    public GameObject turtleModel;
    public Material turtleBodyMaterial;
    public Material turtleAccentMaterial;
    public Material stripesBodyMaterial;

    [System.Serializable]
    public sealed class FeatCosmetics
    {
        public string id;
        public string displayName;
        public Color skinTint = Color.white;
        public Color rematerialization = Color.cyan;
        public Color trailStart = Color.white;
        public Color trailEnd = Color.clear;
        public Color dysonRim = Color.cyan;
    }

    [SerializeField] private FeatCosmetics tutorialFeat;

    internal static FeatCosmetics LocalPracticeFeat()
    {
        var game = GameManager.I;
        return game && game.IsCpuPractice && game.HasStarTutorialFeat ? Load()?.tutorialFeat : null;
    }

    private static SkinAssetCatalog instance;

    public static SkinAssetCatalog Load()
    {
        if (instance == null)
            instance = Resources.Load<SkinAssetCatalog>("SkinAssetCatalog");
        return instance;
    }

    public static Material CreateRuntimeColorMaterial(string materialName, Color color,
        float smoothness, float metallic, bool emission = false)
    {
        SkinAssetCatalog catalog = Load();
        Material template = catalog != null
            ? catalog.stripesBodyMaterial ?? catalog.turtleBodyMaterial ?? catalog.turtleAccentMaterial
            : null;
        Material material;

        if (template != null)
        {
            // Clone a serialized material so the shader and its variants are
            // retained in mobile builds. Runtime Shader.Find can resolve to a
            // stripped shader and render magenta.
            material = new Material(template);
        }
        else
        {
            // Keep a visible, mobile-safe fallback if the catalog is missing.
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("UI/Default");
            if (shader == null)
            {
                Debug.LogError("[SkinAssetCatalog] No retained material or safe fallback shader is available.");
                return null;
            }
            material = new Material(shader);
        }

        material.name = materialName;
        ClearTexture(material, "_BaseMap");
        ClearTexture(material, "_MainTex");
        ClearTexture(material, "_BumpMap");
        ClearTexture(material, "_MetallicGlossMap");
        ClearTexture(material, "_OcclusionMap");
        ClearTexture(material, "_EmissionMap");
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        if (emission && material.HasProperty("_EmissionColor"))
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * 1.4f);
        }
        return material;
    }

    private static void ClearTexture(Material material, string propertyName)
    {
        if (material.HasProperty(propertyName))
            material.SetTexture(propertyName, null);
    }
}
