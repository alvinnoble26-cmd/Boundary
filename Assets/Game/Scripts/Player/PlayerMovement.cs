using UnityEngine;
using PurrNet;

[RequireComponent(typeof(Rigidbody))]
public partial class PlayerMovement : NetworkBehaviour
{
    public const float CharacterScale = 1.3f;
    public const float StandingCenterHeight = 1.15f * CharacterScale;
    public const float DefaultMaxSpeed = 24.75f;
    private const float SpiderRecoilMomentumCarrySeconds = 1.25f;

    [Header("Slope Movement")]
    public float maxSlopeAngle = 45f;
    private RaycastHit slopeHit;
    private bool exitingSlope;

    [Header("Movement")]
    public float acceleration = 90f;
    public float airborneAcceleration = 90f;
    public float maxSpeed = DefaultMaxSpeed;
    public float deceleration = 20f;
    public float jumpForce = 22.95f;
    internal const float GravityY = -35f;
    // Retained for prefab serialization compatibility.
    public float fallGravityMultiplier = 1f;

    [Header("Mobile Input")]
    public float deadzone = 0.15f;
    public float inputSmoothing = 60f;

    [Header("Stopping Control")]
    [SerializeField, Min(1f)] private float groundedStopDeceleration = 42f;
    [SerializeField, Min(0f)] private float airborneStopDeceleration = 6f;
    [SerializeField, Min(0.01f)] private float stopSpeedThreshold = 0.12f;

    [Header("Detection")]
    public LayerMask groundMask = ~0;
    private int looseDebrisMask;
    public float groundCheckDistance = 0.25f;
    public float wallCheckDistance = 0.7f;
    public float wallSphereRadius = 0.35f;

    [Header("Wall Settings")]
    public float wallJumpUp = 22.5f;
    public float wallJumpSide = 22.5f;
    public float wallStickTime = 0.25f;
    public float wallSlideSpeed = 3.5f;
    public float wallAttachForce = 15f;
    [Min(1f)] public float wallRunSpeedMultiplier = 1.5f;

    [Header("Tilt Settings")]
    public float uprightStrength = 10f;
    public float wallTiltAngle = 25f;
    public float backTiltAngle = 10f;

    [Header("Refs")]
    public Transform orientation;
    public PlayerInputReader input;

    [Header("Boundary Physics")]
    [SerializeField, Min(5f)] private float maximumBoundaryVerticalSpeed = 26f;
    private float slideJumpVerticalSpeedAllowance = -1f;

    [HideInInspector] public Rigidbody rb;
    [HideInInspector] public Vector2 moveInput;

    public bool IsCpuControlled { get; private set; }
    public bool IsPracticeDummy { get; private set; }
    public bool IsPracticeAutopilot { get; private set; }
    public Vector3 PracticeAutopilotAim { get; set; }

    public void SetPracticeAutopilot(bool active)
    {
#if UNITY_EDITOR
        active = active && isOwner && isServer && GameManager.I != null && GameManager.I.IsCpuPractice;
#else
        active = false;
#endif
        if (input != null) input.ConsumeJump();
        IsPracticeAutopilot = active;
        PracticeAutopilotAim = Vector3.zero;
        cpuMoveInput = Vector2.zero;
        smoothedMoveInput = Vector2.zero;
        moveInput = Vector2.zero;
    }

    public bool HasSimulationAuthority => BoundarySkyline.Enabled ? isServer : isOwner || (IsCpuControlled && isServer);
    private Vector2 cpuMoveInput;

    public void ConfigureCpuControl()
    {
        IsCpuControlled = true;
    }

    public void ConfigurePracticeDummy()
    {
        IsCpuControlled = true;
        IsPracticeDummy = true;
    }

    public void SetCpuInput(Vector3 worldDirection, bool jump)
    {
        if ((!IsCpuControlled && !IsPracticeAutopilot) || !isServer) return;
#if UNITY_EDITOR
        if (IsPracticeAutopilot)
        {
            cpuMoveInput = Vector2.ClampMagnitude(new Vector2(worldDirection.x, worldDirection.z), 1f);
            if (jump) RequestJump();
            return;
        }
#endif
        Transform basis = orientation != null ? orientation : transform;
        cpuMoveInput = Vector2.ClampMagnitude(new Vector2(
            Vector3.Dot(worldDirection, basis.right), Vector3.Dot(worldDirection, basis.forward)), 1f);
        if (jump) RequestJump();
    }

    public bool IsGrounded => UseCityReplica ? CityGrounded : isGrounded;
    public bool IsWallRunning => UseCityReplica ? CityWallRunning : !isGrounded && wallStickCounter > 0f;
    public bool CanWallJump => IsWallRunning;
    public Vector3 WallRunNormal => IsWallRunning ? wallNormal : Vector3.zero;
    public bool IsStableGrounded { get; private set; }
    public bool JumpPressedThisFrame { get; private set; }
    internal uint GroundJumpCount { get; private set; }
    public bool MovementSuppressed { get; private set; }
    public bool IsStunned => UseCityReplica ? CityStunned : Time.time < stunnedUntil;
    public float ExternalSpeedCap { get; private set; } = -1f;
    public float ExternalSpeedMultiplier { get; private set; } = 1f;
    private float GroundSpeedCap => (ExternalSpeedCap > 0f ? ExternalSpeedCap : maxSpeed) * ExternalSpeedMultiplier;
    private readonly System.Collections.Generic.Dictionary<int, float> externalSpeedModifiers =
        new System.Collections.Generic.Dictionary<int, float>();
    private float preservedMomentumSpeedCap = -1f;
    private float preservedMomentumStartedAt;
    private float preservedMomentumUntil;
    [SerializeField, Min(0f)] private float grappleMomentumCarryDuration = 0.9f;

    public Vector3 LastFlatMoveDir { get; private set; } = Vector3.forward;

    public Vector3 CurrentAimFlatDir
    {
        get
        {
            Vector3 fwd = orientation ? orientation.forward : transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude > 0.0001f) return fwd.normalized;
            if (LastFlatMoveDir.sqrMagnitude > 0.0001f) return LastFlatMoveDir.normalized;
            return Vector3.forward;
        }
    }

    private bool isGrounded;
    private bool jumpRequested;
    private bool airBrakePressWasSuppressed;
    private bool slideJumpExecutedThisStep;
    private bool heldJumpUsedOnCurrentGroundContact;
    private bool movementSuppressionAllowsEnvironmentalRelease = true;
    private float stunnedUntil;

    private Vector3 wallNormal;
    private float wallStickCounter;
    private float uprightUntil;

    private Collider myCol;
    private Vector2 smoothedMoveInput;
    private BoundaryPlayerState boundaryState;
    private float viewYaw;
    private bool hasViewYaw;

    public float CurrentWallRunTilt
    {
        get
        {
            if (!IsWallRunning || Time.time < uprightUntil)
                return 0f;

            Transform basis = orientation ? orientation : transform;
            Vector3 localWallNormal = basis.InverseTransformDirection(wallNormal);
            return localWallNormal.x > 0f ? -wallTiltAngle : wallTiltAngle;
        }
    }

private SlideAbility slideAbility;
private PlayerAbilities playerAbilities;

void Awake()
{
    transform.localScale *= CharacterScale;
    rb = GetComponent<Rigidbody>();
    myCol = GetComponent<Collider>();
    if (BoundarySkyline.Enabled) { looseDebrisMask=LayerMask.GetMask("Debris"); groundMask |= looseDebrisMask; }
    if (input == null) input = GetComponent<PlayerInputReader>();
    if (orientation == null) orientation = transform;
    slideAbility = GetComponentInChildren<SlideAbility>();
    playerAbilities = GetComponent<PlayerAbilities>();
    boundaryState = GetComponent<BoundaryPlayerState>();
    viewYaw = transform.eulerAngles.y;
    if (GetComponent<PlayerOutlinePresentation>() == null)
        gameObject.AddComponent<PlayerOutlinePresentation>();
}

    public static float ScaleDistance(float distance) => distance * CharacterScale;
    protected override void OnSpawned()
{
    airBrakeSpentStock = 0;
    rideArena = null;
    ColiseumRideIndex = -1;
    ColiseumRideSerial = 0;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    jumpingFromCoach = -1;
    if (isServer && occupiedTransitLine.value != -1) occupiedTransitLine.value = -1;
#endif
    if (BoundarySkyline.Enabled) ConfigurePhysicsAuthority();
    else StartCoroutine(SetupPhysicsAuthority());
}

private System.Collections.IEnumerator SetupPhysicsAuthority()
{
    yield return new WaitUntil(() => rb != null);

    yield return null;

    ConfigurePhysicsAuthority();
}

private void ConfigurePhysicsAuthority()
{
    if (rb == null) rb = GetComponent<Rigidbody>();
    Debug.Log($"[Move] OnSpawned isOwner={isOwner} kinematic(before)={rb.isKinematic}");

    if (HasSimulationAuthority)
    {
        rb.isKinematic = false;
        if (ColiseumMap.Selected) ResetArrivalPose();
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
    }
    else
    {
        rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
        rb.isKinematic = true;
        // City replicas already interpolate in NetworkTransform. A second
        // physics interpolation can pull the body back to the last fixed pose.
        if (BoundarySkyline.Enabled) rb.interpolation = RigidbodyInterpolation.None;
    }

    Debug.Log($"[Move] after: isOwner={isOwner} kinematic(after)={rb.isKinematic}");
}

    public void SetMovementSuppressed(bool on, float speedCap = -1f, bool allowEnvironmentalRelease = true)
    {
        MovementSuppressed = on;
        ExternalSpeedCap = speedCap;
        movementSuppressionAllowsEnvironmentalRelease = allowEnvironmentalRelease;
        if (on)
        {
            preservedMomentumSpeedCap = -1f;
            preservedMomentumUntil = 0f;
        }
    }

    public void SetExternalSpeedMultiplier(int sourceId, float multiplier)
    {
        if (sourceId == 0)
            return;
        externalSpeedModifiers[sourceId] = Mathf.Max(0.05f, multiplier);
        RecalculateExternalSpeedMultiplier();
    }

    public void RemoveExternalSpeedMultiplier(int sourceId)
    {
        if (externalSpeedModifiers.Remove(sourceId))
            RecalculateExternalSpeedMultiplier();
    }

    private void RecalculateExternalSpeedMultiplier()
    {
        float combined = 1f;
        foreach (float multiplier in externalSpeedModifiers.Values)
            combined *= multiplier;
        ExternalSpeedMultiplier = Mathf.Clamp(combined, 0.2f, 2.5f);
    }

    public void ReleaseMovementSuppressionPreservingMomentum(float carryDuration = -1f, bool grapple = false)
    {
        bool releasingGrapple = grapple && MovementSuppressed;
        MovementSuppressed = false;
        ExternalSpeedCap = -1f;
        movementSuppressionAllowsEnvironmentalRelease = true;

        if (rb == null)
            return;

        Vector3 velocity = rb.linearVelocity;
        if (releasingGrapple)
        {
            velocity.y = Mathf.Min(velocity.y, jumpForce / rb.mass);
            rb.linearVelocity = velocity;
        }
        preservedMomentumSpeedCap = new Vector3(velocity.x, 0f, velocity.z).magnitude;
        preservedMomentumStartedAt = Time.time;
        float duration = carryDuration >= 0f ? carryDuration :
            releasingGrapple ? Mathf.Min(.25f, grappleMomentumCarryDuration) : grappleMomentumCarryDuration;
        preservedMomentumUntil = Time.time + duration;
    }

    public void SetViewYaw(float yaw)
    {
        viewYaw = Mathf.Repeat(yaw, 360f);
        hasViewYaw = true;
    }

    void FixedUpdate()
    {
        StepMovement();
        if (HasSimulationAuthority && rb && !rb.isKinematic && rb.useGravity)
            rb.AddForce(Vector3.up * (GravityY - Physics.gravity.y), ForceMode.Acceleration);
    }

    private void StepMovement()
    {
        if (boundaryState && boundaryState.Respawning)
        {
            jumpRequested=JumpPressedThisFrame=false;
            if (isOwner && input!=null) input.ConsumeJump();
            ConsumeCityJump();
            return;
        }
        CollectCityInput();
        if (BoundarySkyline.Enabled && BoundaryMatchController.Instance != null &&
            BoundaryMatchController.Instance.PhaseBreakFrozen)
        {
            if (isServer)
            {
                jumpRequested = false;
                JumpPressedThisFrame = false;
                if (isOwner && input != null) input.ConsumeJump();
                ConsumeCityJump();
            }
            return;
        }
        UpdateTransitPassenger();

        if (!HasSimulationAuthority) return;
        if (ColiseumMap.Selected) RecoverEmbeddedFeet();
        PublishCityMotion();
        if (IsPracticeDummy)
        {
            if (rb != null)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            UpdateGrounded();
            ApplyMasterRotation();
            return;
        }
        slideJumpExecutedThisStep = false;
        if (slideJumpVerticalSpeedAllowance > 0f && rb != null && rb.linearVelocity.y <= 0f)
            slideJumpVerticalSpeedAllowance = -1f;
        bool remoteInput = BoundarySkyline.Enabled && !isOwner && !IsCpuControlled;
        Vector2 raw = (IsCpuControlled || IsPracticeAutopilot) ? cpuMoveInput :
            remoteInput ? CityRemoteStick : input != null ? input.Move : Vector2.zero;
        raw = Vector2.ClampMagnitude(raw, 1f);
        float stickMagnitude = raw.magnitude;
        if (stickMagnitude < deadzone)
            raw = Vector2.zero;

        if (raw == Vector2.zero)
        {
            smoothedMoveInput = Vector2.zero;
        }
        else
        {
            float k = 1f - Mathf.Exp(-inputSmoothing * Time.fixedDeltaTime);
            smoothedMoveInput = Vector2.Lerp(smoothedMoveInput, raw, k);
        }

        moveInput = smoothedMoveInput;
#if UNITY_EDITOR
        if (IsPracticeAutopilot)
        {
            Transform basis = orientation != null ? orientation : transform;
            Vector3 worldInput = new Vector3(moveInput.x, 0f, moveInput.y);
            moveInput = new Vector2(Vector3.Dot(worldInput, basis.right), Vector3.Dot(worldInput, basis.forward));
        }
#endif

        if (!IsCpuControlled && !IsPracticeAutopilot &&
            (remoteInput ? ConsumeCityJump() : input != null && input.ConsumeJump()))
        {
            RequestJump();
        }
        UpdateGrounded();

        if (!isGrounded)
        {
            heldJumpUsedOnCurrentGroundContact = false;
        }
        else if (!IsCpuControlled && !IsPracticeAutopilot && !heldJumpUsedOnCurrentGroundContact &&
            (remoteInput ? CityRemoteJumpHeld : input != null && input.IsJumpHeld))
        {
            heldJumpUsedOnCurrentGroundContact = true;
            RequestJump();
        }

        UpdateBoundaryFooting();
        if (StepTidalDrag() || StepColiseumMobility()) return;
        HandleWallDetection();

        if (slideJumpExecutedThisStep || TryExecuteRequestedSlideJump())
        {
            ApplyBoundaryForces();
            ApplyMasterRotation();
            JumpPressedThisFrame = false;
            jumpRequested = false;
            slideJumpExecutedThisStep = false;
            return;
        }

        if (MovementSuppressed || IsStunned)
        {
            ApplyBoundaryForces();
            ApplyMasterRotation();
            JumpPressedThisFrame = false;
            jumpRequested = false;
            return;
        }

        PerformNormalMovement(stickMagnitude);
        HandleGravityAndWallPhysics();
        if (ColiseumMap.Selected && !isGrounded) AssistColiseumLedge();
        HandleJump();
        ApplyBoundaryForces();
        ApplyMasterRotation();

        float cap = GroundSpeedCap;
        if (IsWallRunning)
            cap *= wallRunSpeedMultiplier;
        if (Time.time >= preservedMomentumUntil)
        {
            preservedMomentumSpeedCap = -1f;
        }
        else if (preservedMomentumSpeedCap > cap)
        {
            float carryProgress = Mathf.InverseLerp(
                preservedMomentumStartedAt,
                preservedMomentumUntil,
                Time.time);
            cap = Mathf.Lerp(preservedMomentumSpeedCap, cap, carryProgress);
            Vector3 horizontalVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
            if (horizontalVelocity.magnitude <= maxSpeed)
                preservedMomentumSpeedCap = -1f;
        }
        var bowMatch = BoundaryMatchController.Instance;
        if (Time.time >= preservedMomentumUntil && bowMatch && bowMatch.Stars.chargeStarted > 0 &&
            bowMatch.CarryingStar(boundaryState))
            cap *= 1f - .18f * Mathf.Abs(moveInput.x);
        ClampHorizontalSpeed(cap);

        Vector3 v = rb.linearVelocity;
        if (float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) ||
            // Let intentional force-field knockback use its momentum-carry window.
            (v.sqrMagnitude > cap * cap + 5000f && Time.time >= preservedMomentumUntil))
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        JumpPressedThisFrame = false;
    }

    private bool TryExecuteRequestedSlideJump()
    {
        if (!jumpRequested)
            return false;

        if (slideAbility == null || !slideAbility.IsActive)
        {
            SlideAbility[] slideAbilities = GetComponentsInChildren<SlideAbility>(true);
            for (int index = 0; index < slideAbilities.Length; index++)
            {
                if (slideAbilities[index] != null && slideAbilities[index].IsActive)
                {
                    slideAbility = slideAbilities[index];
                    break;
                }
            }
        }

        return slideAbility != null && slideAbility.IsActive && slideAbility.TryManualSlideJump();
    }

    void UpdateGrounded()
    {
        if (myCol == null)
        {
            isGrounded = Physics.Raycast(transform.position, Vector3.down,
                ScaleDistance(1.2f), groundMask, QueryTriggerInteraction.Ignore);
            return;
        }

        Bounds b = myCol.bounds;

        float radius = Mathf.Min(b.extents.x, b.extents.z) * 0.45f;
        radius = Mathf.Max(radius, 0.05f);

        Vector3 start = new Vector3(b.center.x, b.min.y + radius + 0.02f, b.center.z);

        isGrounded = Physics.SphereCast(
            start,
            radius,
            Vector3.down,
            out _,
            ScaleDistance(groundCheckDistance),
            groundMask,
            QueryTriggerInteraction.Ignore
        );

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        // The collision bounds can be interpolated between the moving car's
        // fixed poses. Confirm a resting passenger against that same physics frame.
        if (!isGrounded && restingOnCoach >= 0 && rb && rb.linearVelocity.y <= .1f)
        {
            var bus = ColiseumHoverBus.Active;
            if (bus && bus.gameObject.scene == gameObject.scene)
                isGrounded = ColiseumHoverBus.Supports(bus.PhysicsLocalPoint(restingOnCoach, TransitPhysicsFeet));
        }
#endif
        if (isGrounded)
            exitingSlope = false;
    }

    private float GroundStickAcceleration(float magnitude, float forwardSpeed)
    {
        // Remap the usable range after the movement deadzone. Blend linear and
        // quadratic response to leave room for walking before the final push.
        float travel = Mathf.InverseLerp(deadzone, 1f, magnitude);
        float target = GroundSpeedCap * travel * Mathf.Lerp(.65f, 1f, travel);
        // Small pushes need enough force to overcome static friction. Brake only
        // along the stick, without clamping lateral impulses or vertical velocity.
        float drive = acceleration * Mathf.Lerp(.4f, 1f, travel);
        return Mathf.Clamp((target - forwardSpeed) / Time.fixedDeltaTime,
            -Mathf.Max(deceleration, groundedStopDeceleration), drive);
    }

    void PerformNormalMovement(float stickMagnitude)
    {
        Vector3 fwd = orientation ? orientation.forward : transform.forward;
        Vector3 right = orientation ? orientation.right : transform.right;

        Vector3 inputDir = (fwd * moveInput.y + right * moveInput.x);
        inputDir.y = 0f;

        float inputMag = Mathf.Clamp01(inputDir.magnitude);
        Vector3 inputDirNorm = (inputMag > 0.0001f) ? (inputDir / inputMag) : Vector3.zero;

        if (inputMag > 0.001f)
            LastFlatMoveDir = inputDirNorm;

        Vector3 vel = rb.linearVelocity;
        Vector3 flatVel = new Vector3(vel.x, 0f, vel.z);

        float inputAcceleration = isGrounded ? acceleration : airborneAcceleration;
        float movementMultiplier = 1f;
        if (boundaryState != null && (boundaryState.State == BoundaryKnockoutState.EventHorizon ||
                                      boundaryState.State == BoundaryKnockoutState.OutOfBounds))
            movementMultiplier *= 0.48f;

        if (inputMag > 0.001f)
        {
            bool onSlope = OnSlope() && !exitingSlope;
            Vector3 direction = onSlope ? GetSlopeMoveDirection(inputDirNorm) : inputDirNorm;
            float drive = inputAcceleration * inputMag;
            // Full stick and keyboard keep the original acceleration, including
            // during input smoothing. Never brake a carried launch or a CPU path.
            if (isGrounded && stickMagnitude < .999f && !IsCpuControlled && !IsPracticeAutopilot &&
                Time.time >= preservedMomentumUntil)
            {
                drive = GroundStickAcceleration(stickMagnitude, Vector3.Dot(vel, direction));
            }

            rb.AddForce(direction * (drive * movementMultiplier), ForceMode.Acceleration);
            if (onSlope)
            {
                if (BoundarySkyline.Enabled)
                {
                    // An upward velocity is expected on the station and bus ramps. Keep
                    // traction without converting forward input into a downhill force.
                    if (isGrounded && Vector3.Dot(direction, Vector3.up * GravityY) < 0f)
                        rb.AddForce(-Vector3.ProjectOnPlane(Vector3.up * GravityY, slopeHit.normal), ForceMode.Acceleration);
                }
                else if (rb.linearVelocity.y > 0f)
                {
                    rb.AddForce(Vector3.down * 80f, ForceMode.Acceleration);
                }
            }
            rb.useGravity = true;
        }
        else if (Time.time >= preservedMomentumUntil)
        {
            float stopRate = isGrounded
                ? Mathf.Max(deceleration, groundedStopDeceleration)
                : airborneStopDeceleration;
            Vector3 stoppedFlatVelocity = Vector3.MoveTowards(
                flatVel,
                Vector3.zero,
                stopRate * Time.fixedDeltaTime);
            if (stoppedFlatVelocity.magnitude <= stopSpeedThreshold)
                stoppedFlatVelocity = Vector3.zero;

            rb.linearVelocity = new Vector3(stoppedFlatVelocity.x, vel.y, stoppedFlatVelocity.z);
            rb.useGravity = true;
        }
        else
        {
            rb.useGravity = true;
        }
    }

    void ClampHorizontalSpeed(float speedCap)
    {
        Vector3 vel = rb.linearVelocity;
        Vector3 flat = new Vector3(vel.x, 0f, vel.z);

        float m = flat.magnitude;
        if (m > speedCap)
        {
            Vector3 capped = flat * (speedCap / m);
            rb.linearVelocity = new Vector3(capped.x, vel.y, capped.z);
        }
    }

void HandleWallDetection()
{
    if (isGrounded)
    {
        wallStickCounter = 0f;
        if (MovementSuppressed && movementSuppressionAllowsEnvironmentalRelease)
            SetMovementSuppressed(false, -1f);
        return;
    }

    if (TryFindWall(out RaycastHit hit))
    {
        wallNormal = hit.normal;
        wallStickCounter = wallStickTime;
    }
    else
    {
        wallStickCounter = Mathf.Max(0f, wallStickCounter - Time.fixedDeltaTime);

        if (wallStickCounter <= 0f && MovementSuppressed && movementSuppressionAllowsEnvironmentalRelease)
            SetMovementSuppressed(false, -1f);
    }
}

    void HandleGravityAndWallPhysics()
    {
        if (IsWallRunning)
        {
            rb.AddForce(-wallNormal * wallAttachForce, ForceMode.Acceleration);

            Vector3 v = rb.linearVelocity;
            float rise = ColiseumMap.Selected ? Mathf.Max(0f,v.y) : 0f;
            rb.linearVelocity = new Vector3(v.x, rise, v.z);
            rb.useGravity = false;
            return;
        }

        rb.useGravity = true;
    }

void HandleJump()
{
    if (!jumpRequested) return;

    if (MovementSuppressed)
        SetMovementSuppressed(false, -1f);

    if (isGrounded)
    {
        Vector3 horizontalVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        rb.useGravity = true;
        rb.linearVelocity = new Vector3(horizontalVelocity.x, 0f, horizontalVelocity.z);
        rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
        rb.linearVelocity = new Vector3(horizontalVelocity.x, rb.linearVelocity.y, horizontalVelocity.z);
        GroundJumpCount++;
        PlayAcceptedJump();
    }
    else if (wallStickCounter > 0f)
    {
        Vector3 jumpDir = (wallNormal + Vector3.up).normalized;
        Vector3 horizontalVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        rb.useGravity = true;
        rb.linearVelocity = new Vector3(horizontalVelocity.x, 0f, horizontalVelocity.z);
        rb.AddForce(jumpDir * (wallJumpUp + wallJumpSide), ForceMode.Impulse);
        rb.linearVelocity = new Vector3(horizontalVelocity.x, rb.linearVelocity.y, horizontalVelocity.z);
        wallStickCounter = 0f;
        PlayAcceptedJump();
    }
    else if (!airBrakePressWasSuppressed && CanCityAirBrake)
    {
        ApplyCityAirBrake();
    }

    jumpRequested = false;
    exitingSlope = true;
}

    private void RequestJump()
    {
        if (BoundarySkyline.Enabled && isServer && (BoundaryMatchController.Instance?.PhaseBreakFrozen == true ||
            playerAbilities != null && playerAbilities.CityTeleportWinding))
            return;
        if (!jumpRequested) airBrakePressWasSuppressed = MovementSuppressed || IsStunned;
        jumpRequested = true;
        JumpPressedThisFrame = true;
        if (playerAbilities != null && playerAbilities.ReleasePermanentGrapple())
        {
            jumpRequested = false;
            heldJumpUsedOnCurrentGroundContact = true;
            return;
        }
        playerAbilities?.CancelGrappleForJump();

        if (TryExecuteRequestedSlideJump())
        {
            jumpRequested = false;
            heldJumpUsedOnCurrentGroundContact = true;
            slideJumpExecutedThisStep = true;
        }
    }

    public void ApplyBoundaryImpulse(Vector3 velocityChange)
    {
        if (!HasSimulationAuthority || rb == null)
            return;

        rb.AddForce(Vector3.ClampMagnitude(velocityChange, 18f), ForceMode.VelocityChange);
    }

    public void ApplyAbilityImpulse(Vector3 velocityChange)
    {
        if (!HasSimulationAuthority || rb == null)
            return;

        rb.AddForce(Vector3.ClampMagnitude(velocityChange, 60f), ForceMode.VelocityChange);
    }

    public void ApplyAbilityStun(float durationSeconds)
    {
        if (!HasSimulationAuthority || durationSeconds <= 0f)
            return;

        stunnedUntil = Mathf.Max(stunnedUntil, Time.time + durationSeconds);
        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
    }

    public void ApplySpiderSurfaceRecoil(Vector3 velocityChange)
    {
        if (!HasSimulationAuthority || rb == null)
            return;

        Vector3 impulse = Vector3.ClampMagnitude(velocityChange, SpiderAbility.MaximumSurfaceRecoil);
        Vector3 nextVelocity = rb.linearVelocity + impulse;
        Vector3 flatVelocity = new Vector3(nextVelocity.x, 0f, nextVelocity.z);
        float speedCap = (ExternalSpeedCap > 0f ? ExternalSpeedCap : maxSpeed) * ExternalSpeedMultiplier;
        if (IsWallRunning)
            speedCap *= wallRunSpeedMultiplier;

        // Preserve Spider's additive surface recoil through the normal
        // movement cap, then blend it back down over the carry window.
        if (Time.time >= preservedMomentumUntil)
            preservedMomentumSpeedCap = -1f;
        if (flatVelocity.magnitude > speedCap)
        {
            if (flatVelocity.magnitude > preservedMomentumSpeedCap)
                preservedMomentumStartedAt = Time.time;
            preservedMomentumSpeedCap = Mathf.Max(preservedMomentumSpeedCap, flatVelocity.magnitude);
            preservedMomentumUntil = Mathf.Max(preservedMomentumUntil,
                Time.time + SpiderRecoilMomentumCarrySeconds);
        }
        else if (flatVelocity.sqrMagnitude > 0.0001f)
        {
            preservedMomentumSpeedCap = Mathf.Max(preservedMomentumSpeedCap, flatVelocity.magnitude);
            preservedMomentumStartedAt = Time.time;
            preservedMomentumUntil = Mathf.Max(preservedMomentumUntil,
                Time.time + SpiderRecoilMomentumCarrySeconds);
        }

        rb.WakeUp();
        rb.linearVelocity = nextVelocity;
    }

    public void AllowSlideJumpVerticalSpeed(float launchSpeed)
    {
        slideJumpVerticalSpeedAllowance = Mathf.Max(0f, launchSpeed);
    }

    public void MarkExitingSlope()
    {
        exitingSlope = true;
    }

    public static float ResolveVerticalSpeedCap(float configuredCap, float slideJumpAllowance)
    {
        return Mathf.Max(configuredCap, slideJumpAllowance);
    }

    private void UpdateBoundaryFooting()
    {
        BoundaryMatchController match = BoundaryMatchController.Instance;
        Vector3 center = match != null ? match.ArenaCenter : transform.position;
        float radius = match != null ? match.RingRadius : float.MaxValue;
        Vector3 flatOffset = transform.position - center;
        flatOffset.y = 0f;
        IsStableGrounded = isGrounded && flatOffset.magnitude <= radius + 0.5f;
    }

    private void ApplyBoundaryForces()
    {
        BoundaryMatchController match = BoundaryMatchController.Instance;
        if (match == null || match.Phase == BoundaryPhase.Waiting || rb == null)
            return;

        rb.useGravity = !IsWallRunning || (ColiseumMap.Selected && rb.linearVelocity.y > 0f);

        Vector3 radial = rb.position - match.ArenaCenter;
        radial.y = 0f;
        float horizontalDistance = radial.magnitude;
        if (horizontalDistance > Mathf.Max(1f, match.RingRadius))
        {
            Vector3 inward = radial.sqrMagnitude > 0.01f ? -radial.normalized : Vector3.zero;
            float outsideDistance = horizontalDistance - match.RingRadius;
            float inwardAcceleration = Mathf.Min(19f, 5.5f + outsideDistance * 1.05f);
            rb.AddForce(inward * inwardAcceleration, ForceMode.Acceleration);
        }

        if (radial.sqrMagnitude > 0.1f && match.Phase == BoundaryPhase.InnerRing)
        {
            Vector3 tangent = Vector3.Cross(Vector3.up, radial.normalized) * match.CurrentDirection;
            float currentStrength = match.Phase == BoundaryPhase.InnerRing ? 4.2f : 3.4f;
            rb.AddForce(tangent * currentStrength, ForceMode.Acceleration);
        }

        if (!BoundarySkyline.Enabled && match.FracturePulse > 0f)
        {
            float angle = Mathf.Atan2(radial.z, radial.x);
            float stripe = Mathf.Abs(Mathf.Sin(angle * 4f + match.DisasterSeed * 0.001f));
            if (stripe < 0.24f)
            {
                float fracturePower = BoundaryMath.DisasterPower(BoundaryDisaster.FractureLines);
                Vector3 fracturePush = Vector3.up * (10f * fracturePower * match.FracturePulse) +
                                       radial.normalized * (3f * fracturePower * match.FracturePulse);
                rb.AddForce(fracturePush, ForceMode.Acceleration);
            }
        }

        BoundaryHazard.ApplyLocalFields(this);

        Vector3 velocity = rb.linearVelocity;
        float verticalSpeedCap = ResolveVerticalSpeedCap(
            maximumBoundaryVerticalSpeed, slideJumpVerticalSpeedAllowance);
        if (velocity.y > verticalSpeedCap)
            rb.linearVelocity = new Vector3(velocity.x, verticalSpeedCap, velocity.z);
    }

    internal void ResetArrivalPose()
    {
        wallStickCounter = 0f;
        wallNormal = Vector3.zero;
        uprightUntil = Time.time + .35f;
        if (!rb.isKinematic) rb.angularVelocity = Vector3.zero;
        rb.rotation = transform.rotation = Quaternion.Euler(0f, FacingYaw, 0f);
    }

    // Capture a neutral pose without changing the live fighter. A remote snapshot
    // can still contain wall roll and the additive hit reaction on Visual/Tilt.
    internal static void UprightPartPose(Transform fighter, Transform tilt, Transform part,
        out Vector3 position, out Quaternion rotation)
    {
        position = part.position;
        rotation = part.rotation;
        if (tilt && part.IsChildOf(tilt))
        {
            Quaternion undoFlinch = tilt.parent.rotation * Quaternion.Inverse(tilt.rotation);
            position = tilt.position + undoFlinch * (position - tilt.position);
            rotation = undoFlinch * rotation;
        }
        Quaternion level = Quaternion.Euler(0, fighter.eulerAngles.y, 0) * Quaternion.Inverse(fighter.rotation);
        position = fighter.position + level * (position - fighter.position);
        rotation = level * rotation;
    }

    void ApplyMasterRotation()
    {
        float zTilt = 0f;
        float xTilt = moveInput.y * backTiltAngle;

        zTilt = CurrentWallRunTilt;

        Vector3 currentEuler = rb.rotation.eulerAngles;
        float tiltBlend = 1f - Mathf.Exp(-uprightStrength * Time.fixedDeltaTime);
        float smoothedX = Mathf.LerpAngle(currentEuler.x, xTilt, tiltBlend);
        float smoothedZ = Mathf.LerpAngle(currentEuler.z, zTilt, tiltBlend);

        rb.MoveRotation(Quaternion.Euler(smoothedX, FacingYaw, smoothedZ));
    }

    bool TryFindWall(out RaycastHit bestHit)
    {
        Vector3[] dirs = { transform.forward, -transform.forward, transform.right, -transform.right };
        bestHit = default;

        float bestDist = float.PositiveInfinity;
        bool found = false;

        for (int i = 0; i < dirs.Length; i++)
        {
            if (Physics.SphereCast(transform.position, ScaleDistance(wallSphereRadius), dirs[i],
                    out RaycastHit hit, ScaleDistance(wallCheckDistance), groundMask & ~looseDebrisMask,
                    QueryTriggerInteraction.Ignore))
            {
                if (!IsWallJumpSurface(hit.collider, hit.normal, transform))
                    continue;

                if (hit.distance < bestDist)
                {
                    bestDist = hit.distance;
                    bestHit = hit;
                    found = true;
                }
            }
        }

        return found;
    }

    public bool TryFindSlideWall(Vector3 travelDirection, out RaycastHit bestHit)
    {
        bestHit = default;
        float bestDistance = float.PositiveInfinity;
        bool found = false;

        Vector3 flatTravel = Vector3.ProjectOnPlane(travelDirection, Vector3.up);
        if (flatTravel.sqrMagnitude < 0.0001f)
            flatTravel = transform.forward;
        flatTravel.Normalize();

        ConsiderSlideWall(flatTravel, ref bestHit, ref bestDistance, ref found);
        ConsiderSlideWall(-flatTravel, ref bestHit, ref bestDistance, ref found);
        ConsiderSlideWall(transform.right, ref bestHit, ref bestDistance, ref found);
        ConsiderSlideWall(-transform.right, ref bestHit, ref bestDistance, ref found);
        return found;
    }

    private void ConsiderSlideWall(Vector3 direction, ref RaycastHit bestHit, ref float bestDistance, ref bool found)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
            return;

        Vector3 castOrigin = myCol != null ? myCol.bounds.center : transform.position;
        if (!Physics.SphereCast(castOrigin, ScaleDistance(wallSphereRadius), direction.normalized,
                out RaycastHit hit, ScaleDistance(wallCheckDistance), groundMask & ~looseDebrisMask,
                QueryTriggerInteraction.Ignore) ||
            !IsSlideWallSurface(hit.collider, hit.normal, transform) || hit.distance >= bestDistance)
            return;

        bestHit = hit;
        bestDistance = hit.distance;
        found = true;
    }

    public static bool IsSlideWallSurface(Collider candidate, Vector3 surfaceNormal, Transform playerRoot)
    {
        if (candidate == null || candidate.isTrigger || playerRoot == null ||
            candidate.transform.root == playerRoot.root || Mathf.Abs(surfaceNormal.y) >= 0.85f)
            return false;

        if (candidate.GetComponentInParent<PlayerMovement>() != null ||
            candidate.GetComponentInParent<NetworkProjectilePhysics>() != null ||
            candidate.GetComponentInParent<BoundaryHazard>() != null)
            return false;

        Rigidbody body = candidate.attachedRigidbody;
        if (body != null && !body.isKinematic)
            return false;

        if (candidate.CompareTag("Wall"))
            return true;

        Transform current = candidate.transform;
        while (current != null)
        {
            if (current.name == "Breakaway Platforms" || current.name == "Tier Transition Ramps")
                return true;
            current = current.parent;
        }

        return false;
    }

    public static bool IsWallJumpSurface(Collider candidate, Vector3 surfaceNormal, Transform playerRoot)
    {
        if (candidate == null || candidate.isTrigger || Mathf.Abs(surfaceNormal.y) > 0.25f)
            return false;
        if (playerRoot != null && candidate.transform.root == playerRoot.root)
            return false;

        if (candidate.CompareTag("Wall"))
            return true;

        Transform current = candidate.transform;
        while (current != null)
        {
            if (current.name == "Breakaway Platforms" || current.name == "Tier Transition Ramps")
                return true;
            current = current.parent;
        }

        return false;
    }

    private bool OnSlope()
    {
        float rayLen = 1.2f;
        if (myCol != null)
            rayLen = myCol.bounds.extents.y + 0.6f;

        if (Physics.Raycast(transform.position, Vector3.down, out slopeHit, rayLen, groundMask, QueryTriggerInteraction.Ignore))
        {
            float angle = Vector3.Angle(Vector3.up, slopeHit.normal);
            return angle < maxSlopeAngle && angle != 0f;
        }
        return false;
    }

    private Vector3 GetSlopeMoveDirection(Vector3 directionNormalized)
    {
        Vector3 p = Vector3.ProjectOnPlane(directionNormalized, slopeHit.normal);
        if (p.sqrMagnitude < 0.0001f) return Vector3.zero;
        return p.normalized;
    }
    private void OnCollisionEnter(Collision collision)
{
    if (!HasSimulationAuthority) return;

    if (slideAbility != null && slideAbility.HandleObstacleCollision(collision))
        return;

    foreach (ContactPoint contact in collision.contacts)
    {
        float angle = Vector3.Angle(contact.normal, Vector3.down);
        if (angle < 45f || (angle > 60f && angle < 120f))
        {
            if (MovementSuppressed && movementSuppressionAllowsEnvironmentalRelease)
            {
                bool isSliding = slideAbility != null && slideAbility.IsActive;
                if (!isSliding)
                {
                    SetMovementSuppressed(false, -1f);
                }
            }
        }
    }
}
}
