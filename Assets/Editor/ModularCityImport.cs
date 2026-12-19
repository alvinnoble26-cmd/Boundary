using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class ModularCityImport : AssetPostprocessor
{
    const string Source = "Assets/Art/ModularCity";
    const string Output = "Assets/Game/Resources/ModularCity";
    static readonly string[] Names = { "FloorSlab", "WallPanel", "AtriumGlass", "Pillar", "TrimLedge", "RingBridge" };

    void OnPreprocessModel()
    {
        if (assetPath.StartsWith(Source + "/", StringComparison.Ordinal))
        {
            var model = (ModelImporter)assetImporter;
            model.generateSecondaryUV = true;
            model.isReadable = true;
        }
    }

    [MenuItem("Boundary/Art/Rebuild modular Coliseum tiles")]
    public static void Build()
    {
        if (!AssetDatabase.IsValidFolder(Output))
            AssetDatabase.CreateFolder("Assets/Game/Resources", "ModularCity");
        var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(Source + "/CityAtlas.png");
        foreach (var name in Names)
        {
            var intact = Load(name, "Intact").Single();
            var pieces = Load(name, "Fractured");
            if (pieces.Length != 8) throw new InvalidOperationException(name);
            var tile = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer), typeof(BoxCollider), typeof(ModularCityTile));
            try
            {
                tile.GetComponent<MeshFilter>().sharedMesh = Fit(intact, name, out var bounds);
                tile.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor(name == "AtriumGlass", atlas);
                var module = tile.GetComponent<ModularCityTile>();
                module.fragments = new Mesh[pieces.Length];
                module.centers = new Vector3[pieces.Length];
                module.spans = new Vector3[pieces.Length];
                Vector3 scale = new Vector3(1/bounds.size.x, 1/bounds.size.y, 1/bounds.size.z);
                for (int i=0; i<pieces.Length; i++)
                {
                    module.fragments[i] = Fit(pieces[i], name + "_Shard" + i, out var piece);
                    module.centers[i] = Vector3.Scale(piece.center-bounds.center, scale);
                    module.spans[i] = Vector3.Scale(piece.size, scale);
                }
                GameObjectUtility.SetStaticEditorFlags(tile, StaticEditorFlags.ContributeGI);
                PrefabUtility.SaveAsPrefabAsset(tile, Output + "/" + name + ".prefab");
            }
            finally { UnityEngine.Object.DestroyImmediate(tile); }
        }
        AssetDatabase.SaveAssets();
    }

    static MeshFilter[] Load(string name, string kind) =>
        AssetDatabase.LoadAssetAtPath<GameObject>($"{Source}/{name}_{kind}.fbx")
            .GetComponentsInChildren<MeshFilter>().OrderBy(m => m.name, StringComparer.Ordinal).ToArray();

    static Mesh Fit(MeshFilter filter, string name, out Bounds bounds)
    {
        var mesh = UnityEngine.Object.Instantiate(filter.sharedMesh);
        var points = mesh.vertices;
        for (int i=0; i<points.Length; i++) points[i] = filter.transform.TransformPoint(points[i]);
        bounds = new Bounds(points[0], Vector3.zero);
        foreach (var point in points) bounds.Encapsulate(point);
        var s = bounds.size;
        var scale = new Vector3(1/s.x, 1/s.y, 1/s.z);
        for (int i=0; i<points.Length; i++) points[i] = Vector3.Scale(points[i]-bounds.center, scale);
        mesh.vertices = points;
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        mesh.name = name;
        var path = $"{Output}/{name}.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (!existing) { AssetDatabase.CreateAsset(mesh,path); return mesh; }
        EditorUtility.CopySerialized(mesh, existing);
        UnityEngine.Object.DestroyImmediate(mesh);
        return existing;
    }

    static Material MaterialFor(bool glass, Texture2D atlas)
    {
        var path = Output + (glass ? "/Glass.mat" : "/City.mat");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat,path);
        }
        mat.SetTexture("_BaseMap",atlas);
        mat.enableInstancing = true;
        if (glass)
        {
            mat.SetFloat("_Surface",1);
            mat.SetFloat("_SrcBlend",(int)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite",0);
            mat.SetColor("_BaseColor",new Color(1,1,1,.38f));
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType","Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }
}
