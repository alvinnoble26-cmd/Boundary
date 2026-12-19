using System;

/// <summary>Season and challenge rules for local previews and proposed ranked contracts.</summary>
public static class SeasonProgressionRules
{
    public enum Tier { Bronze, Silver, Gold, Platinum, Diamond, Apex }
    public enum SkillChallenge { Grapple, ChargeThrow, Fumble, BankShot, Score }

    private static readonly DateTimeOffset FirstWeek = new DateTimeOffset(2026, 1, 5, 0, 0, 0, TimeSpan.Zero);
    private const long WeekTicks = 7 * TimeSpan.TicksPerDay;

    public static Tier TierForRating(int rating)
    {
        if (rating >= 2000) return Tier.Apex;
        if (rating >= 1600) return Tier.Diamond;
        if (rating >= 1300) return Tier.Platinum;
        if (rating >= 1000) return Tier.Gold;
        if (rating >= 700) return Tier.Silver;
        return Tier.Bronze;
    }

    // UTC calendar quarters give every player the same seasonal rollover.
    public static int SeasonKey(DateTimeOffset instant)
    {
        DateTime utc = instant.UtcDateTime;
        return utc.Year * 10 + (utc.Month - 1) / 3 + 1;
    }

    public static SkillChallenge ChallengeForWeek(DateTimeOffset instant)
    {
        long elapsed = (instant - FirstWeek).Ticks;
        long week = elapsed / WeekTicks;
        if (elapsed % WeekTicks < 0) week--;
        return (SkillChallenge)((week % 5 + 5) % 5);
    }
}
