using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public sealed class VoidFlagshipAssets : AssetPostprocessor
{
    private const string Model = "Assets/Models/Environment/VoidFlagship/";
    private const string Prefabs = "Assets/Prefabs/Environment/";
    private const string Resource = "Assets/Game/Resources/Boundary/VoidFlagship.prefab";

    private void OnPreprocessModel()
    {
        if (assetPath != Model + "VoidFlagship.fbx") return;
        var importer = (ModelImporter)assetImporter;
        importer.bakeAxisConversion = true;
        importer.importAnimation = false;
        importer.importCameras = importer.importLights = false;
        importer.importTangents = ModelImporterTangents.CalculateMikk;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.meshCompression = ModelImporterMeshCompression.Off;
    }

    private void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(Model, StringComparison.Ordinal)) return;
        var texture = (TextureImporter)assetImporter;
        texture.maxTextureSize = 2048;
        texture.sRGBTexture = !assetPath.EndsWith("MetallicSmoothness.png") && !assetPath.EndsWith("Normal.png");
        if (assetPath.EndsWith("Normal.png")) texture.textureType = TextureImporterType.NormalMap;
        texture.alphaIsTransparency = false;
        texture.mipmapEnabled = true;
        texture.wrapMode = TextureWrapMode.Clamp;
    }

    // Defer dependent prefab writes until the FBX subassets are available.
    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] old)
    {
        if (Array.IndexOf(imported, Model+"VoidFlagship.fbx") >= 0)
            EditorApplication.delayCall += RebuildChangedModel;
    }

    private static string SourceDigest()
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(Model+"VoidFlagship.fbx");
        return Convert.ToBase64String(sha.ComputeHash(stream));
    }

    private static void RebuildChangedModel()
    {
        var importer = AssetImporter.GetAtPath(Prefabs+"VoidFlagship.prefab");
        if (!importer || importer.userData != SourceDigest()) Rebuild();
    }

    [MenuItem("Boundary/Art/Rebuild Void Flagship")]
    public static void Rebuild()
    {
        AssetDatabase.Refresh();
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Model+"VoidFlagship.fbx");
        if (!source) throw new InvalidOperationException("Missing flagship FBX");
        var material = MaterialAsset("Armor", "Boundary/Void Flagship");
        foreach (var pair in new[] { ("_BaseMap","Albedo"), ("_BumpMap","Normal"),
                     ("_MetallicGlossMap","MetallicSmoothness"), ("_EmissionMap","Emission") })
            material.SetTexture(pair.Item1, AssetDatabase.LoadAssetAtPath<Texture2D>(Model+pair.Item2+".png"));
        EditorUtility.SetDirty(material);
        var particle = MaterialAsset("Particles", "Universal Render Pipeline/Particles/Unlit");
        particle.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(
            "Assets/Items/Effects/EffectTexturesAndPrefabs/Textures/SparkParticle.png"));
        particle.SetFloat("_Surface",1);
        particle.SetFloat("_Blend",2);
        particle.SetFloat("_SrcBlend",(int)BlendMode.SrcAlpha);
        particle.SetFloat("_DstBlend",(int)BlendMode.One);
        particle.SetFloat("_ZWrite",0);
        particle.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        particle.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(particle);
        var root = new GameObject("VoidFlagship");
        var template = Object.Instantiate(source);
        try
        {
            var controller = new SerializedObject(root.AddComponent<VoidFlagshipController>());
            var meshes = template.GetComponentsInChildren<MeshFilter>().ToDictionary(m=>m.name);
            var parts = new List<VoidFlagshipDestructiblePart>();
            foreach (var entry in meshes.OrderBy(p=>p.Key, StringComparer.Ordinal))
            {
                bool core = entry.Key.StartsWith("Core_Indestructible_", StringComparison.Ordinal);
                if (!core && !entry.Key.EndsWith("_T0",StringComparison.Ordinal)) continue;
                MeshFilter intact = entry.Value;
                var obj = new GameObject(entry.Key);
                obj.layer = LayerMask.NameToLayer("Ground");
                obj.tag = "Wall";
                obj.transform.SetParent(root.transform,false);
                obj.transform.SetPositionAndRotation(intact.transform.position,intact.transform.rotation);
                obj.transform.localScale = intact.transform.lossyScale;
                var collider = obj.AddComponent<MeshCollider>();
                collider.sharedMesh = intact.sharedMesh;
                collider.convex = core;
                var visual = new GameObject("Armor");
                visual.transform.SetParent(obj.transform,false);
                var skin = visual.AddComponent<MeshFilter>();
                skin.sharedMesh = intact.sharedMesh;
                var renderer = visual.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                if (core) continue;
                var part = obj.AddComponent<VoidFlagshipDestructiblePart>();
                var data = new SerializedObject(part);
                string prefix = entry.Key.Substring(0, entry.Key.Length-2);
                data.FindProperty("slot").intValue = parts.Count;
                Set(data,"skin",skin); Set(data,"armor",renderer); Set(data,"surface",collider);
                void Variants(string meshProperty,string offsetProperty,string suffix,int count)
                {
                    var variants = data.FindProperty(meshProperty);
                    var offsets = data.FindProperty(offsetProperty);
                    variants.arraySize = offsets.arraySize = count;
                    for (int i=0;i<count;i++)
                    {
                        MeshFilter mesh = meshes[prefix+suffix+i];
                        variants.GetArrayElementAtIndex(i).objectReferenceValue = mesh.sharedMesh;
                        offsets.GetArrayElementAtIndex(i).vector3Value =
                            obj.transform.InverseTransformPoint(mesh.transform.position);
                    }
                }
                Variants("stages","stageOffsets","T",3);
                Variants("fragments","fragmentOffsets","Debris_",5);
                data.ApplyModifiedPropertiesWithoutUndo();
                parts.Add(part);
            }
            if (parts.Count != 24) throw new InvalidOperationException("Expected 24 fracture slots");
            var slots = controller.FindProperty("modules");
            slots.arraySize = parts.Count;
            for (int i=0;i<parts.Count;i++) slots.GetArrayElementAtIndex(i).objectReferenceValue = parts[i];
            var anchor = new GameObject("Dyson absorption focus").transform;
            anchor.SetParent(root.transform,false);
            anchor.localPosition = Vector3.down*12.5f;
            Set(controller,"absorptionAnchor",anchor);
            Set(controller,"hullMaterial",material);
            foreach (var item in new[]{("sparks",18,6f,.25f),("burst",24,12f,.38f),("trail",32,1.5f,.55f)})
            {
                var fx = ParticlePrefab(item.Item1,item.Item2,item.Item3,item.Item4,particle);
                var child = (GameObject)PrefabUtility.InstantiatePrefab(fx,root.transform);
                Set(controller,item.Item1,child.GetComponent<ParticleSystem>());
            }
            var audio = controller.FindProperty("emitters");
            audio.arraySize = 3;
            for (int i=0;i<audio.arraySize;i++)
            {
                var emitter = new GameObject("Impact audio");
                emitter.transform.SetParent(root.transform,false);
                var speaker = emitter.AddComponent<AudioSource>();
                speaker.playOnAwake=false; speaker.spatialBlend=1; speaker.dopplerLevel=0;
                speaker.minDistance=4; speaker.maxDistance=65;
                audio.GetArrayElementAtIndex(i).objectReferenceValue=speaker;
            }
            controller.ApplyModifiedPropertiesWithoutUndo();
            var prefab = PrefabUtility.SaveAsPrefabAsset(root,Prefabs+"VoidFlagship.prefab");
            // The Coliseum is built into Game at runtime. A Resources variant keeps the
            // canonical art prefab directly editable and serializes its build dependency.
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try { PrefabUtility.SaveAsPrefabAsset(instance,Resource); }
            finally { Object.DestroyImmediate(instance); }
            AssetDatabase.SaveAssets();
            var importer = AssetImporter.GetAtPath(Prefabs+"VoidFlagship.prefab");
            importer.userData = SourceDigest();
            AssetDatabase.WriteImportSettingsIfDirty(importer.assetPath);
        }
        finally { Object.DestroyImmediate(template); Object.DestroyImmediate(root); }
    }

    private static Material MaterialAsset(string name,string shaderName)
    {
        string path = Model+name+".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material) return material;
        material=new Material(Shader.Find(shaderName)) {name=name};
        AssetDatabase.CreateAsset(material,path);
        return material;
    }

    private static void Set(SerializedObject obj,string field,Object value) =>
        obj.FindProperty(field).objectReferenceValue=value;

    private static GameObject ParticlePrefab(string name,int limit,float speed,float life,Material material)
    {
        var go = new GameObject("Flagship "+name);
        try
        {
            var system = go.AddComponent<ParticleSystem>();
            var main = system.main;
            main.playOnAwake=false; main.loop=false; main.maxParticles=limit;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.startSpeed=new ParticleSystem.MinMaxCurve(speed*.4f,speed);
            main.startLifetime=life; main.startSize=new ParticleSystem.MinMaxCurve(.07f,.23f);
            main.startColor=new Color(1.5f,.33f,2.5f,.8f);
            main.gravityModifier=.24f;
            var emission=system.emission; emission.enabled=false;
            var shape=system.shape; shape.shapeType=ParticleSystemShapeType.Sphere; shape.radius=.18f;
            var fade=system.sizeOverLifetime; fade.enabled=true;
            fade.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,1,1,0));
            var renderer=go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial=material;
            renderer.renderMode=ParticleSystemRenderMode.Stretch;
            renderer.velocityScale=.065f; renderer.lengthScale=1.5f;
            return PrefabUtility.SaveAsPrefabAsset(go,Prefabs+"Flagship-"+name+".prefab");
        }
        finally { Object.DestroyImmediate(go); }
    }
}
