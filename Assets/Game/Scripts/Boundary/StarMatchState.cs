using PurrNet;
using PurrNet.Packing;
using UnityEngine;

public struct StarMatchState : IPackedAuto
{
    public const float BallRadius = .68f;
    internal const float IgnitionEnd = .35f;
    internal const float SiphonStart = 1.15f;
    internal const float CoreAbsorbed = 2.05f;
    internal const float PointCameraEnd = 2.4f;
    internal const float AbsorptionEnd = 2.75f;
    internal const float WinningResultDelay = 3.4f;

    internal float IgnitionAge(double now) => energized ? Mathf.Max(0f, (float)(now - ignitionTime)) : 0f;
    internal bool WinningIgnition => cyanScore >= 2 || orangeScore >= 2;

    internal const float DysonRadius = 4.84f;
    public static Vector3 BallGravity => Vector3.down * 10f;
    public const float LowerPlayLimit = -18f;
    internal const float UpperPlayLimit = 75f;
    public const float ThrowSpeed = 32f;
    public const float PickupRadius = 9.375f;
    internal const float PickupCooldown = 1f;
    public const float ChargeSeconds = 1.15f;
    public const float BlasterSpeed = 25f;
    // Retain the existing entry points for older charge requests and playback.
    public static float ChargedSpeed(float duration) => BlasterSpeed;

    internal static Vector3 InheritedMotion(Vector3 motion) =>
        Vector3.ClampMagnitude(motion, 42f) * .2f;

    internal static Vector3 BlasterImpulse(Vector3 aim, float speed) => aim.normalized * speed;

    internal static bool TryBlasterAim(Vector3 delta, float speed, out Vector3 aim, out float flight, bool highArc = false) =>
        TryAim(delta, BallGravity, speed, out aim, out flight, highArc);

    public static Vector3 BowVelocity(Vector3 aim, float seconds, Vector3 carrierVelocity) =>
        BlasterImpulse(aim, BlasterSpeed) + InheritedMotion(carrierVelocity);

    public static bool TryAim(Vector3 delta, Vector3 gravity, out Vector3 aim, out float flight, bool highArc = false) =>
        TryAim(delta, gravity, ThrowSpeed, out aim, out flight, highArc);

    internal static bool TryAim(Vector3 delta, Vector3 gravity, float speed, out Vector3 aim, out float flight, bool highArc = false)
    {
        // Solve |delta / t - gravity * t / 2| = throw speed for both flight times.
        float projection = speed * speed + Vector3.Dot(delta,gravity);
        float discriminant = projection * projection - gravity.sqrMagnitude * delta.sqrMagnitude;
        aim = default;
        flight = 0;
        if (discriminant < 0 || projection <= 0 || delta.sqrMagnitude < .001f) return false;
        flight = Mathf.Sqrt(2 * delta.sqrMagnitude / (projection + Mathf.Sqrt(discriminant)));
        if (highArc && gravity.sqrMagnitude > .001f)
            flight = Mathf.Sqrt(2 * (projection + Mathf.Sqrt(discriminant)) / gravity.sqrMagnitude);
        aim = (delta / flight - gravity * (.5f * flight)).normalized;
        return true;
    }

    public Vector3 ball, ship;
    public int carrier, cyanScore, orangeScore;
    public bool active, energized, bubble;
    public double chargeStarted;
    public double ignitionTime;

    public static float LowerLimitAt(Vector3 point)
    {
        // Follow the slope of the three public decks. The solid undersides of the
        // city extend much deeper and have no path back onto a promenade.
        float radius = new Vector2(point.x, point.z).magnitude;
        float inner = Mathf.Lerp(LowerPlayLimit, -10f, Mathf.InverseLerp(61, 93, radius));
        // The public orbital rails at radius 120/122 sit below the inner
        // promenade. Leave room to stand on them and to recover beside them.
        float middle = Mathf.Lerp(inner, -2f, Mathf.InverseLerp(125, 136, radius));
        return Mathf.Lerp(middle, 5f, Mathf.InverseLerp(152, 182, radius));
    }

    public const float FighterRecoveryDepth=32f;
    public static bool FighterInArena(Vector3 point)
    {
        float radiusSquared=point.x*point.x+point.z*point.z;
        return radiusSquared>=63*63 && radiusSquared<=216*216 && point.y<=UpperPlayLimit &&
            point.y>=LowerLimitAt(point)-FighterRecoveryDepth;
    }

    public static bool InArena(Vector3 point)
    {
        float r2 = point.x * point.x + point.z * point.z;
        return r2 >= 63 * 63 && r2 <= 216 * 216 && point.y >= LowerLimitAt(point) && point.y <= UpperPlayLimit;
    }

    public static bool CanReachBall(Vector3 origin, Vector3 ball) => PickupHint(origin, ball) == null;

    internal static string PickupHint(Vector3 origin, Vector3 ball)
    {
        if (!((origin - ball).sqrMagnitude <= PickupRadius * PickupRadius)) return "Move closer";
        return Physics.Linecast(origin, ball, 1 << 3, QueryTriggerInteraction.Ignore) ? "Blocked by cover" : null;
    }

    public static bool ValidAim(Vector3 aim) => aim.sqrMagnitude > .001f && aim.sqrMagnitude < 1e6f;

    public static Vector3 BallisticDisplacement(Vector3 velocity, Vector3 acceleration, float seconds) =>
        (velocity + acceleration * (.5f * seconds)) * seconds;

    public static Vector3 BounceVelocity(Vector3 velocity, Vector3 normal, float restitution)
    {
        float normalSpeed = Vector3.Dot(velocity, normal);
        if (normalSpeed >= 0f) return velocity;
        Vector3 normalVelocity = normal * normalSpeed;
        return (velocity - normalVelocity) * .88f - normalVelocity * restitution;
    }

    public static bool CrossesDyson(Vector3 from, Vector3 to)
    {
        Vector3 travel = to - from;
        float t = Mathf.Clamp01(-Vector3.Dot(from, travel) / Mathf.Max(.000001f, travel.sqrMagnitude));
        return (from + travel * t).sqrMagnitude <= DysonRadius * DysonRadius;
    }
}

public partial class PlayerAbilities
{
    private StarBowView starBow;
    private string bowSkinId = "beard";
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    internal uint StarReleasePresentations { get; private set; }
#endif

    internal float LastDischarge { get; private set; } = -10;

    internal StarBowView PresentBow(bool carrying, Cam camera, bool charging, float progress)
    {
        if (!starBow)
        {
            if (!carrying) return null;
            EnsureBow();
        }
        if (characterModel && bowSkinId == "burponaut")
        {
            burponautIntake = carrying ? Mathf.MoveTowards(burponautIntake, 1f, Time.deltaTime * 3.5f) : 0f;
            CharacterSkinArt.Charge(characterModel, charging ? Mathf.Clamp01(progress) : burponautIntake * .65f);
        }
        bool local = camera && camera.GameplayCamera && isOwner;
        starBow.Present(local ? camera.GameplayCamera.transform : transform, local, carrying, charging, progress);
        if (local) camera.SetStarArms(starBow.gameObject.activeSelf);
        return starBow;
    }

    private void EnsureBow()
    {
        if (starBow) return;
        var root = new GameObject("Solar blaster");
        root.transform.SetParent(transform, false);
        starBow = root.AddComponent<StarBowView>();
        starBow.SetSkin(bowSkinId);
        root.SetActive(false); // Only a possession update may show the receiver.
    }

    internal void SetStarPose(bool carrying)
    {
        if (!isOwner) return;
        for (int i = 0; i < 3; i++)
        {
            var button = GetAbilityButton(i);
            if (!button) continue;
            SetStarDim(button.gameObject, carrying);
            SetCarryInput(button.gameObject, carrying);
        }
        coliseumControls?.SetStarDimmed(carrying);
    }

    private void SetCarryInput(GameObject target, bool carrying)
    {
        // Keep the authored circle/sector hit areas. These controls can explain
        // a failed tap while dimmed without starting or releasing a cast.
        if (target.TryGetComponent<AbilityReleaseButton>(out var direct))
        {
            if (carrying) direct.OnCancel(null);
            direct.starHolder = carrying ? this : null;
        }
        if (target.TryGetComponent<AbilityTouchTransferTarget>(out var transfer))
        {
            if (carrying) transfer.CancelTransferredTouch();
            transfer.starHolder = carrying ? this : null;
        }
    }

    private static void SetStarDim(GameObject target, bool carrying)
    {
        var group = target.GetComponent<CanvasGroup>();
        if (!group) group = target.AddComponent<CanvasGroup>();
        group.alpha = carrying ? .35f : 1;
        group.interactable = !carrying;
        group.blocksRaycasts = true;
    }

    internal void StarButton(bool throwing, Vector3 direction, bool soft)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (isOwner && isSpawned && ColiseumMap.Selected && !BoundaryMatchController.GameplayPaused)
        {
            if (throwing && starBow)
            {
                var match = BoundaryMatchController.Instance;
                float seconds = match && match.Stars.chargeStarted > 0
                    ? (float)(match.NetworkTime - match.Stars.chargeStarted) : 0f;
                starBow.TapSwitch(direction, TryGetComponent<PlayerMovement>(out var rider) ? rider.WorldVelocity : Vector3.zero, seconds);
            }
            if (isServer)
                BoundaryMatchController.Instance?.ServerStarAction(GetComponent<BoundaryPlayerState>(), throwing, direction, soft);
            else
                RequestStarAction(throwing, direction, soft);
        }
#endif
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    [ServerRpc(requireOwnership:true)]
    internal void BeginStarCharge()
    {
        BoundaryMatchController.Instance?.StartStarCharge(GetComponent<BoundaryPlayerState>());
    }
    [ObserversRpc(runLocally:true)]
    internal void ShowStarThrow(Vector3 aim)
    {
        if (Application.isBatchMode) return;
        LastDischarge = Time.unscaledTime;
        if (isOwner) BoundaryHUD.StarReleased(this);
        EnsureBow();
        starBow.Release(aim, TryGetComponent<PlayerMovement>(out var rider) ? rider.WorldVelocity : Vector3.zero);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        StarReleasePresentations++;
#endif

    }
    [ServerRpc(requireOwnership:true)]
    private void RequestStarAction(bool throwing, Vector3 direction, bool soft)
    {
        var match=BoundaryMatchController.Instance;
        if(match) match.ServerStarAction(GetComponent<BoundaryPlayerState>(),throwing,direction, soft);
    }
    [ServerRpc(requireOwnership:true)]
    internal void CancelStarCharge()
    {
        BoundaryMatchController.Instance?.CancelStarCharge(GetComponent<BoundaryPlayerState>());
    }
#endif
}

// Server-local evidence for one result sentence. No extra replicated fields,
// per-frame traffic, player names, or footage are needed.
public struct DecisivePlay
{
    private int releasedBy, receivedBy, tieScore, stoppedSide;
    private bool bank, slice, passed;

    public void Catch(int seat)
    {
        passed = seat != releasedBy && seat * releasedBy > 0;
        receivedBy = seat;
        releasedBy = 0;
        bank = slice = false;
    }

    public void Release(int seat)
    {
        passed &= receivedBy == seat;
        releasedBy = seat;
        receivedBy = 0;
        bank = slice = false;
    }

    public void Impact() { if (releasedBy != 0) bank = true; }

    public void Deflect(int seat, bool bySlice)
    {
        // An intervention invalidates the previous pass and bank attribution.
        this = default;
        releasedBy = seat;
        slice = bySlice;
    }

    internal const string WinningPass = " connected a teammate pass for the winning goal.";

    public readonly string Dyson(int side, int otherScore)
    {
        string team = side > 0 ? "Cyan" : "Orange";
        if (side * releasedBy > 0)
        {
            if (slice) return team + " used Slice to send the winning Star into the sphere.";
            if (passed) return team + WinningPass;
            if (bank) return team + " banked the Star off a surface for the winning goal.";
        }
        return team + (otherScore == 1 ? " broke the 1–1 tie with the final ignition." :
            " scored both goals without conceding.");
    }

    public void Clock(int previousLeader, RiftRound now)
    {
        if (previousLeader == 0 || now.leader != 0 || now.Cyan != now.Orange || now.Cyan < RiftRound.Target) return;
        stoppedSide = previousLeader;
        tieScore = now.Cyan;
    }

    public readonly string Rift(int side)
    {
        string team = side > 0 ? "Cyan" : "Orange";
        if (stoppedSide == -side)
            return $"{team} tied at {tieScore}, stopped the clock and took the lead to win.";
        if (stoppedSide == side)
            return $"{team} rebuilt the lead after a tie at {tieScore} stopped the clock.";
        return $"{team} held the lead for the full {RiftRound.HoldSeconds}-second countdown.";
    }
}

// Start only on the confirmed throw presentation. An earlier carry snapshot
// can arrive in the same frame. Wait for the loose star before reporting a
// change of possession, and never infer a failure from time alone.
public struct StarShotFeedback
{
    private int side, points;
    private double expires;
    private bool free;

    public void Released(int team, StarMatchState state, double now)
    {
        side = team;
        points = state.cyanScore + state.orangeScore;
        expires = now + 12;
        free = state.active && !state.bubble && state.carrier == 0;
    }

    public string Observe(StarMatchState state, double now, bool unavailable)
    {
        if (side == 0) return null;
        if (unavailable || now > expires || !state.active || state.energized ||
            state.cyanScore + state.orangeScore != points)
        {
            this = default;
            return null;
        }
        if (state.carrier == 0 && !state.bubble) { free = true; return null; }
        if (!free) return null;
        bool intercepted = side * state.carrier < 0;
        this = default;
        if (state.bubble) return "Star reset  /  Grab it and try again";
        return intercepted ? "Opponent caught the star" : null;
    }
}
