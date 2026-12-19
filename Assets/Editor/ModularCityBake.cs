using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class ModularCityBake
{
    // Editor command for an isolated Unity process. The Game scene is built at runtime.
    public static void Run()
    {
        try { Bake(); }
        catch (Exception error)
        {
            var output = Environment.GetEnvironmentVariable("BOUNDARY_PLAYTEST_OUTPUT");
            if (!string.IsNullOrEmpty(output))
            {
                var frame = new System.Diagnostics.StackTrace(error, true).GetFrames()?
                    .FirstOrDefault(f => f.GetFileName()?.EndsWith(".cs") == true);
                File.WriteAllText(Path.Combine(output, "bake-status.txt"),
                    $"status=failed type={error.GetType().Name} file={Path.GetFileName(frame?.GetFileName())} line={frame?.GetFileLineNumber()}");
            }
            throw;
        }
    }

    private static void Bake()
    {
        if (Application.isPlaying || !Application.isBatchMode)
            throw new InvalidOperationException("Run the bake in a separate batch Editor.");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var root = new GameObject("Coliseum bake layout");
        ColiseumMap.Build(root.transform, true);
        var geometry = root.transform.Find("Coliseum geometry");
        var modules = geometry.GetComponentsInChildren<ModularCityTile>(true);
        if (modules.Length == 0) throw new InvalidOperationException("Empty bake layout");

        var tiles = new ModularCityLightmaps.Tile[modules.Length];
        var renderers = new MeshRenderer[modules.Length];
        for (int i = 0; i < modules.Length; i++)
        {
            var module = modules[i];
            var mesh = module.GetComponent<MeshFilter>().sharedMesh;
            if (!mesh.HasVertexAttribute(VertexAttribute.TexCoord1))
                throw new InvalidOperationException("Missing UV2 on " + mesh.name);
            var instance = new GameObject(module.name, typeof(MeshFilter), typeof(MeshRenderer));
            instance.transform.SetPositionAndRotation(module.transform.position, module.transform.rotation);
            instance.transform.localScale = module.transform.lossyScale;
            instance.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = instance.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = module.GetComponent<MeshRenderer>().sharedMaterial;
            GameObjectUtility.SetStaticEditorFlags(instance, StaticEditorFlags.ContributeGI);
            renderer.receiveGI = ReceiveGI.Lightmaps;
            renderers[i] = renderer;
            tiles[i].mesh = mesh;
            tiles[i].localPose = geometry.worldToLocalMatrix * module.transform.localToWorldMatrix;
        }
        UnityEngine.Object.DestroyImmediate(root);
        var light = new GameObject("Baked city fill", typeof(Light)).GetComponent<Light>();
        light.type = LightType.Directional;
        light.lightmapBakeType = LightmapBakeType.Baked;
        light.transform.rotation = Quaternion.Euler(32, -128, 0);
        light.color = new Color(.72f, .78f, 1f);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.24f, .25f, .36f);
        const string folder = "Assets/Game/Art/ColiseumBake";
        Directory.CreateDirectory(folder);
        AssetDatabase.Refresh();
        var settings = new LightingSettings { bakedGI = true, realtimeGI = false,
            directionalityMode = LightmapsMode.NonDirectional, lightmapResolution = 2,
            lightmapMaxSize = 1024, directSampleCount = 16, indirectSampleCount = 32,
            environmentSampleCount = 32, maxBounces = 2 };
        const string settingsPath = folder + "/CityLighting.lighting";
        var existingSettings = AssetDatabase.LoadAssetAtPath<LightingSettings>(settingsPath);
        if (!existingSettings) AssetDatabase.CreateAsset(settings, settingsPath);
        else { EditorUtility.CopySerialized(settings, existingSettings); settings = existingSettings; }
        Lightmapping.lightingSettings = settings;
        if (!EditorSceneManager.SaveScene(scene, folder + "/CityBake.unity") || !Lightmapping.Bake())
            throw new InvalidOperationException("Coliseum lighting bake failed");
        var maps = LightmapSettings.lightmaps;
        for (int i = 0; i < tiles.Length; i++)
        {
            var renderer = renderers[i];
            if (renderer.lightmapIndex >= maps.Length || renderer.lightmapIndex < 0 ||
                !maps[renderer.lightmapIndex].lightmapColor)
                throw new InvalidOperationException("Unassigned tile " + i);
            tiles[i].map = renderer.lightmapIndex;
            tiles[i].atlas = renderer.lightmapScaleOffset;
        }
        const string path = "Assets/Game/Resources/ModularCity/CityLightmaps.asset";
        var data = AssetDatabase.LoadAssetAtPath<ModularCityLightmaps>(path);
        if (!data) { data = ScriptableObject.CreateInstance<ModularCityLightmaps>(); AssetDatabase.CreateAsset(data, path); }
        data.colors = maps.Select(map => map.lightmapColor).ToArray();
        data.tiles = tiles;
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene);
        var output = Environment.GetEnvironmentVariable("BOUNDARY_PLAYTEST_OUTPUT");
        if (!string.IsNullOrWhiteSpace(output))
            File.WriteAllText(Path.Combine(output,"bake-status.txt"),
                $"status=complete tiles={tiles.Length} atlases={maps.Length} unassigned=0");
    }
}
