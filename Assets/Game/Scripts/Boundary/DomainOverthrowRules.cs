using System;
using UnityEngine;

public struct ResonancePillarState : PurrNet.Packing.IPackedAuto
{
    public int owner;
    public int progress;
    public bool contested;

    public void Step(bool cyan, bool orange)
    {
        contested = cyan && orange;
        if (contested) return;
        int side = cyan ? 1 : orange ? -1 : 0;
        int goal = (side == 0 ? owner : side) * DomainOverthrowRules.CaptureSteps;
        progress += Math.Sign(goal - progress);
        if (progress == 0) owner = 0;
        else if (Math.Abs(progress) == DomainOverthrowRules.CaptureSteps) owner = Math.Sign(progress);
    }
}

public static class DomainOverthrowRules
{
    public const int FullControl = 1000;
    public const int CaptureSteps = 20;
    public const int ClashAward = 15;
    public const int OvertimeSeconds = 190;
    public static int OvertimeHitAward(double elapsed) =>
        elapsed >= 230 ? 750 : elapsed >= 215 ? 500 : 250;
    public const int KnockInAward = 150;
    public const float CaptureRadius = 7f;
    public const double Interval = 0.1;
    public const int SuddenClash = 2;

    public static int Resolve(ref int cyan, int cyanBid, int orangeBid, bool domainsOverlap)
    {
        bool cyanWins = cyan + cyanBid >= FullControl;
        bool orangeWins = FullControl - cyan + orangeBid >= FullControl;
        if (cyanWins && orangeWins) return SuddenClash;
        int next = Mathf.Clamp(cyan + cyanBid - orangeBid, 0, FullControl);
        if (domainsOverlap && (next == 0 || next == FullControl)) return SuddenClash;
        cyan = next;
        if (next == FullControl) return 1;
        if (next == 0) return -1;
        return 0;
    }

    public static Vector3 LocalPillar(int index) => index switch
    {
        0 => ColiseumGeometry.Polar(180f, ColiseumTowers.AtriumRadius, ColiseumTowers.StreetY + 0.08f),
        1 => Vector3.Lerp(ColiseumSkybridge.InnerGate, ColiseumSkybridge.OuterGate, 0.75f),
        2 => ColiseumGeometry.Polar(225f, 61f, -10f),
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };

    public static bool Inside(Vector3 point, Vector3 center) =>
        Mathf.Abs(point.y - center.y) <= 4f &&
        new Vector2(point.x - center.x, point.z - center.z).sqrMagnitude <= CaptureRadius * CaptureRadius;

    public static float RecoveryRate(bool owned, bool domain) =>
        (owned ? 1.25f : 1f) * (domain ? 2f : 1f);
}
