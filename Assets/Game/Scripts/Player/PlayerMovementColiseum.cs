using UnityEngine;

public partial class PlayerMovement
{
    // Route ownership is entirely server-local. The existing city transform stream
    // sends the resulting pose to both owner and observers.
    private ColiseumMobility rideArena;
    private Vector3 rideEntryOffset;
    private Vector3 expectedFoot;
    private float rideElapsed;
    private float rideDuration;

    private float nextDeckCheck;
    private Vector3 lastDeckCheckPosition;

    // A capsule squeezed into the two triangles of a deck can stop receiving both
    // floor and ceiling hits. Only lift an immobile fighter with a penetrated sole.
    private void RecoverEmbeddedFeet()
    {
        if (Time.fixedTime < nextDeckCheck || !myCol || rb.isKinematic || MovementSuppressed) return;
        nextDeckCheck=Time.fixedTime+.55f;
        var position=rb.position;
        float drift=(position-lastDeckCheckPosition).sqrMagnitude;
        lastDeckCheckPosition=position;
        if (drift>.025f || rb.linearVelocity.sqrMagnitude>.25f) return;
        var physics=gameObject.scene.GetPhysicsScene();
        var feet=TransitPhysicsFeet;
        if (physics.Raycast(position,Vector3.down,out var support,position.y-feet.y+.14f,1<<3,
            QueryTriggerInteraction.Ignore) && Mathf.Abs(support.point.y-feet.y)<.15f) return;
        if (!physics.Raycast(position+Vector3.up*1.5f,Vector3.down,out var deck,position.y-feet.y+1.5f,
            1<<3,QueryTriggerInteraction.Ignore) || deck.normal.y<.8f) return;
        float lift=deck.point.y-feet.y+.045f;
        if (lift<.20f) return;
        var bounds=myCol.bounds;
        if (lift>bounds.size.y+.15f)
        {
            // A low ring deck can pin the sole inside a roof. Only cross the
            // thin deck when the gap is too short to contain this capsule.
            if (!support.collider || support.point.y-feet.y<=.15f || support.normal.y<.8f ||
                !physics.Raycast(position,Vector3.up,out var ceiling,1.5f,1<<3,QueryTriggerInteraction.Ignore) ||
                ceiling.normal.y>-.8f || ceiling.point.y-support.point.y>bounds.size.y+.02f ||
                deck.point.y-ceiling.point.y>.25f) return;
        }
        float radius=Mathf.Min(bounds.extents.x,bounds.extents.z)*.96f;
        var center=bounds.center+Vector3.up*lift;
        var half=Vector3.up*Mathf.Max(0,bounds.extents.y-radius-.012f);
        if (Physics.CheckCapsule(center-half,center+half,radius,1<<3,QueryTriggerInteraction.Ignore)) return;
        rb.position=position+Vector3.up*lift;
        rb.WakeUp();
    }

    private float nextLedgeProbe;

    private void AssistColiseumLedge()
    {
        if (!myCol || moveInput.sqrMagnitude < .12f || Time.fixedTime < nextLedgeProbe ||
            rb.linearVelocity.y < -5f) return;
        nextLedgeProbe = Time.fixedTime + .08f;
        Bounds bounds = myCol.bounds;
        Vector3 feet = TransitPhysicsFeet;
        float height = bounds.size.y * .8f;
        float radius = Mathf.Min(bounds.extents.x,bounds.extents.z);
        var scene = gameObject.scene.GetPhysicsScene();
        // Torso-height wall checks miss low sills. Check at shin height in the input direction.
        if (!scene.Raycast(feet+Vector3.up*.18f,LastFlatMoveDir,out var face,radius+.45f,1<<3,
            QueryTriggerInteraction.Ignore) || Mathf.Abs(face.normal.y) > .35f) return;
        Vector3 probe = face.point - face.normal*.35f;
        probe.y = feet.y + height;
        if (!scene.Raycast(probe,Vector3.down,out var lip,height,1<<3,QueryTriggerInteraction.Ignore) ||
            lip.normal.y < .8f) return;
        float lift = lip.point.y - feet.y;
        if (lift < .12f || scene.SphereCast(bounds.center,radius*.85f,Vector3.up,out _,
            bounds.extents.y-radius*.85f+lift+.12f,1<<3,QueryTriggerInteraction.Ignore)) return;
        Vector3 v = rb.linearVelocity;
        v.y = Mathf.Max(v.y,Mathf.Sqrt(2f*Mathf.Abs(GravityY)*(lift+.22f)));
        rb.linearVelocity = v;
    }

    internal Vector3 ColiseumDashAim(Vector3 aim)
    {
        Vector3 forward = Vector3.ProjectOnPlane(CityFacing, Vector3.up).normalized;
        // A joining client never runs the server's stick-smoothing physics step.
        Vector2 steering = isOwner && input && !IsPracticeAutopilot ? input.Move : moveInput;
        Vector3 stick = forward * steering.y + Vector3.Cross(Vector3.up, forward) * steering.x;
        return stick.sqrMagnitude > 0.01f ? stick.normalized : aim;
    }

    public bool ColiseumRideActive => rideArena != null;
    public ColiseumDeviceKind ColiseumRideKind { get; private set; }
    public int ColiseumRideIndex { get; private set; } = -1;
    public uint ColiseumRideSerial { get; private set; }

    private float tidalEnds;
    private float normalHeight;
    private CapsuleCollider tidalCapsule;
    private Transform tidalModel;
    private Vector3 normalModelScale;
    private DashAbility transitDash;

    internal void ApplyTidalDrag(float duration)
    {
        if (rb == null || !HasSimulationAuthority) return;
        if (tidalEnds <= 0f && myCol is CapsuleCollider capsule)
        {
            tidalCapsule = capsule;
            normalHeight = capsule.height;
            capsule.height = normalHeight * 1.12f;
        }
        rideArena = null;
        tidalEnds = Time.time + duration;
        rb.linearVelocity = Vector3.ClampMagnitude(rb.linearVelocity, 2f);
    }

    internal void ShowTidalStretch(float duration)
    {
        if (transitDash == null) transitDash = GetComponent<DashAbility>();
        transitDash?.InterruptBurst();
        if (tidalModel == null)
        {
            tidalModel = transform.Find("Visual");
            if (tidalModel == null)
            {
                var skin = GetComponentInChildren<SkinnedMeshRenderer>();
                if (skin == null) return;
                tidalModel = skin.transform;
            }
            if (tidalModel == transform) { tidalModel = null; return; }
            normalModelScale = tidalModel.localScale;
        }
        tidalModel.localScale = Vector3.Scale(normalModelScale,new Vector3(0.94f,1.12f,0.94f));
        CancelInvoke(nameof(RestoreTidalVisual));
        Invoke(nameof(RestoreTidalVisual), duration);
    }

    private void RestoreTidalVisual()
    {
        if (tidalModel != null) tidalModel.localScale = normalModelScale;
        tidalModel = null;
    }

    internal void ClearTidalDrag()
    {
        if (tidalCapsule != null) tidalCapsule.height = normalHeight;
        tidalCapsule = null;
        tidalEnds = 0;
        RestoreTidalVisual();
    }

    private bool StepTidalDrag()
    {
        if (tidalEnds <= 0) return false;
        if (Time.time >= tidalEnds) { ClearTidalDrag(); return false; }
        rb.linearVelocity = Vector3.ClampMagnitude(rb.linearVelocity, 2f);
        return true;
    }

    private bool StepColiseumMobility()
    {
        var arena = ColiseumMobility.Active;
        if (arena == null || arena.gameObject.scene != gameObject.scene || !isSpawned || !isServer ||
            rb == null || rb.isKinematic || myCol == null || !myCol.enabled || MovementSuppressed || IsStunned)
        {
            rideArena = null;
            return false;
        }

        if (transitDash == null) transitDash = GetComponent<DashAbility>();
        if (transitDash != null && transitDash.IsActive) { rideArena = null; return false; }
        Bounds bounds = myCol.bounds;
        Vector3 foot = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        if (ColiseumRideActive)
        {
            // A teleport, knockout, or blocked trajectory immediately relinquishes the
            // rigidbody. Never pull it through an intervening wall to recover the route.
            if (arena != rideArena || (expectedFoot - foot).sqrMagnitude > 1.35f * 1.35f)
            {
                rideArena = null;
                return false;
            }
            if (ColiseumRideKind == ColiseumDeviceKind.Rail && (jumpRequested || !ColiseumMobility.RailIntact(ColiseumRideIndex)))
            {
                rideArena = null;
                return false;
            }
            if (rideElapsed >= rideDuration)
            {
                // A neutral stick means wait on the arrival plate. This matters
                // when a pad lands at a currently unpowered boost rail. Holding a
                // direction keeps the arrival momentum for a running transfer.
                if (isGrounded && moveInput.sqrMagnitude < 0.001f && ColiseumRideKind != ColiseumDeviceKind.Rail)
                    rb.linearVelocity = Vector3.up * Mathf.Min(0f, rb.linearVelocity.y);
                rideArena = null;
            }
        }

        if (!ColiseumRideActive)
        {
            if (!isGrounded || jumpRequested || rb.linearVelocity.y > 2f) return false;
            Vector3 local = arena.transform.InverseTransformPoint(foot);
            if (!ColiseumMobility.TryCapture(local, out var kind, out int index)) return false;
            if (NetworkProjectilePhysics.SingularityAt(foot, gameObject.scene)) return false;
            rideArena = arena;
            rideElapsed = 0f;
            rideDuration = kind == ColiseumDeviceKind.Rail
                ? ColiseumMobility.RailDuration(maxSpeed * ExternalSpeedMultiplier)
                : ColiseumMobility.Duration(kind);
            rideEntryOffset = local - ColiseumMobility.Entry(kind, index);
            ColiseumRideIndex = index;
            ColiseumRideKind = kind;
            ColiseumRideSerial++;
            PlayAcceptedJump();
        }

        float dt = Time.fixedDeltaTime;
        rideElapsed = Mathf.Min(rideDuration, rideElapsed + dt);
        float progress = rideElapsed / rideDuration;
        Vector3 next = ColiseumMobility.Sample(ColiseumRideKind, ColiseumRideIndex, progress);
        next += rideEntryOffset * (1f - progress);
        expectedFoot = rideArena.transform.TransformPoint(next);
        // Track the calibrated field with velocity on the dynamic capsule. Real
        // contacts still resolve in PhysX, unlike assigning a pose or parenting.
        // The inverse damping keeps real prefab drag from shortening the jump.
        rb.useGravity = true;
        rb.linearVelocity = ColiseumMobility.FieldVelocity(foot, expectedFoot, rb.linearDamping, dt);
        jumpRequested = false;
        JumpPressedThisFrame = false;
        ApplyMasterRotation();
        return true;
    }
}
