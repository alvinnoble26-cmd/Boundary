using System.Collections.Generic;
using UnityEngine;

internal sealed class AbilityRuntimeMaterialOwner : MonoBehaviour
{
    private readonly List<Material> materials = new List<Material>();

    public static Material Track(GameObject owner, Material material)
    {
        if (owner == null || material == null)
            return material;

        AbilityRuntimeMaterialOwner tracker = owner.GetComponent<AbilityRuntimeMaterialOwner>();
        if (tracker == null)
            tracker = owner.AddComponent<AbilityRuntimeMaterialOwner>();
        tracker.materials.Add(material);
        return material;
    }

    private void OnDestroy()
    {
        for (int index = 0; index < materials.Count; index++)
        {
            if (materials[index] != null)
                Destroy(materials[index]);
        }
        materials.Clear();
    }
}

public sealed class BullseyeAbility : MonoBehaviour, IAbility
{
    public const float CooldownSeconds = 2f;
    public const float ProjectileSpeed = 570f;
    public const float ProjectileRadius = 0.08f;
    public const float MaximumLifetime = 30f;
    // Circular band helpers remain available for the authored ring dimensions.
    // Live shots use DamageForAim so the highlighted body is the center target.
    public const float CenterRadius = 0.30f;
    public const float RingRadius = 1f;
    public const float CenterDamage = 12f;
    public const float RingDamage = 7f;
    // The highlighted center is the standard player body, not a small circle at
    // the outer ring's raised pivot. Authored body capsule dimensions, before scale.
    public const float CenterBodyRadius = 0.5f;
    public const float CenterBodyHalfHeight = 1f;
    public const float TargetCenterHeight = 0.8f;
    // World radius of the surrounding 7-damage ring, matching its presentation.
    public const float TargetRadius = BullseyeTargetPresentation.OuterRingRadius;

    public AbilityId Id => AbilityId.Bullseye;
    public float CooldownDuration => CooldownSeconds;

    public void Activate() { }

    public static void ResolveCrosshairShot(Vector3 cameraPosition, Vector3 cameraForward,
        Vector3 fallbackOrigin, Vector3 fallbackDirection, out Vector3 origin, out Vector3 direction)
    {
        origin = cameraPosition;
        direction = cameraForward.sqrMagnitude > 0.0001f
            ? cameraForward.normalized
            : fallbackDirection.sqrMagnitude > 0.0001f
                ? fallbackDirection.normalized
                : Vector3.forward;

        if (!IsFinite(origin))
            origin = fallbackOrigin;
    }

    private static bool IsFinite(Vector3 value)
    {
        return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
               !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
               !float.IsNaN(value.z) && !float.IsInfinity(value.z);
    }

    public static Quaternion KnifeRotationForDirection(Vector3 direction)
    {
        Vector3 normalizedDirection = direction.sqrMagnitude > 0.0001f
            ? direction.normalized
            : Vector3.forward;
        return Quaternion.FromToRotation(Vector3.up, normalizedDirection);
    }

    public static void PrepareKnifeVisual(GameObject knife)
    {
        if (knife == null)
            return;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Simple Lit");
        if (shader == null)
            shader = Shader.Find("Sprites/Default");

        foreach (Renderer renderer in knife.GetComponentsInChildren<Renderer>(true))
        {
            Material[] sourceMaterials = renderer.sharedMaterials;
            Material[] compatibleMaterials = new Material[sourceMaterials.Length];
            for (int index = 0; index < sourceMaterials.Length; index++)
            {
                Material source = sourceMaterials[index];
                Material compatible = new Material(shader);
                Texture albedo = source != null ? source.GetTexture("_MainTex") : null;
                Color color = source != null && source.HasProperty("_Color")
                    ? source.GetColor("_Color") : Color.white;
                if (compatible.HasProperty("_BaseMap"))
                    compatible.SetTexture("_BaseMap", albedo);
                if (compatible.HasProperty("_MainTex"))
                    compatible.SetTexture("_MainTex", albedo);
                if (compatible.HasProperty("_BaseColor"))
                    compatible.SetColor("_BaseColor", color);
                if (compatible.HasProperty("_Color"))
                    compatible.SetColor("_Color", color);
                if (compatible.HasProperty("_Metallic"))
                    compatible.SetFloat("_Metallic", 0.72f);
                if (compatible.HasProperty("_Smoothness"))
                    compatible.SetFloat("_Smoothness", 0.48f);
                compatibleMaterials[index] = AbilityRuntimeMaterialOwner.Track(knife, compatible);
            }
            renderer.sharedMaterials = compatibleMaterials;
        }
    }

    public static bool TryGetVisualBounds(GameObject visual, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
        {
            if (!found)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }
        return found;
    }

    public static Vector3 GetVisualLongAxisLocal(GameObject visual)
    {
        if (visual == null)
            return Vector3.up;

        Vector3 localMin = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        Vector3 localMax = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
        bool found = false;
        foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
        {
            Bounds rendererBounds = renderer.localBounds;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 rendererCorner = rendererBounds.center + Vector3.Scale(
                    rendererBounds.extents, new Vector3(x, y, z));
                Vector3 localCorner = visual.transform.InverseTransformPoint(
                    renderer.transform.TransformPoint(rendererCorner));
                localMin = Vector3.Min(localMin, localCorner);
                localMax = Vector3.Max(localMax, localCorner);
                found = true;
            }
        }
        if (!found)
            return Vector3.up;
        Vector3 size = localMax - localMin;
        if (size.x >= size.y && size.x >= size.z) return Vector3.right;
        if (size.z >= size.y) return Vector3.forward;
        return Vector3.up;
    }

    /// <summary>
    /// Scores the release ray against the body silhouette first, then the visible
    /// outer ring. Crosshair strokes, cosmetic appendages and flight-time movement
    /// do not change which band a centered shot receives. Uses no client damage data.
    /// </summary>
    public static float DamageForAim(Vector3 origin, Vector3 shotDirection,
        Vector3 playerPosition, out bool centerHit) =>
        DamageForAim(origin, shotDirection, playerPosition, out centerHit, TargetRadius);

    public static float DamageForAim(Vector3 origin, Vector3 shotDirection,
        Vector3 playerPosition, out bool centerHit, float outerRadius)
    {
        centerHit = false;
        if (!IsFinite(origin) || !IsFinite(shotDirection) || !IsFinite(playerPosition) ||
            shotDirection.sqrMagnitude < 0.0001f)
            return 0f;

        Vector3 direction = shotDirection.normalized;
        Vector3 targetCenter = TargetCenter(playerPosition);
        if (Vector3.Dot(targetCenter - origin, direction) <= 0f)
            return 0f;

        float radius = PlayerMovement.ScaleDistance(CenterBodyRadius);
        float axisHalfLength = PlayerMovement.ScaleDistance(
            CenterBodyHalfHeight - CenterBodyRadius);
        // Project the body capsule onto the aim plane. The distance from the
        // ray to its projected axis is independent of viewing distance and FOV.
        Vector3 lower = Vector3.ProjectOnPlane(
            playerPosition - Vector3.up * axisHalfLength - origin, direction);
        Vector3 upper = Vector3.ProjectOnPlane(
            playerPosition + Vector3.up * axisHalfLength - origin, direction);
        Vector3 axis = upper - lower;
        float progress = axis.sqrMagnitude > 0.000001f
            ? Mathf.Clamp01(-Vector3.Dot(lower, axis) / axis.sqrMagnitude) : 0f;
        if ((lower + axis * progress).sqrMagnitude <= radius * radius)
        {
            centerHit = true;
            return CenterDamage;
        }

        float offset = NormalizedTargetOffset(origin, targetCenter, outerRadius, direction);
        return offset <= RingRadius ? RingDamage : 0f;
    }

    public static float DamageForNormalizedTargetOffset(float normalizedOffset)
    {
        if (normalizedOffset <= CenterRadius)
            return CenterDamage;
        if (normalizedOffset <= RingRadius)
            return RingDamage;
        return 0f;
    }

    // The shipped impact prefab carries a three-unit additive glow particle.
    public static bool ImpactSurroundsEye(Vector3 impact, Vector3 eye) =>
        (impact - eye).sqrMagnitude <= 3f * 3f;

    public static bool IsCenterHit(float normalizedOffset) => normalizedOffset <= CenterRadius;

    public static Vector3 TargetCenter(Vector3 playerPosition)
    {
        return playerPosition + Vector3.up * PlayerMovement.ScaleDistance(TargetCenterHeight);
    }

    /// <summary>
    /// Distance of the hit point from a fixed target centre (perpendicular to the shot),
    /// normalized against TargetRadius. Deliberately takes a caller-supplied centre/radius
    /// instead of the struck collider's own bounds - the player has several overlapping
    /// colliders (body capsule, head sphere, a second shorter capsule) with different sizes
    /// and centres, and scoring against whichever one the raycast happened to hit made the
    /// result depend on hit collider rather than on how close the shot was to the target
    /// the player actually sees on screen.
    /// </summary>
    public static float NormalizedTargetOffset(Vector3 hitPoint, Vector3 targetCenter, float targetRadius, Vector3 shotDirection)
    {
        Vector3 direction = shotDirection.sqrMagnitude > 0.0001f
            ? shotDirection.normalized : Vector3.forward;
        Vector3 offset = hitPoint - targetCenter;
        Vector3 radialOffset = offset - Vector3.Project(offset, direction);
        return radialOffset.magnitude / Mathf.Max(0.01f, targetRadius);
    }
}
