using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// All peers construct the same static colliders before the first simulation step.
// Only the existing replicated phase clock drives erosion. No network prefabs or new RPCs.
public sealed class BoundarySkyline : MonoBehaviour
{
    public const float AreaMultiplier = 5f;
    public static float HorizonY => IsColiseum ? -96f : -64f;
    public const float Pitch = 38f;
    public const float OriginalRadius = 106f;
    public static float Radius => OriginalRadius * Mathf.Sqrt(AreaMultiplier);
    public static bool Enabled
    {
        get
        {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
            return Application.isPlaying;
#else
            return false;
#endif
        }
    }

    private const int Seed = 93751;
    private readonly List<Section> sections = new List<Section>();
    private readonly HashSet<Collider> pressureGlass = new HashSet<Collider>();
    private readonly Dictionary<Collider, int> couplings = new Dictionary<Collider, int>();
    private readonly Dictionary<int, Transform> bridges = new Dictionary<int, Transform>();
    private readonly HashSet<int> releasedBridges = new HashSet<int>();
    private readonly List<Material> materials = new List<Material>();
    private readonly List<Mesh> meshes = new List<Mesh>();
    private Transform batchRoot;
    private LanternCityMesh batch;
    private Material architecture, cellMaterial, glassMaterial;
    private readonly Dictionary<CityFinish,Mesh> cellMeshes=new Dictionary<CityFinish,Mesh>();
    private CityFractureWorld fractureWorld;
    private int sector;
    private LanternCityLighting lighting;
    private UnityEngine.Rendering.VolumeProfile volumeProfile;
    private UnityEngine.Rendering.Universal.Bloom bloom;
    private UnityEngine.Rendering.AmbientMode previousAmbientMode;
    private Color previousAmbient;
    private int lightingRevision;
    private bool visuals;
    private Transform ring;
    private Mesh splinters;
    private Material sparkMaterial;
    private MaterialPropertyBlock fracture;
    private static BoundarySkyline active;
    private bool concentric;
    public static bool IsColiseum => active != null && active.concentric;

    private sealed class Section
    {
        public Transform root;
        public Vector3 origin;
        public float release;
        public Collider[] colliders;
        public float lastProgress = -1f;
        public MeshRenderer skin;
        public float lastCrack;
    }

    public static bool TryGetCoupling(Collider hit, out int id)
    {
        if (active != null && active.couplings.TryGetValue(hit, out id)) return true;
        id = -1;
        return false;
    }

    public static void ServerStrikeBridges(BoundaryMatchController director, CityImpactKind kind,
        Vector3 origin, Vector3 direction, float travel,float force=32f)
    {
        if (active==null || director==null || !director.isServer ||
            director.gameObject.scene!=active.gameObject.scene) return;
        foreach (var entry in active.couplings)
        {
            Collider target=entry.Key;
            if(!target.enabled || !target.gameObject.activeInHierarchy || active.releasedBridges.Contains(entry.Value))
                continue;
            float distance=Mathf.Clamp(Vector3.Dot(target.bounds.center-origin,direction),0,travel);
            Vector3 contact=target.ClosestPoint(origin+direction*distance);
            if(CityFractureRules.Damage(force,CityFractureRules.Weight(kind,contact-origin,direction,travel))<1f) continue;
            director.ServerRegisterPlatformContact(entry.Value);
            SetBridgeReleased(entry.Value);
        }
    }

    public static void SetBridgeReleased(int id)
    {
        if (active != null && active.bridges.TryGetValue(id, out Transform span) && active.releasedBridges.Add(id))
            active.StartCoroutine(active.DropBridge(span));
    }

    private System.Collections.IEnumerator DropBridge(Transform span)
    {
        foreach (Collider c in span.GetComponentsInChildren<Collider>()) c.enabled = false;
        if (visuals && span.gameObject.activeInHierarchy)
        {
            Vector3 pivot = span.position;
            Vector3 hinge = span.right;
            Transform burst=Group(span,"Reactor flash",span.Find("Flux coupling").localPosition);
            var filter=burst.gameObject.AddComponent<MeshFilter>();
            filter.sharedMesh=splinters;
            burst.gameObject.AddComponent<MeshRenderer>().sharedMaterial=sparkMaterial;
            // The server has removed collision already. Finish the local folding
            // effect on a real-time deadline, including frames that contain a
            // phase freeze, a long load or a capped simulation delta.
            double start = Time.realtimeSinceStartupAsDouble;
            float angle = 0;
            while (true)
            {
                float t = Mathf.Clamp01((float)((Time.realtimeSinceStartupAsDouble - start) * 2.0));
                burst.localScale=Vector3.one * (0.2f+5f*t);
                float next = 82f * t * t;
                span.RotateAround(pivot, hinge, next - angle);
                angle = next;
                if(t>=1f) break;
                yield return null;
            }
            Destroy(burst.gameObject);
        }
        span.gameObject.SetActive(false);
    }

    public static void RestoreBridges()
    {
        if (active == null) return;
        active.StopAllCoroutines();
        foreach (int id in active.releasedBridges)
        {
            Transform span = active.bridges[id];
            Transform burst=span.Find("Reactor flash");
            if(burst!=null) Destroy(burst.gameObject);
            span.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            span.gameObject.SetActive(true);
            foreach (Collider c in span.GetComponentsInChildren<Collider>()) c.enabled = true;
        }
        active.releasedBridges.Clear();
    }

    public static bool IsSurface(Collider c) =>
        active != null && c != null && c.transform.root == active.transform;

    public static bool IsPressureGlass(Collider surface) =>
        active != null && active.pressureGlass.Contains(surface);

#if UNITY_EDITOR
    public Vector3? PracticeRecoveryPad { get; set; }
#endif

    public static Vector3 RecoveryLanding(Vector3 from)
    {
#if UNITY_EDITOR
        if (active != null && active.PracticeRecoveryPad.HasValue) return active.PracticeRecoveryPad.Value;
#endif
        if (active != null && active.concentric) return ColiseumLanding(from, false);
        return LanternCityLayout.Landing(from);
    }

    public static Vector3 PracticeDummyLanding(Vector3 human, Vector3 arenaCenter)
    {
        return active != null && active.concentric ? ColiseumLanding(human, true) : RecoveryLanding(arenaCenter);
    }

    private static Vector3 ColiseumLanding(Vector3 from, bool opposite)
    {
        Vector3 west = ColiseumMap.Spawn(true), east = ColiseumMap.Spawn(false);
        // The elevated bridge is diagonal and both markers can be west of the
        // world origin. Recovery takes the nearer deck marker; the dummy faces it.
        Vector3 toWest = west - from, toEast = east - from;
        toWest.y = toEast.y = 0;
        bool nearerWest = toWest.sqrMagnitude <= toEast.sqrMagnitude;
        return nearerWest != opposite ? west : east;
    }

    // Face across the shared central hall so a larger city still opens with a duel.
    private static Vector3 DuelSpawn(bool west) =>
        new Vector3(west ? -16.5f : 16.5f, PlayerMovement.StandingCenterHeight + 0.15f, 0);

    public static void Install(Scene scene)
    {
        if (active != null && active.gameObject.scene == scene) return;
        var root = new GameObject("Boundary Skyline");
        SceneManager.MoveGameObjectToScene(root, scene);
        active = root.AddComponent<BoundarySkyline>();
        bool includeVisuals = !Application.isBatchMode && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
        active.concentric = ColiseumMap.Selected;
        if (active.concentric) ColiseumMap.Build(root.transform, includeVisuals);
        else active.Build(includeVisuals);

        foreach (GameObject item in scene.GetRootGameObjects())
        {
            switch (item.name)
            {
                case "Boundary Authored Stadium":
                case "Wall":
                case "Enviorment":
                    item.SetActive(false);
                    break;
                case "GamePiece":
                    foreach (Transform child in item.transform)
                        if (child.name != "Audio Source") child.gameObject.SetActive(false);
                    break;
                case "Spawn Points":
                    foreach (Transform marker in item.transform)
                    {
                        bool human = marker.CompareTag("SpawnPoint");
                        if (!human && !marker.CompareTag("CpuSpawnPoint")) continue;
                        // The local spawner may pick either human marker. In Practice
                        // both put the human west, opposite the CPU or stationary dummy.
                        bool localCity = active.concentric && GameManager.I != null && GameManager.I.IsPracticeMode;
                        if (localCity && human && GameManager.I.TeamPractice)
                        {
                            var seat = ColiseumAdmission.SpawnForSeat(0);
                            marker.SetPositionAndRotation(seat.position,seat.rotation);
                            continue;
                        }
                        bool west = localCity ? human : marker.name == "Spawn Point 1";
                        marker.position = active.concentric ? ColiseumMap.Spawn(west) : DuelSpawn(west);
                        Vector3 facing = active.concentric
                            ? Vector3.ProjectOnPlane(ColiseumMap.Spawn(!west) - marker.position, Vector3.up)
                            : (west ? Vector3.right : Vector3.left);
                        marker.rotation = Quaternion.LookRotation(facing);
                    }
                    break;
            }
        }
        Physics.SyncTransforms();
    }

    public void Build(bool includeVisuals)
    {
        visuals = includeVisuals;
        fractureWorld=gameObject.AddComponent<CityFractureWorld>();
        if (visuals) BuildAtmosphere();
        var rng = new System.Random(Seed);
        for(int i=0;i<LanternCityLayout.Courts.Length;i++) BuildSector(i,rng);
        if(visuals) BuildDistantCity();
        fractureWorld.CompleteRegistration(visuals);
        AlienTransit.Install(transform,visuals,architecture);
    }

    private void BeginBatch(Transform parent)
    {
        batchRoot=parent;
        if (visuals) batch=new LanternCityMesh();
    }

    private void FinishBatch()
    {
        if(visuals)
        {
            meshes.Add(batch.Attach(batchRoot,architecture));
            if(sector>=0) fractureWorld.RegisterSectorRenderer(sector,batchRoot.GetComponent<MeshRenderer>());
        }
        batch=null;
    }

    private void BuildSector(int index, System.Random random)
    {
        sector=index;
        var court=LanternCityLayout.Courts[index];
        Transform tower=Group(transform,LanternCityLayout.SectorName(index),court.center);
        tower.localRotation=court.Rotation;
        bool mega=LanternCityLayout.IsMegastructure(index);
        float bottom=-random.Next(33,55);
        float delay=(float)random.NextDouble()*0.22f;
        var baseLevel=Group(tower,"Undercity",Vector3.zero);
        BeginBatch(baseLevel);
        if(mega)
        {
            Floor(baseLevel,-14);
            Atrium(baseLevel,-14,index);
            Climb(baseLevel,-14,-6,-12.5f);
            Block(baseLevel,"Suspended foundation",0,(bottom-15)/2,0,14,-15-bottom,10,CityFinish.Windows);
        }
        else Block(baseLevel,"Lower compression hull",0,(bottom-6)/2,0,12,-6-bottom,12,CityFinish.Windows);
        FinishBatch();
        RegisterSection(baseLevel,0.2f+delay);

        var lower=Group(tower,"Lower skyway",Vector3.zero);
        BeginBatch(lower);
        if(mega)
        {
            Floor(lower,-6);
            Atrium(lower,-6,index);
            Climb(lower,-6,0,12.5f);
        }
        else ExteriorRing(lower,-6);
        if(index==0) BuildDockRecovery(lower);
        FinishBatch();
        if(index>0 && index%3==0) BuildBridge(lower,index,court.previous,-6,false);
        // Capture the crossing and its release socket along with its gallery.
        RegisterSection(lower,1.15f+delay);

        BeginBatch(tower);
        if(mega)
        {
            Floor(tower,0); Atrium(tower,0,index);
            Floor(tower,6); Atrium(tower,6,index);
            Climb(tower,0,6,-12.5f);
            DoorCrown(tower,index);
        }
        else
        {
            ExteriorRing(tower,0);
            // Leave a single firing slit through half the shaft. The other half
            // provides full-height cover. Keep all 16 cells in registration order.
            for(int y=0;y<4;y++)
            for(int x=-1;x<=1;x+=2)
            for(int z=-1;z<=1;z+=2)
            {
                bool aperture=(index%2==0 ? z : x)<0;
                float bottomY=-6+y*4,topY=bottomY+4;
                if(aperture && y==1) topY=1.39f;
                if(aperture && y==2) bottomY=2.62f;
                Cell(tower,"Structural hull cell",new Vector3(x*2.5f,(bottomY+topY)*0.5f,z*2.5f),
                    new Vector3(5,topY-bottomY,5),CityFinish.Windows,false);
            }
            for(int ledge=1;ledge<=3;ledge++)
                Block(tower,"Magnetic fin",17,ledge*1.7f,2.5f*ledge,4.2f,0.5f,3,CityFinish.Panel);
            float height=random.Next(12,28);
            Block(tower,"Upper pressure hull",0,10+height/2,0,11,height,11,CityFinish.Windows);
            if(visuals) Spire(batch,Matrix4x4.Translate(Vector3.up*(10+height)),5.6f,14+index%17,index);
        }
        for(int i=0;i<LanternCityLayout.Courts.Length;i++)
        {
            var neighbor=LanternCityLayout.Courts[i];
            if(i==court.previous || i==court.inward || neighbor.previous==index || neighbor.inward==index)
                BuildLanding(tower,i);
        }
        // Staggered suspended slabs rise from the upper transit level in jumpable increments.
        for(int i=0;i<4;i++)
        {
            float x=17+(i%2)*2.7f, y=7.55f+1.7f*i, z=13-i*3.8f;
            Cell(tower,"Suspended basalt raft",new Vector3(x,y,z),new Vector3(4.7f,0.65f,4.6f),CityFinish.Panel,false);
        }
        Transform fixture=Group(tower,"Utility hardware",new Vector3(0,0,7));
        if(index!=0 && index!=1 && index!=4) BuildProp(fixture,index%16,index/16);
        FinishBatch();
        if(index==4) BuildBridge(tower,4,0,6,true);
    }

    private void BuildDockRecovery(Transform lower)
    {
        // Each route sits outside its station, away from the departing car.
        // The gaps keep both upper edges clear for upward capsule travel.
        for(int side=-1;side<=1;side+=2)
        {
            for(int step=0;step<2;step++)
            {
                float x=-side*7.65f;
                float top=step==0 ? -4f : -2f;
                float width=step==0 ? 5f : 3.6f;
                float z=side*(step==0 ? 28.5f : 23.6f);
                Block(lower,step==0 ? "Dock rescue ledge" : "Dock return step",x,top-0.2f,z,
                    width,0.4f,3,CityFinish.Deck);
                if(!visuals) continue;
                for(int end=-1;end<=1;end+=2)
                {
                    batch.Panel(new Vector3(x,top-0.1f,z+end*1.49f),
                        new Vector3(width-0.2f,0.22f,0.09f),CityFinish.Cyan);
                    Vector3 mount=new Vector3(x+end*(width/2-0.35f),top-0.36f,z);
                    batch.Beam(mount,new Vector3(mount.x,-6.2f,side*16.5f),0.25f,CityFinish.Titanium);
                    Vector3 route=step==0 ? Vector3.back*side : new Vector3(side,0,-side*0.5f).normalized;
                    Vector3 arrow=new Vector3(x,top+0.022f,z)+route*0.36f;
                    batch.Beam(arrow,arrow-route*0.65f+Vector3.Cross(route,Vector3.up)*(end*0.39f),0.08f,CityFinish.Cyan);
                }
            }
        }
    }

    // Solid combat pillars have a walkable perimeter and four open approaches.
    private void ExteriorRing(Transform tower,float y)
    {
        float level=y-0.3f;
        for(int sign=-1;sign<=1;sign+=2)
        {
            Block(tower,"Outer balcony",sign*11.5f,level,0,13,0.6f,34,CityFinish.Deck);
            Block(tower,"Service ledge",0,level,sign*11,10,0.6f,12,CityFinish.Deck);
        }
    }

    private void Atrium(Transform deck,float y,int index)
    {
        CityFinish neon=index==0 ? CityFinish.Magenta : index==4 ? CityFinish.Orange : CityFinish.Cyan;
        for(int side=-1;side<=1;side+=2)
        {
            // Full-height transparent glass walls with genuinely open doors. Panes
            // have their own collider/renderer and can be blown out independently.
            for(int column=0;column<2;column++)
                Cell(deck,"Breakable pressure glass",new Vector3(side*(5.15f+3.3f*column),y+2.45f,-16.4f),
                    new Vector3(3.3f,4.9f,0.22f),CityFinish.Panel,true);
            Cell(deck,"Breakable pressure glass",new Vector3(side*10,y+2.45f,-7.1f),
                new Vector3(0.22f,4.9f,3.5f),CityFinish.Panel,true);
            Cell(deck,"Breakable pressure glass",new Vector3(side*10,y+2.45f,-15.3f),
                new Vector3(0.22f,4.9f,2.4f),CityFinish.Panel,true);
            Block(deck,"Atrium spar",side*10.15f,y+2.55f,-5.1f,0.5f,5.1f,0.64f,CityFinish.Graphite);
            if(!visuals) continue;
            batch.Beam(new Vector3(side*10.15f,y+3.3f,-5.1f),new Vector3(side*8.4f,y+5.2f,-5.1f),0.35f,CityFinish.Titanium);
            batch.Panel(new Vector3(side*10.15f,y+2.4f,-4.74f),new Vector3(0.22f,3.95f,0.09f),neon);
            batch.Panel(new Vector3(side*6.7f,y+4.99f,-16.4f),new Vector3(6.9f,0.17f,0.51f),neon);
            for(int j=0;j<3;j++)
                batch.Panel(new Vector3(side*16.6f,y+0.012f,-12+j*11),new Vector3(0.2f,0.025f,7),neon);
        }
        if(!visuals)return;
        batch.Panel(new Vector3(0,y+5.15f,-16.4f),new Vector3(21,0.38f,0.75f),CityFinish.Graphite);
        batch.Panel(new Vector3(0,y+5.15f,-5.1f),new Vector3(21,0.38f,0.75f),CityFinish.Titanium);
        batch.Panel(new Vector3(0,y+4.95f,-5.1f),new Vector3(13,0.09f,0.33f),neon);
    }

    private void DoorCrown(Transform tower,int index)
    {
        if(!visuals)return;
        if(index==0)
        {
            // Hollow station shell slices: the whole equatorial belt is open,
            // exposing the playable sky atrium, docks and duelists from outside.
            var pose=Matrix4x4.Translate(Vector3.up*8);
            for(int band=0;band<12;band++)
            {
                float a=-Mathf.PI/2+Mathf.PI*band/12, b=a+Mathf.PI/12;
                if(band>=3 && band<=6) continue;
                batch.Shell(pose,27*Mathf.Sin(a),27*Mathf.Sin(b),26*Mathf.Cos(a),26*Mathf.Cos(b),
                    band==7 || band==9 ? CityFinish.Magenta : band%3==0 ? CityFinish.Windows : CityFinish.Obsidian,32);
            }
            batch.Belt(pose,11,24.3f,0.45f,CityFinish.Magenta,40);
            batch.Belt(pose,10,25,0.4f,CityFinish.Graphite,40);
            Spire(batch,Matrix4x4.Translate(Vector3.up*35),3,15,0);
        }
        else if(index==1)
        {
            // Split spires and four radial iris faces keep the core legible
            // from the interchange as well as the two transit approaches.
            for(int side=-1;side<=1;side+=2)
            {
                Matrix4x4 pose=Matrix4x4.Translate(new Vector3(side*9.5f,10,0));
                batch.Shell(pose,0,37,5.8f,5,CityFinish.Windows,6);
                batch.Shell(pose,37,63,5,2.8f,CityFinish.Obsidian,6);
                batch.Shell(pose,63,82+side*5,2.8f,0.06f,CityFinish.Titanium,6);
                batch.Panel(new Vector3(side*9.5f,41,-4.35f),new Vector3(0.4f,34,0.4f),CityFinish.Cyan);
            }
            for(int face=0;face<4;face++)
            {
                Quaternion azimuth=Quaternion.Euler(0,face*90,0);
                Vector3 direction=azimuth*Vector3.forward;
                float offset=face%2==0 ? 4.6f : 14.8f;
                Matrix4x4 lens=Matrix4x4.TRS(Vector3.up*47+direction*offset,azimuth*Quaternion.Euler(90,0,0),Vector3.one);
                batch.Shell(lens,-1.5f,0,11.5f,11,CityFinish.Graphite,48);
                batch.Shell(lens,0,0.6f,11,9,CityFinish.Titanium,48);
                batch.Shell(lens,0.6f,1.5f,9,8.1f,CityFinish.Cyan,48);
                batch.Shell(lens,1.5f,0.5f,8.1f,5.8f,CityFinish.Graphite,48);
                batch.Shell(lens,0.5f,2,5.8f,0.01f,CityFinish.Cyan,48);
            }
            // Annular horizontal markers keep Cyan Tower recognizable edge-on.
            batch.Belt(Matrix4x4.identity,52,14.8f,0.44f,CityFinish.Cyan,32);
        }
        else
        {
            CityFinish color=index==4 ? CityFinish.Orange : CityFinish.Cyan;
            for(int sign=-1;sign<=1;sign+=2)
            {
                Matrix4x4 pose=Matrix4x4.Translate(new Vector3(sign*10,11,-3));
                Spire(batch,pose,4+index%4,30+index%17,index+sign);
                batch.Belt(pose,7,4.5f,0.3f,color);
            }
        }
    }

    private static void Spire(LanternCityMesh mesh,Matrix4x4 pose,float width,float height,int variant)
    {
        int sides=6+2*Mathf.Abs(variant%3);
        mesh.Shell(pose,0,height*0.12f,width*0.65f,width,CityFinish.Graphite,sides);
        mesh.Shell(pose,height*0.12f,height*0.62f,width,width*0.78f,CityFinish.Windows,sides);
        mesh.Shell(pose,height*0.62f,height*0.68f,width*0.78f,width*0.53f,CityFinish.Titanium,sides);
        mesh.Shell(pose,height*0.68f,height*0.87f,width*0.53f,width*0.4f,CityFinish.Windows,sides);
        mesh.Shell(pose,height*0.87f,height,width*0.4f,0.06f,CityFinish.Obsidian,sides);
        mesh.Belt(pose,height*0.57f,width*0.86f,width*0.038f,variant%4==0?CityFinish.Orange:CityFinish.Cyan,sides);
        mesh.Panel(pose*Matrix4x4.Translate(new Vector3(width*0.28f,height,0)),new Vector3(0.14f,height*0.17f,0.14f),CityFinish.Titanium);
    }

    private void Floor(Transform parent,float y)
    {
        // The two open stairwells run beside the central light well. End
        // landings connect each flight to both the room and the outer balcony.
        float deck=y-0.35f;
        for (int side=-1; side<=1; side+=2)
        {
            Block(parent,side<0 ? "West gallery" : "East gallery",side*7.5f,deck,0,5,0.7f,34,CityFinish.Deck);
            Block(parent,"Outer balcony",side*16.5f,deck,0,3,0.7f,34,CityFinish.Deck);
            for (int end=-1; end<=1; end+=2)
                Block(parent,"Stair landing",side*12.5f,deck,end*13,5,0.7f,8,CityFinish.Deck);
        }
        for(int side=-1;side<=1;side+=2)
        for(int column=-1;column<=1;column+=2)
        for(int row=0;row<3;row++)
            Cell(parent,"Fracture deck",new Vector3(column*2.5f,deck,side*(7+row*4)),new Vector3(5,0.7f,4),CityFinish.Deck,false);
        // Alternate the edge that carries the shortcut. Stepping off the open
        // side gives line of sight and a landing on the next floor's catwalk.
        float crosswalkZ=LanternCityLayout.CrosswalkZ(y);
        for(int half=-1;half<=1;half+=2)
            Cell(parent,"Atrium crosswalk",new Vector3(half*2.5f,deck,crosswalkZ),
                new Vector3(5,0.7f,2.8f),CityFinish.Crosswalk,false);
        Block(parent,"Elevated concourse",0,deck,-18.25f,36,0.7f,2.5f,CityFinish.Deck);
    }

    private void Climb(Transform parent,float low,float high,float x)
    {
        const float run=18f, width=4.8f, thickness=0.3f;
        float rise=high-low;
        float pitch=-Mathf.Atan2(rise,run)*Mathf.Rad2Deg;
        Vector3 normal=Quaternion.Euler(pitch,0,0)*Vector3.up;
        Vector3 center=new Vector3(x,(low+high)*0.5f,0)-normal*(thickness*0.5f);
        Block(parent,"Atrium ramp",center.x,center.y,center.z,width,thickness,
            Mathf.Sqrt(run*run+rise*rise),CityFinish.Obsidian,pitch);
        if (!visuals) return;
        int count=Mathf.CeilToInt(rise/0.28f);
        float tread=run/count;
        for (int i=0; i<count; i++)
        {
            float top=low+rise*(i+0.5f)/count;
            batch.Panel(new Vector3(x,top-0.08f,-run*0.5f+(i+0.5f)*tread),
                new Vector3(width,0.16f,tread),CityFinish.Deck);
        }
        Vector3 railBase=new Vector3(x+Mathf.Sign(x)*(width*0.5f-0.10f),low,-run*0.5f);
        Vector3 railEnd=railBase+new Vector3(0,rise,run);
        for (int i=0; i<=4; i++)
        {
            Vector3 foot=Vector3.Lerp(railBase,railEnd,i/4f);
            batch.Beam(foot,foot+Vector3.up*1.1f,0.12f,CityFinish.Titanium);
        }
        batch.Beam(railBase+Vector3.up*1.1f,railEnd+Vector3.up*1.1f,0.18f,CityFinish.Obsidian);
    }

    private static float BalconyEdge(Vector3 direction) =>
        1f/Mathf.Max(Mathf.Abs(direction.x)/18f,Mathf.Abs(direction.z)/17f);

    private void BuildLanding(Transform hall,int other)
    {
        Vector3 worldTarget=transform.TransformPoint(LanternCityLayout.Courts[other].center);
        Vector3 local=hall.InverseTransformPoint(worldTarget);
        float end=(local.magnitude-LanternCityLayout.Gap)*0.5f;
        Vector3 offset=LanternCityLayout.CrossingOffset(sector,other);
        Transform lane=Group(hall,"Airlock approach",hall.InverseTransformVector(transform.TransformVector(offset)));
        lane.localRotation=Quaternion.LookRotation(local.normalized,Vector3.up);
        float start=BalconyEdge(local.normalized)-1f;
        Block(lane,"Jump landing",0,-0.35f,(start+end)*0.5f,4.6f,0.64f,end-start,CityFinish.Deck);
        if (!visuals) return;
        Matrix4x4 m=hall.worldToLocalMatrix*lane.localToWorldMatrix;
        for(int side=-1;side<=1;side+=2)
        {
            Vector3 p=m.MultiplyPoint3x4(new Vector3(side*2.48f,0,end-1.6f));
            batch.Beam(p,p+Vector3.up*1.75f,0.24f,CityFinish.Titanium);
            batch.Panel(p+Vector3.up*1.68f,new Vector3(0.32f,0.44f,0.32f),CityFinish.Cyan);
        }
        batch.Panel(m*Matrix4x4.Translate(new Vector3(0,-0.009f,end-0.28f)),new Vector3(4.45f,0.035f,0.14f),CityFinish.Cyan);
    }

    private void BuildBridge(Transform middle,int id,int other,float height,bool landmark)
    {
        Vector3 local=middle.InverseTransformPoint(transform.TransformPoint(LanternCityLayout.Courts[other].center));
        Vector3 forward=local.normalized;
        // Abutments reach the lower galleries at both ends.
        float start=BalconyEdge(forward)-1f;
        var destination=LanternCityLayout.Courts[other];
        Vector3 otherApproach=Quaternion.Inverse(destination.Rotation)*
            (LanternCityLayout.Courts[id].center-destination.center).normalized;
        float length=local.magnitude-start-(BalconyEdge(otherApproach)-1f);
        Transform joint=Group(middle,"Bridge hinge",forward*start+Vector3.up*height);
        joint.localRotation=Quaternion.LookRotation(forward);
        Transform span=Group(joint,landmark ? "Long Orange Skybridge" : "Breakaway crossing",Vector3.zero);
        bridges.Add(100000+id,span);
        BeginBatch(span);
        float width=landmark ? 8f : id%2==0 ? 4 : 6;
        Block(span,"Maglev span",0,-0.3f,length/2,width,0.6f,length,CityFinish.Deck);
        GameObject lockObject=Block(span,"Flux coupling",width/2,1.35f,1,1.1f,2.1f,1,CityFinish.Reactor);
        couplings.Add(lockObject.GetComponent<Collider>(),100000+id);
        if(landmark) couplings.Add(span.Find("Maglev span").GetComponent<Collider>(),100000+id);
        if(visuals)
        {
            for(int side=-1;side<=1;side+=2)
            {
                float edge=side*width*0.5f;
                batch.Panel(new Vector3(edge,-0.12f,length*0.5f),new Vector3(0.36f,0.52f,length),CityFinish.Orange);
                batch.Panel(new Vector3(edge,-0.59f,length*0.5f),new Vector3(0.7f,0.32f,length),CityFinish.Graphite);
                for(float z=1;z<length;z+=5.6f)
                {
                    batch.Beam(new Vector3(edge,-2.65f,z),new Vector3(edge,-0.55f,Mathf.Min(z+3,length)),0.3f,CityFinish.Titanium);
                    batch.Panel(new Vector3(edge,-2.55f,z),new Vector3(0.4f,0.34f,1.45f),CityFinish.Orange);
                }
            }
        }
        FinishBatch();
    }

    // Each fixture has collision and an approach from the common facade walk.
    private void BuildProp(Transform t, int kind, int variation)
    {
        float w = 5 + 2 * (variation % 3);
        float z = 12;
        switch (kind)
        {
            case 0: // Staggered fire escape
                for (int i = 0; i < 4; i++)
                    Block(t, "Pressure stair", i % 2 == 0 ? -3 : 3, 1.3f + i * 1.8f, z, w, 0.5f, 4, CityFinish.Titanium);
                break;
            case 1: // Suspended window washer
                Block(t, "Exterior service sled", 0, 2.2f, 16, w+3, 0.6f, 3, CityFinish.Deck);
                for (int side = -1; side <= 1; side += 2)
                    Block(t, "Suspension filament", side*w/2, 5, 16, 0.3f, 5, 0.3f, CityFinish.Cable);
                break;
            case 2:
                Block(t, "Holographic perch", 0, 2, z, w+5, 0.6f, 3, CityFinish.Obsidian);
                Block(t, "Holographic relay", 0, 4.5f, z-1.4f, w+5, 5, 0.4f, CityFinish.Magenta);
                break;
            case 3:
                Block(t, "Lifting magnet", -4, 1.1f, z, 3, 2.2f, 3, CityFinish.Obsidian);
                Block(t, "Magnetic crane", -4, 2.3f, z+3, 2.2f, 0.6f, w+6, CityFinish.Deck);
                break;
            case 4:
                Block(t, "Turbine pedestal", 0, 1, z, w+1, 2, 2.5f, CityFinish.Obsidian);
                Block(t, "Ion updraft", w/2, 1.9f, z+2, 2.5f, 3.8f, 4, CityFinish.Windows)
                    .AddComponent<BoundarySkylinePad>().LocalLaunchVelocity = Vector3.up * 17f;
                break;
            case 5:
                for (int i=0; i<3; i++)
                    Block(t, "Radiator fins", (i-1)*3, 1+i*0.7f, z, 1.3f, 2+i*1.4f, w, CityFinish.Panel);
                break;
            case 6:
                Block(t, "Kinetic sail", 0, 2, z+1, w+5, 0.5f, 6, CityFinish.Magenta, 9f)
                    .AddComponent<BoundarySkylinePad>().LocalLaunchVelocity = new Vector3(0, 14, 6);
                break;
            case 7:
                for (int i=0; i<3; i++)
                    Block(t, "Cryogenic pod", (i-1)*3.2f, 0.75f+i*0.65f, z, 3, 1.5f+i*1.3f, w-1, CityFinish.Titanium);
                break;
            case 8:
                Block(t, "Telemetry beam", 0, 2, z, w+5, 0.6f, 2, CityFinish.Titanium);
                Block(t, "Telemetry antenna", 0, 4, z, 1, 8, 1, CityFinish.Obsidian);
                break;
            case 9:
                Block(t, "Photovoltaic array", 0, 1.4f, z+1, w+2, 0.45f, 7, CityFinish.Panel, 18f);
                break;
            case 10:
                Block(t, "Pressure lintel", 0, 3.8f, z, w, 0.7f, 5, CityFinish.Obsidian);
                for (int side=-1;side<=1;side+=2)
                    Block(t, "Pressure strut", side*w/2, 1.9f, z, 0.6f, 3.8f, 5, CityFinish.Titanium);
                break;
            case 11:
                Block(t, "Conduit", 0, 1, z, w+8, 1.3f, 1.4f, CityFinish.Titanium);
                Block(t, "Power relay", 0, 2, z, 2.6f, 2.5f, 2.6f, CityFinish.Cyan);
                break;
            case 12:
                for (int i=0;i<2;i++)
                    Block(t, "Freight landing", (i-0.5f)*6, 1.4f+i*2, z+i*2, w, 0.8f, 4, CityFinish.Deck);
                break;
            case 13:
                Block(t, "Blast shutter", -w/2, 1.8f, z, w-2, 3.6f, 1, CityFinish.Obsidian);
                Block(t, "Blast shutter", w/2, 1.2f, z+1, w-2, 2.4f, 1, CityFinish.Titanium);
                break;
            case 14:
                Block(t, "Cable raceway", -3, 1.3f, z+2, 2, 0.7f, w+3, CityFinish.Deck);
                Block(t, "Cable raceway elbow", 0, 1.3f, z+2+w/2, 8, 0.7f, 2, CityFinish.Deck);
                break;
            case 15:
                Block(t, "Launch incline", 0, 1, z+2, w, 0.6f, 7, CityFinish.Obsidian, -16f);
                Block(t, "Thruster deck", 0, 1.9f, z+6, w, 0.6f, 2, CityFinish.Reactor)
                    .AddComponent<BoundarySkylinePad>().LocalLaunchVelocity = new Vector3(0, 7, 13);
                break;
        }
    }

    private static Transform Group(Transform parent, string label, Vector3 position)
    {
        var group = new GameObject(label).transform;
        group.SetParent(parent, false);
        group.localPosition = position;
        return group;
    }

    private GameObject Block(Transform parent, string label, float x, float y, float z,
        float width, float height, float depth, CityFinish finish, float pitch = 0)
    {
        GameObject block=new GameObject(label);
        block.AddComponent<BoxCollider>();
        if(visuals)
        {
            Matrix4x4 pose=batchRoot.worldToLocalMatrix * parent.localToWorldMatrix *
                Matrix4x4.TRS(new Vector3(x,y,z),Quaternion.Euler(pitch,0,0),Vector3.one);
            batch.Panel(pose,new Vector3(width,height,depth),finish);
        }
        block.layer = 3; // Ground in the player prefab's groundMask.
        block.tag = "Wall";
        block.transform.SetParent(parent, false);
        block.transform.localPosition = new Vector3(x,y,z);
        block.transform.localScale = new Vector3(width,height,depth);
        block.transform.localRotation = Quaternion.Euler(pitch,0,0);
        return block;
    }

    private void RegisterSection(Transform section, float release)
    {
        sections.Add(new Section { root = section, origin = section.localPosition,
            release = release, skin = section.GetComponent<MeshRenderer>(), colliders = section.GetComponentsInChildren<Collider>() });
    }

    public static float ErosionClock(BoundaryPhase phase, float elapsed, float remaining)
    {
        if (phase == BoundaryPhase.Waiting) return 0;
        if (phase == BoundaryPhase.InnerRing) return 2;
        float fraction = elapsed / Mathf.Max(1, elapsed + remaining);
        return (phase == BoundaryPhase.MiddleRing ? 1f : 0f) + Mathf.Clamp01(fraction);
    }

    private void FixedUpdate()
    {
        // The new map owns its atmosphere and movement clocks. This update belongs
        // to the previous city's section erosion, boundary mesh and lighting.
        if (concentric) return;
        if(visuals && lighting!=null && lightingRevision!=lighting.revision) ApplyLighting();
        BoundaryMatchController match = BoundaryMatchController.Instance;
        if (match == null) return;
        float remaining = match.Transition == BoundaryTransition.None ? match.PhaseTimeRemaining : 0;
        ApplyErosion(ErosionClock(match.Phase,match.PhaseElapsed,remaining));
        if (ring != null) ring.localScale = Vector3.one * match.RingRadius;
    }

    private void ApplyErosion(float clock)
    {
        foreach (Section section in sections)
        {
            float t = Mathf.Clamp01((clock - section.release) * 30);
            if(section.skin!=null && t<1)
            {
                float crack=Mathf.Clamp01((clock-section.release+0.045f)/0.045f);
                if(crack!=section.lastCrack)
                {
                    section.lastCrack=crack;
                    section.skin.GetPropertyBlock(fracture);
                    fracture.SetFloat("_Fracture",crack);
                    section.skin.SetPropertyBlock(fracture);
                }
            }
            if (t == section.lastProgress) continue;
            bool falling = t > 0;
            if ((section.lastProgress > 0) != falling)
            {
                foreach (Collider c in section.colliders) c.enabled = !falling;
            }
            section.lastProgress = t;
            bool visible = t < 1;
            if (section.root.gameObject.activeSelf != visible) section.root.gameObject.SetActive(visible);
            if (!visible) continue;
            if (falling || section.root.localPosition != section.origin)
            {
                section.root.localPosition = section.origin + Vector3.down * (55f*t*t);
                section.root.localRotation = Quaternion.Euler(t*t*36f, t*8f, t*t*18f);
            }
        }
    }

    private void BuildDistantCity()
    {
        sector=-1;
        var random=new System.Random(Seed+7);
        Transform city=Group(transform,"Distant orbital spires",Vector3.zero);
        for(int wedge=0;wedge<12;wedge++)
        {
            BeginBatch(Group(city,"Horizon district "+wedge,Vector3.zero));
            for(int i=0;i<14;i++)
            {
                float angle=(wedge+(float)random.NextDouble())*Mathf.PI/6;
                float radius=random.Next(285,420), height=random.Next(85,200);
                Vector3 anchor=new Vector3(Mathf.Cos(angle)*radius,-60-random.Next(12),Mathf.Sin(angle)*radius);
                Matrix4x4 pose=Matrix4x4.TRS(anchor,Quaternion.Euler(0,random.Next(90),0),Vector3.one);
                float width=random.Next(4,15);
                Spire(batch,pose,width,height,i);
                if(i%5==0)
                    batch.Panel(pose*Matrix4x4.Translate(new Vector3(width*1.4f,height*0.42f,0)),
                        new Vector3(width*4.0f,1.5f,3.3f),CityFinish.Windows);
            }
            // Two skyline silhouettes from the reference: tethered observatories
            // and long freighters drifting visually between the taller spires.
            float bearing=(wedge+0.23f)*Mathf.PI/6;
            Vector3 center=new Vector3(Mathf.Cos(bearing)*260,56+wedge%4*17,Mathf.Sin(bearing)*260);
            Matrix4x4 satellite=Matrix4x4.TRS(center,Quaternion.Euler(0,-bearing*Mathf.Rad2Deg,0),Vector3.one);
            if(wedge%3==0)
            {
                Matrix4x4 hull=satellite*Matrix4x4.Scale(new Vector3(4.1f,0.74f,1));
                batch.Shell(hull,-3,0,5,10,CityFinish.Obsidian,8);
                batch.Shell(hull,0,3.4f,10,6.4f,CityFinish.Windows,8);
                batch.Shell(hull,3.4f,4.6f,6.4f,0.2f,CityFinish.Titanium,8);
                batch.Belt(hull,0.5f,9.6f,0.15f,CityFinish.Cyan,8);
                for(int side=-1;side<=1;side+=2)
                    batch.Panel(satellite*Matrix4x4.Translate(new Vector3(8,-2,side*10)),
                        new Vector3(29,0.5f,7),CityFinish.Obsidian);
            }
            else
            {
                for(int band=0;band<8;band++)
                {
                    float a=-Mathf.PI/2+band*Mathf.PI/8,b=a+Mathf.PI/8;
                    batch.Shell(satellite,8*Mathf.Sin(a),8*Mathf.Sin(b),7.4f*Mathf.Cos(a),7.4f*Mathf.Cos(b),
                        band==3 ? CityFinish.Magenta : band==4 ? CityFinish.Windows : CityFinish.Obsidian,16);
                }
                batch.Panel(satellite*Matrix4x4.Translate(Vector3.down*11),new Vector3(0.45f,8,0.45f),CityFinish.Titanium);
            }
            FinishBatch();
        }
    }

    private void Cell(Transform parent,string label,Vector3 position,Vector3 size,CityFinish finish,bool glass)
    {
        GameObject cell=new GameObject(label);
        cell.layer=3;
        cell.tag="Wall";
        cell.transform.SetParent(parent,false);
        cell.transform.localPosition=position;
        cell.transform.localScale=size;
        var collider=cell.AddComponent<BoxCollider>();
        if (glass) pressureGlass.Add(collider);
        MeshRenderer skin=null;
        if(visuals)
        {
            if(!cellMeshes.TryGetValue(finish,out Mesh mesh))
            {
                var geometry=new LanternCityMesh();
                // Instanced cells are scaled to five metres. Applying a normal
                // world-mesh bevel here would cut visible 0.75m corners into an
                // intact floor while its box collider still spans the seam.
                geometry.Panel(Vector3.zero,Vector3.one,finish,0.012f);
                if(finish==CityFinish.Crosswalk)
                {
                    // Use the panel's own shared mesh, so its edge lights vanish
                    // with the deck on the same replicated break.
                    for(int edge=-1;edge<=1;edge+=2)
                        geometry.Panel(new Vector3(0,0.51f,edge*0.40f),
                            new Vector3(0.85f,0.015f,0.055f),CityFinish.Cyan);
                }
                mesh=geometry.MakeMesh("Instanced "+finish+" cell");
                meshes.Add(mesh);
                cellMeshes.Add(finish,mesh);
            }
            cell.AddComponent<MeshFilter>().sharedMesh=mesh;
            skin=cell.AddComponent<MeshRenderer>();
            skin.sharedMaterial=glass ? glassMaterial : cellMaterial;
            skin.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            skin.receiveShadows=false;
        }
        fractureWorld.RegisterPanel(sector,collider,skin);
    }

    private void BuildAtmosphere()
    {
        fracture=new MaterialPropertyBlock();
        var shader=Resources.Load<Shader>("Boundary/Skyline");
        lighting=Resources.Load<LanternCityLighting>("Boundary/LanternCityLighting");
        architecture=MakeMaterial(shader,0);
        cellMaterial=MakeMaterial(shader,0);
        cellMaterial.SetFloat("_Cell",1);
        glassMaterial=new Material(Resources.Load<Shader>("Boundary/MetropolisGlass")) {enableInstancing=true};
        sparkMaterial=MakeMaterial(shader,4);
        // One reusable burst mesh. Each hit expands its own instance at the severed lock.
        var shards=new LanternCityMesh();
        var random=new System.Random(Seed);
        for(int i=0;i<28;i++)
        {
            Vector3 v=new Vector3((float)random.NextDouble()-0.5f,(float)random.NextDouble()-0.25f,(float)random.NextDouble()-0.5f).normalized;
            shards.Beam(v*0.55f,v*(0.72f+(float)random.NextDouble()),0.035f,CityFinish.Reactor);
        }
        splinters=shards.MakeMesh("Flux particles");
        meshes.Add(splinters);
        MakeDisc("Accretion disk",HorizonY,Radius*2.7f,MakeMaterial(shader,1));
        ring=MakeDisc("Boundary circumference",0.08f,Radius*2f,MakeMaterial(shader,2));

        // The horizon dome belongs to this scene and does not replace a project's skybox asset.
        var dome=Group(transform,"Exoplanet twilight",Vector3.zero);
        var horizonMesh=new LanternCityMesh();
        horizonMesh.Panel(Vector3.zero,Vector3.one*950,CityFinish.Obsidian);
        meshes.Add(horizonMesh.Attach(dome,MakeMaterial(shader,3)));

        previousAmbient=RenderSettings.ambientLight;
        previousAmbientMode=RenderSettings.ambientMode;
        RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;
        volumeProfile=ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
        bloom=volumeProfile.Add<UnityEngine.Rendering.Universal.Bloom>();
        bloom.threshold.Override(0.9f);
        bloom.scatter.Override(0.59f);
        var volume=gameObject.AddComponent<UnityEngine.Rendering.Volume>();
        volume.isGlobal=true; volume.priority=2; volume.sharedProfile=volumeProfile;
        ApplyLighting();
    }

    private void ApplyLighting()
    {
        if(!visuals || lighting==null || bloom==null) return;
        foreach(Material m in materials)
        {
            m.SetFloat("_Lantern",lighting.lanternEmission); m.SetFloat("_Paper",lighting.paperWarmth);
            m.SetFloat("_Fill",lighting.timberFill); m.SetFloat("_Rim",lighting.rimLight);
            m.SetFloat("_Haze",lighting.distanceHaze); m.SetFloat("_Glow",lighting.horizonGlow);
            m.SetColor("_Horizon",lighting.horizonColor);
        }
        glassMaterial.SetFloat("_Opacity",lighting.glassOpacity);
        bloom.intensity.Override(lighting.bloomIntensity);
        RenderSettings.ambientLight=lighting.ambientFill;
        lightingRevision=lighting.revision;
    }

    private Material MakeMaterial(Shader shader, float mode)
    {
        var mat=new Material(shader) {enableInstancing=true};
        mat.SetFloat("_Mode",mode);
        materials.Add(mat);
        return mat;
    }

    private Transform MakeDisc(string label,float y,float diameter,Material mat)
    {
        var disc=Group(transform,label,Vector3.up*y);
        var mesh=new Mesh {name=label};
        mesh.vertices=new[]{new Vector3(-1,0,-1),new Vector3(-1,0,1),new Vector3(1,0,1),new Vector3(1,0,-1)};
        mesh.uv=new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right};
        mesh.triangles=new[]{0,1,2,0,2,3}; mesh.RecalculateNormals(); mesh.RecalculateBounds();
        meshes.Add(mesh);
        disc.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
        disc.gameObject.AddComponent<MeshRenderer>().sharedMaterial=mat;
        disc.localScale=Vector3.one*(diameter/2);
        return disc;
    }

    private static void Release(Object item)
    {
        if(item==null) return;
        if(Application.isPlaying) Destroy(item); else DestroyImmediate(item);
    }

    private void OnDestroy()
    {
        if(active==this) active=null;
        if(volumeProfile!=null)
        {
            RenderSettings.ambientMode=previousAmbientMode;
            RenderSettings.ambientLight=previousAmbient;
            Release(bloom);
            Release(volumeProfile);
        }
        Release(glassMaterial);
        foreach(Mesh mesh in meshes) Release(mesh);
        foreach(Material material in materials) Release(material);
    }
}
