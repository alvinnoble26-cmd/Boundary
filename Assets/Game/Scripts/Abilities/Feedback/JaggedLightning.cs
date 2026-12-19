using UnityEngine;

/// <summary>
/// Hand-drawn style lightning built from the "how to animate lightning"
/// recipe:
///  1. a squiggle along a path, exaggerated into sharp zig-zag corners;
///  2. thick at the bends, thin between them;
///  3. a broad, low-opacity glow layer under a narrow bright core;
///  4. 3-4 pre-drawn variants swapped every 2 frames (never re-randomised
///     every frame, which reads as noise rather than animation);
///  5. a lifecycle that starts thick and bright with a quick flash, thins
///     out, breaks apart and fades.
/// The path can be updated every frame (a grapple cable, an arc around a
/// moving ball); the variant offsets ride along it. Client-side visuals only.
/// </summary>
public sealed class JaggedLightning : MonoBehaviour
{
    public const int VariantCount = 4;
    public const int FramesPerVariant = 2;

    private const int MaximumPathPoints = 32;
    private const int AlphaKeyCount = 8;

    private LineRenderer core;
    private LineRenderer glow;
    private readonly Vector3[] path = new Vector3[MaximumPathPoints];
    private readonly float[] cumulative = new float[MaximumPathPoints];
    private int pathCount;
    private int pointCount;
    private float[][] sideOffsets;
    private float[][] liftOffsets;
    private AnimationCurve[] widthCurves;
    private readonly GradientAlphaKey[] alphaKeys = new GradientAlphaKey[AlphaKeyCount];
    private readonly GradientColorKey[] coreColorKeys = new GradientColorKey[2];
    private readonly GradientColorKey[] glowColorKeys = new GradientColorKey[2];
    private Gradient coreGradient;
    private Gradient glowGradient;
    private float[] breakThresholds;

    private bool worldSpace;
    private bool closedLoop;
    private float amplitude;
    private float coreWidth;
    private float glowWidth;
    private Color coreColor;
    private Color glowColor;
    private float lifetime;
    private float startedAt;
    private int lastVariant = -1;

    /// <summary>External 0..1+ multiplier on width and opacity (e.g. a fading cable).</summary>
    public float Intensity { get; set; } = 1f;

    /// <summary>
    /// Creates a lightning bolt. A lifetime &lt;= 0 keeps it alive (looping the
    /// variant swap) until it is destroyed or <see cref="Intensity"/> is zero.
    /// </summary>
    public static JaggedLightning Create(Transform parent, string name, bool worldSpace,
        int points, float amplitude, Color coreColor, Color glowColor, float coreWidth,
        float glowWidth, float lifetime, int seed, bool closedLoop = false)
    {
        GameObject host = new GameObject(name);
        if (parent != null)
            host.transform.SetParent(parent, false);
        JaggedLightning bolt = host.AddComponent<JaggedLightning>();
        bolt.Build(worldSpace, Mathf.Clamp(points, 3, 48), amplitude, coreColor, glowColor,
            coreWidth, glowWidth, lifetime, seed, closedLoop);
        return bolt;
    }

    /// <summary>
    /// Pure: zig-zag offsets for one variant. Alternating sign pushes each
    /// corner outward (sharper turns); ends are pinned unless the path loops.
    /// </summary>
    public static float[] BuildVariantOffsets(int points, System.Random random, bool closedLoop)
    {
        float[] offsets = new float[points];
        float sign = random.NextDouble() < 0.5 ? -1f : 1f;
        for (int index = 0; index < points; index++)
        {
            float magnitude = 0.35f + (float)random.NextDouble() * 0.65f;
            // Occasionally skip a flip so the bolt doesn't read as a perfect sawtooth.
            if (random.NextDouble() > 0.2)
                sign = -sign;
            offsets[index] = sign * magnitude;
        }
        if (!closedLoop && points > 1)
        {
            offsets[0] = 0f;
            offsets[points - 1] = 0f;
        }
        return offsets;
    }

    private void Build(bool useWorldSpace, int points, float jaggedness, Color coreTint,
        Color glowTint, float coreLineWidth, float glowLineWidth, float lifeSeconds, int seed,
        bool loop)
    {
        worldSpace = useWorldSpace;
        pointCount = points;
        amplitude = jaggedness;
        coreColor = coreTint;
        glowColor = glowTint;
        coreWidth = coreLineWidth;
        glowWidth = glowLineWidth;
        lifetime = lifeSeconds;
        closedLoop = loop;
        startedAt = Time.time;

        System.Random random = new System.Random(seed);
        sideOffsets = new float[VariantCount][];
        liftOffsets = new float[VariantCount][];
        widthCurves = new AnimationCurve[VariantCount];
        for (int variant = 0; variant < VariantCount; variant++)
        {
            sideOffsets[variant] = BuildVariantOffsets(points, random, loop);
            liftOffsets[variant] = BuildVariantOffsets(points, random, loop);
            widthCurves[variant] = BuildBendWidthCurve(points, random, loop);
        }

        breakThresholds = new float[AlphaKeyCount];
        for (int index = 0; index < AlphaKeyCount; index++)
            breakThresholds[index] = (float)random.NextDouble();

        coreGradient = new Gradient();
        glowGradient = new Gradient();
        glow = CreateLine("Glow", ImpactJuice.GlowLineMaterial());
        core = CreateLine("Core", ImpactJuice.CreateLineMaterial(gameObject));
        // Default path: a short vertical bolt, replaced by SetPath/SetCircle.
        SetPath(Vector3.zero, Vector3.up);
    }

    /// <summary>Thick at the bends (every control point), thin between them.</summary>
    private static AnimationCurve BuildBendWidthCurve(int points, System.Random random, bool loop)
    {
        int segments = points - 1;
        Keyframe[] keys = new Keyframe[segments * 2 + 1];
        int key = 0;
        for (int index = 0; index <= segments; index++)
        {
            float t = index / (float)segments;
            float bend = 0.65f + (float)random.NextDouble() * 0.35f;
            if (!loop && (index == 0 || index == segments))
                bend = 0.12f; // taper both tips: thick to thin, never a blunt end
            keys[key++] = new Keyframe(t, bend);
            if (index < segments)
                keys[key++] = new Keyframe(t + 0.5f / segments, 0.32f + (float)random.NextDouble() * 0.12f);
        }
        return new AnimationCurve(keys);
    }

    private LineRenderer CreateLine(string lineName, Material material)
    {
        GameObject lineObject = new GameObject(lineName);
        lineObject.transform.SetParent(transform, false);
        LineRenderer line = lineObject.AddComponent<LineRenderer>();
        line.useWorldSpace = worldSpace;
        line.loop = closedLoop;
        line.positionCount = pointCount;
        line.numCornerVertices = 0;
        line.numCapVertices = 2;
        line.sharedMaterial = material;
        line.textureMode = LineTextureMode.Stretch;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line;
    }

    /// <summary>A straight path between two points (in this object's space setting).</summary>
    public void SetPath(Vector3 start, Vector3 end)
    {
        path[0] = start;
        path[1] = end;
        pathCount = 2;
    }

    /// <summary>A polyline path. Points beyond the internal capacity are ignored.</summary>
    public void SetPath(Vector3[] controlPoints, int count)
    {
        pathCount = Mathf.Clamp(count, 0, Mathf.Min(MaximumPathPoints, controlPoints.Length));
        for (int index = 0; index < pathCount; index++)
            path[index] = controlPoints[index];
    }

    /// <summary>A flat circle of the given radius around this object's local origin.</summary>
    public void SetCircle(float radius)
    {
        const int circlePoints = 16;
        for (int index = 0; index < circlePoints; index++)
        {
            float angle = index / (float)circlePoints * Mathf.PI * 2f;
            path[index] = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
        }
        pathCount = circlePoints;
    }

    /// <summary>Pure lifecycle: width multiplier, opacity and break-apart amount at 0..1.</summary>
    public static void Lifecycle(float progress, out float width, out float alpha, out float breakApart)
    {
        progress = Mathf.Clamp01(progress);
        // Start thick and bright with a quick flash, then thin out.
        float flash = progress < 0.12f ? Mathf.Lerp(1.8f, 1f, progress / 0.12f) : 1f;
        width = Mathf.Lerp(1f, 0.3f, Mathf.SmoothStep(0f, 1f, progress)) * flash;
        // Note: Unity's Mathf.SmoothStep(from, to, t) eases between from and
        // to; it is not GLSL's smoothstep(edge0, edge1, x). Remap first.
        alpha = (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 1f, progress))) *
            Mathf.Min(1.4f, flash);
        breakApart = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 1f, progress));
    }

    private void LateUpdate()
    {
        float widthScale = 1f;
        float alpha = 1f;
        float breakApart = 0f;
        if (lifetime > 0f)
        {
            float progress = (Time.time - startedAt) / lifetime;
            if (progress >= 1f)
            {
                Destroy(gameObject);
                return;
            }
            Lifecycle(progress, out widthScale, out alpha, out breakApart);
        }

        float intensity = Mathf.Max(0f, Intensity);
        bool visible = intensity > 0.001f && pathCount >= 2;
        core.enabled = glow.enabled = visible;
        if (!visible)
            return;

        int variant = (Time.frameCount / FramesPerVariant) % VariantCount;
        if (variant != lastVariant)
        {
            core.widthCurve = widthCurves[variant];
            glow.widthCurve = widthCurves[variant];
            lastVariant = variant;
        }

        UpdatePositions(variant);
        core.widthMultiplier = coreWidth * widthScale * Mathf.Min(1.5f, intensity);
        glow.widthMultiplier = glowWidth * Mathf.Lerp(1f, widthScale, 0.5f) * Mathf.Min(1.5f, intensity);
        ApplyColors(alpha * Mathf.Min(1f, intensity), breakApart, variant);
    }

    private void UpdatePositions(int variant)
    {
        float total = 0f;
        cumulative[0] = 0f;
        int segmentCount = closedLoop ? pathCount : pathCount - 1;
        for (int index = 1; index <= segmentCount && index < MaximumPathPoints; index++)
        {
            Vector3 previous = path[index - 1];
            Vector3 next = path[index % pathCount];
            total += Vector3.Distance(previous, next);
            if (index < MaximumPathPoints)
                cumulative[index] = total;
        }
        if (total <= 0.0001f)
            total = 0.0001f;

        Camera camera = Camera.main;
        Vector3 viewPoint = camera != null ? camera.transform.position : transform.position + Vector3.back * 10f;
        if (!worldSpace)
            viewPoint = transform.InverseTransformPoint(viewPoint);

        float[] side = sideOffsets[variant];
        float[] lift = liftOffsets[variant];
        float jag = amplitude * Mathf.Clamp(total / Mathf.Max(1, pointCount - 1), 0.25f, 3f);
        for (int point = 0; point < pointCount; point++)
        {
            float t = closedLoop ? point / (float)pointCount : point / (float)(pointCount - 1);
            Vector3 position = Sample(t * total, segmentCount, out Vector3 tangent);
            Vector3 toView = viewPoint - position;
            Vector3 sideAxis = Vector3.Cross(tangent, toView);
            if (sideAxis.sqrMagnitude < 0.000001f)
                sideAxis = Vector3.Cross(tangent, Vector3.up);
            if (sideAxis.sqrMagnitude < 0.000001f)
                sideAxis = Vector3.right;
            sideAxis.Normalize();
            Vector3 liftAxis = Vector3.Cross(sideAxis, tangent).normalized;
            position += sideAxis * (side[point] * jag) + liftAxis * (lift[point] * jag * 0.35f);
            core.SetPosition(point, position);
            glow.SetPosition(point, position);
        }
    }

    private Vector3 Sample(float distance, int segmentCount, out Vector3 tangent)
    {
        for (int index = 1; index <= segmentCount && index < MaximumPathPoints; index++)
        {
            if (distance <= cumulative[index] || index == segmentCount)
            {
                Vector3 from = path[index - 1];
                Vector3 to = path[index % pathCount];
                float length = cumulative[index] - cumulative[index - 1];
                float local = length > 0.0001f ? (distance - cumulative[index - 1]) / length : 0f;
                Vector3 delta = to - from;
                tangent = delta.sqrMagnitude > 0.000001f ? delta.normalized : Vector3.forward;
                return Vector3.Lerp(from, to, Mathf.Clamp01(local));
            }
        }
        tangent = Vector3.forward;
        return path[0];
    }

    private void ApplyColors(float alpha, float breakApart, int variant)
    {
        // Break apart: knock out stretches of the bolt as it dies, using
        // per-bolt thresholds so each variant crumbles the same way.
        for (int index = 0; index < AlphaKeyCount; index++)
        {
            float time = index / (AlphaKeyCount - 1f);
            float threshold = breakThresholds[(index + variant) % AlphaKeyCount];
            float keyAlpha = threshold < breakApart ? 0f : alpha;
            if (!closedLoop && (index == 0 || index == AlphaKeyCount - 1))
                keyAlpha *= 0.6f;
            alphaKeys[index] = new GradientAlphaKey(Mathf.Clamp01(keyAlpha), time);
        }

        coreColorKeys[0] = new GradientColorKey(coreColor, 0f);
        coreColorKeys[1] = new GradientColorKey(coreColor, 1f);
        coreGradient.SetKeys(coreColorKeys, alphaKeys);
        core.colorGradient = coreGradient;

        for (int index = 0; index < AlphaKeyCount; index++)
            alphaKeys[index].alpha *= glowColor.a;
        glowColorKeys[0] = new GradientColorKey(glowColor, 0f);
        glowColorKeys[1] = new GradientColorKey(glowColor, 1f);
        glowGradient.SetKeys(glowColorKeys, alphaKeys);
        glow.colorGradient = glowGradient;
    }
}
