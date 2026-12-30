using UnityEngine;

[CreateAssetMenu(menuName = "Entropy/Skin Asset Catalog")]
public sealed class SkinAssetCatalog : ScriptableObject
{
    // Stable save keys and Apple product IDs. Order is shared by both shop layouts.
    internal static readonly (string id, string name, string product, string fallback)[] Skins =
    {
        ("beard", "Beard", null, null),
        ("turtle", "Turtle", SkinPurchaseManager.TurtleProductId, "$0.29"),
        ("sun_ducker", "Sun Ducker", SkinPurchaseManager.SunDuckerProductId, "$4.99"),
        ("stripes", "Stripes", SkinPurchaseManager.StripesProductId, "$5.00"),
        ("burponaut", "Burponaut", "com.alvin.entropy.skin.burponaut", "$10.00"),
        ("flipshred", "Flipshred", "com.alvin.entropy.skin.flipshred", "$15.00"),
        ("solmolt", "Solmolt", "com.alvin.entropy.skin.solmolt", "$20.00"),
        ("nova", "Nova", "com.alvin.entropy.skin.nova", "$0.99"),
        ("ember", "Ember", "com.alvin.entropy.skin.ember", "$0.99")
    };

    internal static string Normalize(string id)
    {
        foreach (var skin in Skins)
            if (id == skin.id) return id;
        return "beard";
    }

    internal static string SkinForProduct(string product)
    {
        if (product != null)
            foreach (var skin in Skins)
                if (skin.product == product) return skin.id;
        return null;
    }

    internal static bool HasCharacterModel(string id) =>
        id == "burponaut" || id == "flipshred" || id == "solmolt" || id == "nova" || id == "ember";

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
