using System;
using System.Collections.Generic;
using UnityEngine;

// The upper crossing is a straight pedestrian thoroughfare. The inner lift and station
// galleries reach the deck. The south end is an open landing above the promenade.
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
        LiftTower(g);
        // Keep the deck threshold and landing fan, with no shaft or second floor below.
        Vector3 outward = Forward(false);
        Entrance(g, false, OuterGate + outward * (DeckHalfWidth + .5f - LandingHalfDepth),
            Vector3.Cross(Vector3.up, outward));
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
        if (!upper) point.y = inner ? -3f : 12f;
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
        for (int i = 0; i < hull.Count; i++)
        {
            // Each outside edge belongs to one triangle in the landing fan.
            int fan = Mathf.Clamp(i, 1, hull.Count - 2);
            Vector3 floor = (hull[0] + hull[fan] + hull[fan + 1]) / 3f;
            g.LandingEdge(hull[i], hull[(i + 1) % hull.Count], floor);
        }

        void Append(Vector3 point, int start)
        {
            while (hull.Count - start >= 2 &&
                Vector3.Cross(hull[^1] - hull[^2], point - hull[^1]).y <= 0f)
                hull.RemoveAt(hull.Count - 1);
            hull.Add(point);
        }
    }

    private static void LiftTower(ColiseumGeometry g)
    {
        Vector3 top = LiftStop(true, true), bottom = LiftStop(true, false);
        Vector3 forward = Forward(true), side = Vector3.Cross(Vector3.up, forward);
        Quaternion yaw = Quaternion.LookRotation(forward);
        float height = top.y - bottom.y;
        Entrance(g, true, top - forward * (4f + LandingHalfDepth), side);
        g.RampBox(Lobby(true) - Vector3.up * .25f, new Vector3(14, .5f, 6), yaw);
        g.BeginTower(yaw);
        var accent = ColiseumFinish.Cyan;
        // Open portals at both stops, with recessed glass between alloy ribs.
        int levels = Mathf.CeilToInt(height / 6f);
        float step = height / levels;
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Vector3 wing = bottom + side * (sign * 5.5f);
            g.RampBox(wing - Vector3.up * .25f, new Vector3(3, .5f, 8), yaw);
            g.RampBox(wing + Vector3.up * (height - .25f), new Vector3(3, .5f, 8), yaw);
            // A narrow central spine supports the facade without closing the promenade.
            Vector3 spine = wing + side * (sign * 1.25f);
            g.FinishedPanel(spine + Vector3.up * (step * .5f), new Vector3(1.2f, step, 2.4f), yaw, ColiseumFinish.Metal);
            g.FinishedPanel(spine + Vector3.up * .32f, new Vector3(2.1f, .64f, 3.3f), yaw, ColiseumFinish.Slate);
            g.FinishedPanel(spine + Vector3.up * (step - .28f), new Vector3(1.6f, .56f, 11.8f), yaw, ColiseumFinish.Metal);
            g.FinishedPanel(spine - side * (sign * .65f) + Vector3.up * (height * .5f),
                new Vector3(.12f, height, .32f), yaw, accent);
            for (int fin = 0; fin < 3; fin++)
            {
                float rise = 2.8f - fin * .65f;
                Vector3 crown = spine + Vector3.up * (height + step + rise * .5f) + forward * ((fin - 1) * 3);
                g.FinishedPanel(crown, new Vector3(1.1f, rise, 2.4f), yaw, ColiseumFinish.Obsidian);
                g.FinishedPanel(crown + Vector3.up * (rise * .5f), new Vector3(1.15f, .14f, 2.5f), yaw, accent);
            }
            for (int level = 1; level <= levels; level++)
            {
                Vector3 center = wing + Vector3.up * ((level + .5f) * step);
                g.FinishedPanel(center + side * (sign * 1.25f), new Vector3(.4f, step, 11), yaw, ColiseumFinish.Glass);
                for (int end = -1; end <= 1; end += 2)
                {
                    Vector3 rib = center + forward * (end * 5.7f);
                    g.Box(rib, new Vector3(2, step, 1), yaw, ColiseumFinish.Metal, true);
                    g.FinishedPanel(rib + forward * (end * .57f), new Vector3(.32f, step * .85f, .14f),
                        yaw, accent);
                }
                g.FinishedPanel(center + side * (sign * 1.5f) + Vector3.up * (step * .5f),
                    new Vector3(.65f, .42f, 13), yaw, ColiseumFinish.Slate);
            }
        }
        g.FinishedPanel(top + Vector3.up * step, new Vector3(15, .65f, 14), yaw, ColiseumFinish.Metal);
        g.FinishedPanel(top + Vector3.up * (step - .4f), new Vector3(14.4f, .15f, 13.5f), yaw, accent);
        g.EndTower();
        var car = new GameObject("Lift", typeof(BoxCollider));
        car.name = "Inner skybridge lift";
        car.layer = 3;
        car.tag = "Wall";
        car.transform.SetParent(g.Root, false);
        car.transform.SetLocalPositionAndRotation(bottom - Vector3.up * .25f, yaw);
        car.GetComponent<BoxCollider>().size = new Vector3(7.98f, .5f, 7.98f);
        var body = car.AddComponent<Rigidbody>();
        body.isKinematic = true;
        BuildCabin(g, car.transform, accent);
        body.interpolation = RigidbodyInterpolation.Interpolate;
        car.AddComponent<SkybridgeLift>().Configure(body, height);
    }

    private static void BuildCabin(ColiseumGeometry g, Transform car, ColiseumFinish accent)
    {
        var hull = new ColiseumHoverBus.CoachMesh();
        var trim = new ColiseumHoverBus.CoachMesh();
        var lights = new ColiseumHoverBus.CoachMesh();
        hull.Panel(Vector3.zero, new Vector3(7.98f, .5f, 7.98f), .32f);
        trim.Panel(Vector3.down * .42f, new Vector3(7.25f, .35f, 7.25f), .85f);
        lights.Panel(Vector3.down * .63f, new Vector3(6.6f, .09f, 6.6f), .9f);
        for (int i = 0; i < 8; i++)
        {
            Quaternion turn = Quaternion.Euler(0, 45 * i, 0);
            lights.OrientedPanel(turn * new Vector3(0, .277f, 1.82f), turn, new Vector3(1.42f, .035f, .12f));
            trim.OrientedPanel(turn * new Vector3(0, .27f, 2.1f), turn, new Vector3(1.65f, .035f, .27f));
        }
        for (int sign = -1; sign <= 1; sign += 2)
        {
            lights.Panel(new Vector3(0, .275f, sign * 3.77f), new Vector3(6.4f, .04f, .11f));
            hull.Panel(new Vector3(sign * 3.77f, .68f, 0), new Vector3(.38f, .9f, 5.2f));
            lights.Panel(new Vector3(sign * 3.77f, 1.16f, 0), new Vector3(.4f, .08f, 5.1f));
            for (int end = -1; end <= 1; end += 2)
            {
                Vector3 post = new Vector3(sign * 3.77f, 1.76f, end * 2.65f);
                trim.Panel(post, new Vector3(.42f, 3.04f, .48f));
                lights.Panel(post + Vector3.forward * (end * .25f), new Vector3(.13f, 2.73f, .05f));
                lights.Beam(new Vector3(0, .29f, end * .9f), new Vector3(sign * .64f, .29f, end * .32f), .085f);
            }
        }
        Attach(hull, ColiseumFinish.Slate, "Lift armor");
        Attach(trim, ColiseumFinish.Metal, "Lift chassis");
        Attach(lights, accent, "Lift guidance lights");

        void Attach(ColiseumHoverBus.CoachMesh parts, ColiseumFinish finish, string name)
        {
            var node = new GameObject(name, typeof(MeshCollider));
            node.layer = car.gameObject.layer;
            node.tag = car.tag;
            node.transform.SetParent(car, false);
            Mesh mesh = parts.Make(name, keepReadable: true);
            g.Root.GetComponent<ColiseumMeshLifetime>().Own(mesh);
            node.GetComponent<MeshCollider>().sharedMesh = mesh;
            if (!g.Visuals) return;
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = g.Material(finish);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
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
        double clock = ColiseumMobility.Clock();
        const float dwell = 4f;
        float travel = rise / 6f;
        float leg = dwell + travel;
        float phase = (float)(clock % (2 * leg));
        float t = Mathf.Clamp01((phase % leg - dwell) / travel);
        return origin + Vector3.up * Mathf.SmoothStep(0, rise, phase < leg ? t : 1f - t);
    }

    private AudioSource motor;
    private bool travelling;
    private void FixedUpdate()
    {
        var next = Position();
        bool moving = (next - platform.position).sqrMagnitude > .000001f;
        platform.MovePosition(next);
        var listener = BoundaryHUD.Listener;
        bool near = listener && (next-listener.transform.position).sqrMagnitude < 32 * 32;
        if (near && travelling && !moving) SfxManager.At(Fx.Floor,next,.42f,32);
        travelling = moving;
        if (near || motor) SfxManager.Sustain(ref motor,transform,Fx.LiftLoop,near && moving ? .14f : 0,32);
    }
}
