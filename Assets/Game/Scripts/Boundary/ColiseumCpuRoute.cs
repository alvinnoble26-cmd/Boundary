using System.Collections.Generic;
using UnityEngine;

/// <summary>The CPU follows the same promenade chords, bridge ramps and station walkway that support players.</summary>
public static class ColiseumCpuRoute
{
    private const int RingPoints = 32;
    private static readonly List<Vector3> Points = new();
    private static readonly List<Edge> Edges = new();
    private static readonly float[] Distances;
    private static readonly int[] FirstHop;

    private readonly struct Edge
    {
        internal readonly int a, b;
        internal readonly Vector3 delta, metric;
        internal readonly float squared, length;

        internal Edge(int a, int b)
        {
            this.a = a;
            this.b = b;
            delta = Points[b] - Points[a];
            length = delta.magnitude;
            // Separate stacked switchback flights in the nearest-deck search.
            metric = delta;
            metric.y *= 2.5f;
            squared = metric.sqrMagnitude;
        }

        internal Vector3 At(float progress) => Points[a] + delta * progress;
    }

    private readonly struct Anchor
    {
        internal readonly int edge;
        internal readonly float progress;
        internal Anchor(int edge, float progress) { this.edge = edge; this.progress = progress; }
    }

    static ColiseumCpuRoute()
    {
        int[,] rings = new int[3, RingPoints];
        for (int tier = 0; tier < 3; tier++)
        {
            float radius = tier == 0 ? 101f : tier == 1 ? 144f : 187f;
            float y = tier == 0 ? -3f : tier == 1 ? 5f : 12f;
            for (int i = 0; i < RingPoints; i++)
                rings[tier, i] = Add(ColiseumGeometry.Polar(i * 360f / RingPoints, radius, y));
            for (int i = 0; i < RingPoints; i++)
                Link(rings[tier, i], rings[tier, (i + 1) % RingPoints]);
        }
        for (int i = 0; i < ColiseumTerraces.SpokeCount; i++)
        {
            float angle = i * 45f;
            int ringIndex = i * 4;
            int start = Add(ColiseumGeometry.Polar(angle, 55f, -10f));
            int toe = Extend(start, ColiseumGeometry.Polar(angle, 61f, -10f));
            Link(Extend(toe, ColiseumGeometry.Polar(angle, 92.24f, -3f)), rings[0, ringIndex]);
            int launch = Extend(rings[0, ringIndex], ColiseumGeometry.Polar(angle, 109.88f, -3f));
            int elbow = Extend(launch, ColiseumGeometry.Polar(angle, 117f, 0.7f));
            Link(Extend(elbow, ColiseumGeometry.Polar(angle, 136.2f, 5f)), rings[1, ringIndex]);
            int upper = Extend(rings[1, ringIndex], ColiseumGeometry.Polar(angle, 151.88f, 5f));
            Link(Extend(upper, ColiseumGeometry.Polar(angle, 182.22f, 12f)), rings[2, ringIndex]);
            int threshold = Extend(rings[0, ringIndex + 2], ColiseumGeometry.Polar(angle + 22.5f, 110.25f, -3f));
            Extend(threshold, ColiseumHoverBus.DockPoint(i));
        }

        int innerGate = AddInnerLift(rings);
        int outerGate = Add(ColiseumSkybridge.OuterGate);


        Vector3 station = ColiseumLandmarks.Station;
        station.y = ColiseumLandmarks.StationFloor;
        int hub = Add(station);
        // Split the bridge at each physical station walkway so a runner on
        // the deck can turn into the station without descending a staircase.
        Vector3 innerDeck = ColiseumSkybridge.DeckEnd(true);
        Vector3 outerDeck = ColiseumSkybridge.DeckEnd(false);
        Vector3 axis = (outerDeck - innerDeck).normalized;
        int bridge = Extend(innerGate, innerDeck);
        foreach (Vector3[] walkway in ColiseumLandmarks.SkybridgeConnectors())
        {
            Vector3 junction = innerDeck + axis * Vector3.Dot(walkway[0] - innerDeck, axis);
            bridge = Extend(bridge, junction);
            int path = bridge;
            foreach (Vector3 point in walkway) path = Extend(path, point);
            // Exit along the level threshold before turning through the portal.
            Vector3 end = walkway[walkway.Length - 1];
            Vector3 threshold = end.x < 0 ? new Vector3(end.x, end.y, station.z) : new Vector3(station.x, end.y, end.z);
            Link(Extend(path, threshold), hub);
        }
        Link(Extend(bridge, outerDeck), outerGate);
        int landing = hub;
        for (int i = 0; i < ColiseumLandmarks.ReturnWalkCount; i++)
            landing = Extend(landing, ColiseumLandmarks.ReturnWalkPoint(i));
        Link(landing, NearestRing(rings, 2, Points[landing]));
        foreach (Vector3[] approach in ColiseumLandmarks.AdditionalApproaches)
        {
            int path = hub;
            foreach (Vector3 point in approach)
                path = Extend(path, point);
            float elevation = Points[path].y;
            int tier = elevation < 1f ? 0 : elevation < 9f ? 1 : 2;
            Link(path, NearestRing(rings, tier, Points[path]));
        }
        foreach (Vector3[] gallery in ColiseumLandmarks.StationGalleries)
        {
            int path = Points.IndexOf(gallery[0]);
            for (int i = 1; i < gallery.Length; i++)
                path = Extend(path, gallery[i]);
            int tier = Points[path].y < 1f ? 0 : 2;
            Link(path, NearestRing(rings, tier, Points[path]));
        }
        // The upper terminal opens onto the sphere through a side-loading apron.
        int portal = Extend(hub, new Vector3(0.4f, ColiseumLandmarks.StationFloor, -103.8f));
        Vector3 terminalHeading = Vector3.ProjectOnPlane(
            ColiseumHoverBus.ExpressTerminal(true) - ColiseumHoverBus.ExpressTerminal(false), Vector3.up).normalized;
        int highApproach = Extend(portal, ColiseumHoverBus.ExpressDock(true) + terminalHeading * 10f);
        int highDock = Extend(highApproach, ColiseumHoverBus.ExpressDock(true));
        int lowDock = Add(ColiseumHoverBus.ExpressDock(false));
        Link(lowDock, NearestRing(rings, 2, Points[lowDock]));
        int catwalk = lowDock;
        for (int i = 0; i <= 16; i++)
            catwalk = Extend(catwalk, ColiseumHoverBus.ExpressWalkPoint(i / 16f));
        Link(catwalk, highDock);

        // These immutable shortest-path tables are built once. Route queries allocate
        // nothing and can switch goals immediately as the opponent crosses a junction.
        int n = Points.Count;
        Distances = new float[n * n];
        FirstHop = new int[n * n];
        for (int a = 0; a < n; a++)
        for (int b = 0; b < n; b++)
        {
            Distances[a*n+b] = a == b ? 0 : float.PositiveInfinity;
            FirstHop[a*n+b] = b;
        }
        foreach (Edge e in Edges)
        {
            Distances[e.a*n+e.b] = e.length;
            Distances[e.b*n+e.a] = e.length;
        }
        for (int via = 0; via < n; via++)
        for (int a = 0; a < n; a++)
        {
            int row = a*n, through = via*n;
            float from = Distances[row+via];
            if (float.IsPositiveInfinity(from)) continue;
            for (int b = 0; b < n; b++)
            {
                float span = from + Distances[through+b];
                if (span >= Distances[row+b]) continue;
                Distances[row+b] = span;
                FirstHop[row+b] = FirstHop[row+via];
            }
        }
    }

    private static int NearestRing(int[,] rings, int tier, Vector3 point)
    {
        float angle = Mathf.Repeat(Mathf.Atan2(point.x, point.z) * Mathf.Rad2Deg, 360f);
        return rings[tier, Mathf.RoundToInt(angle * RingPoints / 360f) % RingPoints];
    }

    private static int AddInnerLift(int[,] rings)
    {
        int gate = Add(ColiseumSkybridge.InnerGate);
        int top = Extend(gate, ColiseumSkybridge.LiftStop(true, true));
        int bottom = Extend(top, ColiseumSkybridge.LiftStop(true, false));
        int lobby = Extend(bottom, ColiseumSkybridge.Lobby(true));
        Link(lobby, NearestRing(rings, 0, Points[lobby]));
        return gate;
    }

    private static int Add(Vector3 p)
    {
        Points.Add(p);
        return Points.Count - 1;
    }

    private static void Link(int a, int b) => Edges.Add(new Edge(a, b));

    private static int Extend(int from, Vector3 p)
    {
        int to = Add(p);
        Link(from, to);
        return to;
    }

    private static Anchor Nearest(Vector3 foot)
    {
        int nearest = 0;
        float progress = 0, best = float.PositiveInfinity;
        for (int i = 0; i < Edges.Count; i++)
        {
            Edge e = Edges[i];
            Vector3 offset = foot - Points[e.a];
            offset.y *= 2.5f;
            float t = Mathf.Clamp01(Vector3.Dot(offset, e.metric) / e.squared);
            float distance = (offset - e.metric * t).sqrMagnitude;
            if (distance >= best) continue;
            nearest = i;
            progress = t;
            best = distance;
        }
        return new Anchor(nearest, progress);
    }

    private static bool StationGoal(Vector3 goal) =>
        Mathf.Abs(goal.y - ColiseumLandmarks.StationFloor) < 5f &&
        (goal - ColiseumLandmarks.Station).sqrMagnitude < 34f * 34f;

    internal static bool TurningOntoEastRamp(Vector3 foot, Vector3 goal)
    {
        var ramp = ColiseumLandmarks.AdditionalApproaches[0];
        return StationGoal(goal) && (foot - ramp[ramp.Length - 1]).sqrMagnitude < 49f;
    }

    public static Vector3 NextDeckPoint(Vector3 foot, Vector3 goal)
    {
        // The west connector joins the high span. Once on its
        // deck, commit uphill instead of alternately aiming back at the seam.
        var inner = ColiseumSkybridge.DeckEnd(true);
        if (goal.x < inner.x && goal.y > inner.y)
        {
            var outer = ColiseumSkybridge.DeckEnd(false);
            var turn = Vector3.Lerp(inner, outer, ColiseumLandmarks.WestJunctionFraction);
            if ((foot - turn).sqrMagnitude < 16f && Mathf.Abs(foot.y - turn.y) < .6f)
            {
                var uphill = (inner - outer).normalized;
                return turn + uphill * (Vector3.Dot(foot - turn, uphill) + 4f);
            }
        }
        // A ramp apron can overlap the nearest ring chord. Commit to the
        // uphill leg while crossing that seam instead of turning down the ring.
        if (StationGoal(goal))
        {
            foreach (var approach in ColiseumLandmarks.AdditionalApproaches)
            {
                Vector3 toe = approach[approach.Length - 1];
                if (Mathf.Abs(foot.y - toe.y) > .75f || (foot - toe).sqrMagnitude > 7f * 7f) continue;
                Vector3 uphill = approach[approach.Length - 2] - toe;
                Vector3 forward = Vector3.ProjectOnPlane(uphill, Vector3.up).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, forward);
                float along = Vector3.Dot(foot - toe, forward);
                float across = Vector3.Dot(foot - toe, side);
                // The 2.95-wide half ramp has a solid side hull. At the east
                // landing the ring chord meets that hull, not the ramp mouth.
                // Step around the corner, center up, then take the incline.
                if (Mathf.Abs(across) > 2.5f && along > .25f)
                    return toe + side * (Mathf.Sign(across) * 4f) - forward * 2.5f;
                // Keep the new aim behind the lip until centered. Otherwise
                // braking at the corner can alternate between two waypoints.
                if (Mathf.Abs(across) > 1.4f && along <= .25f) return toe - forward * 2.5f;
                if (along < -.6f) return toe + uphill.normalized * 1.5f;
                if (along < 2f) return toe + uphill.normalized * 4f;
            }
        }
        Anchor source = Nearest(foot), target = Nearest(goal);
        Edge e = Edges[source.edge], g = Edges[target.edge];
        Vector3 here = e.At(source.progress);
        Vector3 there = g.At(target.progress);
        // Rejoin the local floor's centerline before trying to take a cross-gap
        // shortcut. Wide glass atriums and terrace edges can be well off the line.
        if ((here - foot).sqrMagnitude > 5f * 5f) return here;
        if (source.edge == target.edge) return Vector3.MoveTowards(here, there, 5f);

        int n = Points.Count;
        float toA = e.length * source.progress, toB = e.length - toA;
        float fromA = g.length * target.progress, fromB = g.length - fromA;
        float aa = toA + Distances[e.a*n+g.a] + fromA;
        float ab = toA + Distances[e.a*n+g.b] + fromB;
        float ba = toB + Distances[e.b*n+g.a] + fromA;
        float bb = toB + Distances[e.b*n+g.b] + fromB;
        bool leaveByA = Mathf.Min(aa, ab) <= Mathf.Min(ba, bb);
        int leave = leaveByA ? e.a : e.b;
        int arrive = (leaveByA ? aa <= ab : ba <= bb) ? g.a : g.b;
        Vector3 junction = Points[leave];
        if ((junction - here).sqrMagnitude > 1.5f * 1.5f)
            return Vector3.MoveTowards(here, junction, 5f);
        Vector3 next = leave == arrive ? there : Points[FirstHop[leave*n+arrive]];
        return Vector3.MoveTowards(junction, next, 4f);
    }

    // Target a physical boarding platform using the same schedule the cars follow.
    // Dwell means the rider is already interceptable at the current stop.
    public static Vector3 InterceptBerth(int car, double seconds)
    {
        if (car == ColiseumHoverBus.ExpressCar)
        {
            double leg = ColiseumHoverBus.ExpressTravelSeconds + ColiseumHoverBus.ExpressDwellSeconds;
            double cycle = (System.Math.Max(0, seconds) + ColiseumHoverBus.ExpressStartPhase) % ColiseumHoverBus.ExpressCycleSeconds;
            return ColiseumHoverBus.ExpressDock(cycle >= ColiseumHoverBus.ExpressDwellSeconds &&
                cycle < leg + ColiseumHoverBus.ExpressDwellSeconds);
        }
        double segment = ColiseumHoverBus.TravelSeconds + ColiseumHoverBus.DwellSeconds;
        double local = System.Math.Max(0, seconds) % ColiseumHoverBus.LapSeconds;
        int stop = (int)(local / segment) + car * (ColiseumHoverBus.StopCount / 2);
        if (local % segment >= ColiseumHoverBus.DwellSeconds) stop++;
        return ColiseumHoverBus.DockPoint(stop % ColiseumHoverBus.StopCount);
    }

    public static Vector3 Waypoint(Vector3 origin, Vector3 opponent, float preferredRange,
        bool visible, Vector3 combatHeading)
    {
        Vector3 separation = opponent - origin;
        if (visible && Mathf.Abs(separation.y) < 2.2f && separation.sqrMagnitude < (preferredRange + 5f) * (preferredRange + 5f))
            return combatHeading;
        Vector3 pivotToFoot = Vector3.up * (PlayerMovement.CharacterScale * 0.5f);
        Vector3 next = NextDeckPoint(origin - pivotToFoot, opponent - pivotToFoot);
        Vector3 direction = Vector3.ProjectOnPlane(next - origin, Vector3.up);
        if (direction.sqrMagnitude > 0.45f * 0.45f) return direction.normalized;
        // If the rival is on a moving car or an isolated slab, intercept at a
        // supported berth/bridgehead. Closing on visible, nearby deck space is safe
        // under the controller's existing forward floor and clearance checks.
        return visible && Mathf.Abs(separation.y) < 3f && separation.sqrMagnitude < 19f * 19f ?
            combatHeading : Vector3.zero;
    }
}
