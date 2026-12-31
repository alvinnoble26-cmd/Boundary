using UnityEngine;

/// <summary>
/// Rules and local physics representation for Base. PlayerAbilities owns the
/// authoritative charge state and tells every peer to create the same platform.
/// </summary>
public sealed class BaseAbility : MonoBehaviour, IAbility
{
    public const int ChargeCount = 2;
    public const float CooldownSeconds = 4f;
    public const float PlatformLifetime = 3f;
    internal const string PlatformObjectName = "Base Ability Platform";
    public const float PlatformRadius = 8.25f;
    public const float PlatformThickness = 0.16f;
    public const float SurfaceGap = 0.025f;

    public AbilityId Id => AbilityId.Base;
    public float CooldownDuration => CooldownSeconds;

    public void Activate()
    {
        // Networked activation is coordinated by PlayerAbilities so charge
        // validation and placement always come from the server.
    }

    public static int FindReadyCharge(float now, float[] cooldownEnds)
    {
        if (cooldownEnds == null)
            return -1;

        int count = Mathf.Min(ChargeCount, cooldownEnds.Length);
        for (int charge = 0; charge < count; charge++)
        {
            if (now >= cooldownEnds[charge])
                return charge;
        }
        return -1;
    }

    public static Vector3 PlatformCenterForPlayer(
        Vector3 submittedPlayerPosition, Vector3 authoritativePlayerPosition, Bounds playerBounds)
    {
        float feetOffset = playerBounds.min.y - authoritativePlayerPosition.y;
        return new Vector3(
            submittedPlayerPosition.x,
            submittedPlayerPosition.y + feetOffset - SurfaceGap - PlatformThickness * 0.5f,
            submittedPlayerPosition.z);
    }

    public static Quaternion ColiseumBackboardRotation(Vector3 center)
    {
        Vector3 radial = new Vector3(center.x, 0f, center.z);
        if (radial.sqrMagnitude < .001f) return Quaternion.identity;
        return Quaternion.AngleAxis(8f, Vector3.Cross(radial.normalized, Vector3.up));
    }

    public static GameObject SpawnPlatform(Vector3 center, float lifetime, bool playCastSound)
    {
        if (lifetime <= 0f)
            return null;

        GameObject platform = new GameObject(PlatformObjectName);
        platform.transform.position = center;

        int groundLayer = LayerMask.NameToLayer("Ground");
        if (groundLayer >= 0)
            platform.layer = groundLayer;

        if (ColiseumMap.Selected) platform.transform.rotation = ColiseumBackboardRotation(center);
        if (BoundarySkyline.Enabled) platform.AddComponent<CityBaseScreen>();
        BoxCollider collider = platform.AddComponent<BoxCollider>();
        collider.size = new Vector3(
            PlatformRadius * 2f,
            PlatformThickness,
            PlatformRadius * 2f);

        if (!Application.isBatchMode)
        {
            Vector3 visualPosition = center + platform.transform.up * (PlatformThickness * 0.5f + 0.002f);
            var visual = BaseAbilityVisual.Spawn(visualPosition, PlatformRadius, lifetime, playCastSound);
            visual.transform.rotation = platform.transform.rotation;
            visual.transform.SetParent(platform.transform, true);
        }

        Destroy(platform, lifetime);
        return platform;
    }
}
