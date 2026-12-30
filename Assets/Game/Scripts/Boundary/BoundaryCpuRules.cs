using System;
using UnityEngine;

/// <summary>Pure decision math for local CPU practice.</summary>
public static class BoundaryCpuRules
{
    public const float CityFloorProbeLift = 2.5f - PlayerMovement.StandingCenterHeight;

    // The allocation carries a random index, never an arbitrary display string.
    // Two capitalized parts keep all 100 x 50 handles distinct and readable.
    internal const int NameCount = 5000;
    private static readonly string[] First =
    {
        "Alex", "Ari", "Ash", "Ava", "Ben", "Bea", "Blake", "Bo", "Cal", "Cam",
        "Cara", "Casey", "Chloe", "Cleo", "Cody", "Cole", "Dani", "Dean", "Dev", "Drew",
        "Eli", "Ella", "Emi", "Eva", "Ezra", "Felix", "Finn", "Gabe", "Gia", "Grace",
        "Hana", "Hugo", "Ian", "Iris", "Ivy", "Jace", "Jade", "Jai", "Jay", "Jesse",
        "Jin", "Jo", "Jude", "Kai", "Kate", "Kian", "Kira", "Kit", "Kris", "Kyra",
        "Lara", "Leo", "Liam", "Lina", "Liv", "Luca", "Lucy", "Luis", "Luna", "Mae",
        "Max", "Maya", "Mia", "Milo", "Mina", "Mo", "Nico", "Nina", "Noah", "Nora",
        "Oli", "Omar", "Owen", "Pia", "Quinn", "Rae", "Ray", "Remy", "Ren", "Rio",
        "Rory", "Rosa", "Rowan", "Rui", "Sam", "Sana", "Sasha", "Skye", "Sol", "Theo",
        "Tia", "Tom", "Troy", "Uma", "Val", "Vic", "Wes", "Yuki", "Zara", "Zoe"
    };
    private static readonly string[] Second =
    {
        "Ace", "Arc", "Apex", "Bolt", "Byte", "Claw", "Cloud", "Comet", "Dash", "Drift",
        "Echo", "Ember", "Fang", "Flash", "Flux", "Fox", "Frost", "Ghost", "Glow", "Hawk",
        "Ice", "Jet", "Jolt", "Kite", "Leaf", "Light", "Lynx", "Mist", "Moon", "Nova",
        "Orbit", "Peak", "Pixel", "Pulse", "Quest", "Rain", "Reef", "Rift", "Rush", "Sky",
        "Spark", "Star", "Storm", "Sun", "Tide", "Vale", "Wave", "Wolf", "Wren", "Zen"
    };

    internal static string DuelName(int index) => (uint)index < NameCount
        ? First[index / Second.Length] + Second[index % Second.Length] : null;

    // Public duels start with a combat kit. Preserve the negative sentinel for
    // manual practice, team fill and tutorials. Rank never changes combat stats.
    internal static float DuelSkill(int trophies) => trophies < 0 ? -1f :
        Mathf.Lerp(.62f, 1f, Mathf.Sqrt(Mathf.Clamp01(trophies / 50000f)));

    // The smaller signed-seat magnitude breaks ties identically on both bots.
    public static bool IsPrimaryCollector(int seat, int allySeat, float distanceSquared, float allyDistanceSquared) =>
        seat * allySeat <= 0 || distanceSquared < allyDistanceSquared ||
        (distanceSquared == allyDistanceSquared && Mathf.Abs(seat) < Mathf.Abs(allySeat));

    public static float LaunchCost(float travel, float flight, float climb, float defenderRange) =>
        travel / 12f + flight + Mathf.Max(0f, climb) * .12f + Mathf.Max(0f, 12f - defenderRange) * .18f;

    public static Vector3 CitySteeringStick(Vector3 heading, float cruise, Vector3 velocity, float acceleration)
    {
        Vector3 flat = Vector3.ProjectOnPlane(velocity, Vector3.up);
        if (heading.sqrMagnitude < 0.01f && flat.sqrMagnitude < 0.8f) return Vector3.zero;
        // The CPU drives the same analog stick and physics as a human. Brake
        // before overshooting a 3u balcony even on the 23.4u/s player prefab.
        Vector3 correction = heading * cruise - flat;
        return Vector3.ClampMagnitude(correction / Mathf.Max(1f, acceleration * 0.15f), 1f);
    }

    public static bool AirBrakeCanReach(Vector3 toFloor, Vector3 brakeVelocity, float gravityY,
        float acceleration, float runSpeed, out float flight)
    {
        flight = 0f;
        float gravity = Mathf.Max(0.01f, -gravityY);
        float discriminant = brakeVelocity.y * brakeVelocity.y - 2f * gravity * toFloor.y;
        // Leave headroom for rigidbody damping at the top of the arc.
        if (discriminant <= 0f || toFloor.y > 1.8f) return false;
        flight = (brakeVelocity.y + Mathf.Sqrt(discriminant)) / gravity;
        float steerTime = flight * 0.82f;
        Vector3 offset = Vector3.ProjectOnPlane(toFloor, Vector3.up);
        Vector3 momentum = Vector3.ProjectOnPlane(brakeVelocity, Vector3.up);
        float correction = (offset - momentum * steerTime).magnitude;
        return offset.magnitude <= runSpeed * steerTime + momentum.magnitude * 0.12f &&
            correction <= Mathf.Max(1f, 0.4f * acceleration * steerTime * steerTime);
    }

    public static float FallTime(float drop, float verticalSpeed, float gravityY)
    {
        float gravity = Mathf.Max(0.01f, -gravityY);
        return (verticalSpeed + Mathf.Sqrt(verticalSpeed * verticalSpeed +
            2f * gravity * Mathf.Max(0f, drop))) / gravity;
    }

    public static AbilityId[] RandomLoadout(int seed, int previousMask = 0)
    {
        AbilityId[] pool = (AbilityId[])Enum.GetValues(typeof(AbilityId));
        int count = 0;
        foreach (AbilityId id in pool)
            if (LoadoutManager.IsSelectable(id)) pool[count++] = id;
        System.Random random = new System.Random(seed);
        for (int i = count - 1; i > 0; i--)
        {
            int swap = random.Next(i + 1);
            (pool[i], pool[swap]) = (pool[swap], pool[i]);
        }
        var selected = new[] { pool[0], pool[1], pool[2] };
        if (count > 3 && LoadoutMask(selected) == previousMask)
            selected[2] = pool[3];
        return selected;
    }

    internal static AbilityId[] DuelLoadout(int seed)
    {
        // Take a ranged interrupt, a pressure tool and one utility slot.
        // All three go through the normal selectable and server loadout rules.
        var kit = new[]
        {
            AbilityId.Hollow,
            (seed & 1) == 0 ? AbilityId.Charge : AbilityId.BlackThrow,
            (seed & 2) == 0 ? AbilityId.AttractThrow : AbilityId.Teleport
        };
        for (int i = 0; i < kit.Length; i++)
            if (!LoadoutManager.IsSelectable(kit[i])) return RandomLoadout(seed);
        return kit;
    }

    public static int LoadoutMask(AbilityId[] loadout)
    {
        int mask = 0;
        if (loadout == null)
            return mask;
        for (int index = 0; index < loadout.Length; index++)
            mask |= 1 << (int)loadout[index];
        return mask;
    }

    public static Vector3 LeadTarget(Vector3 origin, Vector3 target, Vector3 targetVelocity,
        float projectileSpeed, float windup = 0f)
    {
        Vector3 delayedTarget = target + targetVelocity * windup;
        Vector3 offset = delayedTarget - origin;
        float a = targetVelocity.sqrMagnitude - projectileSpeed * projectileSpeed;
        float b = 2f * Vector3.Dot(offset, targetVelocity);
        float c = offset.sqrMagnitude;
        float time = 0f;
        if (Mathf.Abs(a) < 0.001f)
            time = Mathf.Abs(b) > 0.001f ? -c / b : 0f;
        else
        {
            float discriminant = b * b - 4f * a * c;
            if (discriminant >= 0f)
            {
                float first = (-b - Mathf.Sqrt(discriminant)) / (2f * a);
                float second = (-b + Mathf.Sqrt(discriminant)) / (2f * a);
                time = first > 0f && second > 0f ? Mathf.Min(first, second) : Mathf.Max(first, second);
            }
        }
        return delayedTarget + targetVelocity * Mathf.Clamp(time, 0f, 2f);
    }

    public static float MovingThreat(Vector3 position, Vector3 velocity, Vector3 threatPosition,
        Vector3 threatVelocity, float radius, float horizon)
    {
        Vector3 offset = threatPosition - position;
        Vector3 relativeVelocity = threatVelocity - velocity;
        float closestTime = relativeVelocity.sqrMagnitude > 0.001f
            ? Mathf.Clamp(-Vector3.Dot(offset, relativeVelocity) / relativeVelocity.sqrMagnitude, 0f, horizon)
            : 0f;
        float distance = (offset + relativeVelocity * closestTime).magnitude;
        return Mathf.Clamp01(1f - distance / Mathf.Max(0.01f, radius));
    }

    public static float SafeRadius(float current, float next, float remainingSeconds, float speed)
    {
        // Start moving inward while there is still time to cross the closing ring.
        float travelBudget = Mathf.Max(0f, remainingSeconds - 3f) * Mathf.Max(1f, speed);
        return Mathf.Max(5f, Mathf.Min(current - 5f, next - 5f + travelBudget));
    }

    public static bool ShouldUseVoid(float ownHealth, float enemyHealth, bool hasOpponent)
    {
        return hasOpponent && ownHealth > 0f && enemyHealth > 0f &&
            VoidAbility.CanActivateForMode(false, true, ownHealth, enemyHealth);
    }

    public static bool ShouldUseBase(bool grounded, bool wallRunning, float verticalSpeed,
        bool hasNearbyLanding, bool usedSinceArenaLanding = false)
    {
        return !usedSinceArenaLanding && !grounded && !wallRunning && verticalSpeed < -2f && !hasNearbyLanding;
    }

    public static Vector3 CombatHeading(Vector3 toEnemy, float distance, float preferredRange,
        float strafeSign, float maneuverTime, bool canEngage)
    {
        const float cycleSeconds = 3.6f;
        float phase = Mathf.Repeat(maneuverTime, cycleSeconds);
        float rangeError = distance - preferredRange;
        if (canEngage && phase < 0.7f && Mathf.Abs(rangeError) < 3f)
        {
            int cycle = Mathf.FloorToInt(maneuverTime / cycleSeconds);
            float side = (cycle & 1) == 0 ? strafeSign : -strafeSign;
            return (Vector3.Cross(Vector3.up, toEnemy) * side + toEnemy * 0.35f).normalized;
        }

        float targetRange = canEngage && phase < 2.4f ? preferredRange * 0.82f : preferredRange;
        float error = distance - targetRange;
        if (Mathf.Abs(error) < 0.75f) return Vector3.zero;
        return toEnemy * Mathf.Sign(error);
    }

#if UNITY_EDITOR
    public static Vector3 PracticeClearViewHeading(Vector3 toEnemy, float strafeSign)
    {
        Vector3 horizontal = Vector3.ProjectOnPlane(toEnemy, Vector3.up).normalized;
        if (horizontal.sqrMagnitude < 0.001f) return Vector3.zero;
        return (horizontal + Vector3.Cross(Vector3.up, horizontal) * strafeSign * 0.8f).normalized;
    }
#endif
}
