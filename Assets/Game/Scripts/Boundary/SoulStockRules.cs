using UnityEngine;

public static class SoulStockRules
{
    public const int StockCount = 3;
    public const float StockHp = 45f;
    public const float MaxHealth = StockCount * StockHp;
    public const float FreezeSeconds = 0.4f;
    public const float OuterSeconds = 38f;
    public const float MiddleSeconds = 36f;
    public const float SuddenDeathCooldownMultiplier = 0.7f;
    public const float SuddenDeathDomainMultiplier = 1.5f;

    public static int Bars(float health) => Mathf.Clamp(Mathf.CeilToInt(health / StockHp), 0, StockCount);
    public static float CurrentBar(float health) => Mathf.Clamp(health - Mathf.Max(0, Bars(health) - 1) * StockHp, 0f, StockHp);

    // One impact can end a stock. Its excess damage is absorbed by the break.
    public static float ApplyHit(float health, float damage)
    {
        if (!(damage > 0f) || float.IsInfinity(damage)) return health;
        float floor = Mathf.Max(0, Bars(health) - 1) * StockHp;
        return Mathf.Max(floor, health - damage);
    }

    public static int Act(int lowestBars, BoundaryPhase phase)
    {
        if (phase == BoundaryPhase.Waiting) return 0;
        if (lowestBars <= 1) return 3;
        return lowestBars == 2 || phase == BoundaryPhase.InnerRing ? 2 : 1;
    }

    public static bool EscalationsAllowed(int act, BoundaryPhase phase) =>
        act == 2 && phase == BoundaryPhase.InnerRing;

    public static BoundaryDisaster Escalation(int ordinal)
    {
        switch (ordinal % 3)
        {
            case 0: return BoundaryDisaster.FractureLines;
            case 1: return BoundaryDisaster.OrbitalStrike;
            default: return BoundaryDisaster.CubeStorm;
        }
    }
}
