using UnityEngine;

/// <summary>The continuous stone-and-metal bowl and its eight radial energy aqueducts.</summary>
public static class ColiseumTerraces
{
    public const float OuterRadius = 216f;
    public const int SpokeCount = 8;
    public const float SpokeWidth = 7.6f;
    private const int Segments = 128;
    private const float SegmentAngle = 360f / Segments;

    public static void Build(ColiseumGeometry geo)
    {
        BuildTerrace(geo, 182f, OuterRadius, 12f);
        BuildTerrace(geo, 136f, 152f, 5f);
        BuildTerrace(geo, 92f, 110f, -3f);

        for (int index = 0; index < SpokeCount; index++)
        {
            float angle = index * (360f / SpokeCount);
            // The bridges meet the annulus along a chord, not a tangent. The slightly
            // overlapping end lies below the terrace or flush with its exposed edge.
            Span(geo, angle, 61f, -10f, 92.24f, -3f);
            Span(geo, angle, 109.88f, -3f, 117f, 0.7f);
            Span(geo, angle, 117f, 0.7f, 136.2f, 5f);
            Span(geo, angle, 151.88f, 5f, 182.22f, 12f);

            if (!geo.Visuals) continue;
            InnerSpokeCorbels(geo, angle);
            MarkThreshold(geo, angle, 98f, 92f, -3f);
            MarkThreshold(geo, angle, 144f, 136f, 5f);
            MarkThreshold(geo, angle, 185.5f, 182f, 12f);
        }
    }

    private static void BuildTerrace(ColiseumGeometry geo, float inner, float outer, float y)
    {
        const float depth = 1.15f;
        const float stepWidth = 3.25f;
        const float stepDrop = 1.4f;
        for (int i = 0; i < Segments; i++)
        {
            float a = i * SegmentAngle;
            float b = (i + 1) * SegmentAngle;
            // Keep the outer court on the same chords as the lower overlooks.
            bool overlook = inner == 182f ? a >= 168.75f && a < 208.125f : a >= 157.5f && a < 230.625f;
            if (overlook)
            {
                BuildOverlookBay(geo, i, a, b, inner, outer, y, stepWidth, stepDrop);
                continue;
            }
            // Adjacent slices reuse identical polar coordinates. Only the two exposed
            // perimeter walls get collision; there are no internal walls at slice seams.
            int spokeCell = i % (Segments / SpokeCount);
            bool innerWindow = inner == 182f && (spokeCell == 0 || spokeCell == 15);
            bool outerWindow = inner == 136f && (spokeCell >= 1 && spokeCell <= 3 ||
                spokeCell >= 12 && spokeCell <= 14);
            if (innerWindow || outerWindow) TransitWindow(geo,a,b,inner,outer,y,depth,innerWindow,spokeCell);
            else Floor(geo,a,b,inner,outer,y,ColiseumFinish.Slate,true);
            if (!innerWindow) Wall(geo,a,b,inner,y-depth,y,true,ColiseumFinish.Obsidian,true);
            if (!outerWindow) Wall(geo,a,b,outer,y-depth,y,false,ColiseumFinish.Obsidian,true);
            // A secondary lower tread reads as a real terrace in profile. Interrupt it at the
            // eight through-routes so its rim cannot catch a fighter climbing the aqueduct.
            bool secondary = spokeCell != 0 && spokeCell != Segments / SpokeCount - 1;
            if (secondary)
            {
                float lower = y - stepDrop;
                Floor(geo, a, b, inner - stepWidth, inner + 0.24f, lower, ColiseumFinish.Metal, true);
                Wall(geo, a, b, inner - stepWidth, lower - 0.45f, lower, true, ColiseumFinish.Obsidian, true);
                if (spokeCell == 1)
                    StepEnd(geo, a, inner - stepWidth, inner, lower, false);
                if (spokeCell == Segments / SpokeCount - 2)
                    StepEnd(geo, b, inner - stepWidth, inner, lower, true);
            }

            if (!geo.Visuals) continue;
            // Recessed shadow line, chamfered pale alloy and a thin cyan pilot light stay
            // on the fascia. The deck centre is left deliberately matte at player height.
            if (!innerWindow)
            {
                Floor(geo, a, b, inner, inner + 0.66f, y + 0.014f, ColiseumFinish.Edge);
                Wall(geo, a, b, inner - 0.035f, y - 0.32f, y - 0.13f, true, ColiseumFinish.Metal);
                Wall(geo, a + 0.14f, b - 0.14f, inner - 0.065f, y - 0.68f, y - 0.53f, true,
                    i % 4 == 3 ? ColiseumFinish.Metal : ColiseumFinish.Cyan);
            }
            if (!outerWindow)
            {
                Floor(geo, a, b, outer - 0.43f, outer, y + 0.014f, ColiseumFinish.Edge);
                Wall(geo, a, b, outer + 0.035f, y - 0.36f, y - 0.17f, false, ColiseumFinish.Metal);
            }
            if (secondary)
                Floor(geo, a, b, inner - stepWidth + 0.12f, inner - stepWidth + 0.43f,
                    y - stepDrop + 0.018f, ColiseumFinish.Edge);

            if (i % 2 != 0) continue;
            Floor(geo, a, a + 0.061f, inner + 0.7f, outer - 0.45f, y + 0.016f, ColiseumFinish.Edge);
            Floor(geo, a + 0.28f, b - 0.12f, inner + 0.9f, inner + 1.1f, y + 0.02f, ColiseumFinish.Metal);
            if (i % 4 == 0)
                Bracket(geo, a + 0.36f, inner, outer, y);
        }
    }

    private static void TransitWindow(ColiseumGeometry g, float a, float b, float inner, float outer,
        float y, float depth, bool inward, int cell)
    {
        // Interpolate along the original chord so the glazing sits exactly on the
        // same surface as the unsplit collider, including both angular seams.
        Vector3 A = ColiseumGeometry.Polar(a, 1f, 0f), B = ColiseumGeometry.Polar(b, 1f, 0f);
        Vector3 P(float u, float r, float h) => Vector3.Lerp(A, B, u) * r + Vector3.up * h;
        void Deck(float left, float right, float r0, float r1, float h, ColiseumFinish f)
        {
            bool walkable = Mathf.Approximately(h,y);
            if (walkable)
                g.RegisterRingDeck(Mathf.Lerp(a,b,left),Mathf.Lerp(a,b,right),r0,r1,h,f);
            g.Quad(P(left,r0,h), P(left,r1,h), P(right,r1,h), P(right,r0,h), f,walkable);
        }
        float lip = inward ? inner : outer;
        void Front(float left, float right, ColiseumFinish f)
        {
            Vector3 p = P(left, lip, y), q = P(right, lip, y);
            var down = Vector3.down * depth;
            if (inward) g.Quad(p, q, q + down, p + down, f,true);
            else g.Quad(p + down, q + down, q, p, f,true);
        }

        float left = inward && cell == 0 ? 0.44f : 0f;
        float right = inward && cell == 15 ? 0.56f : 1f;
        float r0 = inward ? inner : outer - 4.35f, r1 = inward ? inner + 7.4f : outer;
        if (inward) Deck(0, 1, r1, outer, y, ColiseumFinish.Slate);
        else Deck(0, 1, inner, r0, y, ColiseumFinish.Slate);
        if (left > 0) { Deck(0, left, r0, r1, y, ColiseumFinish.Slate); Front(0, left, ColiseumFinish.Obsidian); }
        if (right < 1) { Deck(right, 1, r0, r1, y, ColiseumFinish.Slate); Front(right, 1, ColiseumFinish.Obsidian); }
        Deck(left, right, r0, r1, y, ColiseumFinish.Glass);
        Front(left, right, ColiseumFinish.Glass);

    }

    private static void BuildOverlookBay(ColiseumGeometry geo, int index, float a, float b,
        float inner, float outer, float y, float stepWidth, float stepDrop)
    {
        // The south court uses the regular patterned alloy. Emit one registered
        // walking surface so a fracture opens a hole through the full deck.
        bool court = inner == 182f;
        var deck = court ? ColiseumFinish.Slate : ColiseumFinish.Glass;
        var edge = court ? ColiseumFinish.Obsidian :
            a >= 174.375f && a < 208.125f ? ColiseumFinish.Glass : ColiseumFinish.Metal;
        float thickness = court ? 1.15f : .16f;
        Floor(geo, a, b, inner, outer, y, deck, true);
        Wall(geo, a, b, inner, y - thickness, y, true, edge, true);
        Wall(geo, a, b, outer, y - thickness, y, false, court ? edge : ColiseumFinish.Metal, true);

        int cell = index % (Segments / SpokeCount);
        if (cell > 0 && cell < Segments / SpokeCount - 1)
        {
            float shelf = y - stepDrop;
            Floor(geo, a, b, inner - stepWidth, inner + 0.24f, shelf, court ? ColiseumFinish.Metal : deck, true);
            Wall(geo, a, b, inner - stepWidth, shelf - (court ? .45f : .16f), shelf, true, edge, true);
            if (cell == 1 || cell == Segments / SpokeCount - 2)
                StepEnd(geo, cell == 1 ? a : b, inner - stepWidth, inner, shelf, cell != 1);
        }
    }

    // Deep chamfered side plates mark the eight innermost bridge mouths from below.
    // Their knife edges stay beneath the soffit and outside the walkable span.
    private static void InnerSpokeCorbels(ColiseumGeometry g, float angle)
    {
        Vector3 outward = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, outward);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Vector3 across = right * sign;
            Vector3 At(float radius, float x, float y) => outward * radius + across * x + Vector3.up * y;
            Vector3 root = At(93.8f, 5.6f, -3.60f), tip = At(83.7f, 4.37f, -6.12f);
            Vector3 keel = At(90.4f, 5.19f, -11.6f), heel = At(94.0f, 5.60f, -8.3f);
            Vector3 lip = right * 0.44f, tipLip = right * 0.12f;
            g.Quad(root - lip, tip - tipLip, keel - tipLip, heel - lip, ColiseumFinish.Slate);
            g.Quad(heel + lip, keel + tipLip, tip + tipLip, root + lip, ColiseumFinish.Obsidian);
            g.Quad(root + lip, tip + tipLip, tip - tipLip, root - lip, ColiseumFinish.Metal);
            g.Quad(tip + tipLip, keel + tipLip, keel - tipLip, tip - tipLip, ColiseumFinish.Edge);
            g.Quad(keel + tipLip, heel + lip, heel - lip, keel - tipLip, ColiseumFinish.Edge);
            g.Quad(heel + lip, root + lip, root - lip, heel - lip, ColiseumFinish.Obsidian);
        }
    }

    private static void Bracket(ColiseumGeometry geo, float angle, float inner, float outer, float y)
    {
        // Slewed bracket and matching stepped foundation behind the inner lip.
        // Everything here stays beneath the walking and boarding envelope.
        var yaw = Quaternion.Euler(0, angle, 0);
        geo.Box(ColiseumGeometry.Polar(angle, inner + 2.5f, y - 3.1f),
            new Vector3(1.7f, 4.2f, 4.5f), yaw, ColiseumFinish.Obsidian);
        geo.Beam(ColiseumGeometry.Polar(angle, inner - 1.9f, y - 1.88f),
            ColiseumGeometry.Polar(angle, inner + 2.0f, y - 4.85f), 0.52f, ColiseumFinish.Metal);
        geo.Beam(ColiseumGeometry.Polar(angle, inner + 3f, y - 4.65f),
            ColiseumGeometry.Polar(angle, outer - 2.1f, y - 1.08f), 0.65f, ColiseumFinish.Obsidian);
    }

    // Counterclockwise viewed from above for the shared procedural sampler (normal +Y).
    private static void Floor(ColiseumGeometry geo, float a, float b, float inner, float outer,
        float y, ColiseumFinish finish, bool solid = false, bool visible = true)
    {
        if (solid && visible) geo.RegisterRingDeck(a,b,inner,outer,y,finish);
        geo.Quad(ColiseumGeometry.Polar(a, inner, y), ColiseumGeometry.Polar(a, outer, y),
            ColiseumGeometry.Polar(b, outer, y), ColiseumGeometry.Polar(b, inner, y), finish, solid, visible);
    }

    private static void Wall(ColiseumGeometry geo, float a, float b, float radius, float bottom,
        float top, bool inward, ColiseumFinish finish, bool solid = false, bool visible = true)
    {
        Vector3 lowA = ColiseumGeometry.Polar(a, radius, bottom);
        Vector3 lowB = ColiseumGeometry.Polar(b, radius, bottom);
        Vector3 highA = ColiseumGeometry.Polar(a, radius, top);
        Vector3 highB = ColiseumGeometry.Polar(b, radius, top);
        if (inward) geo.Quad(highA, highB, lowB, lowA, finish, solid, visible);
        else geo.Quad(lowA, lowB, highB, highA, finish, solid, visible);
    }

    private static void StepEnd(ColiseumGeometry geo, float angle, float inner, float outer, float y, bool positive)
    {
        var a = ColiseumGeometry.Polar(angle, inner, y);
        var b = ColiseumGeometry.Polar(angle, outer, y);
        Vector3 down = Vector3.down * 0.45f;
        if (positive) geo.Quad(a, b, b + down, a + down, ColiseumFinish.Edge, true);
        else geo.Quad(b, a, a + down, b + down, ColiseumFinish.Edge, true);
    }

    private static void Span(ColiseumGeometry geo, float angle, float startRadius, float startY, float endRadius, float endY)
    {
        Vector3 start = ColiseumGeometry.Polar(angle, startRadius, startY);
        Vector3 end = ColiseumGeometry.Polar(angle, endRadius, endY);
        float rad = angle * Mathf.Deg2Rad;
        Vector3 side = new Vector3(Mathf.Cos(rad), 0, -Mathf.Sin(rad));
        Vector3 half = side * (SpokeWidth * 0.5f);
        Vector3 down = Vector3.down * 0.52f;
        Vector3 leftStart = start - half, rightStart = start + half;
        Vector3 leftEnd = end - half, rightEnd = end + half;

        geo.Quad(leftStart, leftEnd, rightEnd, rightStart, ColiseumFinish.Obsidian, true);
        geo.Quad(leftStart + down, rightStart + down, rightEnd + down, leftEnd + down,
            ColiseumFinish.Edge, true);
        geo.Quad(leftStart, leftStart + down, leftEnd + down, leftEnd, ColiseumFinish.Metal, true);
        geo.Quad(rightEnd, rightEnd + down, rightStart + down, rightStart, ColiseumFinish.Metal, true);
        if (!geo.Visuals) return;

        // Two inset energy conduits and the split dark spine read all the way across
        // the bowl. Silver shoulders and cross ties reveal width when travelling fast.
        const float edge = SpokeWidth * 0.5f;
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Stripe(geo, start, end, sign * side, edge - 1.17f, edge - 0.76f, 0.016f, ColiseumFinish.Amber);
            Stripe(geo, start, end, sign * side, edge - 0.70f, edge - 0.62f, 0.026f, ColiseumFinish.Gold);
            Stripe(geo, start, end, sign * side, edge - 0.31f, edge - 0.10f, 0.021f, ColiseumFinish.Metal);
            Vector3 fascia = side * (sign * (edge + 0.018f));
            Vector3 upper = Vector3.down * 0.21f + fascia, lower = Vector3.down * 0.31f + fascia;
            if (sign > 0) geo.Quad(start + upper, end + upper, end + lower, start + lower, ColiseumFinish.Amber);
            else geo.Quad(start + lower, end + lower, end + upper, start + upper, ColiseumFinish.Amber);
        }
        int cells = Mathf.Max(1, Mathf.RoundToInt((endRadius - startRadius) / 4f));
        for (int i = 0; i < cells; i++)
        {
            float t = (i + 0.45f) / cells;
            Vector3 center = Vector3.Lerp(start, end, t);
            Vector3 next = center + (end - start).normalized * 0.12f;
            Stripe(geo, center, next, side, -3.22f, 3.22f, 0.033f, ColiseumFinish.Edge);
            if (i % 2 == 0)
                Stripe(geo, center, next, side, -0.14f, 0.14f, 0.043f, ColiseumFinish.Gold);
        }
        // The bus runs directly below the middle span. Major under-slung members
        // are confined to the outer and innermost crossings.
        if (endRadius <= 100f || startRadius >= 145f)
        {
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Vector3 lower = Vector3.Lerp(start, end, 0.5f) + side * (sign * 3.12f) + Vector3.down * 2.7f;
                geo.Beam(start + side * (sign * 3.22f) + down, lower, 0.38f, ColiseumFinish.Obsidian);
                geo.Beam(lower, end + side * (sign * 3.22f) + down, 0.38f, ColiseumFinish.Obsidian);
            }
        }
    }

    private static void Stripe(ColiseumGeometry geo, Vector3 start, Vector3 end, Vector3 side, float from,
        float to, float lift, ColiseumFinish finish)
    {
        Vector3 up = Vector3.up * lift;
        Vector3 a = start + side * from + up, b = end + side * from + up;
        Vector3 c = end + side * to + up, d = start + side * to + up;
        if (Vector3.Cross(b - a, c - a).y >= 0f) geo.Quad(a, b, c, d, finish);
        else geo.Quad(d, c, b, a, finish);
    }

    private static void MarkThreshold(ColiseumGeometry geo, float angle, float r, float lipRadius, float y)
    {
        Vector3 center = ColiseumGeometry.Polar(angle, r, y + 0.025f);
        Vector3 outward = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
        Vector3 right = Quaternion.Euler(0f, angle, 0f) * Vector3.right;
        // Frame the entire approach with a dark flared shoulder and a short cool inset.
        // The noses stop on the actual lip where the amber span takes over.
        Vector3 lip = ColiseumGeometry.Polar(angle, lipRadius + 0.12f, center.y);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Vector3 side = right * sign;
            Vector3 entry = center + outward * 1.6f + side * 3.75f;
            Vector3 nose = lip + side * 3.15f;
            Vector3 accentStart = Vector3.Lerp(entry, nose, 0.42f);
            Stripe(geo, entry, nose, side, -0.48f, 0.47f, 0.018f, ColiseumFinish.Edge);
            Stripe(geo, entry, nose, side, 0.18f, 0.34f, 0.037f, ColiseumFinish.Metal);
            Stripe(geo, accentStart, nose, side, -0.25f, 0.04f, 0.055f, ColiseumFinish.Cyan);
        }
        for (int i = 0; i < 3; i++)
        {
            Vector3 at = center - outward * (i * 1.12f) + Vector3.up*.035f;
            Vector3 tip = at - outward*.72f;
            Vector3 back = outward*.22f;
            Vector3 left = at-right*1.55f, rightWing = at+right*1.55f;
            var paint = new Mesh { name = "Terrace threshold arrow" };
            paint.vertices = new[]{left,left+back,tip+back,tip,rightWing+back,rightWing};
            paint.triangles = new[]{0,1,2,0,2,3,3,2,4,3,4,5};
            paint.RecalculateNormals();
            geo.Root.GetComponent<ColiseumMeshLifetime>().Own(paint);
            var marking = new GameObject(paint.name,typeof(MeshFilter),typeof(MeshRenderer));
            marking.transform.SetParent(geo.Root,false);
            marking.GetComponent<MeshFilter>().sharedMesh = paint;
            var ink = marking.GetComponent<MeshRenderer>();
            ink.sharedMaterial = geo.Material(ColiseumFinish.Gold);
            geo.RegisterMarking(ink,tip);
        }
    }
}
