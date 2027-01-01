using System.Collections.Generic;
using UnityEngine;

public static class CityCombatKit
{
    public const float DomainCapacity = 40f;
    public const float DomainClashStun = 0.85f;
    public const float WaveHold = 0.32f;
    public const float ClashWindow = 0.10f;
    public const float WaveSpeed = 72f;
    public const float WaveRange = 54f;
    public const float WaveHalfWidth = 3.5f;

    public static float EarnCharge(float current, float damage, bool dealt, bool suddenDeath) =>
        Mathf.Clamp(current + Mathf.Max(0f, damage) * (dealt ? 1f : 0.65f) *
            (suddenDeath ? SoulStockRules.SuddenDeathDomainMultiplier : 1f), 0f, DomainCapacity);

    public static float Cooldown(float seconds, bool domain, bool suddenDeath) =>
        Mathf.Max(0f, seconds) * (domain ? 0.5f : 1f) * (suddenDeath ? SoulStockRules.SuddenDeathCooldownMultiplier : 1f);

    public static Vector3 SpringVelocity(Vector3 facing) =>
        Vector3.up * 14f + Vector3.ProjectOnPlane(facing, Vector3.up).normalized * 8f;

    public static Vector3 SpiderVelocity(int strike) => Vector3.up *
        (strike == SpiderAbility.StrikeCount ? -38f : 10f);

    public static bool WaveContains(Vector3 target, Vector3 start, Vector3 end)
    {
        Vector3 travel = end - start;
        if (travel.sqrMagnitude < 0.0001f) return false;
        float t = Mathf.Clamp01(Vector3.Dot(target-start, travel) / travel.sqrMagnitude);
        Vector3 offset = target - Vector3.Lerp(start, end, t);
        return Mathf.Abs(offset.y) <= 1.75f && offset.sqrMagnitude <= WaveHalfWidth * WaveHalfWidth;
    }

    public static bool WaveCanReach(Vector3 target, Vector3 from, Vector3 to, int solidLayers) =>
        WaveContains(target, from, to) &&
        !Physics.Linecast(from, target, solidLayers, QueryTriggerInteraction.Ignore);

    public static bool CanClash(Vector3 a, Vector3 aFacing, Vector3 b, Vector3 bFacing)
    {
        return Mathf.Abs(a.y - b.y) < 3f && SliceAbility.IsInSlash(a, aFacing, b) &&
            SliceAbility.IsInSlash(b, bFacing, a);
    }

    public static bool BaseIntercepts(Vector3 center, Vector3 from, Vector3 to)
    {
        if (from.y >= center.y || to.y < center.y) return false;
        Vector3 hit = Vector3.Lerp(from, to, (center.y-from.y)/(to.y-from.y)) - center;
        return Mathf.Abs(hit.x) <= BaseAbility.PlatformRadius && Mathf.Abs(hit.z) <= BaseAbility.PlatformRadius;
    }
}

public sealed class CityBaseScreen : MonoBehaviour
{
    private static readonly List<CityBaseScreen> active = new List<CityBaseScreen>(4);

    private void OnEnable() => active.Add(this);
    private void OnDisable() => active.Remove(this);

    internal static void BreakJetSupport(Vector3 point, UnityEngine.SceneManagement.Scene scene)
    {
        // The screen is created locally on each peer. Remove only the marked surface.
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var screen = active[i];
            if (!screen || screen.gameObject.scene != scene || !screen.TryGetComponent<BoxCollider>(out var box) ||
                !box.enabled || (box.ClosestPoint(point) - point).sqrMagnitude > .15f * .15f) continue;
            screen.gameObject.SetActive(false);
            Destroy(screen.gameObject);
        }
    }

    public static bool Intercepts(Vector3 from, Vector3 to)
    {
        foreach (var screen in active)
            if (screen != null && CityCombatKit.BaseIntercepts(Vector3.zero,
                screen.transform.InverseTransformPoint(from), screen.transform.InverseTransformPoint(to))) return true;
        return false;
    }
}
