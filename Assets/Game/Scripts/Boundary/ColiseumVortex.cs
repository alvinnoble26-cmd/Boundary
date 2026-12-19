using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Inner approach, fragmented basalt shelves and the visual singularity beneath the kill plane.</summary>
public sealed class ColiseumVortex : MonoBehaviour
{
    public const float CoreY = -93f;
    public const float LandingRadius = 55f;
    public const float LandingY = -10f;

    // Clockwise from overhead. The long faces leave clean launch edges.
    private static readonly Vector2[] Cut =
    {
        new Vector2(-0.61f,-1f), new Vector2(-1f,-0.43f), new Vector2(-0.96f,0.64f),
        new Vector2(-0.54f,1f), new Vector2(0.54f,0.95f), new Vector2(1f,0.58f),
        new Vector2(0.93f,-0.55f), new Vector2(0.39f,-0.98f)
    };

    private Material diskMaterial;

    public static void Build(ColiseumGeometry geo)
    {
        for (int sector = 0; sector < 8; sector++)
        {
            float degrees = sector * 45f;
            for (int step = 0; step < 4; step++)
            {
                bool bridgeHead = step == 0;
                float angle = degrees + step * 11.25f;
                float height = bridgeHead ? LandingY : LandingY - 1f;
                Vector3 top = ColiseumGeometry.Polar(angle, LandingRadius, height);
                float halfDepth = bridgeHead ? 8.2f : 4.0f + 0.3f * ((sector + step) % 3);
                // Changing the exposed underside never moves the jump or boarding edge.
                // Mix shallow broken floor plates with cross-sections of entire buildings.
                int fracture = (sector * 11 + step * 7 + sector * step) % 9;
                float depth = bridgeHead ? 14f : 3.6f + fracture * 2.65f;
                AddSlab(geo, top, angle, bridgeHead ? 6.3f : 4.6f, halfDepth,
                    depth, sector * 4 + step, true, bridgeHead);
            }
            AddSlab(geo, ColiseumGeometry.Polar(degrees, 43f, -12f), degrees + 4f,
                3.9f, 3.6f, 10f + sector % 4, sector + 32, true, false);
            AddSlab(geo, ColiseumGeometry.Polar(degrees, 33f, -14f), degrees - 5f,
                3.1f, 3.3f, 7f + sector % 3, sector + 40, true, false);
        }

        if (!geo.Visuals) return;
        // Chips are below the traversable routes. Their silhouettes add depth without false footholds.
        var random = new System.Random(748173);
        for (int i = 0; i < 61; i++)
        {
            float angle = (float)random.NextDouble() * 360f;
            float radius = 27f + (float)random.NextDouble() * 38f;
            float height = -30f - (float)random.NextDouble() * 32f;
            float width = 0.27f + (float)random.NextDouble() * 1.16f;
            AddSlab(geo, ColiseumGeometry.Polar(angle, radius, height), angle + 35f,
                width, width * 0.69f, width * (2.2f + (float)random.NextDouble() * 2.0f), i, false, false);
        }
        // Torn city blocks orbit below the lethal horizon. Their pitched roofs and
        // torn floors frame the bright disk from the rim, outside every playable lane.
        AddFallenBlock(geo, new Vector3(-88f,-94f,-7f), new Vector3(34f,39f,20f),
            Quaternion.Euler(11f,22f,-24f), 0);
        AddFallenBlock(geo, new Vector3(-34f,-90f,45f), new Vector3(12f,23f,9f),
            Quaternion.Euler(-17f,-18f,8f), 1);
        AddFallenBlock(geo, new Vector3(41f,-89f,-54f), new Vector3(16f,27f,12f),
            Quaternion.Euler(8f,-31f,32f), 2);
        AddShearedStationWing(geo);
        CreateAccretionVolume(geo.Root);
    }

    // A split terminal hall rotates away from the west wreck. Its two portal
    // frames retain a real opening through which the hot basin is visible.
    private static void AddShearedStationWing(ColiseumGeometry g)
    {
        Vector3 center = new Vector3(-82f,-79f,19f);
        Quaternion rotation = Quaternion.Euler(5f,-23f,-22f);
        Vector3 At(float x,float y,float z) => center + rotation * new Vector3(x * 1.24f, y * 1.09f, z);
        for (int side = -1; side <= 1; side += 2)
        {
            float z = side * 7.1f;
            void Facade(Vector3 a, Vector3 b, Vector3 c, Vector3 d, ColiseumFinish finish)
            {
                if (side > 0) g.Quad(a, b, c, d, finish);
                else g.Quad(d, c, b, a, finish);
            }
            Facade(At(-15f,1f,z),At(-13f,-8f,z),At(-5f,-12f,z),At(-5f,7f,z),ColiseumFinish.Obsidian);
            Facade(At(9f,11f,z),At(9f,-10f,z),At(15f,-6f,z),At(16f,12f,z),ColiseumFinish.Slate);
            Facade(At(-5f,7f,z),At(-5f,4f,z),At(9f,7f,z),At(9f,11f,z),ColiseumFinish.Metal);
            Facade(At(-5f,-6f,z),At(-5f,-12f,z),At(9f,-10f,z),At(9f,-5f,z),ColiseumFinish.Obsidian);
            // Broken jambs sit proud of the walls. One leans out of the frame.
            float face = z + side * 0.35f;
            g.Beam(At(-5.2f,5.8f,face),At(-5.8f,-8.4f,face),0.92f,ColiseumFinish.Magenta);
            g.Beam(At(10f,8.9f,face),At(11f,-6.8f,face),0.52f,ColiseumFinish.Violet);
            for (int bay = 0; bay < 3; bay++)
            {
                float x = -1.4f + 3.7f * bay;
                g.Beam(At(x,5.5f + bay * 0.7f,face),At(x + 0.5f, -5f + bay * 1.8f,face),
                    0.45f,ColiseumFinish.Metal);
            }
        }
        g.Quad(At(-15f,1f,-7.1f),At(-15f,1f,7.1f),At(-5f,7f,7.1f),At(-5f,7f,-7.1f),ColiseumFinish.Slate);
        g.Quad(At(-5f,7f,-7.1f),At(-5f,7f,7.1f),At(16f,12f,7.1f),At(16f,12f,-7.1f),ColiseumFinish.Obsidian);
        g.Quad(At(16f,12f,-7.1f),At(16f,12f,7.1f),At(15f,-6f,7.1f),At(15f,-6f,-7.1f),ColiseumFinish.Obsidian);
        g.Quad(At(-15f,1f,-7.1f),At(-13f,-8f,-7.1f),At(-13f,-8f,7.1f),At(-15f,1f,7.1f),ColiseumFinish.Metal);
        g.Beam(At(-12f,-6f,-5f),At(-16f,-17f,-9f),0.86f,ColiseumFinish.Cyan);
        g.Beam(At(13f,-6.7f,-6.3f),At(7f,-21f,-19f),0.82f,ColiseumFinish.Edge);
        // Scattered pieces below the break line get progressively smaller.
        for (int i = 0; i < 9; i++)
        {
            Vector3 shard = At(19f + (i * 13 % 25),-13f - i * 1.7f,-7f - (i * 11 % 26));
            float size = i % 4 == 0 ? 2.2f : 0.68f + 0.16f * (i % 3);
            Vector3 a = shard + rotation * new Vector3(-size,-size,0f);
            Vector3 b = shard + rotation * new Vector3(size,0f,-size * 0.7f);
            Vector3 c = shard + rotation * new Vector3(size * 0.17f,0f,size);
            Vector3 tip = shard + rotation * new Vector3(size * 0.65f,size * 3.5f,size * 0.25f);
            g.Tri(b,a,tip,ColiseumFinish.Obsidian);
            g.Tri(c,b,tip,i == 4 ? ColiseumFinish.Violet : ColiseumFinish.Metal);
            g.Tri(a,c,tip,ColiseumFinish.Slate);
            g.Tri(a,b,c,ColiseumFinish.Edge);
            if (i == 0) g.Beam(Vector3.Lerp(b,tip,0.12f),Vector3.Lerp(b,tip,0.58f),0.17f,ColiseumFinish.Cyan);
        }
    }

    private static void AddFallenBlock(ColiseumGeometry geo, Vector3 center, Vector3 size, Quaternion tilt, int style)
    {
        Vector3 At(float x, float y, float z) => center + tilt * Vector3.Scale(new Vector3(x,y,z), size);
        Vector3 Roof(Vector2 corner) => At(corner.x * 0.49f, 0.38f + corner.x * 0.05f, corner.y * 0.47f);
        Vector3 BrokenFloor(int i)
        {
            Vector2 v = Cut[i];
            return At(v.x * 0.46f, -0.23f - ((i * 5 + style) % 4) * 0.037f, v.y * 0.42f);
        }
        for (int i = 0; i < Cut.Length; i++)
        {
            int j = (i + 1) % Cut.Length;
            Vector2 a = Cut[i], b = Cut[j];
            Vector3 roofA = Roof(a), roofB = Roof(b), floorA = BrokenFloor(i), floorB = BrokenFloor(j);
            Vector3 tornA = At(a.x * 0.36f + 0.055f, -0.43f - ((i + style) % 3) * 0.10f, a.y * 0.28f);
            Vector3 tornB = At(b.x * 0.36f + 0.055f, -0.43f - ((j + style) % 3) * 0.10f, b.y * 0.28f);
            geo.Tri(At(-0.05f,0.475f,0.04f), roofA, roofB, ColiseumFinish.Slate);
            geo.Quad(roofA, floorA, floorB, roofB, i % 3 == 1 ? ColiseumFinish.Slate : ColiseumFinish.Obsidian);
            geo.Quad(floorA, tornA, tornB, floorB, ColiseumFinish.Metal);
            geo.Tri(tornA, At(0.07f,-0.66f,-0.11f), tornB, ColiseumFinish.Obsidian);

            // The remaining occupied floors are interrupted by blackened wall bays.
            // A few fractured mullions run beyond the deckline into the torn keel.
            Vector3 outside = Vector3.ProjectOnPlane((roofA + roofB) * 0.5f - center,
                tilt * Vector3.up).normalized * 0.11f;
            if ((i + style) % 3 == 1)
                geo.Beam(roofA + outside, Vector3.Lerp(tornA, floorA, 0.24f) + outside, 0.31f, ColiseumFinish.Metal);
            if (style == 0 && (i == 0 || i == 5 || i == 6))
            {
                // Exposed service shafts interrupt the surviving horizontal floor plates.
                Vector3 lintel = Vector3.Lerp(roofA, roofB, 0.63f);
                Vector3 sill = Vector3.Lerp(floorA, floorB, 0.63f);
                geo.Beam(lintel + outside * 3f, sill + outside * 3f, 0.74f, ColiseumFinish.Edge);
                geo.Beam(Vector3.Lerp(lintel, sill, 0.12f) + outside * 7f,
                    Vector3.Lerp(lintel, sill, 0.74f) + outside * 7f, 0.32f, ColiseumFinish.Magenta);
            }
            for (int level = 0; level < 4 - style; level++)
            {
                float v = 0.17f + level * 0.18f;
                Vector3 la = Vector3.Lerp(roofA, floorA, v) + outside, lb = Vector3.Lerp(roofB, floorB, v) + outside;
                Vector3 da = Vector3.Lerp(roofA, floorA, v + 0.065f) + outside;
                Vector3 db = Vector3.Lerp(roofB, floorB, v + 0.065f) + outside;
                var finish = (i + level + style) % 4 == 1 ? ColiseumFinish.Cyan : ColiseumFinish.Edge;
                if (style == 0 && i >= 5 && level < 3) finish = ColiseumFinish.Violet;
                geo.Quad(Vector3.Lerp(la,lb,0.07f), Vector3.Lerp(da,db,0.07f),
                    Vector3.Lerp(da,db,0.74f), Vector3.Lerp(la,lb,0.74f), finish);
                if ((i + level) % 4 == 0)
                    geo.Beam(Vector3.Lerp(la,lb,0.83f), Vector3.Lerp(la,lb,0.93f), 0.23f, ColiseumFinish.Magenta);
            }
        }
        if (style == 0)
        {
            // A peeled floor stack hangs beside the exposed core, linked by torn
            // structural members. Its offset tooth breaks the silhouette on the sky.
            Vector3 wing = At(-0.51f,-0.04f,-0.25f);
            Quaternion folded = tilt * Quaternion.Euler(18f, -19f, 21f);
            Vector3 plate = new Vector3(14f, 1.15f, 15f);
            for (int storey = 0; storey < 3; storey++)
            {
                Vector3 deck = wing + folded * new Vector3(-storey * 0.72f, storey * 3.65f, storey * 0.44f);
                geo.Box(deck, plate, folded, ColiseumFinish.Obsidian);
                Vector3 mullion = deck + folded * new Vector3(-5.9f,1.86f,-6.9f);
                geo.Box(mullion, new Vector3(0.68f,3.66f,0.72f), folded, ColiseumFinish.Metal);
                geo.Beam(deck + folded * new Vector3(-6.9f,0.62f,-7.45f),
                    deck + folded * new Vector3(2.7f,0.62f,-7.45f), 0.20f, ColiseumFinish.Cyan);
            }
            geo.Beam(At(-0.33f,-0.24f,-0.3f), wing + folded * new Vector3(-3f,0,-4.9f),
                0.68f, ColiseumFinish.Metal);
            geo.Beam(At(-0.38f,0.06f,-0.25f), wing + folded * new Vector3(-5f,7.8f,1.9f),
                0.48f, ColiseumFinish.Obsidian);
        }
        for (int i = 0; i < 3; i++)
        {
            float x = -0.31f + 0.24f * i;
            geo.Beam(At(x,-0.35f,-0.28f), At(x + 0.07f, -0.78f + 0.09f * ((style + i) % 3), -0.30f),
                0.26f + 0.08f * style, ColiseumFinish.Obsidian);
        }
    }

    private static void AddSlab(ColiseumGeometry geo, Vector3 top, float angle, float halfWidth,
        float halfDepth, float depth, int variation, bool walkable, bool landing)
    {
        Quaternion heading = Quaternion.Euler(0, angle, 0);
        bool tornShelf = walkable && !landing;
        float lean = Mathf.Sin(variation * 2.19f) * (tornShelf ? 0.61f : 0.23f);
        float toeWidth = tornShelf ? 0.12f + 0.18f * (variation % 5) : 0.25f;
        Vector3 shoulder = top + Vector3.down * Mathf.Min(0.28f, depth * 0.05f);
        Vector3 belt = top + heading * new Vector3(lean * halfWidth * 0.45f, -depth * 0.44f, halfDepth * 0.07f);
        Vector3 toe = top + heading * new Vector3(lean * halfWidth, -depth, halfDepth * -0.18f);
        Vector3 LocalCorner(int i)
        {
            float jitter = 1f + 0.045f * Mathf.Sin(i * 4.17f + variation * 1.73f);
            return heading * new Vector3(Cut[i].x * halfWidth * jitter, 0f, Cut[i].y * halfDepth * jitter);
        }

        Vector3 Surface(int corner) => top + 0.95f * LocalCorner(corner);
        Vector3 BrokenToe(int corner, Vector3 offset)
        {
            // The broken floor slopes down to a torn corner; the opposite wall is sheared short.
            float breakHeight = tornShelf ? 0.22f * depth * Cut[corner].x * Mathf.Sign(lean) : 0f;
            return toe + offset * toeWidth + Vector3.up * breakHeight;
        }
        // Three broad deck plates fill the same bevelled octagon. The ink follows
        // real panel seams instead of exposing a radial triangle fan on every roof.
        geo.Quad(Surface(0), Surface(1), Surface(6), Surface(7), ColiseumFinish.Slate, walkable);
        geo.Quad(Surface(1), Surface(2), Surface(5), Surface(6), ColiseumFinish.Slate, walkable);
        geo.Quad(Surface(2), Surface(3), Surface(4), Surface(5), ColiseumFinish.Slate, walkable);
        // Former rooms cantilever from individual broken floor plates. Retain
        // every original jump edge, including the eight junctions and inward steps.
        if (tornShelf && variation < 32)
        {
            int cut = (variation + variation / 4) % 4;
            int edge = (cut & 1) == 0 ? 3 : 7;
            Vector3 a = top + LocalCorner(edge);
            Vector3 b = top + LocalCorner((edge + 1) % Cut.Length);
            Vector3 outward = heading * (edge == 3 ? Vector3.forward : Vector3.back);
            if (cut == 0)
                DeckWing(geo,a,b,outward,0.03f,0.83f,5.3f,2.55f,3.7f);
            else if (cut == 1)
            {
                DeckWing(geo,a,b,outward,0.0f,0.32f,4.8f,4.3f,4.6f);
                DeckWing(geo,a,b,outward,0.65f,0.99f,3.6f,4.0f,2.3f);
            }
            else if (cut == 2)
            {
                DeckWing(geo,a,b,outward,0.02f,0.50f,2.25f,2.25f,2.8f);
                DeckWing(geo,a,b,outward,0.50f,0.98f,4.9f,4.9f,4.1f);
            }
            else
                DeckWing(geo,a,b,outward,0.25f,0.99f,2.35f,5.45f,3.25f);
        }
        int district = variation / 4;
        int brokenFace = (district * 3 + 5) % Cut.Length;
        for (int i = 0; i < Cut.Length; i++)
        {
            int j = (i + 1) % Cut.Length;
            Vector3 a = LocalCorner(i), b = LocalCorner(j);
            Vector3 topA = top + a, topB = top + b;
            Vector3 inA = top + a * 0.95f, inB = top + b * 0.95f;
            Vector3 rimA = shoulder + a * 1.02f, rimB = shoulder + b * 1.02f;
            Vector3 beltA = belt + a * (0.81f + 0.04f * ((variation + i) % 3));
            Vector3 beltB = belt + b * (0.81f + 0.04f * ((variation + j) % 3));
            Vector3 toeA = BrokenToe(i, a), toeB = BrokenToe(j, b);
            // The collider uses the actual perimeter including every bevel and underside.
            geo.Quad(inA, topA, topB, inB, ColiseumFinish.Edge, walkable);
            geo.Quad(topA, rimA, rimB, topB, ColiseumFinish.Metal, walkable);
            if (landing && (i == brokenFace || i == (brokenFace + 2 + district % 3) % Cut.Length))
            {
                RecessedFacade(geo, rimA, beltA, beltB, rimB, top, district, i == brokenFace);
                if (geo.Visuals && i == brokenFace)
                {
                    // A torn corner column trails below each surviving edge, with a
                    // distinct break length and a few live luminous conduits.
                    Vector3 tip = Vector3.Lerp(beltA, toeA, 0.39f + 0.08f * (district % 5));
                    Vector3 outwards = Vector3.ProjectOnPlane(rimA - top, Vector3.up).normalized;
                    geo.Beam(rimA + outwards * 0.08f, tip, 0.22f, ColiseumFinish.Metal);
                    geo.Beam(Vector3.Lerp(rimA, tip, 0.21f) + outwards * 0.15f,
                        Vector3.Lerp(rimA, tip, 0.59f) + outwards * 0.15f, 0.095f, ColiseumFinish.Cyan);
                }
            }
            else
            {
                geo.Tri(rimA, beltA, beltB, ColiseumFinish.Obsidian, walkable);
                geo.Tri(rimA, beltB, rimB, (variation + i) % 3 == 0 ? ColiseumFinish.Slate : ColiseumFinish.Obsidian, walkable);
            }
            geo.Quad(beltA, toeA, toeB, beltB, (i + variation) % 3 == 1 ? ColiseumFinish.Edge : ColiseumFinish.Obsidian, walkable);
            geo.Tri(toe, toeB, toeA, ColiseumFinish.Obsidian, walkable);

            if (geo.Visuals && tornShelf && depth > 8f && variation % 3 != 0 && (i == 1 || i == 5))
            {
                // A thin peeled wall remains suspended from two original corners.
                // Its top attachment is below the bevel and has no horizontal shelf.
                Vector3 outward = Vector3.ProjectOnPlane((rimA + rimB) * 0.5f - top, Vector3.up).normalized;
                Vector3 headA = Vector3.Lerp(rimA,beltA,0.16f) + outward * 0.10f;
                Vector3 headB = Vector3.Lerp(rimB,beltB,0.16f) + outward * 0.10f;
                float reach = (variation + i) % 2 == 0 ? 0.72f : 0.42f;
                Vector3 tailA = Vector3.Lerp(beltA,toeA,reach) + outward * 0.65f;
                Vector3 tailB = Vector3.Lerp(beltB,toeB,reach * 0.56f) + outward * 0.42f;
                geo.Quad(headA,tailA,tailB,headB,ColiseumFinish.Metal);
                Vector3 topRail = Vector3.Lerp(headA,headB,0.28f) + outward * 0.055f;
                Vector3 footRail = Vector3.Lerp(tailA,tailB,0.28f) + outward * 0.055f;
                geo.Beam(Vector3.Lerp(topRail,footRail,0.18f),Vector3.Lerp(topRail,footRail,0.65f),
                    0.12f,variation % 4 == 0 ? ColiseumFinish.Cyan : ColiseumFinish.Violet);
            }

            // Sporadic incandescent veins descend the inward-facing broken faces.
            if (geo.Visuals && depth > 6f && i == (variation % 2 == 0 ? 7 : 0))
            {
                float seamWidth = 0.025f;
                geo.Quad(Vector3.Lerp(rimA,rimB,0.47f) + a * 0.007f,
                    Vector3.Lerp(beltA,beltB,0.57f) + a * 0.007f,
                    Vector3.Lerp(beltA,beltB,0.57f + seamWidth) + a * 0.007f,
                    Vector3.Lerp(rimA,rimB,0.47f + seamWidth) + a * 0.007f, ColiseumFinish.Amber);
            }
        }
        if (!walkable || !geo.Visuals) return;

        // Painted chevrons face the bridge. Limit the second stripe to major landing pads.
        Vector3 inward = heading * Vector3.back, side = heading * Vector3.right;
        Vector3 nose = top + inward * (halfDepth * 0.55f) + Vector3.up * 0.045f;
        float span = landing ? 1.55f : 0.62f;
        for (int stripe = 0; stripe < (landing ? 2 : 1); stripe++)
        {
            Vector3 tip = nose - stripe * inward * 0.46f;
            geo.Beam(tip - inward * 0.56f - side * span, tip, 0.095f, ColiseumFinish.Cyan);
            geo.Beam(tip, tip - inward * 0.56f + side * span, 0.095f, ColiseumFinish.Cyan);
        }
    }

    private static void DeckWing(ColiseumGeometry g, Vector3 baseA, Vector3 baseB, Vector3 outward,
        float start, float end, float reachA, float reachB, float keel)
    {
        Vector3 a = Vector3.Lerp(baseA,baseB,start), b = Vector3.Lerp(baseA,baseB,end);
        Vector3 farA = a + outward * reachA, farB = b + outward * reachB;
        // The same face is submitted to the rendered and dedicated-server meshes.
        Vector3 ribA = Vector3.Lerp(farA,a,0.35f) - Vector3.up * keel;
        Vector3 ribB = Vector3.Lerp(farB,b,0.35f) - Vector3.up * (keel * 0.72f);
        Vector3 rootA = a - Vector3.up * keel, rootB = b - Vector3.up * (keel * 0.72f);
        g.Quad(a,farA,farB,b,ColiseumFinish.Slate,true);
        g.Quad(farA,ribA,ribB,farB,ColiseumFinish.Metal,true);
        g.Quad(a,rootA,ribA,farA,ColiseumFinish.Obsidian,true);
        g.Quad(farB,ribB,rootB,b,ColiseumFinish.Edge,true);
        g.Quad(ribB,ribA,rootA,rootB,ColiseumFinish.Obsidian,true);
        if (g.Visuals)
            g.Beam(Vector3.Lerp(farA,ribA,0.23f),Vector3.Lerp(farB,ribB,0.23f),
                0.13f,ColiseumFinish.Cyan);
    }

    private static void RecessedFacade(ColiseumGeometry geo, Vector3 a, Vector3 b, Vector3 c,
        Vector3 d, Vector3 slabCenter, int district, bool main)
    {
        // a,d are the upper corners. Leave a deep, open window bay with real jambs
        // and a rear wall. A ray or a player against it meets the visible enclosure.
        Vector3 Face(float u, float v) => Vector3.Lerp(Vector3.Lerp(a, d, u), Vector3.Lerp(b, c, u), v);
        float left = 0.11f + 0.047f * (district % 3);
        float right = main ? 0.88f : 0.75f;
        float upper = main ? 0.15f : 0.33f;
        float lower = 0.81f - 0.06f * ((district + 2) % 4);
        Vector3 tl = Face(left, upper), tr = Face(right, upper), bl = Face(left, lower), br = Face(right, lower);
        geo.Quad(a, b, bl, tl, ColiseumFinish.Slate, true);
        geo.Quad(b, c, br, bl, ColiseumFinish.Obsidian, true);
        geo.Quad(d, tr, br, c, ColiseumFinish.Metal, true);
        geo.Quad(a, tl, tr, d, ColiseumFinish.Obsidian, true);
        Vector3 inward = Vector3.ProjectOnPlane(slabCenter - (a + d) * 0.5f, Vector3.up).normalized;
        Vector3 recess = inward * (main ? 0.68f : 0.42f);
        geo.Quad(tl, bl, bl + recess, tl + recess, ColiseumFinish.Edge, true);
        geo.Quad(bl, br, br + recess, bl + recess, ColiseumFinish.Metal, true);
        geo.Quad(br, tr, tr + recess, br + recess, ColiseumFinish.Edge, true);
        geo.Quad(tr, tl, tl + recess, tr + recess, ColiseumFinish.Metal, true);
        geo.Quad(tl + recess, bl + recess, br + recess, tr + recess, ColiseumFinish.Obsidian, true);
        if (!geo.Visuals) return;

        int bays = main ? 2 + district % 3 : 2;
        Vector3 inset = recess - inward * 0.07f;
        for (int bay = 0; bay < bays; bay++)
        {
            float u = (bay + 0.18f) / bays;
            Vector3 lintel = Vector3.Lerp(tl, tr, u), sill = Vector3.Lerp(bl, br, u);
            geo.Beam(lintel + inset, sill + inset, 0.105f, ColiseumFinish.Metal);
            if ((bay + district) % 3 == 0) continue;
            float other = (bay + 0.80f) / bays;
            Vector3 farLintel = Vector3.Lerp(tl, tr, other), farSill = Vector3.Lerp(bl, br, other);
            Vector3 lamp = inset - inward * 0.06f;
            geo.Quad(Vector3.Lerp(lintel, sill, 0.24f) + lamp, Vector3.Lerp(lintel, sill, 0.49f) + lamp,
                Vector3.Lerp(farLintel, farSill, 0.49f) + lamp, Vector3.Lerp(farLintel, farSill, 0.24f) + lamp,
                district == 3 && !main ? ColiseumFinish.Amber : ColiseumFinish.Cyan);
        }
    }

    private static void CreateAccretionVolume(Transform parent)
    {
        var shell = new GameObject("Accretion disk and photon ring");
        shell.transform.SetParent(parent, false);
        shell.transform.localPosition = Vector3.up * CoreY;
        // Larger than the tiled disk's radial cutoff and photon corona's vertical reach.
        shell.transform.localScale = new Vector3(208f, 92f, 208f);
        var view = shell.AddComponent<ColiseumVortex>();
        var shader = Resources.Load<Shader>("Boundary/ColiseumAccretion");
        view.diskMaterial = new Material(shader) { name = "Orange-gold accretion" };
        shell.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        var renderer = shell.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = view.diskMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        CreateOuterPlume(parent, shader);
    }

    // A stream leaves the disk, winds around its west limb, then rises behind the
    // largest wreck. It occupies a fixed curve in the basin from every viewpoint.
    private static readonly Vector3[] PlumePath =
    {
        new(-48f,-99f,-13f), new(-78f,-106f,-1f), new(-105f,-110f,12f),
        new(-121f,-103f,7f), new(-128f,-99f,7f), new(-123f,-96f,23f),
        new(-132f,-89f,37f), new(-133f,-83f,51f), new(-143f,-74f,70f),
        new(-156f,-71f,97f)
    };

    private static Vector3 PlumeSpine(float progress)
    {
        float u = Mathf.Clamp01(progress) * (PlumePath.Length - 1);
        int j = Mathf.Min((int)u, PlumePath.Length - 2);
        float f = u - j;
        Vector3 a = PlumePath[Mathf.Max(0, j - 1)], b = PlumePath[j];
        Vector3 c = PlumePath[j + 1], d = PlumePath[Mathf.Min(j + 2, PlumePath.Length - 1)];
        return 0.5f * (2f*b + (-a+c)*f + (2f*a-5f*b+4f*c-d)*(f*f) + (-a+3f*b-3f*c+d)*(f*f*f));
    }

    private static void CreateOuterPlume(Transform parent, Shader shader)
    {
        const int sections = 45, sides = 10, stride = sides + 1;
        var vertices = new Vector3[(sections + 1) * stride];
        var normals = new Vector3[vertices.Length];
        var uv = new Vector2[vertices.Length];
        var indices = new int[sections * sides * 6];
        for (int j = 0; j <= sections; j++)
        {
            float t = j / (float)sections;
            Vector3 center = PlumeSpine(t);
            Vector3 tangent = (PlumeSpine(t + 0.002f) - PlumeSpine(t - 0.002f)).normalized;
            Vector3 side = Vector3.Cross(tangent, Vector3.up).normalized;
            Vector3 rise = Vector3.Cross(tangent, side);
            float radius = (3.2f + 5.1f * Mathf.Sin(Mathf.PI * t)) *
                Mathf.Lerp(1f, 0.23f, Mathf.InverseLerp(0.79f, 1f, t));
            for (int i = 0; i <= sides; i++)
            {
                float around = i / (float)sides;
                float angle = around * (2f * Mathf.PI);
                Vector3 radial = side * Mathf.Cos(angle) + rise * Mathf.Sin(angle);
                int a = j * stride + i;
                vertices[a] = center + radial * (radius * (0.91f + 0.09f * Mathf.Sin(angle * 3f + t * 23f)));
                normals[a] = radial;
                uv[a] = new Vector2(t, around);
                if (j == sections || i == sides) continue;
                int k = (j * sides + i) * 6;
                indices[k] = a; indices[k+1] = a+1; indices[k+2] = a+stride+1;
                indices[k+3] = a; indices[k+4] = a+stride+1; indices[k+5] = a+stride;
            }
        }
        var mesh = new Mesh { name = "Outer accretion plume", vertices = vertices, normals = normals, uv = uv, triangles = indices };
        mesh.UploadMeshData(true);
        var material = new Material(shader) { name = "Airborne copper filament", renderQueue = 2982 };
        material.EnableKeyword("COLISEUM_OUTFLOW");
        var lifetime = parent.GetComponent<ColiseumMeshLifetime>();
        lifetime.Own(mesh);
        lifetime.Own(material);
        var obj = new GameObject("Rising accretion plume");
        obj.transform.SetParent(parent, false);
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private void OnDestroy()
    {
        if (!diskMaterial) return;
        if (Application.isPlaying) Destroy(diskMaterial);
        else DestroyImmediate(diskMaterial);
    }
}
