using PurrNet;
using PurrNet.Transports;
using UnityEngine;

public partial class PlayerMovement
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    : IServerSimulatedTransform
#endif
{
    public const float CityInputInterval = 0.05f;
    public const float CityInputTimeout = 0.42f;
    public const float CityAirBrakeFallSpeed = 8f;
    public const float CityAirBrakeRiseSpeed = 12f;
    private int airBrakeSpentStock;
    public bool CityAirBrakeReady => BoundarySkyline.Enabled && boundaryState != null &&
        boundaryState.SoulBars > 0 && (UseCityReplica
            ? !CityReplicatedBrakeSpent : boundaryState.SoulBars != airBrakeSpentStock);
    public bool CanCityAirBrake => isServer && rb != null && !rb.isKinematic && CityAirBrakePrompt;

    public bool CityAirBrakePrompt
    {
        get
        {
            if (!isSpawned || !CityAirBrakeReady || IsPracticeDummy || IsGrounded || IsWallRunning ||
                IsStunned || MovementSuppressed || rb == null || !IsCommittedCityFall(WorldVelocity.y) ||
                playerAbilities != null && playerAbilities.CityTeleportWinding)
                return false;
            var match = BoundaryMatchController.Instance;
            return match != null && match.Phase != BoundaryPhase.Waiting && !match.PhaseBreakFrozen &&
                GameManager.I?.State != GameManager.GameState.GameOver &&
                boundaryState.State == BoundaryKnockoutState.Airborne && rb.position.y > BoundarySkyline.HorizonY &&
                boundaryState.IsInsideCityBounds(match);
        }
    }

    public static bool IsCommittedCityFall(float verticalSpeed) =>
        verticalSpeed <= -CityAirBrakeFallSpeed && !float.IsInfinity(verticalSpeed);

    public static Vector3 CityAirBrakeVelocity(Vector3 incoming) =>
        new Vector3(incoming.x, CityAirBrakeRiseSpeed, incoming.z);

    private void ApplyCityAirBrake()
    {
        airBrakeSpentStock = boundaryState.SoulBars;
        rb.useGravity = true;
        rb.linearVelocity = CityAirBrakeVelocity(rb.linearVelocity);
        PlayAcceptedJump();
#if UNITY_EDITOR
        if (BoundaryDuelProbe.Running) BoundaryDuelProbe.RecordAirBrake(this);
#endif
    }

    private bool UseCityReplica => BoundarySkyline.Enabled && isSpawned && !isServer;
    private float FacingYaw => hasViewYaw ? viewYaw : (orientation ? orientation : transform).eulerAngles.y;
    public Vector3 CityFacing => Quaternion.Euler(0f, FacingYaw, 0f) * Vector3.forward;

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    private readonly SyncVar<byte> cityGroundFlags = new(0, ownerAuth: false);
    private readonly SyncVar<Vector3> cityVelocity = new(Vector3.zero, 0.10f, ownerAuth: false);
    private Vector2 sentStick, receivedStick;
    private float sentYaw, nextSend, lastSend, lastReceive, repeatUntil, nextMotionSample;
    private bool sentHeld, receivedHeld, receivedJump, hasSent, hasReceived;
    private ushort sendSequence, receiveSequence, jumpSequence, sentJumpSequence, receivedJumpSequence;

    // The server binds this RPC to the owning connection. No pose, boost,
    // elapsed time, speed, grounded flag, or collision result comes from it.
    [ServerRpc(Channel.UnreliableSequenced, requireOwnership: true)]
    private void ReceiveCityInput(Vector2 stick, float yaw, bool held, ushort sequence, ushort jumpId)
    {
        float now = Time.unscaledTime;
        if (!isServer || BoundaryMatchController.GameplayPaused || !BoundarySkyline.Enabled || IsCpuControlled || (boundaryState && boundaryState.Respawning) || !IsValidCityInput(stick, yaw) ||
            (hasReceived && (now - lastReceive < CityInputInterval * 0.45f ||
             !IsNewCitySequence(sequence, receiveSequence)))) return;

        bool freshJump = IsNewCitySequence(jumpId, receivedJumpSequence);
        if (freshJump || held || stick.sqrMagnitude > .001f)
            BoundaryMatchController.Instance?.NoteDuelInput(boundaryState);
        if (freshJump) receivedJumpSequence = jumpId;
        receivedJump |= freshJump && (BoundaryMatchController.Instance == null ||
            !BoundaryMatchController.Instance.PhaseBreakFrozen);
        hasReceived = true;
        receivedHeld = held;
        receivedStick = Vector2.ClampMagnitude(stick, 1f);
        receiveSequence = sequence;
        lastReceive = now;
        SetViewYaw(yaw);
        if (orientation != null && orientation != transform)
            orientation.rotation = Quaternion.Euler(0, viewYaw, 0);
    }

    // The jumping edge is cumulative, so a lost packet doesn't double-trigger
    // or discard a tap. Briefly repeat even a release-to-idle transition.
    public void SubmitCityInput(Vector2 stick, float yaw, bool jumpPressed, bool jumpHeld)
    {
        if (!isSpawned || !isOwner || isServer || BoundaryMatchController.GameplayPaused || !BoundarySkyline.Enabled || !IsValidCityInput(stick, yaw)) return;
        if (jumpPressed) jumpSequence++;
        float now = Time.unscaledTime;
        stick = Vector2.ClampMagnitude(stick, 1f);
        bool edge = jumpSequence != sentJumpSequence || jumpHeld != sentHeld ||
            (stick.sqrMagnitude < .0001f) != (sentStick.sqrMagnitude < .0001f) ||
            (stick - sentStick).sqrMagnitude > .64f || Mathf.Abs(Mathf.DeltaAngle(yaw, sentYaw)) > 12f;
        // Reserve half an interval for a tap, start or stop. Ordinary stick and
        // camera motion remain limited to 20 Hz. Never exceed the server gate.
        if (now < nextSend && (!edge || now - lastSend < CityInputInterval * .5f)) return;
        bool changed = !hasSent || (stick - sentStick).sqrMagnitude > 0.0001f ||
            Mathf.Abs(Mathf.DeltaAngle(yaw, sentYaw)) > 0.4f || jumpHeld != sentHeld || jumpSequence != sentJumpSequence;
        if (changed) repeatUntil = now + CityInputTimeout;
        if (!changed && (now - lastSend < 0.14f ||
            (stick.sqrMagnitude < 0.0001f && !jumpHeld && now > repeatUntil))) return;
        // An idle poll must leave the next send window available for a stick or jump edge.
        nextSend = now + CityInputInterval;
        sentStick = stick;
        sentYaw = yaw;
        sentHeld = jumpHeld;
        sentJumpSequence = jumpSequence;
        hasSent = true;
        lastSend = now;
        ReceiveCityInput(stick, yaw, jumpHeld, ++sendSequence, jumpSequence);
    }

    protected override void OnOwnerChanged(PlayerID? oldOwner, PlayerID? newOwner, bool asServer)
    {
        ResetOwnerPrediction();
        hasReceived = hasSent = receivedJump = receivedHeld = false;
        sendSequence = receiveSequence = jumpSequence = receivedJumpSequence = sentJumpSequence = 0;
        receivedStick = Vector2.zero;
    }

    protected override void OnDespawned()
    {
        ResetOwnerPrediction();
        hasReceived = hasSent = receivedJump = receivedHeld = false;
        receivedStick = Vector2.zero;
    }

    [TargetRpc]
    private void PlayCityJump(PlayerID target)
    {
        if (isOwner && !isServer && Time.unscaledTime - predictedJumpTime > .75f)
            SfxManager.PlayLocalJump(transform.position);
        // Acknowledgement can arrive before the interpolated body starts rising.
        // Let the actual height consume the preview rather than snapping down.
    }
#endif

    public static bool IsValidCityInput(Vector2 stick, float yaw) =>
        !float.IsNaN(stick.x) && !float.IsNaN(stick.y) && !float.IsNaN(yaw) &&
        !float.IsInfinity(stick.x) && !float.IsInfinity(stick.y) && !float.IsInfinity(yaw) &&
        Mathf.Abs(stick.x) <= 1.1f && Mathf.Abs(stick.y) <= 1.1f && Mathf.Abs(yaw) <= 360.1f;

    public static bool IsNewCitySequence(ushort incoming, ushort previous) =>
        unchecked((short)(incoming - previous)) > 0;

    internal void SendOwnerInput()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (Time.timeScale > 0f && input && !(boundaryState && boundaryState.Respawning))
            SubmitCityInput(input.Move, viewYaw, input.ConsumeJump(), input.IsJumpHeld);
#endif
    }

    internal void ReleaseOwnerInput()
    {
        if (!isOwner || IsCpuControlled) return;
        ResetOwnerPrediction();
        jumpRequested = false;
        smoothedMoveInput = moveInput = Vector2.zero;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (isServer || !BoundarySkyline.Enabled) return;
        nextSend = 0;
        jumpSequence = sentJumpSequence;
        SubmitCityInput(Vector2.zero, viewYaw, false, false);
        hasSent = false;
#endif
    }

    // Only the local eye follows this motor. PurrNet retains the authoritative
    // body, collider, replicated velocity and all gameplay queries.
    private Vector3 viewPosition, viewVelocity, lastBody;
    private float predictedJumpTime = float.NegativeInfinity;
    private float jumpOriginY, viewHorizon;
    private bool predictingTravel;

    private void ResetOwnerPrediction()
    {
        predictingTravel = false;
        predictedJumpTime = float.NegativeInfinity;
        viewHorizon = 0f;
    }

    private bool CanPredictTravel => UseCityReplica && isOwner && !IsCpuControlled && input && rb &&
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        OccupiedTransitLine < 0 &&
#endif
        !IsStunned && !MovementSuppressed && !IsPracticeAutopilot && !ColiseumRideActive &&
        !(boundaryState && boundaryState.Respawning) && !BoundaryMatchController.GameplayPaused &&
        !(BoundaryMatchController.Instance && BoundaryMatchController.Instance.PhaseBreakFrozen) &&
        !VictoryCinematic.BlocksMatchInput && Time.timeScale > 0f;

    internal void PreviewOwnerJump()
    {
        if (!CanPredictTravel || !IsGrounded || Time.unscaledTime - predictedJumpTime < .3f) return;
        predictedJumpTime = Time.unscaledTime;
        jumpOriginY = transform.position.y;
        SfxManager.PlayLocalJump(transform.position);
    }

    internal Vector3 OwnerViewOffset()
    {
        float dt = Time.unscaledDeltaTime;
        Vector3 body = transform.position;
        if (!CanPredictTravel || dt > .1f || dt <= 0f ||
            (predictingTravel && (body - lastBody).sqrMagnitude > 25f))
        {
            ResetOwnerPrediction();
            return Vector3.zero;
        }

        // Predict through one measured round trip plus half a stick interval.
        // Filter jitter and bound the displacement even when the link stalls.
        float rtt = networkManager.tickModule == null ? 0f : (float)networkManager.tickModule.rtt;
        float horizon = Mathf.Clamp(rtt + CityInputInterval * .5f, .045f, .14f);
        viewHorizon = viewHorizon == 0f ? horizon : Mathf.Lerp(viewHorizon, horizon, 3f * dt);
        Vector2 stick = Vector2.ClampMagnitude(input.Move, 1f);
        float travel = Mathf.InverseLerp(deadzone, 1f, stick.magnitude);
        Vector3 planar = Vector3.ProjectOnPlane(WorldVelocity, Vector3.up);
        // Never ease a knockback, ride or server Dash back towards walking speed.
        if (planar.sqrMagnitude > GroundSpeedCap * GroundSpeedCap * 1.69f)
        {
            predictingTravel = false;
            return Vector3.zero;
        }
        if (!predictingTravel)
        {
            viewPosition = body;
            viewVelocity = travel > 0f ? Vector3.ClampMagnitude(planar, GroundSpeedCap) : Vector3.zero;
            predictingTravel = travel > 0f;
        }
        lastBody = body;
        Vector3 direction = Quaternion.Euler(0f, FacingYaw, 0f) * new Vector3(stick.x, 0f, stick.y).normalized;
        float speed = GroundSpeedCap * travel * Mathf.Lerp(.65f, 1f, travel);
        float drive = IsGrounded ? acceleration * Mathf.Lerp(.4f, 1f, travel) : airborneAcceleration;
        float stop = IsGrounded ? Mathf.Max(deceleration, groundedStopDeceleration) : airborneStopDeceleration;
        viewVelocity = Vector3.MoveTowards(viewVelocity, direction * speed,
            dt * (travel > 0f ? drive : stop + viewVelocity.magnitude * rb.linearDamping));
        viewPosition += viewVelocity * dt;
        viewPosition.y = body.y;
        // Ease error out instead of following individual snapshot arrivals.
        // When steering ends the target converges back to the actual body.
        Vector3 target = body + viewVelocity * viewHorizon;
        viewPosition = Vector3.Lerp(viewPosition, target, 1f - Mathf.Exp(-14f * dt));
        viewPosition = body + Vector3.ClampMagnitude(viewPosition - body, 2.4f);
        Vector3 offset = viewPosition - body;
        if (travel <= 0f && viewVelocity.sqrMagnitude < .01f && offset.sqrMagnitude < .001f)
            predictingTravel = false;
        float age = Time.unscaledTime - predictedJumpTime;
        if (age < .32f)
        {
            float t = Mathf.Min(age + dt, viewHorizon);
            float lift = jumpForce / rb.mass * t + .5f * GravityY * t * t;
            offset.y = Mathf.Clamp(lift - (body.y - jumpOriginY), 0f, 1.35f) *
                (1f - Mathf.SmoothStep(0f, 1f, (age - .17f) / .15f));
        }
        return offset;
    }

    private void CollectCityInput()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (isServer && hasReceived && Time.unscaledTime - lastReceive >= CityInputTimeout)
        {
            receivedStick = Vector2.zero;
            receivedJump = receivedHeld = false;
        }
#endif
    }

    private void PlayAcceptedJump()
    {
        if (isOwner && !IsCpuControlled) SfxManager.PlayLocalJump(transform.position);
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        else if (isServer && BoundarySkyline.Enabled && owner.HasValue && !IsCpuControlled)
            PlayCityJump(owner.Value);
#endif
    }

    private void PublishCityMotion()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (!isServer || !isSpawned || !BoundarySkyline.Enabled || rb == null) return;
        if (BoundaryMatchController.Instance?.Phase == BoundaryPhase.Waiting) airBrakeSpentStock = 0;
        byte flags = (byte)((isGrounded ? 1 : 0) | (IsWallRunning ? 2 : 0) |
            (Time.time < stunnedUntil ? 4 : 0) | (!CityAirBrakeReady ? 8 : 0));
        if (cityGroundFlags.value != flags) cityGroundFlags.value = flags;
        if (Time.unscaledTime < nextMotionSample) return;
        nextMotionSample = Time.unscaledTime + 0.1f;
        Vector3 vel = rb.linearVelocity;
        Vector3 sample = new Vector3(Mathf.Round(vel.x*2), Mathf.Round(vel.y*2), Mathf.Round(vel.z*2)) * 0.5f;
        if (cityVelocity.value != sample) cityVelocity.value = sample;
#endif
    }

    public Vector3 WorldVelocity
    {
        get
        {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
            if (UseCityReplica) return cityVelocity.value;
#endif
            return rb != null ? rb.linearVelocity : Vector3.zero;
        }
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    private bool CityReplicatedBrakeSpent => (cityGroundFlags.value & 8) != 0;
    private bool CityGrounded => (cityGroundFlags.value & 1) != 0;
    private bool CityWallRunning => (cityGroundFlags.value & 2) != 0;
    private bool CityStunned => (cityGroundFlags.value & 4) != 0;
    private Vector2 CityRemoteStick => receivedStick;
    private bool CityRemoteJumpHeld => receivedHeld;
    private bool ConsumeCityJump() { bool pressed = receivedJump; receivedJump = false; return pressed; }
#else
    private bool CityReplicatedBrakeSpent => false;
    private bool CityGrounded => false;
    private bool CityWallRunning => false;
    private bool CityStunned => false;
    private Vector2 CityRemoteStick => Vector2.zero;
    private bool CityRemoteJumpHeld => false;
    private bool ConsumeCityJump() => false;
#endif
}
