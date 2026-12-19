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
    private const float TapSpeed = 35f;
    private const float FullChargeSpeed = TapSpeed * 1.15f;
    public static float ChargedSpeed(float duration)
    {
        float charge = Mathf.Clamp01(duration/ChargeSeconds);
        float power = charge*(charge+2f)/3f;
        return Mathf.Lerp(TapSpeed,FullChargeSpeed,power);
    }

    internal static Vector3 InheritedMotion(Vector3 motion, float speed)
    {
        float chargePower = Mathf.InverseLerp(TapSpeed, FullChargeSpeed, speed);
        float carrierCap = Mathf.Lerp(42f, 46.53816f, chargePower);
        return Vector3.ClampMagnitude(motion, carrierCap) * .2f;
    }

    private const float HorizontalLaunch = 1f;
    private const float VerticalLaunch = 15f / TapSpeed;
    internal static Vector3 BlasterImpulse(Vector3 aim,float speed) =>
        Vector3.Scale(aim.normalized,new Vector3(HorizontalLaunch,VerticalLaunch,HorizontalLaunch))*speed;

    internal static bool TryBlasterAim(Vector3 delta,float speed,out Vector3 aim,out float flight,bool highArc=false)
    {
        Vector3 scaled = new Vector3(delta.x/HorizontalLaunch,delta.y/VerticalLaunch,delta.z/HorizontalLaunch);
        return TryAim(scaled,BallGravity/VerticalLaunch,speed,out aim,out flight,highArc);
    }

    public static Vector3 BowVelocity(Vector3 aim, float seconds, Vector3 carrierVelocity)
    {
        float speed = ChargedSpeed(seconds);
        return BlasterImpulse(aim,speed) + InheritedMotion(carrierVelocity, speed);
    }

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

    public static bool CanReachBall(Vector3 origin, Vector3 ball) =>
        (origin - ball).sqrMagnitude <= PickupRadius * PickupRadius &&
        !Physics.Linecast(origin, ball, 1 << 3, QueryTriggerInteraction.Ignore);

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

    internal StarBowView PresentBow(bool carrying, Cam camera, bool charging, float progress)
    {
        if (!starBow)
        {
            if (!carrying) return null;
            EnsureBow();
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
    }

    internal void SetStarPose(bool carrying)
    {
        if (!isOwner) return;
        for (int i = 0; i < 3; i++)
        {
            var button = GetAbilityButton(i);
            if (button) SetStarDim(button.gameObject, carrying);
        }
        coliseumControls?.SetStarDimmed(carrying);
    }

    private static void SetStarDim(GameObject target, bool carrying)
    {
        var group = target.GetComponent<CanvasGroup>();
        if (!group) group = target.AddComponent<CanvasGroup>();
        group.alpha = carrying ? .35f : 1;
        group.blocksRaycasts = !carrying;
    }

    internal void StarButton(bool throwing, Vector3 direction, bool soft)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (isOwner && isSpawned && ColiseumMap.Selected)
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
