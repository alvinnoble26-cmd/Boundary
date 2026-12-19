using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

internal static class DysonLotusAssets
{
    private const string ModelDirectory = "Assets/Game/Models/DysonSphere";
    private const string ModelPath = ModelDirectory + "/AlienDysonLotus.fbx";
    private const string PrefabPath = "Assets/Game/Resources/Boundary/AlienDysonLotus.prefab";

    [MenuItem("Boundary/Art/Rebuild Dyson Lotus Prefab")]
    public static void Build()
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        importer.importNormals = ModelImporterNormals.Import;
        importer.importTangents = ModelImporterTangents.None;
        importer.importAnimation = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.addCollider = false;
        importer.isReadable = false;
        importer.SaveAndReimport();

        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var solar = Shader.Find("Boundary/SolarCorona");
        var armor = Material("Mat_Dyson_Obsidian", lit, new Color(.045f, .065f, .11f), .85f, .78f);
        var gold = Material("Mat_Dyson_GoldTrim", lit, new Color(.88f, .56f, .23f), .92f, .68f,
            new Color(.32f, .12f, .028f));
        var core = Material("Mat_Dyson_SolarCore", solar, Color.white, 0f, 0f);
        var orbital = Material("Mat_Dyson_OrbitalViolet", lit, new Color(.23f, .07f, .49f), .35f, .7f,
            new Color(2f, .46f, 5.3f));
        var particles = Material("Mat_Dyson_Particles", Shader.Find("Universal Render Pipeline/Particles/Unlit"),
            Color.white, 0f, 0f, directory: "Assets/Game/Resources/Boundary");
        particles.SetFloat("_Surface", (float)BaseShaderGUI.SurfaceType.Transparent);
        particles.SetFloat("_Blend", (float)BaseShaderGUI.BlendMode.Additive);
        BaseShaderGUI.SetMaterialKeywords(particles);
        EditorUtility.SetDirty(particles);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (!model) throw new InvalidOperationException("Export the Dyson FBX before building its prefab.");
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
            foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                    slots[i] = slots[i].name switch
                    {
                        "ObsidianArmor" => armor,
                        "BrushedGoldTrim" => gold,
                        "SolarCore" => core,
                        "OrbitalViolet" => orbital,
                        _ => throw new InvalidOperationException($"Unexpected Dyson FBX material: {slots[i].name}")
                    };
                renderer.sharedMaterials = slots;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            if (!PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath))
                throw new InvalidOperationException("Could not save the Dyson resource prefab.");
            AssetDatabase.SaveAssets();
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    private static Material Material(string name, Shader shader, Color color, float metal, float smooth,
        Color emission = default, string directory = ModelDirectory)
    {
        if (!shader) throw new InvalidOperationException($"Missing shader for {name}.");
        string path = $"{directory}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metal);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smooth);
        if (emission.maxColorComponent > 0f)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission);
            // Retain URP's emission variant after material validation. These
            // dynamic renderers do not participate in the scene lightmap bake.
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
        }
        EditorUtility.SetDirty(material);
        return material;
    }
}
