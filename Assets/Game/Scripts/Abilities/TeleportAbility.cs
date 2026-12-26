using System.Collections;
using UnityEngine;
using PurrNet;

public class TeleportAbility : MonoBehaviour, IAbility
{
    public AbilityId Id => AbilityId.Teleport;
    public float CooldownDuration => cooldownSeconds;

    [Header("Cooldown")]
    [SerializeField] private float cooldownSeconds = 4f;
    private float nextReadyTime;

    [Header("Refs")]
    [SerializeField] private Transform orientation;
    [SerializeField] private Rigidbody rb;
    [SerializeField] private CapsuleCollider capsule;

    [Header("VFX")]
    [SerializeField] private ParticleSystem teleportStartVFX;
    [SerializeField] private ParticleSystem teleportEndVFX;
    [SerializeField] private ParticleSystem teleportFailVFX;
    [SerializeField] private GameObject teleportMagicCirclePrefab;
    [SerializeField] private float vfxLifetime = 2f;
    [SerializeField] private float vfxYOffset = 0.0f;

    [Header("Teleport")]
    [SerializeField] private float maxDistance = 50f;
    [SerializeField] private float skin = 0.05f;
    [SerializeField] private int backoffSteps = 10;

    [Header("Legacy Ground Snap")]
    [SerializeField] private bool snapToGround = false;
    [SerializeField] private float groundRayUp = 1.0f;
    [SerializeField] private float groundRayDown = 3.0f;

    private PlayerAbilities playerAbilities;
    private Coroutine pendingTeleport;
    private PlayerMovement playerMovement;
    private Transform tiltVisual;
    private Quaternion windupBaseRotation;
    private bool windupPresentationActive;
    private bool cityMotionLocked;
    private float windupStartedAt;
    private ParticleSystem windupStartVFX;
    private GameObject windupFlashRoot;
    private GameObject teleportMagicCircleInstance;
    private LineRenderer[] windupRibbons;
    private Material teleportFlashMaterial;
    private static readonly int MoltDissolve = Shader.PropertyToID("_MoltDissolve");
    private MeshRenderer[] moltParts;
    private MaterialPropertyBlock moltBlock;
    private float reformAt = -1f;
    private bool ShowsMoths => !Application.isBatchMode && playerAbilities &&
        playerAbilities.EquippedSkinId == "solmolt";

    private static readonly Color TeleportCyan = new Color(0.05f, 0.9f, 1f, 0.92f);
    private static readonly Color TeleportMagenta = new Color(1f, 0.08f, 0.72f, 0.88f);
    private static readonly Color EclipseGold = new Color(1f, .55f, .07f, .9f);
    private static readonly Color EclipseJade = new Color(.04f, .88f, .61f, .9f);
    private const float AfterimageLifetime = 0.55f;

    public const float WindupDuration = 0.25f;

    void Awake()
    {
        playerAbilities = GetComponentInParent<PlayerAbilities>();
        TryResolveRefs();
    }

    private void OnDisable()
    {
        // Unity stops this component's coroutines on disable. Clear the handle
        // so a respawn or scene re-entry cannot retain a stale pending state.
        pendingTeleport = null;
        EndCityWindupMotion();
        ClearWindupPresentation();
    }

    private void TryResolveRefs()
    {
        if (orientation == null)
        {
            playerMovement = GetComponentInParent<PlayerMovement>();
            orientation = playerMovement?.orientation ?? transform;
        }
        if (playerMovement == null)
            playerMovement = GetComponentInParent<PlayerMovement>();
        if (rb == null)
            rb = GetComponentInParent<Rigidbody>();
        if (capsule == null)
            capsule = GetComponentInParent<CapsuleCollider>();
        if (playerAbilities == null)
            playerAbilities = GetComponentInParent<PlayerAbilities>();
    }

    public bool TryPrepareWindup(out Vector3 start, out Vector3 destination, out Vector3 dir)
    {
        TryResolveRefs();
        Vector3 fallbackDirection = orientation != null ? orientation.forward : transform.forward;
        return TryPrepareWindup(rb != null ? rb.position : transform.position, fallbackDirection,
            out start, out destination, out dir);
    }

    public bool TryPrepareWindup(Vector3 aimOrigin, Vector3 aimDirection, out Vector3 start,
        out Vector3 destination, out Vector3 dir)
    {
        start = Vector3.zero;
        destination = Vector3.zero;
        dir = Vector3.forward;
        if (!CooldownReady()) return false;

        // Resolve refs if missing
        TryResolveRefs();

        if (orientation == null || rb == null || capsule == null)
        {
            Debug.LogWarning("[TeleportAbility] Missing refs, cannot activate.");
            return false;
        }

        start = rb.position;
        // Preserve the complete crosshair direction so Teleport can travel up
        // or down as well as across the arena.
        dir = aimDirection;
        if (dir.sqrMagnitude < 0.0001f) return false;
        dir.Normalize();

        // Reject a fabricated camera origin far from this player, while still
        // allowing the real local camera height and shoulder offset.
        if ((aimOrigin - start).sqrMagnitude > 25f)
            aimOrigin = start;
        destination = CalculateDestination(start, aimOrigin, dir);

        // Start cooldown immediately regardless of success/fail
        StartCooldown();

        if (destination == start)
        {
            return false;
        }

        return true;
    }

    // Kept for the existing non-networked activation contract. Multiplayer
    // Teleport uses PlayerAbilities' server-owned wind-up sequence instead.
    public void Activate()
    {
        if (!TryPrepareWindup(out Vector3 start, out Vector3 destination, out Vector3 dir))
        {
            SpawnVFX(teleportFailVFX, rb != null ? rb.position : transform.position, dir);
            return;
        }

        BeginWindupPresentation(start, dir);
        pendingTeleport = StartCoroutine(CompleteTeleportAfterWindUp(start, destination, dir));
    }

    private IEnumerator CompleteTeleportAfterWindUp(Vector3 start, Vector3 destination, Vector3 dir)
    {
        yield return new WaitForSeconds(WindupDuration);

        CompleteServerTeleport(destination);

        CompleteWindupPresentation(destination, dir);
        pendingTeleport = null;
    }

    internal Vector3 BeginCityWindupMotion()
    {
        if (playerMovement == null || !playerMovement.HasSimulationAuthority || rb == null) return Vector3.zero;
        Vector3 entryVelocity = rb.linearVelocity;
        cityMotionLocked = true;
        playerMovement.SetMovementSuppressed(true, -1f, false);
        rb.linearVelocity = Vector3.zero;
        return entryVelocity;
    }

    internal void RestoreCityPortalMomentum(Vector3 velocity)
    {
        if (playerMovement == null || !playerMovement.HasSimulationAuthority || rb == null) return;
        rb.linearVelocity = velocity;
        if (!playerMovement.MovementSuppressed)
            playerMovement.ReleaseMovementSuppressionPreservingMomentum(WindupDuration);
    }

    internal void EndCityWindupMotion()
    {
        if (!cityMotionLocked) return;
        cityMotionLocked = false;
        playerMovement?.SetMovementSuppressed(false);
    }

    public void BeginWindupPresentation(Vector3 start, Vector3 dir)
    {
        if (windupPresentationActive)
            return;

        TryResolveRefs();
        Transform visual = playerMovement != null ? playerMovement.transform.Find("Visual") : null;
        tiltVisual = visual != null ? visual.Find("Tilt") : null;
        windupBaseRotation = tiltVisual != null ? tiltVisual.localRotation : Quaternion.identity;
        windupPresentationActive = true;
        windupStartedAt = Time.time;
        if (ShowsMoths)
        {
            EndMolt();
            var body = tiltVisual ? tiltVisual.Find("EquippedSkin") : null;
            if (body)
            {
                moltParts = body.GetComponentsInChildren<MeshRenderer>(true);
                moltBlock ??= new MaterialPropertyBlock();
            }
            SkinCombatEffects.Moths(start + Vector3.up * PlayerMovement.ScaleDistance(.42f), false);
        }

        if (!BoundarySkyline.Enabled && playerMovement != null && playerMovement.HasSimulationAuthority)
        {
            playerMovement.SetMovementSuppressed(true, -1f, false);
            if (rb != null) rb.linearVelocity = Vector3.zero;
        }
        if (playerMovement != null && playerMovement.isOwner && !playerMovement.IsCpuControlled)
        {
            Cam cameraController = playerAbilities?.GetComponentInChildren<Cam>(true);
            cameraController?.SetLookInputSuppressed(true);
            cameraController?.ShowTeleportArm();
        }
        SfxManager.PlayTeleportWindup(start);
        if (!ShowsMoths)
        {
            windupStartVFX = SpawnVFX(teleportStartVFX, start, dir);
            SpawnTeleportMagicCircle(start);
        }
        BeginFlashPresentation(start);
    }

    public bool TryCompleteServerTeleport(ref Vector3 destination)
    {
        if (rb == null)
            return false;

        // Re-run clearance after the wind-up because a platform can start
        // collapsing while the teleport is charging.
        destination = ClampAboveFloor(rb.position, destination);
        if (ColiseumMap.Selected)
            destination = StopBeforeObstacle(rb.position, destination);
        if (!CanStandAt(destination))
            return false;

        // Retain compatibility with older prefabs that enabled this serialized
        // option, without restoring forced floor-only teleporting.
        if (snapToGround && !ColiseumMap.Selected)
            destination = ClampAboveFloor(destination, destination);
        rb.position = destination;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        return true;
    }

    public void CompleteServerTeleport(Vector3 destination)
    {
        TryCompleteServerTeleport(ref destination);
    }

    public const float ArrivalReactionRadius = 7f;

    /// <summary>Pure: whether a teleport landing this close should jolt the other player's screen.</summary>
    public static bool ShouldJoltNearbyPlayer(Vector3 destination, Vector3 otherPlayerPosition)
    {
        return Vector3.Distance(destination, otherPlayerPosition) <= ArrivalReactionRadius;
    }

    public void CompleteWindupPresentation(Vector3 destination, Vector3 dir)
    {
        Vector3 streakStart = windupFlashRoot != null
            ? windupFlashRoot.transform.position
            : (rb != null ? rb.position : transform.position);
        // PlayerMovement keeps the owning client's Rigidbody simulation active.
        // Apply the server-approved observer destination locally as well, so
        // that simulation cannot overwrite the NetworkTransform correction
        // before its next replication tick arrives.
        if (!BoundarySkyline.Enabled && playerMovement != null && playerMovement.HasSimulationAuthority && rb != null)
        {
            rb.position = destination;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        bool moths = ShowsMoths;
        if (!moths) SpawnStartAfterimage();
        ClearWindupPresentation(moths);
        if (moths)
        {
            SkinCombatEffects.Moths(destination + Vector3.up * PlayerMovement.ScaleDistance(.42f), true);
            if (moltParts != null) reformAt = Time.time;
        }
        else
        {
            SpawnVFX(teleportEndVFX, destination, dir);
            SpawnDestinationBurst(destination);
        }
        var bank = ColiseumMap.Selected ? ColiseumAudio.Bank : null;
        if (bank && bank.wormholeArrival)
            ColiseumAudio.Play(bank.wormholeArrival, destination, 1f, null);
        else
            SfxManager.PlayTeleport(destination);
        PlayArrivalJuice(streakStart, destination, dir);
    }

    /// <summary>
    /// A streak from where the player vanished to where they arrive, a bigger
    /// arrival burst with a deep boom, and - on the other player's screen only -
    /// a quick flash and jolt when the teleporter lands close to them.
    /// </summary>
    private void PlayArrivalJuice(Vector3 start, Vector3 destination, Vector3 dir)
    {
        if (!ImpactJuice.Enabled)
            return;

        Vector3 center = destination + Vector3.up * PlayerMovement.ScaleDistance(0.8f);
        Vector3 startCenter = start + Vector3.up * PlayerMovement.ScaleDistance(0.8f);
        bool moths = ShowsMoths;
        ImpactJuice.Streak(startCenter, center, new Color(2.2f, 2.8f, 3f, 1f),
            moths ? EclipseJade : new Color(0.05f, 1.6f, 2.2f, 0.55f), 0.16f, 0.42f);
        ImpactJuice.Streak(startCenter + Vector3.up * 0.25f, center + Vector3.up * 0.25f,
            moths ? EclipseGold * 2f : new Color(2.6f, 0.4f, 1.9f, 0.9f),
            moths ? EclipseGold : new Color(1.6f, 0.1f, 1.2f, 0.4f), 0.07f, 0.3f);
        ImpactJuice.Burst(center, moths ? EclipseJade : new Color(0.1f, 1.9f, 2.6f, 1f), 3.2f, 0.36f, 28f);
        ImpactJuice.GroundBurst(destination + Vector3.up * 0.05f, Vector3.up,
            moths ? EclipseGold : new Color(2.2f, 0.25f, 1.7f, 1f), 3.8f, 0.42f, 0f);
        ImpactJuice.Sparks(center, Vector3.up, (moths ? EclipseJade : TeleportCyan) * 2.6f,
            (moths ? EclipseGold : TeleportMagenta) * 2.4f, moths ? 20 : 60, 18f, 179f,
            0.09f, 0.45f);
        AbilitySfx.PlayWorldAccent(AbilityId.Teleport, true, destination, 0.65f, 0.8f);

        bool teleporterIsLocal = playerMovement != null && playerMovement.isOwner &&
            !playerMovement.IsCpuControlled;
        if (teleporterIsLocal)
        {
            ImpactJuice.LocalShake(0.14f, 0.04f);
            return;
        }

        Transform local = ImpactJuice.LocalPlayerRoot();
        if (local != null && local.root != transform.root &&
            ShouldJoltNearbyPlayer(destination, local.position))
        {
            ImpactJuice.ScreenFlash(new Color(0.7f, 1f, 1f, 1f), 0.28f, 0.18f);
            ImpactJuice.LocalShake(0.22f, 0.07f);
        }
    }

    public void PlayFailurePresentation(Vector3 start, Vector3 dir)
    {
        ClearWindupPresentation();
        SpawnVFX(teleportFailVFX, start, dir);
        SfxManager.PlayTeleportFail(start);
    }

    private void Update()
    {
        if (reformAt >= 0f)
        {
            float t = (Time.time - reformAt) / .18f;
            if (t >= 1f) EndMolt();
            else SetMolt(Mathf.SmoothStep(.88f, 0f, t));
        }
        if (!windupPresentationActive)
            return;

        float progress = Mathf.Clamp01((Time.time - windupStartedAt) / WindupDuration);
        if (moltParts != null) SetMolt(Mathf.SmoothStep(0f, .88f, progress));
        if (tiltVisual != null)
            tiltVisual.localRotation = windupBaseRotation * Quaternion.Euler(0f, 360f * progress, 0f);
        UpdateFlashPresentation(progress);
    }

    private void SetMolt(float amount)
    {
        foreach (var part in moltParts)
        {
            if (!part) continue;
            // Preserve the current match stage and every other body override.
            part.GetPropertyBlock(moltBlock);
            moltBlock.SetFloat(MoltDissolve, amount);
            part.SetPropertyBlock(moltBlock);
        }
    }

    private void EndMolt()
    {
        if (moltParts != null) SetMolt(0f);
        moltParts = null;
        reformAt = -1f;
    }

    private void ClearWindupPresentation(bool reform = false)
    {
        if (!reform) EndMolt();
        if (windupStartVFX != null)
            Destroy(windupStartVFX.gameObject);
        windupStartVFX = null;
        if (windupFlashRoot != null)
            Destroy(windupFlashRoot);
        windupFlashRoot = null;
        windupRibbons = null;
        if (teleportMagicCircleInstance != null)
            Destroy(teleportMagicCircleInstance);
        teleportMagicCircleInstance = null;
        DestroyFlashMaterial();
        if (tiltVisual != null)
            tiltVisual.localRotation = windupBaseRotation;
        if (!BoundarySkyline.Enabled && playerMovement != null && playerMovement.HasSimulationAuthority)
            playerMovement.SetMovementSuppressed(false);
        if (playerMovement != null && playerMovement.isOwner && playerAbilities != null)
            playerAbilities.GetComponentInChildren<Cam>(true)?.SetLookInputSuppressed(false);
        windupPresentationActive = false;
        tiltVisual = null;
    }

    private void SpawnTeleportMagicCircle(Vector3 position)
    {
        if (teleportMagicCirclePrefab == null)
            return;

        teleportMagicCircleInstance = Instantiate(teleportMagicCirclePrefab,
            position + Vector3.up * 0.035f, Quaternion.identity);
        teleportMagicCircleInstance.name = "Teleport Magic Circle";
        teleportMagicCircleInstance.transform.localScale = Vector3.one * 0.75f;
    }

    // The flash uses explicitly-created URP particle materials rather than an
    // imported prefab material. This avoids the magenta fallback caused by
    // Built-In-pipeline shaders in third-party VFX packages.
    private void BeginFlashPresentation(Vector3 start)
    {
        DestroyFlashMaterial();
        teleportFlashMaterial = CreateTeleportFlashMaterial();
        if (teleportFlashMaterial == null)
            return;

        windupFlashRoot = new GameObject("Teleport Windup Flash");
        windupFlashRoot.transform.position = start;
        CreateGroundRune(windupFlashRoot.transform);
        windupRibbons = new LineRenderer[3];
        for (int index = 0; index < windupRibbons.Length; index++)
            windupRibbons[index] = CreateRibbon(windupFlashRoot.transform, index);
    }

    private void UpdateFlashPresentation(float progress)
    {
        if (windupFlashRoot == null || windupRibbons == null)
            return;

        if (rb != null)
            windupFlashRoot.transform.position = rb.position;

        float radius = Mathf.Lerp(0.45f, 1.25f, progress);
        for (int ribbonIndex = 0; ribbonIndex < windupRibbons.Length; ribbonIndex++)
        {
            LineRenderer ribbon = windupRibbons[ribbonIndex];
            if (ribbon == null)
                continue;

            for (int pointIndex = 0; pointIndex < ribbon.positionCount; pointIndex++)
            {
                float t = pointIndex / (float)(ribbon.positionCount - 1);
                float angle = (t * Mathf.PI * 2.1f) +
                    (progress * Mathf.PI * 6f) + (ribbonIndex * Mathf.PI * 2f / 3f);
                Vector3 point = new Vector3(Mathf.Cos(angle) * radius,
                    Mathf.Lerp(0.08f, 2.25f, t), Mathf.Sin(angle) * radius);
                ribbon.SetPosition(pointIndex, point);
            }
        }
    }

    private void CreateGroundRune(Transform parent)
    {
        CreateRing(parent, "Outer Rune", 1.4f, 0.055f, TeleportMagenta, 48, 0f);
        CreateRing(parent, "Inner Rune", 0.82f, 0.038f, TeleportCyan, 32, 0.18f);

        for (int index = 0; index < 8; index++)
        {
            float angle = index * Mathf.PI * 2f / 8f;
            Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            LineRenderer glyph = CreateLine(parent, "Rune Glyph", 2, 0.05f,
                index % 2 == 0 ? TeleportCyan : TeleportMagenta);
            glyph.SetPosition(0, direction * 0.95f + Vector3.up * 0.025f);
            glyph.SetPosition(1, direction * 1.22f + Vector3.up * 0.025f);
        }
    }

    private void CreateRing(Transform parent, string effectName, float radius, float width,
        Color color, int points, float offset)
    {
        LineRenderer ring = CreateLine(parent, effectName, points + 1, width, color);
        for (int index = 0; index <= points; index++)
        {
            float angle = (index / (float)points * Mathf.PI * 2f) + offset;
            ring.SetPosition(index, new Vector3(Mathf.Cos(angle) * radius, 0.025f,
                Mathf.Sin(angle) * radius));
        }
    }

    private LineRenderer CreateRibbon(Transform parent, int index)
    {
        return CreateLine(parent, "Energy Ribbon " + index, 24, 0.09f,
            index % 2 == 0 ? TeleportCyan : TeleportMagenta);
    }

    private LineRenderer CreateLine(Transform parent, string effectName, int count, float width,
        Color color)
    {
        GameObject lineObject = new GameObject(effectName, typeof(LineRenderer));
        lineObject.transform.SetParent(parent, false);
        LineRenderer line = lineObject.GetComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.positionCount = count;
        line.widthMultiplier = width;
        line.numCornerVertices = 3;
        line.numCapVertices = 3;
        line.material = teleportFlashMaterial;
        if (ShowsMoths) color = color == TeleportCyan ? EclipseJade : EclipseGold;
        line.startColor = color;
        line.endColor = new Color(color.r, color.g, color.b, 0f);
        return line;
    }

    private void SpawnDestinationBurst(Vector3 destination)
    {
        Material material = CreateTeleportFlashMaterial();
        if (material == null)
            return;

        GameObject burstObject = new GameObject("Teleport Destination Burst", typeof(ParticleSystem));
        burstObject.transform.position = destination + Vector3.up *
            PlayerMovement.ScaleDistance(0.8f);
        ParticleSystem particles = burstObject.GetComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = particles.main;
        main.loop = false;
        main.duration = 0.5f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.55f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(5f, 10f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
        main.startColor = new ParticleSystem.MinMaxGradient(TeleportCyan, TeleportMagenta);
        main.maxParticles = 96;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        ParticleSystem.EmissionModule emission = particles.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 72) });
        ParticleSystem.ShapeModule shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.25f;
        ParticleSystemRenderer renderer = burstObject.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        particles.Play();
        ImpactJuice.RegisterForHitStop(burstObject);
        Destroy(burstObject, 1.2f);
        Destroy(material, 1.2f);
    }

    private void SpawnStartAfterimage()
    {
        if (windupFlashRoot == null || playerMovement == null)
            return;

        Transform visual = playerMovement.transform.Find("Visual");
        if (visual == null)
            return;

        Material material = CreateTeleportFlashMaterial();
        if (material == null)
            return;

        GameObject afterimage = new GameObject("Teleport Afterimage");
        afterimage.transform.SetPositionAndRotation(windupFlashRoot.transform.position,
            visual.rotation);
        afterimage.transform.localScale = visual.lossyScale;
        foreach (SkinnedMeshRenderer source in visual.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            Mesh bakedMesh = new Mesh { name = "Teleport Afterimage Mesh" };
            source.BakeMesh(bakedMesh);
            GameObject ghost = new GameObject(source.name, typeof(MeshFilter), typeof(MeshRenderer));
            ghost.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            ghost.transform.SetParent(afterimage.transform, true);
            ghost.transform.localScale = source.transform.lossyScale;
            ghost.GetComponent<MeshFilter>().sharedMesh = bakedMesh;
            ghost.GetComponent<MeshRenderer>().sharedMaterial = material;
            Destroy(bakedMesh, AfterimageLifetime);
        }

        foreach (MeshRenderer source in visual.GetComponentsInChildren<MeshRenderer>())
        {
            MeshFilter sourceFilter = source.GetComponent<MeshFilter>();
            if (sourceFilter == null || sourceFilter.sharedMesh == null)
                continue;

            GameObject ghost = new GameObject(source.name, typeof(MeshFilter), typeof(MeshRenderer));
            ghost.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            ghost.transform.SetParent(afterimage.transform, true);
            ghost.transform.localScale = source.transform.lossyScale;
            ghost.GetComponent<MeshFilter>().sharedMesh = sourceFilter.sharedMesh;
            ghost.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        Destroy(afterimage, AfterimageLifetime);
        Destroy(material, AfterimageLifetime);
    }

    private static Material CreateTeleportFlashMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null)
            return null;

        Material material = new Material(shader) { name = "TeleportFlashURP" };
        material.SetColor("_BaseColor", Color.white);
        return material;
    }

    private void DestroyFlashMaterial()
    {
        if (teleportFlashMaterial != null)
            Destroy(teleportFlashMaterial);
        teleportFlashMaterial = null;
    }

    private Vector3 CalculateDestination(Vector3 start, Vector3 aimOrigin, Vector3 dir)
    {
        Vector3 intended = aimOrigin + dir * maxDistance;

        // The first valid floor or wall under the crosshair is the target. A
        // floor becomes a safe capsule position; a wall stays just in front of
        // its hit point so it cannot be crossed.
        if (TryFindAimSurface(aimOrigin, dir, out RaycastHit surfaceHit))
        {
            if (IsTeleportFloor(surfaceHit.collider) ||
                (BoundarySkyline.IsSurface(surfaceHit.collider) && surfaceHit.normal.y >= 0.5f))
            {
                intended = surfaceHit.point;
                intended.y = surfaceHit.point.y - CapsuleBottomOffset() + skin;
            }
            else
            {
                intended = surfaceHit.point - dir * (WorldCapsuleRadius() + skin);
            }
        }

        intended = ClampAboveFloor(start, intended);

        if (ColiseumMap.Selected)
            intended = StopBeforeObstacle(start, intended);

        if (CanStandAt(intended))
            return intended;

        float step = maxDistance / Mathf.Max(1, backoffSteps);
        Vector3 p = intended;
        for (int i = 0; i < backoffSteps; i++)
        {
            p -= dir * step;
            if (CanStandAt(p)) return p;
        }

        return start;
    }

    private Vector3 StopBeforeObstacle(Vector3 start, Vector3 destination)
    {
        Vector3 travel = destination - start;
        float distance = travel.magnitude;
        if (distance <= 0.0001f) return start;
        Vector3 direction = travel / distance;
        float allowed = distance;
        foreach (var hit in rb.SweepTestAll(direction, distance, QueryTriggerInteraction.Ignore))
        {
            if (Vector3.Dot(direction, hit.normal) < -0.0001f)
                allowed = Mathf.Min(allowed, Mathf.Max(0f, hit.distance - skin));
        }
        return start + direction * allowed;
    }

    private Vector3 ClampAboveFloor(Vector3 start, Vector3 destination)
    {
        // Test beneath the intended X/Z location, not only along the aim ray.
        // This catches shallow downward aims and nearby floor targets reliably.
        Vector3 origin = destination;
        origin.y = Mathf.Max(start.y, destination.y) + 64f;
        if (!TryFindArenaFloor(origin, 128f, out RaycastHit floorHit))
            return destination;

        // A facade can have several landings at one X/Z. An overhead roof
        // must never pull a player through a ceiling during a sideways cast.
        if (BoundarySkyline.IsSurface(floorHit.collider) &&
            floorHit.point.y > Mathf.Max(start.y, destination.y)) return destination;

        float minimumCenterY = floorHit.point.y - CapsuleBottomOffset() + skin;
        if (destination.y < minimumCenterY)
            destination.y = minimumCenterY;
        return destination;
    }

    internal bool CanRecallAt(Vector3 point)
    {
        if (capsule == null || point.y <= BoundarySkyline.HorizonY || !CanStandAt(point)) return false;
        var match = BoundaryMatchController.Instance;
        if (match == null) return false;
        Vector3 delta = point - match.ArenaCenter;
        return new Vector2(delta.x, delta.z).sqrMagnitude <= 220f * 220f;
    }

    private bool CanStandAt(Vector3 pos)
    {
        float worldRadius = WorldCapsuleRadius();
        float radius = Mathf.Max(0.01f, worldRadius - skin);
        Vector3 scale = capsule.transform.lossyScale;
        float height = Mathf.Max(capsule.height * Mathf.Abs(scale.y), radius * 2f);
        Vector3 center = pos + capsule.transform.TransformVector(capsule.center);
        float half = (height * 0.5f) - radius;
        Vector3 axis = capsule.transform.up;
        Vector3 p1 = center + axis * half;
        Vector3 p2 = center - axis * half;

        Collider[] hits = Physics.OverlapCapsule(p1, p2, radius, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i];
            if (c == null) continue;
            if (c.transform == transform || c.transform.IsChildOf(transform)) continue;
            TeleportArenaBoundary boundary = FindBoundary(c);
            // A floor at the capsule's feet is valid. Other marked boundary
            // surfaces and ordinary solid geometry are invalid destinations.
            if (IsTeleportFloor(c))
                continue;
            if (boundary == null || boundary.Surface != TeleportArenaBoundary.SurfaceType.Floor)
                return false;
        }
        return true;
    }

    private Vector3 SnapToGround(Vector3 pos)
    {
        // Start above every tier so a player coming from the lower outer ring
        // can still find an elevated inner platform or its transition ramp.
        BoundaryMatchController match = BoundaryMatchController.Instance;
        float highestSurface = match != null
            ? Mathf.Max(match.OuterPlatformSurfaceY, match.MiddlePlatformSurfaceY,
                match.InnerPlatformSurfaceY)
            : pos.y;
        Vector3 origin = pos;
        origin.y = Mathf.Max(pos.y, highestSurface) + Mathf.Max(groundRayUp, 1f) + 0.5f;

        if (TryFindArenaFloor(origin, Mathf.Max(groundRayUp + groundRayDown, 32f), out RaycastHit floorHit))
        {
            pos.y = floorHit.point.y - CapsuleBottomOffset() + skin;
            return pos;
        }

        if (BoundarySkyline.Enabled)
            return pos; // A miss over open air has no floor to snap to.

        // The playable arena is tiered at runtime. Keep this deterministic
        // fallback for server/headless cases where a platform collider has not
        // been constructed yet.
        if (match != null)
        {
            Vector3 flatOffset = pos - match.ArenaCenter;
            flatOffset.y = 0f;
            pos.y = match.PlatformSurfaceYAtRadius(flatOffset.magnitude) -
                    CapsuleBottomOffset() + skin;
            return pos;
        }

        Vector3 fallbackOrigin = pos + Vector3.up * groundRayUp;
        if (TryFindBoundaryHit(fallbackOrigin, Vector3.down, groundRayUp + groundRayDown,
                TeleportArenaBoundary.SurfaceType.Floor, 0f, out RaycastHit hit))
        {
            // rb.position is at the capsule transform, not at its feet.
            pos.y = hit.point.y - CapsuleBottomOffset() + skin;
        }

        return pos;
    }

    private static bool TryFindArenaFloor(Vector3 origin, float distance, out RaycastHit closestHit)
    {
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, distance, ~0,
            QueryTriggerInteraction.Ignore);
        float closestDistance = float.PositiveInfinity;
        closestHit = default;
        bool found = false;

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit candidate = hits[i];
            if (candidate.collider == null || candidate.normal.y < 0.5f ||
                candidate.distance >= closestDistance)
            {
                continue;
            }

            if (!BoundarySkyline.IsSurface(candidate.collider) &&
                candidate.collider.GetComponentInParent<BoundaryBreakawayPlatform>() == null &&
                FindBoundary(candidate.collider)?.Surface != TeleportArenaBoundary.SurfaceType.Floor)
            {
                continue;
            }

            closestDistance = candidate.distance;
            closestHit = candidate;
            found = true;
        }

        return found;
    }

    private bool TryFindBoundaryHit(Vector3 origin, Vector3 direction, float distance,
        TeleportArenaBoundary.SurfaceType requiredSurface, float castRadius,
        out RaycastHit closestHit)
    {
        RaycastHit[] hits = castRadius > 0f
            ? Physics.SphereCastAll(origin, castRadius, direction, distance, ~0,
                QueryTriggerInteraction.Ignore)
            : Physics.RaycastAll(origin, direction, distance, ~0,
                QueryTriggerInteraction.Ignore);
        float closestDistance = float.PositiveInfinity;
        closestHit = default;
        bool found = false;

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit candidate = hits[i];
            TeleportArenaBoundary boundary = FindBoundary(candidate.collider);
            if (boundary == null || boundary.Surface != requiredSurface ||
                candidate.distance >= closestDistance)
            {
                continue;
            }

            closestDistance = candidate.distance;
            closestHit = candidate;
            found = true;
        }

        return found;
    }

    private bool TryFindAimSurface(Vector3 origin, Vector3 direction, out RaycastHit closestHit)
    {
        RaycastHit[] hits = Physics.RaycastAll(origin, direction, maxDistance, ~0,
            QueryTriggerInteraction.Ignore);
        float closestDistance = float.PositiveInfinity;
        closestHit = default;
        bool found = false;

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit candidate = hits[i];
            if (candidate.collider == null || candidate.distance >= closestDistance ||
                candidate.collider.transform.root == transform.root)
                continue;

            if (!IsTeleportFloor(candidate.collider) && !IsTeleportWall(candidate.collider))
                continue;

            closestDistance = candidate.distance;
            closestHit = candidate;
            found = true;
        }

        return found;
    }

    private static bool IsTeleportFloor(Collider collider)
    {
        return collider != null &&
               (collider.GetComponentInParent<BoundaryBreakawayPlatform>() != null ||
                FindBoundary(collider)?.Surface == TeleportArenaBoundary.SurfaceType.Floor);
    }

    private static bool IsTeleportWall(Collider collider)
    {
        TeleportArenaBoundary boundary = FindBoundary(collider);
        return collider != null &&
               ((boundary != null && boundary.Surface == TeleportArenaBoundary.SurfaceType.OuterWall) ||
                collider.CompareTag("Wall") || collider.transform.root.CompareTag("Wall"));
    }

    private static TeleportArenaBoundary FindBoundary(Collider collider)
    {
        return collider != null
            ? collider.GetComponentInParent<TeleportArenaBoundary>()
            : null;
    }

    private float WorldCapsuleRadius()
    {
        Vector3 scale = capsule.transform.lossyScale;
        return capsule.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
    }

    private float CapsuleBottomOffset()
    {
        Vector3 scale = capsule.transform.lossyScale;
        float radius = WorldCapsuleRadius();
        float height = Mathf.Max(capsule.height * Mathf.Abs(scale.y), radius * 2f);
        float centerY = capsule.center.y * scale.y;
        return centerY - height * 0.5f;
    }

    private ParticleSystem SpawnVFX(ParticleSystem prefab, Vector3 pos, Vector3 dir)
    {
        if (prefab == null) return null;
        Vector3 spawnPos = pos + Vector3.up * vfxYOffset;
        Quaternion rot = dir.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(dir, Vector3.up)
            : Quaternion.identity;
        ParticleSystem ps = Instantiate(prefab, spawnPos, rot);
        ps.Play();
        ImpactJuice.RegisterForHitStop(ps.gameObject);
        Destroy(ps.gameObject, vfxLifetime);
        return ps;
    }

    protected bool CooldownReady() => Time.time >= nextReadyTime;
    protected void StartCooldown() =>
        nextReadyTime = Time.time + PlayerAbilities.MovementCooldown(this, cooldownSeconds);
}
