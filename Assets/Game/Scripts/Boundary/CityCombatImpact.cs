using UnityEngine;

// A slam is armed by an accepted server impulse. It can be spent only once,
// on a surface the server finds near the fighter's replicated trajectory.
public sealed class CityCombatImpact : MonoBehaviour
{
    public const float SlamDamage = 15f;
    public const float MinSlamSpeed = 10f;
    private const float RepelRadius = 7.5f;
    private BoundaryPlayerState fighter;
    private BoundaryPlayerState instigator;
    private Vector3 launchDirection, previousPosition;
    private float expiresAt, force, repelUntil, creditedUntil;
    private bool recoiling;
    private static AudioClip bass;

    private void Awake()
    {
        fighter = GetComponent<BoundaryPlayerState>();
        previousPosition = transform.position;
    }

    private static CityCombatImpact For(BoundaryPlayerState fighter)
    {
        if (!fighter.TryGetComponent(out CityCombatImpact impact))
            impact = fighter.gameObject.AddComponent<CityCombatImpact>();
        return impact;
    }

    public static void ServerDamageConfirmed(BoundaryPlayerState victim, BoundaryPlayerState attacker)
    {
        if (!BoundarySkyline.Enabled || victim == null || !victim.isServer) return;
        var impact = For(victim);
        if (attacker != null && attacker != victim && !impact.recoiling)
        {
            impact.instigator = attacker;
            impact.creditedUntil = Time.time + 0.18f;
        }
        var abilities = victim.GetComponent<PlayerAbilities>();
        if (abilities != null) abilities.ServerCityImpactFeedback();
    }

    public static void NoteServerImpulse(BoundaryPlayerState victim, Vector3 impulse)
    {
        if (!BoundarySkyline.Enabled || !victim.TryGetComponent(out CityCombatImpact impact) ||
            impact.recoiling || impact.instigator == null || Time.time > impact.creditedUntil) return;
        ArmSlam(victim, impact.instigator, impulse);
    }

    public static void ArmSlam(BoundaryPlayerState victim, BoundaryPlayerState attacker, Vector3 impulse)
    {
        if (!BoundarySkyline.Enabled || victim == null || !victim.isServer || attacker == victim || victim.IsAlly(attacker)) return;
        if (ColiseumMap.Selected) victim.RecordOverthrowDisplacement(attacker,impulse);
        if (impulse.sqrMagnitude < MinSlamSpeed * MinSlamSpeed) return;
        var impact = For(victim);
        if (impact.recoiling) return;
        impact.instigator = attacker;
        impact.launchDirection = impulse.normalized;
        impact.force = Mathf.Min(60, impulse.magnitude);
        impact.previousPosition = victim.transform.position;
        impact.expiresAt = Time.time + 0.7f;
    }

    public static bool IsSlam(float speed, Vector3 direction, Vector3 normal) =>
        speed >= MinSlamSpeed && Vector3.Dot(direction.normalized, normal.normalized) < -0.55f;

    private void FixedUpdate()
    {
        if (fighter == null || !fighter.isServer || !BoundarySkyline.Enabled || expiresAt <= 0) return;
        if (Time.time > expiresAt) { expiresAt = 0; return; }
        var match = BoundaryMatchController.Instance;
        if (match == null || match.PhaseBreakFrozen) return;
        Vector3 current = transform.position;
        Vector3 delta = current - previousPosition;
        // Remote transforms may arrive at the network send interval. A warp is never an impact.
        float maxStep = force * 0.2f + 1.5f;
        if (delta.sqrMagnitude > maxStep * maxStep) { expiresAt = 0; return; }
        float approach = Mathf.Max(0, Vector3.Dot(delta, launchDirection));
        Vector3 origin = previousPosition;
        previousPosition = current;
        if (!Physics.SphereCast(origin, 0.46f, launchDirection, out var hit, approach + 0.55f,
            1 << 3, QueryTriggerInteraction.Ignore) || !IsSlam(force, launchDirection, hit.normal)) return;
        expiresAt = 0;
        creditedUntil = 0;
        recoiling = true;
        try
        {
            if (fighter.ServerTryApplyCityHit(instigator, SlamDamage, hit.normal))
            {
                match.ServerFracture(CityImpactKind.Slam, hit.point, launchDirection, force, instigator);
                Vector3 centerward = Vector3.ProjectOnPlane(match.ArenaCenter-current, Vector3.up);
                if (centerward.sqrMagnitude < 0.1f) centerward = hit.normal;
                fighter.ServerPushOwner(centerward.normalized*12f + Vector3.up*5f);
            }
        }
        finally { recoiling = false; }
    }

    public static void ActivateRepel(BoundaryPlayerState caster)
    {
        if (caster != null && caster.isServer && BoundarySkyline.Enabled)
            For(caster).repelUntil = Time.time + (ColiseumMap.Selected ? 0.5f : 0.42f);
    }

    public static bool TryReflect(BoundaryPlayerState shooter, Vector3 from, Vector3 velocity,
        float distance, out BoundaryPlayerState reflector, out Vector3 point, out Vector3 reflected)
    {
        point = from;
        reflected = velocity;
        reflector = null;
        if (!BoundarySkyline.Enabled || !shooter) return false;
        var fighters = BoundaryPlayerState.Fighters;
        for (int i = 0; i < fighters.Count; i++)
        {
            var opponent = fighters[i];
            if (!shooter.IsOpponent(opponent)) continue;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
            if (ColiseumMap.Selected)
            {
                if (!opponent.TryGetComponent<PlayerAbilities>(out var kit) || !kit.ShowingParry) continue;
            }
            else
#endif
            if (!shooter.isServer || !opponent.TryGetComponent(out CityCombatImpact field) || field.repelUntil <= Time.time) continue;
            Vector3 center = opponent.transform.position + Vector3.up*.6f;
            if (!ReflectSegment(from, velocity, distance, center, RepelRadius, out var contact, out var bounce) ||
                !CityShotAim.HasExposure(Physics.defaultPhysicsScene, contact, opponent.transform.position)) continue;
            distance = Vector3.Distance(from, contact);
            point = contact;
            reflected = ColiseumMap.Selected ? bounce * 2 : bounce;
            reflector = opponent;
        }
        return reflector != null;
    }

    public static bool ReflectSegment(Vector3 from, Vector3 velocity, float distance,
        Vector3 center, float radius, out Vector3 point, out Vector3 reflected)
    {
        point = from;
        reflected = velocity;
        if (velocity.sqrMagnitude < 0.0001f || distance < 0 || radius <= 0) return false;
        Vector3 direction = velocity.normalized;
        Vector3 offset = from-center;
        float toward = -Vector3.Dot(offset, direction);
        if (toward <= 0) return false;
        float discriminant = toward*toward - offset.sqrMagnitude + radius*radius;
        if (discriminant < 0) return false;
        float entry = Mathf.Max(0, toward-Mathf.Sqrt(discriminant));
        if (entry > distance) return false;
        point = from + direction*entry;
        Vector3 normal = (point-center).normalized;
        reflected = Vector3.Reflect(velocity, normal)*2;
        return true;
    }

    public static float Hitstop(float weight) => Mathf.Lerp(0.04f, 0.08f, Mathf.Clamp01(weight));
    public static void Present(Vector3 position)
    {
        if (Application.isBatchMode || Cam.FindLocalOwner() is not Cam camera) return;
        AnimeImpactRig.Present(camera, position, .5f, Hitstop(.5f), 5.5f, freezeCamera: true);
        if (bass == null)
        {
            const int rate = 22050;
            float[] samples = new float[rate/6];
            for (int i=0; i<samples.Length; i++)
            {
                float t = (float)i/rate;
                samples[i] = Mathf.Sin(2*Mathf.PI*(48*t+1.2f*(1-Mathf.Exp(-32*t))))*
                    Mathf.Exp(-27*t)*Mathf.Min(1,t*600);
            }
            bass = AudioClip.Create("Metropolis impact sub",samples.Length,1,rate,false);
            bass.SetData(samples,0);
        }
        SfxManager.PlayWorldClip(bass, position, 0.72f, maximumDistance: 190f);
    }
}
