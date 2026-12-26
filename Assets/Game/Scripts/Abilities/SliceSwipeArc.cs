using UnityEngine;

/// <summary>
/// Slice's sword swipe, built from the "how to make sword swipes" recipe:
///  1. trace the tip - the swipe's leading edge follows the sword tip's arc;
///  2. make an arc - a crescent covering Slice's real 120 degree, 10 m hit area;
///  3. fill it as a mesh - U runs along the arc, V across it, so a texture fits;
///  4. fade the tail - alpha 0 where the swing started, blending in toward the tip;
///  5. slash x mask - a tiled slash texture scrolls along the arc while the
///     visible window (the mask) is panned along behind the tip.
/// A hit draws a wider, brighter swipe with a heavy white edge; a miss draws a
/// thinner, dimmer one with a short tail, so the two read differently at a glance.
/// Client-side presentation only.
/// </summary>
public sealed class SliceSwipeArc : MonoBehaviour
{
    public const int Segments = 44;
    private const int Rows = 3;
    public const float TailDegreesHit = 95f;
    public const float TailDegreesMiss = 60f;

    private static Texture2D fallbackSlashTexture;

    private Mesh mesh;
    private Material material;
    private Vector3[] vertices;
    private Color[] colors;
    private LineRenderer edge;
    private Light flash;
    private readonly Keyframe[] edgeKeys = new Keyframe[5];
    private readonly AnimationCurve edgeCurve = new AnimationCurve();

    private float innerRadius;
    private float outerRadius;
    private float halfArc;
    private float tailDegrees;
    private float sweepSeconds;
    private float fadeSeconds;
    private float startedAt;
    private Color bodyColor;
    private Color edgeColor;
    private float edgeWidth;
    private float lightIntensity;
    private float scrollSpeed;

    public static SliceSwipeArc Spawn(Vector3 origin, Quaternion facing, bool hit, Texture slashTexture)
    {
        if (Application.isBatchMode)
            return null;

        GameObject host = new GameObject(hit ? "Slice Swipe (Hit)" : "Slice Swipe (Miss)",
            typeof(MeshFilter), typeof(MeshRenderer));
        // A slight roll makes the swipe read as a diagonal sword cut rather
        // than a flat disc.
        host.transform.SetPositionAndRotation(origin, facing * Quaternion.Euler(0f, 0f, hit ? -14f : -9f));
        SliceSwipeArc arc = host.AddComponent<SliceSwipeArc>();
        arc.Build(hit, slashTexture);
        return arc;
    }

    /// <summary>
    /// Pure: opacity of a point at <paramref name="angle"/> for a swipe whose tip
    /// is at <paramref name="tipAngle"/>. 0 at the tail, 1 at the tip, 0 ahead of it.
    /// </summary>
    public static float TailAlpha(float angle, float tipAngle, float tailDegrees)
    {
        if (angle > tipAngle || tailDegrees <= 0f)
            return 0f;
        float behind = tipAngle - angle;
        if (behind >= tailDegrees)
            return 0f;
        float t = 1f - behind / tailDegrees;
        return t * t;
    }

    /// <summary>Pure: where the sword tip is during the swing (eased sweep), in degrees.</summary>
    public static float TipAngle(float elapsed, float sweepSeconds, float halfArc)
    {
        float progress = sweepSeconds > 0f ? Mathf.Clamp01(elapsed / sweepSeconds) : 1f;
        float eased = 1f - Mathf.Pow(1f - progress, 3f);
        return Mathf.Lerp(-halfArc, halfArc, eased);
    }

    private void Build(bool hit, Texture slashTexture)
    {
        // Keep the hit sweep close to the sword and let the contact frame
        // carry the impact. The old full-range purple crescent dominated the
        // opponent silhouette and made a hit look like a screen swipe.
        outerRadius = hit ? Mathf.Min(SliceAbility.Radius, 4.2f) : SliceAbility.Radius;
        innerRadius = hit ? outerRadius * 0.84f : SliceAbility.Radius * 0.6f;
        halfArc = hit ? 44f : SliceAbility.ArcDegrees * 0.5f + 8f;
        tailDegrees = hit ? 52f : TailDegreesMiss;
        sweepSeconds = SliceAbility.SwingDuration;
        fadeSeconds = hit ? 0.08f : 0.11f;
        bodyColor = hit ? new Color(0.72f, 0.77f, 0.84f, 0.48f) : new Color(0.9f, 0.08f, 0.75f, 0.62f);
        edgeColor = hit ? new Color(2.8f, 0.22f, 0.08f, 1f) : new Color(1.4f, 0.9f, 1.5f, 0.75f);
        edgeWidth = hit ? 0.10f : 0.07f;
        lightIntensity = hit ? 7f : 12f;
        scrollSpeed = hit ? 3.4f : 2.4f;
        startedAt = Time.time;

        mesh = new Mesh { name = "Slice Swipe Arc" };
        mesh.MarkDynamic();
        vertices = new Vector3[(Segments + 1) * Rows];
        colors = new Color[vertices.Length];
        Vector2[] uvs = new Vector2[vertices.Length];
        int[] triangles = new int[Segments * (Rows - 1) * 6];
        int triangle = 0;
        for (int segment = 0; segment <= Segments; segment++)
        {
            for (int row = 0; row < Rows; row++)
            {
                int index = segment * Rows + row;
                uvs[index] = new Vector2(segment / (float)Segments, row / (float)(Rows - 1));
                if (segment < Segments && row < Rows - 1)
                {
                    int a = index;
                    int b = index + 1;
                    int c = index + Rows;
                    int d = index + Rows + 1;
                    triangles[triangle++] = a;
                    triangles[triangle++] = c;
                    triangles[triangle++] = b;
                    triangles[triangle++] = b;
                    triangles[triangle++] = c;
                    triangles[triangle++] = d;
                }
            }
        }
        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.colors = colors;
        mesh.triangles = triangles;
        GetComponent<MeshFilter>().sharedMesh = mesh;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Unlit");
        material = new Material(shader) { name = "Slice Swipe (Runtime)" };
        material.mainTexture = slashTexture != null ? slashTexture : FallbackSlashTexture();
        material.mainTextureScale = new Vector2(3f, 1f);
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 20;
        MeshRenderer meshRenderer = GetComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = material;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;

        GameObject edgeObject = new GameObject("Swipe White Edge");
        edgeObject.transform.SetParent(transform, false);
        edge = edgeObject.AddComponent<LineRenderer>();
        edge.useWorldSpace = false;
        edge.positionCount = Segments + 1;
        edge.numCapVertices = 4;
        edge.sharedMaterial = ImpactJuice.GlowLineMaterial();
        edge.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        edge.receiveShadows = false;

        flash = gameObject.AddComponent<Light>();
        flash.type = LightType.Point;
        flash.color = bodyColor;
        flash.range = outerRadius + 1f;
        flash.shadows = LightShadows.None;

        Apply(0f);
    }

    internal void ApplyInk()
    {
        material.shader = Resources.Load<Shader>(SkinCombatEffects.ShaderPath);
        material.SetFloat("_Style",5);
        bodyColor = Color.white;
        edgeColor = new Color(2f,.08f,.04f,1);
        flash.color = edgeColor;
        Apply(0);
    }

    private void LateUpdate()
    {
        if (HitStopDriver.IsFrozen)
        {
            startedAt += Time.deltaTime;
            return;
        }

        float elapsed = Time.time - startedAt;
        if (elapsed >= sweepSeconds + fadeSeconds)
        {
            Destroy(gameObject);
            return;
        }
        Apply(elapsed);
    }

    private void Apply(float elapsed)
    {
        float tip = TipAngle(elapsed, sweepSeconds, halfArc);
        float collapse = elapsed <= sweepSeconds ? 0f :
            Mathf.Clamp01((elapsed - sweepSeconds) / fadeSeconds);
        // After the swing ends the tail catches up with the tip (the mask pans
        // off the end) while everything fades.
        float tail = Mathf.Lerp(tailDegrees, 2f, collapse);
        float master = 1f - Mathf.SmoothStep(0f, 1f, collapse);

        for (int segment = 0; segment <= Segments; segment++)
        {
            float u = segment / (float)Segments;
            float angle = Mathf.Lerp(-halfArc, halfArc, u);
            float along = TailAlpha(angle, tip, tail) * master;
            float radians = angle * Mathf.Deg2Rad;
            Vector3 direction = new Vector3(Mathf.Sin(radians), 0f, Mathf.Cos(radians));
            // A gentle crescent lift so the cut reads in first person.
            float lift = Mathf.Sin(u * Mathf.PI) * 0.35f;
            for (int row = 0; row < Rows; row++)
            {
                float v = row / (float)(Rows - 1);
                float radius = Mathf.Lerp(innerRadius, outerRadius, v);
                int index = segment * Rows + row;
                vertices[index] = direction * radius + Vector3.up * (lift * v);
                // Transparent at the inner edge, brightest at the outer (tip) edge.
                float radial = row == 0 ? 0f : row == 1 ? 0.55f : 1f;
                Color color = bodyColor;
                color.a = Mathf.Clamp01(bodyColor.a * along * radial);
                colors[index] = color;
            }

            edge.SetPosition(segment, direction * (outerRadius + 0.05f) + Vector3.up * lift);
        }

        mesh.vertices = vertices;
        mesh.colors = colors;
        mesh.RecalculateBounds();

        // Edge: bright only near the tip, using a width curve that follows the mask.
        float tipU = Mathf.InverseLerp(-halfArc, halfArc, tip);
        float tailU = Mathf.InverseLerp(-halfArc, halfArc, tip - tail * 0.75f);
        float t1 = Mathf.Clamp(tailU, 0.0005f, 0.9980f);
        float t2 = Mathf.Clamp(Mathf.Lerp(tailU, tipU, 0.85f), t1 + 0.0005f, 0.9985f);
        float t3 = Mathf.Clamp(tipU + 0.001f, t2 + 0.0005f, 0.9990f);
        edgeKeys[0] = new Keyframe(0f, 0f);
        edgeKeys[1] = new Keyframe(t1, 0f);
        edgeKeys[2] = new Keyframe(t2, 1f);
        edgeKeys[3] = new Keyframe(t3, 0f);
        edgeKeys[4] = new Keyframe(1f, 0f);
        edgeCurve.keys = edgeKeys;
        edge.widthCurve = edgeCurve;
        edge.widthMultiplier = edgeWidth * master;
        edge.startColor = edge.endColor = new Color(edgeColor.r, edgeColor.g, edgeColor.b,
            edgeColor.a * master);

        // Tiled slash texture scrolling along the arc ("slash x mask").
        material.mainTextureOffset = new Vector2(-elapsed * scrollSpeed, 0f);
        flash.intensity = lightIntensity * master * (elapsed < 0.05f ? 1.6f : 1f);
    }

    private static Texture2D FallbackSlashTexture()
    {
        if (fallbackSlashTexture != null)
            return fallbackSlashTexture;

        const int width = 128;
        const int height = 32;
        fallbackSlashTexture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "Slice Swipe Streaks",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Repeat
        };
        System.Random random = new System.Random(4211);
        float[] streakRows = new float[6];
        for (int index = 0; index < streakRows.Length; index++)
            streakRows[index] = (float)random.NextDouble();
        for (int y = 0; y < height; y++)
        {
            float v = y / (height - 1f);
            for (int x = 0; x < width; x++)
            {
                float u = x / (float)width;
                float streak = 0f;
                for (int index = 0; index < streakRows.Length; index++)
                {
                    float distance = Mathf.Abs(v - streakRows[index]);
                    float band = Mathf.Clamp01(1f - distance * 18f);
                    float dash = 0.55f + 0.45f * Mathf.Sin((u * (3 + index) + index * 0.37f) * Mathf.PI * 2f);
                    streak = Mathf.Max(streak, band * dash);
                }
                float alpha = Mathf.Clamp01(0.5f + streak * 0.5f);
                fallbackSlashTexture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        fallbackSlashTexture.Apply(false, true);
        return fallbackSlashTexture;
    }

    private void OnDestroy()
    {
        if (mesh != null)
            Destroy(mesh);
        if (material != null)
            Destroy(material);
    }
}
