using UnityEngine;

// The three atria share their circulation geometry so that each route is readable
// on arrival. Their crowns, the intervening towers and the parallax skyline vary.
public static class ColiseumTowers
{
    public const float AtriumRadius = 206f;
    public const float StreetY = 12f;
    private const float FloorTop = 0.04f;
    private const int Bays = 40;

    public static void Build(ColiseumGeometry geo)
    {
        var rng = new System.Random(31847);
        // Far roof shapes and near gameplay architecture are two static URP batches.
        // Physics always receives the detailed source geometry and never switches LOD.
        var skyline = geo.Visuals && !geo.Fracture ? new NorthernSkyline(geo) : null;
        for (int bay = 0; bay < Bays; bay++)
        {
            float degrees = bay * (360f / Bays);
            if (bay % 10 == 0)
            {
                if (bay == 20)
                {
                    // This old facade is part of the shared architectural bake.
                    // Exclude its triangles on both peers, including the canopy.
                    if (geo.Fracture)
                    {
                        geo.OmittingDetails = true;
                        BuildAtrium(geo, degrees, 2, null);
                        geo.OmittingDetails = false;
                    }
                    continue;
                }
                geo.BeginTower();
                BuildAtrium(geo, degrees, bay / 10, skyline);
                geo.EndTower();
                continue;
            }

            float radius = Range(rng, 210f, 221f);
            float height = Range(rng, 35f, 94f);
            float width = Range(rng, 11f, 21f);
            float depth = Range(rng, 11f, 19f);
            // The south overlook faces the two landmarks across the pit. Its open skyline
            // reveals the full core; the southwest express berth needs the adjacent bay.
            if (bay == 21 || bay == 22) continue;
            if (bay == 19) radius = 252f; // Set back the 171° hull from the upper bridge switchback.
            if (bay == 24) radius = 261f;
            var frame = new Frame(degrees, radius, StreetY);
            if (skyline != null && (bay >= 36 || bay == 1))
                skyline.Add(frame,width,depth,height,bay);
            else
            {
                geo.BeginTower();
                BuildSpire(geo, frame, width, depth, height, bay, true, false);
                geo.EndTower();
            }
        }

        geo.BeginTower();
        BuildHangingFacade(geo);
        geo.EndTower();
        if (!geo.Visuals) return;
        skyline?.Bake();
        BuildBackdrop(geo, rng, 48, 292f, 1.7f, false);
        BuildBackdrop(geo, rng, 68, 405f, 0.4f, true);
    }

    private static float Range(System.Random rng, float low, float high)
    {
        return Mathf.Lerp(low, high, (float)rng.NextDouble());
    }

    // Positive local z is away from the vortex. Keeping the straight entry,
    // ramp and facade layout in this frame makes the four atria exact rotations.
    private readonly struct Frame
    {
        internal readonly Vector3 Origin;
        internal readonly Quaternion Yaw;

        internal Frame(float angle, float radius, float y)
        {
            Origin = ColiseumGeometry.Polar(angle, radius, y);
            Yaw = Quaternion.Euler(0f, angle, 0f);
        }

        private Frame(Vector3 origin, Quaternion yaw)
        {
            Origin = origin;
            Yaw = yaw;
        }

        internal Vector3 At(float x, float y, float z) => Origin + Yaw * new Vector3(x, y, z);
        internal Vector3 At(Vector3 local) => Origin + Yaw * local;
        internal Frame Offset(float x, float y, float z) => new Frame(At(x, y, z), Yaw);

        internal void Box(ColiseumGeometry g, float x, float y, float z, float w, float h, float d,
            ColiseumFinish surface, bool solid = false)
        {
            g.Box(At(x, y, z), new Vector3(w, h, d), Yaw, surface, solid);
        }

        internal void Beam(ColiseumGeometry g, Vector3 a, Vector3 b, float width, ColiseumFinish surface, bool solid = false)
        {
            g.Beam(At(a), At(b), width, surface, solid);
        }
    }

    private static void BuildAtrium(ColiseumGeometry g, float degrees, int index, NorthernSkyline skyline)
    {
        var f = new Frame(degrees, AtriumRadius, StreetY);
        // The slight sill height avoids z-fighting where the promenade enters.
        f.Box(g, 0, FloorTop - 0.5f, 0, 35f, 1f, 31.5f, ColiseumFinish.Slate, true);
        if (index == 2) BuildOverlookCanopy(g,f);
        else
        {
            f.Box(g, 0, 17.1f, 0, 34.2f, 1.6f, 28.8f, ColiseumFinish.Obsidian, true);
            f.Box(g, 0, 16.12f, -0.05f, 32.8f, 0.28f, 27.5f, ColiseumFinish.Metal);
        }

        // Corner load-bearing posts delineate the three genuinely open routes.
        // The glass infill flanks the doorways on every face.
        for (int sx = -1; sx <= 1; sx += 2)
        for (int sz = -1; sz <= 1; sz += 2)
        {
            // The south concourse's east flank opens directly onto all three skybridge
            // flights. Omit both adjoining glazing bays, sill walls and support posts.
            if (index == 2 && sx < 0) continue;
            float x = sx * 15.55f, z = sz * 13.1f;
            f.Box(g, x, 8.15f, z, 1.25f, 16.3f, 1.25f, ColiseumFinish.Obsidian, true);
            f.Beam(g, new Vector3(x, 0, z), new Vector3(sx * 13.5f, 15.9f, sz * 10.5f), 0.65f, ColiseumFinish.Metal);
            f.Box(g, x, 8.2f, z - sz * 0.67f, 0.19f, 14.6f, 0.12f, ColiseumFinish.Cyan);

            // End walls leave the central 12-unit doorway open. The side walls
            // have an 11-unit opening across the tangential running line.
            Pane(g, f, sx * 10.9f, sz * 13.2f, 8.9f, true);
            Pane(g, f, sx * 16.5f, sz * 9.45f, 7.6f, false);
        }

        foreach (int side in new[] { -1, 1 })
        {
            // High door transoms and luminous jambs sit clear of both cameras.
            float headerCenter = index == 2 ? 5.7f : 0f;
            float headerWidth = index == 2 ? 19.7f : 31.1f;
            f.Box(g, headerCenter, 10.6f, side * 13.24f, headerWidth, 0.38f, 0.64f, ColiseumFinish.Metal);
            f.Box(g, 0, 10.28f, side * 13.24f, 10.8f, 0.12f, 0.38f, ColiseumFinish.Cyan);
            if (index != 2 || side > 0)
            {
                f.Box(g, side * 16.01f, 10.6f, 0, 0.5f, 0.38f, 26.1f, ColiseumFinish.Metal);
                f.Box(g, side * 16.03f, 10.28f, 0, 0.39f, 0.12f, 8.5f, ColiseumFinish.Cyan);
            }
            f.Box(g, side * 4.4f, FloorTop + 0.016f, -12.3f, 0.13f, 0.025f, 5.2f, ColiseumFinish.Cyan);
            f.Box(g, side * 4.4f, FloorTop + 0.016f, 13.75f, 0.13f, 0.025f, 2.5f, ColiseumFinish.Cyan);
            BuildRamp(g, f, side);
        }

        // Both ramps meet at the raised landing. A longitudinal gallery joins
        // the inner viewing balcony, leaving 4.5 units to run beneath it.
        f.Box(g, 0, 4.79f, 9f, 7f, 0.5f, 5f, ColiseumFinish.Metal, true);
        f.Box(g, 0, 4.79f, -2.2f, 5f, 0.5f, 17.4f, ColiseumFinish.Slate, true);
        f.Box(g, 0, 4.79f, -12.65f, 12.8f, 0.5f, 3.6f, ColiseumFinish.Metal, true);
        f.Box(g, 0, 4.82f, -14.48f, 12.35f, 0.12f, 0.10f, ColiseumFinish.Cyan);

        if (g.DrawFacade) ColiseumAtriumLighting.Build(g, f.Origin, f.Yaw, index == 2);
        if (index == 2)
        {
            BuildOverlookArmor(g);
            return;
        }
        // Box girders above the hall continue the facet lines into the tower.
        foreach (int side in new[] { -1, 1 })
        {
            f.Box(g, side * 8.3f, 16.26f, 0f, 1.1f, 1.26f, 28.8f, ColiseumFinish.Edge);
            f.Box(g, side * 8.3f, 15.59f, 0f, 0.22f, 0.08f, 21.2f, ColiseumFinish.Cyan);
        }
        float height = index == 0 ? 126f : index == 1 ? 91f : 98f;
        var crown = f.Offset(0f, 17.9f, 0f);
        if (index == 0 && skyline != null) skyline.Add(crown,31f,24f,height,80);
        else BuildSpire(g, crown, 31f, 24f, height, 80 + index, true, false);
    }

    private static void BuildOverlookArmor(ColiseumGeometry g)
    {
        // Fasten angled armor to the already closed south-west glass bay's street plinth.
        // The central door and its sightline remain open to the skybridge stair.
        Vector3 wallA=new(-15.22f,12.13f,-219.42f),wallB=new(-7.14f,12.13f,-219.42f);
        Vector3 sillA=new(-15.22f,26.4f,-219.42f),sillB=new(-7.14f,20.8f,-219.42f);
        g.Quad(wallA,sillA,sillB,wallB,ColiseumFinish.Obsidian);
        g.Beam(sillA,sillB,0.19f,ColiseumFinish.Edge);
        Ribbon(g,wallA,wallB,sillB,sillA,Vector3.back*2f,0.06f,0.90f,0.965f,0.977f,ColiseumFinish.Cyan);
        Ribbon(g,wallA,wallB,sillB,sillA,Vector3.back,0.12f,0.18f,0.02f,0.94f,ColiseumFinish.Metal);
    }

    private static void BuildOverlookCanopy(ColiseumGeometry g,Frame f)
    {
        // Chamfer the corner facing the vortex lookout. Raised panels and a narrow parapet
        // continue the facade contour while the rest stays open above the running routes.
        Vector2[] plan={new(-4.4f,-14f),new(16.6f,-14f),new(16.6f,-6f),
            new(6f,-3f),new(-1.8f,6.3f),new(-4.4f,10.9f)};
        Vector3 pivot=f.At(3.9f,17.86f,-5.4f);
        for(int i=0;i<plan.Length;i++)
        {
            Vector2 a=plan[i],b=plan[(i+1)%plan.Length];
            Vector3 pa=f.At(a.x,17.86f,a.y),pb=f.At(b.x,17.86f,b.y),down=Vector3.down*1.18f;
            g.Tri(pivot,pb,pa,ColiseumFinish.Slate,true);
            g.Tri(pivot+down,pa+down,pb+down,ColiseumFinish.Obsidian,true);
            g.Quad(pa,pb,pb+down,pa+down,ColiseumFinish.Obsidian,true);
            if(!g.DrawFacade) continue;
            g.Beam(pa+Vector3.up*0.11f,pb+Vector3.up*0.11f,0.22f,ColiseumFinish.Edge);
            g.Beam(Vector3.Lerp(pa,pivot,0.05f)+Vector3.up*0.04f,
                Vector3.Lerp(pb,pivot,0.05f)+Vector3.up*0.04f,0.11f,i%3==0?ColiseumFinish.Cyan:ColiseumFinish.Metal);
            for(int j=1;j<=2;j++)
            {
                float t=0.16f*j;
                g.Beam(Vector3.Lerp(pa,pivot,t)+Vector3.up*0.03f,Vector3.Lerp(pb,pivot,t)+Vector3.up*0.03f,
                    0.13f,ColiseumFinish.Edge);
            }
        }
    }

    private static void Pane(ColiseumGeometry g, Frame f, float x, float z, float span, bool alongX)
    {
        float w = alongX ? span : 0.65f, d = alongX ? 0.65f : span;
        var world = g.Root.GetComponent<CityFractureWorld>();
        if (world == null || g.OmittingDetails)
            f.Box(g, x, 9.8f, z, w, 12.4f, d, ColiseumFinish.Glass, true);
        else
        {
            // Split the pane before batching so a breach removes its collider
            // and visible glass on every peer, including a headless server.
            int sector = Mathf.RoundToInt(f.Yaw.eulerAngles.y / 90f) % 4;
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 2; col++)
                {
                    float offset = (col - 0.5f) * span * 0.5f;
                    GameObject cell = g.Tile("AtriumGlass");
                    cell.name = "Atrium glass cell";
                    cell.layer = 3;
                    cell.tag = "Wall";
                    cell.transform.SetParent(g.Root,false);
                    cell.transform.localPosition = f.At(x + (alongX ? offset : 0), 3.6f + (row + 0.5f) * 12.4f / 3f, z + (alongX ? 0 : offset));
                    cell.transform.localRotation = f.Yaw;
                    cell.transform.localScale = new Vector3(alongX ? w * 0.5f : w, 12.4f / 3f, alongX ? d : d * 0.5f);
                    var skin = cell.GetComponent<Renderer>();

                    world.RegisterPanel(sector,cell.GetComponent<BoxCollider>(),skin);
                    g.TrackCell(cell.GetComponent<BoxCollider>());
                }
        }
        // A low solid plinth below the pane makes an opaque/readable shoulder.
        f.Box(g, x, 1.8f, z, w + 0.18f, 3.6f, d + 0.18f, ColiseumFinish.Slate, true);
        for (int i = -1; i <= 1; i++)
        {
            float step = i * (span * 0.49f);
            f.Box(g, x + (alongX ? step : 0), 9.8f, z + (alongX ? 0 : step),
                0.2f, 12.5f, 0.2f, ColiseumFinish.Edge);
        }
        f.Box(g, x, 3.61f, z, w + 0.15f, 0.12f, d + 0.15f, ColiseumFinish.Cyan);
        if (!g.DrawFacade) return;

        // Recessed armor panels on both sides of the solid plinth frame the opening at
        // eye height. The glass above the sill stays entirely clear across the courtyard.
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 normal = side * (alongX ? Vector3.forward : Vector3.right);
            Vector3 across = Vector3.Cross(Vector3.up, normal);
            Vector3 center = new Vector3(x, 0f, z) + normal * 0.175f;
            Vector3 At(float u, float y, float depth) =>
                f.At(center + across * (span * u) + Vector3.up * y + normal * depth);

            g.Quad(At(-0.44f, 0.37f, 0.015f), At(0.28f, 0.37f, 0.015f),
                At(0.44f, 3.14f, 0.015f), At(-0.44f, 3.14f, 0.015f), ColiseumFinish.Edge);
            g.Quad(At(-0.415f, 0.52f, 0.032f), At(0.26f, 0.52f, 0.032f),
                At(0.404f, 2.98f, 0.032f), At(-0.415f, 2.98f, 0.032f), ColiseumFinish.Obsidian);
            g.Quad(At(0.26f, 0.52f, 0.052f), At(0.277f, 0.52f, 0.052f),
                At(0.418f, 2.98f, 0.052f), At(0.401f, 2.98f, 0.052f), ColiseumFinish.Metal);
            g.Quad(At(-0.37f, 2.75f, 0.055f), At(-0.1f, 2.75f, 0.055f),
                At(-0.08f, 2.87f, 0.055f), At(-0.35f, 2.87f, 0.055f), ColiseumFinish.Metal);
        }
    }

    private static void BuildRamp(ColiseumGeometry g, Frame f, int side)
    {
        Vector3 low = new Vector3(side * 16f, FloorTop, 9);
        Vector3 high = new Vector3(side * 3.5f, FloorTop + 5f, 9);
        Vector3 along = (high - low) * -side;
        Quaternion slope = Quaternion.FromToRotation(Vector3.right, along.normalized);
        Vector3 mid = (low + high) * 0.5f;
        Vector3 size = new Vector3(along.magnitude, 0.9f, 5f);
        g.Box(f.At(mid - slope * Vector3.up * 0.45f), size, f.Yaw * slope, ColiseumFinish.Slate, true);
        for (int edge = -1; edge <= 1; edge += 2)
        {
            Vector3 edgeMid = mid + Vector3.forward * edge * 2.33f + slope * Vector3.up * 0.014f;
            g.Box(f.At(edgeMid), new Vector3(along.magnitude, 0.024f, 0.13f),
                f.Yaw * slope, ColiseumFinish.Cyan);
        }
    }

    private static void BuildHangingFacade(ColiseumGeometry g)
    {
        // A sheared facade hangs between the middle and outer rings. The inhabited front
        // is steep, with no flat landing; the ring, stairs and southern door remain open.
        // Its oblique lower edge leads the eye towards the vortex from the entry overlook.
        Vector2[] ridge={new(17,15),new(22.8f,18),new(26.8f,25.1f),new(29.3f,28.4f),
            new(36.1f,29.2f),new(39.8f,32.9f),new(49.2f,31.4f),new(52.3f,28.5f),new(62.5f,28.9f)};
        Vector3 back=new Vector3(2.2f,-2.7f,7.4f);
        Vector3 inward=new Vector3(0.18f,0,-1).normalized;
        Vector3 PlatePoint(float x,float y,float recess) => new(x,y,-175f+0.18f*x+recess);
        for(int i=0;i<ridge.Length-1;i++)
        {
            Vector2 l=ridge[i],r=ridge[i+1];
            Vector3 topL=PlatePoint(l.x,l.y,0.38f*(i%2));
            Vector3 topR=PlatePoint(r.x,r.y,0.38f*((i+1)%2));
            Vector3 lowL=PlatePoint(l.x-15f,-32f-(i%3)*1.7f,3.1f);
            Vector3 lowR=PlatePoint(r.x-15f,-32f-((i+1)%3)*1.7f,3.1f);
            Vector3 midL=Vector3.Lerp(lowL,topL,0.46f),midR=Vector3.Lerp(lowR,topR,0.46f);
            g.Quad(lowL,midL,midR,lowR,i%3==1?ColiseumFinish.Slate:ColiseumFinish.Obsidian,true);
            g.Quad(midL,topL,topR,midR,i%3==2?ColiseumFinish.Slate:ColiseumFinish.Obsidian,true);
            g.Quad(topL,topL+back,topR+back,topR,ColiseumFinish.Obsidian,true);
            g.Quad(lowR+back,topR+back,topL+back,lowL+back,ColiseumFinish.Slate,true);
            g.Quad(lowR,lowR+back,lowL+back,lowL,ColiseumFinish.Edge,true);
            if(i==0) g.Quad(lowL,lowL+back,topL+back,topL,ColiseumFinish.Edge,true);
            if(i==ridge.Length-2) g.Quad(topR,topR+back,lowR+back,lowR,ColiseumFinish.Edge,true);
            float span=Vector3.Distance(topL,topR);
            g.Beam(topL,topR,0.19f,ColiseumFinish.Edge);
            g.Beam(topL+inward*0.12f-Vector3.up*0.25f,topR+inward*0.12f-Vector3.up*0.25f,
                span>5.0f?0.13f:0.075f,i%3!=1?ColiseumFinish.Cyan:ColiseumFinish.Metal);
            g.Beam(midL,topL,0.13f,ColiseumFinish.Edge);
            Ribbon(g,midL,midR,topR,topL,inward,0.09f,0.92f,0.61f,0.68f,ColiseumFinish.Edge);
            Ribbon(g,midL,midR,topR,topL,inward*2f,0.12f,0.80f,0.642f,0.655f,
                i%3==1?ColiseumFinish.Cyan:ColiseumFinish.Metal);
            if(i%2==0)
            {
                Ribbon(g,midL,midR,topR,topL,inward,0.73f,0.89f,0.13f,0.48f,ColiseumFinish.Edge);
                Ribbon(g,midL,midR,topR,topL,inward*2f,0.76f,0.79f,0.20f,0.45f,ColiseumFinish.Cyan);
            }
        }

    }

    private static void BuildBackdrop(ColiseumGeometry g, System.Random rng, int count, float radius, float offset, bool far)
    {
        for (int i = 0; i < count; i++)
        {
            float degrees = (i + offset) * 360f / count + Range(rng, -0.9f, 0.9f);
            var f = new Frame(degrees, radius + Range(rng, -14f, 19f), far ? -28f : -13f);
            float width = Range(rng, far ? 12f : 9f, far ? 25f : 20f);
            float depth = width * Range(rng, 0.62f, 1.14f);
            float height = Range(rng, 44f, far ? 138f : 119f);
            // The northern skyline has one high slanted blade and lower city blocks behind.
            // Leave intermittent open sky between the silhouettes and darken the far roof rhythm.
            if (Mathf.Abs(Mathf.DeltaAngle(degrees, -12f)) < 29f)
            {
                if (far ? (i % 4 == 2) : (i % 3 == 1)) continue;
                height *= far ? 0.60f : 0.70f;
                BackdropBlock(g,f,width*1.14f,depth,height,i%2==0 ? 10 : 12);
            }
            else BuildSpire(g, f, width, depth, height, i + (far ? 144 : 65), false, true);
        }
    }

    private sealed class NorthernSkyline
    {
        private readonly GameObject group;
        private readonly ColiseumGeometry collision;
        private readonly ColiseumGeometry near;
        private readonly ColiseumGeometry distant;

        internal NorthernSkyline(ColiseumGeometry parent)
        {
            group=new GameObject("Northern district roof silhouettes");
            group.transform.SetParent(parent.Root,false);
            collision=new ColiseumGeometry(group.transform,false);
            near=new ColiseumGeometry(group.transform,true);
            distant=new ColiseumGeometry(group.transform,true);
            near.SetLandmarkLights(ColiseumLandmarks.Eye,ColiseumLandmarks.Station);
            distant.SetLandmarkLights(ColiseumLandmarks.Eye,ColiseumLandmarks.Station);
        }

        internal void Add(Frame f,float width,float depth,float height,int bay)
        {
            BuildSpire(collision,f,width,depth,height,bay,true,false);
            BuildSpire(near,f,width,depth,height,bay,false,false);
            // Viewed from the opposite rim, the main blade rises through two broad
            // low office blocks. The eye and transit cupola hold either end of the composition.
            float top = bay switch { 36 => 39f, 37 => 56f, 38 => 103f, 39 => 42f, 80 => 53f, _ => 49f };
            int roof = bay == 38 || bay == 80 ? 12 : 10;
            float offset = bay == 38 ? -10f : 0f;
            BackdropBlock(distant,f.Offset(offset,0,0),width*0.92f,depth,top,roof);
        }

        internal void Bake()
        {
            collision.Bake();
            near.Bake();
            distant.Bake();
            var lod=group.AddComponent<LODGroup>();
            lod.SetLODs(new[]{
                new LOD(0.47f,near.Root.GetComponentsInChildren<Renderer>()),
                new LOD(0.001f,distant.Root.GetComponentsInChildren<Renderer>())
            });
            lod.localReferencePoint=new Vector3(-43f,48f,196f);
            lod.size=75f;
        }
    }

    // The bevel vertices are shared in shape but emitted face-by-face for hard
    // normals. The same contours form the collision mesh of accessible towers.
    private static Vector3[] Contour(Frame f, float w, float d, float y, float lean, float rake)
    {
        float x = w * 0.5f, z = d * 0.5f, bevel = Mathf.Min(x, z) * 0.42f;
        var v = new[] {
            new Vector3(-x + bevel, 0, -z), new Vector3(x - bevel, 0, -z),
            new Vector3(x, 0, -z + bevel), new Vector3(x, 0, z - bevel),
            new Vector3(x - bevel, 0, z), new Vector3(-x + bevel, 0, z),
            new Vector3(-x, 0, z - bevel), new Vector3(-x, 0, -z + bevel)
        };
        for (int i = 0; i < v.Length; i++)
            v[i] = f.At(v[i].x + lean, y + rake * (v[i].x / x), v[i].z);
        return v;
    }

    private static void BuildSpire(ColiseumGeometry g, Frame f, float width, float depth, float height,
        int seed, bool solid, bool distant)
    {
        if (distant && seed % 7 != 0)
        {
            BackdropBlock(g, f, width, depth, height, seed);
            return;
        }
        int style = seed % 4;
        float sign = (seed & 4) == 0 ? 1 : -1;
        float lean = width * (style == 2 ? 0.26f : 0.11f) * sign;
        float shoulder = height * (style == 3 ? 0.63f : 0.76f);
        var baseRing = Contour(f, width, depth, 0, 0, 0);
        var shoulderRing = Contour(f, width * 0.88f, depth * 0.84f, shoulder, lean * 0.45f, 0);
        var crown = Contour(f, width * (style == 1 ? 0.67f : 0.59f), depth * 0.65f,
            height * 0.92f, lean, style == 2 ? width * 0.24f * sign : 0f);
        var top = Contour(f, width * (style == 3 ? 0.27f : 0.47f), depth * 0.43f,
            height, lean, style == 2 ? width * 0.35f * sign : 0f);
        Band(g, baseRing, shoulderRing, solid, distant, seed, 0);
        Band(g, shoulderRing, crown, solid, distant, seed, 1);
        Band(g, crown, top, solid, distant, seed, 2);
        Cap(g, top, ColiseumFinish.Metal, solid, true);
        Cap(g, baseRing, ColiseumFinish.Obsidian, solid, false);

        if (style == 2) return; // The broad raked shoulder reads without a mast.
        float rise = height * (style == 1 ? 0.16f : 0.2f);
        int points = style == 1 ? 2 : 1;
        for (int i = 0; i < points; i++)
        {
            float x = lean + (points == 2 ? (i - 0.5f) * width * 0.34f : 0f);
            var foot = Contour(f, width * (points == 2 ? 0.13f : 0.20f), depth * 0.21f, height, x, 0);
            Vector3 tip = f.At(x + width * 0.035f * sign, height + rise * (i == 1 ? 0.8f : 1f), 0);
            for (int face = 0; face < foot.Length; face++)
                g.Tri(foot[face], tip, foot[(face + 1) % foot.Length], ColiseumFinish.Obsidian, solid);
        }
    }

    private static void BackdropBlock(ColiseumGeometry g, Frame f, float width, float depth, float height, int seed)
    {
        int shape = seed % 5;
        width *= shape == 1 || shape == 3 ? 1.80f : 1.31f;
        float setback = shape == 0 ? 0.66f : shape == 3 ? 0.43f : 0.82f;
        float rake = shape == 2 ? width * 0.5f : shape == 4 ? -width*0.33f : 0f;
        float shoulder = height * (shape == 3 ? 0.48f : 0.73f);
        var bottom = Contour(f,width,depth,0,0,0);
        var waist = Contour(f,width*0.98f,depth*0.94f,shoulder,0,0);
        Band(g,bottom,waist,false,true,seed,0);
        Cap(g,waist,ColiseumFinish.Slate,false,true);
        if (shape == 1)
        {
            // A split crest leaves a genuine strip of negative space between the blades.
            for (int side=-1;side<=1;side+=2)
            {
                var foot=Contour(f,width*0.34f,depth*0.73f,shoulder,side*width*0.27f,0);
                var top=Contour(f,width*0.31f,depth*0.67f,height*(side>0?1f:1.13f),side*width*0.3f,side*width*0.08f);
                Band(g,foot,top,false,true,seed+side+1,1);
                Cap(g,top,ColiseumFinish.Obsidian,false,true);
            }
            return;
        }
        var back = Contour(f,width*setback,depth*0.84f,shoulder+0.03f,width*(1f-setback)*0.42f,0);
        var roof = Contour(f,width*setback,depth*0.82f,height,width*(1f-setback)*0.54f,rake);
        Band(g,back,roof,false,true,seed+7,1);
        if (shape!=0 && shape!=3)
        {
            Cap(g,roof,ColiseumFinish.Metal,false,true);
            return;
        }
        var loft = Contour(f,width*(setback*0.64f),depth*0.58f,height+height*0.07f,width*0.084f,0);
        var chan = Contour(f,width*(setback*0.60f),depth*0.52f,height+height*0.14f,width*0.084f,0);
        Band(g,roof,loft,false,true,seed+3,2);
        Band(g,loft,chan,false,true,seed+6,2);
        Cap(g,chan,ColiseumFinish.Obsidian,false,true);
    }

    private static void Cap(ColiseumGeometry g, Vector3[] ring, ColiseumFinish surface, bool solid, bool upward)
    {
        for (int i = 1; i < ring.Length - 1; i++)
        {
            if (upward) g.Tri(ring[0], ring[i + 1], ring[i], surface, solid);
            else g.Tri(ring[0], ring[i], ring[i + 1], surface, solid);
        }
    }

    private static void Band(ColiseumGeometry g, Vector3[] bottom, Vector3[] top, bool solid, bool distant,
        int seed, int stage)
    {
        for (int i = 0; i < bottom.Length; i++)
        {
            int next = (i + 1) % bottom.Length;
            Vector3 a = bottom[i], b = bottom[next], c = top[next], d = top[i];
            bool bevel = (i & 1) != 0;
            var finish = bevel ? ColiseumFinish.Metal : distant ? ColiseumFinish.Obsidian :
                (i + seed) % 3 == 0 ? ColiseumFinish.Slate : ColiseumFinish.Obsidian;
            g.Quad(a, d, c, b, finish, solid);
            if (solid)
            {
                // An exposed neighboring panel can break away. Give each remaining facade
                // an accessible inner face as well as its outside climbing surface.
                var recess = -Vector3.Cross(d-a,b-a).normalized * .78f;
                g.Quad(b+recess,c+recess,d+recess,a+recess,finish,true);
                g.Quad(a,a+recess,d+recess,d,finish,true);
                g.Quad(c,c+recess,b+recess,b,finish,true);
                g.Quad(d,d+recess,c+recess,c,finish,true);
                g.Quad(b,b+recess,a+recess,a,finish,true);
            }
            if (!g.DrawFacade) continue;

            Vector3 n = Vector3.Cross(d - a, b - a).normalized;
            if (!distant && stage == 0)
            {
                // Carry one architectural floor band around all eight facets. This breaks up
                // the long blank shoulder at phone size, while preserving the clean roofline.
                Ribbon(g, a, b, c, d, n * 0.7f, 0f, 1f, 0.811f, 0.866f, ColiseumFinish.Edge);
                Ribbon(g, a, b, c, d, n * 1.25f, 0f, 1f, 0.851f, 0.861f, ColiseumFinish.Metal);
                if (!bevel && (seed + i) % 4 == 0)
                    Ribbon(g, a, b, c, d, n * 1.7f, 0.13f, 0.84f, 0.827f, 0.839f, ColiseumFinish.Cyan);
            }
            if (bevel) continue;
            if (stage == 2)
            {
                // Steep setbacks already read as roof planes. Keep luminous fascia on upright walls.
                if (Mathf.Abs(n.y) > .25f) continue;
                Ribbon(g, a, b, c, d, n, 0.02f, 0.98f, 0.78f, 0.9f, ColiseumFinish.Edge);
                if ((seed + i) % 3 == 0)
                    Ribbon(g, a, b, c, d, n, 0.16f, 0.83f, 0.75f, 0.771f, ColiseumFinish.Cyan);
                continue;
            }

            Ribbon(g, a, b, c, d, n, 0.02f, 0.065f, 0.0f, 1f, ColiseumFinish.Edge);
            if (distant && (seed+i)%4 == 0)
            {
                var accent = seed%5==1 ? ColiseumFinish.Magenta : ColiseumFinish.Cyan;
                for (int floor=0;floor<4;floor++)
                {
                    float h=0.20f+floor*0.115f;
                    Ribbon(g,a,b,c,d,n,0.23f,0.73f,h,h+0.037f,ColiseumFinish.Edge);
                    Ribbon(g,a,b,c,d,n*1.9f,0.3f,0.55f,h+0.005f,h+0.021f,accent);
                }
            }
            if (distant && (i + seed) % 3 != 0) continue;
            float lane = (seed & 1) == 0 ? 0.19f : 0.76f;
            // Cyan is a sparse navigation accent. Dark grooves parallel the
            // brightest window strip; other strips are interrupted by floors.
            float width = distant ? 0.045f : 0.037f;
            Ribbon(g, a, b, c, d, n, lane - 0.03f, lane + width + 0.035f, 0.06f, 0.96f, ColiseumFinish.Edge);
            Ribbon(g, a, b, c, d, n * 1.9f, lane, lane + width, 0.10f, 0.92f, ColiseumFinish.Cyan);
            if (distant) continue;
            for (int floor = 0; floor < (stage == 0 ? 5 : 2); floor++)
            {
                float y = 0.16f + floor * 0.155f;
                Ribbon(g, a, b, c, d, n, 0.39f, 0.59f, y, y + 0.045f, ColiseumFinish.Metal);
                if ((floor + i + seed) % 3 == 0)
                    Ribbon(g, a, b, c, d, n * 1.9f, 0.42f, 0.53f, y + 0.011f, y + 0.03f, ColiseumFinish.Cyan);
            }
        }
    }

    private static void Ribbon(ColiseumGeometry g, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal,
        float left, float right, float low, float high, ColiseumFinish finish)
    {
        Vector3 lb = Vector3.Lerp(a, b, left), lt = Vector3.Lerp(d, c, left);
        Vector3 rb = Vector3.Lerp(a, b, right), rt = Vector3.Lerp(d, c, right);
        Vector3 offset = normal * 0.045f;
        g.Quad(Vector3.Lerp(lb, lt, low) + offset, Vector3.Lerp(lb, lt, high) + offset,
            Vector3.Lerp(rb, rt, high) + offset, Vector3.Lerp(rb, rt, low) + offset, finish);
    }
}
