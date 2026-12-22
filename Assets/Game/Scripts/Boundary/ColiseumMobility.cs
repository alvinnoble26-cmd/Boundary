using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public enum ColiseumDeviceKind { Rail, JumpPad, Updraft, Drift }

/// <summary>Traversal routes local to the candidate bowl. Entry and exit are standing surface positions.</summary>
[DisallowMultipleComponent]
public sealed class ColiseumMobility : MonoBehaviour
{
    public const float CaptureRadius = 2.25f;
    public const double RailPeriod = 8d;
    public const double RailOnSeconds = 5d;
    private const float RailArc = 16f;
    private const float RailRadius = 143f;
    public const float RailSpeedMultiplier = 1.5f;
    private const float RailAngle = 11.25f;
    // Use the bridgeheads between drift intakes so a straight approach reaches the pad.
    private const float PadAngle = 45f;
    private const float PadRadius = ColiseumVortex.LandingRadius - 4f;
    private const float PadLandingRadius = ColiseumVortex.LandingRadius + 4f;
    private const float UpdraftAngle = 32f;
    private readonly MeshRenderer[] lamps = new MeshRenderer[8];
    private Mesh chevrons;
    private Material ready, warning, dormant;
    internal static ColiseumMobility Active { get; private set; }

    public static int Count(ColiseumDeviceKind kind) =>
        kind == ColiseumDeviceKind.Rail ? 8 : 4;

    public static float Duration(ColiseumDeviceKind kind) => kind switch
    {
        ColiseumDeviceKind.Rail => RailDuration(PlayerMovement.DefaultMaxSpeed),
        ColiseumDeviceKind.JumpPad => 2.8f,
        ColiseumDeviceKind.Updraft => 2.1f,
        ColiseumDeviceKind.Drift => 2.6f,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static float RailDuration(float movementSpeed) =>
        RailRadius * RailArc * Mathf.Deg2Rad / Mathf.Max(1f, movementSpeed * RailSpeedMultiplier);

    public static Vector3 Entry(ColiseumDeviceKind kind, int index) => kind switch
    {
        ColiseumDeviceKind.Rail => ColiseumGeometry.Polar(RailAngle + 45f * index, RailRadius, 5f),
        ColiseumDeviceKind.JumpPad => ColiseumGeometry.Polar(PadAngle + 90f * index, PadRadius, ColiseumVortex.LandingY),
        ColiseumDeviceKind.Updraft => ColiseumGeometry.Polar(UpdraftAngle + 90f * index, 148f, 5f),
        ColiseumDeviceKind.Drift => ColiseumGeometry.Polar(90f * index, 55f, -10f),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static Vector3 Exit(ColiseumDeviceKind kind, int index) => kind switch
    {
        ColiseumDeviceKind.Rail => ColiseumGeometry.Polar(RailAngle + RailArc + 45f * index, RailRadius, 5f),
        ColiseumDeviceKind.JumpPad => ColiseumGeometry.Polar(PadAngle + 90f * index + 180f, PadLandingRadius, ColiseumVortex.LandingY),
        ColiseumDeviceKind.Updraft => ColiseumGeometry.Polar(UpdraftAngle + 90f * index, 187f, 12f),
        ColiseumDeviceKind.Drift => ColiseumGeometry.Polar(RailAngle + 90f * index, 102f, -3f),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    // Used by the launch field and by the physical path markers. Jump height is the
    // extra height above the line between the launch and landing surfaces.
    public static Vector3 Sample(ColiseumDeviceKind kind, int index, float progress) =>
        Sample(kind, index, progress, .9f);

    private static Vector3 Sample(ColiseumDeviceKind kind, int index, float progress, float spiralRadius)
    {
        float t = Mathf.Clamp01(progress);
        if (kind == ColiseumDeviceKind.Rail)
            return ColiseumGeometry.Polar(RailAngle + 45f * index + RailArc * t, RailRadius, 5f);
        Vector3 start = Entry(kind, index), end = Exit(kind, index);
        Vector3 point = Vector3.LerpUnclamped(start, end, t);
        float parabola = 4f * t * (1f - t);
        if (kind == ColiseumDeviceKind.JumpPad)
            return point + Vector3.up * (11.4f * parabola);
        Vector3 forward = end - start;
        forward.y = 0f;
        forward.Normalize();
        Vector3 side = Vector3.Cross(Vector3.up, forward);
        if (kind == ColiseumDeviceKind.Drift)
            return point + side * (7f * parabola) + Vector3.up * (4.8f * parabola);
        // First complete a rising revolution around a fixed near-vertical shaft.
        // A horizontal slipstream then carries the rider from its crown to the outer deck.
        const float liftFraction = 0.52f;
        Vector3 crown = start + forward * 5f + Vector3.up * 15f;
        if (t < liftFraction)
        {
            float k = t / liftFraction;
            float eased = k * k * (3f - 2f * k);
            float turn = 2f * Mathf.PI * eased;
            return start + forward * (5f * eased + spiralRadius * (1f - Mathf.Cos(turn))) +
                side * (spiralRadius * Mathf.Sin(turn)) + Vector3.up * (15f * k * (2f - k));
        }
        float glide = (t - liftFraction) / (1f - liftFraction);
        Vector3 glideSpan = end - crown;
        glideSpan.y = 0;
        return crown + glideSpan * (glide * glide * (2f - glide)) +
            Vector3.up * ((end.y - crown.y) * glide * glide);
    }

    // PhysX integrates gravity and linear damping after FixedUpdate. Work in
    // velocity space so the solver can stop a capsule against solid geometry.
    public static Vector3 FieldVelocity(Vector3 foot, Vector3 nextFoot, float damping, float dt)
    {
        float dragStep = Mathf.Max(0.1f, 1f - damping * dt);
        Vector3 stepVelocity = (nextFoot - foot) / (dt * dragStep);
        return Vector3.ClampMagnitude(stepVelocity - Physics.gravity * dt, 55f);
    }

    private static double RailPhase(int index, double seconds) =>
        (Math.Max(0d, seconds) + index * 3.1d) % RailPeriod;

    public static bool RailPowered(int index, double seconds) => RailPhase(index, seconds) < RailOnSeconds;
    private readonly int[] missingSupports = new int[8];
    internal static bool RailIntact(int index) => !Active || Active.missingSupports[index] == 0;

    internal int FindSupportedRails(Collider floor)
    {
        int mask = 0;
        Bounds bounds = floor.bounds;
        bounds.Expand(1f);
        if (bounds.max.y < 5f || bounds.min.y > 5f) return 0;
        for (int i = 0; i < missingSupports.Length; i++)
        for (int step = 0; step <= 48; step++)
        {
            Vector3 point = Sample(ColiseumDeviceKind.Rail,i,step / 48f);
            Vector3 radial = new Vector3(point.x,0,point.z).normalized;
            for (int side = -1; side <= 1; side++)
            {
                Vector3 probe = point + radial*(1.28f*side);
                if (!bounds.Contains(probe)) continue;
                if (!floor.Raycast(new Ray(probe + Vector3.up*.45f,Vector3.down),out _, .9f)) continue;
                mask |= 1 << i;
                break;
            }
            if ((mask & (1 << i)) != 0) break;
        }
        return mask;
    }

    internal void ChangeSupport(int mask, int delta)
    {
        for (int i = 0; i < missingSupports.Length; i++)
        {
            if ((mask & (1 << i)) == 0) continue;
            missingSupports[i] += delta;
            if (lamps[i]) lamps[i].enabled = missingSupports[i] == 0;
        }
    }
    public static bool RailPoweredNow(int index) => RailIntact(index) && RailPowered(index, Clock());

    internal static double Clock()
    {
        var match = BoundaryMatchController.Instance;
        // A late observer can build the map before it receives its match clock.
        // Park at the same epoch on every peer until PurrNet supplies that clock.
        if (match == null) return 0d;
        if (match.TryGetTransitTime(out _, out double elapsed)) return elapsed;
        return GameManager.I != null && GameManager.I.IsPlayground ? match.NetworkTime : 0d;
    }

    internal static bool TryCapture(Vector3 foot, out ColiseumDeviceKind kind, out int index)
    {
        kind = default;
        index = -1;
        float bearing = Mathf.Repeat(Mathf.Atan2(foot.x, foot.z) * Mathf.Rad2Deg, 360f);
        if (Mathf.Abs(foot.y - ColiseumVortex.LandingY) < 0.48f)
        {
            int nearestPad = NearestIndex(bearing, PadAngle, Count(ColiseumDeviceKind.JumpPad));
            kind = NearEntry(foot, ColiseumDeviceKind.JumpPad, nearestPad)
                ? ColiseumDeviceKind.JumpPad : ColiseumDeviceKind.Drift;
        }
        else if (Mathf.Abs(foot.y - 5f) < 0.48f)
        {
            int nearestRail = NearestIndex(bearing, RailAngle, 8);
            kind = NearEntry(foot, ColiseumDeviceKind.Rail, nearestRail)
                ? ColiseumDeviceKind.Rail : ColiseumDeviceKind.Updraft;
        }
        else return false;

        float offset = kind == ColiseumDeviceKind.Rail ? RailAngle :
            kind == ColiseumDeviceKind.Updraft ? UpdraftAngle :
            kind == ColiseumDeviceKind.JumpPad ? PadAngle : 0f;
        index = NearestIndex(bearing, offset, Count(kind));
        return (kind != ColiseumDeviceKind.Updraft || UpdraftAvailable(index)) && NearEntry(foot, kind, index) && (kind != ColiseumDeviceKind.Rail || RailPoweredNow(index));
    }

    internal static bool UpdraftAvailable(int index) => index == 1 || index == 3;

    private static int NearestIndex(float bearing, float offset, int count) =>
        (Mathf.RoundToInt((bearing - offset) * count / 360f) + count) % count;

    private static bool NearEntry(Vector3 foot, ColiseumDeviceKind kind, int index)
    {
        Vector3 delta = foot - Entry(kind, index);
        return delta.x * delta.x + delta.z * delta.z <= CaptureRadius * CaptureRadius;
    }

    public static void Build(ColiseumGeometry geo)
    {
        if (geo.Root.TryGetComponent<ColiseumMobility>(out _)) return;
        var devices = geo.Root.gameObject.AddComponent<ColiseumMobility>();
        if (!geo.Visuals) return;
        devices.ready = geo.Material(ColiseumFinish.Cyan);
        devices.warning = geo.Material(ColiseumFinish.Amber);
        devices.dormant = geo.Material(ColiseumFinish.Metal);
        devices.chevrons = MakeRailLights();
        for (int i = 0; i < Count(ColiseumDeviceKind.Rail); i++)
            devices.BuildRail(geo, i);
        for (int i = 0; i < Count(ColiseumDeviceKind.JumpPad); i++)
            BuildIntake(geo, ColiseumDeviceKind.JumpPad, i);
        for (int i = 0; i < Count(ColiseumDeviceKind.Updraft); i++)
        {
            if (UpdraftAvailable(i)) BuildIntake(geo, ColiseumDeviceKind.Updraft, i);
            BuildIntake(geo, ColiseumDeviceKind.Drift, i);
            if (UpdraftAvailable(i)) BuildFieldMarkers(geo, ColiseumDeviceKind.Updraft, i);
            BuildFieldMarkers(geo, ColiseumDeviceKind.Drift, i);
        }
        devices.RefreshLights();
    }

    private void OnEnable() => Active = this;
    private void OnDisable() { if (Active == this) Active = null; }
    private void OnDestroy()
    {
        if (chevrons == null) return;
        if (Application.isPlaying) Destroy(chevrons);
        else DestroyImmediate(chevrons);
    }
    private void Update() { if (chevrons != null) RefreshLights(); }

    private void RefreshLights()
    {
        double clock = Clock();
        for (int index = 0; index < lamps.Length; index++)
        {
            double phase = RailPhase(index, clock);
            // Amber means power returns within one second. Cyan is boardable.
            Material visual = phase < RailOnSeconds ? ready : phase >= RailPeriod - 1d ? warning : dormant;
            if (lamps[index].sharedMaterial != visual) lamps[index].sharedMaterial = visual;
        }
    }

    private void BuildRail(ColiseumGeometry geo, int index)
    {
        float angle = RailAngle + 45f * index;
        var lights = new GameObject("Boost rail signals " + (index + 1));
        lights.transform.SetParent(geo.Root, false);
        lights.transform.localRotation = Quaternion.Euler(0, angle, 0);
        lights.AddComponent<MeshFilter>().sharedMesh = chevrons;
        var renderer = lights.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sharedMaterials = new[]{ready,dormant};
        lamps[index] = renderer;
    }

    private static Mesh MakeRailLights()
    {
        var vertices = new List<Vector3>();
        var indices = new List<int>();
        for (int cell = 0; cell < 9; cell++)
        {
            float bearing = (cell + 0.25f) * RailArc / 9f;
            var rotation = Quaternion.Euler(0, bearing, 0);
            Vector3 p = ColiseumGeometry.Polar(bearing, RailRadius, 5.07f);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 tip = p + rotation * Vector3.right * 0.96f;
                Vector3 tail = p + rotation * new Vector3(-0.3f, 0, side * 0.96f);
                Vector3 normal = Vector3.Cross(Vector3.up, (tip - tail).normalized) * 0.14f;
                int start = vertices.Count;
                vertices.Add(tail + normal); vertices.Add(tip + normal);
                vertices.Add(tip - normal); vertices.Add(tail - normal);
                indices.Add(start); indices.Add(start + 2); indices.Add(start + 1);
                indices.Add(start); indices.Add(start + 3); indices.Add(start + 2);
            }
        }
        var tracks = new List<int>();
        for (int segment = 0; segment < 12; segment++)
        for (int side = -1; side <= 1; side += 2)
        {
            float a = RailArc * segment / 12f, b = RailArc * (segment + 1) / 12f;
            float r = RailRadius + 1.28f * side;
            int start = vertices.Count;
            vertices.Add(ColiseumGeometry.Polar(a,r-.16f,5.028f));
            vertices.Add(ColiseumGeometry.Polar(a,r+.16f,5.028f));
            vertices.Add(ColiseumGeometry.Polar(b,r+.16f,5.028f));
            vertices.Add(ColiseumGeometry.Polar(b,r-.16f,5.028f));
            tracks.AddRange(new[]{start,start+1,start+2,start,start+2,start+3});
        }
        var mesh = new Mesh { name = "Clockwise boost chevrons" };
        mesh.SetVertices(vertices);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(indices, 0);
        mesh.SetTriangles(tracks, 1);
        mesh.RecalculateNormals();
        mesh.UploadMeshData(true);
        return mesh;
    }

    private static void BuildIntake(ColiseumGeometry geo, ColiseumDeviceKind kind, int index)
    {
        Vector3 start = Entry(kind, index), end = Exit(kind, index);
        Vector3 forward = Vector3.ProjectOnPlane(end - start, Vector3.up).normalized;
        Quaternion yaw = Quaternion.LookRotation(forward);
        ColiseumFinish color = kind == ColiseumDeviceKind.JumpPad ? ColiseumFinish.Amber : ColiseumFinish.Cyan;
        // Directional inlays and interrupted concentric stripes lie flush with the
        // existing floor. They introduce no lip that could snag a running capsule.
        int count = kind == ColiseumDeviceKind.Updraft ? 9 : 6;
        for (int i = 0; i < count; i++)
        {
            float a = i * 360f / count, b = (i + 0.84f) * 360f / count;
            Vector3 lift = start + Vector3.up * 0.035f;
            geo.Quad(lift + yaw * ColiseumGeometry.Polar(a, 1.72f, 0),
                lift + yaw * ColiseumGeometry.Polar(a, 2.08f, 0),
                lift + yaw * ColiseumGeometry.Polar(b, 2.08f, 0),
                lift + yaw * ColiseumGeometry.Polar(b, 1.72f, 0), color);
            if (kind == ColiseumDeviceKind.Updraft)
                geo.Tri(lift + yaw * ColiseumGeometry.Polar(a + 9f, 0.56f, 0),
                    lift + yaw * ColiseumGeometry.Polar(a, 1.5f, 0),
                    lift + yaw * ColiseumGeometry.Polar(a + 20f, 1.4f, 0), ColiseumFinish.Metal);
        }
        Vector3 basePoint = start + Vector3.up * 0.05f;
        geo.Tri(basePoint + yaw * new Vector3(-0.58f, 0, -0.53f), basePoint + forward * 1.18f,
            basePoint + yaw * new Vector3(0.58f, 0, -0.53f), color);
        // A paired bracket on the destination deck is visible from the takeoff plate.
        for (int side = -1; side <= 1; side += 2)
            geo.Box(end + yaw * new Vector3(2.9f * side, 0.04f, 0), new Vector3(0.22f, 0.06f, 2.3f), yaw, color);
    }

    private static void BuildFieldMarkers(ColiseumGeometry geo, ColiseumDeviceKind kind, int index)
    {
        int stations = kind == ColiseumDeviceKind.Updraft ? 12 : 6;
        for (int step = 1; step <= stations; step++)
        {
            float t = step / (float)(stations + 1);
            // The installed vanes describe the outer field envelope. Keep the
            // physical route inside it, clear of the visible and baked vanes.
            const float vaneEnvelopeRadius = 3.6f;
            Vector3 p = Sample(kind, index, t, vaneEnvelopeRadius);
            Vector3 travel = Sample(kind, index, t + 0.01f, vaneEnvelopeRadius) - p;
            Quaternion frame = Quaternion.LookRotation(travel);
            // Broken magnetic vanes indicate direction and scale without filling
            // the rider's view. The field carries the player, not the marker mesh.
            for (int side = -1; side <= 1; side += 2)
            {
                float twist = kind == ColiseumDeviceKind.Updraft ? 360f * t : 0f;
                Quaternion bank = frame * Quaternion.Euler(0, 0, twist);
                Vector3 rim = p + Vector3.up + bank * (Vector3.right * (side * 3.2f));
                geo.Box(rim, new Vector3(0.18f, 0.7f, 1.2f), bank, ColiseumFinish.Metal);
                geo.Box(rim - bank * (Vector3.right * (side * 0.13f)), new Vector3(0.1f, 0.45f, 0.9f),
                    bank, kind == ColiseumDeviceKind.Updraft ? ColiseumFinish.Cyan : ColiseumFinish.Gold);
            }
        }
    }
}
