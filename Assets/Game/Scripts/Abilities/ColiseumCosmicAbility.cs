#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using PurrNet.Packing;
using PurrNet;
using PurrNet.Modules;
using UnityEngine;

public sealed class ColiseumCosmicAbility : IAbility
{
    public const float MagnetarHitRadius = 8f;
    public const float MagnetarStarRadius = 8.4f;

    public AbilityId Id { get; }
    public float CooldownDuration { get; }
    public string Name { get; }
    public string Tactics { get; }
    private ColiseumCosmicAbility(AbilityId id, string name, float cooldown, string tactics)
    {
        Id = id; Name = name; CooldownDuration = cooldown; Tactics = tactics;
    }
    public void Activate() { } // PlayerAbilities validates each submitted cast on the server.

    public static readonly ColiseumCosmicAbility[] Tactical =
    {
        new(AbilityId.AttractThrow, "Gravity Well", 3, "Gather debris for up to 20s. Aim and release again to fire early. Damage rises from 18 to 65. Purple means all four pieces are ready."),
        new(AbilityId.Hollow, "Star Flare", HollowAbility.CooldownSeconds, "Fire a 70 m beam with a 6 m radius for two seconds."),
        new(AbilityId.BlackThrow, "Singularity Orb", BlackThrow.ColiseumCooldown, "The orb consumes debris and denies a lane for 5s."),
        new(AbilityId.Base, "Spatial Platform", 4, "Two spring platforms. Each intercepts shots for 3s."),
        new(AbilityId.Teleport, "Wormhole", 4, "Teleport 50 m through obstacles. If blocked at 50 m, emerge beyond the obstruction."),
        new(AbilityId.Void, "Void", VoidAbility.CooldownSeconds, "Charge with damage. Open a domain for doubled cooldown recovery."),
        new(AbilityId.Charge, "Charge", ChargeAbility.CooldownSeconds, $"Fire an orb that deals {ChargeAbility.FirstTickDamage} damage, then {ChargeAbility.SecondTickDamage} more after {ChargeAbility.SecondTickDelay}s."),
        new(AbilityId.Echo, "Echo", 10, "Open a 10s window. Press again to rewind to your position 5s ago."),
        new(AbilityId.Magnetar, "Magnetar Flux", 4, "Link two poles. Surge within 10s to deal 30 damage and shatter platforms within 8 m of the wire."),
        new(AbilityId.AccretionJet, "Accretion Jet", 3, "After 2s, a plasma column with a 10 m radius breaks the marked platform and pierces floors above it. The jet still fires if the platform breaks early.")
    };

    public static bool IsField(AbilityId id) => id is AbilityId.Magnetar or AbilityId.AccretionJet;

    public static float Lifetime(AbilityId id) => id switch
    {
        AbilityId.AccretionJet => 2f, _ => 10f
    };
}

public struct CosmicAttachment : IPackedAuto
{
    // Preserve 1/2 for the original orbitals and 3 for the first express. Added cars
    // use negative IDs below -1 (network object). 4/5 are players and 6+ is city geometry.
    private static readonly int[] CoachSupports = { 1, 2, -2, 3, -3, -4, -5, -6 };
    public int support, generation;
    public NetworkID objectId;
    public Vector3 point;
    public static CosmicAttachment Capture(Vector3 point, Collider hit, Transform caster, Transform foe)
    {
        Transform parent = hit != null ? hit.transform : null;
        if (parent != null && foe != null && parent.IsChildOf(foe))
            return new CosmicAttachment { support = 5, point = foe.InverseTransformPoint(point) };
        if (parent != null && parent.IsChildOf(caster))
            return new CosmicAttachment { support = 4, point = caster.InverseTransformPoint(point) };
        var bus = ColiseumHoverBus.Active;
        if (parent != null && bus != null)
            for (int i = 0; i < ColiseumHoverBus.CarCount; i++)
                if (parent.IsChildOf(bus.Car(i))) return new CosmicAttachment
                    { support = CoachSupports[i], point = bus.PhysicsLocalPoint(i, point) };
        var world = hit != null ? CityFractureWorld.InScene(hit.gameObject.scene) : null;
        if (world != null && world.TrySupport(hit,out int index,out int generation))
        {
            Transform support = world.ResolveSupport(index,generation);
            if (support) return new CosmicAttachment { support = index, generation = generation, point = support.InverseTransformPoint(point) };
        }
        var identity = hit != null ? hit.GetComponentInParent<NetworkIdentity>() : null;
        if (identity != null && identity.isSpawned && identity.id.HasValue && hit.attachedRigidbody != null)
            return new CosmicAttachment { support=-1, objectId=identity.id.Value, point=identity.transform.InverseTransformPoint(point) };
        return new CosmicAttachment { point = point };
    }

    public bool TryResolve(Transform caster, Transform foe, out Vector3 position)
    {
        position = point;
        if (support == 0) return true;
        if (support == -1)
        {
            var net = NetworkManager.main;
            var director = BoundaryMatchController.Instance;
            if (net == null || director == null || caster == null || director.gameObject.scene != caster.gameObject.scene ||
                !net.TryGetModule<HierarchyFactory>(net.isServer,out var hierarchy) ||
                !hierarchy.TryGetIdentity(director.sceneId,objectId,out var targetObject) || targetObject==null || !targetObject.isSpawned) return false;
            position=targetObject.transform.TransformPoint(point);
            return true;
        }
        if (support < -1 || support is >= 1 and <= 3)
        {
            int car = System.Array.IndexOf(CoachSupports, support);
            if (car < 0 || !ColiseumHoverBus.Active) return false;
            position = ColiseumHoverBus.Active.PhysicsWorldPoint(car, point);
            return true;
        }
        if (support >= 6)
        {
            var world = caster != null ? CityFractureWorld.InScene(caster.gameObject.scene) : null;
            var surface = world != null ? world.ResolveSupport(support,generation) : null;
            if (surface == null) return false;
            position = surface.TransformPoint(point);
            return true;
        }
        Transform target = support == 4 ? caster : support == 5 ? foe : null;
        if (target == null) return false;
        position = target.TransformPoint(point);
        return true;
    }
}

public struct CosmicFieldState : IPackedAuto
{
    public AbilityId ability;
    public CosmicAttachment first, second;
    public Vector3 direction, velocity;
    public int serial, siphon;
    public double started, launchTime;
    public bool paired, launched, reversed;
}

public static class CosmicFieldRules
{
    public static float SegmentDistance(Vector3 point, Vector3 from, Vector3 to)
    {
        Vector3 line = to - from;
        float t = line.sqrMagnitude > 0.00001f ? Mathf.Clamp01(Vector3.Dot(point - from, line) / line.sqrMagnitude) : 0;
        return (point - from - t * line).magnitude;
    }

}
#endif
