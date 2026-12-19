using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Spider's four persistent back tentacles. The tubes are generated as small
/// jointed rings in one dynamic mesh per tentacle, so they stay fluid without
/// creating dozens of scene objects for each player.
/// </summary>
public sealed class SpiderAbility : MonoBehaviour, IAbility
{
    private const float ShellRadius = 0.115f;

    public const float MaximumRange = 16f;
    public const float CooldownSeconds = 4f;
    public const float StunSeconds = 0.75f;
    public const float FirstStrikeDamage = 5f;
    public const float FinalStrikeDamage = 10f;
    public const int StrikeCount = 3;
    public const float StrikeCollisionRadius = 0.75f;
    public const float ClawWidth = 6f;
    public const float ClawHeight = 0f;
    public const float ClawForwardReach = 1f;
    public const float ClawForwardContactExtent = ClawForwardReach + ShellRadius;
    public const float SurfaceRecoilMultiplier = 6f;
    public const float MaximumSurfaceRecoil = 108f;

    public const int TentacleCount = 4;
    private const int CurveSegments = 72;
    private const int RingSides = 8;
    private const int ClawProngCount = 3;
    private const int ClawCurveSegments = 12;
    private const int ClawRingSides = 6;
    private const int ContactClawSegments = 8;
    private const float ClawBaseRadius = 0.11f;
    private const float ClawTipRadius = 0.025f;
    private const float ClawHitHeight = ClawHeight;
    private const float ClawHitMinimumHeight = ShellRadius * 2f;
    private const float ClawHitDepth = 2f * ClawForwardContactExtent;
    public const float StrikeExtendSeconds = 0.16f;
    private const float StrikeHoldSeconds = 0.09f;
    private const float StrikeRetractSeconds = 0.3f;
    public const float StrikeDurationSeconds =
        StrikeExtendSeconds + StrikeHoldSeconds + StrikeRetractSeconds;

    private static readonly Vector3[] BackAnchors =
    {
        new Vector3(0.24f, 0.7f, -0.15f),
        new Vector3(-0.24f, 0.7f, -0.15f),
        new Vector3(0.27f, 0.3f, -0.12f),
        new Vector3(-0.27f, 0.3f, -0.12f)
    };

    private sealed class Tentacle
    {
        public Mesh mesh;
        public Mesh auraMesh;
        public Mesh clawMesh;
        public Vector3[] vertices;
        public Vector3[] normals;
        public Vector3[] auraVertices;
        public Vector3[] auraNormals;
        public Vector3[] clawVertices;
        public Vector3[] clawNormals;
        public Vector3[] clawCurve;
        public Vector3[] curve;
        public bool attacking;
        public float attackStartedAt;
        public float attackDistance;
        public Vector3 attackDirection;
        public float motionPhase;
        public float noiseOffset;
        public int index;
    }

    private Tentacle[] tentacles;
    private Transform visualRoot;
    private Material shellMaterial;
    private Material jointMaterial;
    private Material auraMaterial;
    private bool equipped;
    private PlayerMovement movement;

    public AbilityId Id => AbilityId.Spider;
    public float CooldownDuration => CooldownSeconds;

    public void Activate()
    {
        // Spider's three release activations and cooldown are owned by
        // PlayerAbilities so the server can validate the complete sequence.
    }

    public static float DamageForStrike(int strikeNumber)
    {
        return strikeNumber >= StrikeCount ? FinalStrikeDamage : FirstStrikeDamage;
    }

    public static int TentacleMaskForStrike(int strikeNumber)
    {
        switch (strikeNumber)
        {
            case 1: return 1 << 0;
            case 2: return 1 << 1;
            case 3: return (1 << 2) | (1 << 3);
            default: return 0;
        }
    }

    public static float StrikeExtensionAt(float elapsed)
    {
        if (elapsed < 0f || elapsed >= StrikeDurationSeconds)
            return 0f;
        if (elapsed < StrikeExtendSeconds)
            return EaseOut(elapsed / StrikeExtendSeconds);
        if (elapsed < StrikeExtendSeconds + StrikeHoldSeconds)
            return 1f;

        float retractElapsed = elapsed - StrikeExtendSeconds - StrikeHoldSeconds;
        return 1f - EaseOut(retractElapsed / StrikeRetractSeconds);
    }

    /// <summary>Recoil from an environmental hit, stronger for nearby surfaces.</summary>
    public static Vector3 CalculateSurfaceRecoil(Vector3 surfaceNormal, float hitDistance)
    {
        if (surfaceNormal.sqrMagnitude < 0.0001f)
            return Vector3.zero;

        float proximity = 1f - Mathf.Clamp01(hitDistance / MaximumRange);
        float strength = Mathf.Lerp(4f, 18f, proximity) * SurfaceRecoilMultiplier;
        return surfaceNormal.normalized * strength;
    }

    // Black holes receive the maximum doubled push, away along the validated aim.
    public static Vector3 CalculateBlackHolePush(Vector3 direction)
    {
        return direction.sqrMagnitude < 0.0001f
            ? Vector3.zero : direction.normalized * MaximumSurfaceRecoil;
    }

    public static bool TryFindStrikeHit(Vector3 origin, Vector3 direction, Transform ignoredRoot,
        RaycastHit[] hitBuffer, out RaycastHit nearestHit, float maxDistance = MaximumRange)
    {
        nearestHit = default;
        if (hitBuffer == null || hitBuffer.Length == 0 || direction.sqrMagnitude < 0.0001f)
            return false;

        int hitCount = Physics.SphereCastNonAlloc(origin, StrikeCollisionRadius,
            direction.normalized, hitBuffer, Mathf.Clamp(maxDistance, 0f, MaximumRange), ~0,
            QueryTriggerInteraction.Ignore);
        float nearestDistance = float.PositiveInfinity;
        bool foundHit = false;
        for (int index = 0; index < hitCount; index++)
        {
            RaycastHit candidate = hitBuffer[index];
            if (candidate.collider == null ||
                (ignoredRoot != null && candidate.transform.root == ignoredRoot) ||
                candidate.distance < 0f || candidate.distance > nearestDistance)
                continue;

            nearestHit = candidate;
            nearestDistance = candidate.distance;
            foundHit = true;
        }

        return foundHit;
    }

    /// <summary>
    /// Sweeps the active claw's broad, flat hit volume along its strike so
    /// server hit detection matches the visible claw.
    /// </summary>
    public static bool TryFindClawHit(Vector3 origin, Vector3 direction, Transform ignoredRoot,
        RaycastHit[] hitBuffer, out RaycastHit nearestHit, float maxDistance = MaximumRange)
    {
        nearestHit = default;
        if (hitBuffer == null || hitBuffer.Length == 0 || direction.sqrMagnitude < 0.0001f)
            return false;

        Vector3 normalizedDirection = direction.normalized;
        maxDistance = Mathf.Clamp(maxDistance, 0f, MaximumRange);
        Vector3 clawSide = Vector3.Cross(normalizedDirection, Vector3.up);
        if (clawSide.sqrMagnitude < 0.0001f)
            clawSide = Vector3.Cross(normalizedDirection, Vector3.right);
        clawSide.Normalize();
        Vector3 clawUp = Vector3.Cross(clawSide, normalizedDirection).normalized;
        Quaternion orientation = Quaternion.LookRotation(normalizedDirection, clawUp);
        // Match the sweep height to the visible claw shell so its full thickness
        // can hit players even when the claw has no configured vertical spread.
        Vector3 halfExtents = new Vector3(ClawWidth * 0.5f,
            Mathf.Max(ClawHitHeight, ClawHitMinimumHeight) * 0.5f, ClawHitDepth * 0.5f);
        int hitCount = Physics.BoxCastNonAlloc(origin, halfExtents, normalizedDirection,
            hitBuffer, orientation, maxDistance, ~0, QueryTriggerInteraction.Ignore);

        float nearestDistance = float.PositiveInfinity;
        bool foundHit = false;
        for (int index = 0; index < hitCount; index++)
        {
            RaycastHit candidate = hitBuffer[index];
            if (candidate.collider == null ||
                (ignoredRoot != null && candidate.transform.root == ignoredRoot) ||
                candidate.distance < 0f || candidate.distance > nearestDistance)
                continue;

            nearestHit = candidate;
            nearestDistance = candidate.distance;
            foundHit = true;
        }

        return foundHit;
    }

    /// <summary>
    /// Checks the active tentacle tube and claw prongs along their animated paths,
    /// including the motion between server frames.
    /// </summary>
    public static bool TryFindTentacleContact(Vector3 origin, Vector3 direction,
        float previousDistance, float distance, int tentacleIndex, Transform ignoredRoot,
        Collider[] overlapBuffer, RaycastHit[] sweepHitBuffer,
        out Collider nearestCollider, out Vector3 nearestNormal, out float nearestDistance)
    {
        return TryFindTentacleContact(origin,direction,previousDistance,distance,tentacleIndex,
            ignoredRoot,overlapBuffer,sweepHitBuffer,out nearestCollider,out nearestNormal,out nearestDistance,out _);
    }

    internal static bool TryFindTentacleContact(Vector3 origin, Vector3 direction,
        float previousDistance, float distance, int tentacleIndex, Transform ignoredRoot,
        Collider[] overlapBuffer, RaycastHit[] sweepHitBuffer, out Collider nearestCollider,
        out Vector3 nearestNormal, out float nearestDistance, out Vector3 nearestPoint)
    {
        nearestPoint=origin;
        nearestCollider = null;
        nearestNormal = Vector3.zero;
        nearestDistance = float.PositiveInfinity;
        bool nearestIsPlayer = false;
        if (overlapBuffer == null || overlapBuffer.Length == 0 ||
            sweepHitBuffer == null || sweepHitBuffer.Length == 0 ||
            direction.sqrMagnitude < 0.0001f)
        {
            return false;
        }

        direction.Normalize();
        previousDistance = Mathf.Clamp(previousDistance, 0f, MaximumRange);
        distance = Mathf.Clamp(distance, 0f, MaximumRange);
        float distanceDelta = distance - previousDistance;
        float sweepDistance = Mathf.Abs(distanceDelta);
        Vector3 sweepDirection = distanceDelta >= 0f ? direction : -direction;
        tentacleIndex = Mathf.Clamp(tentacleIndex, 0, TentacleCount - 1);

        Vector3 side = Vector3.Cross(direction, Vector3.up);
        if (side.sqrMagnitude < 0.0001f)
            side = Vector3.right;
        side.Normalize();
        float signedSide = tentacleIndex == 0 || tentacleIndex == 2 ? 1f : -1f;
        float bodyDistance = Mathf.Max(previousDistance, distance);
        Vector3 bodyEnd = origin + direction * bodyDistance;
        Vector3 bodyControlA = origin + direction * (bodyDistance * 0.32f) +
            side * (signedSide * 0.08f);
        Vector3 bodyControlB = origin + direction * (bodyDistance * 0.76f) +
            side * (signedSide * 0.035f);

        // The body curve stays within 0.08 units of this chord; the extra radius
        // encloses its full visible shell without needing one query per mesh ring.
        ConsiderCapsuleContact(origin, direction, origin, bodyEnd,
            ShellRadius * 1.24f + 0.08f, ignoredRoot, overlapBuffer,
            ref nearestCollider, ref nearestPoint, ref nearestNormal, ref nearestDistance, ref nearestIsPlayer);

        Vector3 end = origin + direction * distance;
        Vector3 controlA = origin + direction * (distance * 0.32f) +
            side * (signedSide * 0.08f);
        Vector3 controlB = origin + direction * (distance * 0.76f) +
            side * (signedSide * 0.035f);
        Vector3 previousTip = BezierPoint(origin, controlA, controlB, end,
            1f - 1f / CurveSegments);
        Vector3 forward = end - previousTip;
        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.forward;
        forward.Normalize();

        Vector3 clawSide = Vector3.Cross(forward, Vector3.up);
        if (clawSide.sqrMagnitude < 0.0001f)
            clawSide = Vector3.Cross(forward, Vector3.right);
        clawSide.Normalize();
        Vector3 clawUp = Vector3.Cross(clawSide, forward).normalized;
        float outerTip = ClawWidth * 0.5f - ClawTipRadius;
        float outerHeight = Mathf.Max(0f, ClawHeight * 0.5f - ClawTipRadius);
        float verticalReach = ClawHeight > 0f ? 1f : 0f;

        for (int prong = 0; prong < ClawProngCount; prong++)
        {
            float sideSign = prong == 0 ? -1f : prong == 2 ? 1f : 0f;
            float heightSign = prong == 1 ? -1f : 1f;
            float reach = prong == 1 ? ClawForwardReach : 0.42f;
            float endSide = sideSign * outerTip;
            float endHeight = heightSign * outerHeight;
            Vector3 prongStart = end + clawSide * (sideSign * 0.12f);
            Vector3 prongControlA = prongStart + forward * 0.28f +
                clawSide * (sideSign * 0.65f) + clawUp * (heightSign * verticalReach * 0.55f);
            Vector3 prongControlB = end + forward * 0.86f +
                clawSide * (endSide * 0.72f) + clawUp * (endHeight * 0.72f * verticalReach);
            Vector3 prongEnd = end + forward * reach + clawSide * endSide + clawUp * endHeight;

            Vector3 previousProngPoint = prongStart;
            for (int segment = 1; segment <= ContactClawSegments; segment++)
            {
                float progress = segment / (float)ContactClawSegments;
                Vector3 currentProngPoint = BezierPoint(prongStart, prongControlA,
                    prongControlB, prongEnd, progress);
                float radius = Mathf.Lerp(ClawBaseRadius, ClawTipRadius,
                    (segment - 1f) / ContactClawSegments);

                Vector3 sweepStartA = previousProngPoint - direction * distanceDelta;
                Vector3 sweepStartB = currentProngPoint - direction * distanceDelta;
                if (sweepDistance > 0.0001f)
                {
                    ConsiderCapsuleContact(origin, direction, sweepStartA, sweepStartB,
                        radius, ignoredRoot, overlapBuffer,
                        ref nearestCollider, ref nearestPoint, ref nearestNormal, ref nearestDistance,
                        ref nearestIsPlayer);
                    ConsiderCapsuleSweep(origin, direction, sweepStartA, sweepStartB,
                        radius, sweepDirection, sweepDistance, ignoredRoot, sweepHitBuffer,
                        ref nearestCollider, ref nearestPoint, ref nearestNormal, ref nearestDistance,
                        ref nearestIsPlayer);
                }
                else
                {
                    ConsiderCapsuleContact(origin, direction, previousProngPoint,
                        currentProngPoint, radius, ignoredRoot, overlapBuffer,
                        ref nearestCollider, ref nearestPoint, ref nearestNormal, ref nearestDistance,
                        ref nearestIsPlayer);
                }
                previousProngPoint = currentProngPoint;
            }
        }

        return nearestCollider != null;
    }

    private static void ConsiderCapsuleSweep(Vector3 origin, Vector3 direction,
        Vector3 pointA, Vector3 pointB, float radius, Vector3 sweepDirection,
        float sweepDistance, Transform ignoredRoot, RaycastHit[] hitBuffer,
        ref Collider nearestCollider, ref Vector3 nearestPoint, ref Vector3 nearestNormal, ref float nearestDistance,
        ref bool nearestIsPlayer)
    {
        // PlayerMovement's physical collider is shorter than the visible body.
        // Reuse the strike's existing player hit radius for damage as well as aim;
        // scenery still uses the precise shell radius for surface recoil.
        for (int pass = 0; pass < 2; pass++)
        {
            float contactRadius = pass == 0 ? radius : Mathf.Max(radius, StrikeCollisionRadius);
            int hitCount = Physics.CapsuleCastNonAlloc(pointA, pointB, contactRadius, sweepDirection,
                hitBuffer, sweepDistance, ~0, QueryTriggerInteraction.Ignore);
            for (int index = 0; index < hitCount; index++)
            {
                RaycastHit candidate = hitBuffer[index];
                if (candidate.collider == null ||
                    (ignoredRoot != null && candidate.transform.root == ignoredRoot))
                {
                    continue;
                }

                float contactDistance = Mathf.Max(0f,
                    Vector3.Dot(candidate.point - origin, direction));
                bool candidateIsPlayer = candidate.collider.GetComponentInParent<BoundaryPlayerState>() != null;
                if (pass == 1 && !candidateIsPlayer)
                    continue;
                if (nearestCollider != null &&
                    (!candidateIsPlayer && nearestIsPlayer ||
                     candidateIsPlayer == nearestIsPlayer && contactDistance >= nearestDistance))
                    continue;

                nearestPoint = candidate.point;
                nearestCollider = candidate.collider;
                nearestIsPlayer = candidateIsPlayer;
                nearestNormal = candidate.normal.sqrMagnitude > 0.0001f
                    ? candidate.normal.normalized
                    : -direction;
                nearestDistance = contactDistance;
            }
        }
    }

    private static void ConsiderCapsuleContact(Vector3 origin, Vector3 direction,
        Vector3 pointA, Vector3 pointB, float radius, Transform ignoredRoot,
        Collider[] overlapBuffer, ref Collider nearestCollider, ref Vector3 nearestPoint, ref Vector3 nearestNormal,
        ref float nearestDistance, ref bool nearestIsPlayer)
    {
        Vector3 segment = pointB - pointA;
        float segmentLengthSquared = segment.sqrMagnitude;

        for (int pass = 0; pass < 2; pass++)
        {
            float contactRadius = pass == 0 ? radius : Mathf.Max(radius, StrikeCollisionRadius);
            int hitCount = Physics.OverlapCapsuleNonAlloc(pointA, pointB, contactRadius, overlapBuffer,
                ~0, QueryTriggerInteraction.Ignore);
            for (int index = 0; index < hitCount; index++)
            {
                Collider candidate = overlapBuffer[index];
                if (candidate == null ||
                    (ignoredRoot != null && candidate.transform.root == ignoredRoot))
                {
                    continue;
                }

                float segmentProgress = segmentLengthSquared > 0.0001f
                    ? Mathf.Clamp01(Vector3.Dot(candidate.bounds.center - pointA, segment) /
                        segmentLengthSquared)
                    : 0f;
                Vector3 centerlinePoint = pointA + segment * segmentProgress;
                Vector3 contactPoint;
                if (candidate is MeshCollider mesh && !mesh.convex)
                {
                    // Non-convex architecture cannot answer Collider.ClosestPoint.
                    if (!candidate.Raycast(new Ray(pointA-direction*contactRadius,direction),
                            out var face, segment.magnitude+2*contactRadius)) continue;
                    contactPoint=face.point;
                }
                else contactPoint=candidate.ClosestPoint(centerlinePoint);
                float contactDistance = Mathf.Max(0f,
                    Vector3.Dot(contactPoint - origin, direction));
                bool candidateIsPlayer = candidate.GetComponentInParent<BoundaryPlayerState>() != null;
                if (pass == 1 && !candidateIsPlayer)
                    continue;
                if (nearestCollider != null &&
                    (!candidateIsPlayer && nearestIsPlayer ||
                     candidateIsPlayer == nearestIsPlayer && contactDistance >= nearestDistance))
                    continue;

                Vector3 normal = centerlinePoint - contactPoint;
                nearestPoint = contactPoint;
                nearestCollider = candidate;
                nearestIsPlayer = candidateIsPlayer;
                nearestNormal = normal.sqrMagnitude > 0.0001f ? normal.normalized : -direction;
                nearestDistance = contactDistance;
            }
        }
    }

    private static Vector3 BezierPoint(Vector3 start, Vector3 controlA,
        Vector3 controlB, Vector3 end, float progress)
    {
        float inverse = 1f - progress;
        return inverse * inverse * inverse * start +
            3f * inverse * inverse * progress * controlA +
            3f * inverse * progress * progress * controlB +
            progress * progress * progress * end;
    }

    public Vector3 GetStrikeOrigin()
    {
        return GetStrikeOrigin(0);
    }

    public Vector3 GetStrikeOrigin(int tentacleIndex)
    {
        tentacleIndex = Mathf.Clamp(tentacleIndex, 0, TentacleCount - 1);
        return transform.TransformPoint(BackAnchors[tentacleIndex]);
    }

    public void SetEquipped(bool value)
    {
        equipped = value;
        if (!value)
        {
            if (visualRoot != null)
                visualRoot.gameObject.SetActive(false);
            return;
        }

        if (Application.isBatchMode)
            return;

        EnsureVisuals();
        visualRoot.gameObject.SetActive(true);
    }

    public void PlayStrike(int strikeNumber, Vector3 worldDirection, float distance)
    {
        if (!equipped || Application.isBatchMode)
            return;

        EnsureVisuals();
        Vector3 localDirection = visualRoot.InverseTransformDirection(worldDirection);
        if (localDirection.sqrMagnitude < 0.0001f)
            localDirection = Vector3.forward;
        localDirection.Normalize();

        int mask = TentacleMaskForStrike(strikeNumber);
        for (int index = 0; index < TentacleCount; index++)
        {
            if ((mask & (1 << index)) == 0)
                continue;

            Tentacle tentacle = tentacles[index];
            tentacle.attacking = true;
            tentacle.attackStartedAt = Time.time;
            tentacle.attackDistance = Mathf.Clamp(distance, 0f, MaximumRange);
            tentacle.attackDirection = localDirection;
        }
    }

    private void EnsureVisuals()
    {
        if (visualRoot != null)
            return;

        GameObject root = new GameObject("Spider Tentacles");
        root.transform.SetParent(transform, false);
        root.transform.localPosition = Vector3.zero;
        root.transform.localRotation = Quaternion.identity;
        float inheritedScale = Mathf.Max(0.01f, transform.lossyScale.x);
        root.transform.localScale = Vector3.one / inheritedScale;
        visualRoot = root.transform;

        CreateMaterials();
        tentacles = new Tentacle[TentacleCount];
        for (int index = 0; index < TentacleCount; index++)
            tentacles[index] = CreateTentacle(index);

        movement = GetComponent<PlayerMovement>();
    }

    private void CreateMaterials()
    {
        Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
        if (litShader == null)
            litShader = Shader.Find("Standard");
        if (litShader == null)
            litShader = Shader.Find("Sprites/Default");
        if (litShader != null)
        {
            shellMaterial = new Material(litShader) { name = "Spider Tentacle Shell (Runtime)" };
            jointMaterial = new Material(litShader) { name = "Spider Tentacle Joint (Runtime)" };
            SetMetallicColor(shellMaterial, new Color(0.008f, 0.009f, 0.013f, 1f), 0.92f, 0.84f);
            SetMetallicColor(jointMaterial, new Color(0.022f, 0.025f, 0.034f, 1f), 0.88f, 0.9f);
        }

        Shader auraShader = Shader.Find("Universal Render Pipeline/Unlit");
        if (auraShader == null)
            auraShader = Shader.Find("Particles/Standard Unlit");
        if (auraShader == null)
            auraShader = Shader.Find("Unlit/Transparent");
        if (auraShader != null)
        {
            auraMaterial = new Material(auraShader) { name = "Spider Black Aura (Runtime)" };
            ConfigureAuraMaterial(auraMaterial);
        }
    }

    private static void ConfigureAuraMaterial(Material material)
    {
        Color aura = new Color(0.003f, 0.002f, 0.006f, 0.34f);
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", aura);
        if (material.HasProperty("_Color"))
            material.SetColor("_Color", aura);
        if (material.HasProperty("_Surface"))
            material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_Blend"))
            material.SetFloat("_Blend", 0f);
        if (material.HasProperty("_SrcBlend"))
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (material.HasProperty("_DstBlend"))
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (material.HasProperty("_ZWrite"))
            material.SetFloat("_ZWrite", 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;
    }

    private static void SetMetallicColor(Material material, Color color, float metallic, float smoothness)
    {
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color"))
            material.SetColor("_Color", color);
        if (material.HasProperty("_Metallic"))
            material.SetFloat("_Metallic", metallic);
        if (material.HasProperty("_Smoothness"))
            material.SetFloat("_Smoothness", smoothness);
    }

    private Tentacle CreateTentacle(int index)
    {
        GameObject host = new GameObject("Spider Tentacle " + (index + 1),
            typeof(MeshFilter), typeof(MeshRenderer));
        host.transform.SetParent(visualRoot, false);
        Mesh mesh = new Mesh { name = "Spider Tentacle " + (index + 1) };
        mesh.MarkDynamic();

        int vertexCount = (CurveSegments + 1) * RingSides;
        Vector3[] vertices = new Vector3[vertexCount];
        Vector3[] normals = new Vector3[vertexCount];
        Vector2[] uvs = new Vector2[vertexCount];
        int[] shellTriangles;
        int[] jointTriangles;
        int[] auraTriangles;
        BuildTriangles(out shellTriangles, out jointTriangles, out auraTriangles);
        for (int segment = 0; segment <= CurveSegments; segment++)
        {
            for (int side = 0; side < RingSides; side++)
            {
                int vertex = segment * RingSides + side;
                uvs[vertex] = new Vector2(side / (float)RingSides, segment / (float)CurveSegments);
            }
        }

        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.uv = uvs;
        mesh.subMeshCount = 2;
        mesh.SetTriangles(shellTriangles, 0, false);
        mesh.SetTriangles(jointTriangles, 1, false);
        Bounds tentacleBounds = new Bounds(Vector3.zero, Vector3.one * (MaximumRange * 2.5f));
        mesh.bounds = tentacleBounds;
        host.GetComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = host.GetComponent<MeshRenderer>();
        renderer.sharedMaterials = new[] { shellMaterial, jointMaterial };
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = true;

        Mesh auraMesh = new Mesh { name = "Spider Black Aura " + (index + 1) };
        auraMesh.MarkDynamic();
        auraMesh.vertices = new Vector3[vertexCount];
        auraMesh.normals = new Vector3[vertexCount];
        auraMesh.uv = uvs;
        auraMesh.subMeshCount = 1;
        auraMesh.SetTriangles(auraTriangles, 0, false);
        auraMesh.bounds = tentacleBounds;

        GameObject auraHost = new GameObject("Spider Black Aura " + (index + 1),
            typeof(MeshFilter), typeof(MeshRenderer));
        auraHost.transform.SetParent(visualRoot, false);
        auraHost.GetComponent<MeshFilter>().sharedMesh = auraMesh;
        MeshRenderer auraRenderer = auraHost.GetComponent<MeshRenderer>();
        auraRenderer.sharedMaterial = auraMaterial;
        auraRenderer.shadowCastingMode = ShadowCastingMode.Off;
        auraRenderer.receiveShadows = false;

        Mesh clawMesh = new Mesh { name = "Spider Claw " + (index + 1) };
        clawMesh.MarkDynamic();
        int clawVertexCount = ClawProngCount * (ClawCurveSegments + 1) * ClawRingSides;
        clawMesh.vertices = new Vector3[clawVertexCount];
        clawMesh.normals = new Vector3[clawVertexCount];
        clawMesh.subMeshCount = 1;
        clawMesh.SetTriangles(BuildClawTriangles(), 0, false);
        clawMesh.bounds = tentacleBounds;
        GameObject clawHost = new GameObject("Spider Claw " + (index + 1),
            typeof(MeshFilter), typeof(MeshRenderer));
        clawHost.transform.SetParent(visualRoot, false);
        clawHost.GetComponent<MeshFilter>().sharedMesh = clawMesh;
        MeshRenderer clawRenderer = clawHost.GetComponent<MeshRenderer>();
        clawRenderer.sharedMaterial = shellMaterial;
        clawRenderer.shadowCastingMode = ShadowCastingMode.Off;
        clawRenderer.receiveShadows = true;

        return new Tentacle
        {
            mesh = mesh,
            auraMesh = auraMesh,
            clawMesh = clawMesh,
            vertices = vertices,
            normals = normals,
            auraVertices = auraMesh.vertices,
            auraNormals = auraMesh.normals,
            clawVertices = clawMesh.vertices,
            clawNormals = clawMesh.normals,
            clawCurve = new Vector3[ClawProngCount * (ClawCurveSegments + 1)],
            curve = new Vector3[CurveSegments + 1],
            motionPhase = index * 2.173f,
            noiseOffset = 17.3f + index * 29.7f,
            index = index
        };
    }

    private static void BuildTriangles(out int[] shell, out int[] joints, out int[] aura)
    {
        List<int> shellIndices = new List<int>(CurveSegments * RingSides * 6);
        List<int> jointIndices = new List<int>(CurveSegments * RingSides * 2);
        List<int> auraIndices = new List<int>(CurveSegments * RingSides * 6);
        for (int segment = 0; segment < CurveSegments; segment++)
        {
            List<int> destination = segment % 3 == 2 ? jointIndices : shellIndices;
            for (int side = 0; side < RingSides; side++)
            {
                int nextSide = (side + 1) % RingSides;
                int a = segment * RingSides + side;
                int b = segment * RingSides + nextSide;
                int c = (segment + 1) * RingSides + side;
                int d = (segment + 1) * RingSides + nextSide;
                destination.Add(a);
                destination.Add(c);
                destination.Add(b);
                destination.Add(b);
                destination.Add(c);
                destination.Add(d);
                auraIndices.Add(a);
                auraIndices.Add(c);
                auraIndices.Add(b);
                auraIndices.Add(b);
                auraIndices.Add(c);
                auraIndices.Add(d);
            }
        }
        shell = shellIndices.ToArray();
        joints = jointIndices.ToArray();
        aura = auraIndices.ToArray();
    }

    private static int[] BuildClawTriangles()
    {
        List<int> indices = new List<int>(ClawProngCount * ClawCurveSegments * ClawRingSides * 6);
        for (int prong = 0; prong < ClawProngCount; prong++)
        {
            int prongBase = prong * (ClawCurveSegments + 1) * ClawRingSides;
            for (int segment = 0; segment < ClawCurveSegments; segment++)
            {
                for (int side = 0; side < ClawRingSides; side++)
                {
                    int nextSide = (side + 1) % ClawRingSides;
                    int a = prongBase + segment * ClawRingSides + side;
                    int b = prongBase + segment * ClawRingSides + nextSide;
                    int c = a + ClawRingSides;
                    int d = b + ClawRingSides;
                    indices.Add(a);
                    indices.Add(c);
                    indices.Add(b);
                    indices.Add(b);
                    indices.Add(c);
                    indices.Add(d);
                }
            }
        }

        return indices.ToArray();
    }

    private void LateUpdate()
    {
        if (!equipped || visualRoot == null || tentacles == null)
            return;

        Vector3 localVelocity = Vector3.zero;
        if (movement == null)
            movement = GetComponent<PlayerMovement>();
        if (movement != null && movement.rb != null)
            localVelocity = transform.InverseTransformDirection(movement.rb.linearVelocity);
        localVelocity = Vector3.ClampMagnitude(localVelocity, 18f);

        for (int index = 0; index < tentacles.Length; index++)
            UpdateTentacle(tentacles[index], localVelocity);
    }

    private void UpdateTentacle(Tentacle tentacle, Vector3 localVelocity)
    {
        Vector3 start = visualRoot.InverseTransformPoint(transform.TransformPoint(BackAnchors[tentacle.index]));
        if (tentacle.attacking)
        {
            float elapsed = Time.time - tentacle.attackStartedAt;
            if (elapsed >= StrikeDurationSeconds)
                tentacle.attacking = false;
            else
                BuildStrikeCurve(tentacle, start, StrikeExtensionAt(elapsed));
        }

        if (!tentacle.attacking)
            BuildIdleCurve(tentacle, start, localVelocity);

        UpdateMesh(tentacle);
    }

    private void BuildIdleCurve(Tentacle tentacle, Vector3 start, Vector3 localVelocity)
    {
        float side = tentacle.index == 0 || tentacle.index == 2 ? 1f : -1f;
        float time = Time.time * 1.3f + tentacle.motionPhase;
        float randomSide = SmoothNoise(tentacle.noiseOffset, Time.time * 0.48f) * 0.72f;
        float randomHeight = SmoothNoise(tentacle.noiseOffset + 41.7f, Time.time * 0.39f) * 0.62f;
        float randomDepth = SmoothNoise(tentacle.noiseOffset + 83.1f, Time.time * 0.44f) * 0.66f;
        float sway = Mathf.Sin(time) * 0.48f + randomSide;
        float lift = Mathf.Sin(time * 0.73f + tentacle.motionPhase) * 0.38f + randomHeight;

        Vector3 velocity = Vector3.ClampMagnitude(localVelocity, 12f);
        Vector3 travelLead = velocity * 0.075f;
        Vector3 trailingLag = -velocity * 0.025f;
        Vector3 motion = travelLead + trailingLag;

        Vector3 c1;
        Vector3 c2;
        Vector3 end;
        if (tentacle.index < 2)
        {
            // The upper pair rises over the shoulder line and curls forward,
            // following the raised silhouette in the reference image.
            c1 = start + new Vector3(side * 0.82f, 0.48f, -0.48f) + motion * 0.2f;
            c2 = start + new Vector3(side * (1.34f + sway * 0.45f), 1.72f + lift * 0.35f,
                -0.86f + randomDepth * 0.22f) + motion;
            end = start + new Vector3(side * (1.48f + sway), 2.05f + lift,
                0.18f + randomDepth) + motion;
        }
        else
        {
            // The lower pair fans out beside the waist, then hooks inward.
            c1 = start + new Vector3(side * 0.92f, -0.13f, -0.4f) + motion * 0.2f;
            c2 = start + new Vector3(side * (2.3f + sway * 0.4f), -0.02f + lift * 0.25f,
                -0.98f + randomDepth * 0.3f) + motion;
            end = start + new Vector3(side * (3.15f + sway), 0.08f + lift * 0.28f,
                -0.34f + randomDepth) + motion;
        }

        FillBezier(tentacle.curve, start, c1, c2, end);
    }

    private static float SmoothNoise(float offset, float time)
    {
        return (Mathf.PerlinNoise(offset, time) - 0.5f) * 2f;
    }

    private void BuildStrikeCurve(Tentacle tentacle, Vector3 start, float extension)
    {
        Vector3 direction = tentacle.attackDirection;
        float distance = tentacle.attackDistance * extension;
        Vector3 side = Vector3.Cross(direction, Vector3.up);
        if (side.sqrMagnitude < 0.0001f)
            side = Vector3.right;
        side.Normalize();
        float signedSide = tentacle.index == 0 || tentacle.index == 2 ? 1f : -1f;
        Vector3 end = start + direction * distance;
        Vector3 c1 = start + direction * (distance * 0.32f) + side * (signedSide * 0.08f);
        Vector3 c2 = start + direction * (distance * 0.76f) + side * (signedSide * 0.035f);
        FillBezier(tentacle.curve, start, c1, c2, end);
    }

    private static void FillBezier(Vector3[] points, Vector3 start, Vector3 controlA,
        Vector3 controlB, Vector3 end)
    {
        for (int index = 0; index < points.Length; index++)
        {
            float t = index / (float)(points.Length - 1);
            float inverse = 1f - t;
            points[index] = inverse * inverse * inverse * start +
                3f * inverse * inverse * t * controlA +
                3f * inverse * t * t * controlB +
                t * t * t * end;
        }
    }

    private void UpdateMesh(Tentacle tentacle)
    {
        for (int segment = 0; segment <= CurveSegments; segment++)
        {
            Vector3 tangent = segment == 0
                ? tentacle.curve[1] - tentacle.curve[0]
                : segment == CurveSegments
                    ? tentacle.curve[CurveSegments] - tentacle.curve[CurveSegments - 1]
                    : tentacle.curve[segment + 1] - tentacle.curve[segment - 1];
            if (tangent.sqrMagnitude < 0.0001f)
                tangent = Vector3.forward;
            tangent.Normalize();

            Vector3 reference = Mathf.Abs(Vector3.Dot(tangent, Vector3.up)) > 0.92f
                ? Vector3.forward
                : Vector3.up;
            Vector3 axisA = Vector3.Cross(tangent, reference).normalized;
            Vector3 axisB = Vector3.Cross(tangent, axisA).normalized;
            float progress = segment / (float)CurveSegments;
            float taper = Mathf.Lerp(1f, 0.34f, progress);
            float band = Mathf.Pow(Mathf.Clamp01((Mathf.Cos(progress * CurveSegments * Mathf.PI / 3f) + 1f) * 0.5f), 9f);
            float radius = ShellRadius * taper * (1f + band * 0.24f);
            float auraPulse = 2.55f + Mathf.PerlinNoise(
                tentacle.noiseOffset + progress * 3f, Time.time * 0.7f) * 0.75f;
            float auraRadius = radius * auraPulse;

            for (int side = 0; side < RingSides; side++)
            {
                float angle = side / (float)RingSides * Mathf.PI * 2f;
                Vector3 normal = axisA * Mathf.Cos(angle) + axisB * Mathf.Sin(angle);
                int vertex = segment * RingSides + side;
                tentacle.normals[vertex] = normal;
                tentacle.vertices[vertex] = tentacle.curve[segment] + normal * radius;
                tentacle.auraNormals[vertex] = normal;
                tentacle.auraVertices[vertex] = tentacle.curve[segment] + normal * auraRadius;
            }
        }

        tentacle.mesh.vertices = tentacle.vertices;
        tentacle.mesh.normals = tentacle.normals;
        tentacle.auraMesh.vertices = tentacle.auraVertices;
        tentacle.auraMesh.normals = tentacle.auraNormals;
        UpdateClawMesh(tentacle);
    }

    private static void UpdateClawMesh(Tentacle tentacle)
    {
        int last = tentacle.curve.Length - 1;
        Vector3 tip = tentacle.curve[last];
        Vector3 forward = tentacle.curve[last] - tentacle.curve[last - 1];
        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.forward;
        forward.Normalize();
        Vector3 side = Vector3.Cross(forward, Vector3.up);
        if (side.sqrMagnitude < 0.0001f)
            side = Vector3.Cross(forward, Vector3.right);
        side.Normalize();
        Vector3 up = Vector3.Cross(side, forward).normalized;
        float outerTip = ClawWidth * 0.5f - ClawTipRadius;
        float outerHeight = Mathf.Max(0f, ClawHeight * 0.5f - ClawTipRadius);
        float verticalReach = ClawHeight > 0f ? 1f : 0f;

        for (int prong = 0; prong < ClawProngCount; prong++)
        {
            float sideSign = prong == 0 ? -1f : prong == 2 ? 1f : 0f;
            float heightSign = prong == 1 ? -1f : 1f;
            float reach = prong == 1 ? ClawForwardReach : 0.42f;
            float endSide = sideSign * outerTip;
            float endHeight = heightSign * outerHeight;
            Vector3 start = tip + side * (sideSign * 0.12f);
            Vector3 controlA = start + forward * 0.28f + side * (sideSign * 0.65f) +
                up * (heightSign * verticalReach * 0.55f);
            Vector3 controlB = tip + forward * 0.86f +
                side * (endSide * 0.72f) + up * (endHeight * 0.72f * verticalReach);
            Vector3 end = tip + forward * reach + side * endSide + up * endHeight;
            int curveBase = prong * (ClawCurveSegments + 1);
            for (int segment = 0; segment <= ClawCurveSegments; segment++)
            {
                float t = segment / (float)ClawCurveSegments;
                float inverse = 1f - t;
                tentacle.clawCurve[curveBase + segment] = inverse * inverse * inverse * start +
                    3f * inverse * inverse * t * controlA +
                    3f * inverse * t * t * controlB + t * t * t * end;
            }

            for (int segment = 0; segment <= ClawCurveSegments; segment++)
            {
                Vector3 tangent = segment == 0
                    ? tentacle.clawCurve[curveBase + 1] - tentacle.clawCurve[curveBase]
                    : segment == ClawCurveSegments
                        ? tentacle.clawCurve[curveBase + segment] - tentacle.clawCurve[curveBase + segment - 1]
                        : tentacle.clawCurve[curveBase + segment + 1] -
                            tentacle.clawCurve[curveBase + segment - 1];
                if (tangent.sqrMagnitude < 0.0001f)
                    tangent = forward;
                tangent.Normalize();
                Vector3 reference = Mathf.Abs(Vector3.Dot(tangent, up)) > 0.92f ? side : up;
                Vector3 axisA = Vector3.Cross(tangent, reference).normalized;
                Vector3 axisB = Vector3.Cross(tangent, axisA).normalized;
                float progress = segment / (float)ClawCurveSegments;
                float radius = Mathf.Lerp(ClawBaseRadius, ClawTipRadius, progress);
                int vertexBase = (prong * (ClawCurveSegments + 1) + segment) * ClawRingSides;
                for (int ringSide = 0; ringSide < ClawRingSides; ringSide++)
                {
                    float angle = ringSide / (float)ClawRingSides * Mathf.PI * 2f;
                    Vector3 normal = axisA * Mathf.Cos(angle) + axisB * Mathf.Sin(angle);
                    tentacle.clawNormals[vertexBase + ringSide] = normal;
                    tentacle.clawVertices[vertexBase + ringSide] =
                        tentacle.clawCurve[curveBase + segment] + normal * radius;
                }
            }
        }

        tentacle.clawMesh.vertices = tentacle.clawVertices;
        tentacle.clawMesh.normals = tentacle.clawNormals;
    }

    private static float EaseOut(float value)
    {
        value = Mathf.Clamp01(value);
        return 1f - Mathf.Pow(1f - value, 3f);
    }

    private void OnDestroy()
    {
        if (visualRoot != null)
        {
            if (tentacles != null)
            {
                for (int index = 0; index < tentacles.Length; index++)
                {
                    if (tentacles[index] != null && tentacles[index].mesh != null)
                        Destroy(tentacles[index].mesh);
                    if (tentacles[index] != null && tentacles[index].auraMesh != null)
                        Destroy(tentacles[index].auraMesh);
                    if (tentacles[index] != null && tentacles[index].clawMesh != null)
                        Destroy(tentacles[index].clawMesh);
                }
            }
            Destroy(visualRoot.gameObject);
        }
        if (shellMaterial != null)
            Destroy(shellMaterial);
        if (jointMaterial != null)
            Destroy(jointMaterial);
        if (auraMaterial != null)
            Destroy(auraMaterial);
    }
}
