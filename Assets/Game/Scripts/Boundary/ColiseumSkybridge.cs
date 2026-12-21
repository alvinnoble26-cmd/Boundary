using System;
using System.Collections.Generic;
using UnityEngine;

// The upper crossing is a straight pedestrian thoroughfare. Players can approach either
// end from a public terrace using the lift towers or drop to the transit line below.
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
        LiftTower(g, true);
        LiftTower(g, false);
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
            var cell = g.Tile("FloorSlab", direct: true);
            cell.name="Solid Amber";
            cell.tag="Wall";
            cell.layer=3;
            cell.transform.SetParent(g.Root,false);
            cell.transform.SetLocalPositionAndRotation(a+axis*((i+.5f)/bays)-up*.44f,rotation);
            cell.transform.localScale=new Vector3(DeckWidth,.88f,length);
            var skin=cell.GetComponent<Renderer>();
            if (g.Visuals && skin)
            {
                skin.sharedMaterial = g.Material(ColiseumFinish.Metal);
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

    private const float BayWidth = 9f;
    private static Vector3 Forward(bool inner) => inner ? Vector3.forward :
        Vector3.Cross(OuterGate - InnerGate, Vector3.up).normalized;

    public static Vector3 LiftStop(bool inner, bool upper)
    {
        Vector3 point = (inner ? InnerGate : OuterGate) + Forward(inner) * (inner ? 11f : 13f);
        if (!upper) point.y = inner ? -2.88f : 12.12f;
        return point;
    }

    public static Vector3 Lobby(bool inner) => LiftStop(inner, false) + Forward(inner) * 7f;

    private static void Entrance(ColiseumGeometry g, bool inner, Vector3 landing, Vector3 side)
    {
        Vector3 bridgeEdge = Vector3.Cross(Vector3.up, OuterGate - InnerGate).normalized * (DeckWidth * .5f);
        Vector3 end = DeckEnd(inner);
        Vector3 gate = inner ? InnerGate : OuterGate;
        Vector3 forwardEdge = Forward(inner) * LandingHalfDepth;
        Vector3 sideEdge = side * (BayWidth * .5f);
        var points = new[]
        {
            landing - sideEdge - forwardEdge, landing + sideEdge - forwardEdge,
            landing - sideEdge + forwardEdge, landing + sideEdge + forwardEdge,
            gate - bridgeEdge, gate + bridgeEdge, end - bridgeEdge, end + bridgeEdge
        };
        // A single convex landing joins the lift threshold and the full-width deck edge.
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

    private static void LiftTower(ColiseumGeometry g, bool inner)
    {
        Vector3 top = LiftStop(inner, true), bottom = LiftStop(inner, false);
        Vector3 forward = Forward(inner), side = Vector3.Cross(Vector3.up, forward);
        Quaternion yaw = Quaternion.LookRotation(forward);
        float height = top.y - bottom.y;
        Entrance(g, inner, top - forward * (4f + LandingHalfDepth), side);
        g.RampBox(Lobby(inner) - Vector3.up * .25f, new Vector3(14, .5f, 6), yaw);
        // Open portals at both stops, with recessed glass between alloy ribs.
        int levels = Mathf.CeilToInt(height / 6f);
        float step = height / levels;
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Vector3 wing = bottom + side * (sign * 5.5f);
            g.RampBox(wing - Vector3.up * .25f, new Vector3(3, .5f, 8), yaw);
            g.RampBox(wing + Vector3.up * (height - .25f), new Vector3(3, .5f, 8), yaw);
            // Leave the ground storey open across the public promenade.
            for (int level = 1; level <= levels; level++)
            {
                Vector3 center = wing + Vector3.up * ((level + .5f) * step);
                g.FinishedPanel(center + side * (sign * 1.25f), new Vector3(.4f, step, 11), yaw, ColiseumFinish.Glass);
                for (int end = -1; end <= 1; end += 2)
                {
                    Vector3 rib = center + forward * (end * 5.7f);
                    g.Box(rib, new Vector3(2, step, 1), yaw, ColiseumFinish.Metal, true);
                    g.FinishedPanel(rib + forward * (end * .57f), new Vector3(.32f, step * .85f, .14f),
                        yaw, inner ? ColiseumFinish.Cyan : ColiseumFinish.Amber);
                }
                g.FinishedPanel(center + side * (sign * 1.5f) + Vector3.up * (step * .5f),
                    new Vector3(.65f, .42f, 13), yaw, ColiseumFinish.Slate);
            }
        }
        g.FinishedPanel(top + Vector3.up * step, new Vector3(15, .65f, 14), yaw, ColiseumFinish.Metal);
        var car = g.Visuals ? GameObject.CreatePrimitive(PrimitiveType.Cube) : new GameObject("Lift", typeof(BoxCollider));
        car.name = inner ? "Inner skybridge lift" : "Outer skybridge lift";
        car.layer = 3;
        car.tag = "Wall";
        car.transform.SetParent(g.Root, false);
        car.transform.SetLocalPositionAndRotation(bottom - Vector3.up * .25f, yaw);
        car.transform.localScale = new Vector3(7.98f, .5f, 7.98f);
        if (g.Visuals) car.GetComponent<Renderer>().sharedMaterial = g.Material(ColiseumFinish.Gold);
        var body = car.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        car.AddComponent<SkybridgeLift>().Configure(body, height);
    }
}

internal sealed class SkybridgeLift : MonoBehaviour
{
    private Rigidbody platform;
    private Vector3 origin;
    private float rise;

    internal void Configure(Rigidbody body, float height)
    {
        platform = body;
        origin = body.position;
        rise = height;
        platform.position = Position();
    }

    private Vector3 Position()
    {
        var match = BoundaryMatchController.Instance;
        double clock = match ? match.NetworkTime : 0;
        const float dwell = 2.5f;
        float travel = rise / 6f;
        float leg = dwell + travel;
        float phase = (float)(clock % (2 * leg));
        float t = Mathf.Clamp01((phase % leg - dwell) / travel);
        return origin + Vector3.up * Mathf.SmoothStep(0, rise, phase < leg ? t : 1f - t);
    }

    private void FixedUpdate() => platform.MovePosition(Position());
}
