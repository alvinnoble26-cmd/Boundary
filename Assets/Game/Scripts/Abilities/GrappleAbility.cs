using UnityEngine;

public sealed class GrappleAbility : MonoBehaviour, IAbility
{
    public AbilityId Id => AbilityId.Grapple;
    public float CooldownDuration => CooldownSeconds;
    public bool IsActive => active;
    public const float CooldownSeconds = 4.6875f;
    private const float FullTensionDistance = 50f;
    public const float MaximumRange = FullTensionDistance * 1.5f * .85f;
    public const float MaximumActiveDuration = 4f;
    public const float MaximumServerFacingAngle = 60f;
    public const float MaximumTraversalSpeed = 70f;
    public const float MinimumTraversalSpeed = 52f;
    public const float TraversalAcceleration = 360f;
    private const float SwingSteeringAcceleration = 38f;
    public const float ReleaseDistance = 4f;
    // The void contains solid recovery towers and decks below the rim. The
    // validated ray hit determines whether there is anything to hook there.
    public static bool IsColiseumAnchor(Vector3 point) =>
        point.x * point.x + point.z * point.z <= ColiseumTerraces.OuterRadius * ColiseumTerraces.OuterRadius;

    private const float CableSpeed = 160f;
    private const float MinimumCableTravelTime = 0.06f;
    private const float MaximumCableTravelTime = 0.29f;

    private PlayerMovement movement;
    private PlayerWindPresentation windPresentation;
    private LineRenderer rope;
    private bool active;
    private bool movable;
    private Vector3 anchor;
    private Transform target;
    private Vector3 targetLocalAnchor;
    private float ropeStartTime;
    private float cableTravelDuration;
    private bool attached;
    private bool yankApplied;
    private bool followingMovingSupport;
    private Cam localCamera;
    private Material electricMaterial;
    private bool paperRibbon;
    private ParticleSystem anchorSparks;
    private ParticleSystem cableParticles;
    private float nextCableParticleTime;

    private static readonly Color CableCyan = new Color(0.15f, 0.82f, 1f, 0.96f);
    private static readonly Color CableWhite = new Color(0.95f, 1f, 1f, 1f);
    private static readonly Color CableGlow = new Color(0.1f, 1.3f, 2.6f, 0.38f);

    private const int CablePoints = 27;
    private const float SnapSeconds = 0.16f;
    private LineRenderer cableGlow;
    private float attachedAt = -10f;

    private void Awake()
    {
        movement = GetComponent<PlayerMovement>();
        windPresentation = GetComponent<PlayerWindPresentation>();
    }

    private void FixedUpdate()
    {
        if (BoundarySkyline.Enabled || !active || !attached || movable || movement == null || !movement.HasSimulationAuthority || movement.rb == null)
            return;

        Vector3 delta = anchor - movement.rb.worldCenterOfMass;
        if (delta.magnitude <= ReleaseDistance)
            return;

        movement.SetMovementSuppressed(true, MaximumTraversalSpeed, false);
        windPresentation?.TriggerAbilityWind(0.88f, 0.16f);
        bool catchTick = !yankApplied;
        if (catchTick)
        {
            yankApplied = true;
            localCamera?.PlayGrappleYank();
        }
        movement.rb.linearVelocity = CalculateTraversalVelocity(
            movement.rb.linearVelocity,
            delta,
            Time.fixedDeltaTime, catchTick, SwingInput(movement));
    }

    private AudioSource cableTone;
    private void LateUpdate()
    {
        if (!active || rope == null)
            return;
        Vector3 start = localCamera != null && movement != null && movement.isOwner
            ? localCamera.GetGrappleArmOrigin()
            : transform.position + Vector3.up * PlayerMovement.ScaleDistance(1.1f);
        Vector3 anchorPosition = target != null ? target.TransformPoint(targetLocalAnchor) : anchor;
        float travelProgress = Mathf.Clamp01((Time.time - ropeStartTime) / cableTravelDuration);
        Vector3 end = Vector3.Lerp(start, anchorPosition, Mathf.SmoothStep(0f, 1f, travelProgress));
        if (!attached && travelProgress >= 1f)
            Attach(anchorPosition);
        Vector3 delta = end - start;
        if (attached && movement)
        {
            float load = Mathf.InverseLerp(3,34,movement.WorldVelocity.magnitude);
            SfxManager.Sustain(ref cableTone,transform,Fx.TensionLoop,.045f + load * .12f,22,.78f + .55f * load);
        }
        Vector3 sideways = Vector3.Cross(delta, Vector3.up);
        if (sideways.sqrMagnitude < 0.001f)
            sideways = Vector3.right;
        sideways.Normalize();
        Vector3 lift = Vector3.Cross(sideways, delta.normalized).normalized;

        float snap = attached ? 1f - Mathf.Clamp01((Time.time - attachedAt) / SnapSeconds) : 0f;
        float reach = Mathf.Min(delta.magnitude * .18f,3.6f);
        float wave = attached ? snap*snap*.22f : 1f-travelProgress*.65f;
        float phase = attached ? 1f+(1f-snap)*.5f : travelProgress;
        for (int index = 0; index < rope.positionCount; index++)
        {
            float t = index / (float)(rope.positionCount - 1);
            float envelope = Mathf.Sin(t * Mathf.PI) * reach * wave;
            float bend = (t-phase)*Mathf.PI*2.5f;
            Vector3 point = Vector3.Lerp(start,end,t) + envelope *
                (sideways*Mathf.Sin(bend) + lift*(.55f*Mathf.Cos(bend)-.15f));
            rope.SetPosition(index, point);
            if (cableGlow != null)
                cableGlow.SetPosition(index, point);
        }
        rope.widthMultiplier = (paperRibbon ? .195f : .08f) + snap * 0.12f;
        if (paperRibbon) return;
        if (cableGlow != null)
        {
            cableGlow.widthMultiplier = 0.42f + snap * 0.5f;
            Color glow = CableGlow;
            glow.a = Mathf.Clamp01(CableGlow.a + snap * 0.45f);
            cableGlow.startColor = cableGlow.endColor = glow;
        }
        UpdateElectricEffects(start, end);
    }

    public void Activate() { }

    internal void FollowMovingSupport(Vector3 point)
    {
        if (!active || movable || target != null || !IsColiseumAnchor(point))
            return;

        // A terrain support can arrive after the cast RPC. Bind only near its confirmed hit.
        if (!followingMovingSupport && (point - anchor).sqrMagnitude > 3f * 3f)
            return;

        followingMovingSupport = true;
        anchor = point;
    }

    public void BeginPresentation(Vector3 hitPoint, Transform liveTarget, bool pullsTarget,
        float elapsed = 0f)
    {
        anchor = hitPoint;
        followingMovingSupport = false;
        target = liveTarget;
        targetLocalAnchor = target != null ? target.InverseTransformPoint(hitPoint) : Vector3.zero;
        movable = pullsTarget;
        active = true;
        attached = false;
        yankApplied = false;
        ropeStartTime = Time.time - Mathf.Max(0f, elapsed);
        Vector3 presentationStart = movement != null && movement.isOwner
            ? GetComponentInChildren<Cam>(true)?.GetGrappleArmOrigin() ?? transform.position
            : transform.position + Vector3.up * PlayerMovement.ScaleDistance(1.1f);
        cableTravelDuration = GetCableTravelDuration(Vector3.Distance(presentationStart, hitPoint));
        if (movement != null && movement.isOwner)
        {
            localCamera = GetComponentInChildren<Cam>(true);
            localCamera?.SetGrappleArmActive(true, hitPoint - transform.position);
        }
        bool paper = !Application.isBatchMode && TryGetComponent<PlayerAbilities>(out var caster) &&
            caster.EquippedSkinId == "flipshred";
        if (paper != paperRibbon) ClearElectricEffects();
        paperRibbon = paper;
        if (paperRibbon && !electricMaterial)
            electricMaterial = SkinCombatEffects.PaperCable(presentationStart);
        else if (electricMaterial == null)
            electricMaterial = CreateMobileSafeRopeMaterial();
        if (rope == null)
        {
            rope = gameObject.AddComponent<LineRenderer>();
            rope.positionCount = CablePoints;
            rope.startWidth = rope.endWidth = 1f;
            rope.widthMultiplier = 0.08f;
            rope.numCornerVertices = 3;
            rope.numCapVertices = 3;
        }
        rope.sharedMaterial = electricMaterial;
        rope.textureMode = paperRibbon ? LineTextureMode.Tile : LineTextureMode.Stretch;
        rope.startColor = CableWhite;
        rope.endColor = paperRibbon ? CableWhite : CableCyan;
        rope.enabled = true;
        if (!paperRibbon) EnsureCableGlow();
        if (cableGlow != null)
            cableGlow.enabled = !paperRibbon;
        SfxManager.PlayGrappleActivation(transform.position);
        if (!paperRibbon) CreateLaunchEffects();
    }

    public void EndPresentation()
    {
        if (cableTone) cableTone.Stop();
        bool wasActive = active;
        if (wasActive && attached && isActiveAndEnabled) SfxManager.At(Fx.Release, transform.position, .34f);
        active = false;
        attached = false;
        if (wasActive && yankApplied && !BoundarySkyline.Enabled && movement != null && movement.HasSimulationAuthority)
            movement.ReleaseMovementSuppressionPreservingMomentum(grapple:true);
        if (movement != null && movement.isOwner)
        {
            localCamera?.SetGrappleArmActive(false, Vector3.forward);
            if (wasActive)
                localCamera?.RequestImpactShake(0.1f, 0.035f);
        }
        if (rope != null)
            rope.enabled = false;
        if (cableGlow != null)
            cableGlow.enabled = false;
        ClearElectricEffects();
    }

    public static float GetCableTravelDuration(float distance)
    {
        return Mathf.Clamp(distance / CableSpeed, MinimumCableTravelTime, MaximumCableTravelTime);
    }

    internal static Vector3 SwingInput(PlayerMovement movement)
    {
        Transform basis=movement.orientation ? movement.orientation : movement.transform;
        return Vector3.ClampMagnitude(basis.right*movement.moveInput.x + basis.forward*movement.moveInput.y,1);
    }

    public static Vector3 CloseCatchVelocity(Vector3 velocity, Vector3 offset)
    {
        // Cover the short gap in about 0.12 seconds. Keep lateral momentum and
        // avoid stacking another launch on a fighter already flying toward it.
        float distance = offset.magnitude;
        if (distance < .1f) return velocity;
        Vector3 inward = offset / distance;
        float speed = Mathf.Min(distance / .12f, MinimumTraversalSpeed);
        float boost = Mathf.Clamp(speed - Vector3.Dot(velocity, inward), 0f, MinimumTraversalSpeed);
        return Vector3.ClampMagnitude(velocity + inward * boost, MaximumTraversalSpeed);
    }

    public static Vector3 CalculateTraversalVelocity(Vector3 currentVelocity, Vector3 anchorOffset,
        float deltaTime, bool catchTick=false, Vector3 steering=default)
    {
        float distance=anchorOffset.magnitude;
        if(distance<.001f || deltaTime<=0) return currentVelocity;
        Vector3 inward=anchorOffset/distance;
        float tension=Mathf.SmoothStep(0,1,Mathf.InverseLerp(ReleaseDistance,FullTensionDistance,distance));
        float inwardSpeed=Vector3.Dot(currentVelocity,inward);
        Vector3 lateral=currentVelocity-inward*inwardSpeed;
        if(catchTick)
            inwardSpeed+=MinimumTraversalSpeed;
        // Accelerate along the tether. Crosswise velocity carries the fighter around the anchor.
        float pull=TraversalAcceleration*Mathf.Lerp(.40f,.70f,tension);
        if (!catchTick) inwardSpeed+=pull*deltaTime;
        lateral+=Vector3.ProjectOnPlane(steering,inward)*(SwingSteeringAcceleration*deltaTime);
        return Vector3.ClampMagnitude(lateral+inward*inwardSpeed,MaximumTraversalSpeed);
    }

    public static bool HasTimedOut(float activatedAt, float currentTime)
    {
        return currentTime - activatedAt >= MaximumActiveDuration;
    }

    public static bool IsAimWithinServerFacing(Vector3 serverForward, Vector3 aimDirection)
    {
        Vector3 flatForward = Vector3.ProjectOnPlane(serverForward, Vector3.up);
        Vector3 flatAim = Vector3.ProjectOnPlane(aimDirection, Vector3.up);
        if (flatForward.sqrMagnitude < 0.0001f)
            return false;
        if (flatAim.sqrMagnitude < 0.0001f)
            return aimDirection.sqrMagnitude >= 0.0001f;

        float minimumDot = Mathf.Cos(MaximumServerFacingAngle * Mathf.Deg2Rad);
        return Vector3.Dot(flatForward.normalized, flatAim.normalized) >= minimumDot;
    }

    private void Attach(Vector3 anchorPosition)
    {
        if (attached)
            return;

        attached = true;
        attachedAt = Time.time;
        anchor = anchorPosition;
        if (BoundarySkyline.Enabled && !movable)
        {
            windPresentation?.TriggerAbilityWind(0.88f, 0.16f);
            localCamera?.PlayGrappleYank();
        }
        if (!paperRibbon) CreateAnchorEffects();
        if (movement && movement.isOwner && !movement.IsCpuControlled) SfxManager.Cue(Fx.Hook,.46f);
        else SfxManager.At(Fx.Hook, anchorPosition, .39f);
        PlayAttachSnap(anchorPosition);
    }

    /// <summary>The cable snapping taut: a quick flash at the anchor, sparks and an owner jolt.</summary>
    private void PlayAttachSnap(Vector3 anchorPosition)
    {
        if (!ImpactJuice.Enabled)
            return;
        ImpactJuice.Burst(anchorPosition, new Color(1f, 2.4f, 3f, 1f), 1.5f, 0.18f, 18f);
        Vector3 back = movement != null ? movement.transform.position - anchorPosition : Vector3.up;
        ImpactJuice.Sparks(anchorPosition, back, new Color(1f, 2.4f, 3f, 1f), new Color(2.8f, 3f, 3f, 1f),
            20, 14f, 110f, 0.07f, 0.3f);
        if (movement != null && movement.isOwner && !movement.IsCpuControlled)
        {
            ImpactJuice.HitStop(0.035f);
            localCamera?.RequestImpactShake(0.18f, 0.08f);
        }
    }

    private void EnsureCableGlow()
    {
        if (cableGlow != null || Application.isBatchMode)
            return;
        GameObject glowObject = new GameObject("Grapple Cable Glow");
        glowObject.transform.SetParent(transform, false);
        cableGlow = glowObject.AddComponent<LineRenderer>();
        cableGlow.useWorldSpace = true;
        cableGlow.positionCount = CablePoints;
        cableGlow.numCapVertices = 3;
        cableGlow.sharedMaterial = ImpactJuice.GlowLineMaterial();
        cableGlow.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        cableGlow.receiveShadows = false;
        cableGlow.startColor = cableGlow.endColor = CableGlow;
    }

    private static Material CreateMobileSafeRopeMaterial()
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
            shader = Shader.Find("UI/Default");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Unlit");
        Material material = shader != null ? new Material(shader) : null;
        if (material != null)
        {
            material.SetColor("_Color", Color.white);
            material.SetColor("_BaseColor", Color.white);
        }
        return material;
    }

    private void CreateLaunchEffects()
    {
        if (anchorSparks != null)
            Destroy(anchorSparks.gameObject);
        if (cableParticles != null)
            Destroy(cableParticles.gameObject);
        anchorSparks = null;
        cableParticles = null;
        if (electricMaterial == null)
            return;

        Vector3 start = localCamera != null && movement != null && movement.isOwner
            ? localCamera.GetGrappleArmOrigin()
            : transform.position + Vector3.up * PlayerMovement.ScaleDistance(1.1f);
        SpawnMuzzleFlash(start);

        GameObject cableObject = new GameObject("Grapple Traveling Particles", typeof(ParticleSystem));
        cableParticles = cableObject.GetComponent<ParticleSystem>();
        ConfigureSparks(cableParticles, 0f, 28);
        nextCableParticleTime = Time.time;
    }

    private void CreateAnchorEffects()
    {
        if (anchorSparks != null)
            Destroy(anchorSparks.gameObject);
        GameObject anchorObject = new GameObject("Grapple Anchor Sparks", typeof(ParticleSystem));
        anchorObject.transform.position = anchor;
        anchorSparks = anchorObject.GetComponent<ParticleSystem>();
        ConfigureSparks(anchorSparks, 28f, 36);
    }

    private void UpdateElectricEffects(Vector3 start, Vector3 end)
    {
        if (anchorSparks != null)
            anchorSparks.transform.position = end;
        if (cableParticles == null || Time.time < nextCableParticleTime)
            return;

        nextCableParticleTime = Time.time + 0.025f;
        Vector3 velocity = (end - start).normalized * 24f;
        for (int index = 0; index < 3; index++)
        {
            float t = Mathf.Repeat((Time.time - ropeStartTime) * 1.8f + index / 3f, 1f);
            ParticleSystem.EmitParams particle = new ParticleSystem.EmitParams
            {
                position = Vector3.Lerp(start, end, t),
                velocity = velocity,
                startColor = CableWhite,
                startSize = 0.07f,
                startLifetime = 0.12f
            };
            cableParticles.Emit(particle, 1);
        }
    }

    private void SpawnMuzzleFlash(Vector3 position)
    {
        GameObject flashObject = new GameObject("Grapple Muzzle Flash", typeof(ParticleSystem));
        flashObject.transform.position = position;
        ParticleSystem flash = flashObject.GetComponent<ParticleSystem>();
        ConfigureSparks(flash, 0f, 32);
        ParticleSystem.EmissionModule emission = flash.emission;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 20) });
        flash.Play();
        Destroy(flashObject, 0.45f);
    }

    private void ConfigureSparks(ParticleSystem particles, float rate, int maxParticles)
    {
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = particles.main;
        main.loop = rate > 0f;
        main.duration = 0.35f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.28f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 4.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.075f);
        main.startColor = new ParticleSystem.MinMaxGradient(CableWhite, CableCyan);
        main.maxParticles = maxParticles;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        ParticleSystem.EmissionModule emission = particles.emission;
        emission.rateOverTime = rate;
        ParticleSystem.ShapeModule shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.06f;
        ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = electricMaterial;
    }

    private void ClearElectricEffects()
    {
        if (anchorSparks != null)
            Destroy(anchorSparks.gameObject);
        anchorSparks = null;
        if (cableParticles != null)
            Destroy(cableParticles.gameObject);
        cableParticles = null;
        if (electricMaterial != null)
            Destroy(electricMaterial);
        electricMaterial = null;
    }

    private void OnDestroy()
    {
        ClearElectricEffects();
    }

    private void OnDisable()
    {
        EndPresentation();
    }
}
