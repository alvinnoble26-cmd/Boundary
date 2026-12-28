using UnityEngine;

// The skyline continues below the promenades. These inhabited stacks hang from the
// existing public decks and leave both the orbital transit envelope and the core open.
public static class ColiseumUndercity
{
    public static void Build(ColiseumGeometry g)
    {
        var rng = new System.Random(42371);
        for (int band = 0; band < 3; band++)
        {
            int count = 19 + 3 * band;
            float radius = band == 0 ? 102f : band == 1 ? 146f : 202f;
            float ceiling = band == 0 ? -4.5f : band == 1 ? 3.5f : 10.4f;
            for (int slot = 0; slot < count; slot++)
            {
                float angle = (slot + 0.29f + (float)rng.NextDouble() * 0.37f) * 360f / count;
                float width = 10f + 10f * (float)rng.NextDouble();
                float depth = band == 0 ? 9f : band == 1 ? 10f : 14f;
                float height = 21f + 39f * (float)rng.NextDouble();
                // A clear foreground aperture frames the accretion disk.
                if (angle > 167f && angle < 205f) continue;
                g.BeginTower(Quaternion.Euler(0,angle,0), suspended:true);
                Stack(g, ColiseumGeometry.Polar(angle, radius, ceiling),
                    Quaternion.Euler(0, angle, 0), width, depth, height, slot + 3 * band);
                g.EndTower();
            }
        }

        // Free-standing inhabited fragments break up the concentric streets in the
        // reference vista. Their footprints lie between the actual crossing and launch lanes.
        Apartment(g, new Vector3(-41, 31, 72), 14, 72, 31, true);
        Apartment(g, new Vector3(-24, 22, 78), 10, 53, 28, false);
        Apartment(g, new Vector3(49, 43, 153), 17, 82, 17, true);
        Apartment(g, new Vector3(-135, 64, -105), 17, 89, 49, false);
        Apartment(g, new Vector3(69, 36, -148), 13, 72, 11, true);
        Apartment(g, new Vector3(12, -19, -68), 8, 25, 16, false);
        Apartment(g, new Vector3(-36, -23, -19), 9, 29, 21, true);
        if (g.Visuals)
        {
            SurveyShip(g, new Vector3(-275f, 52f, 173f), 103f, 5.4f);
            SurveyShip(g, new Vector3(74f, 73f, 340f), -111f, 6.8f);
            SurveyShip(g, new Vector3(326f, 54f, -22f), 20f, 6.2f);
        }

        // Buildings on the far side rise through the skyline in the gap between the
        // tall landmarks. Their staggered shoulders retain a clear foreground crossing.
        for (int i = 0; i < 31; i++)
        {
            float angle = -75f + i * 5.0f + (float)rng.NextDouble() * 2f;
            float radius = 242f + (float)rng.NextDouble() * 32f;
            float top = 13f + (float)rng.NextDouble() * 69f;
            float w = 10f + (float)rng.NextDouble() * 16f;
            g.BeginTower(Quaternion.Euler(0,angle,0));
            Stack(g, ColiseumGeometry.Polar(angle, radius, top), Quaternion.Euler(0, angle, 0),
                w, w * 0.68f, top + 33f, i + 78);
            g.EndTower();
        }
    }

    // Six roofs in each radial band. Keep the station entrance and the foreground transit crossing open.
    public static readonly Vector3[] DistrictRoofs = {
        ColiseumGeometry.Polar(23, 76, 30), ColiseumGeometry.Polar(60, 76, 48),
        ColiseumGeometry.Polar(74, 76, 36), ColiseumGeometry.Polar(150, 76, 27),
        ColiseumGeometry.Polar(246, 76, 44), ColiseumGeometry.Polar(294, 76, 58),
        ColiseumGeometry.Polar(36, 132, 46), ColiseumGeometry.Polar(81, 132, 32),
        ColiseumGeometry.Polar(129, 132, 60), ColiseumGeometry.Polar(204, 132, 34),
        ColiseumGeometry.Polar(262, 132, 52), ColiseumGeometry.Polar(307, 132, 40),
        ColiseumGeometry.Polar(8, 168, 52), ColiseumGeometry.Polar(67, 168, 38),
        ColiseumGeometry.Polar(99, 168, 27), ColiseumGeometry.Polar(233, 168, 46),
        ColiseumGeometry.Polar(262, 168, 33), ColiseumGeometry.Polar(306, 168, 61),
        ColiseumGeometry.Polar(20, 202, 34), ColiseumGeometry.Polar(76, 202, 54),
        ColiseumGeometry.Polar(154, 202, 40), ColiseumGeometry.Polar(194, 202, 30),
        ColiseumGeometry.Polar(253, 202, 59), ColiseumGeometry.Polar(332, 202, 45)
    };

    internal static void BuildDistricts(ColiseumGeometry g)
    {
        for (int i = 0; i < DistrictRoofs.Length; i++)
            Apartment(g, DistrictRoofs[i], i >= 6 && i < 12 ? 13f : 18f, DistrictRoofs[i].y + 26f, 81 + i, i % 3 != 0);
    }

    // Authored gaps between crossings, the express and the original Dyson roofs.
    // Pitch around local X before yaw so the crown always moves toward the core.
    private static readonly (float angle, float radius, float y, float tilt)[] Infill = {
        (15, 81, -20, 39), (34, 83, -17, 56), (82, 80, -16, 23),
        (107, 82, 1, 70), (122, 82, -7, 48), (163, 79, -23, 32),
        (204, 82, -8, 59), (218, 84, -14, 25), (238, 81, -12, 42),
        (260, 83, -5, 66), (289, 80, -19, 34), (346, 82, -10, 52),
        (19, 167, -34, 0), (55, 164, -27, 0), (79, 169, -29, 0),
        (112, 172, -23, 0), (146, 165, -17, 0), (158, 169, -32, 0),
        (247, 166, -26, 0), (283, 167, -30, 0), (296, 169, -24, 0),
        (339, 164, -33, 0), (32, 233, -18, 0), (84, 235, -24, 0),
        (118, 234, -16, 0), (142, 231, -27, 0), (212, 233, -22, 0),
        (238, 236, -19, 0), (276, 232, -25, 0), (320, 234, -21, 0),
        // Lean into the two open pockets between the radial bridges, then
        // populate the clear outer gaps without crossing the coach tracks.
        (192, 72, -18, 38), (278, 82, -21, 24),
        (32, 166, -26, 0), (128, 169, -26, 0), (198, 166, -26, 0), (214, 166, -26, 0),
        (240, 166, -26, 0), (276, 166, -26, 0), (326, 166, -26, 0), (350, 166, -26, 0),
        // South court. Stagger the five silhouettes to either side of the high
        // span. Leave the inner running lane and the radial approach open.
        (169.75f, 201, -16, 0), (174, 208, -14, 0), (183.75f, 207, -18, 0),
        (188.5f, 201, -14, 0), (176.3f, 197, -16, 0),
        // Jumpable roofs flanking the west, north, east and south station approaches.
        (193.8775f, 87.5557f, -18, 0), (168.5412f, 75.5050f, -16, 0),
        (138.7153f, 109.1238f, -24, 0), (173.1909f, 134.9518f, -21, 0), (164.4563f, 156.7323f, -17, 0),
        (186.0441f, 85.4751f, -18, 0), (141.5463f, 86.8332f, -16, 0),
        (151.3558f, 135.5950f, -22, 0), (159.5740f, 154.7288f, -20, 0),
        // Inward-leaning stacks between the spokes, then the middle and outer rings.
        (8.5f, 82, -22, 14), (98, 81, -15, 16), (307, 76, -13, 15), (325, 72, -11, 18),
        (25.5f, 164, -26, 0), (107, 164, -24, 0), (254, 164, -30, 0),
        (47, 230, -27, 0), (126, 230, -23, 0), (305, 230, -29, 0)
    };

    internal static void BuildInfill(ColiseumGeometry g)
    {
        for (int i = 0; i < Infill.Length; i++)
        {
            var site = Infill[i];
            Vector3 origin = ColiseumGeometry.Polar(site.angle, site.radius, site.y);
            Quaternion frame = Quaternion.Euler(0, site.angle, 0) *
                Quaternion.Euler(-Mathf.Min(70f, site.tilt), 0, 0) * Quaternion.Euler(0, (i * 17 % 35) - 17, 0);
            bool inner = site.tilt > 0;
            float width = (inner ? 6.4f : 9.6f) + (i * 13 % 31) * .145f;
            float depth = (inner ? 5.2f : 7.4f) + (i * 7 % 17) * .22f;
            float height = inner ? 28 + (i * 11 % 21) : 52 + (i * 17 % 38) + (site.radius > 216 ? 23 : 0);
            if (i>=54)
            {
                // The inner roofs lean over the gap. Keep the middle crowns
                // beneath the express loop and the outer silhouettes taller.
                (width, depth, height) = i switch
                {
                    54 => (6.3f, 5.7f, 36f),
                    55 => (6.5f, 5.4f, 38f),
                    56 => (6.6f, 6.1f, 34f),
                    57 => (6.1f, 5.2f, 32f),
                    58 => (11.4f, 9.3f, 65f),
                    59 => (10.8f, 8.7f, 56f),
                    60 => (12.5f, 9.7f, 76f),
                    61 => (14.5f, 11.6f, 89f),
                    62 => (12.4f, 10.4f, 77f),
                    _  => (15.2f, 12.2f, 97f)
                };
            }
            else if (i>=45)
            {
                // Keep the top within a normal jump of the adjacent station deck.
                (width, depth, height) = i switch
                {
                    45 => (11.6f, 8.8f, 51.5f),
                    46 => (12.8f, 7.9f, 48.5f),
                    47 => (8.1f, 9.2f, 56f),
                    48 => (10.2f, 6.8f, 53f),
                    49 => (9.4f, 11.7f, 50f),
                    50 => (8.2f, 7.4f, 52f),
                    51 => (9.3f, 6.6f, 47.5f),
                    52 => (8.6f, 7.6f, 55.5f),
                    _  => (8.4f, 7.8f, 55f)
                };
            }
            else if (i>=40)
            {
                width=8.35f+.41f*(i-40);
                depth=7.3f+.32f*((i+2)%5);
                height=i switch { 40=>58, 41=>69, 42=>55, 43=>63, _=>42 };
            }
            else if (i>=30)
            {
                width=inner ? 7.06f+.21f*(i-30) : 9.73f+.18f*(i-32);
                depth=Mathf.Min(depth,inner ? 6.1f : 9f);
                height=inner ? 32+i%3 : 50+(i*13%22);
            }
            int style = i % 5;
            var cladding = style switch {
                0 => ColiseumFinish.Slate, 1 => ColiseumFinish.Obsidian, 2 => ColiseumFinish.Metal,
                3 => ColiseumFinish.Obsidian, _ => ColiseumFinish.Edge
            };
            var light = (i % 4) switch {
                1 => ColiseumFinish.Amber, 2 => ColiseumFinish.Magenta, _ => ColiseumFinish.Cyan
            };
            Vector3 At(float x, float y, float z) => origin + frame * new Vector3(x, y, z);
            void Mass(float x, float bottom, float w, float h, float d, ColiseumFinish finish) =>
                g.FinishedPanel(At(x, bottom + h * .5f, 0), new Vector3(w, h, d), frame, finish);

            if (inner) light = ColiseumFinish.Cyan;
            g.BeginTower(frame, atVoid: inner);
            float shoulder = height * (.64f + .045f * style);
            Mass(0, 0, width, shoulder, depth, cladding);
            float crown = height - shoulder;
            // Asymmetric setback, fork, overhang, stairs and a recessed lantern.
            switch (style)
            {
                case 0:
                    Mass(-width * .14f, shoulder, width * .72f, crown, depth * .74f, ColiseumFinish.Obsidian);
                    break;
                case 1:
                    for (int s = -1; s <= 1; s += 2)
                        Mass(s * width * .31f, shoulder, width * .38f, crown * (s < 0 ? .68f : 1), depth * .85f, cladding);
                    break;
                case 2:
                    Mass(0, shoulder, width * .65f, crown * .55f, depth * .76f, ColiseumFinish.Edge);
                    Mass(0, shoulder + crown * .55f, width * 1.13f, crown * .45f, depth, cladding);
                    break;
                case 3:
                    for (int step = 0; step < 3; step++)
                        Mass(step * width * .08f, shoulder + step * crown / 3, width * (.88f - .16f * step),
                            crown / 3, depth * (.94f - .12f * step), step == 1 ? ColiseumFinish.Slate : cladding);
                    break;
                default:
                    Mass(0, shoulder, width * .78f, crown * .8f, depth * .78f, ColiseumFinish.Obsidian);
                    Mass(0, shoulder + crown * .8f, width, crown * .2f, depth, ColiseumFinish.Metal);
                    break;
            }

            // World-scale alloy panels under four different window rhythms. Quads
            // share the city palette batch and do not add individual light sources.
            for (int face = 0; face < 4; face++)
            {
                Quaternion yaw = frame * Quaternion.Euler(0, face * 90, 0);
                float span = face % 2 == 0 ? width : depth;
                float z = (face % 2 == 0 ? depth : width) * .5f;
                Vector3 Wall(float x, float y, float offset = .045f) => origin + yaw * new Vector3(x, y, z + offset);
                void Strip(float x, float y, float w, float h, ColiseumFinish tint)
                {
                    int count=Mathf.CeilToInt(h/3f);
                    for (int segment=0;segment<count;segment++)
                    {
                        float a=y+h*segment/count, b=y+h*(segment+1)/count;
                        g.Quad(Wall(x,a), Wall(x+w,a), Wall(x+w,b), Wall(x,b), tint);
                    }
                }
                int bays = 2 + i % 4;
                float pitch = span * .8f / bays;
                float floor = 2.35f + .36f * (i % 4);
                for (int row = 0; (row + 1) * floor < shoulder - .5f; row++)
                for (int col = 0; col < bays; col++)
                {
                    float x = -.4f * span + pitch * col;
                    var tint = (row * 7 + col * 11 + face * 3 + i) % 9 < 2 ? light :
                        (style == 4 ? ColiseumFinish.Metal : ColiseumFinish.Edge);
                    Strip(x, .8f + row * floor, pitch * (style == 3 ? .36f : .81f),
                        floor * (style == 3 ? .67f : .16f + .08f * (col % 2)), tint);
                }
                Strip(-.5f * span, shoulder - .48f, span, .33f, ColiseumFinish.Metal);
                Strip(-.43f * span, shoulder - .8f, .61f * span, .14f, light);
                if (style == 2 || style == 4)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        var from=Wall((k%2==0 ? -.44f : .44f)*span,k*shoulder/4,.15f);
                        var to=Wall((k%2==0 ? .44f : -.44f)*span,(k+1)*shoulder/4,.15f);
                        for (int part=0;part<4;part++)
                            g.Beam(Vector3.Lerp(from,to,part*.25f),Vector3.Lerp(from,to,(part+1)*.25f),
                                .24f,ColiseumFinish.Slate);
                    }
                }
                else
                    Strip(.427f * span, .4f, .18f, shoulder - 1.3f, face % 2 == 0 ? light : ColiseumFinish.Metal);
            }
            float mast = style == 1 ? width * .31f : 0;
            float mastZ = i >= 45 ? depth * .28f : 0;
            g.Beam(At(mast,height,mastZ), At(mast,height+2+i%5,mastZ), .23f, ColiseumFinish.Metal);
            g.Box(At(mast,height+2+i%5,mastZ), Vector3.one * .4f, frame, light);
            g.EndTower();
        }
    }

    // Each trio starts at the low catch and branches to the left and right.
    // Yaw is relative to the route, so the landing centers stay on the original jump arcs.
    private static readonly (float width, float depth, float drop, float yaw)[] VoidRoofs = {
        (10.6f, 6.2f, 47,  13), (7.2f, 9.1f, 29, -26), (8.2f, 9.8f, 41,  34),
        ( 7.1f, 9.6f, 34,  76), (9.3f, 8.7f, 51, -19), (9.6f, 7.3f, 37, -51),
        (11.2f, 5.8f, 53, -12), (9.4f, 8.4f, 32,  41), (9.1f, 8.6f, 44,   8),
        ( 6.4f,10.1f, 39, -71), (8.4f, 9.2f, 48, -37), (7.3f, 9.4f, 31,  22)
    };

    // Append after the architectural hull so existing baked triangle addresses stay stable.
    // Each pad gets a low catch, an inner roof and two rising paths flanking its launch lane.
    internal static void BuildVoidRecovery(ColiseumGeometry g)
    {
        for (int pad = 0; pad < ColiseumMobility.Count(ColiseumDeviceKind.JumpPad); pad++)
        {
            Vector3 entry = ColiseumMobility.Entry(ColiseumDeviceKind.JumpPad, pad);
            float angle = Mathf.Atan2(entry.x, entry.z) * Mathf.Rad2Deg;
            Landing(angle, 14f, -19f, 9f);
            Roof(angle, 23f, -16.5f, pad * 3);
            for (int side = -1; side <= 1; side += 2)
            {
                Roof(angle + side * 16f, 32f, -14.5f, pad * 3 + (side < 0 ? 1 : 2));
                Landing(angle + side * 14f, 42f, -12.5f, 10f);
                // The ring already has a cantilever on the negative side.
                if (side > 0) Landing(angle + 11.25f, 48f, -11.75f, 8f, 3.5f);
            }
        }

        void Roof(float heading, float radius, float y, int index)
        {
            var (w, d, h, yaw) = VoidRoofs[index];
            var roofFrame = Quaternion.Euler(0, heading + yaw, 0);
            var top = ColiseumGeometry.Polar(heading, radius, y);
            // Keep the jump target horizontal. The tilted crown's highest corner
            // stays inside a separate breakable cap, below the landing surface.
            float lean = index == 0 ? 19f : index == 6 ? -23f : 0f;
            var frame = lean == 0 ? roofFrame : roofFrame * Quaternion.Euler(0, 0, lean);
            float cap = lean == 0 ? 0 : .35f + w * .5f * Mathf.Sin(Mathf.Abs(lean) * Mathf.Deg2Rad);
            var pivot = top - Vector3.up * cap;
            const ColiseumFinish light = ColiseumFinish.Cyan;
            Vector3 At(float x, float down, float z) => pivot + frame * new Vector3(x, -down, z);
            void Tier(float x, float start, float end, float width, float depth) =>
                g.FinishedPanel(At(x*w, (start+end)*h*.5f, 0),
                    new Vector3(width*w, (end-start)*h, depth*d), frame, ColiseumFinish.Metal);
            g.BeginTower(frame, atVoid: true);
            if (cap > 0)
                g.FinishedPanel(top - Vector3.up * (cap * .5f), new Vector3(w, cap, d), roofFrame, ColiseumFinish.Metal);
            // A broad crown over twin prongs, a stepped keel, or a narrow waist.
            int style = (index + index / 3) % 3;
            float shoulder = style == 0 ? .38f : style == 1 ? .57f : .26f;
            Tier(0, 0, shoulder, 1, 1);
            if (style == 0)
            {
                Tier(-.27f, shoulder, 1, .38f, .77f);
                Tier(.27f, shoulder, .81f, .33f, .65f);
            }
            else if (style == 1)
            {
                Tier(.11f, shoulder, .85f, .74f, .86f);
                Tier(.21f, .85f, 1, .45f, .6f);
            }
            else
            {
                Tier(0, shoulder, .74f, .55f, .62f);
                Tier(0, .74f, 1, .86f, .83f);
            }
            // Flush, segmented guidance lights and recessed window banks. These
            // go through the tower's cladding path so cuts carry the details.
            for (int face = 0; face < 4; face++)
            {
                var turn = Quaternion.Euler(0, face * 90, 0);
                var side = frame * turn;
                var roofSide = roofFrame * turn;
                float span = face % 2 == 0 ? w : d;
                float edge = (face % 2 == 0 ? d : w) * .5f;
                Vector3 Wall(float x, float down, float inset) =>
                    pivot + side * new Vector3(x * span, -down, edge - inset);
                Vector3 Guide(float x, float inset) =>
                    top + roofSide * new Vector3(x * span, .018f, edge - inset);
                float end = .18f + .09f * ((index + face) % 3);
                g.Quad(Guide(-.41f,.44f), Guide(-.41f,.26f), Guide(end,.26f), Guide(end,.44f), light);
                for (int row = 0; row * 2.6f + 2.3f < shoulder*h; row++)
                {
                    float v = row*2.6f + 1.1f;
                    int bays = 2 + style;
                    for (int col = 0; col < bays; col++)
                    {
                        float x = -.39f + col * .8f / bays;
                        float right = x + .68f / bays;
                        float bottom = v + (style == 2 ? 1.15f : .45f);
                        var tint = (index + row + face + col) % 3 == 0 ? light : ColiseumFinish.Edge;
                        g.Quad(Wall(x,bottom,-.04f), Wall(right,bottom,-.04f),
                            Wall(right,v,-.04f), Wall(x,v,-.04f), tint);
                    }
                }
            }
            g.EndTower();
        }

        void Landing(float heading, float radius, float y, float width, float depth = 8f)
        {
            Quaternion frame = Quaternion.Euler(0, heading, 0);
            Vector3 top = ColiseumGeometry.Polar(heading, radius, y);
            g.FinishedPanel(top - Vector3.up * .65f, new Vector3(width, 1.3f, depth), frame, ColiseumFinish.Slate);
            // Mark the outward edge toward the next step without adding a raised lip.
            g.Box(top + frame * new Vector3(0, -.24f, depth * .5f + .01f), new Vector3(width * .84f, .18f, .05f),
                frame, ColiseumFinish.Cyan);
        }
    }

    private static void Apartment(ColiseumGeometry g, Vector3 roof, float width, float height,
        int variant, bool cool)
    {
        var yaw = Quaternion.Euler(0, (variant % 5 - 2) * 9f, 0);
        float depth = width * 0.87f;
        bool atVoid = roof.x * roof.x + roof.z * roof.z < 90f * 90f;
        g.BeginTower(yaw, atVoid: atVoid);
        Stack(g, roof, yaw, width, depth, height, variant, atVoid);
        if (!g.DrawFacade) return;
        var lamp = cool || atVoid ? ColiseumFinish.Cyan : ColiseumFinish.Magenta;
        Vector3 At(float x, float y, float z) => roof + yaw * new Vector3(x, y, z);
        float face = -depth * 0.5f;
        g.Box(At(0, -2.1f, face), new Vector3(width + 0.45f, 1.6f, 0.45f), yaw, ColiseumFinish.Edge);
        g.Box(At(0, -1.4f, face - 0.22f), new Vector3(width * 0.88f, 0.16f, 0.14f), yaw, lamp);
        float windowHeight = width * 0.41f;
        float y = -height * 0.42f;
        g.Box(At(0, y, face - 0.29f), new Vector3(width * 0.73f, windowHeight + 0.62f, 0.32f),
            yaw, ColiseumFinish.Edge);
        for (int col = 0; col < 7; col++)
        for (int row = 0; row < 4; row++)
        {
            float x = (col - 3) * width * 0.098f;
            var tint = (col * 7 + row * 13 + variant) % 6 == 0 ? ColiseumFinish.Metal : lamp;
            g.Box(At(x, y + (row - 1.5f) * windowHeight * 0.23f, face - 0.5f),
                new Vector3(width * 0.079f, windowHeight * 0.17f, 0.10f), yaw, tint);
        }
        // Inset vertical mullions keep the display embedded in the building skin.
        for (int i = -1; i <= 1; i++)
            g.Box(At(i * width * 0.29f, -height * 0.52f, face - 0.24f),
                new Vector3(0.18f, height * 0.1f, 0.22f), yaw, ColiseumFinish.Metal);
        g.EndTower();
    }

    private static void SurveyShip(ColiseumGeometry g, Vector3 position, float angle, float scale)
    {
        var q = Quaternion.Euler(0, angle, -8f);
        Vector3 At(float x, float y, float z) => position + q * new Vector3(x, y, z) * scale;
        Vector3 nose = At(0, 0, 2), tail = At(0, -0.15f, -1.4f), spine = At(0, 0.48f, -0.4f);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 wing = At(side * 1.1f, -0.16f, -1.04f);
            if (side < 0) g.Tri(nose, spine, wing, ColiseumFinish.Metal);
            else g.Tri(nose, wing, spine, ColiseumFinish.Slate);
            g.Tri(nose, wing, tail, ColiseumFinish.Obsidian);
            g.Tri(tail, wing, spine, ColiseumFinish.Edge);
            g.Beam(At(side * 0.32f, 0.11f, 0.22f), At(side * 0.76f, -0.04f, -0.68f),
                scale * 0.053f, ColiseumFinish.Cyan);
        }
    }

    private static void Stack(ColiseumGeometry g, Vector3 cap, Quaternion yaw, float w,
        float d, float h, int variant, bool atVoid = false)
    {
        Vector3 At(float x, float y, float z) => cap + yaw * new Vector3(x, y, z);
        void Block(float x, float y, float z, float width, float height, float depth,
            ColiseumFinish finish, bool solid = false) =>
            g.Box(At(x, y, z), new Vector3(width, height, depth), yaw, finish, solid);

        float step = (variant % 3 - 1) * w * 0.09f;
        Block(0, -h * 0.29f, 0, w, h * 0.58f, d, ColiseumFinish.Obsidian, true);
        Block(step, -h * 0.77f, 0, w * 0.76f, h * 0.38f, d * 0.86f, ColiseumFinish.Slate, true);
        Block(step * 1.4f, -h * 1.01f, 0, w * 0.48f, 0.13f * h, d * 0.58f, ColiseumFinish.Obsidian, true);
        if (!g.DrawFacade) return;
        var accent = atVoid || variant % 4 != 0 ? ColiseumFinish.Cyan : ColiseumFinish.Magenta;
        for (int face = -1; face <= 1; face += 2)
        {
            float z = face * (d * 0.5f + 0.09f);
            Block(0, -1.1f, z, w * 0.84f, 0.32f, 0.18f, ColiseumFinish.Metal);
            Block(w * 0.22f, -1.58f, z, w * 0.34f, 0.13f, 0.19f, accent);
            Block(-w * 0.39f, -h * 0.27f, z, 0.34f, h * 0.42f, 0.36f, ColiseumFinish.Metal);
            Block(w * 0.38f, -h * 0.31f, z, 0.21f, h * 0.29f, 0.22f, accent);
            for (int j = 0; j < 4; j++)
            {
                float y = -h * (0.12f + 0.057f * j);
                float x = (variant % 2 == 0 ? -0.22f : 0.07f) * w;
                Block(x, y, z, w * 0.24f, 0.53f, 0.22f, ColiseumFinish.Metal);
                if ((variant + j) % 3 != 0)
                    Block(x - 0.03f * w, y, z + face * 0.065f, w * 0.14f, 0.23f, 0.24f, accent);
            }
            Block(step, -h * 0.60f, face * d * 0.43f, w * 0.82f, 0.5f, 0.6f, ColiseumFinish.Metal);
            g.Beam(At(step - w * 0.31f, -h * 0.76f, face * d * 0.445f),
                At(step - w * 0.19f, -h * 0.89f, face * d * 0.445f), 0.28f, ColiseumFinish.Metal);
        }
    }
}
