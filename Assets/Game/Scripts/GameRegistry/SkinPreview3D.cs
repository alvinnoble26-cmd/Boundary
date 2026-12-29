using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(RawImage))]
public sealed partial class SkinPreview3D : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
{
    private const int PreviewLayer = 30;
    private const float DragSpeed = 0.22f;
    private const float AutomaticRotationSpeed = 2.5f;
    private static int nextPreviewIndex;

    private RenderTexture texture;
    private GameObject previewWorld;
    private GameObject modelPivot;
    private Camera previewCamera;
    private bool dragging, reducedMotion;
    private Fx previewCue;
    private int pose;
    private float elapsed;
    private float yaw = 18f;
    private float pitch = -4f;

    public void Initialize(string skinId) => Initialize(skinId, false);

    internal void Initialize(string skinId, bool inAscent, bool portrait=false)
    {
        bool character = SkinAssetCatalog.HasCharacterModel(skinId);
        texture = new RenderTexture(portrait ? 192 : character ? 480 : 384, portrait ? 256 : character ? 640 : 512, 16, RenderTextureFormat.ARGB32)
        {
            name = "SkinPreview_" + skinId,
            antiAliasing = 2,
            useMipMap = false
        };
        texture.Create();

        RawImage image = GetComponent<RawImage>();
        image.texture = texture;
        image.color = Color.white;
        image.raycastTarget = !portrait;

        previewWorld = new GameObject("SkinPreviewWorld_" + skinId);
        previewWorld.hideFlags = HideFlags.HideAndDontSave;
        previewWorld.transform.position = new Vector3(10000f + nextPreviewIndex++ * 20f, -10000f, 10000f);
        SetLayer(previewWorld);

        modelPivot = new GameObject("RotatableSkin");
        modelPivot.transform.SetParent(previewWorld.transform, false);
        SetLayer(modelPivot);

        var reward = AscentCatalog.Load().Find(skinId);
        previewCue = skinId switch
        {
            "nova" => Fx.NovaSpin, "ember" => Fx.EmberLeap,
            "road-250" => Fx.Clasp, "road-1000" => Fx.Cable, "road-50" => Fx.Swatch,
            _ when skinId != null && skinId.StartsWith("tint-", System.StringComparison.Ordinal) => Fx.Swatch,
            _ => reward?.Skin == true ? AscentPanel.ItemSound(skinId) : Fx.Spin
        };
        reducedMotion = (inAscent || reward != null) && !AscentPanel.GalleryMotion;
        pose = AscentStyle.Pose(skinId);
        if (pose>0) BuildBeard();
        else if (reward?.Skin==true)
        {
            yaw = -15;
            AscentSuit.Create(modelPivot.transform,skinId);
        }
        else if (character)
        {
            yaw = skinId == "burponaut" ? -23f : skinId == "solmolt" ? -8f : -11f;
            pitch = -2f;
            var model = CharacterSkinArt.Create(skinId, modelPivot.transform);
            if (!model) BuildBeard();
            else if (skinId == "burponaut") model.transform.localRotation = Quaternion.Euler(0, 0, -9);
        }
        else if (skinId == "sun_ducker") BuildSunDucker();
        else if (skinId == "turtle") BuildTurtle();
        else if (skinId == "stripes") BuildStripes();
        else BuildBeard(AscentCatalog.Load().Find(skinId) != null ? AscentStyle.Tint(skinId) : (Color?)null);

        CreateLightingAndCamera();
        if (inAscent || reward != null) previewCamera.backgroundColor = Color.clear;
        if (portrait) reducedMotion = true;
        // The original capsule bodies extend below the old carousel's portrait crop.
        if (reward != null || (inAscent && !character))
        {
            previewCamera.transform.localPosition = new Vector3(0,.12f,4.6f);
            previewCamera.transform.LookAt(modelPivot.transform.position + Vector3.up*.04f);
            previewCamera.fieldOfView = pose>0 ? 42 : 35;
            if (pose>0) previewCamera.transform.LookAt(modelPivot.transform.position + Vector3.up*.33f);
        }
        if (character)
        {
            // Give the wing and scarf tips room without shrinking the older skins.
            float width = skinId == "nova" || skinId == "ember" ? 2.32f : skinId == "solmolt" ? 2.82f : skinId == "flipshred" ? 2.32f : 2.06f;
            previewCamera.transform.localPosition = new Vector3(0, .10f, 5f);
            previewCamera.transform.localRotation = Quaternion.Euler(0, 180, 0);
            previewCamera.fieldOfView = 2f * Mathf.Atan(width / (10f * texture.width / texture.height)) * Mathf.Rad2Deg;
        }
        ApplyRotation();
        if (!isActiveAndEnabled) SetPreviewActive(false);
    }

    internal void FreezePortrait()
    {
        enabled = false;
        if (previewWorld) previewWorld.SetActive(false);
    }

    internal void PoseForDuel(float side)
    {
        previewCamera.backgroundColor = Color.clear;
        GetComponent<RawImage>().raycastTarget = false;
        yaw = side * 19f;
        ApplyRotation();
    }

    private void Update()
    {
        if (modelPivot == null || reactor) return;
        if (!dragging && !reducedMotion)
        {
            if (pose>0)
            {
                elapsed+=Time.unscaledDeltaTime;
                AscentStyle.Victory(pose,Mathf.Repeat(elapsed,2.25f)/1.45f,out var position,out var rotation);
                modelPivot.transform.localPosition=position;
                modelPivot.transform.localRotation=Quaternion.Euler(pitch,yaw,0)*rotation;
                return;
            }
            yaw += AutomaticRotationSpeed * Time.unscaledDeltaTime;
            ApplyRotation();
        }
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        dragging = true;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (dragging && !reactor && (eventData.position - eventData.pressPosition).sqrMagnitude > 6400)
            SfxManager.Cue(previewCue,.26f);
        dragging = false;
    }

    public void OnDrag(PointerEventData eventData)
    {
        // This rectangle is exclusively for rotating the displayed character.
        // Swipe between skins on the surrounding purple panel instead.
        if (modelPivot == null || reactor) return;
        yaw -= eventData.delta.x * DragSpeed;
        pitch = Mathf.Clamp(pitch - eventData.delta.y * DragSpeed * .45f, -22f, 22f);
        ApplyRotation();
    }

    private void ApplyRotation()
    {
        modelPivot.transform.localRotation = Quaternion.Euler(pitch, yaw, 0f);
    }

    private void BuildBeard(Color? tint = null)
    {
        Material body = MakeMaterial("Beard Body", tint ?? new Color(.48f, .46f, .48f), .62f, .05f);
        Material visor = MakeMaterial("Beard Visor", new Color(.035f, .038f, .045f), .26f, .15f);
        CreatePrimitive("Body", PrimitiveType.Capsule, Vector3.zero, Vector3.one, Vector3.zero, body);
        CreatePrimitive("Visor", PrimitiveType.Cube, new Vector3(0f, .5f, .45f),
            new Vector3(.5f, .2f, .2f), Vector3.zero, visor);
    }

    private void BuildStripes()
    {
        SkinAssetCatalog catalog = SkinAssetCatalog.Load();
        if (catalog == null || catalog.stripesBodyMaterial == null)
        {
            Debug.LogError("[SkinPreview] Stripes material is missing from SkinAssetCatalog.");
            BuildBeard();
            return;
        }
        CreatePrimitive("Body", PrimitiveType.Capsule, Vector3.zero, Vector3.one,
            Vector3.zero, catalog.stripesBodyMaterial);
        Material visor = MakeMaterial("Stripes Visor", new Color(.035f, .038f, .045f), .26f, .15f);
        CreatePrimitive("Visor", PrimitiveType.Cube, new Vector3(0f, .5f, .45f),
            new Vector3(.5f, .2f, .2f), Vector3.zero, visor);
    }

    private void BuildSunDucker()
    {
        Material body = MakeMaterial("Sun Ducker Body", new Color(.58f, .56f, .52f), .48f, .02f);
        Material red = MakeMaterial("Sun Ducker Red", new Color(.95f, .12f, .055f), .42f, .04f);
        Material orange = MakeMaterial("Sun Ducker Orange", new Color(1f, .28f, .05f), .45f, .03f);

        CreatePrimitive("Body", PrimitiveType.Capsule, Vector3.zero, Vector3.one, Vector3.zero, body);
        CreatePrimitive("Top", PrimitiveType.Cube, new Vector3(0f, .75f, 0f),
            new Vector3(.5f, .5f, .5f), Vector3.zero, red);
        CreatePrimitive("Top Middle", PrimitiveType.Cube, new Vector3(0f, .7f, 0f),
            new Vector3(.6f, .5f, .6f), Vector3.zero, orange);
        CreatePrimitive("Top Crown", PrimitiveType.Cube, new Vector3(0f, .65f, 0f),
            new Vector3(.7f, .5f, .7f), Vector3.zero, red);
        SunDuckerDemonVisual.Build(modelPivot.transform, PreviewLayer);
    }

    private void BuildTurtle()
    {
        SkinAssetCatalog catalog = SkinAssetCatalog.Load();
        if (catalog == null || catalog.turtleModel == null)
        {
            Debug.LogError("[SkinPreview] Turtle scene model is missing from SkinAssetCatalog.");
            BuildBeard();
            return;
        }

        Material bodyMaterial = catalog.turtleBodyMaterial != null
            ? catalog.turtleBodyMaterial
            : MakeMaterial("Turtle Body Fallback", new Color(.32f, .48f, .3f), .45f, 0f);
        CreatePrimitive("Turtle Body", PrimitiveType.Capsule, Vector3.zero,
            Vector3.one, Vector3.zero, bodyMaterial);

        // These are the exact child transforms and material override serialized
        // under Game.unity's skins/Turtle object.
        CreateTurtleScenePiece(catalog, "Turtle",
            new Vector3(-.007f, -.2f, .53f), new Vector3(.73f, 1.12f, .7f),
            new Vector3(-90f, 0f, 0f));
        CreateTurtleScenePiece(catalog, "Turtle (1)",
            new Vector3(-.007f, -.24f, .17f), new Vector3(.58f, 1f, .2f),
            new Vector3(9f, 0f, 0f));
    }

    private GameObject CreateTurtleScenePiece(SkinAssetCatalog catalog, string objectName,
        Vector3 position, Vector3 scale, Vector3 euler)
    {
        GameObject piece = UnityEngine.Object.Instantiate(
            catalog.turtleModel, modelPivot.transform, false);
        piece.name = objectName;
        piece.transform.localPosition = position;
        piece.transform.localScale = scale;
        piece.transform.localEulerAngles = euler;
        SetLayer(piece);
        foreach (Collider collider in piece.GetComponentsInChildren<Collider>(true))
            DestroyPreviewObject(collider);
        if (catalog.turtleAccentMaterial != null)
        {
            foreach (Renderer renderer in piece.GetComponentsInChildren<Renderer>(true))
                renderer.sharedMaterial = catalog.turtleAccentMaterial;
        }
        return piece;
    }

    private void CreateLightingAndCamera()
    {
        GameObject cameraObject = new GameObject("PreviewCamera");
        cameraObject.transform.SetParent(previewWorld.transform, false);
        cameraObject.transform.localPosition = new Vector3(0f, .25f, 4f);
        cameraObject.transform.LookAt(previewWorld.transform.position + Vector3.up * .18f);
        SetLayer(cameraObject);
        previewCamera = cameraObject.AddComponent<Camera>();
        previewCamera.clearFlags = CameraClearFlags.SolidColor;
        previewCamera.backgroundColor = new Color(.022f, .008f, .05f, 1f);
        previewCamera.cullingMask = 1 << PreviewLayer;
        previewCamera.fieldOfView = 30f;
        previewCamera.nearClipPlane = .1f;
        previewCamera.farClipPlane = 20f;
        previewCamera.targetTexture = texture;

        CreateLight("Key Light", new Vector3(-2f, 3f, 3f), 1.7f, new Color(1f, .9f, .78f));
        CreateLight("Rim Light", new Vector3(2.5f, 1.5f, -2f), 1.15f, new Color(.55f, .3f, 1f));
    }

    private void CreateLight(string lightName, Vector3 position, float intensity, Color color)
    {
        GameObject lightObject = new GameObject(lightName);
        lightObject.transform.SetParent(previewWorld.transform, false);
        lightObject.transform.localPosition = position;
        lightObject.transform.LookAt(previewWorld.transform.position);
        SetLayer(lightObject);
        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = intensity;
        light.color = color;
        light.cullingMask = 1 << PreviewLayer;
    }

    private GameObject CreatePrimitive(string objectName, PrimitiveType type, Vector3 position,
        Vector3 scale, Vector3 euler, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = objectName;
        part.transform.SetParent(modelPivot.transform, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        part.transform.localEulerAngles = euler;
        SetLayer(part);
        Collider collider = part.GetComponent<Collider>();
        if (collider != null) DestroyPreviewObject(collider);
        Renderer renderer = part.GetComponent<Renderer>();
        if (renderer != null) renderer.sharedMaterial = material;
        return part;
    }

    private System.Collections.Generic.List<Material> previewMaterials;

    private Material MakeMaterial(string materialName, Color color, float smoothness,
        float metallic, bool emission = false)
    {
        Material instance = SkinAssetCatalog.CreateRuntimeColorMaterial(materialName, color,
            smoothness, metallic, emission);
        if (instance) (previewMaterials ??= new(3)).Add(instance);
        return instance;
    }

    private static void SetLayer(GameObject target)
    {
        target.layer = PreviewLayer;
        foreach (Transform child in target.transform) SetLayer(child.gameObject);
    }

    private void OnEnable()
    {
        SetPreviewActive(true);
    }

    private void OnDisable()
    {
        dragging = false;
        SetPreviewActive(false);
    }

    private void SetPreviewActive(bool visible)
    {
        if (previewCamera) previewCamera.enabled = visible;
        if (modelPivot) modelPivot.SetActive(visible);
    }

    private void OnDestroy()
    {
        if (previewCamera != null) previewCamera.targetTexture = null;
        if (rotorMeshes != null) foreach (var mesh in rotorMeshes) DestroyPreviewObject(mesh);
        if (texture != null)
        {
            texture.Release();
            DestroyPreviewObject(texture);
        }
        if (previewWorld != null) DestroyPreviewObject(previewWorld);
        if (previewMaterials != null)
            foreach (var instance in previewMaterials)
                if (instance) DestroyPreviewObject(instance);
    }

    private static void DestroyPreviewObject(Object previewObject)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            DestroyImmediate(previewObject);
            return;
        }
#endif
        Destroy(previewObject);
    }
}
