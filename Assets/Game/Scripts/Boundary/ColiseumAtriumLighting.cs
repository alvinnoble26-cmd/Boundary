using UnityEngine;

// Entrance recesses, reflected light and gallery soffits are part of the existing
// opaque world mesh. Every light mark lies on a real jamb, floor or slab edge.
public static class ColiseumAtriumLighting
{
    public static void Build(ColiseumGeometry g, Vector3 origin, Quaternion yaw, bool openSouthFlank)
    {
        Vector3 At(Vector3 p) => origin + yaw * p;
        void Box(Vector3 center, Vector3 size, Quaternion local, ColiseumFinish finish) =>
            g.Box(At(center), size, yaw * local, finish);

        // Flush channels from each doorway meet at the four corners of the central
        // intersection. The short light contacts sit outside the running line.
        void FloorGuides(Vector3 outwards, Vector3 sideways, float depth)
        {
            for (int hand = -1; hand <= 1; hand += 2)
            {
                Vector3 mouth = outwards * (depth - 0.4f) + sideways * (4.0f * hand);
                Vector3 corner = outwards * 2.9f + sideways * (2.9f * hand);
                void Inset(float start, float end, float shift, float halfWidth, float y, ColiseumFinish finish)
                {
                    Vector3 offset = sideways * (hand * shift) + Vector3.up * y;
                    Vector3 a = Vector3.Lerp(mouth, corner, start) + offset;
                    Vector3 b = Vector3.Lerp(mouth, corner, end) + offset;
                    Vector3 half = sideways * halfWidth;
                    g.Quad(At(a - half), At(a + half), At(b + half), At(b - half), finish);
                }

                Inset(0f, .976f, 0f, 0.26f, 0.104f, ColiseumFinish.Edge);
                Inset(0f, 1f, 0.16f, 0.041f, 0.122f, ColiseumFinish.Metal);
                Inset(0.16f, 0.27f, 0.11f, 0.069f, .14f, ColiseumFinish.Violet);
                Inset(0.76f, 0.81f, 0.11f, 0.069f, .14f, ColiseumFinish.Cyan);
            }
        }

        void Portal(Vector3 outwards, float portalDepth, float halfOpening)
        {
            Vector3 sideways = Vector3.Cross(Vector3.up, outwards);
            FloorGuides(outwards, sideways, portalDepth);
            Vector3 center = outwards * portalDepth;
            Quaternion rotation = Quaternion.LookRotation(outwards);
            if (!openSouthFlank)
            {
                // The solid ceiling receives a tapered reflection above each doorway.
                // Leave the cut-away canopy open to the sky at the south overlook.
                Vector3 cornice = outwards * (portalDepth - 1.82f) + Vector3.up * 15.942f;
                Vector3 inner = cornice - outwards * 3.4f;
                g.VisualFade(At(cornice + sideways * 4.6f), At(cornice - sideways * 4.6f),
                    At(inner - sideways * 3.1f), At(inner + sideways * 3.1f),
                    ColiseumFinish.Violet, ColiseumFinish.Metal);
                Box(cornice - Vector3.up * 0.045f, new Vector3(4.7f, 0.066f, 0.2f),
                    rotation, ColiseumFinish.Metal);
                Box(cornice - Vector3.up * 0.088f, new Vector3(2.8f, 0.043f, 0.14f),
                    rotation, ColiseumFinish.Cyan);
            }
            for (int handed = -1; handed <= 1; handed += 2)
            {
                Vector3 jamb = center + sideways * (handed * (halfOpening + 0.41f));
                if (openSouthFlank && jamb.x < -4f) continue;

                // Tall socket on the solid sill beside the opening. The two marker
                // lenses sit below eye level and remain legible beneath the gallery.
                Vector3 face = jamb - outwards * 0.22f;
                Box(face + Vector3.up * 1.64f, new Vector3(0.78f, 3.1f, 0.21f),
                    rotation, ColiseumFinish.Metal);
                Vector3 recess = face - outwards * 0.12f;
                Box(recess + Vector3.up * 1.7f, new Vector3(0.54f, 2.64f, 0.064f),
                    rotation, ColiseumFinish.Violet);
                Vector3 lens = recess - outwards * 0.044f;
                Box(lens + Vector3.up * 1.65f, new Vector3(0.28f, 1.58f, 0.052f),
                    rotation, ColiseumFinish.Cyan);
                Box(lens + Vector3.up * 2.71f, new Vector3(0.28f, 0.24f, 0.052f),
                    rotation, ColiseumFinish.Cyan);

                // Violet return fades into the slate on either side of a door.
                // The open centre keeps the running line and opponent silhouette clear.
                Vector3 pool = center + sideways * (handed * (halfOpening - 0.62f)) -
                    outwards * 0.47f + Vector3.up * 0.065f;
                Vector3 far = pool - outwards * 4.8f - sideways * (handed * 0.67f);
                g.VisualFade(At(pool - sideways * 0.67f), At(pool + sideways * 0.67f),
                    At(far + sideways * 1.12f), At(far - sideways * 1.12f), ColiseumFinish.Violet, ColiseumFinish.Slate);

                Vector3 threshold = center - outwards * 2.28f + sideways * (handed * (halfOpening - 1.66f))
                    + Vector3.up * 0.158f;
                Vector3 nose = threshold + outwards * 1.12f;
                g.Tri(At(nose), At(threshold + sideways * 0.24f), At(threshold - sideways * 0.24f), ColiseumFinish.Cyan);
            }
        }

        Portal(Vector3.forward, 13.2f, 6.45f);
        Portal(Vector3.back, 13.2f, 6.45f);
        Portal(Vector3.right, 16f, 5.65f);
        if (!openSouthFlank) Portal(Vector3.left, 16f, 5.65f);
        else FloorGuides(Vector3.left, Vector3.forward, 16f);

        // The raised gallery's lit fascia is visible during either approach.
        // The undersurface reads as a violet recess, with a short lens at each end.
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 a = new Vector3(side * 2.49f, 4.516f, -10.80f);
            Vector3 b = new Vector3(side * 2.49f, 4.516f, 6.30f);
            Vector3 inward = Vector3.left * (side * 1.68f);
            if (side > 0)
                g.VisualFade(At(a), At(b), At(b + inward), At(a + inward), ColiseumFinish.Violet, ColiseumFinish.Obsidian);
            else
                g.VisualFade(At(b), At(a), At(a + inward), At(b + inward), ColiseumFinish.Violet, ColiseumFinish.Obsidian);
            Box(new Vector3(side * 2.506f, 4.72f, -2.2f), new Vector3(0.045f, 0.12f, 16.94f),
                Quaternion.identity, ColiseumFinish.Metal);
            foreach (float z in GallerySignals)
                Box(new Vector3(side * 2.538f, 4.73f, z), new Vector3(0.035f, 0.14f, 1.6f),
                    Quaternion.identity, ColiseumFinish.Cyan);
        }
    }

    private static readonly float[] GallerySignals = { -9.1f, 4.65f };
}
