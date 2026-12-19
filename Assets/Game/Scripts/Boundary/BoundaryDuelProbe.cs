#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

// Records the real server's accepted damage and CPU inputs, without giving
// either player foreknowledge, bypassing cooldowns, or intervening after spawn.
public static class BoundaryDuelProbe
{
    public const float Limit = 120f;
    private static readonly string[] DamageOrigins = { "Bullseye", "Spider", "Hollow", "Slice", "Charge",
        "CityMelee", "CityWave", "BlackHole", "ServerUpdateHealth", "CityFractureWorld", "CityCombatImpact" };
    public static readonly int[] Seeds = { 571, 1123, 8059, 13331 };
    public static readonly string[] Routes = { "Station concourse", "Split-level gallery", "Station to Cyan", "Orange span" };
    private static readonly AbilityId[][] Human = {
        new[] { AbilityId.Bullseye, AbilityId.Slice, AbilityId.Base },
        new[] { AbilityId.Spider, AbilityId.Slice, AbilityId.RepelThrow },
        new[] { AbilityId.Grapple, AbilityId.Bullseye, AbilityId.Hollow },
        new[] { AbilityId.Teleport, AbilityId.BlackThrow, AbilityId.Void } };
    private static readonly AbilityId[][] Enemy = {
        new[] { AbilityId.Charge, AbilityId.Bullseye, AbilityId.Dash },
        new[] { AbilityId.Hollow, AbilityId.AttractThrow, AbilityId.Bullseye },
        new[] { AbilityId.Charge, AbilityId.Spider, AbilityId.Base },
        new[] { AbilityId.Spider, AbilityId.RepelThrow, AbilityId.Slice } };

    [Serializable] public sealed class AbilityCount
    {
        public string fighter, ability;
        public int requests, casts, damageTicks, offensiveCastsFromCover;
        public float damage;
    }

    [Serializable] public sealed class TrackSample
    {
        public float seconds;
        public Vector3 player, cpu;
        public float playerHp, cpuHp;
    }

    [Serializable] public sealed class Round
    {
        public int seed;
        public string route, playerKit, enemyKit, winner, result, cause;
        public float seconds, firstHit = -1f, firstCast = -1f, lineOfSightSeconds, closeRangeSeconds;
        public string firstHitAbility, firstHitFighter;
        public float firstHitDamage;
        public float closest = float.MaxValue, initialDistance, averageDistance, playerTravel, enemyTravel;
        public float playerHealth, enemyHealth, playerMinY, enemyMinY, enemyDamage, playerDamage;
        public int playerFalls, enemyFalls, playerHits, enemyHits;
        public int playerAirBrakes, enemyAirBrakes, playerBrakeLandings, enemyBrakeLandings;
        public List<AbilityCount> abilities = new List<AbilityCount>();
        public List<TrackSample> track = new List<TrackSample>();
    }

    public static bool Armed { get; private set; }
    public static Round Current { get; private set; }
    private static int index;
    private static BoundaryPlayerState player, enemy;
    private static Vector3 lastPlayer, lastEnemy;
    private static float started, sampled, distanceIntegral, lastDistance;
    private static bool lastVisible, lastClose, playerBelow, enemyBelow, playerNeedsLanding, enemyNeedsLanding;
    private static PlayerMovement playerMotion, enemyMotion;
    public static AbilityId[] PlayerKit => Human[index];
    public static AbilityId[] EnemyKit => Enemy[index];
    public static int DecisionSeed(bool cpu) => Seeds[index] + (cpu ? 1 : 0);
    public static bool Running => Armed && Current != null;

    public static void Prepare(int scenario)
    {
        index = scenario;
        Armed = true;
        Current = null;
        player = enemy = null;
    }

    public static void Clear() { Armed = false; Current = null; player = enemy = null; }

    public static void Begin(BoundaryPlayerState local, BoundaryPlayerState cpu)
    {
        player = local;
        enemy = cpu;
        playerMotion = local.GetComponent<PlayerMovement>();
        enemyMotion = cpu.GetComponent<PlayerMovement>();
        playerNeedsLanding = enemyNeedsLanding = false;
        if (index == 1)
        {
            Place(player, new Vector3(-7.5f, 6f, 10f));
            Place(enemy, new Vector3(7.5f, 0f, -12f));
        }
        else if (index == 2)
        {
            Place(player, new Vector3(16.5f, 0f, 0f));
            var cyan = LanternCityLayout.Courts[1];
            Place(enemy, cyan.center + cyan.Rotation * new Vector3(-16.5f, 0f, 0f));
        }
        else if (index == 3)
        {
            Vector3 terminus = LanternCityLayout.Courts[4].center;
            Vector3 along = terminus.normalized;
            Place(player, along * 23f + Vector3.up * 6f);
            Place(enemy, terminus - along * 23f + Vector3.up * 6f);
        }
        Physics.SyncTransforms();
        lastPlayer = player.transform.position;
        lastEnemy = enemy.transform.position;
        lastDistance = Vector3.Distance(lastPlayer, lastEnemy);
        Current = new Round { seed = Seeds[index], route = Routes[index],
            playerKit = string.Join("/", PlayerKit), enemyKit = string.Join("/", EnemyKit),
            initialDistance = lastDistance, closest = lastDistance, playerMinY = lastPlayer.y, enemyMinY = lastEnemy.y };
        started = sampled = Time.time;
        distanceIntegral = 0f;
        playerBelow = enemyBelow = false;
        lastVisible = Sightline(lastPlayer, lastEnemy);
        lastClose = lastDistance <= 18f;
        Sample();
    }

    private static void Place(BoundaryPlayerState state, Vector3 floor)
    {
        if (!Physics.Raycast(floor + Vector3.up * 0.8f, Vector3.down, out RaycastHit support, 1.6f,
                1 << 3, QueryTriggerInteraction.Ignore) || support.normal.y < 0.65f)
            throw new InvalidOperationException("Missing duel spawn support at " + floor);
        var rb = state.GetComponent<Rigidbody>();
        Vector3 center = support.point + Vector3.up * (PlayerMovement.StandingCenterHeight + 0.1f);
        rb.position = center;
        rb.linearVelocity = rb.angularVelocity = Vector3.zero;
        state.transform.position = center;
    }

    private static bool Sightline(Vector3 a, Vector3 b)
    {
        Vector3 origin = a + Vector3.up * PlayerMovement.ScaleDistance(HollowAbility.EyeHeight);
        Vector3 target = b + Vector3.up * PlayerMovement.ScaleDistance(HollowAbility.TargetCenterHeight);
        return !Physics.Linecast(origin, target, 1 << 3, QueryTriggerInteraction.Ignore);
    }

    public static void Sample()
    {
        if (!Running || !player || !enemy) return;
        float now = Time.time, dt = now - sampled;
        Vector3 a = player.transform.position, b = enemy.transform.position;
        var r = Current;
        r.seconds = now - started;
        r.lineOfSightSeconds += lastVisible ? dt : 0f;
        r.closeRangeSeconds += lastClose ? dt : 0f;
        distanceIntegral += lastDistance * dt;
        lastDistance = Vector3.Distance(a, b);
        lastVisible = Sightline(a, b);
        lastClose = lastDistance <= 18f;
        r.closest = Mathf.Min(r.closest, lastDistance);
        r.averageDistance = r.seconds > 0 ? distanceIntegral / r.seconds : lastDistance;
        r.playerTravel += Vector3.Distance(a, lastPlayer);
        r.enemyTravel += Vector3.Distance(b, lastEnemy);
        r.playerMinY = Mathf.Min(r.playerMinY, a.y);
        r.enemyMinY = Mathf.Min(r.enemyMinY, b.y);
        if (!playerBelow && a.y < -18f) r.playerFalls++;
        if (!enemyBelow && b.y < -18f) r.enemyFalls++;
        playerBelow = a.y < -18;
        enemyBelow = b.y < -18;
        if (playerNeedsLanding && playerMotion.IsGrounded) { playerNeedsLanding = false; r.playerBrakeLandings++; }
        if (enemyNeedsLanding && enemyMotion.IsGrounded) { enemyNeedsLanding = false; r.enemyBrakeLandings++; }
        r.playerHealth = player.CurrentHealth;
        r.enemyHealth = enemy.CurrentHealth;
        if (r.track.Count == 0 || r.seconds >= r.track[r.track.Count - 1].seconds + 0.5f)
            r.track.Add(new TrackSample { seconds = r.seconds, player = a, cpu = b,
                playerHp = r.playerHealth, cpuHp = r.enemyHealth });
        lastPlayer = a;
        lastEnemy = b;
        sampled = now;
    }

    public static void RecordAirBrake(PlayerMovement fighter)
    {
        if (!Running) return;
        if (fighter == playerMotion) { Current.playerAirBrakes++; playerNeedsLanding = true; }
        else if (fighter == enemyMotion) { Current.enemyAirBrakes++; enemyNeedsLanding = true; }
    }

    public static void RecordCast(BoundaryPlayerState caster, AbilityId ability, bool accepted)
    {
        if (!Running) return;
        var c = Counter(caster, ability.ToString());
        c.requests++;
        if (accepted) RecordAcceptance(caster, ability);
    }

    public static void RecordAcceptance(BoundaryPlayerState caster, AbilityId ability)
    {
        if (!Running) return;
        var c = Counter(caster, ability.ToString());
        c.casts++;
        bool aimedAttack = ability == AbilityId.Bullseye || ability == AbilityId.Slice || ability == AbilityId.Charge ||
            ability == AbilityId.Spider || ability == AbilityId.Hollow || ability == AbilityId.BlackThrow ||
            ability == AbilityId.AttractThrow || ability == AbilityId.RepelThrow;
        var victim = caster == player ? enemy : player;
        if (aimedAttack && victim && !Sightline(caster.transform.position, victim.transform.position))
            c.offensiveCastsFromCover++;
        if (Current.firstCast < 0f) Current.firstCast = Time.time - started;
    }

    public static void RecordDamage(BoundaryPlayerState victim, BoundaryPlayerState caster, float damage)
    {
        if (!Running || damage <= 0 || !caster || caster == victim) return;
        // Coroutine call stacks retain the originating attack's compiler-generated
        // type. Classify confirmed ticks here, not by the last power a CPU attempted.
        string label = "Unclassified";
        foreach (var frame in new StackTrace(false).GetFrames())
        {
            var method = frame.GetMethod();
            string name = (method.DeclaringType?.Name ?? "") + "." + method.Name;
            foreach (string origin in DamageOrigins)
                if (name.IndexOf(origin, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    label = origin == "CityMelee" || origin == "CityWave" ? "Slice" :
                        origin == "ServerUpdateHealth" ? "BlackHole contact" :
                        origin == "CityCombatImpact" ? "Wall slam" : origin == "CityFractureWorld" ? "Debris" : origin;
                    break;
                }
            if (label != "Unclassified") break;
        }
        var c = Counter(caster, label);
        c.damageTicks++;
        c.damage += damage;
        if (caster == player) { Current.playerHits++; Current.playerDamage += damage; }
        else { Current.enemyHits++; Current.enemyDamage += damage; }
        if (Current.firstHit < 0)
        {
            Current.firstHit = Time.time - started;
            Current.firstHitAbility = label;
            Current.firstHitFighter = c.fighter;
            Current.firstHitDamage = damage;
        }
    }

    public static void RecordLoss(BoundaryPlayerState victim, string reason)
    {
        if (Running) Current.cause = (victim == player ? "Player" : "CPU") + " | " + reason;
    }

    private static AbilityCount Counter(BoundaryPlayerState caster, string ability)
    {
        string who = caster == player ? "Player" : "CPU";
        foreach (var entry in Current.abilities)
            if (entry.fighter == who && entry.ability == ability) return entry;
        var next = new AbilityCount { fighter = who, ability = ability };
        Current.abilities.Add(next);
        return next;
    }
}
#endif
