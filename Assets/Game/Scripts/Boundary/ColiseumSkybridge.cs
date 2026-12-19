using System;
using System.Collections.Generic;
using UnityEngine;

// The upper crossing is a straight pedestrian thoroughfare. Players can approach either
// end from a public terrace using the alternating ramps or drop to the transit line below.
public static class ColiseumSkybridge
{
    public static readonly Vector3 InnerGate = new Vector3(-89f, 43.2f, -59.6f);
    public static readonly Vector3 OuterGate = new Vector3(8.3f, 31.4f, -212f);
    internal const float DeckHalfWidth = 5f;
    private const float DeckWidth = DeckHalfWidth * 2f;
    private const float LandingApronLength = 8f;
    private const float LandingHalfDepth = 3.11f;

    public static Vector3 DeckEnd(bool inner)
    {
        Vector3 direction = Vector3.ProjectOnPlane(OuterGate - InnerGate, Vector3.up).normalized;
        return inner ? InnerGate + direction * LandingApronLength : OuterGate - direction * LandingApronLength;
    }

    public static void Build(ColiseumGeometry g)
    {
        Road(g, DeckEnd(true), DeckEnd(false));
        // Crossings land on the promenade at R~209 and the lower tier at R~105.
        StairTower(g, true);
        StairTower(g, false);
    }

    private static void Road(ColiseumGeometry g, Vector3 a, Vector3 b)
    {
        Vector3 axis = b - a;
        Quaternion rotation = Quaternion.LookRotation(axis.normalized);
        Vector3 up = rotation * Vector3.up;
        int bays = 31;
        float length = axis.magnitude / bays;
        Mesh[] channels = null;
        Material[] inlayMaterials = null;
        if (g.Visuals)
        {
            channels = DeckInlays();
            inlayMaterials = new[] { g.Material(ColiseumFinish.Cyan), g.Material(ColiseumFinish.Metal) };
            foreach (var mesh in channels) g.Root.GetComponent<ColiseumMeshLifetime>().Own(mesh);
        }
        for (int i=0;i<bays;i++)
        {
            var cell = g.Tile("FloorSlab");
            cell.name="Solid Amber";
            cell.tag="Wall";
            cell.layer=3;
            cell.transform.SetParent(g.Root,false);
            cell.transform.SetLocalPositionAndRotation(a+axis*((i+.5f)/bays)-up*.44f,rotation);
            cell.transform.localScale=new Vector3(DeckWidth,.88f,length);
            var skin=cell.GetComponent<Renderer>();
            if (g.Visuals && skin)
            {
                skin.sharedMaterial = g.Material(ColiseumFinish.Obsidian);
                for (int layer = 0; layer < channels.Length; layer++)
                {
                    var inset = new GameObject(channels[layer].name, typeof(MeshFilter), typeof(MeshRenderer));
                    inset.transform.SetParent(cell.transform, false);
                    inset.GetComponent<MeshFilter>().sharedMesh = channels[layer];
                    var ink = inset.GetComponent<MeshRenderer>();
                    ink.sharedMaterial = inlayMaterials[layer];
                    g.RegisterMarking(ink, cell.transform.TransformPoint(Vector3.up * .508f));
                }
            }
            if (g.Fracture) g.Fracture.RegisterPanel(0,cell.GetComponent<BoxCollider>(),skin);
        }
    }

    private static Mesh[] DeckInlays()
    {
        var vertices = new List<Vector3>();
        var traces = new List<int>();
        var glyph = new List<int>();
        foreach (float side in new[] { -1f, 1f })
        {
            Trace(.43f * side, .43f * side, -.5f, -.31f);
            Trace(.43f * side, .34f * side, -.31f, -.15f);
            Trace(.34f * side, .34f * side, -.15f, .15f);
            Trace(.34f * side, .43f * side, .15f, .31f);
            Trace(.43f * side, .43f * side, .31f, .5f);
        }
        AddQuad(glyph, Point(0f, -.31f), Point(.18f, 0f), Point(0f, .31f), Point(-.18f, 0f));
        return new[] { Inlay("Skybridge luminous channels", traces), Inlay("Skybridge alloy glyph", glyph) };

        Mesh Inlay(string name, List<int> triangles)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        void Trace(float start, float end, float from, float to)
        {
            const float halfWidth = .009f;
            AddQuad(traces, Point(start - halfWidth, from), Point(start + halfWidth, from),
                Point(end + halfWidth, to), Point(end - halfWidth, to));
        }

        static Vector3 Point(float x, float z) => new Vector3(x, .508f, z);

        void AddQuad(List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int first = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            vertices.Add(d);
            triangles.AddRange(new[] { first, first + 2, first + 1, first, first + 3, first + 2 });
        }
    }

    private const float BayLength = 22f;
    private const float BayWidth = 4f;
    private const float BaySpacing = 4.65f;
    public static int Flights(bool inner) => inner ? 6 : 3;

    private static readonly Vector3 OuterStairForward =
        Vector3.Cross(OuterGate - InnerGate, Vector3.up).normalized;
    private static Vector3 StairForward(bool inner) => inner ? Vector3.forward : OuterStairForward;
    private static Vector3 StairSide(bool inner) => (inner ? -1f : 1f) * Vector3.Cross(Vector3.up, StairForward(inner));

    // Closest-to-gate landing is index zero. Odd flights descend in the other bay.
    public static Vector3 StairPoint(bool inner, int flight, bool bottom)
    {
        Vector3 top = inner ? InnerGate : OuterGate;
        Vector3 side = StairSide(inner);
        // Keep the bottom landing clear of the terrace surface and its inlays.
        float rise = (top.y - (inner ? -2.88f : 12.12f)) / Flights(inner);
        bool outbound = flight % 2 == 0;
        Vector3 start = top + StairForward(inner) * (3.05f + (outbound ? 0 : BayLength))
            + side * (outbound ? 0 : BaySpacing) - Vector3.up * (flight * rise);
        return bottom ? start + StairForward(inner) * (outbound ? BayLength : -BayLength) - Vector3.up * rise : start;
    }

    public static Vector3 InclineLip(bool inner, int flight, bool bottom)
    {
        Vector3 towardEnd = StairForward(inner) * (flight % 2 == 0 ? 1f : -1f);
        return StairPoint(inner, flight, bottom) + towardEnd * (bottom ? -LandingHalfDepth : LandingHalfDepth);
    }

    private static void Entrance(ColiseumGeometry g, bool inner, Vector3 landing, Vector3 side)
    {
        Vector3 bridgeEdge = Vector3.Cross(Vector3.up, OuterGate - InnerGate).normalized * (DeckWidth * .5f);
        Vector3 end = DeckEnd(inner);
        Vector3 gate = inner ? InnerGate : OuterGate;
        Vector3 forwardEdge = StairForward(inner) * LandingHalfDepth;
        Vector3 sideEdge = side * ((BayWidth + BaySpacing) * .5f);
        var points = new[]
        {
            landing - sideEdge - forwardEdge, landing + sideEdge - forwardEdge,
            landing - sideEdge + forwardEdge, landing + sideEdge + forwardEdge,
            gate - bridgeEdge, gate + bridgeEdge, end - bridgeEdge, end + bridgeEdge
        };
        // A single convex landing joins the switchback lip and the full-width deck edge.
        Array.Sort(points, (a, b) => a.x == b.x ? a.z.CompareTo(b.z) : a.x.CompareTo(b.x));
        var hull = new List<Vector3>(points.Length * 2);
        for (int i = 0; i < points.Length; i++) Append(points[i], 0);
        int lowerCount = hull.Count;
        for (int i = points.Length - 2; i >= 0; i--) Append(points[i], lowerCount - 1);
        hull.RemoveAt(hull.Count - 1);

        for (int i = 1; i < hull.Count - 1; i++)
            g.Tri(hull[0], hull[i], hull[i + 1], ColiseumFinish.Obsidian, true);
        if (g.Visuals)
        {
            for (int i = 0; i < hull.Count; i++)
            {
                Vector3 a = hull[i], b = hull[(i + 1) % hull.Count];
                g.Quad(a, a - Vector3.up * .44f, b - Vector3.up * .44f, b, ColiseumFinish.Edge);
            }
        }

        void Append(Vector3 point, int start)
        {
            while (hull.Count - start >= 2 &&
                Vector3.Cross(hull[^1] - hull[^2], point - hull[^1]).y <= 0f)
                hull.RemoveAt(hull.Count - 1);
            hull.Add(point);
        }
    }

    private static void StairTower(ColiseumGeometry g, bool inner)
    {
        int flights = Flights(inner);
        Vector3 side = StairSide(inner);
        for (int i = 0; i <= flights; i++)
        {
            Vector3 start = StairPoint(inner, i, false);
            Vector3 landing = start + side * (i % 2 == 0 ? BaySpacing * 0.5f : -BaySpacing * 0.5f);
            if (i == 0)
                Entrance(g, inner, landing, side);
            else
                g.RampBox(landing - Vector3.up * 0.22f,
                    new Vector3(BayWidth + BaySpacing, 0.44f, LandingHalfDepth * 2f),
                    Quaternion.LookRotation(StairForward(inner)));
            if (g.Visuals)
                g.Box(landing + Vector3.up * 0.018f,
                    new Vector3(BayWidth + BaySpacing, 0.035f, 0.17f),
                    Quaternion.LookRotation(StairForward(inner)), ColiseumFinish.Cyan);
            if (i == flights) break;
            // Collision and CPU routing meet the flat landing at the same lip.
            start = InclineLip(inner, i, false);
            Vector3 end = InclineLip(inner, i, true);
            Vector3 rampDirection = end - start;
            Quaternion slope = Quaternion.LookRotation(rampDirection.normalized);
            Vector3 normal = slope * Vector3.up;
            g.RampBox((start + end) * 0.5f - normal * 0.45f,
                new Vector3(BayWidth, 0.9f, rampDirection.magnitude), slope);
            if (g.Visuals)
                g.Beam(start + side * 1.89f, end + side * 1.89f, 0.105f, ColiseumFinish.Cyan);
        }
    }
}
