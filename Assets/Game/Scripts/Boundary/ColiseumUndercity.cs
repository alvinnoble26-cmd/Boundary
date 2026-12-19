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
                Stack(g, ColiseumGeometry.Polar(angle, radius, ceiling),
                    Quaternion.Euler(0, angle, 0), width, depth, height, slot + 3 * band);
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
            Stack(g, ColiseumGeometry.Polar(angle, radius, top), Quaternion.Euler(0, angle, 0),
                w, w * 0.68f, top + 33f, i + 78);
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

    private static void Apartment(ColiseumGeometry g, Vector3 roof, float width, float height,
        int variant, bool cool)
    {
        var yaw = Quaternion.Euler(0, (variant % 5 - 2) * 9f, 0);
        float depth = width * 0.87f;
        Stack(g, roof, yaw, width, depth, height, variant);
        if (!g.Visuals) return;
        var lamp = cool ? ColiseumFinish.Cyan : ColiseumFinish.Magenta;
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
        float d, float h, int variant)
    {
        Vector3 At(float x, float y, float z) => cap + yaw * new Vector3(x, y, z);
        void Block(float x, float y, float z, float width, float height, float depth,
            ColiseumFinish finish, bool solid = false) =>
            g.Box(At(x, y, z), new Vector3(width, height, depth), yaw, finish, solid);

        float step = (variant % 3 - 1) * w * 0.09f;
        Block(0, -h * 0.29f, 0, w, h * 0.58f, d, ColiseumFinish.Obsidian, true);
        Block(step, -h * 0.77f, 0, w * 0.76f, h * 0.38f, d * 0.86f, ColiseumFinish.Slate, true);
        Block(step * 1.4f, -h * 1.01f, 0, w * 0.48f, 0.13f * h, d * 0.58f, ColiseumFinish.Obsidian, true);
        if (!g.Visuals) return;
        var accent = variant % 4 == 0 ? ColiseumFinish.Magenta : ColiseumFinish.Cyan;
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
