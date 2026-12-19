using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>Scene-owned sky, character fill and selective bloom for the coliseum.</summary>
[DisallowMultipleComponent]
public sealed class ColiseumAtmosphere : MonoBehaviour
{
    private GameObject lightingRoot;
    private Material sky;
    private VolumeProfile profile;
    private Bloom bloom;
    private ColorAdjustments grade;
    private Light silhouette;
    private ColiseumLightingSettings settings;
    private bool ownsSettings;
#if UNITY_EDITOR
    private int appliedRevision;
#endif

    public static void Build(Transform root)
    {
        if (!root || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ||
            root.TryGetComponent<ColiseumAtmosphere>(out _))
            return;

        var shader = Resources.Load<Shader>("Boundary/ColiseumSky");
        if (!shader) throw new System.InvalidOperationException("Missing Boundary/ColiseumSky shader.");
        var owner = root.gameObject.AddComponent<ColiseumAtmosphere>();
        owner.Install(shader);
    }

    private void Install(Shader shader)
    {
        lightingRoot = new GameObject("Coliseum atmosphere");
        lightingRoot.transform.SetParent(transform, false);
        var shell = new GameObject("Violet firmament");
        shell.transform.SetParent(lightingRoot.transform, false);
        // The vertex shader follows the camera. The bounds include every playable camera
        // location so ordinary frustum and occlusion culling cannot truncate the sky.
        shell.transform.localScale = Vector3.one * 1800f;
        sky = new Material(shader) { name = "Violet sky and central dust", hideFlags = HideFlags.DontSave };
        sky.SetFloat("_CoreDepth", ColiseumVortex.CoreY);
        sky.SetTexture("_DustDetail", Resources.Load<Texture2D>("Boundary/ColiseumStardust"));
        shell.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        var renderer = shell.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = sky;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.allowOcclusionWhenDynamic = false;

        var fill = new GameObject("Cool silhouette fill");
        fill.transform.SetParent(lightingRoot.transform, false);
        fill.transform.localRotation = Quaternion.Euler(32f, -128f, 0f);
        silhouette = fill.AddComponent<Light>();
        silhouette.type = LightType.Directional;
        silhouette.color = new Color(0.72f, 0.78f, 1f);
        silhouette.shadows = LightShadows.None;

        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "Coliseum exposure and neon bloom";
        profile.hideFlags = HideFlags.DontSave;
        bloom = profile.Add<Bloom>();
        grade = profile.Add<ColorAdjustments>();
        settings = Resources.Load<ColiseumLightingSettings>(ColiseumLightingSettings.ResourceKey);
        if (!settings)
        {
            settings = ScriptableObject.CreateInstance<ColiseumLightingSettings>();
            settings.hideFlags = HideFlags.HideAndDontSave;
            ownsSettings = true;
        }
        ApplySettings();
        var volume = lightingRoot.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 3f;
        volume.sharedProfile = profile;
        RefreshScene();
    }

    private void ApplySettings()
    {
        grade.postExposure.Override(settings.exposure);
        bloom.threshold.Override(settings.bloomThreshold);
        bloom.intensity.Override(settings.bloomIntensity);
        bloom.scatter.Override(settings.bloomScatter);
        silhouette.intensity = settings.silhouetteFill;
        sky.SetFloat("_Stars", settings.starlight);
        sky.SetFloat("_Veil", settings.nebula);
#if UNITY_EDITOR
        appliedRevision = settings.Revision;
#endif
    }

#if UNITY_EDITOR
    // Use the local preview's dynamic material and volume. OnValidate only marks
    // the asset; Unity rendering API calls stay on the main thread.
    private void Update()
    {
        if (settings && settings.Revision != appliedRevision) ApplySettings();
    }

    public void UseEditorSettings(ColiseumLightingSettings asset)
    {
        if (!asset || !grade) return;
        if (ownsSettings) Release(settings);
        settings = asset;
        ownsSettings = false;
        ApplySettings();
    }
#endif

    private void OnEnable()
    {
        SceneManager.activeSceneChanged += OnActiveSceneChanged;
        RefreshScene();
    }

    private void OnDisable()
    {
        SceneManager.activeSceneChanged -= OnActiveSceneChanged;
        if (lightingRoot) lightingRoot.SetActive(false);
    }

    private void OnActiveSceneChanged(Scene previous, Scene current) => RefreshScene();

    private void RefreshScene()
    {
        if (lightingRoot)
            lightingRoot.SetActive(isActiveAndEnabled && gameObject.scene == SceneManager.GetActiveScene());
    }

    private void OnDestroy()
    {
        // No writes to RenderSettings, camera clear flags, or other scenes' light profiles.
        // Release resources even when the atmosphere component is removed by itself.
        if (profile && bloom) profile.components.Remove(bloom);
        if (profile && grade) profile.components.Remove(grade);
        Release(grade);
        Release(bloom);
        Release(profile);
        Release(sky);
        if (ownsSettings) Release(settings);
        Release(lightingRoot);
    }

    private static void Release(Object resource)
    {
        if (!resource) return;
        if (Application.isPlaying) Destroy(resource);
        else DestroyImmediate(resource);
    }
}
