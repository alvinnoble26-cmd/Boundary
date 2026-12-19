using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>Renders authored frames from the same models used by the live player.</summary>
internal sealed partial class VictoryCinematicRender : IDisposable
{
    private const int Width = 1280;
    private const int Height = 720;
    private const int Fps = 30;
    private const string GameScene = "Assets/Game/Scenes/Game.unity";
    private const string PlayerPrefab = "Assets/Items/Models & Prefabs/Player.prefab";
    private const string StageShader = "Assets/Game/Editor/VictoryCinematics/VictoryStage.shader";
    internal static readonly string[] Skins = { "beard", "sun_ducker", "turtle", "stripes" };
    private static readonly float[] Lengths = { 3.47f, 4.47f, 3.47f, 8.07f };

    private readonly string skin;
    private readonly Scene scene;
    private readonly Camera camera;
    private readonly RenderTexture target;
    private readonly Texture2D frame;
    private readonly Transform actor;
    private readonly Material backdrop;
    private readonly Transform sky;
    private readonly Light key;
    private readonly Light fill;
    private readonly Light rim;
    private readonly Light spot;
    private readonly Material floorMaterial;
    private readonly GameObject platform;
    private readonly Transform[] debris = new Transform[16];
    private readonly Transform[] powder = new Transform[7];
    private readonly Transform sword;
    private readonly Vector3 swordStart;
    private readonly Quaternion swordStartRotation;
    private readonly float bladeTip;
    private readonly Transform glint;
    private readonly Material glintMaterial;
    private readonly Transform visorSweep;
    private readonly Material visorSweepMaterial;
    private readonly Transform sun;
    private readonly Transform corona;
    private readonly Material sunMaterial;
    private readonly Material coronaMaterial;
    private readonly Vector3 holeWorld = new(-6.6f, 2.54f, .15f);

    // Run in a disposable project copy. The source scene is opened for reading only.
    public static void Render()
    {
        string root = Environment.GetEnvironmentVariable("BOUNDARY_VICTORY_FRAMES");
        if (string.IsNullOrEmpty(root)) throw new ArgumentException("Set BOUNDARY_VICTORY_FRAMES.");
        string selection = Environment.GetEnvironmentVariable("BOUNDARY_VICTORY_SKIN");
        string frameList = Environment.GetEnvironmentVariable("BOUNDARY_VICTORY_FRAME_LIST");
        for (int index = 0; index < Skins.Length; index++)
        {
            string id = Skins[index];
            if (!string.IsNullOrEmpty(selection) && selection != id) continue;
            using var render = new VictoryCinematicRender(id);
            string output = Path.Combine(root, id);
            Directory.CreateDirectory(output);
            int count = Mathf.RoundToInt(Lengths[index] * Fps);
            if (string.IsNullOrWhiteSpace(frameList))
            {
                for (int n = 0; n < count; n++) render.Save(output, n);
            }
            else
            {
                foreach (string value in frameList.Split(','))
                {
                    if (int.TryParse(value, out int n) && n >= 0 && n < count) render.Save(output, n);
                }
            }
            Debug.Log("[Victory render] " + id + " → " + output);
        }
    }

    private VictoryCinematicRender(string id)
    {
        skin = id;
        scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.fog = false;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.18f, .20f, .25f);

        actor = new GameObject(id).transform;
        if (id == "beard" || id == "stripes")
        {
            Transform player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefab).transform;
            Transform capsule = Replica(player.Find("Visual/Tilt/Capsule"), actor);
            capsule.localPosition += player.Find("Visual/Tilt").localPosition;
            Replica(player.Find("eye"), actor);
            if (id == "stripes") capsule.GetComponent<Renderer>().sharedMaterial = SkinAssetCatalog.Load().stripesBodyMaterial;
        }
        else
        {
            Scene templates = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Additive);
            string name = id == "turtle" ? "Turtle" : "Sun Ducker";
            Transform source = PlayerAbilities.FindSkinTemplateInScene(templates, name);
            Transform model = Replica(source, actor);
            model.localPosition = Vector3.zero;
            model.localRotation = Quaternion.identity;
            model.localScale = Vector3.one;
            EditorSceneManager.CloseScene(templates, true);
            if (id == "sun_ducker") SunDuckerDemonVisual.Build(model);
        }

        Bounds bounds = VisibleBounds(actor);
        actor.position = Vector3.up * -bounds.min.y;

        camera = new GameObject("Victory camera").AddComponent<Camera>();
        camera.enabled = false;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.nearClipPlane = .06f;
        camera.farClipPlane = 65f;
        camera.aspect = (float)Width / Height;
        target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
        { antiAliasing = 4 };
        target.Create();
        frame = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        camera.targetTexture = target;
        camera.GetUniversalAdditionalCameraData().antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

        Shader fx = AssetDatabase.LoadAssetAtPath<Shader>(StageShader);
        backdrop = new Material(fx) { renderQueue = 1980 };
        backdrop.SetFloat("_Aspect", camera.aspect);
        sky = Primitive(PrimitiveType.Quad, "Atmosphere", backdrop).transform;
        key = Directional("Warm softbox", new(48, 148, 4), new(1, .80f, .63f), 2.0f, true);
        fill = Directional("Blue bounce", new(14, -146, 0), new(.46f, .59f, 1), .83f);
        rim = Directional("Rim", new(28, -24, 0), new(.38f, .62f, 1), 2.2f);
        spot = new GameObject("Moving practical").AddComponent<Light>();
        spot.type = LightType.Point;
        spot.range = 4.7f;
        spot.intensity = 0;

        Color tint = id == "turtle" ? new Color(.055f, .39f, .32f)
            : id == "sun_ducker" ? new Color(.42f, .10f, .055f)
            : new Color(.15f, .25f, .50f);
        backdrop.SetColor("_Tint", tint);
        floorMaterial = SkinAssetCatalog.CreateRuntimeColorMaterial("Basalt", new Color(.13f, .14f, .17f), .36f, .06f);
        platform = new GameObject("Basalt stage");
        var floor = Piece(PrimitiveType.Cylinder, "Central slab", new(0,-.17f,0), new(8.8f,.17f,8.8f), floorMaterial, platform.transform);
        floor.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        Piece(PrimitiveType.Cylinder, "Lower bevel", new(0,-.29f,0), new(9.05f,.09f,9.05f), floorMaterial, platform.transform);
        Material trim = SkinAssetCatalog.CreateRuntimeColorMaterial("Embedded guide lights", tint * .55f, .62f, .08f, true);
        Material joint = SkinAssetCatalog.CreateRuntimeColorMaterial("Grout", new Color(.043f,.049f,.062f), .40f, 0f);
        for (int i = -3; i <= 3; i++)
        {
            float offset = i * 1.13f;
            float span = Mathf.Sqrt(4.33f*4.33f-offset*offset) * 2;
            Piece(PrimitiveType.Cube, "Tile seam", new(offset,.002f,0), new(.012f,.004f,span), joint, platform.transform);
            Piece(PrimitiveType.Cube, "Tile seam", new(0,.002f,offset), new(span,.004f,.012f), joint, platform.transform);
        }
        for (int i = 0; i < 24; i++)
        {
            float angle = i * 15;
            Vector3 edge = Quaternion.Euler(0, angle, 0) * new Vector3(0,.005f,4.2f);
            var guide = Piece(PrimitiveType.Cube, "Slab inlay", edge, new(.28f,.008f,.026f), trim, platform.transform);
            guide.transform.localEulerAngles = new Vector3(0, angle, 0);
        }

        if (id is "turtle" or "sun_ducker")
        {
            for (int i = 0; i < debris.Length; i++)
            {
                var shard = Primitive(i % 3 == 0 ? PrimitiveType.Cube : PrimitiveType.Sphere,
                    "Basalt fragment", floorMaterial);
                shard.SetActive(false);
                debris[i] = shard.transform;
            }
            for (int i = 0; i < powder.Length; i++)
                powder[i] = Primitive(PrimitiveType.Quad, "Basalt dust", TransparentEffect(fx, 5, 3010)).transform;
        }
        if (id == "sun_ducker")
        {
            sword = actor.Find("Sun Ducker/DemonDetails/Firebrand Sword");
            if (!sword) throw new InvalidOperationException("The equipped Firebrand Sword is missing.");
            swordStart = sword.position;
            swordStartRotation = sword.rotation;
            MeshFilter tip = sword.Find("Flame Point").GetComponent<MeshFilter>();
            bladeTip = sword.InverseTransformPoint(tip.transform.TransformPoint(tip.sharedMesh.bounds.max)).y;
            // Animate the attached object itself after release. Materials, roll and origin are continuous.
            sword.SetParent(null, true);
        }
        else if (id == "beard")
        {
            glintMaterial = TransparentEffect(fx, 2, 3120);
            glint = Primitive(PrimitiveType.Quad, "Visor twinkle", glintMaterial).transform;
            visorSweepMaterial = TransparentEffect(fx, 4, 3110);
            visorSweep = Primitive(PrimitiveType.Quad, "Visor reflection", visorSweepMaterial).transform;
        }
        else if (id == "stripes")
        {
            sunMaterial = new Material(fx);
            sunMaterial.SetFloat("_Mode", 1);
            sun = Primitive(PrimitiveType.Sphere, "Photosphere", sunMaterial).transform;
            coronaMaterial = TransparentEffect(fx, 3, 3000);
            corona = Primitive(PrimitiveType.Quad, "Prominences and corona", coronaMaterial).transform;
        }
    }

    private void Save(string folder, int index)
    {
        float seconds = (float)index / Fps;
        backdrop.SetFloat("_Seconds", seconds);
        switch (skin)
        {
            case "beard": Beard(seconds); break;
            case "sun_ducker": SunDucker(seconds); break;
            case "turtle": Turtle(seconds); break;
            case "stripes": Stripes(seconds); break;
        }
        Billboard(sky, camera.transform.position + camera.transform.forward * 44, 44);
        RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        frame.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
        RenderTexture.active = previous;
        File.WriteAllBytes(Path.Combine(folder, $"{index:D04}.png"), frame.EncodeToPNG());
    }

    private void Shot(Vector3 position, Vector3 lookAt, float fov)
    {
        camera.fieldOfView = fov;
        camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(lookAt-position));
        backdrop.SetFloat("_ViewYaw", camera.transform.eulerAngles.y);
    }

    private void Billboard(Transform billboard, Vector3 origin, float distance)
    {
        float height = 2 * distance * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad) * 1.002f;
        billboard.SetPositionAndRotation(origin, camera.transform.rotation);
        billboard.localScale = new Vector3(height * camera.aspect, height, 1);
    }

    private static Transform Replica(Transform source, Transform parent)
    {
        if (!source) throw new InvalidOperationException("The registered skin asset is missing.");
        GameObject copy = Object.Instantiate(source.gameObject, parent, false);
        copy.name = source.name;
        copy.SetActive(true);
        foreach (Collider collider in copy.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
        return copy.transform;
    }

    private static Bounds VisibleBounds(Transform model)
    {
        var parts = model.GetComponentsInChildren<Renderer>();
        Bounds bounds = parts[0].bounds;
        foreach (Renderer part in parts)
            if (part.enabled) bounds.Encapsulate(part.bounds);
        return bounds;
    }

    private static Light Directional(string name, Vector3 euler, Color color, float intensity, bool shadows = false)
    {
        var light = new GameObject(name).AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.eulerAngles = euler;
        light.color = color;
        light.intensity = intensity;
        light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        light.shadowStrength = .78f;
        return light;
    }

    private static Material TransparentEffect(Shader shader, int mode, int queue)
    {
        var material = new Material(shader) { renderQueue = queue };
        material.SetFloat("_Mode", mode);
        material.SetFloat("_WriteDepth", 0f);
        return material;
    }

    private static GameObject Primitive(PrimitiveType kind, string name, Material material)
    {
        var item = GameObject.CreatePrimitive(kind);
        item.name = name;
        item.GetComponent<Renderer>().sharedMaterial = material;
        Object.DestroyImmediate(item.GetComponent<Collider>());
        return item;
    }

    private static GameObject Piece(PrimitiveType kind, string name, Vector3 position,
        Vector3 scale, Material material, Transform parent)
    {
        var item = Primitive(kind, name, material);
        item.transform.SetParent(parent, false);
        item.transform.localPosition = position;
        item.transform.localScale = scale;
        return item;
    }

    private static float Progress(float t, float start, float end) => Mathf.InverseLerp(start, end, t);
    private static float Ease(float t, float start, float end) => Mathf.SmoothStep(0, 1, Progress(t, start, end));

    public void Dispose()
    {
        camera.targetTexture = null;
        Object.DestroyImmediate(target);
        Object.DestroyImmediate(frame);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
    }
}
