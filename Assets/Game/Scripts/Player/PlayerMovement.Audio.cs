using UnityEngine;

public partial class PlayerMovement
{
    private Vector3 previousFoot, previousStride;
    private float stride, fallSpeed, nextSlide;
    private bool trackedFoot, wasOnFloor, wasRiding;
    private int previousCoach = -1;
    private Collider heardFloor;
    private Fx stepSound;
    private AudioSource rideSound;

    private void LateUpdate()
    {
        var listener = BoundaryHUD.Listener;
        bool local = listener && listener == boundaryState;
        if (!listener || !isSpawned || !rb || !myCol || !boundaryState || boundaryState.Respawning ||
            !SfxManager.Audible || !ColiseumMap.Selected || Time.timeScale == 0 ||
            (!local && (listener.transform.position - transform.position).sqrMagnitude > 24 * 24))
        {
            if (rideSound && rideSound.isPlaying) rideSound.Stop();
            trackedFoot = wasRiding = false;
            stride = fallSpeed = 0;
            return;
        }
        var foot = TransitPhysicsFeet;
        int coach = -1;
        Vector3 sample = foot;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        var bus = ColiseumHoverBus.Active;
        if (bus && OccupiedTransitLine >= 0 && OccupiedTransitLine < ColiseumHoverBus.CarCount)
        {
            coach = OccupiedTransitLine;
            sample = bus.PhysicsLocalPoint(coach, foot);
        }
#endif
        bool ride = ColiseumRideActive;
        if (ride != wasRiding)
        {
            SfxManager.At(ride ? (ColiseumRideKind == ColiseumDeviceKind.Rail ? Fx.Capture : Fx.Launch)
                : Fx.Release, foot, .48f);
            wasRiding = ride;
        }
        if (ride || rideSound)
            SfxManager.Sustain(ref rideSound, transform, ColiseumRideKind == ColiseumDeviceKind.Rail ?
                Fx.GlideLoop : Fx.RushLoop, ride ? .16f : 0, 24);
        Vector3 delta = sample - previousFoot;
        previousFoot = sample;
        bool reset = !trackedFoot || previousCoach != coach || delta.sqrMagnitude > 25;
        trackedFoot = true;
        previousCoach = coach;
        bool grounded = IsGrounded && !ride && !MovementSuppressed;
        float volume = local ? .32f : listener.IsAlly(boundaryState) ? .17f : .32f;
        if (reset || !grounded)
        {
            stride = 0;
            fallSpeed = reset || ride ? 0 : Mathf.Max(fallSpeed, -WorldVelocity.y);
            wasOnFloor = grounded;
            previousStride = Vector3.zero;
            return;
        }
        delta.y = 0;
        var velocity = delta / Mathf.Max(.001f, Time.deltaTime);
        if (!wasOnFloor && fallSpeed > 3f)
        {
            SfxManager.At(Fx.Land, foot, volume * Mathf.Lerp(.65f, 1.8f, Mathf.InverseLerp(3,24,fallSpeed)), 23,
                Mathf.Lerp(1.13f,.84f,Mathf.InverseLerp(3,24,fallSpeed)));
            if (playerAbilities && fallSpeed > 11f)
            {
                string skin = playerAbilities.EquippedSkinId;
                if (skin == "burponaut" || skin == "turtle")
                    SfxManager.At(skin == "turtle" ? Fx.Shell : Fx.Valve, foot, volume * .48f, 15);
            }
            stride = 0;
        }
        else if (previousStride.sqrMagnitude > 56 && Time.time > nextSlide &&
                 (velocity.sqrMagnitude < 3 || Vector3.Dot(velocity, previousStride) < -12))
        {
            SfxManager.At(Fx.Skid, foot, volume * .8f, 16);
            nextSlide = Time.time + .42f;
        }
        wasOnFloor = true;
        fallSpeed = 0;
        previousStride = velocity;
        if (velocity.sqrMagnitude < .35f || (stride += delta.magnitude) < 2.35f) return;
        stride = 0;
        if (Physics.Raycast(foot + Vector3.up * .32f, Vector3.down, out var hit, .85f, groundMask, QueryTriggerInteraction.Ignore)
            && hit.collider != heardFloor)
        {
            heardFloor = hit.collider;
            stepSound = SurfaceSound(heardFloor.name);
        }
        SfxManager.At(coach >= 0 ? Fx.Metal : heardFloor ? stepSound : Fx.Stone, foot, volume, 21,
            .94f + .12f * Mathf.Repeat(Time.time * 7.41f, 1f));
    }

    internal static Fx SurfaceSound(string name)
    {
        bool Has(string s) => name.IndexOf(s, System.StringComparison.OrdinalIgnoreCase) >= 0;
        if (Has("glass") || Has("window")) return Fx.Glass;
        if (Has("hull") || Has("flagship") || Has("plating")) return Fx.Hull;
        if (Has("bridge") || Has("rail") || Has("metal") || Has("lift") || Has("coach") || Has("deck")) return Fx.Metal;
        return Fx.Stone;
    }
}
