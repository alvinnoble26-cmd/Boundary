using PurrNet;
using UnityEngine;

public partial class PlayerMovement
{
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    private readonly SyncVar<int> occupiedTransitLine=new(-1,ownerAuth:false);
    internal int OccupiedTransitLine => occupiedTransitLine.value;
    private int jumpingFromCoach = -1;
    private int restingOnCoach = -1;
    private Vector3 coachRestPoint;
    private bool steeredOnCoach;
    private int boardingBrakeCar = -1;
    private double boardingBrakeDeadline;
#endif

    internal Vector3 ReleaseCoachForDash()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        var bus = ColiseumHoverBus.Active;
        if (bus != null && occupiedTransitLine.value >= 0 && isServer &&
            bus.SupportAndStep(TransitPhysicsFeet, out var step) == occupiedTransitLine.value)
        {
            restingOnCoach = jumpingFromCoach = boardingBrakeCar = -1;
            occupiedTransitLine.value = -1;
            return step / Time.fixedDeltaTime;
        }
#endif
        return Vector3.zero;
    }

    // Collider.bounds and Transform can describe render interpolation when read
    // between physics steps. Derive the actual gameplay capsule from the body's
    // authoritative pose, including rotation and non-uniform character scaling.
    public Vector3 TransitPhysicsFeet
    {
        get
        {
            if (myCol is CapsuleCollider capsule && capsule.transform == rb.transform)
            {
                Vector3 scale = transform.lossyScale;
                Vector3 center = rb.position + rb.rotation * Vector3.Scale(scale, capsule.center);
                int axis = capsule.direction;
                float transverse = Mathf.Max(Mathf.Abs(scale[(axis + 1) % 3]), Mathf.Abs(scale[(axis + 2) % 3]));
                float radius = capsule.radius * transverse;
                float spine = Mathf.Max(0f, 0.5f * capsule.height * Mathf.Abs(scale[axis]) - radius);
                Vector3 along = axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
                return center - Vector3.up * (radius + spine * Mathf.Abs((rb.rotation * along).y));
            }
            Bounds bounds = myCol.bounds;
            Vector3 centerOffset = Quaternion.Inverse(transform.rotation) * (bounds.center - transform.position);
            return rb.position + rb.rotation * centerOffset - Vector3.up * bounds.extents.y;
        }
    }

    private void UpdateTransitPassenger()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (!isSpawned || myCol==null || rb==null) return;
        var bus = ColiseumHoverBus.Active;
        if (bus != null && bus.isActiveAndEnabled && bus.gameObject.scene == gameObject.scene)
        {
            if (!isServer || !HasSimulationAuthority || rb.isKinematic) return;
            if (transitDash != null && transitDash.IsActive) return;
            bus.PreparePhysicsStep();
            Vector3 feet = TransitPhysicsFeet;
            Vector3 step = Vector3.zero;
            Vector3 velocity = rb.linearVelocity;
            bool rising = velocity.y > 1.5f;
            bool steering = moveInput.sqrMagnitude > 0.0025f;
            bool releasedStick = steeredOnCoach && !steering;
            steeredOnCoach = steering;
            // A rider at rest must stay at the same point in the coach. A slope
            // change otherwise lets intermittent contacts accumulate sideways drift.
            // Actual input, a jump, or a combat impulse releases the passenger immediately.
            bool canBrake = !steering && !rising && !jumpRequested && !IsStunned && !MovementSuppressed &&
                Time.time >= preservedMomentumUntil;
            if (!canBrake || Time.fixedTimeAsDouble >= boardingBrakeDeadline) boardingBrakeCar = -1;
            if (releasedStick && canBrake)
            {
                boardingBrakeCar = bus.DeckBelowBoardingFeet(feet);
                boardingBrakeDeadline = Time.fixedTimeAsDouble + 0.18;
            }
            bool resting = canBrake && (releasedStick || velocity.x * velocity.x + velocity.z * velocity.z < 9f);
            if (!resting) restingOnCoach = -1;
            int car;
            if (restingOnCoach >= 0 &&
                bus.TryRestingStep(restingOnCoach, feet, false, ref coachRestPoint, out step))
                car = restingOnCoach;
            else
            {
                restingOnCoach = -1;
                car = rising && !isGrounded ? -1 : bus.SupportAndStep(feet, out step);
                if (car >= 0 && (resting || (car == boardingBrakeCar && bus.HasBoardingDeckContact(car, feet, groundMask))) &&
                    bus.TryRestingStep(car, feet, true, ref coachRestPoint, out var anchoredStep))
                {
                    restingOnCoach = car;
                    boardingBrakeCar = -1;
                    step = anchoredStep;
                }
            }
            // Transport already includes the vertical route displacement. Gravity
            // should settle feet each tick, never accumulate free-fall speed into
            // a capsule held on a descending coach.
            if (restingOnCoach >= 0) rb.linearVelocity = Vector3.zero;
            else if (car == ColiseumHoverBus.ExpressCar && step.y < 0 && velocity.y < 0)
                rb.linearVelocity = new Vector3(velocity.x, 0, velocity.z);
            if (rising && occupiedTransitLine.value >= 0) jumpingFromCoach = occupiedTransitLine.value;
            if (car >= 0 || IsStunned || MovementSuppressed || (!rising && isGrounded))
                jumpingFromCoach = -1;
            if (jumpingFromCoach >= 0 && !bus.TryCabinAirStep(jumpingFromCoach, feet, out step))
                jumpingFromCoach = -1;
            if (occupiedTransitLine.value != car) occupiedTransitLine.value = car;
            if (step.sqrMagnitude > 0f) rb.position += step;
            return;
        }
        boardingBrakeCar = jumpingFromCoach = restingOnCoach = -1;
        steeredOnCoach = false;
        AlienTransit transit=AlienTransit.Active;
        if (transit==null || transit.gameObject.scene!=gameObject.scene)
        {
            if (isServer && occupiedTransitLine.value!=-1) occupiedTransitLine.value=-1;
            return;
        }
        Bounds bounds=myCol.bounds;
        Vector3 foot=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
        if (isServer)
        {
            int support=transit.FindSupportingCar(foot);
            if (support!=occupiedTransitLine.value) occupiedTransitLine.value=support;
        }
        // The server carries both players. Replicas receive the final player pose
        // through NetworkTransform, avoiding a second ride offset on the owner.
        if (!isServer || !HasSimulationAuthority || rb.isKinematic || rb.linearVelocity.y>1.5f) return;
        Vector3 delta=transit.PassengerStep(occupiedTransitLine.value,foot);
        if (delta.sqrMagnitude>0) rb.position+=delta;
#endif
    }
}
