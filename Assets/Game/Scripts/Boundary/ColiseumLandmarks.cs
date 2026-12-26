using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>The two elevated landmarks, their open concourses, and the walking return from the station.</summary>
public static class ColiseumLandmarks
{
    public static readonly Vector3 Eye = new(-89f, 62f, -119f);
    public static readonly Vector3 Station = new(32f, StationFloor + 4f, -105f);
    public const float StationRadius = 27.2f;
    public const float StationFloor = 34f;

    private static readonly Vector3 Face = new Vector3(0.338f, 0f, -0.941f).normalized;
    private static readonly Vector3 Right = Vector3.Cross(Face, Vector3.up);
    private static readonly Vector3 TowerBase = new Vector3(Eye.x, 0f, Eye.z) - Face * 11.8f;
    private const int Sides = 32;

    public static void Build(ColiseumGeometry geo)
    {
        geo.SetLandmarkLights(Eye, Station);
        geo.BeginTower();
        CyanTower(geo);
        geo.EndTower();
        geo.BuildStation(SphereStation);
        if (geo.Visuals) AddRadiance(geo);
        geo.BuildStation(g=>Walkway(g,ReturnWalk));
    }

    private static Vector3 Tower(float x, float y, float depth) =>
        TowerBase + Right * x + Vector3.up * y + Face * depth;

    private static void CyanTower(ColiseumGeometry g)
    {
        var rotation = Quaternion.LookRotation(-Face);
        TowerConcourseFloor(g);
        g.Box(Tower(0, 21.5f, 0), new Vector3(32f, 1.5f, 24f), rotation, ColiseumFinish.Obsidian, true);
        // Four widely spaced corner legs keep a true cross-route beneath the ribbed hull.
        for (int side = -1; side <= 1; side += 2)
        for (int depth = -1; depth <= 1; depth += 2)
        {
            // Open the side of the southwest spoke for its two flanking running lanes.
            float legX = side < 0 && depth < 0 ? -14.8f : side*13.2f;
            float legZ = side < 0 && depth < 0 ? -14.2f : depth*9.6f;
            g.Box(Tower(legX, 12.96f, legZ), new Vector3(4.4f, 15.88f, 3.7f),
                rotation, ColiseumFinish.Slate, true);
            g.Box(Tower(legX-side*0.65f, 13.8f, legZ+depth*1.91f), new Vector3(0.34f, 12f, 0.16f),
                rotation, ColiseumFinish.Cyan);
        }

        // Eight-sided sections produce a deep central face, angular shoulders and a split, rising crown.
        float[] levels = {22.2f, 30f, 45f, 59f, 74f, 86f, 100f, 114f};
        float[] widths = {17.2f, 14.1f, 13.2f, 12.0f, 12.6f, 10.5f, 7.6f, 2.7f};
        float[] depths = {11.8f, 10.9f, 9.7f, 10.1f, 9.9f, 8.1f, 6.8f, 1.9f};
        Vector2[] hull = {new(-0.78f,1),new(0.78f,1),new(1,0.56f),new(1,-0.60f),
            new(0.65f,-1),new(-0.68f,-1),new(-1,-0.58f),new(-1,0.56f)};
        for (int j = 0; j < levels.Length-1; j++)
        for (int i = 0; i < hull.Length; i++)
        {
            int next = (i + 1) % hull.Length;
            Vector3 a = Tower(hull[i].x*widths[j], levels[j], hull[i].y*depths[j]);
            Vector3 b = Tower(hull[next].x*widths[j], levels[j], hull[next].y*depths[j]);
            Vector3 c = Tower(hull[next].x*widths[j+1], levels[j+1], hull[next].y*depths[j+1]);
            Vector3 d = Tower(hull[i].x*widths[j+1], levels[j+1], hull[i].y*depths[j+1]);
            Vector3 outward = ((hull[i].x+hull[next].x)*Right + (hull[i].y+hull[next].y)*Face);
            FaceQuad(g,a,b,c,d,outward, i == 2 || i == 6 ? ColiseumFinish.Slate : ColiseumFinish.Obsidian,true);
            if (g.DrawFacade) g.Beam(a,d,0.27f,ColiseumFinish.Edge);
            if (j == levels.Length-2) FaceTri(g,d,c,Tower(0,119f,0),outward,ColiseumFinish.Obsidian,true);
        }
        if (!g.DrawFacade) return;

        TowerUndercroft(g, rotation);

        // Tall pointed buttresses wrap beside the eye, opening up into Gothic, forked shoulders.
        for (int side=-1; side<=1; side+=2)
        {
            for (int rib=0; rib<5; rib++)
            {
                float s = side;
                float bottom = 2.4f + rib * 2.75f;
                float mid = 7.8f + rib * 1.30f;
                float peak = 3.4f + rib * 2.1f;
                float summit = 91f + ((rib*7+2)%13);
                Vector3 a = Tower(s*bottom,22.6f,12.05f-rib*0.18f);
                Vector3 b = Tower(s*(mid-3.4f),41f-rib*1.35f,11.0f-rib*0.11f);
                Vector3 c = Tower(s*mid,52.5f-rib*0.26f,10.9f-rib*0.08f);
                Vector3 d = Tower(s*(mid+1.2f),68.4f+rib*0.58f,10.85f-rib*0.21f);
                Vector3 e = Tower(s*peak,83f+rib*0.34f,9.2f-rib*0.24f);
                Vector3 tip = Tower(s*(peak+0.7f),summit,5.7f-rib*0.15f);
                Blade(g,a,b,c,0.65f);
                Blade(g,c,d,e,0.54f);
                Blade(g,e,Vector3.Lerp(e,tip,0.48f)+Right*s*0.52f,tip,0.42f);
            }
            for (int i=0;i<3;i++)
            {
                float x = side*(12.5f+i*0.94f);
                Vector3 root = Tower(x,27f-i*1.25f,7.3f-i*1.8f);
                Vector3 kink = Tower(x+side*1.7f,34f+i*3.1f,8.2f-i*1.95f);
                Blade(g,root,kink,Tower(x+side*(0.3f+i*0.25f),52f+i*4.0f,6.9f-i*1.48f),0.91f);
            }
            g.Beam(Tower(side*1.28f,23f,11.6f),Tower(side*1.02f,33f,10.75f),0.43f,ColiseumFinish.Cyan);
            g.Beam(Tower(side*12.1f,47f,7.85f),Tower(side*11.6f,71f,7.67f),0.16f,ColiseumFinish.Cyan);
        }

        // Inset iris, radial dividers and paired armoured bezel lips. The camera sees a circular core.
        Ring(g,Eye-Face*0.5f,Face,0.02f,7.51f,ColiseumFinish.Edge);
        Ring(g,Eye-Face*0.24f,Face,6.78f,7.18f,ColiseumFinish.Metal);
        Ring(g,Eye,Face,4.24f,6.65f,ColiseumFinish.Cyan);
        Ring(g,Eye+Face*0.09f,Face,0f,3.95f,ColiseumFinish.Cyan);
        for (int i=0;i<12;i++)
        {
            float angle = i*Mathf.PI/6f;
            Vector3 spoke = Right*Mathf.Cos(angle)+Vector3.up*Mathf.Sin(angle);
            g.Beam(Eye+Face*0.13f+spoke*4.20f,Eye+Face*0.13f+spoke*6.68f,0.29f,ColiseumFinish.Obsidian);
        }
    }

    private static void TowerUndercroft(ColiseumGeometry g, Quaternion rotation)
    {
        // Shoulder plates wrap the existing front legs. The concourse remains open between
        // them and connects directly to the spoke at the rear corner.
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * 13.2f;
            Blade(g, Tower(x, 5.12f, 11.25f), Tower(x, 13.8f, 11.55f),
                Tower(side * 14.5f, 22.15f, 11.25f), 1.63f);
            g.Box(Tower(x, 7.05f, 11.55f), new Vector3(3.65f, 0.59f, 0.32f),
                rotation, ColiseumFinish.Metal);
            g.Beam(Tower(x - side * 0.72f, 7.42f, 11.58f),
                Tower(x - side * 0.72f, 10.98f, 11.64f), 0.14f, ColiseumFinish.Cyan);
        }

        // A severed inhabited shaft hangs beneath the concourse. The asymmetric skirt
        // narrows toward the left of the vortex. Its crown fits beneath the clipped floor,
        // outside the orbit, and has no exposed upward-facing platform or collider.
        Vector2[] section = {
            new(-1f,0.53f), new(-0.75f,1f), new(0.64f,1f), new(1f,0.48f),
            new(1f,-0.48f), new(0.52f,-1f), new(-0.7f,-1f), new(-1f,-0.50f)
        };
        float[] breaks = { -32f, -30.5f, -44.3f, -45.2f, -38f, -28f, -36f, -35.1f };
        Vector3 RingPoint(int index, float x, float y, float width, float front)
        {
            Vector2 point = section[index];
            return Tower(x + point.x * width, y, 1.8f + point.y * front);
        }
        for (int i = 0; i < section.Length; i++)
        {
            int j = (i + 1) % section.Length;
            Vector3 normal = Right * (section[i].x + section[j].x) + Face * (section[i].y + section[j].y);
            Vector3 a = RingPoint(i, -6f, 4.40f, 10f, 7f), b = RingPoint(j, -6f, 4.40f, 10f, 7f);
            Vector3 c = RingPoint(i, -9f, -12.6f, 8.9f, 6.6f), d = RingPoint(j, -9f, -12.6f, 8.9f, 6.6f);
            Vector3 e = RingPoint(i, -15f, breaks[i], 5.6f, 4.1f), f = RingPoint(j, -15f, breaks[j], 5.6f, 4.1f);
            var skin = i % 3 == 0 ? ColiseumFinish.Slate : ColiseumFinish.Obsidian;
            FaceQuad(g, a, b, d, c, normal, skin);
            FaceQuad(g, c, d, f, e, normal, i % 2 == 0 ? skin : ColiseumFinish.Slate);
            FaceTri(g, e, f, Tower(-16f, -43.5f, 1.7f), Vector3.down, ColiseumFinish.Edge);
            g.Beam(a, c, 0.25f, ColiseumFinish.Edge);
            g.Beam(c, e, 0.19f, ColiseumFinish.Edge);
            if (i == 1 || i == 3 || i == 7)
            {
                Vector3 n = normal.normalized * 0.10f;
                g.Beam(Vector3.Lerp(a, c, 0.24f) + n, Vector3.Lerp(a, c, 0.72f) + n,
                    0.16f, ColiseumFinish.Cyan);
                g.Beam(Vector3.Lerp(c, e, 0.21f) + n, Vector3.Lerp(c, e, 0.40f) + n,
                    0.13f, ColiseumFinish.Cyan);
            }
        }
    }

    private static void TowerConcourseFloor(ColiseumGeometry g)
    {
        // The inner corner is above the ascending southwest spoke. Clip the floor to
        // the spoke's actual arrival line so players can reach the level concourse.
        Vector3[] corners={Tower(-17.5f,5.03f,-14f),Tower(17.5f,5.03f,-14f),
            Tower(17.5f,5.03f,14f),Tower(-17.5f,5.03f,14f)};
        Vector3 outward=ColiseumGeometry.Polar(225f,1f,0f);
        var sill=new List<Vector3>(5);
        for(int i=0;i<corners.Length;i++)
        {
            Vector3 a=corners[i],b=corners[(i+1)%corners.Length];
            float da=Vector3.Dot(a,outward)-136.22f, db=Vector3.Dot(b,outward)-136.22f;
            if(da>=0f) sill.Add(a);
            if((da>=0f)!=(db>=0f)) sill.Add(Vector3.Lerp(a,b,da/(da-db)));
        }
        Vector3 down=Vector3.down*0.62f;
        for(int i=1;i<sill.Count-1;i++)
        {
            FaceTri(g,sill[0],sill[i],sill[i+1],Vector3.up,ColiseumFinish.Slate,true);
            FaceTri(g,sill[0]+down,sill[i]+down,sill[i+1]+down,Vector3.down,ColiseumFinish.Obsidian,true);
        }
        for(int i=0;i<sill.Count;i++)
        {
            Vector3 a=sill[i],b=sill[(i+1)%sill.Count];
            g.Quad(a+down,b+down,b,a,ColiseumFinish.Edge,true);
        }
    }

    private static void Blade(ColiseumGeometry g, Vector3 basePoint, Vector3 knee, Vector3 tip, float width)
    {
        Vector3 left = knee - Right * width, right = knee + Right * width;
        Vector3 spine = knee + Face * (0.54f + width);
        FaceTri(g,basePoint,left,spine,Face,ColiseumFinish.Obsidian);
        FaceTri(g,basePoint,spine,right,Face,ColiseumFinish.Slate);
        FaceTri(g,tip,spine,left,Face,ColiseumFinish.Obsidian);
        FaceTri(g,tip,right,spine,Face,ColiseumFinish.Slate);
    }

    private static Vector3 Globe(float longitude,float latitude,float lift=0f)
    {
        float a=longitude*Mathf.Deg2Rad, b=latitude*Mathf.Deg2Rad;
        float radius=StationRadius+lift, horizontal=Mathf.Cos(b)*radius;
        return Station+new Vector3(Mathf.Sin(a)*horizontal,Mathf.Sin(b)*radius,Mathf.Cos(a)*horizontal);
    }

    private static bool Door(float degrees)
    {
        int cardinal = Mathf.RoundToInt(degrees / 90f);
        return Mathf.Abs(Mathf.DeltaAngle(degrees, cardinal * 90f)) < (cardinal%2==0 ? 10f : 20f);
    }

    private static void SphereStation(ColiseumGeometry g)
    {
        // The equatorial deck is a single level in all four directions. Hull above and below
        // is collidable; the four cutouts are omitted in both the visible and the collision meshes.
        Vector3 hub = new Vector3(Station.x, StationFloor, Station.z);
        Vector3 thickness = Vector3.down * 1.10f;
        // Each quadrant includes its two half-doorways. Shared edges have identical vertices.
        for (int quadrant = 0; quadrant < 4; quadrant++)
        {
            Quaternion turn = Quaternion.Euler(0, quadrant * 90f, 0);
            Vector3 previous = hub + turn * new Vector3(0,0,34f);
            void Edge(float x, float z)
            {
                Vector3 next = hub + turn * new Vector3(x,0,z);
                g.Tri(hub,previous,next,ColiseumFinish.Slate,true);
                g.Tri(hub+thickness,next+thickness,previous+thickness,ColiseumFinish.Slate,true);
                g.Quad(previous,previous+thickness,next+thickness,next,ColiseumFinish.Edge,true);
                previous = next;
            }
            float radius = Mathf.Sqrt(StationRadius*StationRadius - 16f);
            float angle = Mathf.Asin(6.5f/radius);
            Edge(6.5f,34f);
            for (int i = 0; i <= 8; i++)
            {
                float t = Mathf.Lerp(angle, Mathf.PI*.5f-angle, i/8f);
                Edge(radius*Mathf.Sin(t),radius*Mathf.Cos(t));
            }
            Edge(34f,6.5f);
            Edge(34f,0);
        }
        float[] latitudes={-87f,-73f,-54f,-39f,-24f,-9f,18f,29f,43f,57f,73f,87f};
        const float step=360f/Sides;
        for(int s=0;s<Sides;s++)
        {
            float a=s*step, b=(s+1)*step, mid=(a+b)*0.5f;
            for(int j=0;j<latitudes.Length-1;j++)
            {
                float low=latitudes[j], high=latitudes[j+1];
                if (low==-9f && Door(mid)) continue;
                bool hotPlate = low==43f || low==-73f;
                var finish=low>=-39f && low<29f ? ColiseumFinish.Obsidian : ColiseumFinish.Violet;
                if (low==-87f || low==73f) finish=ColiseumFinish.Obsidian;
                Vector3 pa=Globe(a,low), pb=Globe(b,low), pc=Globe(b,high), pd=Globe(a,high);
                g.Quad(pa,pb,pc,pd,finish,true);
                if (low==-9f || low==-24f || low==18f)
                    g.Quad(Globe(a,high,-0.32f),Globe(b,high,-0.32f),Globe(b,low,-0.32f),
                        Globe(a,low,-0.32f),ColiseumFinish.Obsidian,true);
                else
                    g.Quad(pd,pc,pb,pa,finish,true,false); // Inner collision face for shots fired inside the globe.
                if (!g.Visuals) continue;
                if ((s%4==1 || s%7==2) && !hotPlate && (j==3 || j==6 || j==7))
                {
                    for (int micro=0;micro<3;micro++)
                    {
                        float start=Mathf.Lerp(a,b,0.16f+micro*0.13f);
                        g.Beam(Globe(start,low+2.1f,0.19f),Globe(start+0.85f,low+2.1f,0.19f),
                            0.13f,ColiseumFinish.Magenta);
                    }
                }
                if (s%4==1 && j>0 && j<10)
                    g.Beam(Globe(a,low,0.21f),Globe(a,high,0.21f),0.40f,ColiseumFinish.Edge);
            }
            if (!g.Visuals) continue;
            if (!Door(mid))
            {
                // Recessed service race wraps each closed equatorial bay. Each mouth keeps
                // its full angular aperture for both the transit view and the player.
                g.Quad(Globe(a, -2.8f, 0.46f), Globe(b, -2.8f, 0.46f),
                    Globe(b, 4f, 0.46f), Globe(a, 4f, 0.46f), ColiseumFinish.Edge);
                g.Quad(Globe(a + 0.35f, -1.7f, 0.59f), Globe(b - 1.2f, -1.7f, 0.59f),
                    Globe(b - 0.55f, 2.9f, 0.59f), Globe(a + 1.1f, 2.9f, 0.59f), ColiseumFinish.Metal);
                g.Beam(Globe(a + 0.6f, 4.2f, 0.52f), Globe(b - 0.8f, 4.2f, 0.52f),
                    0.11f, s % 4 == 0 ? ColiseumFinish.Violet : ColiseumFinish.Magenta);
            }
            // Armoured latitude bands and thin recessed hot seams describe the paneled globe.
            foreach(float lat in BeltLatitudes)
            {
                g.Quad(Globe(a,lat-0.75f,0.24f),Globe(b,lat-0.75f,0.24f),
                    Globe(b,lat+0.75f,0.24f),Globe(a,lat+0.75f,0.24f),ColiseumFinish.Edge);
                if (s%6!=1 && (lat==18f || lat==-39f || lat==57f))
                    g.Beam(Globe(a+0.32f,lat+0.88f,0.25f),Globe(b-0.32f,lat+0.88f,0.25f),
                        0.18f,ColiseumFinish.Magenta);
            }
        }

        // Closed poles and articulated tapered stem. Keep it narrow at lower skyway height.
        Lathe(g,-13f,1.45f,-1f,2.5f,ColiseumFinish.Obsidian,true);
        Lathe(g,-1f,2.5f,4.5f,3.8f,ColiseumFinish.Violet,true);
        Lathe(g,4.5f,4.6f,8.5f,6.1f,ColiseumFinish.Obsidian,true);
        Lathe(g,8.5f,6.96f,Station.y-StationRadius+1.53f,8.9f,ColiseumFinish.Violet,true);
        if (!g.Visuals) return;
        for(int k=0;k<4;k++)
        {
            float a=k*90f;
            Vector3 outwards = ColiseumGeometry.Polar(a,1,0);
            Vector3 lateral = Vector3.Cross(Vector3.up,outwards);
            for(int side=-1;side<=1;side+=2)
            {
                Vector3 offset=lateral*side;
                g.Beam(Station+outwards*7f+offset*5.34f-Vector3.up*3.94f,
                    Station+outwards*33.6f+offset*5.34f-Vector3.up*3.94f,0.14f,ColiseumFinish.Magenta);
                g.Beam(Station+outwards*(StationRadius-2.30f)+offset*11.0f-Vector3.up*3.75f,
                    Station+outwards*(StationRadius-2.9f)+offset*11.0f+Vector3.up*8.9f,0.48f,ColiseumFinish.Violet);
            }
        }
        // Armoured tunnel mouths hide the rectangular shell cut. Each arch keeps the
        // full central walking line and camera path open through a concentric circular throat.
        for (int portal=0; portal<4; portal++)
        {
            Vector3 direction = ColiseumGeometry.Polar(portal*90f,1f,0f);
            Vector3 mouth = Station+direction*(StationRadius-1.9f)+Vector3.up*1.75f;
            Portal(g,mouth,direction);
            Portal(g,mouth-direction*5.25f,direction);
        }
        Socket(g,new Vector3(-0.71f,0,-0.705f).normalized,7.1f);
        Socket(g,new Vector3(0.53f,0,-0.848f).normalized,4.25f);
        Lathe(g,Station.y+StationRadius-1.1f,8.1f,Station.y+StationRadius+0.9f,5.7f,ColiseumFinish.Edge,false);
        Lathe(g,Station.y+StationRadius+0.9f,5.7f,Station.y+StationRadius+1.6f,1.8f,ColiseumFinish.Violet,false);
        for(int i=0;i<5;i++)
        {
            Vector3 mast=Station+new Vector3(-3.3f+i*1.64f,StationRadius+0.7f,(i%2)*1.0f);
            g.Beam(mast,mast+new Vector3(0.22f,3.7f+((i*7)%9),0.21f),i==3?0.42f:0.24f,ColiseumFinish.Edge);
        }
    }

    private static void Portal(ColiseumGeometry g, Vector3 center, Vector3 normal)
    {
        Vector3 across = Vector3.Cross(Vector3.up,normal);
        // A flat cut along the base leaves the authoritative floor continuously level.
        const int segments=32;
        for (int i=0;i<segments;i++)
        {
            float a=i*2f*Mathf.PI/segments,b=(i+1)*2f*Mathf.PI/segments;
            Vector3 p=across*Mathf.Cos(a)+Vector3.up*Mathf.Sin(a);
            Vector3 q=across*Mathf.Cos(b)+Vector3.up*Mathf.Sin(b);
            if (p.y < -0.61f || q.y < -0.61f) continue;
            bool serviceDoor=Mathf.Abs(normal.z)>0.9f;
            float outerWidth=serviceDoor ? 7.7f : 12.7f;
            float outerHeight=serviceDoor ? 7.4f : 9.7f;
            Vector3 outerA=center+across*(Mathf.Cos(a)*outerWidth)+Vector3.up*(Mathf.Sin(a)*outerHeight);
            Vector3 outerB=center+across*(Mathf.Cos(b)*outerWidth)+Vector3.up*(Mathf.Sin(b)*outerHeight);
            float radius=serviceDoor ? 4.8f : 7.6f;
            Vector3 innerA=center+p*radius,innerB=center+q*radius;
            FaceQuad(g,outerA,outerB,innerB,innerA,normal,ColiseumFinish.Violet);
            Vector3 rear=-normal*1.8f;
            FaceQuad(g,innerA,innerB,innerB+rear,innerA+rear,-(p+q),ColiseumFinish.Metal);
            if(i%8!=3) g.Beam(innerA+normal*0.14f,innerB+normal*0.14f,0.18f,ColiseumFinish.Magenta);
        }
    }

    // A bounded URP mesh gives the active surfaces local illumination even on cameras that
    // run without bloom. It follows the plated hull and leaves the open transit portals empty.
    private static void AddRadiance(ColiseumGeometry g)
    {
        var verts = new List<Vector3>();
        var coordinates = new List<Vector4>();
        var indices = new List<int>();
        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float mode)
        {
            int n=verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            coordinates.Add(new Vector4(0,0,mode,0)); coordinates.Add(new Vector4(1,0,mode,0));
            coordinates.Add(new Vector4(1,1,mode,0)); coordinates.Add(new Vector4(0,1,mode,0));
            indices.Add(n); indices.Add(n+1); indices.Add(n+2);
            indices.Add(n); indices.Add(n+2); indices.Add(n+3);
        }

        float[] lat={-87f,-73f,-54f,-39f,-24f,-9f,18f,29f,43f,57f,73f,87f};
        for(int sector=0;sector<Sides;sector++)
        for(int j=0;j<lat.Length-1;j++)
        {
            float a=sector*(360f/Sides),b=(sector+1)*(360f/Sides);
            if (lat[j]==-9f && Door((a+b)*0.5f)) continue;
            Quad(Globe(a,lat[j],0.07f),Globe(b,lat[j],0.07f),Globe(b,lat[j+1],0.07f),
                Globe(a,lat[j+1],0.07f),0);
        }
        Vector3 across=Vector3.Cross(Vector3.up,Face);
        Vector3 center=Eye+Face*0.15f;
        const float glowSpan=12f;
        Quad(center-(across+Vector3.up)*glowSpan,center+(across-Vector3.up)*glowSpan,
            center+(across+Vector3.up)*glowSpan,center+(-across+Vector3.up)*glowSpan,1);

        var lifetime=g.Root.GetComponent<ColiseumMeshLifetime>();
        var mesh=new Mesh { name="Sphere panel radiance and cyan focal glass" };
        lifetime.Own(mesh);
        mesh.SetVertices(verts); mesh.SetUVs(0,coordinates); mesh.SetTriangles(indices,0);
        mesh.RecalculateBounds();
        var shader=Resources.Load<Shader>("Boundary/ColiseumLandmarkGlow");
        if (!shader) throw new System.InvalidOperationException("Missing Boundary/ColiseumLandmarkGlow shader.");
        var material=new Material(shader) { name="Coliseum local landmark radiance" };
        material.SetVector("_Centre",Station);
        lifetime.Own(material);
        var obj=new GameObject("Armoured panel radiance and optical iris");
        obj.transform.SetParent(g.Root,false);
        obj.AddComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial=material;
        renderer.shadowCastingMode=ShadowCastingMode.Off;
        renderer.receiveShadows=false;
        mesh.UploadMeshData(true);
    }

    private static readonly float[] BeltLatitudes = {-73f,-54f,-39f,-9f,18f,43f,57f,73f};

    private static void Socket(ColiseumGeometry g, Vector3 normal, float radius)
    {
        Vector3 center=Station+normal*(StationRadius-0.85f)+Vector3.up*0.4f;
        Vector3 across=Vector3.Cross(Vector3.up,normal);
        for(int i=0;i<16;i++)
        {
            float a=i*2f*Mathf.PI/16f, b=(i+1)*2f*Mathf.PI/16f;
            Vector3 ra=across*Mathf.Cos(a)+Vector3.up*Mathf.Sin(a);
            Vector3 rb=across*Mathf.Cos(b)+Vector3.up*Mathf.Sin(b);
            FaceQuad(g,center+ra*radius,center+rb*radius,center+normal*1.45f+rb*radius,
                center+normal*1.45f+ra*radius,ra+rb,ColiseumFinish.Violet);
        }
        center+=normal*1.51f;
        Ring(g,center,normal,0f,radius,ColiseumFinish.Edge);
        Ring(g,center+normal*0.03f,normal,radius*0.73f,radius*0.92f,ColiseumFinish.Violet);
        Ring(g,center+normal*0.08f,normal,radius*0.47f,radius*0.64f,ColiseumFinish.Metal);
        // The pressure housing projects beyond its outer annulus and narrows along a
        // dark mechanical axle. Four clevises bite into the rim of the bearing.
        Vector3 tip = center + normal * (radius * 0.43f);
        for (int i = 0; i < 16; i++)
        {
            float angle = i * Mathf.PI / 8f, next = (i + 1) * Mathf.PI / 8f;
            Vector3 a = across * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle);
            Vector3 b = across * Mathf.Cos(next) + Vector3.up * Mathf.Sin(next);
            FaceQuad(g, center + a * (radius * 0.51f), center + b * (radius * 0.51f),
                tip + b * (radius * 0.29f), tip + a * (radius * 0.29f), a + b,
                i % 4 == 1 ? ColiseumFinish.Violet : ColiseumFinish.Metal);
            if (i % 4 == 0)
            {
                Vector3 shoe = center + a * (radius * 0.92f) + normal * 0.28f;
                g.Box(shoe, new Vector3(radius * 0.28f, radius * 0.38f, 0.80f),
                    Quaternion.LookRotation(normal, a), ColiseumFinish.Obsidian);
            }
        }
        Ring(g, tip + normal * 0.10f, normal, 0f, radius * 0.295f, ColiseumFinish.Edge);
        Ring(g, tip + normal * 0.14f, normal, radius * 0.205f, radius * 0.248f, ColiseumFinish.Magenta);

        // The two conduits fan away from the four station doors. Their dark spine and
        // separate struts keep the green-blue express readable on the lower guideway.
        float side = Mathf.Sign(normal.x);
        Vector3 direction = new Vector3(side, 0f, -0.17f).normalized;
        Vector3 elbow = tip + normal * (radius * 0.60f);
        Vector3 end = elbow + direction * (radius * (side < 0f ? 4.4f : 6.2f));
        g.Beam(tip, elbow, radius * 0.37f, ColiseumFinish.Obsidian);
        Vector3 railSide = Vector3.Cross(Vector3.up, direction);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Vector3 offset = railSide * (sign * radius * 0.135f);
            g.Beam(elbow + offset, end + offset, radius * 0.20f, ColiseumFinish.Edge);
            g.Beam(elbow + offset + Vector3.up * (radius * 0.108f),
                end + offset + Vector3.up * (radius * 0.108f), radius * 0.038f, ColiseumFinish.Violet);
        }
        for (int i = 0; i < 3; i++)
        {
            Vector3 joint = Vector3.Lerp(elbow, end, i * 0.44f + 0.05f);
            g.Box(joint, new Vector3(radius * 0.58f, radius * 0.30f, radius * 0.75f),
                Quaternion.LookRotation(direction), ColiseumFinish.Metal);
            g.Beam(joint - railSide * (radius * 0.22f) + Vector3.up * (radius * 0.16f),
                joint + railSide * (radius * 0.22f) + Vector3.up * (radius * 0.16f),
                radius * 0.034f, ColiseumFinish.Magenta);
        }
    }

    private static void Lathe(ColiseumGeometry g,float y0,float r0,float y1,float r1,ColiseumFinish material,bool solid)
    {
        var center = new Vector3(Station.x,0,Station.z);
        for(int i=0;i<24;i++)
        {
            float a=i*15f, b=(i+1)*15f;
            Vector3 loA=center+ColiseumGeometry.Polar(a,r0,y0),loB=center+ColiseumGeometry.Polar(b,r0,y0);
            Vector3 hiA=center+ColiseumGeometry.Polar(a,r1,y1),hiB=center+ColiseumGeometry.Polar(b,r1,y1);
            g.Quad(loA,loB,hiB,hiA,material,solid);
            if (y1==Station.y+StationRadius+1.6f) g.Tri(hiA,hiB,center+Vector3.up*y1,material);
        }
    }

    private static void Ring(ColiseumGeometry g,Vector3 center,Vector3 normal,float inner,float outer,ColiseumFinish finish)
    {
        Vector3 across=Vector3.Cross(Vector3.up,normal);
        for(int i=0;i<40;i++)
        {
            float a=i*2f*Mathf.PI/40f, b=(i+1)*2f*Mathf.PI/40f;
            Vector3 v=across*Mathf.Cos(a)+Vector3.up*Mathf.Sin(a), w=across*Mathf.Cos(b)+Vector3.up*Mathf.Sin(b);
            if (inner<=0.025f) g.Tri(center,center+v*outer,center+w*outer,finish);
            else g.Quad(center+v*inner,center+v*outer,center+w*outer,center+w*inner,finish);
        }
    }

    private const float RampHalfWidth = 2.95f;
    internal const float WestJunctionFraction = .19f;
    private static readonly Vector3 EastDoor = new(66, StationFloor, -105);
    private static readonly Vector3 NorthDoor = new(32, StationFloor, -71);
    private static readonly Vector3 SouthDoor = new(32, StationFloor, -139);
    private static readonly Vector3 SouthLanding = new(32, StationFloor, -149);

    // Two ramps share a level landing. Their inside corners meet at the fork,
    // then each full-width incline follows one heading and one grade to the ring.
    private static Vector3[] Approach(Vector3 door, Vector3 fork, Vector3 target, int side)
    {
        Vector3 offset = Vector3.Cross(Vector3.up, target - fork).normalized * (side * RampHalfWidth);
        return new[] { door, fork + offset, target + offset };
    }

    private static readonly Vector3 EastFork = new(74, StationFloor, -105);
    private static readonly Vector3 NorthFork = new(37, StationFloor, -52);
    private static readonly Vector3 SouthFork = new(30, StationFloor, -157);
    private static readonly Vector3[] ReturnWalk =
        Approach(EastDoor, EastFork, new(172, 12.12f, -85), -1);
    public static int ReturnWalkCount => ReturnWalk.Length;
    public static Vector3 ReturnWalkPoint(int i) => ReturnWalk[i];

    internal static readonly Vector3[][] AdditionalApproaches =
    {
        Approach(NorthDoor, NorthFork, new(92, -2.88f, -31), 1),
        Approach(SouthLanding, SouthFork, new(0, 12.12f, -194), -1),
        new Vector3[]{new(-2, StationFloor, -105), new(-15, StationFloor, -105), new(-98, 5.12f, -105)}
    };

    internal static readonly Vector3[][] StationGalleries =
    {
        Approach(NorthDoor, NorthFork, new(101, -2.88f, -10), -1),
        Approach(SouthLanding, SouthFork, new(-22, 12.12f, -190), 1),
        Approach(EastDoor, EastFork, new(141, 12.12f, -126), 1)
    };

    private static readonly Vector3[] SouthThreshold = { SouthDoor, SouthLanding };

    internal static void BuildApproaches(ColiseumGeometry g)
    {
        Walkway(g, SouthThreshold);
        foreach(var path in AdditionalApproaches) Walkway(g,path);
        foreach (var path in StationGalleries) Walkway(g, path);
        var connectors = SkybridgeConnectors();
        foreach (var path in connectors) Walkway(g, path, joinsSkybridge: true);
        // Trusses also classify baked station triangles on a dedicated server.
        WalkwayCladding(g, SouthThreshold);
        WalkwayCladding(g, ReturnWalk);
        foreach (var path in AdditionalApproaches) WalkwayCladding(g, path);
        foreach (var path in StationGalleries) WalkwayCladding(g, path);
        foreach (var path in connectors) WalkwayCladding(g, path, joinsSkybridge: true);
    }

    internal static Vector3[][] SkybridgeConnectors()
    {
        Vector3 innerDeck = ColiseumSkybridge.DeckEnd(true);
        Vector3 outerDeck = ColiseumSkybridge.DeckEnd(false);
        Vector3 towardStation = Vector3.Cross(outerDeck - innerDeck, Vector3.up).normalized;
        if (Vector3.Dot(towardStation, Station - innerDeck) < 0f) towardStation = -towardStation;
        Vector3 westJunction = Vector3.Lerp(innerDeck, outerDeck, WestJunctionFraction) +
            towardStation * ColiseumSkybridge.DeckHalfWidth;
        Vector3 southJunction = Vector3.Lerp(innerDeck, outerDeck, .65f) +
            towardStation * ColiseumSkybridge.DeckHalfWidth;
        // Meet the bridge along its actual sloping edge, with no switchbacks.
        return new[]
        {
            Connector(westJunction, new Vector3(-8.5f, StationFloor, -102.05f), 13f),
            Connector(southJunction, new Vector3(29.05f, StationFloor, -144f), 5f)
        };

        static Vector3[] Connector(Vector3 start, Vector3 end, float landingLength)
        {
            Vector3 axis = Vector3.ProjectOnPlane(end - start, Vector3.up).normalized;
            // Only the aprons adapt to the adjoining deck edges. Both edges of
            // the long run are parallel and stay at the same height throughout.
            return new[] { start, start + axis * 5f, end - axis * landingLength, end };
        }
    }

    private static Vector3 WalkwayEdge(Vector3[] line, int index, bool joinsSkybridge)
    {
        if (index == 0 && joinsSkybridge)
        {
            Vector3 bridgeAxis = (ColiseumSkybridge.DeckEnd(false) - ColiseumSkybridge.DeckEnd(true)).normalized;
            return bridgeAxis * (Vector3.Dot(Vector3.Cross(Vector3.up, line[1] - line[0]), bridgeAxis)
                >= 0f ? 2.95f : -2.95f);
        }

        if (joinsSkybridge && index == line.Length - 1)
        {
            // Join the side of the existing walkway at its edge, with both top faces flush.
            return line[index].x < 0f ? -Vector3.right * 5.8f : -Vector3.forward * RampHalfWidth;
        }

        int next = Mathf.Min(index + 1, line.Length - 1);
        Vector3 direction = line[next] - line[next - 1];
        return Vector3.Cross(Vector3.up, direction).normalized * RampHalfWidth;
    }

    private static void WalkwayLip(Vector3[] line, int index, bool joinsSkybridge,
        out Vector3 left, out Vector3 right)
    {
        Vector3 center = line[index];
        Vector3 edge = WalkwayEdge(line, index, joinsSkybridge);
        if (index == 0 && !joinsSkybridge && line != AdditionalApproaches[2] && line != SouthThreshold)
        {
            // The two halves of a doorway fan out on the level plaza. Their
            // shared seam ends precisely where the two straight slopes start.
            Vector3 axis = center == EastDoor ? Vector3.right :
                center == NorthDoor ? Vector3.forward : Vector3.back;
            edge = Vector3.Cross(Vector3.up, axis) * (center == SouthLanding ? RampHalfWidth : 2 * RampHalfWidth);
            bool positive = Vector3.Dot(line[1] - (center == EastDoor ? EastFork :
                center == NorthDoor ? NorthFork : SouthFork), edge) > 0;
            left = positive ? center : center - edge;
            right = positive ? center + edge : center;
            return;
        }
        left = center - edge;
        right = center + edge;
    }

    private static void Walkway(ColiseumGeometry g,Vector3[] line, bool joinsSkybridge = false)
    {
        for(int i=0;i<line.Length-1;i++)
        {
            WalkwayLip(line, i, joinsSkybridge, out var a, out var b);
            WalkwayLip(line, i+1, joinsSkybridge, out var d, out var c);
            FaceQuad(g,a,b,c,d,Vector3.up,ColiseumFinish.Obsidian,true);
            // The side armor and soffit are visible from below. Match their full depth for contacts.
            Vector3 drop = Vector3.down * 2.25f;
            void Hull(Vector3 p, Vector3 q, Vector3 r, Vector3 s, Vector3 outward)
            {
                if (Vector3.Dot(Vector3.Cross(q-p,r-p),outward) < 0f)
                    g.Quad(s,r,q,p,ColiseumFinish.Edge,true,false);
                else g.Quad(p,q,r,s,ColiseumFinish.Edge,true,false);
            }
            Hull(a+drop,b+drop,c+drop,d+drop,Vector3.down);
            if (a != line[i]) Hull(a,d,d+drop,a+drop,a-b);
            if (b != line[i]) Hull(b,c,c+drop,b+drop,b-a);
            foreach(int side in new[]{-1,1})
            {
                Vector3 from = side < 0 ? a : b, to = side < 0 ? d : c;
                // No rail or vertical wall through the middle of the landing.
                if (i == 0 && !joinsSkybridge && (from - line[0]).sqrMagnitude < .001f) continue;
                // Leave room for the lip at the shared deck edge.
                if (joinsSkybridge && i == 0)
                    from += (to - from).normalized * .4f;
                bool westLanding = line == AdditionalApproaches[2] && i == line.Length - 2;
                float endDrop = westLanding ? .95f : .34f;
                // Leave an opening where a skybridge connector meets this outside edge.
                if (i == 0 && ((line == AdditionalApproaches[2] && side == 1) ||
                               (line == SouthThreshold && side == 1)))
                {
                    float center = line == AdditionalApproaches[2] ? 6.5f : 5f;
                    float half = line == AdditionalApproaches[2] ? 5.8f : RampHalfWidth;
                    float span = Vector3.ProjectOnPlane(to-from, Vector3.up).magnitude;
                    Trim(from, Vector3.Lerp(from,to,(center-half)/span));
                    Trim(Vector3.Lerp(from,to,(center+half)/span),to);
                }
                else Trim(from,to);

                void Trim(Vector3 start, Vector3 end)
                {
                    g.Beam(start - Vector3.up * .365f, end - Vector3.up * (endDrop+.025f), .58f, ColiseumFinish.Edge, westLanding);
                    Vector3 inset = (end-start).normalized * Mathf.Min(.38f,Vector3.Distance(start,end)*.1f);
                    Vector3 inside = Vector3.Cross(Vector3.up,end-start).normalized * (-side*.14f);
                    g.Beam(start + inset + inside + Vector3.up * .09f, end - inset + inside + Vector3.up * .09f, .12f, ColiseumFinish.Cyan);
                }
            }
        }
    }

    private static void WalkwayCladding(ColiseumGeometry g, Vector3[] line, bool joinsSkybridge = false)
    {
        // The walkable top retains its existing support geometry.
        Vector3 drop = Vector3.down * 2.25f;
        WalkwayLip(line, 0, joinsSkybridge, out var a, out var b);
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        var traces = new List<int>();
        var uv = new List<Vector2>();
        if (!joinsSkybridge) Face(a, b, b + drop, a + drop);
        for (int i = 1; i < line.Length; i++)
        {
            WalkwayLip(line, i-1, joinsSkybridge, out a, out b);
            WalkwayLip(line, i, joinsSkybridge, out var d, out var c);
            if (a != line[i-1]) Face(a, a + drop, d + drop, d);
            if (b != line[i-1]) Face(b, c, c + drop, b + drop);
            Face(a + drop, b + drop, c + drop, d + drop);
            // Recessed trusses give each approach a consistent structural span.
            if (!joinsSkybridge && Vector3.Distance(line[i - 1], line[i]) > 12f)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 from = side < 0 ? a : b;
                    Vector3 to = side < 0 ? d : c;
                    // Keep the original truss geometry clear of the updraft flight path.
                    Vector3 trussShoulder = Vector3.down * 1.25f;
                    Vector3 low = Vector3.Lerp(from, to, .5f) + trussShoulder * 2.6f;
                    g.Beam(from + trussShoulder, low, .38f, ColiseumFinish.Edge);
                    g.Beam(low, to + trussShoulder, .38f, ColiseumFinish.Edge);
                }
            }
            if (g.RendersCity && (line == SouthThreshold || Mathf.Abs(line[i].y - line[i - 1].y) > 1f))
            {
                Trace(a, d);
                Trace(c, b);
            }
            if (g.RendersCity && Mathf.Abs(line[i].y - line[i - 1].y) > 1f)
            {
                // Keep the chevrons the same physical size on short and long inclines.
                float unit = 1f / Vector3.Distance(line[i - 1], line[i]);
                float direction = line[i].y > line[i - 1].y ? 1f : -1f;
                Vector3 Point(float across, float along) =>
                    Vector3.Lerp(Vector3.Lerp(a, b, across), Vector3.Lerp(d, c, across), along)
                    + Vector3.up * .065f;
                foreach (float center in new[] { .5f - 1.5f * unit, .5f + 1.5f * unit })
                {
                    float tip = center + direction * 1.5f * unit;
                    float thickness = .24f * unit;
                    var paint = new Mesh { name = "Ramp direction marking" };
                    paint.vertices = new[] {
                        Point(.29f,center), Point(.29f,center+thickness), Point(.5f,tip+thickness), Point(.5f,tip),
                        Point(.5f,tip), Point(.5f,tip+thickness), Point(.71f,center+thickness), Point(.71f,center)
                    };
                    paint.uv = new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right,
                        Vector2.zero,Vector2.up,Vector2.one,Vector2.right};
                    paint.SetTriangles(new[]{0,1,2,0,2,3,4,5,6,4,6,7},0);
                    paint.RecalculateNormals();
                    g.Root.GetComponent<ColiseumMeshLifetime>().Own(paint);
                    var marking = new GameObject(paint.name,typeof(MeshFilter),typeof(MeshRenderer));
                    marking.transform.SetParent(g.Root,false);
                    marking.GetComponent<MeshFilter>().sharedMesh = paint;
                    var ink = marking.GetComponent<MeshRenderer>();
                    ink.sharedMaterial = g.Material(ColiseumFinish.Cyan);
                    g.RegisterMarking(ink,Point(.5f,tip));
                }
            }
            a = d;
            b = c;
        }
        if (!g.RendersCity) return;
        Face(b, a, a + drop, b + drop);
        Cladding(triangles, ColiseumFinish.Obsidian);
        Cladding(traces, ColiseumFinish.Cyan);

        void Cladding(System.Collections.Generic.List<int> indices, ColiseumFinish finish)
        {
            if (indices.Count == 0) return;
            var mesh = new Mesh { name = "Station ramp cladding" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            g.Root.GetComponent<ColiseumMeshLifetime>().Own(mesh);
            var cladding = new GameObject(mesh.name);
            cladding.transform.SetParent(g.Root, false);
            cladding.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = cladding.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = g.Material(finish);
            g.RegisterStaticSurface(renderer);
        }

        void Trace(Vector3 from, Vector3 to)
        {
            Vector3 outward = Vector3.Cross(Vector3.up, to - from).normalized * .025f;
            Vector3 shallow = drop * .62f + outward;
            Vector3 deep = drop * .84f + outward;
            Vector3 a = Vector3.Lerp(from, to, .12f) + shallow;
            Vector3 b = Vector3.Lerp(from, to, .33f) + deep;
            Vector3 c = Vector3.Lerp(from, to, .67f) + deep;
            Vector3 d = Vector3.Lerp(from, to, .88f) + shallow;
            Strip(a, b);
            Strip(b, c);
            Strip(c, d);

            void Strip(Vector3 start, Vector3 end) =>
                Face(start, start + drop * .048f, end + drop * .048f, end, traces);
        }

        void Face(Vector3 first, Vector3 second, Vector3 third, Vector3 fourth, List<int> indices = null)
        {
            if (!g.RendersCity) return;
            int start = vertices.Count;
            vertices.Add(first);
            vertices.Add(second);
            vertices.Add(third);
            vertices.Add(fourth);
            uv.Add(Vector2.zero);
            uv.Add(Vector2.up);
            uv.Add(Vector2.one);
            uv.Add(Vector2.right);
            (indices ?? triangles).AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
        }
    }

    private static void FaceQuad(ColiseumGeometry g,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 normal,
        ColiseumFinish finish,bool solid=false)
    {
        if(Vector3.Dot(Vector3.Cross(b-a,c-a),normal)>=0f) g.Quad(a,b,c,d,finish,solid);
        else g.Quad(d,c,b,a,finish,solid);
    }

    private static void FaceTri(ColiseumGeometry g,Vector3 a,Vector3 b,Vector3 c,Vector3 normal,
        ColiseumFinish finish,bool solid=false)
    {
        if(Vector3.Dot(Vector3.Cross(b-a,c-a),normal)>=0f) g.Tri(a,b,c,finish,solid);
        else g.Tri(c,b,a,finish,solid);
    }
}
