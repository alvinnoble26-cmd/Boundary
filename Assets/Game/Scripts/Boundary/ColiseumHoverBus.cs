using System;
using System.Collections.Generic;
using UnityEngine;

// The phase is reconstructed from the existing transit epoch on every peer.
// Only the server carries real fighters. The cabins have no network identities.
[DefaultExecutionOrder(-1200)]
[DisallowMultipleComponent]
public sealed class ColiseumHoverBus : MonoBehaviour
{
    public const int OrbitalCarCount = 3;
    public const int ExpressCar = OrbitalCarCount;
    public const int ExpressCarCount = 5;
    public const int CarCount = OrbitalCarCount + ExpressCarCount;
    public const double ExpressDwellSeconds = 2.8d;
    private const double ExpressSpeedMultiplier = 1.5d;
    public const double ExpressTravelSeconds = 8d / ExpressSpeedMultiplier;
    public const double ExpressUpperArrival = ExpressDwellSeconds + ExpressTravelSeconds;
    public const double ExpressCycleSeconds = ExpressUpperArrival + ExpressDwellSeconds + 44d / ExpressSpeedMultiplier;
    // Start the line in service, with the coach already visible on the diagonal.
    public const double ExpressStartPhase = ExpressDwellSeconds + .45d * ExpressTravelSeconds;
    public const int StopCount = 8;
    public const float Radius = 119.8f;
    private const float RampFoot = 115f;
    public const float DeckY = -7f;
    public const float RoofHeight = 3.28f;
    public const float DwellSeconds = 2.5f;
    public const float TravelSeconds = 2.15f;
    public const float LapSeconds = StopCount * (TravelSeconds + DwellSeconds);
    private const float HalfLength = 8.6f;
    private const float RoofHalfWidth = 3.05f;
    private const float RoofHalfLength = 5.4f;
    private const float WindowZ = RoofHalfWidth - .12f;
    private const float WindowX = 3.68f;
    private const float WindowWidth = 2.4f;
    private const float HalfWidth = 3.55f;
    private const float NoseX = 11.85f;
    private const float RampHalfWidth = 1.95f;
    public static readonly Vector3 RampEntrance = new(10.95f, 0f, .82f);
    public static readonly Vector3 RampCrest = new(RoofHalfLength, RoofHeight, .82f);

    private readonly Rigidbody[] cars = new Rigidbody[CarCount];
    private readonly Pose[] current = new Pose[CarCount];
    private readonly Pose[] previous = new Pose[CarCount];
    private readonly Pose[] beforePrevious = new Pose[CarCount];
    private readonly List<Mesh> ownedMeshes = new List<Mesh>();
    private Material coachGlass;
    private uint epoch;
    private bool hasClock;
    private double lastPhysicsTime = double.NaN;

    public static ColiseumHoverBus Active { get; private set; }
    public double ElapsedSeconds { get; private set; }
    public Transform Car(int carIndex) => cars[carIndex].transform;

    public Vector3 PhysicsLocalPoint(int carIndex, Vector3 point)
    {
        var car = cars[carIndex];
        return Quaternion.Inverse(car.rotation) * (point - car.position);
    }

    internal Vector3 PhysicsWorldPoint(int index, Vector3 local) =>
        cars[index].position + cars[index].rotation * local;

    // Offset the clock, not the angle: all three coaches must stop on the same eight platforms.
    internal static double OrbitalPhase(int car, double seconds) =>
        (Math.Max(0d, seconds) + car * (double)LapSeconds / OrbitalCarCount) % LapSeconds;

    internal static double ExpressPhase(int car, double seconds) =>
        (Math.Max(0d, seconds) + ExpressStartPhase + (car - ExpressCar) * ExpressCycleSeconds / ExpressCarCount) % ExpressCycleSeconds;

    public static float AngleAt(int carIndex, double seconds)
    {
        double local = OrbitalPhase(carIndex, seconds);
        double leg = TravelSeconds + DwellSeconds;
        int stop = (int)(local / leg);
        float u = Mathf.Clamp01((float)((local - stop * leg - DwellSeconds) / TravelSeconds));
        float eased = u * u * (3f - 2f * u);
        return 22.5f + (stop + eased) * (360f / StopCount);
    }

    public static Vector3 DockPoint(int stop) =>
        ColiseumGeometry.Polar(22.5f + stop * (360f / StopCount), 115.6f, DeckY);


    // The collision bake contains trim from the original route. Its authored
    // coordinates are also the reference frame for the new level cabins.
    private static Vector3 OriginalTerminal(bool upper) =>
        upper ? new Vector3(-11f, ColiseumLandmarks.StationFloor, -114.2f) : new Vector3(-135f, 12.20f, -165f);

    private static readonly Vector3 ExpressHeading =
        Vector3.ProjectOnPlane(OriginalTerminal(true) - OriginalTerminal(false), Vector3.up).normalized;
    private static Quaternion ExpressYaw => Quaternion.LookRotation(ExpressSide);
    private static readonly Vector3 ExpressSide = Vector3.Cross(ExpressHeading, Vector3.up);

    private const float WalkHalfWidth = 1.9f;
    private const float BerthOffset = HalfWidth + .22f + WalkHalfWidth;
    private const float GuideHalfWidth = 3.28f;
    private const float PadStart = 10f;
    private const double ChargeSeconds = 1.65d;
    private const double LaunchPhase = ExpressUpperArrival + ExpressDwellSeconds;
    private const double BurstSeconds = .52d;

    private static readonly Vector3 RouteOffset = -ExpressSide * 4.8f - ExpressHeading * 2.5f;

    public static Vector3 ExpressTerminal(bool upper) =>
        OriginalTerminal(upper) + RouteOffset + (upper ? Vector3.zero : Vector3.up * 1.7f);

    public static Vector3 ExpressDock(bool upper) => ExpressTerminal(upper) + ExpressSide * BerthOffset;

    private static readonly float ExpressRun =
        Vector3.ProjectOnPlane(OriginalTerminal(true) - OriginalTerminal(false), Vector3.up).magnitude;
    private const float EntryGrade = 0.09f;
    private const float FinalGrade = 0.74f;
    private const float GradeTransition = 23f;

    private static Vector3 ExpressClearanceOffset(float t)
    {
        float approach = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.10f, .25f, t));
        float departure = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.56f, .37f, t));
        return -ExpressSide * (13.5f * approach * departure);
    }

    // Integrate a linear change in grade. This keeps the car below the entire
    // pedestrian span, then climbs to the upper concourse without a pitch discontinuity.
    private static Vector3 Grade(float fraction)
    {
        float t = Mathf.Clamp01(fraction), run = t * ExpressRun;
        Vector3 a = OriginalTerminal(false), b = OriginalTerminal(true);
        float middle = ExpressRun - (b.y - a.y - EntryGrade * ExpressRun) / (FinalGrade - EntryGrade);
        float within = run - (middle - 0.5f * GradeTransition);
        float bend = Mathf.Clamp(within, 0, GradeTransition);
        Vector3 point = Vector3.LerpUnclamped(a, b, t);
        point.y = a.y + EntryGrade * run + (FinalGrade - EntryGrade) *
            (bend * bend / (2f * GradeTransition) + Mathf.Max(0, within - GradeTransition));
        return point;
    }

    private static Vector3 OriginalWalk(float fraction)
    {
        float t = Mathf.Clamp01(fraction);
        Vector3 start = OriginalTerminal(false) + ExpressSide * 4.78f + ExpressHeading * 7f;
        Vector3 end = OriginalTerminal(true) + ExpressSide * 4.78f - ExpressHeading * 2.4f;
        Vector3 point = Vector3.LerpUnclamped(start, end, t);
        float recess = Mathf.Min(1f, Mathf.Min(t / 0.15f, (1f - t) / 0.4f));
        point.y = Grade(t).y - 1.5f * recess;
        point += ExpressClearanceOffset(t);
        // Keep the maintenance path flush where it crosses the outer pedestrian ring.
        float radius = new Vector2(point.x, point.z).magnitude;
        float crossing = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(199f, 193f, radius)) *
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(169f, 183f, radius));
        point.y = Mathf.Lerp(point.y, 11.97f, crossing);
        return point;
    }

    private static Vector3 OriginalGuide(float t)
    {
        Vector3 point = Grade(t) + ExpressClearanceOffset(t);
        // Only the lower undercarriage sits over the girder. A coach is level, so
        // allow extra stand-off under its nose where the guide climbs steeply.
        // This piece of guide is already under the nose while the coach center
        // is still downhill. Looking ahead gives zero clearance at the terminal.
        float rise = point.y-Grade(Mathf.Max(0,t-NoseX/ExpressRun)).y;
        point.y -= 1.22f + rise;
        return point;
    }

    // The lower deck passes over the promenade; the west bend stays outside
    // the tower on the middle ring. The coach follows the horizontal tangent while its deck stays level.
    public static Vector3 ExpressTrack(float fraction)
    {
        float t = Mathf.Clamp01(fraction);
        Vector3 point = Grade(t) + RouteOffset;
        point.y += 1.7f * (1f - Mathf.SmoothStep(0, 1, t / .48f));
        float outwards = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.12f, .29f, t));
        float back = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.38f, .76f, t));
        return point - ExpressSide * (12f * outwards * (1f - back));
    }

    public static Vector3 ExpressWalkPoint(float fraction)
    {
        float t = Mathf.Clamp01(fraction);
        float along = Mathf.Lerp(7f, ExpressRun - 2.4f, t);
        float u = along / ExpressRun;
        float bend = Mathf.SmoothStep(0, 1, (u-.52f)/.16f) * Mathf.SmoothStep(0, 1, (.94f-u)/.14f);
        Vector3 point = ExpressTrack(u) + ExpressSide * BerthOffset;
        // Ease into each landing with a level joint. The shoulder stays below
        // the level nose where the car cuts across the inside of a bend.
        float recess = Mathf.Min(1f, Mathf.Min(t / .14f, (1f - t) / .32f));
        point.y = ExpressTrack(t).y - 1.55f * recess - 1.8f * bend;
        return point;
    }

    private static Vector3 GuideHead(float t)
    {
        Vector3 point = ExpressTrack(t);
        point.y = ExpressTrack(t - NoseX / ExpressRun).y - 1.17f;
        return point;
    }

    public static Vector3 ExpressPoint(double seconds) => ExpressPoint(ExpressCar, seconds);

    public static Vector3 ExpressPoint(int car, double seconds) => ExpressPose(car, seconds, out _);

    private static Quaternion RailYaw(Vector3 tangent) =>
        Quaternion.LookRotation(Vector3.Cross(tangent, Vector3.up));

    private static Quaternion OrbitYaw(float u) =>
        RailYaw(ExpressOrbit(Mathf.Max(0, u-.001f)) - ExpressOrbit(Mathf.Min(1, u+.001f)));

    private static Vector3 ExpressPose(int car, double seconds, out Quaternion facing)
    {
        double phase = ExpressPhase(car, seconds);
        if (phase <= ExpressUpperArrival)
        {
            float progress = Mathf.SmoothStep(0, 1, (float)((phase - ExpressDwellSeconds) / ExpressTravelSeconds));
            facing = RailYaw(ExpressTrack(progress+.001f) - ExpressTrack(progress-.001f));
            return ExpressTrack(progress);
        }

        // Rise clear of the station, circle the skyline, then settle level at the west berth.
        float t = (float)((phase - ExpressUpperArrival - ExpressDwellSeconds) * ExpressSpeedMultiplier);
        Vector3 high = ExpressTerminal(true), low = ExpressTerminal(false);
        Vector3 departure = new Vector3(high.x, 65f, high.z);
        Vector3 arrival = new Vector3(low.x, 65f, low.z);
        if (t <= 3f)
        {
            // A short impulse off the charged plate, then brake into the overhead rails.
            // Turn in the open shaft, clear of the station. The long cabin axis is local X.
            facing = Quaternion.Slerp(ExpressYaw, OrbitYaw(0), Mathf.SmoothStep(0,1,(t-.8f)/2.2f));
            float uJump = t / 3f;
            float rise = 1f - (1f - uJump) * (1f - uJump) * (1f - uJump);
            return Vector3.Lerp(high, departure, rise);
        }
        if (t >= 40f)
        {
            facing = Quaternion.Slerp(OrbitYaw(1), ExpressYaw, Mathf.SmoothStep(0,1,(t-40f)/2f));
            return Vector3.Lerp(arrival, low, Mathf.SmoothStep(0, 1, (t - 40f) / 4f));
        }

        // Two seconds of acceleration and braking, with constant cruise speed between.
        float s = t - 3f;
        float u = (s < 2 ? s * s / 4 : s > 35 ? 35 - (37 - s) * (37 - s) / 4 : s - 1) / 35f;
        facing = OrbitYaw(u);
        return ExpressOrbit(u);
    }

    private static Vector3 ExpressOrbit(float u)
    {
        Vector3 high = ExpressTerminal(true), low = ExpressTerminal(false);
        float angle = Vector3.SignedAngle(new Vector3(high.x, 0, high.z), new Vector3(low.x, 0, low.z), Vector3.up);
        Vector3 radial = new Vector3(high.x, 0, high.z);
        float radius = Mathf.SmoothStep(radial.magnitude, 180f, u * 11f);
        radius = Mathf.SmoothStep(radius, new Vector2(low.x, low.z).magnitude, (u - .95f) * 20f);
        return Vector3.up * 65f + Quaternion.AngleAxis((360f + angle) * u, Vector3.up) * radial.normalized * radius;
    }

    public static void Build(ColiseumGeometry geo)
    {
        if (geo.Root.TryGetComponent<ColiseumHoverBus>(out _)) return;
        var bus = geo.Root.gameObject.AddComponent<ColiseumHoverBus>();
        Active = bus;
        for (int i = 0; i < StopCount; i++) BuildDock(geo, 22.5f + i * (360f / StopCount));
        geo.BuildStation(bus.BuildExpressLine);
        if (geo.RendersCity) bus.BuildCharger(geo);
        BuildGuideway(geo);
        BuildExpressRails(geo);
        for (int i = 0; i < CarCount; i++)
        {
            string name = i < ExpressCar ? "Hover-Bus " + (i + 1) :
                i == ExpressCar ? "Sphere express" : "Sphere express " + (i - ExpressCar + 1);
            Transform cabin = Child(geo.Root, name);
            var body = cabin.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.None;
            bus.cars[i] = body;
            bus.BuildCabin(cabin, geo, i);
        }
        bus.SetClock(0, 0d);
    }

    private static void BuildDock(ColiseumGeometry geo, float angle)
    {
        Quaternion yaw = Quaternion.Euler(0, angle, 0);
        const float threshold = 110.25f;
        Vector3 high = ColiseumGeometry.Polar(angle, threshold, -3f);
        Vector3 low = ColiseumGeometry.Polar(angle, RampFoot, DeckY);
        Vector3 slope = low - high;
        Quaternion incline = Quaternion.LookRotation(slope.normalized, Vector3.up);
        Vector3 rampMid = (high + low) * 0.5f;
        geo.Box(ColiseumGeometry.Polar(angle, threshold - 0.36f, -3.16f),
            new Vector3(9.2f, 0.38f, 0.72f), yaw, ColiseumFinish.Slate, true);
        geo.Box(rampMid - incline * Vector3.up * 0.18f, new Vector3(9.2f, 0.36f, slope.magnitude),
            incline, ColiseumFinish.Slate, true);
        const float outerLip = Radius - HalfWidth - 0.18f;
        Vector3 platform = ColiseumGeometry.Polar(angle, (RampFoot + outerLip) * 0.5f, DeckY);
        geo.Box(platform - Vector3.up * 0.18f, new Vector3(9.2f, 0.36f, outerLip - RampFoot),
            yaw, ColiseumFinish.Metal, true);
        if (!geo.Visuals) return;
        // The short fins flank the exit; its center stays completely open to the cabin.
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Vector3 side = yaw * new Vector3(4.31f * sign, 0, 0);
            geo.Beam(high + side + Vector3.up * 0.055f, low + side + Vector3.up * 0.055f, 0.10f, ColiseumFinish.Cyan);
            Vector3 fin = high + side - yaw * Vector3.forward;
            geo.Box(fin + Vector3.up * 1.1f, new Vector3(0.48f, 2.2f, 0.62f), yaw, ColiseumFinish.Obsidian);
            geo.Box(fin + Vector3.up * 1.24f, new Vector3(0.53f, 1.05f, 0.67f), yaw, ColiseumFinish.Cyan);
        }
        geo.Box(ColiseumGeometry.Polar(angle, outerLip - 0.16f, DeckY + 0.02f),
            new Vector3(8.6f, 0.04f, 0.18f), yaw, ColiseumFinish.Gold);
    }


    private static void ExcludeOldTrim(ColiseumGeometry geo)
    {
        static void Span(ColiseumGeometry g, Vector3 from, Vector3 to, float width,
            float thickness, ColiseumFinish finish)
        {
            Vector3 line = to - from;
            Quaternion pitch = Quaternion.LookRotation(line, Vector3.up);
            g.Box((from + to) * 0.5f - pitch * Vector3.up * (thickness * 0.5f),
                new Vector3(width, thickness, line.magnitude), pitch, finish);
        }

        // Retire the old trim from the shipped collision bake on both peers.
        // Reserve its batch positions so unrelated tower faces retain their IDs.
        geo.OmittingDetails = true;
        foreach (bool high in new[] { false, true })
            geo.Box(OriginalTerminal(high) + ExpressSide * 4.78f - ExpressSide * 1.68f + Vector3.up * .025f,
                new Vector3(13f, .05f, .14f), ExpressYaw, ColiseumFinish.Cyan);
        Vector3 lip = ExpressSide * 1.9f, down = Vector3.down * .7f;
        for (int i = 0; i < 48; i++)
        {
            Vector3 a = OriginalWalk(i / 48f), b = OriginalWalk((i + 1) / 48f);
            geo.Quad(a + lip, a + lip + down, b + lip + down, b + lip, ColiseumFinish.Edge);
            geo.Quad(a - lip, b - lip, b - lip + down, a - lip + down, ColiseumFinish.Edge);
        }
        static Vector3 ClearOuterPromenade(Vector3 point)
        {
            float radius = new Vector2(point.x, point.z).magnitude;
            float weight = Mathf.Min(Mathf.InverseLerp(199f, 193f, radius), Mathf.InverseLerp(174f, 184f, radius));
            point.y = Mathf.Lerp(point.y, Mathf.Min(point.y, 11.97f), weight);
            return point;
        }

        for (int strip = 0; strip < 40; strip++)
        {
            Vector3 a = OriginalGuide(strip / 40f), b = OriginalGuide((strip + 1) / 40f);
            // Sink the girder under the pedestrian crossing without moving the coach or the dock.
            a = ClearOuterPromenade(a);
            b = ClearOuterPromenade(b);

            Span(geo, a - Vector3.up * 1.1f, b - Vector3.up * 1.1f, 3.2f, 0.82f, ColiseumFinish.Edge);
            foreach (int side in BothSides)
            {
                Vector3 rim = ExpressSide * (side * 2.9f);
                Span(geo, a + rim + Vector3.up*.023f, b + rim + Vector3.up*.023f, 0.26f, 0.12f, ColiseumFinish.Edge);
                Span(geo, a + rim + Vector3.up * 0.055f, Vector3.Lerp(a,b,0.38f) + rim + Vector3.up * 0.055f,
                    0.095f, 0.05f, ColiseumFinish.Cyan);
            }
        }
        geo.OmittingDetails = false;
    }

    private void BuildExpressLine(ColiseumGeometry geo)
    {
        if (geo.Fracture) ExcludeOldTrim(geo);
        Vector3 low = ExpressDock(false), high = ExpressDock(true);
        Vector3 lip = ExpressSide * WalkHalfWidth;
        geo.FinishedPanel(low - Vector3.up * .22f, new Vector3(14f, .44f, WalkHalfWidth * 2),
            ExpressYaw, ColiseumFinish.Slate);
        Vector3 start = high - ExpressHeading * 2.4f;
        Vector3 left = start - lip, right = start + lip;
        // The last boarding tile ends 7.47 m past the dock centre.
        Vector3 end = high + ExpressHeading * 7.5f;
        geo.Quad(left, right, end + lip, end - lip, ColiseumFinish.Obsidian, true);
        geo.Quad(end - lip, end + lip, new Vector3(-15f, high.y, -107.95f),
            new Vector3(-2f, high.y, -107.95f), ColiseumFinish.Obsidian, true);

        Vector3 approach = low + lip + ExpressSide * 4.5f;
        approach.y = 12.08f;
        Vector3 run = low + lip - approach;
        Quaternion pitch = Quaternion.LookRotation(run, Vector3.up);
        geo.RampBox(approach + run * .5f - pitch * Vector3.up * .16f,
            new Vector3(9.6f, .32f, run.magnitude), pitch);

        // Adjacent strips share their entire end edge, including on a bend.
        // The guide and pedestrian shoulder have disjoint lateral intervals.
        void Strip(Vector3 a, Vector3 b, float width, float depth, ColiseumFinish finish)
        {
            Vector3 side = ExpressSide * width, drop = Vector3.down * depth;
            geo.Quad(a - side, a + side, b + side, b - side, finish, true);
            geo.Quad(a + side, a + side + drop, b + side + drop, b + side, ColiseumFinish.Edge, true);
            geo.Quad(a - side, b - side, b - side + drop, a - side + drop, ColiseumFinish.Edge, true);
            geo.Quad(a - side + drop, b - side + drop, b + side + drop, a + side + drop, ColiseumFinish.Edge, true);
        }

        var lights = geo.RendersCity ? new CoachMesh() : null;
        const int panels = 64;
        float limit = 1f - PadStart / ExpressRun;
        for (int i = 0; i < panels; i++)
        {
            float a = i / (float)panels, b = (i + 1) / (float)panels;
            Strip(ExpressWalkPoint(a), ExpressWalkPoint(b), WalkHalfWidth, .42f, ColiseumFinish.Obsidian);
            Vector3 from = GuideHead(a * limit), to = GuideHead(b * limit);
            Strip(from, to, GuideHalfWidth, .34f, ColiseumFinish.Slate);
            if (lights == null) continue;
            foreach (int side in BothSides)
            {
                Vector3 trim = ExpressSide * (side * (GuideHalfWidth - .18f)) + Vector3.up * .045f;
                lights.Beam(from + trim, Vector3.Lerp(from, to, .81f) + trim, .08f);
            }
        }
        if (lights != null) Attach(geo.Root, lights,
            geo.Material(ColiseumFinish.Cyan), "Express running lights");
        Vector3 pad = PadCenter;
        geo.FinishedPanel(pad - Vector3.up * .36f, new Vector3(PadStart * 2f, .72f, 7.1f),
            ExpressYaw, ColiseumFinish.Metal);
    }

    private static Vector3 PadCenter => GuideHead(1f - PadStart / ExpressRun) + ExpressHeading * PadStart;
    private Transform inductionWave, chargeColumns;
    private readonly MeshRenderer[] expressLights = new MeshRenderer[ExpressCarCount];
    private Material coilLight, runningLight;
    private int chargingCar = -1;
    private float liftGap;

    private void BuildCharger(ColiseumGeometry geo)
    {
        var pad = Child(transform, "Sphere induction platform");
        pad.SetLocalPositionAndRotation(PadCenter, ExpressYaw);
        liftGap = ExpressTerminal(true).y - PadCenter.y;
        var alloy = new Material(geo.Material(ColiseumFinish.Metal)) { name = "Induction ceramic alloy" };
        alloy.SetColor("_BaseColor", new Color32(35, 25, 61, 255));
        alloy.SetFloat("_ArmorSheen", .85f);
        coilLight = new Material(geo.Material(ColiseumFinish.Magenta)) { name = "Express charging coils" };
        var lifetime = geo.Root.GetComponent<ColiseumMeshLifetime>();
        lifetime.Own(alloy);
        lifetime.Own(coilLight);

        var tiles = new CoachMesh();
        var traces = new CoachMesh();
        var coils = new CoachMesh();
        for (int i = -4; i <= 4; i++)
        {
            tiles.Panel(new Vector3(i * 2.2f, .04f, 0), new Vector3(2.12f, .08f, 6.94f), .3f);
            foreach (int side in BothSides)
            {
                traces.Panel(new Vector3(i * 2.2f, .105f, side * 3.26f), new Vector3(1.77f, .05f, .11f));
                if (Mathf.Abs(i) >= 2)
                    coils.Beam(new Vector3(i * 2.2f, .14f, side * 2.6f),
                        new Vector3(i * 2.2f - Mathf.Sign(i) * 1.24f, .14f, 0), .15f);
            }
        }
        // The boarding apron repeats the circuit pattern at the passenger's feet.
        for (int i = 0; i < 6; i++)
        {
            float x = -1.57f + i * 1.65f;
            tiles.Panel(new Vector3(x, liftGap + .014f, BerthOffset), new Vector3(1.58f, .028f, 3.72f));
            coils.Panel(new Vector3(x, liftGap + .043f, BerthOffset - 1.63f), new Vector3(1.41f, .03f, .16f));
            foreach (int side in BothSides)
                traces.Beam(new Vector3(x + side * .52f, liftGap + .061f, BerthOffset + .55f),
                    new Vector3(x, liftGap + .061f, BerthOffset - .32f), .08f);
        }
        var wave = new CoachMesh();
        const int segments = 36;
        for (int i = 0; i < segments; i++)
        {
            float a = 2f * Mathf.PI * i / segments, b = 2f * Mathf.PI * (i + 1) / segments;
            Vector3 u = new(Mathf.Cos(a), 0, Mathf.Sin(a)), v = new(Mathf.Cos(b), 0, Mathf.Sin(b));
            Vector3 up = Vector3.up * .15f;
            coils.Beam(up + u * 2.87f, up + v * 2.87f, .16f);
            if (i % 6 != 0) traces.Beam(up + u * 2.38f, up + v * 2.38f, .085f);
            wave.Beam(u * 2.7f, v * 2.7f, .115f);
        }
        var columns = new CoachMesh();
        foreach (int side in BothSides)
        for (int i = -3; i <= 3; i++)
            columns.Panel(new Vector3(i * 2.58f, .5f, side * 3.39f), new Vector3(.095f, 1f, .095f));
        Attach(pad, tiles, alloy, "Capacitor plates");
        Attach(pad, traces, geo.Material(ColiseumFinish.Cyan), "Power feeds");
        Attach(pad, coils, coilLight, "Induction coils");
        inductionWave = Attach(pad, wave, coilLight, "Magnetic pulse");
        chargeColumns = Attach(pad, columns, coilLight, "Energy columns");
        runningLight = geo.Material(ColiseumFinish.Cyan);
    }

    private void UpdateCharger(double seconds)
    {
        // Evaluate the same epoch as the car so freezes and late observers see
        // the right part of the pulse without timers, RPCs or particle replay.
        int active = -1;
        double sinceLaunch = double.MaxValue;
        for (int i = ExpressCar; i < CarCount; i++)
        {
            double delta = ExpressPhase(i, seconds) - LaunchPhase;
            if (delta < -ChargeSeconds || delta >= BurstSeconds) continue;
            sinceLaunch = delta;
            active = i - ExpressCar;
            break;
        }
        // Echo the field on the cabin floor strips and ceiling for riders.
        if (active != chargingCar)
        {
            if (chargingCar >= 0) expressLights[chargingCar].sharedMaterial = runningLight;
            if (active >= 0) expressLights[active].sharedMaterial = coilLight;
            chargingCar = active;
        }
        bool visible = active >= 0;
        if (visible != chargeColumns.gameObject.activeSelf)
        {
            chargeColumns.gameObject.SetActive(visible);
            inductionWave.gameObject.SetActive(visible);
            if (!visible) coilLight.SetFloat("_Emission", .65f);
        }
        if (!visible) return;
        float charge = Mathf.Clamp01(1f + (float)(sinceLaunch / ChargeSeconds));
        float burst = Mathf.Clamp01((float)(sinceLaunch / BurstSeconds));
        float pulse = Mathf.Repeat(charge * (2 + 2 * charge), 1f);
        float power = charge * (1f - burst);
        coilLight.SetFloat("_Emission", .65f + power * (2.6f + .65f * Mathf.Cos(pulse * Mathf.PI * 2f)));
        float height = liftGap - 1.1f;
        chargeColumns.localScale = new Vector3(power, height * charge * charge + burst * 12f, power);
        inductionWave.localPosition = Vector3.up * (.3f + (sinceLaunch < 0 ? pulse * height : height + 14f * burst));
        float radius = (1f - burst) * (.82f + .36f * charge);
        inductionWave.localScale = new Vector3(2.45f * radius, 1f, radius);
    }

    private static readonly int[] BothSides = { -1, 1 };

    private static void BuildExpressRails(ColiseumGeometry geo)
    {
        // Trace the same curve as the coach. The lift shafts stay open for the deck and riders.
        const int segments = 240;
        Vector3 lastLeft = default, lastRight = default;
        for (int i = 0; i <= segments; i++)
        {
            float u = i / (float)segments;
            Vector3 center = ExpressOrbit(u) - Vector3.up * 1.35f;
            Vector3 tangent = ExpressOrbit(Mathf.Min(1f, u + .001f)) - ExpressOrbit(Mathf.Max(0f, u - .001f));
            Vector3 side = Vector3.Cross(tangent.normalized, Vector3.up) * 1.65f;
            Vector3 left = center - side, right = center + side;
            // Leave the full swept length of the coach clear during vertical travel.
            // Leave a gap through both shafts for the wider coaches.
            if (i > 0 && (i <= 5 || i > segments - 6))
            {
                geo.ReserveAlloyFaces(center, 5 * 12); // Two rails, two light strips and one tie.
            }
            else if (i > 0)
            {
                geo.RailBeam(lastLeft, left, .48f, ColiseumFinish.Slate);
                geo.RailBeam(lastRight, right, .48f, ColiseumFinish.Slate);
                Vector3 trim = Vector3.up * .25f;
                geo.RailBeam(lastLeft + trim, left + trim, .13f, ColiseumFinish.Magenta);
                geo.RailBeam(lastRight + trim, right + trim, .13f, ColiseumFinish.Cyan);
                geo.RailBeam(left, right, .21f, ColiseumFinish.Edge);
            }
            lastLeft = left;
            lastRight = right;
        }
        foreach (int end in BothSides)
        {
            Vector3 dock = ExpressTerminal(end > 0);
            foreach (int side in BothSides)
            {
                Vector3 shaft = dock + ExpressHeading * (side * 6f) - ExpressSide * 4.7f;
                // Flare the guideposts away from the rotating deck at the top of each lift.
                Vector3 top = shaft + Vector3.up * (63.25f - shaft.y) - ExpressSide * 9f;
                geo.RailBeam(shaft, top, .44f, ColiseumFinish.Slate);
                Vector3 trim = ExpressSide * .24f;
                geo.RailBeam(shaft + trim, top + trim, .14f, ColiseumFinish.Magenta);
            }
        }
    }

    private static void BuildGuideway(ColiseumGeometry geo)
    {
        const int segments = 144;
        for (int i = 0; i < segments; i++)
        {
            float a = 360f * i / segments;
            float b = 360f * (i + 1) / segments;
            foreach (float r in GuideRadii)
            {
                Vector3 from = ColiseumGeometry.Polar(a, r, DeckY - 1.36f);
                Vector3 to = ColiseumGeometry.Polar(b, r, DeckY - 1.36f);
                // The dark guide recedes behind the cars; the cyan markers still trace the orbit.
                Vector3 lap = (to - from).normalized * .025f;
                geo.GuideSegment(from-lap,to+lap);
                if (i % 3 == 0)
                    geo.Beam(from + Vector3.up * 0.23f, Vector3.Lerp(from, to, 0.6f) + Vector3.up * 0.23f, 0.09f, ColiseumFinish.Cyan);
            }
        }
    }

    private static readonly float[] GuideRadii = { Radius - 1.22f, Radius + 1.22f };

    private void BuildCabin(Transform cabin, ColiseumGeometry geo, int car)
    {
        var hull = geo.Visuals ? new CoachMesh() : null;
        var frame = geo.Visuals ? new CoachMesh() : null;
        var lamp = geo.Visuals ? new CoachMesh() : null;
        var gold = geo.Visuals ? new CoachMesh() : null;
        // Step up via the tapered front landing. Both long sides and the sightline
        // through the center stay open; the roof is an independent grounding surface.
        Surface(cabin, "Cabin deck", (NoseX - HalfLength) * 0.5f, 0, NoseX + HalfLength, HalfWidth * 2, 0.36f, hull);
        Surface(cabin, "Cabin roof", 0, RoofHeight, RoofHalfLength * 2, RoofHalfWidth * 2, 0.18f, hull);
        // The wider near flank of the deck leads to the foot of a 31-degree
        // ramp. A rider can run all the way onto the roof with ordinary stick input.
        Vector3 rampDirection = RampCrest - RampEntrance;
        Quaternion incline = Quaternion.LookRotation(rampDirection, Vector3.up);
        Transform ramp = Child(cabin, "Roof access ramp");
        Vector3 rampCenter = (RampEntrance + RampCrest) * 0.5f - incline * Vector3.up * 0.10f;
        ramp.SetLocalPositionAndRotation(rampCenter, incline);
        ramp.gameObject.layer = 3;
        Vector3 rampSize = new(RampHalfWidth * 2f, 0.20f, rampDirection.magnitude);
        ramp.gameObject.AddComponent<BoxCollider>().size = rampSize;
        if (geo.Visuals)
        {
            hull.OrientedPanel(rampCenter, incline, rampSize);
            foreach (int side in BothSides)
            {
                Vector3 lip = new Vector3(0, 0.033f, side * (RampHalfWidth - 0.10f));
                lamp.Beam(RampEntrance + lip, RampCrest + lip, 0.09f);
            }
        }
        // Exterior armor and the window bank are part of the moving compound.
        // All cars use the same geometry on a rendered or headless peer.
        void Support(string name,Vector3 center,Vector3 size)
        {
            var child=Child(cabin,name);
            child.localPosition=center;
            child.gameObject.layer=3;
            child.gameObject.AddComponent<BoxCollider>().size=size;
        }
        Support("Lower coach hull",new Vector3(0,-.48f,0),new Vector3(16.6f,.38f,6.5f));
        Support("Coach keel",new Vector3(0,-.75f,0),new Vector3(9.5f,.22f,3.28f));
        for(int side=-1;side<=1;side+=2)
            Support("Coach sill",new Vector3(0,-.2f,side*HalfWidth),new Vector3(16.65f,.38f,.10f));
        for(int bay=-1;bay<=1;bay+=2)
            Support("Side window",new Vector3(bay*WindowX,1.64f,WindowZ),new Vector3(WindowWidth,2.03f,.075f));
        Support("End window",new Vector3(-5.6f,1.70f,0),new Vector3(.085f,1.98f,5.64f));
        if (!geo.Visuals) return;
        hull.Panel(new Vector3(0, -0.48f, 0), new Vector3(16.6f, 0.38f, 6.5f), 0.9f);
        hull.Panel(new Vector3(0, -0.75f, 0), new Vector3(9.5f, 0.22f, 3.28f), 0.75f);
        for (int side = -1; side <= 1; side += 2)
        {
            float z = side * HalfWidth;
            // Match the reference coaches' bright cyan panels, with a dark rim and
            // mullions. These sit below the floor, outside the open passenger lane.
            frame.Panel(new Vector3(0, -0.20f, z), new Vector3(16.65f, 0.38f, 0.10f));
            for (int bay = -2; bay <= 2; bay++)
                lamp.Panel(new Vector3(bay * 3.06f, -0.17f, z + side * 0.08f),
                    new Vector3(2.74f, 0.27f, 0.08f));
            // The glowing clerestory frames a two-unit-tall, uninterrupted opening.
            for (int bay = -2; bay <= 2; bay++)
                lamp.Panel(new Vector3(bay * 2.04f, RoofHeight - 0.43f, side * (RoofHalfWidth - .08f)),
                    new Vector3(1.87f, 0.39f, 0.08f));
            lamp.Panel(new Vector3(0, RoofHeight - 0.08f, side * RoofHalfWidth), new Vector3(10.35f, 0.075f, 0.08f));
            for (int end = -1; end <= 1; end += 2)
            {
                frame.Beam(new Vector3(end * 6.85f, 0, side * RoofHalfWidth),
                    new Vector3(end * 5.27f, RoofHeight - 0.10f, side * WindowZ), 0.19f);
                gold.Panel(new Vector3(end * 6.7f, -0.12f, side * 1.86f), new Vector3(0.48f, 0.2f, 0.32f));
            }
        }
        // Keep the central boarding lane open on both sides. The two side windows
        // and the end window use the same geometry as the solid coach compound.
        var panes = new CoachMesh();
        for (int bay = -1; bay <= 1; bay+=2)
        {
            float x = WindowX * bay;
            const float z = WindowZ;
            panes.Panel(new Vector3(x, 1.64f, z), new Vector3(WindowWidth, 2.03f, 0.075f));
            for (int edge = -1; edge <= 1; edge += 2)
                frame.Panel(new Vector3(x + edge * 1.24f, 1.67f, z - 0.02f),
                    new Vector3(0.11f, 2.30f, 0.16f));
            lamp.Panel(new Vector3(x, 0.57f, z - 0.03f), new Vector3(2.43f, 0.11f, 0.15f));
            lamp.Panel(new Vector3(x - 1.075f, 1.64f, z - 0.07f), new Vector3(0.045f, 1.97f, 0.06f));
        }
        // A short bank of end glass still leaves both boarding flanks fully open.
        panes.Panel(new Vector3(-5.6f, 1.70f, 0f), new Vector3(0.085f, 1.98f, 5.64f));
        frame.Panel(new Vector3(-5.6f, 1.68f, 0), new Vector3(0.18f, 2.13f, 0.16f));
        for (int stripe = -1; stripe <= 1; stripe += 2)
        {
            lamp.Panel(new Vector3(0, -0.39f, stripe * (HalfWidth + .06f)), new Vector3(16.1f, 0.12f, 0.10f));
            lamp.Panel(new Vector3(0, 0.014f, stripe * 1.42f), new Vector3(9.1f, 0.026f, 0.17f));
        }
        if (!coachGlass)
        {
            coachGlass = new Material(geo.Material(ColiseumFinish.Glass)) { name = "Cyan coach glazing" };
            // Treat the panel center as a transmissive tint. The separate mullion,
            // shoulder and overhead lights carry the coach's long-range silhouette.
            coachGlass.SetColor("_BaseColor", new Color(0.11f, 0.31f, 0.65f));
            coachGlass.SetFloat("_Emission", 0.39f);
            coachGlass.SetFloat("_Glass", 1f);
        }
        Attach(cabin, panes, coachGlass, "Inscribed cyan glazing");
        Attach(cabin, hull, geo.Material(ColiseumFinish.Slate), "Armored hull");
        Attach(cabin, frame, geo.Material(ColiseumFinish.Obsidian), "Window framing");
        Transform lights = Attach(cabin, lamp, geo.Material(ColiseumFinish.Cyan), "Cabin lighting");
        if (car >= ExpressCar) expressLights[car - ExpressCar] = lights.GetComponent<MeshRenderer>();
        int service = car % OrbitalCarCount;
        var marker = service == 0 ? ColiseumFinish.Gold : service == 1 ? ColiseumFinish.Magenta : ColiseumFinish.Violet;
        Attach(cabin, gold, geo.Material(marker), "Marker lights");
    }

    private static void Surface(Transform cabin, string name, float x, float top, float length, float width,
        float thickness, CoachMesh skin)
    {
        Vector3 center = new Vector3(x, top - thickness * 0.5f, 0);
        Vector3 size = new Vector3(length, thickness, width);
        Transform part = Child(cabin, name);
        part.localPosition = center;
        part.gameObject.layer = 3;
        // The edge of a thin stair or canopy is not a wall-run surface.
        // Tagging it Wall lets the air motor cancel a roof jump on slight contact.
        part.gameObject.AddComponent<BoxCollider>().size = size;
        skin?.Panel(center, size, 0.28f);
    }

    private Transform Attach(Transform root, CoachMesh skin, Material finish, string name)
    {
        var child = Child(root, name).gameObject;
        Mesh mesh = skin.Make(name);
        ownedMeshes.Add(mesh);
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = child.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = finish;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return child.transform;
    }

    private static Transform Child(Transform parent, string name)
    {
        var child = new GameObject(name).transform;
        child.SetParent(parent, false);
        return child;
    }

    private readonly AudioSource[] motors = new AudioSource[CarCount];
    private readonly AudioSource[] induction = new AudioSource[CarCount];
    private readonly bool[] underway = new bool[CarCount];
    private readonly float[] thrust = new float[CarCount];
    private float motorStepSeconds;

    private void LateUpdate()
    {
        var listener = BoundaryHUD.Listener;
        bool audible = listener && !listener.Respawning && hasClock && Time.timeScale > 0 && SfxManager.Audible;
        float blend = 1f - Mathf.Exp(-10f * Time.deltaTime);
        for (int i = 0; i < CarCount; i++)
        {
            if (!cars[i]) continue;
            var pos = current[i].position;
            if (!audible || (listener.transform.position - pos).sqrMagnitude >= 48 * 48)
            {
                if (motors[i] && motors[i].isPlaying) motors[i].Stop();
                if (induction[i] && induction[i].isPlaying) induction[i].Stop();
                continue;
            }

            bool express = i >= ExpressCar;
            bool playing = motors[i] && motors[i].isPlaying;
            // Use the same clock as the car. A held tick or a clock reset isn't a stop.
            if (motorStepSeconds > 0f)
            {
                float speed = Vector3.Distance(pos, previous[i].position) / motorStepSeconds;
                float load = Mathf.Clamp01(speed / (express ? 40f : 33f));
                thrust[i] = playing ? Mathf.Lerp(thrust[i], load, blend) : load;
            }
            // Start braking just before the berth. The express also slows at altitude.
            const double brakeLead = .35d;
            double phase = express ? ExpressPhase(i, ElapsedSeconds) :
                OrbitalPhase(i, ElapsedSeconds) % (DwellSeconds + TravelSeconds);
            bool moving = express
                ? (phase >= ExpressDwellSeconds && phase < ExpressUpperArrival - brakeLead) ||
                  (phase >= LaunchPhase && phase < ExpressCycleSeconds - brakeLead)
                : phase >= DwellSeconds && phase < DwellSeconds + TravelSeconds - brakeLead;
            // Only the upper terminal uses the induction plate. Follow the bus up
            // and seek into the pulse when the listener approaches mid-charge.
            double sinceLaunch = phase - LaunchPhase;
            if (express && sinceLaunch >= -ChargeSeconds && sinceLaunch < BurstSeconds)
            {
                bool charging = sinceLaunch < 0;
                SfxManager.PlayInduction(ref induction[i], cars[i].transform,
                    charging ? Fx.InductionCharge : Fx.InductionLift,
                    (float)(charging ? sinceLaunch + ChargeSeconds : sinceLaunch));
            }
            else if (induction[i] && induction[i].isPlaying) induction[i].Stop();
            if (playing && motorStepSeconds > 0f && moving != underway[i] &&
                !(express && moving && phase >= LaunchPhase))
                SfxManager.At(moving ? Fx.Depart : Fx.Dock, pos, .21f, 40);
            underway[i] = moving;
            SfxManager.Sustain(ref motors[i], cars[i].transform, express ? Fx.ExpressLoop : Fx.CoachLoop,
                Mathf.Lerp(.043f, .155f, thrust[i]), 48, Mathf.Lerp(.83f, express ? 1.16f : 1.09f, thrust[i]));
        }
    }

    private void FixedUpdate() => PreparePhysicsStep();

    // PurrNet's NetworkIdentity (inherited by fighters) executes at -1000.
    // Sample once before either fighter reads support. If an importer overrides
    // script ordering, the fighter explicitly requests the same fixed-step pose.
    internal void PreparePhysicsStep()
    {
        double fixedTime = Time.fixedTimeAsDouble;
        if (fixedTime == lastPhysicsTime) return;
        lastPhysicsTime = fixedTime;
        var match = BoundaryMatchController.Instance;
        if (match != null && match.TryGetTransitTime(out uint departure, out double time))
            SetClock(departure, time);
        else if (match != null && GameManager.I != null && GameManager.I.IsPlayground)
            // A local practice host can ride even if its dummy has not started a round.
            SetClock(0, match.NetworkTime);
        else if (hasClock)
        {
            SetClock(0, 0);
            hasClock = false;
        }
    }

    private void SetClock(uint departure, double time)
    {
        bool continuous = hasClock && epoch == departure && time >= ElapsedSeconds && time - ElapsedSeconds <= 0.25d;
        motorStepSeconds = continuous ? (float)(time - ElapsedSeconds) : 0f;
        for (int i = 0; i < CarCount; i++)
        {
            bool express = i >= ExpressCar;
            float angle = express ? 0f : AngleAt(i, time);
            Quaternion facing = Quaternion.Euler(0, angle, 0);
            Vector3 center = express ? ExpressPose(i, time, out facing) : ColiseumGeometry.Polar(angle, Radius, DeckY);
            Pose next = new Pose(transform.TransformPoint(center), transform.rotation * facing);
            beforePrevious[i] = continuous ? previous[i] : next;
            previous[i] = continuous ? current[i] : next;
            current[i] = next;
            // The passenger motor applies the express displacement itself. Put its
            // deck at the destination before the motor runs so PhysX cannot push
            // passengers a second time during fast turns or vertical travel.
            if (continuous && Application.isPlaying && express)
            {
                cars[i].position = next.position;
                cars[i].rotation = next.rotation;
            }
            else if (continuous && Application.isPlaying)
            {
                cars[i].MovePosition(next.position);
                cars[i].MoveRotation(next.rotation);
            }
            else
            {
                // Initial placement and epoch changes are discontinuities.
                cars[i].transform.SetPositionAndRotation(next.position,next.rotation);
                cars[i].position = next.position;
                cars[i].rotation = next.rotation;
            }
        }
        epoch = departure;
        ElapsedSeconds = time;
        if (chargeColumns) UpdateCharger(time);
        hasClock = true;
    }

    public static bool Supports(Vector3 point) => TrySurface(point, out _);

    // A capsule running over the platform lip can still be a few centimetres
    // above the deck when the player releases the stick. The stop request is
    // local to this coach; normal deck contact is still required to brake.
    internal int DeckBelowBoardingFeet(Vector3 feet)
    {
        for (int car = 0; car < CarCount; car++)
        {
            Vector3 p = PhysicsLocalPoint(car, feet);
            if (p.y >= -0.15f && p.y <= 0.35f && TrySurface(new Vector3(p.x, 0, p.z), out _))
                return car;
        }
        return -1;
    }

    internal bool HasBoardingDeckContact(int car, Vector3 feet, LayerMask ground)
    {
        // Use the same 18 cm foot-contact envelope as the moving deck support solver.
        // Static station flooring under an overlapping coach cannot accept this brake.
        return Physics.Raycast(feet + Vector3.up * 0.04f, Vector3.down, out var hit, 0.22f,
            ground, QueryTriggerInteraction.Ignore) && hit.rigidbody == cars[car] && hit.normal.y > 0.7f;
    }

    private static bool TrySurface(Vector3 p, out float soleY)
    {
        soleY = 0;
        bool Over(float y) => p.y >= y - 0.15f && p.y <= y + 0.18f;
        if (Mathf.Abs(p.x) <= RoofHalfLength + .025f && Mathf.Abs(p.z) <= RoofHalfWidth + .025f && Over(RoofHeight))
        {
            soleY = RoofHeight;
            return true;
        }
        if (p.x >= RampCrest.x - 0.04f && p.x <= RampEntrance.x + 0.04f &&
            Mathf.Abs(p.z - RampEntrance.z) <= RampHalfWidth + 0.025f)
        {
            float rampY = RoofHeight * Mathf.Clamp01((RampEntrance.x - p.x) / (RampEntrance.x - RampCrest.x));
            if (p.y >= rampY - 0.15f && p.y <= rampY + 0.24f)
            {
                // A rounded capsule touching this 31-degree plane has its bound
                // slightly higher than the plane at the centre of the capsule.
                soleY = rampY + 0.065f;
                return true;
            }
        }
        return p.x >= -HalfLength - 0.025f && p.x <= NoseX + 0.025f &&
            Mathf.Abs(p.z) <= HalfWidth + 0.025f && Over(0);
    }

    // During a jump that originated on this coach, controls act in the moving
    // frame while the player is above its footprint. Crossing an open side or
    // rising beyond an ordinary jump immediately leaves the local frame.
    internal bool TryCabinAirStep(int car, Vector3 feet, out Vector3 delta)
    {
        delta = Vector3.zero;
        if (!hasClock || car < 0 || car >= CarCount) return false;
        Vector3 local = Quaternion.Inverse(previous[car].rotation) * (feet - previous[car].position);
        if ((local.x < -HalfLength - 0.45f || local.x > NoseX + 0.45f) || Mathf.Abs(local.z) > HalfWidth + 0.45f
            || local.y < -0.12f || local.y > RoofHeight + 4.15f) return false;
        delta = current[car].position + current[car].rotation * local - feet;
        return true;
    }

    internal bool TryRestingStep(int car, Vector3 feet, bool acquire, ref Vector3 anchor, out Vector3 step)
    {
        step = Vector3.zero;
        if (!hasClock || car < 0 || car >= CarCount) return false;
        Vector3 local = Quaternion.Inverse(previous[car].rotation) * (feet - previous[car].position);
        if (acquire)
        {
            if (!TrySurface(local, out float surfaceY)) return false;
            anchor = local;
            // The wider support tolerance catches a crossing sole at speed. Storing
            // that sample vertically would pin a landed jumper just above the roof
            // and beyond the player motor's grounded-check distance.
            anchor.y = surfaceY + 0.005f;
        }
        Vector3 last = previous[car].position + previous[car].rotation * anchor;
        Vector3 target = current[car].position + current[car].rotation * anchor;
        if ((feet - last).sqrMagnitude > 0.70f * 0.70f)
        {
            // The network clock advances once per rendered Update. After a hitch,
            // several Unity fixed steps can share a timestamp and one movement
            // interval can be larger than a capsule. Only accept a discrepancy on
            // the actual swept path of this anchor, never a sideways teleport.
            Vector3 earlier = beforePrevious[car].position + beforePrevious[car].rotation * anchor;
            if (!OnLastStep(feet, earlier, last) && !OnLastStep(feet, last, target)) return false;
        }
        step = target - feet;
        return true;
    }

    private static bool OnLastStep(Vector3 feet, Vector3 from, Vector3 to)
    {
        Vector3 travel = to - from;
        float length2 = travel.sqrMagnitude;
        if (length2 < 0.000001f) return false;
        Vector3 closest = from + travel * Mathf.Clamp01(Vector3.Dot(feet - from, travel) / length2);
        return (feet - closest).sqrMagnitude < 0.30f * 0.30f;
    }

    internal int SupportAndStep(Vector3 feet, out Vector3 step)
    {
        step = Vector3.zero;
        if (!hasClock) return -1;
        for (int i = 0; i < CarCount; i++)
        {
            Vector3 local = Quaternion.Inverse(previous[i].rotation) * (feet - previous[i].position);
            if (Supports(local))
            {
                step = current[i].position + current[i].rotation * local - feet;
                return i;
            }
            if (Supports(Quaternion.Inverse(current[i].rotation) * (feet - current[i].position))) return i;
        }
        return -1;
    }


    // Each moving coach is four draws. UVs are local to each face so the coliseum
    // material can ink its silhouette at a constant screen width on mobile.
    internal sealed class CoachMesh
    {
        private readonly List<Vector3> vertices = new();
        private readonly List<Vector2> faceUv = new();
        private readonly List<int> indices = new();

        public void Beam(Vector3 start, Vector3 end, float width)
        {
            Vector3 along = end - start;
            BuildPanel(Matrix4x4.TRS((start + end) * 0.5f, Quaternion.FromToRotation(Vector3.up, along), Vector3.one),
                new Vector3(width, along.magnitude, width), width * 0.12f);
        }

        public void OrientedPanel(Vector3 center, Quaternion rotation, Vector3 size) =>
            BuildPanel(Matrix4x4.TRS(center, rotation, Vector3.one), size, 0.16f);

        public void Panel(Vector3 center, Vector3 size, float bevel = 0.19f) =>
            BuildPanel(Matrix4x4.Translate(center), size, bevel);

        private void BuildPanel(Matrix4x4 pose, Vector3 size, float bevel)
        {
            float x = size.x * 0.5f, z = size.z * 0.5f, y = size.y * 0.5f;
            float cut = Mathf.Min(bevel, 0.3f * Mathf.Min(x, z));
            var corners = new Vector3[]
            {
                new(-x + cut,0,-z), new(x - cut,0,-z), new(x,0,-z + cut), new(x,0,z - cut),
                new(x - cut,0,z), new(-x + cut,0,z), new(-x,0,z - cut), new(-x,0,-z + cut)
            };
            Vector3 up = Vector3.up * y;
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 a = corners[i], b = corners[(i + 1) % corners.Length];
                Quad(pose, b-up, a-up, a+up, b+up);
            }
            for (int sign = -1; sign <= 1; sign += 2)
            {
                void Strip(float z0, float z1, float x0, float x1)
                {
                    float sy = sign*y;
                    Vector3 a = new(-x0, sy, z0), b = new(-x1, sy, z1);
                    Vector3 c = new(x1, sy, z1), d = new(x0, sy, z0);
                    if (sign > 0) Quad(pose, a,b,c,d);
                    else Quad(pose, d,c,b,a);
                }
                Strip(-z, -z+cut, x-cut, x);
                Strip(-z+cut, z-cut, x, x);
                Strip(z-cut, z, x, x-cut);
            }
        }

        private void Quad(Matrix4x4 pose, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int start = vertices.Count;
            vertices.Add(pose.MultiplyPoint3x4(a));
            vertices.Add(pose.MultiplyPoint3x4(b));
            vertices.Add(pose.MultiplyPoint3x4(c));
            vertices.Add(pose.MultiplyPoint3x4(d));
            faceUv.Add(Vector2.zero); faceUv.Add(Vector2.right);
            faceUv.Add(Vector2.one); faceUv.Add(Vector2.up);
            indices.Add(start); indices.Add(start+1); indices.Add(start+2);
            indices.Add(start); indices.Add(start+2); indices.Add(start+3);
        }

        public Mesh Make(string name, bool keepReadable = false)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, faceUv);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            if (!keepReadable) mesh.UploadMeshData(true);
            return mesh;
        }
    }

    private void OnDestroy()
    {
        if (coachGlass) ColiseumMeshLifetime.Release(coachGlass);
        if (Active == this) Active = null;
        foreach (Mesh mesh in ownedMeshes)
        {
            if (Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
        }
    }
}
