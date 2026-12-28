using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Normal shells use depth. Void reveals an opponent to the caster, while
/// a Rift hold reveals every other active fighter on each player's client.
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerOutlinePresentation : MonoBehaviour
{
    public const float NormalWidth = 0.05f;
    public const float BullseyeWidth = 0.085f;
    public const float VoidWidth = 0.12f;
    public const float VoidPulseMinimumWidth = 0.086f;
    public const float VoidPulseMaximumWidth = 0.186f;
    public const float VoidPulseFrequency = 8f;
    private const float DepthLessEqual = 4f;
    private const float DepthAlways = 8f;

    private readonly List<GameObject> outlineObjects = new List<GameObject>();
    private Material outlineMaterial;
    private BoundaryPlayerState fighter, viewer;
    private int highlight;
    private bool voidReveal;
    private bool bullseyeTargetReveal;
    private int riftSide;
    private bool pulseRift;
    private static readonly int RiftPixels = Shader.PropertyToID("_RiftPixels");
    private static readonly int RiftCenter = Shader.PropertyToID("_RiftCenter");
    private static readonly int OutlineColor = Shader.PropertyToID("_OutlineColor");
    private Color voidRevealColor = new Color(15.75f, 0.015f, 0.01f, 1f);

    private void Awake()
    {
        fighter = GetComponent<BoundaryPlayerState>();
        EnsureMaterial();
        Refresh();
    }

    private void Start()
    {
        // Skin synchronization can finish after PlayerMovement.Awake.
        Refresh();
    }

    // Zero keeps the practice outline. Positive and negative indicate the
    // rival's team, while 2 suppresses the shell on self and allies.
    internal static int TeamHighlight(BoundaryPlayerState viewer, BoundaryPlayerState target) =>
        viewer && viewer.IsOpponent(target) ? (target.Seat > 0 ? 1 : -1) : 2;

    private void Update()
    {
        if (Application.isBatchMode || !outlineMaterial) return;
        var match = BoundaryMatchController.Instance;
        var rings = match ? match.Rings : default;
        double remaining = rings.active ? rings.endsAt - match.NetworkTime : 0;
        int side = 0;
        if (IsRiftHold(rings, remaining) && fighter && fighter.isSpawned && !fighter.Respawning &&
            (fighter.IsCpu || !fighter.isOwner) && match.gameObject.scene == gameObject.scene)
            side = System.Math.Sign(match.RingSeat(fighter));

        if (side != riftSide)
        {
            riftSide = side;
            for (int i = 0; i < outlineObjects.Count; i++)
                if (outlineObjects[i]) outlineObjects[i].GetComponent<Renderer>().allowOcclusionWhenDynamic = side == 0;
            pulseRift = side != 0 && SettingsMenu.ScreenFlashesEnabled && EZTheme.MotionEnabled;
            ApplyMode();
        }
        if (riftSide != 0)
        {
            // Both teams pulse on the same clock, including mid-hold joins.
            float beat = pulseRift ? .5f + .5f * Mathf.Cos((float)remaining * 3f * Mathf.PI) : 1f;
            Color tint = riftSide > 0 ? new Color(.025f, .82f, 1f) : new Color(1f, .29f, .012f);
            Color glow = Color.Lerp(tint, Color.white, .12f * beat) * Mathf.Lerp(1.55f, 5.5f, beat);
            glow.a = Mathf.Lerp(.72f, 1f, beat);
            outlineMaterial.SetColor(OutlineColor, glow);
            outlineMaterial.SetFloat(RiftPixels, Mathf.Lerp(2.5f, 5f, beat));
            outlineMaterial.SetVector(RiftCenter, transform.position);
            return;
        }
        if (fighter && fighter.Seat != 0)
        {
            if (!viewer || !viewer.isOwner) viewer = BoundaryPlayerState.LocalHuman(gameObject.scene);
            int next = TeamHighlight(viewer, fighter);
            if (next != highlight) { highlight = next; ApplyMode(); }
            if (highlight == 2) return;
        }
        if (!voidReveal)
            return;
        float elapsed = Time.unscaledTime;
        float pulse = 0.76f + Mathf.Sin(elapsed * VoidPulseFrequency) * 0.24f;
        outlineMaterial.SetColor("_OutlineColor", new Color(
            voidRevealColor.r * pulse,
            voidRevealColor.g,
            voidRevealColor.b,
            voidRevealColor.a));
        outlineMaterial.SetFloat("_OutlineWidth", VoidOutlineWidthAt(elapsed));
    }

    public static bool IsRiftHold(RiftRound rings, double remaining) =>
        rings.active && rings.leader != 0 && rings.winner == 0 &&
        remaining > 0 && remaining <= RiftRound.HoldSeconds;

    public static float VoidOutlineWidthAt(float elapsed)
    {
        float pulse01 = 0.5f + 0.5f * Mathf.Sin(Mathf.Max(0f, elapsed) * VoidPulseFrequency);
        return Mathf.Lerp(VoidPulseMinimumWidth, VoidPulseMaximumWidth, pulse01);
    }

    public void Refresh()
    {
        ClearOutlineObjects();
        if (!EnsureMaterial())
            return;

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        for (int index = 0; index < renderers.Length; index++)
        {
            Renderer source = renderers[index];
            if (!CanOutline(source))
                continue;
            CreateOutlineClone(source);
        }
        ApplyMode();
    }

    public void SetVoidReveal(bool enabled)
    {
        voidReveal = enabled;
        ApplyMode();
    }

    public void SetBullseyeTargetReveal(bool enabled)
    {
        bullseyeTargetReveal = enabled;
        ApplyMode();
    }

    public void SetVoidRevealColor(Color color)
    {
        if (!voidReveal)
            return;
        // Void heavily lowers exposure, so keep the silhouette emissive enough to
        // remain readable while preserving the ability's intentional alpha fade.
        voidRevealColor = new Color(
            Mathf.Max(4.5f, color.r * 2.55f),
            color.g,
            color.b,
            color.a);
        if (outlineMaterial != null && riftSide == 0)
            outlineMaterial.SetColor("_OutlineColor", voidRevealColor);
    }

    private bool EnsureMaterial()
    {
        if (outlineMaterial != null)
            return true;
        Shader shader = Shader.Find("Boundary/Void Enemy Outline");
        if (shader == null)
            return false;
        outlineMaterial = new Material(shader) { name = "Player Red Outline (Runtime)" };
        return true;
    }

    private bool CanOutline(Renderer renderer)
    {
        if (renderer == null || renderer is ParticleSystemRenderer || renderer is LineRenderer ||
            renderer is TrailRenderer || renderer.GetComponentInParent<Canvas>() != null ||
            renderer.GetComponentInParent<PlayerOutlineCloneMarker>() != null ||
            renderer.GetComponentInParent<PlayerHitFlashCloneMarker>() != null ||
            renderer.GetComponentInParent<FirstPersonArmPresentation>() != null)
            return false;

        Transform visualRoot = transform.Find("Visual");
        Transform eyeRoot = transform.Find("eye");
        bool belongsToSkin = visualRoot != null &&
            (renderer.transform == visualRoot || renderer.transform.IsChildOf(visualRoot));
        belongsToSkin |= eyeRoot != null &&
            (renderer.transform == eyeRoot || renderer.transform.IsChildOf(eyeRoot));
        if (!belongsToSkin)
            return false;

        return renderer is SkinnedMeshRenderer ||
            (renderer is MeshRenderer && renderer.GetComponent<MeshFilter>() != null);
    }

    private void CreateOutlineClone(Renderer source)
    {
        GameObject clone = new GameObject(source.name + " Red Outline");
        Transform sourceTransform = source.transform;
        clone.layer = source.gameObject.layer;
        clone.transform.SetParent(sourceTransform.parent, false);
        clone.transform.localPosition = sourceTransform.localPosition;
        clone.transform.localRotation = sourceTransform.localRotation;
        clone.transform.localScale = sourceTransform.localScale;

        Renderer outlineRenderer = null;
        int subMeshCount = 1;
        if (source is SkinnedMeshRenderer sourceSkin)
        {
            SkinnedMeshRenderer skin = clone.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = sourceSkin.sharedMesh;
            skin.bones = sourceSkin.bones;
            skin.rootBone = sourceSkin.rootBone;
            skin.localBounds = sourceSkin.localBounds;
            skin.updateWhenOffscreen = true;
            outlineRenderer = skin;
            if (sourceSkin.sharedMesh != null)
                subMeshCount = Mathf.Max(1, sourceSkin.sharedMesh.subMeshCount);
        }
        else if (source.GetComponent<MeshFilter>() is MeshFilter sourceFilter)
        {
            clone.AddComponent<MeshFilter>().sharedMesh = sourceFilter.sharedMesh;
            outlineRenderer = clone.AddComponent<MeshRenderer>();
            if (sourceFilter.sharedMesh != null)
                subMeshCount = Mathf.Max(1, sourceFilter.sharedMesh.subMeshCount);
        }

        if (outlineRenderer == null)
        {
            Destroy(clone);
            return;
        }

        Material[] materials = new Material[subMeshCount];
        for (int index = 0; index < materials.Length; index++)
            materials[index] = outlineMaterial;
        outlineRenderer.sharedMaterials = materials;
        outlineRenderer.shadowCastingMode = ShadowCastingMode.Off;
        outlineRenderer.allowOcclusionWhenDynamic = riftSide == 0;
        outlineRenderer.receiveShadows = false;
        outlineRenderer.lightProbeUsage = LightProbeUsage.Off;
        outlineRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        clone.AddComponent<PlayerOutlineCloneMarker>().Initialize(source, outlineRenderer);
        outlineObjects.Add(clone);
    }

    private void ApplyMode()
    {
        if (outlineMaterial == null)
            return;
        bool rift = riftSide != 0;
        outlineMaterial.SetShaderPassEnabled("SRPDefaultUnlit", rift);
        outlineMaterial.SetFloat("_MaskTest", (float)(rift ? CompareFunction.NotEqual : CompareFunction.Always));
        outlineMaterial.renderQueue = rift ? (int)RenderQueue.Overlay + 40 : -1;
        outlineMaterial.SetFloat("_ZTest", rift || voidReveal ? DepthAlways : DepthLessEqual);
        if (rift) return;
        outlineMaterial.SetFloat(RiftPixels, 0f);
        if (highlight == 2)
        {
            outlineMaterial.SetFloat("_OutlineWidth", 0);
            outlineMaterial.SetColor("_OutlineColor", Color.clear);
            return;
        }
        outlineMaterial.SetFloat("_OutlineWidth", voidReveal
            ? VoidWidth
            : bullseyeTargetReveal ? BullseyeWidth : NormalWidth);
        outlineMaterial.SetColor("_OutlineColor", voidReveal
            ? new Color(15.75f, 0.015f, 0.01f, 1f)
            : bullseyeTargetReveal
                ? new Color(2.7f, 0.12f, 0.08f, 0.95f)
                : highlight > 0 ? new Color(.01f, 2.15f, 2.7f, 1f)
                : highlight < 0 ? new Color(2.7f, .61f, .025f, 1f)
                : new Color(2.7f, 0.01f, 0.008f, 0.92f));
    }

    private void ClearOutlineObjects()
    {
        for (int index = 0; index < outlineObjects.Count; index++)
            if (outlineObjects[index] != null)
                Destroy(outlineObjects[index]);
        outlineObjects.Clear();
    }

    private void OnDestroy()
    {
        ClearOutlineObjects();
        if (outlineMaterial != null)
            Destroy(outlineMaterial);
    }
}

public sealed class PlayerOutlineCloneMarker : MonoBehaviour
{
    private Renderer source;
    private Renderer clone;
    private PlayerMovement player;

    public void Initialize(Renderer sourceRenderer, Renderer cloneRenderer)
    {
        source = sourceRenderer;
        clone = cloneRenderer;
        player = sourceRenderer != null
            ? sourceRenderer.GetComponentInParent<PlayerMovement>()
            : null;
        SyncVisibility();
    }

    private void LateUpdate()
    {
        if (source == null)
        {
            Destroy(gameObject);
            return;
        }
        SyncVisibility();
    }

    private void SyncVisibility()
    {
        if (clone != null)
            clone.enabled = source != null && source.enabled && source.gameObject.activeInHierarchy &&
                (player == null || !player.isOwner || player.IsCpuControlled);
    }
}
