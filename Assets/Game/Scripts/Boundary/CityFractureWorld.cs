using System;
using System.Collections.Generic;
using PurrNet;
using UnityEngine;
using UnityEngine.SceneManagement;

// Collision remains peer-identical. Only the match server selects cells, breaks a
// facade, assigns a pool slot, checks barrage contact, or authorizes a blackout.
public sealed class CityFractureWorld : MonoBehaviour
{
    internal VoidFlagshipController Flagship { get; set; }

    private sealed class Panel
    {
        internal List<Renderer> markings;
        internal Tower tower;
        internal double lastEjection=double.NegativeInfinity;
        internal int id;
        internal bool anchored, supported;
        internal List<Panel> neighbours;
        internal int disabledRailMask;
        internal BoxCollider[] deckSegments;
        internal MeshCollider cladding;
        internal void SetSolid(bool enabled, ColiseumSurfaceBatches batches)
        {
            box.enabled = enabled;
            if (cladding) cladding.enabled = enabled;
            if (markings != null) foreach (var ink in markings)
            {
                ink.enabled = enabled;
                if (batches) batches.RefreshSource(ink);
            }
            if (deckSegments != null)
                foreach (var collider in deckSegments) collider.enabled = enabled;
        }
        internal ModularCityTile tile;
        internal Collider box;
        internal Bounds localBounds;
        internal int palette;
        internal bool glassFloor;
        internal bool IsGlass;
        internal Vector3[] vertices;
        internal int[] triangles;
        internal List<Vector4> faceUV;

        internal List<Vector4> FaceCoordinates()
        {
            if (faceUV==null)
            {
                faceUV=new List<Vector4>(vertices.Length);
                ((MeshCollider)box).sharedMesh.GetUVs(0,faceUV);
            }
            return faceUV;
        }

        internal Vector3 Contact(Vector3 probe)
        {
            if (triangles==null) return box is MeshCollider ? box.bounds.ClosestPoint(probe) : box.ClosestPoint(probe);
            var t=box.transform;
            Vector3 local=t.InverseTransformPoint(probe);
            Vector3 nearest=local;
            float best=float.PositiveInfinity;
            for (int i=0;i<triangles.Length;i+=3)
            {
                Vector3 a=vertices[triangles[i]], b=vertices[triangles[i+1]], c=vertices[triangles[i+2]];
                Vector3 ab=b-a, bc=c-b, ca=a-c, normal=Vector3.Cross(ab,c-a);
                Vector3 point=local-Vector3.Project(local-a,normal);
                if (normal.sqrMagnitude<1e-10f || Vector3.Dot(Vector3.Cross(ab,point-a),normal)<0 ||
                    Vector3.Dot(Vector3.Cross(bc,point-b),normal)<0 || Vector3.Dot(Vector3.Cross(ca,point-c),normal)<0)
                {
                    Vector3 first=Edge(a,ab,local), second=Edge(b,bc,local), third=Edge(c,ca,local);
                    point=(first-local).sqrMagnitude<(second-local).sqrMagnitude ? first : second;
                    if ((third-local).sqrMagnitude<(point-local).sqrMagnitude) point=third;
                }
                float distance=(point-local).sqrMagnitude;
                if (distance<best) { nearest=point; best=distance; }
            }
            return t.TransformPoint(nearest);
        }

        private static Vector3 Edge(Vector3 from,Vector3 delta,Vector3 point) =>
            from+delta*Mathf.Clamp01(Vector3.Dot(point-from,delta)/Mathf.Max(delta.sqrMagnitude,1e-10f));
        internal Renderer skin, overlay;
        internal int sector;
        internal CityPanelState state;
        internal bool visibleAtRest;
    }

    private sealed class Sector
    {
        internal readonly List<int> panels=new();
        internal readonly List<Renderer> lights=new();
        internal Bounds bounds;
        internal double blackoutEnd;
        internal bool dark;
    }

    private sealed class Chunk
    {
        internal GameObject root;
        internal Rigidbody body;
        internal Collider collider;
        internal bool walkable;
        internal Renderer skin;
        internal MeshFilter mesh,trim;
        internal Renderer trimSkin;
        internal bool glass;
        internal Collider support;
        internal TrailRenderer trail;
        internal CityChunkState state;
        internal bool enabled, modular;
        internal double spawnedAt;
        internal Vector3 previous;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        internal Rigidbody wellProp;
        internal Vector3 propVelocity, propSpin;
        internal bool propCollisions;
#endif
    }

    private struct Candidate : IComparable<Candidate>
    {
        internal int panel;
        internal float proximity, along;
        internal Vector3 contact;
        public int CompareTo(Candidate other)
        {
            int weight=other.proximity.CompareTo(proximity);
            if (weight!=0) return weight;
            int distance=along.CompareTo(other.along);
            return distance!=0 ? distance : panel.CompareTo(other.panel);
        }
    }

    private static readonly Dictionary<int,CityFractureWorld> Worlds=new();
    private readonly List<Panel> panels=new();
    private readonly Dictionary<Collider, int> panelByCollider = new();
    private readonly List<Sector> sectors=new();
    private readonly List<Candidate> hits=new(160);
    private readonly Bounds[] cuts=new Bounds[7];
    // When a large breach exhausts the physical pool, keep offcuts visible
    // without taking a platform from a rider or allocating network slots.
    private readonly List<Panel> pendingOffcuts=new(32);
    private readonly Chunk[] offcuts=new Chunk[8];
    private int nextOffcut;
    private readonly List<Tower> damagedTowers=new();
    private readonly List<Panel> unsupported=new();
    private readonly List<int> glowing=new();
    // Broad pulses and secondary debris impacts leave space for one authored direct hit.
    private const int DirectImpactReserve = 12;
    private Chunk[] chunks=new Chunk[CityFractureRules.ChunkCap];
    internal const int WellVolleyCount = 4;
    internal const float GravityWellFlightSeconds = 1.2f;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    private const float WellPullRadius = CityFractureRules.WellRadius, WellShardSpeed = 105f;
    // A player can move or turn around between placement and release.
    internal static float WellFlightSpeed(float distance) =>
        Mathf.Max(WellShardSpeed, distance / GravityWellFlightSeconds);
    private readonly Collider[] wellProps = new Collider[96];
    private readonly RaycastHit[] wellContacts = new RaycastHit[32];
    private readonly WellVolley[] wellVolleys = new WellVolley[4];

    private struct WellVolley
    {
        internal BoundaryPlayerState caster;
        internal float damage;
        internal int hitMask;
        internal bool struckCover;
        internal Vector3 coverPoint, coverNormal;
        internal double started;
    }

    // Attract's existing shield and barrage states always carry a nonzero aim.
    private static bool IsWellChunk(CityChunkState state) =>
        state.impact == CityImpactKind.Attract && state.aim == Vector3.zero &&
        (state.motion == CityChunkMotion.Shield || state.motion == CityChunkMotion.Barrage);
#else
    private static bool IsWellChunk(CityChunkState state) => false;
#endif
    private readonly HashSet<PlayerMovement> recoverAfterBreak=new();
    private readonly Collider[] nearBreak=new Collider[16];
    private readonly Dictionary<BoundaryPlayerState,double> lastBarrageDamage=new(2);
    private MaterialPropertyBlock props;
    private CityFractureEffects effects;
    private CityFractureTuning tuning;
    private BoundaryMatchController match;
    private bool ready, fallingRubble;
    private int cursor,serial,sceneHandle;

    public static CityFractureWorld InScene(Scene scene)
    {
        Worlds.TryGetValue(scene.handle,out var result);
        return result;
    }

    private Sector GetSector(int index)
    {
        while (sectors.Count<=index) sectors.Add(new Sector());
        return sectors[index];
    }

    public void RegisterPanel(int sector,BoxCollider panel,Renderer skin,Renderer overlay=null)
    {
        RegisterSurface(sector,panel,skin,new Bounds(panel.center,panel.size),overlay:overlay);
    }

    internal void RegisterSurface(int sector, Collider panel, Renderer skin, Bounds localBounds,int palette=0,Renderer overlay=null)
    {
        var cluster=GetSector(sector);
        // Abs transformed half-axes, so no expensive Physics.SyncTransforms is
        // necessary while generating thousands of cells.
        Transform t=panel.transform;
        Vector3 half=localBounds.extents;
        var bounds=new Bounds(t.TransformPoint(localBounds.center),Vector3.zero);
        for(int i=0;i<8;i++)
            bounds.Encapsulate(t.TransformPoint(localBounds.center+new Vector3((i&1)==0 ? half.x : -half.x,
                (i&2)==0 ? half.y : -half.y,(i&4)==0 ? half.z : -half.z)));
        if (cluster.panels.Count==0) cluster.bounds=bounds; else cluster.bounds.Encapsulate(bounds);
        cluster.panels.Add(panels.Count);
        var surface=new Panel {id=panels.Count,tile=panel.GetComponent<ModularCityTile>(),sector=sector,box=panel,palette=palette,localBounds=localBounds,skin=skin,overlay=overlay,visibleAtRest=skin!=null && skin.enabled};
        var finish = skin ? skin.sharedMaterial : null;
        surface.IsGlass = palette == (int)ColiseumFinish.Glass || panel.name == "Atrium glass cell" ||
            panel.name == "Solid Glass" || (finish && finish.HasProperty("_Glass") && finish.GetFloat("_Glass") > .5f);
        surface.glassFloor = palette == (int)ColiseumFinish.Glass &&
            bounds.size.y < Mathf.Max(bounds.size.x, bounds.size.z) * .25f;
        if (panel is MeshCollider mesh && mesh.sharedMesh && mesh.sharedMesh.isReadable)
        {
            surface.vertices=mesh.sharedMesh.vertices;
            surface.triangles=mesh.sharedMesh.triangles;
        }
        if (panel.transform.childCount>0 && panel is MeshCollider)
            surface.deckSegments=panel.GetComponentsInChildren<BoxCollider>();
        if (!panelByCollider.ContainsKey(panel)) panelByCollider.Add(panel, panels.Count);
        if (surface.deckSegments != null)
            foreach (var segment in surface.deckSegments)
                if (!panelByCollider.ContainsKey(segment)) panelByCollider.Add(segment, panels.Count);
        panels.Add(surface);
        RegisterSectorRenderer(sector,skin);
    }

    internal Collider NearestCell(List<Collider> cells,Vector3 point)
    {
        Collider best=null;
        float distance=float.PositiveInfinity;
        foreach (var cell in cells)
        {
            if (cell.bounds.SqrDistance(point)>distance) continue;
            float d=(panels[panelByCollider[cell]].Contact(point)-point).sqrMagnitude;
            if (d>=distance) continue;
            best=cell;
            distance=d;
        }
        return best;
    }

    // Each building has its own load path, including tilted stacks and those
    // hanging from a deck. Only a severed connection can trigger a collapse.
    private sealed class Tower
    {
        internal readonly List<Panel> cells=new();
        private readonly Queue<Panel> pending=new();

        internal void MarkSupported()
        {
            foreach (var cell in cells)
            {
                cell.supported=cell.anchored && !cell.state.broken;
                if (cell.supported) pending.Enqueue(cell);
            }
            while (pending.Count>0)
                foreach (var neighbour in pending.Dequeue().neighbours)
                {
                    if (neighbour.state.broken || neighbour.supported) continue;
                    neighbour.supported=true;
                    pending.Enqueue(neighbour);
                }
        }
    }

    internal void RegisterTower(List<Collider> cells,Quaternion frame,bool suspended)
    {
        var tower=new Tower();
        var inverse=Quaternion.Inverse(transform.rotation*frame);
        var bounds=new List<Bounds>(cells.Count);
        float baseLevel=float.PositiveInfinity;
        foreach (var cell in cells)
        {
            var panel=panels[panelByCollider[cell]];
            if (panel.tower!=null) continue;
            panel.tower=tower;
            panel.neighbours=new();
            var t=cell.transform;
            var local=panel.localBounds;
            var box=new Bounds(inverse*t.TransformPoint(local.center),Vector3.zero);
            for (int i=0;i<8;i++)
            {
                var corner=new Vector3((i&1)==0?local.min.x:local.max.x,(i&2)==0?local.min.y:local.max.y,
                    (i&4)==0?local.min.z:local.max.z);
                box.Encapsulate(inverse*t.TransformPoint(corner));
            }
            box.Expand(.08f);
            for (int i=0;i<bounds.Count;i++)
            {
                if (!bounds[i].Intersects(box)) continue;
                var overlap=Vector3.Min(box.max,bounds[i].max)-Vector3.Max(box.min,bounds[i].min);
                // A corner alone cannot bear a storey.
                if (cell is BoxCollider && tower.cells[i].box is BoxCollider &&
                    (overlap.x>.1f?1:0)+(overlap.y>.1f?1:0)+(overlap.z>.1f?1:0)<2) continue;
                panel.neighbours.Add(tower.cells[i]);
                tower.cells[i].neighbours.Add(panel);
            }
            baseLevel=Mathf.Min(baseLevel,suspended ? -box.max.y : box.min.y);
            bounds.Add(box);
            tower.cells.Add(panel);
        }
        for (int i=0;i<bounds.Count;i++)
            tower.cells[i].anchored=(suspended ? -bounds[i].max.y : bounds[i].min.y)<=baseLevel+.15f;
        tower.MarkSupported();
        // Freestanding authored islands (e.g. a disconnected canopy) are not
        // collateral damage from an unrelated hit in this building.
        foreach (var cell in tower.cells) if (!cell.supported) cell.anchored=true;
    }

    // A tower is built from separate panels, so an empty capsule can still be inside it.
    internal bool InsideTower(Vector3 point)
    {
        var physics = gameObject.scene.GetPhysicsScene();
        return BetweenFacades(Vector3.right) || BetweenFacades(Vector3.forward);

        bool BetweenFacades(Vector3 axis)
        {
            return physics.Raycast(point, axis, out var a, 100f, CityShotAim.CoverMask, QueryTriggerInteraction.Ignore) &&
                panelByCollider.TryGetValue(a.collider, out int first) && panels[first].tower != null &&
                physics.Raycast(point, -axis, out var b, 100f, CityShotAim.CoverMask, QueryTriggerInteraction.Ignore) &&
                panelByCollider.TryGetValue(b.collider, out int second) && panels[first].tower == panels[second].tower;
        }
    }

    internal void AttachCladding(Collider cell,MeshCollider detail,Renderer ink)
    {
        int index=panelByCollider[cell];
        panelByCollider.Add(detail,index);
        panels[index].cladding=detail;
        if (ink) (panels[index].markings ??= new List<Renderer>()).Add(ink);
    }

    internal bool TrySupport(Collider surface, out int index, out int generation)
    {
        generation = 0;
        if (Flagship && surface && surface.TryGetComponent(out VoidFlagshipDestructiblePart module) &&
            surface.enabled && module.transform.IsChildOf(Flagship.transform))
        {
            index = 6 + CityFractureRules.ChunkCap + panels.Count + module.slot;
            return true;
        }
        for (int i=0;i<CityFractureRules.ChunkCap;i++)
            if (chunks[i]!=null && chunks[i].enabled && chunks[i].collider==surface)
            { index = 6+i; generation = chunks[i].state.seed; return true; }
        if (surface && panelByCollider.TryGetValue(surface,out int panel))
        { index = 6+CityFractureRules.ChunkCap+panel; return true; }
        index=0; return false;
    }

    internal Transform ResolveSupport(int index,int generation)
    {
        int slot=index-6;
        if (slot<0) return null;
        if (slot<CityFractureRules.ChunkCap)
        {
            var c=chunks[slot];
            return c!=null && c.enabled && c.state.seed==generation ? c.root.transform : null;
        }
        slot-=CityFractureRules.ChunkCap;
        if (slot >= panels.Count && Flagship)
        {
            int id = slot-panels.Count;
            return id < Flagship.modules.Length && Flagship.modules[id].surface.enabled ?
                Flagship.modules[id].transform : null;
        }
        return slot<panels.Count && panels[slot].box.enabled ? panels[slot].box.transform : null;
    }

    public bool IsSettledHero(Collider surface)
    {
        for (int i=0; i<8; i++)
        {
            var c = chunks[i];
            if (c != null && c.collider==surface && c.enabled && c.modular && c.walkable &&
                c.state.motion==CityChunkMotion.Stasis && c.state.velocity==Vector3.zero &&
                match && match.NetworkTime-c.state.startedAt>=1) return true;
        }
        return false;
    }

    internal bool PullChunk(Collider collider, Vector3 target)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (match==null || !match.isServer || !TrySupport(collider,out int index,out _) || index>=6+CityFractureRules.ChunkCap) return false;
        int slot=index-6;
        var chunk=chunks[slot];
        var state=chunk.state;
        if (IsWellChunk(state)) return false;
        double now=match.NetworkTime;
        Vector3 velocity=state.velocity!=Vector3.zero && state.motion==CityChunkMotion.Stasis
            ? state.velocity+RubbleGravity*(float)(now-state.startedAt) : Vector3.zero;
        state.motion=CityChunkMotion.Stasis;
        state.origin=chunk.body.position;
        state.rotation=chunk.body.rotation;
        state.startedAt=now;
        Vector3 pull=target-state.origin;
        float acceleration=Mathf.Lerp(3.4f,2.4f,Mathf.Clamp01(chunk.body.mass/900f));
        state.velocity=Vector3.ClampMagnitude(pull*acceleration+Vector3.ProjectOnPlane(velocity,pull)*.55f,120f);
        state.fighter=null;
        match.CityChunks[slot]=state;
        return true;
#else
        return false;
#endif
    }

    public void RegisterSectorRenderer(int sector,Renderer renderer)
    {
        if (renderer!=null) GetSector(sector).lights.Add(renderer);
    }

    private readonly List<(Renderer ink,Vector3 point)> floorMarkings = new();
    internal void RegisterFloorMarking(Renderer ink, Vector3 point) => floorMarkings.Add((ink,point));

    private void BindMarkings()
    {
        if (floorMarkings.Count == 0) return;
        Physics.SyncTransforms();
        var scenePhysics = gameObject.scene.GetPhysicsScene();
        var hits = new RaycastHit[32];
        foreach (var marking in floorMarkings)
        {
            int count = scenePhysics.Raycast(marking.point + Vector3.up*.4f,Vector3.down,hits,.85f,1<<3,QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            Panel support = null;
            for (int i=0;i<count;i++)
                if (hits[i].distance < nearest && panelByCollider.TryGetValue(hits[i].collider,out int index))
                {
                    nearest = hits[i].distance;
                    support = panels[index];
                }
            if (support != null) (support.markings ??= new List<Renderer>()).Add(marking.ink);
        }
        floorMarkings.Clear();
    }

    public void CompleteRegistration(bool visuals)
    {
        BindMarkings();
        if (ready) return;
        ready=true;
        fallingRubble=ColiseumMap.Selected;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (fallingRubble) chunks = new Chunk[CityFractureRules.ChunkCap + wellVolleys.Length * WellVolleyCount];
#endif
        tuning=Resources.Load<CityFractureTuning>("Boundary/CityFractureTuning");
        sceneHandle=gameObject.scene.handle;
        Worlds[sceneHandle]=this;
        props=new MaterialPropertyBlock();
        if (visuals || fallingRubble) effects=new CityFractureEffects(visuals ? transform : null);
        var parent=new GameObject("Stasis debris pool").transform;
        parent.SetParent(transform,false);
        Transform wellPool = null;
        if (chunks.Length > CityFractureRules.ChunkCap)
        {
            wellPool = new GameObject("Gravity Well shard pool").transform;
            wellPool.SetParent(transform, false);
        }
        for (int i=0;i<chunks.Length;i++)
        {
            var go=new GameObject("Debris "+i);
            go.SetActive(false);
            bool kineticShard = i >= CityFractureRules.ChunkCap;
            go.transform.SetParent(kineticShard ? wellPool : parent,false);
            go.layer=LayerMask.NameToLayer("Debris");
            go.tag="Wall";
            Collider col;
            if (fallingRubble)
            {
                var hull=go.AddComponent<MeshCollider>();
                hull.convex=true;
                col=hull;
                if (!visuals) go.AddComponent<MeshFilter>();
            }
            else col=go.AddComponent<BoxCollider>();
            col.excludeLayers=~0; // Queryable grapple target, never a solver obstacle.
            var body=go.AddComponent<Rigidbody>();
            body.isKinematic=true;
            body.useGravity=false;
            body.interpolation=RigidbodyInterpolation.None;
            chunks[i]=new Chunk {root=go,body=body,collider=col,skin=visuals ? effects.AddChunk(go) : null,mesh=go.GetComponent<MeshFilter>(),
                trail=visuals && fallingRubble ? ImpactJuice.AddTrail(go,new Color(.95f,.72f,.47f,.65f),new Color(.45f,.25f,.18f,.05f),.14f,.14f) : null};
            if (visuals && fallingRubble && !kineticShard)
            {
                AddFacade(chunks[i]);
            }
            if (kineticShard)
            {
                var shard = chunks[i];
                effects.StyleWellShard(shard.mesh, shard.skin, i, new Vector3(.28f,.42f,.28f));
                ((MeshCollider)col).sharedMesh = shard.mesh.sharedMesh;
            }
        }
        if (!visuals || !fallingRubble) return;
        for (int i=0;i<offcuts.Length;i++)
        {
            var go=new GameObject("Facade offcut");
            go.SetActive(false);
            go.transform.SetParent(transform,false);
            offcuts[i]=new Chunk { root=go,skin=effects.AddChunk(go),mesh=go.GetComponent<MeshFilter>() };
            AddFacade(offcuts[i]);
        }
    }

    private void AddFacade(Chunk piece)
    {
        var detail=new GameObject("Cut facade");
        detail.transform.SetParent(piece.root.transform,false);
        detail.layer=piece.root.layer;
        piece.trimSkin=effects.AddChunk(detail);
        piece.trim=detail.GetComponent<MeshFilter>();
    }

    private void OnDestroy()
    {
        if (Worlds.TryGetValue(sceneHandle,out var city) && ReferenceEquals(city,this)) Worlds.Remove(sceneHandle);
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (match!=null) Unbind();
#endif
        effects?.Dispose();
    }

    public static bool ShieldBlocks(BoundaryPlayerState victim,Vector3 incomingOrigin)
    {
        if (victim==null || !victim.isServer) return false;
        CityFractureWorld world=InScene(victim.gameObject.scene);
        if (ColiseumMap.Selected && world != null)
        {
            Vector3 ray = victim.transform.position - incomingOrigin;
            if (ray.sqrMagnitude < 0.001f) return false;
            foreach (var chunk in world.chunks)
                if (chunk != null && chunk.enabled && chunk.state.motion == CityChunkMotion.Shield &&
                    !IsWellChunk(chunk.state) && chunk.state.fighter == victim && chunk.collider.Raycast(new Ray(incomingOrigin,ray),out _,ray.magnitude))
                    return true;
            return false;
        }
        return world!=null && world.match!=null && (incomingOrigin-victim.transform.position).sqrMagnitude>1 &&
            world.HasShield(victim,world.match.NetworkTime);
    }

    private static float ShieldLifetime => ColiseumMap.Selected ? 8f : CityFractureRules.ShieldSeconds;
    private static int OrbitLimit => ColiseumMap.Selected ? 4 : 5;

    internal void ClearFighterOrbit(BoundaryPlayerState fighter)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (!ready || match == null || !match.isServer || fighter == null) return;
        for (int i=0;i<chunks.Length;i++)
        {
            var chunk=chunks[i];
            if (chunk.enabled && chunk.state.fighter == fighter) match.CityChunks.Remove(i);
        }
#endif
    }

    internal bool ReleaseOrbit(BoundaryPlayerState fighter, Vector3 direction)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (!ready || match == null || !match.isServer || fighter == null) return false;
        bool released = false;
        for (int i = 0; i < chunks.Length; i++)
        {
            var chunk = chunks[i];
            if (!chunk.enabled || chunk.state.fighter != fighter || chunk.state.motion != CityChunkMotion.Shield ||
                IsWellChunk(chunk.state)) continue;
            Launch(i,match.NetworkTime,direction);
            released = true;
        }
        return released;
#else
        return false;
#endif
    }

    private bool HasShield(BoundaryPlayerState fighter,double now)
    {
        foreach (var chunk in chunks)
            if (chunk!=null && chunk.enabled && chunk.state.motion==CityChunkMotion.Shield &&
                chunk.state.fighter==fighter && now-chunk.state.startedAt<ShieldLifetime) return true;
        return false;
    }

    internal ColiseumSurfaceBatches SurfaceBatches { get; set; }

    private void SetProp(Renderer skin,int property,float value)
    {
        if (skin==null) return;
        skin.GetPropertyBlock(props);
        props.SetFloat(property,value);
        // Clearing the override returns unaffected architectural instances to the batch.
        if (value==0 && props.GetFloat(Molten)==0 && props.GetFloat(Blackout)==0 &&
            props.GetFloat(FoundationStrain)==0)
            skin.SetPropertyBlock(null);
        else skin.SetPropertyBlock(props);
        if (SurfaceBatches) SurfaceBatches.RefreshSource(skin);
    }

    private static readonly int FoundationStrain=Shader.PropertyToID("_Fracture");
    private static readonly int Molten=Shader.PropertyToID("_Molten");
    private static readonly int Blackout=Shader.PropertyToID("_Blackout");

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    private void Bind(BoundaryMatchController controller)
    {
        if (match==controller) return;
        if (match!=null) Unbind();
        match=controller;
        match.CityPanels.onChanged+=PanelChanged;
        match.CityChunks.onChanged+=ChunkChanged;
        match.CityBlackouts.onChanged+=BlackoutChanged;
        ResetPanels();
        ResetChunks();
        ResetLights();
        foreach (var kv in match.CityPanels) ApplyPanel(kv.Key,kv.Value,false,match.NetworkTime);
        foreach (var kv in match.CityChunks) ApplyChunk(kv.Key,kv.Value,false,match.NetworkTime);
        foreach (var kv in match.CityBlackouts) SetBlackout(kv.Key,kv.Value);
    }

    private void Unbind()
    {
        match.CityPanels.onChanged-=PanelChanged;
        match.CityChunks.onChanged-=ChunkChanged;
        match.CityBlackouts.onChanged-=BlackoutChanged;
        ResetChunks();
        match=null;
    }

    private void PanelChanged(SyncDictionaryChange<int,CityPanelState> change)
    {
        if (change.operation==SyncDictionaryOperation.Cleared) ResetPanels();
        else ApplyPanel(change.key,change.value,true,match.NetworkTime);
    }

    private void ChunkChanged(SyncDictionaryChange<int,CityChunkState> change)
    {
        if (change.operation==SyncDictionaryOperation.Cleared) ResetChunks();
        else if (change.operation==SyncDictionaryOperation.Removed) Deactivate(change.key);
        else ApplyChunk(change.key,change.value,true,match.NetworkTime);
    }

    private void BlackoutChanged(SyncDictionaryChange<int,double> change)
    {
        if (change.operation==SyncDictionaryOperation.Cleared) ResetLights();
        else SetBlackout(change.key,change.value);
    }

    private void ResetPanels()
    {
        if (Flagship)
        {
            Flagship.ResetParts();
            // PurrNet installs the full dictionary before its initial Cleared/Added callbacks.
            // Restore tiers silently here so joining clients never replay a previous shatter.
            foreach (var row in match.CityPanels)
                if (row.Key < 0) Flagship.ApplyRow(row.Key, row.Value, false);
        }
        foreach (Panel p in panels)
        {
            if (!p.state.broken && p.state.strain==0) continue;
            if (p.disabledRailMask != 0) ColiseumMobility.Active?.ChangeSupport(p.disabledRailMask,-1);
            p.disabledRailMask = 0;
            p.SetSolid(true, SurfaceBatches);
            if (p.overlay) p.overlay.enabled=true;
            if (p.skin!=null) p.skin.enabled=p.visibleAtRest;
            SetProp(p.skin,Molten,0);
            p.state=default;
            p.lastEjection=double.NegativeInfinity;
        }
        glowing.Clear();
        pendingOffcuts.Clear();
        foreach (var chip in offcuts)
            if (chip!=null && chip.root) chip.root.SetActive(false);
    }

#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
    internal void PresentFractureImpact(CityFractureEvent impact, double now)
    {
        if ((uint)impact.ModuleID >= panels.Count) return;
        effects?.Burst(impact.ImpactPoint, impact.ForceVector, now,
            impact.BurstRotation, glass: panels[impact.ModuleID].IsGlass);
    }
#endif

    private void ApplyPanel(int id,CityPanelState state,bool live,double now)
    {
        if (id < 0)
        {
            Flagship?.ApplyRow(id, state, live && now-state.changedAt < .35);
            return;
        }
        if ((uint)id>=panels.Count) return;
        Panel p=panels[id];
        var mobility = ColiseumMobility.Active;
        if (mobility && mobility.gameObject.scene == gameObject.scene && state.broken != p.state.broken)
        {
            if (state.broken)
            {
                p.disabledRailMask = mobility.FindSupportedRails(p.box);
                if (p.cladding) p.disabledRailMask |= mobility.FindSupportedRails(p.cladding);
                if (p.deckSegments != null)
                    foreach (var segment in p.deckSegments)
                        p.disabledRailMask |= mobility.FindSupportedRails(segment);
                mobility.ChangeSupport(p.disabledRailMask,1);
            }
            else
            {
                mobility.ChangeSupport(p.disabledRailMask,-1);
                p.disabledRailMask = 0;
            }
        }
        p.state=state;
        if (live && state.broken && p.box.enabled && match && match.isServer)
        {
            var bounds=p.box.bounds;
            int found=gameObject.scene.GetPhysicsScene().OverlapBox(bounds.center,bounds.extents+Vector3.one*.1f,nearBreak,
                Quaternion.identity,1,QueryTriggerInteraction.Ignore);
            for (int i=0;i<found;i++)
                if (nearBreak[i].attachedRigidbody && nearBreak[i].attachedRigidbody.TryGetComponent<PlayerMovement>(out var mover))
                    recoverAfterBreak.Add(mover);
        }
        p.SetSolid(!state.broken, SurfaceBatches);
        if (p.overlay) p.overlay.enabled=!state.broken;
        double age=now-state.changedAt;
        bool flash=live && age<CityFractureRules.BurstEnd;
#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
        if (flash && state.broken && p.glassFloor) effects?.Burst(p.box.transform.TransformPoint(p.localBounds.center),
            state.impulse, now, glass: true);
#else
        if (flash && state.broken) effects?.Burst(p.box.transform.TransformPoint(p.localBounds.center),state.impulse,now,glass: p.IsGlass);
#endif
        if (p.skin==null) return;
        if (flash && fallingRubble && state.broken && p.tower!=null)
        {
            if (pendingOffcuts.Count == 0) SfxManager.At(Fx.Groan, p.box.transform.position, .33f, 60);
            pendingOffcuts.Add(p);
        }
        p.skin.enabled=p.visibleAtRest && (!state.broken || flash && !fallingRubble);
        if (flash || (!state.broken && age<.28f))
        {
            SetProp(p.skin,Molten,state.broken ? 1f : Mathf.Max(0.2f,state.strain));
            if (!glowing.Contains(id)) glowing.Add(id);
        }
        else SetProp(p.skin,Molten,0);
    }

    private void ResetLights()
    {
        for (int i=0;i<sectors.Count;i++) SetBlackout(i,0);
    }

    private void SetBlackout(int id,double until)
    {
        ApplyBlackout(id,until,match!=null ? match.NetworkTime : 0);
    }

    private void ApplyBlackout(int id,double until,double now)
    {
        if ((uint)id>=sectors.Count) return;
        Sector sector=sectors[id];
        sector.blackoutEnd=until;
        bool dark=until>now;
        if (dark==sector.dark) return;
        sector.dark=dark;
        foreach (Renderer r in sector.lights) SetProp(r,Blackout,dark ? 1 : 0);
    }

    private void ExpireBlackouts(double now)
    {
        for(int i=0;i<sectors.Count;i++)
            if (sectors[i].dark && now>=sectors[i].blackoutEnd) ApplyBlackout(i,0,now);
    }

    private void ResetChunks()
    {
        for (int i=0;i<chunks.Length;i++) Deactivate(i);
        cursor=0;
        serial=0;
        lastBarrageDamage.Clear();
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_METROPOLIS
        System.Array.Clear(wellVolleys, 0, wellVolleys.Length);
#endif
    }

    private void Deactivate(int slot)
    {
        if ((uint)slot>=chunks.Length) return;
        Chunk chunk=chunks[slot];
        if (!chunk.enabled) return;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_METROPOLIS
        if (chunk.wellProp)
        {
            var prop = chunk.wellProp;
            chunk.wellProp = null;
            prop.isKinematic = false;
            prop.detectCollisions = chunk.propCollisions;
            prop.linearVelocity = chunk.propVelocity;
            prop.angularVelocity = chunk.propSpin;
        }
#endif
        chunk.enabled=false;
        if (chunk.root) chunk.root.SetActive(false);
    }

    private static Vector3 RubbleGravity => Physics.gravity * .82f;

    private void SampleChunk(CityChunkState state,double now,out Vector3 position,out Quaternion rotation)
    {
#if !BOUNDARY_LEGACY_METROPOLIS
        if (IsWellChunk(state))
        {
            SampleWellChunk(state, now, out position, out rotation);
            return;
        }
#endif
        if (!fallingRubble || state.motion!=CityChunkMotion.Stasis)
        {
            CityFractureRules.Pose(state,now,Carrier(state),out position,out rotation);
            return;
        }
        float t=Mathf.Max(0,(float)(now-state.startedAt));
        if (state.velocity==Vector3.zero)
        {
            position=state.origin;
            rotation=state.rotation;
            return;
        }
        position=state.origin+state.velocity*t+RubbleGravity*(.5f*t*t);
        rotation=CityFractureRules.Tumble(state,t);
    }

    private static Vector3 Carrier(CityChunkState state) =>
        state.fighter!=null ? state.fighter.transform.position : state.origin;

    // A replay can arrive before its fighter has been spawned on a joining client.
    // Keep the actual scoped network ID and resolve it when the hierarchy catches up.
    private void ResolveFighter(ref CityChunkState state)
    {
        if (state.fighter!=null || match==null ||
            (state.motion!=CityChunkMotion.Shield && !IsWellChunk(state))) return;
        var net=NetworkManager.main;
        if (net!=null && net.TryGetModule<PurrNet.Modules.HierarchyFactory>(net.isServer,out var hierarchy) &&
            hierarchy.TryGetIdentity(match.sceneId,state.fighterId,out var identity))
            state.fighter=identity as BoundaryPlayerState;
    }

    private void ApplyChunk(int slot,CityChunkState state,bool live,double now)
    {
        if ((uint)slot>=chunks.Length) return;
        Chunk chunk=chunks[slot];
        bool newPiece=!chunk.enabled || chunk.state.seed!=state.seed;
        if (live && state.motion == CityChunkMotion.Shield && IsWellChunk(state) &&
            (newPiece || !IsWellChunk(chunk.state)) && now - state.startedAt < .35)
            SfxManager.At(Fx.Debris, state.origin, .29f, 36);
        if (newPiece) chunk.glass = false;
        else if (live && !match.isServer && state.motion == CityChunkMotion.Stasis)
            ReplayRubbleContact(chunk, state, now);
        if (newPiece || state.velocity!=Vector3.zero) chunk.support=null;
        if (newPiece && chunk.trimSkin) chunk.trimSkin.enabled=false;
        if (newPiece && chunk.collider is MeshCollider previousHull && slot<CityFractureRules.ChunkCap)
            previousHull.sharedMesh=null;
        chunk.enabled=true;
        ResolveFighter(ref state);
        // The panel index and pool generation share the existing deterministic seed.
        if (newPiece && panels.Count>0 && state.seed>=panels.Count)
        {
            var panel=panels[state.seed%panels.Count];
            panel.lastEjection=state.startedAt;
            chunk.glass=panel.IsGlass;
            chunk.modular = panel.tile;
            chunk.spawnedAt = state.startedAt;
            if (chunk.skin)
            {
                chunk.skin.enabled=panel.skin && panel.visibleAtRest;
                if (panel.skin)
                {
                    chunk.skin.sharedMaterial=panel.skin.sharedMaterial;
                    panel.skin.GetPropertyBlock(props);
                    props.SetFloat(Molten,0);
#if !BOUNDARY_LEGACY_METROPOLIS
                    if (fallingRubble)
                    {
                        Color accent=CityFractureEffects.Accent(state.impact);
                        props.SetVector("_EnergizedEdges",new Vector4(accent.r,accent.g,accent.b,1.5f));
                    }
#endif
                    chunk.skin.SetPropertyBlock(props);
                }
            }
            if (chunk.mesh)
            {
                if (fallingRubble && panel.tower!=null)
                {
                    StyleTowerPiece(chunk,panel,state);
                }
                else if (fallingRubble && panel.tile)
                {
                    var pieces = panel.tile.fragments;
                    chunk.mesh.sharedMesh = pieces[(state.seed / panels.Count) % pieces.Length];
                }
                else if (fallingRubble && panel.vertices!=null && panel.triangles.Length>=3)
                {
                    // Seed the chosen source face independently of flight time, including on rejoin.
                    int tri=(state.seed/panels.Count % (panel.triangles.Length/3))*3;
                    Vector3 center=(panel.vertices[panel.triangles[tri]]+panel.vertices[panel.triangles[tri+1]]+
                        panel.vertices[panel.triangles[tri+2]])/3;
                    effects.StyleFace(chunk.mesh,panel.vertices,panel.triangles,panel.FaceCoordinates(),center,panel.palette,state.seed);
                }
                else effects.StyleChunk(chunk.mesh,panel.palette,state.seed,panel.skin ? panel.skin.sharedMaterial : null,state.size);
            }
        }
        if (chunk.collider is MeshCollider hull)
        {
            if (!chunk.mesh.sharedMesh) effects.StyleChunk(chunk.mesh,0,state.seed,null,state.size);
            if ((newPiece && slot < CityFractureRules.ChunkCap) || hull.sharedMesh!=chunk.mesh.sharedMesh)
            {
                hull.sharedMesh=null;
                hull.sharedMesh=chunk.mesh.sharedMesh;
            }
            chunk.walkable=CityFractureRules.SupportsFighter(state.size) && state.motion!=CityChunkMotion.Shield && !IsWellChunk(state);
            hull.excludeLayers=chunk.walkable ? 0 : ~0;
            chunk.body.mass=Mathf.Clamp(state.size.x*state.size.y*state.size.z*45f,1f,900f);
        }
        chunk.state=state;
        SampleChunk(state,now,out Vector3 p,out Quaternion rotation);
        chunk.previous=p;
        chunk.root.transform.localScale=state.size;
        chunk.collider.isTrigger=fallingRubble ? !chunk.walkable : state.motion!=CityChunkMotion.Stasis;
        chunk.body.position=p;
        chunk.body.rotation=rotation;
        chunk.root.transform.SetPositionAndRotation(p,rotation);
        chunk.root.SetActive(true);
        if (fallingRubble && chunk.walkable) UpdateRiderContact(chunk);
        if (chunk.trail)
        {
            if (newPiece) chunk.trail.Clear();
            chunk.trail.emitting = state.velocity.sqrMagnitude > 200;
        }
    }

    private void RubbleContact(Chunk chunk, RaycastHit hit, Vector3 incoming, double now)
    {
        float speed = -Vector3.Dot(incoming, hit.normal);
        if (speed < 3f || effects == null) return;
        var finish = ColiseumFinish.Slate;
        if (panelByCollider.TryGetValue(hit.collider, out int index))
        {
            var panel = panels[index];
            finish = panel.IsGlass ? ColiseumFinish.Glass : (ColiseumFinish)panel.palette;
        }
        effects.Contact(hit.point, speed, now, chunk.state.size, chunk.glass, finish);
    }

    // Reconstruct only the last swept step of an observed bounce or wall stop.
    // A new impulse, stale snapshot or pool reuse alone must never make a sound.
    private void ReplayRubbleContact(Chunk chunk, CityChunkState state, double now)
    {
        var prior = chunk.state;
        bool stop = prior.motion == CityChunkMotion.Barrage && state.velocity == Vector3.zero;
        if ((!stop && (!fallingRubble || prior.motion != CityChunkMotion.Stasis)) ||
            prior.velocity == Vector3.zero || IsWellChunk(prior)) return;
        double at = state.startedAt + (stop ? CityFractureRules.StasisEnd : 0);
        if (at <= prior.startedAt || now - at > .2) return;
        SampleChunk(prior, System.Math.Max(prior.startedAt, at - Time.fixedDeltaTime), out var from, out _);
        SampleChunk(prior, at, out var to, out _);
        Vector3 step = to - from;
        if (step.sqrMagnitude < .000001f || !gameObject.scene.GetPhysicsScene().Raycast(
            from, step.normalized, out var hit, step.magnitude + .02f, 1 << 3, QueryTriggerInteraction.Ignore)) return;
        RubbleContact(chunk, hit, step / Time.fixedDeltaTime, now);
    }

    private void StyleTowerPiece(Chunk chunk,Panel panel,CityChunkState state)
    {
        Mesh island=panel.tile ? panel.tile.fragments[(state.seed/panels.Count)%panel.tile.fragments.Length] : null;
        effects.StylePlate(chunk.mesh,chunk.trim,panel.cladding ? panel.cladding.sharedMesh : null,
            island,state.size,panel.palette,state.seed);
        if (!chunk.trimSkin) return;
        chunk.trimSkin.enabled=panel.cladding && panel.markings!=null;
        if (chunk.trimSkin.enabled) chunk.trimSkin.sharedMaterial=panel.markings[0].sharedMaterial;
    }

    private void UpdateOffcuts(double now)
    {
        // Panel and chunk dictionaries are delivered independently. Give the
        // matching solid a network tick to arrive before showing a visual chip.
        int keep=0, emitted=0;
        for (int i=0;i<pendingOffcuts.Count;i++)
        {
            var cell=pendingOffcuts[i];
            if (!cell.state.broken || cell.lastEjection>=cell.state.changedAt || emitted==offcuts.Length) continue;
            if (now-cell.state.changedAt<.06) { pendingOffcuts[keep++]=cell; continue; }
            var chip=offcuts[nextOffcut];
            nextOffcut=(nextOffcut+1)%offcuts.Length;
            emitted++;
            var t=cell.box.transform;
            int seed=cell.id+(int)(cell.state.changedAt*1000)%1000000+1000000;
            var speed=cell.state.impulse;
            chip.state=new CityChunkState { seed=seed,origin=t.TransformPoint(cell.localBounds.center),
                size=CityFractureRules.PlateSize(Vector3.Scale(cell.localBounds.size,t.lossyScale),seed)*.47f,
                rotation=t.rotation,velocity=speed*Mathf.Lerp(.18f,.43f,CityFractureRules.Noise(seed,83))+
                    Quaternion.Euler(0,360*CityFractureRules.Noise(seed,84),0)*Vector3.forward*4f,startedAt=now };
            chip.skin.sharedMaterial=cell.skin.sharedMaterial;
            chip.skin.enabled=true;
            StyleTowerPiece(chip,cell,chip.state);
            chip.root.SetActive(true);
        }
        pendingOffcuts.RemoveRange(keep,pendingOffcuts.Count-keep);
        foreach (var chip in offcuts)
        {
            if (chip==null || !chip.root.activeSelf) continue;
            float age=(float)(now-chip.state.startedAt);
            if (age>=1.6f) { chip.root.SetActive(false); continue; }
            SampleChunk(chip.state,now,out var point,out var angle);
            chip.root.transform.SetPositionAndRotation(point,angle);
            chip.root.transform.localScale=chip.state.size*Mathf.Clamp01((1.6f-age)*3);
        }
    }

    private void UpdateRiderContact(Chunk chunk)
    {
        var roster = BoundaryPlayerState.Fighters;
        for (int i = 0; i < roster.Count; i++)
        {
            var fighter = roster[i];
            if (fighter && fighter.isSpawned && fighter.gameObject.scene == gameObject.scene)
                TopContact(fighter.RiderCollider);
        }

        void TopContact(Collider fighter)
        {
            if (!fighter || !fighter.enabled || !fighter.gameObject.activeInHierarchy) return;
            Bounds bounds=fighter.bounds;
            Vector3 top=bounds.center;
            top.y=chunk.collider.bounds.max.y+.15f;
            bool above=chunk.collider.Raycast(new Ray(top,Vector3.down),out var surface,
                chunk.collider.bounds.size.y+.35f) && surface.normal.y>.46f &&
                bounds.min.y>=surface.point.y-.28f;
            if (Physics.GetIgnoreCollision(fighter,chunk.collider)==above)
                Physics.IgnoreCollision(fighter,chunk.collider,!above);
        }
    }

    internal int Strike(BoundaryMatchController director,CityImpactKind kind,Vector3 origin,
        Vector3 direction,float force,BoundaryPlayerState fighter,float requestedTravel, bool secondaryImpact = false)
    {
        if (!ready || !director.isServer || !Finite(origin) || !Finite(direction) ||
            !Finite(force) || force<12 || direction.sqrMagnitude<0.00001f) return 0;
        Bind(director);
        return secondaryImpact
            ? ApplyStrikeWithReserve(kind, origin, direction.normalized, force, fighter, requestedTravel, true)
            : ApplyStrike(kind, origin, direction.normalized, force, fighter, requestedTravel);
    }

    private int ApplyStrike(CityImpactKind kind, Vector3 origin, Vector3 direction, float force,
        BoundaryPlayerState fighter, float requestedTravel) =>
        ApplyStrikeWithReserve(kind, origin, direction, force, fighter, requestedTravel, false);

    // Use the server capsule at release. The flare's wide edge can reach the deck
    // even though the beam itself travels above it. Negative pitch opts into demolition.
    internal static Bounds FlareFooting(BoundaryPlayerState caster, Vector3 aim) =>
        aim.y >= 0f && caster && caster.RiderCollider ? caster.RiderCollider.bounds : default;

    private static bool SupportsFlareCaster(Collider surface, Bounds body)
    {
        if (body.size.y <= 0f || !surface || !surface.enabled) return false;
        Vector3 feet = body.center;
        feet.y = body.min.y;
        if (surface.bounds.SqrDistance(feet) > body.extents.x * body.extents.x + .25f) return false;
        // Probe across seams as well as the center. A nearby vertical wall still breaks.
        for (int i = 0; i < 5; i++)
        {
            Vector3 probe = feet + Vector3.up * .35f;
            if (i == 1 || i == 2) probe.x += (i == 1 ? 1 : -1) * body.extents.x;
            if (i == 3 || i == 4) probe.z += (i == 3 ? 1 : -1) * body.extents.z;
            if (surface.Raycast(new Ray(probe, Vector3.down), out var hit, .7f) && hit.normal.y > .46f)
                return true;
        }
        return false;
    }

    private static bool SupportsFlareCaster(Panel panel, Bounds body)
    {
        if (SupportsFlareCaster(panel.box, body) || SupportsFlareCaster(panel.cladding, body)) return true;
        if (panel.deckSegments != null)
            foreach (var segment in panel.deckSegments)
                if (SupportsFlareCaster(segment, body)) return true;
        return false;
    }

    private Collider[] surgeContacts = new Collider[128];
    private readonly HashSet<int> surgePanels = new();

    // Query the complete wire capsule once per surge. Multiple deck sections can share a panel.
    // Only the server commits fracture state. Spatial Platforms are local replicas on every peer.
    internal void SurgeMagnetar(Vector3 a, Vector3 b, float radius)
    {
        var director = BoundaryMatchController.Instance;
        if (!ready || !director || !director.isSpawned || !Finite(a) || !Finite(b)) return;
        var physics = gameObject.scene.GetPhysicsScene();
        int count;
        while ((count = physics.OverlapCapsule(a, b, radius, surgeContacts, CityShotAim.CoverMask,
                   QueryTriggerInteraction.Ignore)) == surgeContacts.Length)
            Array.Resize(ref surgeContacts, surgeContacts.Length * 2);

        surgePanels.Clear();
        for (int i = 0; i < count; i++)
        {
            var contact = surgeContacts[i];
            surgeContacts[i] = null;
            if (panelByCollider.TryGetValue(contact, out int panel)) surgePanels.Add(panel);
            else if (contact.TryGetComponent<CityBaseScreen>(out var screen))
            {
                screen.gameObject.SetActive(false);
                Destroy(screen.gameObject);
            }
        }
        if (!director.isServer || !fallingRubble) return;
        Bind(director);
        Vector3 delta = b-a;
        ApplyStrikeWithReserve(CityImpactKind.Hollow, a, delta.sqrMagnitude > .0001f ? delta.normalized : Vector3.up,
            78f, null, delta.magnitude, false, radius);
    }

    private int ApplyStrikeWithReserve(CityImpactKind kind, Vector3 origin, Vector3 direction, float force,
        BoundaryPlayerState fighter, float requestedTravel, bool secondaryImpact, float surgeRadius = 0)
    {
        int reserve = fallingRubble && (secondaryImpact || kind == CityImpactKind.Attract) ? DirectImpactReserve : 0;
        bool surge=surgeRadius>0;
        float maxTravel=surge ? requestedTravel : CityFractureRules.Reach(kind);
        float travel=requestedTravel<0 ? maxTravel : Mathf.Clamp(requestedTravel,0,maxTravel);
        if (!fallingRubble && force>=24) BoundarySkyline.ServerStrikeBridges(match,kind,origin,direction,travel,force);
        float radius=surge ? surgeRadius : fallingRubble ? CityFractureRules.StructuralRadius(kind) : CityFractureRules.Radius(kind);
        var query=new Bounds(origin,Vector3.zero);
        query.Encapsulate(origin+direction*travel);
        if (kind==CityImpactKind.Jet) query.Encapsulate(origin+Vector3.up*CityFractureRules.JetColumnHeight);
        query.Expand(radius*2);
        bool telekinetic=kind==CityImpactKind.Attract || kind==CityImpactKind.Repel;
        double now=match.NetworkTime;
        int shieldCount=0;
        if (telekinetic && fighter!=null)
        {
            if (kind==CityImpactKind.Repel && !ColiseumMap.Selected && HasShield(fighter,now))
            {
                for(int i=0;i<chunks.Length;i++)
                    if (chunks[i].enabled && chunks[i].state.motion==CityChunkMotion.Shield && chunks[i].state.fighter==fighter)
                        Launch(i,now,direction);
                telekinetic=false;
            }
            else if (kind==CityImpactKind.Attract || !ColiseumMap.Selected) shieldCount=CaptureNearby(origin,direction,fighter,now);
            else telekinetic=false;
        }
        bool radialParry = ColiseumMap.Selected && kind == CityImpactKind.Repel;
        bool shock=radialParry || kind==CityImpactKind.Jet || kind==CityImpactKind.Dwarf;
        if (shock && !fallingRubble)
        {
            for (int i = 0; i < chunks.Length; i++)
            {
                var chunk = chunks[i];
                if (!chunk.enabled) continue;
                var delta = chunk.body.position - origin;
                if (delta.sqrMagnitude >= radius*radius) continue;
                float strength=Mathf.Clamp(force/38f,0,radialParry ? 2f : 1f)*(1f-delta.magnitude/radius);
                var axis=kind==CityImpactKind.Jet ? Vector3.ProjectOnPlane(delta,Vector3.up)+Vector3.down*2f : delta+Vector3.up*.4f;
                Launch(i,now,axis,strength,fighter);
            }
        }
        hits.Clear();
        damagedTowers.Clear();
        Collider struck = null;
        RaycastHit impact = default;
        bool fieldPulse = kind==CityImpactKind.Attract || kind==CityImpactKind.Repel || kind==CityImpactKind.Dwarf;
        var physics = gameObject.scene.GetPhysicsScene();
        bool implosion = fallingRubble && kind == CityImpactKind.Attract && !fighter;
        bool demolition = fallingRubble && (kind == CityImpactKind.Jet || kind == CityImpactKind.Hollow || implosion);
        Bounds footing = demolition && kind == CityImpactKind.Hollow ? FlareFooting(fighter, direction) : default;
        if (fallingRubble && !secondaryImpact && kind!=CityImpactKind.Slice)
            ImpulseLoose(kind,origin,direction,demolition ? travel : 0,radius,force,now,fighter);
        if (fallingRubble && !fieldPulse && !surge)
        {
            // Projectile and melee callers may already supply the contact point.
            // Only a traced beam/sweep may extend from its origin into the scene.
            bool sweep = kind == CityImpactKind.Hollow || kind == CityImpactKind.Slice;
            const float margin = .04f;
            var rayDirection = kind==CityImpactKind.Jet ? Vector3.up : direction;
            float rayLength = kind==CityImpactKind.Jet ? CityFractureRules.JetColumnHeight : sweep ? travel : 0;
            if (physics.Raycast(origin-rayDirection*margin,rayDirection,out impact,
                rayLength+2*margin,1<<3,QueryTriggerInteraction.Ignore))
                struck = impact.collider;
            if (demolition)
            {
                // Keep the flagship's separate armor and deflection rules.
                if (struck && Flagship && Flagship.Hit(match, struck, impact.point, force)) return 1;
                struck = null;
            }
            else if (!struck) return 0;
        }
        int direct=-1;
        if (struck != null)
        {
            if (!panelByCollider.TryGetValue(struck, out direct))
                return Flagship && Flagship.Hit(match, struck, impact.point, force) ? 1 : 0;
            Panel panel = panels[direct];
            if (panel.state.broken || !panel.box.enabled || !panel.box.gameObject.activeInHierarchy) return 0;
            hits.Add(new Candidate { panel = direct, proximity = 1, along = 0, contact = impact.point });
            // Spread from the actual exposed face. Never extend a stopped shot
            // down its original ray into the next building.
            origin=impact.point;
            travel=0;
            query=new Bounds(origin,Vector3.one*radius*2);
        }
        if (surge)
        {
            foreach (int id in surgePanels)
            {
                var panel = panels[id];
                if (panel.state.broken) continue;
                float along = Mathf.Clamp(Vector3.Dot(panel.box.bounds.center-origin,direction),0,travel);
                Vector3 probe = origin + direction*along;
                hits.Add(new Candidate { panel=id, along=along, proximity=1f, contact=panel.Contact(probe) });
            }
        }
        else foreach (Sector sector in sectors)
        {
            if (!sector.bounds.Intersects(query)) continue;
            foreach (int id in sector.panels)
            {
                if (id==direct || (direct>=0 && secondaryImpact)) continue;
                Panel p=panels[id];
                if (p.state.broken || !p.box.enabled || !p.box.gameObject.activeInHierarchy) continue;
                Bounds bounds=p.box.bounds;
                if (!bounds.Intersects(query)) continue;
                if (footing.size.y > 0f && SupportsFlareCaster(p, footing)) continue;
                float along=Mathf.Clamp(Vector3.Dot(bounds.center-origin,direction),0,travel);
                Vector3 probe=origin+direction*along;
                Vector3 sample;
                if (demolition && kind == CityImpactKind.Jet)
                {
                    along = Mathf.Clamp(bounds.center.y - origin.y, 0f, CityFractureRules.JetColumnHeight);
                    sample = p.Contact(origin + Vector3.up * along);
                    // The cast marker sits 12 cm above the struck face. Include that face in the column.
                    if (sample.y < origin.y - .15f || sample.y > origin.y + CityFractureRules.JetColumnHeight ||
                        !CityFractureRules.IsInsideJetRadius(sample - origin)) continue;
                }
                else if (fallingRubble && (fieldPulse || direct>=0))
                {
                    Vector3 start = direct>=0 ? origin + impact.normal*.12f : origin;
                    Vector3 delta = p.Contact(start)-start;
                    float distance = delta.magnitude;
                    if (distance<.001f || distance>radius ||
                        !physics.Raycast(start,delta/distance,out var pulseHit,distance+.04f,1<<3,QueryTriggerInteraction.Ignore) ||
                        (!panelByCollider.TryGetValue(pulseHit.collider,out var exposed) || exposed!=id)) continue;
                    sample = pulseHit.point;
                }
                else if (travel>0 && p.box.Raycast(new Ray(origin,direction),out var surfaceHit,travel))
                    sample=surfaceHit.point;
                else
                    sample=p.Contact(probe);
                float proximity=CityFractureRules.Weight(kind,sample-origin,direction,travel,radius);
                if (proximity>0.001f) hits.Add(new Candidate {panel=id,proximity=proximity,along=along,contact=sample});
            }
        }
        hits.Sort();
        int count=surge ? hits.Count : Mathf.Min(hits.Count,implosion ? 48 : CityFractureRules.Budget(kind)),broken=0;
        bool placedFoothold=false;
        for (int i=0;i<count;i++)
        {
            Candidate hit=hits[i];
            Panel p=panels[hit.panel];
            float structuralForce=fallingRubble && !secondaryImpact ? force*1.35f : force;
            float damage=CityFractureRules.Damage(structuralForce/Mathf.Max(0.01f,tuning.hullResistance),hit.proximity);
            if (demolition && hit.proximity >= .18f) damage = Mathf.Max(1f, damage);
            float strain=p.state.strain+damage;

            bool keepMoltenRim=kind==CityImpactKind.Hollow && hit.proximity<0.18f;
            if (keepMoltenRim) strain=Mathf.Min(0.95f,strain);
            bool breaks=damage>=0.38f && strain>=1;
            Vector3 impulse=direction*force;
            if (fallingRubble)
                impulse=CityFractureRules.DebrisImpulse(kind,direction,hit.contact-origin,Vector3.zero,
                    Vector3.one,force,hit.proximity,hit.panel+serial).normalized*force;
            if (breaks && p.tower!=null && !damagedTowers.Contains(p.tower)) damagedTowers.Add(p.tower);
            bool glassFloor = fallingRubble && p.glassFloor;
            if (breaks && glassFloor)
            {
                match.CityPanels[hit.panel] = new CityPanelState { strain = 1f, changedAt = now,
                    broken = true, impulse = Vector3.down * force };
                broken++;
                continue;
            }
            int slot = breaks ? NextSlot(now, broken>0 && damagedTowers.Count>0 ? Mathf.Max(reserve,4) : reserve) : -1;
            // Carve the rest of a connected breach even when its physical pool
            // fills. Never evict a rider or a live barrage to create a splinter.
            bool facade=fallingRubble && !secondaryImpact && p.box.bounds.size.y>1.5f;
            breaks &= demolition || slot >= 0 || facade || (fallingRubble && broken>0);
            match.CityPanels[hit.panel]=new CityPanelState {strain=Mathf.Min(strain,breaks ? 1f : .95f),changedAt=now,broken=breaks,impulse=impulse};
            if (!breaks) continue;
            broken++;
            if (slot < 0)
            {
#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
                match.PublishFractureImpact(new CityFractureEvent
                {
                    ModuleID = hit.panel, ImpactPoint = hit.contact, ForceVector = impulse,
                    RandomSeed = hit.panel
                });
#endif
                continue;
            }
            if (force>=28 && kind!=CityImpactKind.Bullseye && (broken>=2 || kind==CityImpactKind.SoulBreak || kind==CityImpactKind.Hollow))
            {
                float minimum=Mathf.Min(tuning.shortestBlackout,tuning.longestBlackout);
                double until=now+Mathf.Lerp(minimum,Mathf.Max(tuning.shortestBlackout,tuning.longestBlackout),((p.sector*3+hit.panel)%4)/3f);
                if (!match.CityBlackouts.TryGetValue(p.sector,out double old) || until>old+0.4)
                    match.CityBlackouts[p.sector]=until;
            }
            Transform t=p.box.transform;
            Vector3 center=fallingRubble || p.box is MeshCollider ? hit.contact : t.TransformPoint(p.localBounds.center);

            Vector3 away=center-origin;
            Vector3 eject=kind switch
            {
                CityImpactKind.Attract => -away.normalized,
                CityImpactKind.Jet => (Vector3.ProjectOnPlane(away,Vector3.up).normalized + (away.y > 3 ? Vector3.down : Vector3.up) * .8f).normalized,
                CityImpactKind.Hollow => (direction+Vector3.ProjectOnPlane(away,direction).normalized*.3f).normalized,
                _ when shock => away.normalized,
                _ => (direction*.74f+away.normalized*.43f+Vector3.up*.12f).normalized
            };
            var scale=Vector3.Scale(t.lossyScale,p.localBounds.size);

            bool capture=telekinetic && fighter!=null && shieldCount<OrbitLimit;
            if (capture) shieldCount++;
            var state=new CityChunkState {
                origin=Vector3.Lerp(center,hit.contact,0.85f), velocity=eject*(Mathf.Clamp(force,12,80)*(0.22f+0.3f*hit.proximity)*tuning.ejectionSpeed),
                rotation=t.rotation, aim=direction, startedAt=now, seed=NextSeed(hit.panel,now), fighter=capture ? fighter : null,
                fighterId=capture ? fighter.id.GetValueOrDefault() : default,
                motion=capture ? CityChunkMotion.Shield : CityChunkMotion.Stasis,
                size=Vector3.Max(Vector3.one*.09f,Vector3.Min(Vector3.one*5f,scale*Mathf.Lerp(.48f,.21f,damage/2f)))
            };
#if !BOUNDARY_LEGACY_METROPOLIS
            state.impact=kind;
#endif
#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
            match.PublishFractureImpact(new CityFractureEvent
            {
                ModuleID = hit.panel,
                ImpactPoint = hit.contact,
                ForceVector = impulse,
                RandomSeed = state.seed
            });
#endif
            if (fallingRubble)
            {
                var dimensions=Vector3.Min(new Vector3(10,10,10),Vector3.Max(Vector3.one*.12f,
                    new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z))));
                Vector3 solidCenter=t.TransformPoint(p.localBounds.center);
                // Combined facade meshes can span several disconnected faces.
                // Cut around the struck one, not the empty middle of their bounds.
                if (p.vertices!=null) solidCenter=hit.contact;
                Vector3 localHit=Quaternion.Inverse(t.rotation)*(hit.contact-solidCenter);
                int splitSeed=state.seed ^ (int)(now*1000);
                int pieces=CityFractureRules.SplitPanel(cuts,dimensions,localHit,force*hit.proximity,splitSeed);
                for (int j=0;j<pieces;j++)
                {
                    // Leave room for struck neighbours and unsupported storeys before
                    // spending the entire pool on splinters from the first few cells.
                    int pieceSlot=j==0 ? slot : NextSlot(now,Mathf.Max(reserve,Mathf.Min(12,count-i-1)+(p.tower!=null ? 4 : 0)));
                    if (pieceSlot<0) break;
                    if (j>0)
                    {
                        state.seed=NextSeed(hit.panel,now);
                        state.motion=CityChunkMotion.Stasis;
                        state.fighter=null;
                        state.fighterId=default;
                    }
                    state.origin=solidCenter+t.rotation*cuts[j].center;
                    state.size=cuts[j].size*Mathf.Lerp(.79f,.97f,CityFractureRules.Noise(splitSeed,20+j));
                    if (p.tower!=null) state.size=CityFractureRules.PlateSize(state.size,state.seed);
                    // The exposed face receives the pressure wave first, even when
                    // a fragment's centre lies far to the side on a broad panel.
                    Vector3 wave=kind==CityImpactKind.Repel ? hit.contact-origin : state.origin-origin;
                    if (surge) wave=state.origin-(origin+direction*hit.along)+Vector3.up*.8f;
                    state.velocity=CityFractureRules.DebrisImpulse(surge ? CityImpactKind.Repel : kind,direction,wave,
                        state.origin-hit.contact,state.size,force*tuning.ejectionSpeed,hit.proximity,splitSeed+j);
                    match.CityChunks[pieceSlot]=state;
                }
                continue;
            }
            if (kind==CityImpactKind.Bullseye && !placedFoothold)
                placedFoothold=CityFractureRules.TryPeelFoothold(ref state,center,scale,t.rotation,origin,direction);
            match.CityChunks[slot]=state;
            if (damage>1.45f && scale.sqrMagnitude>6f && !capture && kind!=CityImpactKind.Bullseye)
            {
                int next=NextSlot(now, reserve);
                if (next>=0 && next!=slot)
                {
                    state.seed=(1+(++serial % 8192))*panels.Count+hit.panel;
                    Vector3 side=Vector3.Cross(eject,Mathf.Abs(eject.y)>.9f ? Vector3.right : Vector3.up);
                    state.origin+=side*state.size.magnitude*.24f;
                    state.velocity+=side*(force*.11f);
                    state.size*=.57f;
                    match.CityChunks[next]=state;

                }
            }
        }
        if (damagedTowers.Count>0) CollapseUnsupported(now,kind,reserve);
        // Hollow heats surviving faces around the core, including the edges of its exit.
        if (kind==CityImpactKind.Hollow)
        {
            int heated=0;
            for (int i=0;i<hits.Count && heated<16;i++)
            {
                var hit=hits[i];
                var p=panels[hit.panel];
                if (p.state.broken || hit.proximity>0.47f) continue;
                match.CityPanels[hit.panel]=new CityPanelState {changedAt=now,strain=Mathf.Max(0.5f,p.state.strain)};
                heated++;
            }

        }
        return broken;
    }

    private int NextSeed(int panel,double now)
    {
        // Retain the panel remainder for replay. Vary the starting generation
        // between rounds so repeating the first shot never repeats its cut.
        if (serial==0 && fallingRubble) serial=1+((int)(now*1000)&4095);
        return (1+(++serial%8192))*panels.Count+panel;
    }

    private void CollapseUnsupported(double now,CityImpactKind kind,int reserve)
    {
        unsupported.Clear();
        foreach (var tower in damagedTowers)
        {
            tower.MarkSupported();
            foreach (var cell in tower.cells)
                if (!cell.supported && !cell.state.broken) unsupported.Add(cell);
        }
        foreach (var cell in unsupported)
        {
            var t=cell.box.transform;
            var center=t.TransformPoint(cell.localBounds.center);
            int seed=NextSeed(cell.id,now);
            var fall=Quaternion.Euler(0,360*CityFractureRules.Noise(seed,21),0)*Vector3.forward*
                Mathf.Lerp(.6f,3.2f,CityFractureRules.Noise(seed,22))-Vector3.up*(2+4*CityFractureRules.Noise(seed,23));
            match.CityPanels[cell.id]=new CityPanelState { strain=1,broken=true,changedAt=now,impulse=fall };
#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
            match.PublishFractureImpact(new CityFractureEvent { ModuleID=cell.id,ImpactPoint=center,ForceVector=fall,RandomSeed=seed });
#endif
            int slot=NextSlot(now,reserve);
            if (slot<0) continue;
            var size=Vector3.Scale(cell.localBounds.size,t.lossyScale);
            var slab=new CityChunkState { origin=center,velocity=fall,rotation=t.rotation,startedAt=now,seed=seed,
                size=CityFractureRules.PlateSize(size,seed) };
#if !BOUNDARY_LEGACY_METROPOLIS
            slab.impact=kind;
#endif
            match.CityChunks[slot]=slab;
        }
    }

    private static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);

    private static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);

    private int NextSlot(double now, int reserve)
    {
        int cap=Mathf.Clamp(tuning.activePlatforms,1,CityFractureRules.ChunkCap);
        if (reserve > 0)
        {
            int free = 0;
            for (int i = 0; i < cap; i++)
                if (!chunks[i].enabled) free++;
            if (free <= reserve) return -1;
        }
        // Consume available slots before evicting a platform or an in-flight attack.
        for(int i=0;i<cap;i++)
        {
            int slot=(cursor+i)%cap;
            if (chunks[slot].enabled) continue;
            cursor=(slot+1)%cap;
            return slot;
        }
        for (int i=0;i<cap;i++)
        {
            int slot=(cursor+i)%cap;
            var chunk=chunks[slot];
            if (fallingRubble && chunk.modular && (slot<8 && chunk.walkable || now-chunk.spawnedAt<20f)) continue;
            float minimumAge=fallingRubble ? (chunk.walkable ? 20f : 1.2f) : CityFractureRules.BurstEnd;
            if (chunk.state.motion!=CityChunkMotion.Stasis || now-chunk.state.startedAt<minimumAge) continue;
            cursor=(slot+1)%cap;
            return slot;
        }
        return -1;
    }

    // Only a cast changes the replicated impulse. Between impacts every peer
    // samples the same ballistic arc and the server resolves wall contacts.
    internal void DisplaceLoose(CityImpactKind kind,Vector3 origin,Vector3 axis,float radius,float force,float travel=0)
    {
        var director=BoundaryMatchController.Instance;
        if (!ready || !fallingRubble || !director || !director.isServer || !director.isSpawned ||
            !Finite(origin) || !Finite(axis)) return;
        Bind(director);
        ImpulseLoose(kind,origin,axis.normalized,travel,radius,force,director.NetworkTime,null);
    }

    private void ImpulseLoose(CityImpactKind kind, Vector3 origin, Vector3 direction, float travel,
        float radius, float force, double now, BoundaryPlayerState fighter,
        double castTime=double.PositiveInfinity, Bounds footing=default)
    {
        var physics=gameObject.scene.GetPhysicsScene();
        bool flare=kind==CityImpactKind.Hollow;
        if (flare && fighter) footing=FlareFooting(fighter,direction);
        for (int i=0; i<CityFractureRules.ChunkCap; i++)
        {
            Chunk c=chunks[i];
            if (!c.enabled || c.state.motion!=CityChunkMotion.Stasis ||
                (!flare && i<8 && c.walkable && c.modular && c.state.velocity==Vector3.zero)) continue;
#if !BOUNDARY_LEGACY_METROPOLIS
            // The initial carve already kicked existing debris and ejected new
            // pieces. Only catch pieces entering the beam later, once per cast.
            if (flare && c.state.impact==kind && c.state.startedAt>=castTime) continue;
#endif
            if (flare && c.walkable && SupportsFlareCaster(c.collider, footing)) continue;
            var state=c.state;
            SampleChunk(state,now,out var position,out var pose);
            var delta=position-origin;
            Vector3 probe=origin+direction*Mathf.Clamp(Vector3.Dot(delta,direction),0,travel);
            Vector3 sample=flare ? c.collider.ClosestPoint(probe)-origin : delta;
            float weight=CityFractureRules.Weight(kind,sample,direction,travel,radius);
            if (weight<=.02f) continue;
            Vector3 path=position-probe;
            if (kind!=CityImpactKind.Jet && kind!=CityImpactKind.Hollow &&
                physics.Raycast(probe,path.normalized,out _,path.magnitude,1<<3,QueryTriggerInteraction.Ignore)) continue;
            Vector3 incoming=state.velocity==Vector3.zero ? Vector3.zero :
                state.velocity+RubbleGravity*Mathf.Max(0,(float)(now-state.startedAt));
            var kick=CityFractureRules.DebrisImpulse(kind,direction,delta,path,state.size,
                force*tuning.ejectionSpeed*weight,weight,state.seed^(int)(now*1000));
            state.origin=position;
            state.rotation=pose;
            state.velocity=Vector3.ClampMagnitude(incoming+kick,95f);
            state.startedAt=now;
#if !BOUNDARY_LEGACY_METROPOLIS
            state.impact=kind;
#endif
            if (fighter && (kind==CityImpactKind.Repel || kind==CityImpactKind.Jet || kind==CityImpactKind.Dwarf))
            {
                state.motion=CityChunkMotion.Barrage;
                state.fighter=fighter;
                state.fighterId=fighter ? fighter.id.GetValueOrDefault() : default;
            }
            match.CityChunks[i]=state;
        }
    }

    internal void BatChunks(BoundaryMatchController director, BoundaryPlayerState fighter,Vector3 from,Vector3 to)
    {
        if (!ready || !director || !director.isServer || !fighter) return;
        Bind(director);
        Vector3 delta=to-from;
        for (int i=0;i<chunks.Length;i++)
        {
            var c=chunks[i];
            if (!c.enabled || (c.state.motion==CityChunkMotion.Barrage && c.state.fighter==fighter)) continue;
            Vector3 near=from+Vector3.Project(c.body.position-from,delta);
            float t=Vector3.Dot(near-from,delta)/Mathf.Max(.0001f,delta.sqrMagnitude);
            if ((c.body.position-(from+delta*Mathf.Clamp01(t))).sqrMagnitude<=9f)
                Launch(i,director.NetworkTime,delta,1.3f,fighter, sliced:true);
        }
    }

    private int CaptureNearby(Vector3 origin,Vector3 aim,BoundaryPlayerState fighter,double now)
    {
        int count=0;
        foreach (var existing in chunks)
            if (existing.enabled && existing.state.motion==CityChunkMotion.Shield && existing.state.fighter==fighter) count++;
        for(int i=0;i<chunks.Length && count<OrbitLimit;i++)
        {
            var c=chunks[i];
            if (!c.enabled) continue;
            if (c.state.motion!=CityChunkMotion.Stasis || (c.body.position-origin).sqrMagnitude>14*14) continue;
            var state=c.state;
            state.fighter=fighter;
            state.fighterId=fighter.id.GetValueOrDefault();
            state.origin=c.body.position;
            state.aim=aim;
            state.motion=CityChunkMotion.Shield;
            state.startedAt=now;
            match.CityChunks[i]=state;
            count++;
        }
        return count;
    }

    internal void CollapseLoose(Vector3 center)
    {
        DisplaceLoose(CityImpactKind.Attract,center,Vector3.up,20f,54f);
    }

    private void Launch(int slot,double now,Vector3 direction,float strength=1f,BoundaryPlayerState attacker=null,bool sliced=false)
    {
        var c=chunks[slot];
        var state=c.state;
        if (IsWellChunk(state)) return;
        SampleChunk(state,now,out state.origin,out state.rotation);
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (sliced) state.impact = CityImpactKind.Slice;
#endif
        if (attacker) { state.fighter=attacker; state.fighterId=attacker.id.GetValueOrDefault(); }
        else if (fallingRubble && state.motion==CityChunkMotion.Shield) strength*=2;
        state.motion=CityChunkMotion.Barrage;
        state.startedAt=now;
        if (fallingRubble && sliced)
        {
            Vector3 momentum=c.state.motion==CityChunkMotion.Stasis && c.state.velocity!=Vector3.zero
                ? c.state.velocity + RubbleGravity*(float)(now-c.state.startedAt) : Vector3.zero;
            var cut=CityFractureRules.DebrisImpulse(CityImpactKind.Slice,direction.normalized,direction,
                state.origin-attacker.transform.position,state.size,105f,1f,state.seed^(int)(now*1000));
            state.velocity=Vector3.ClampMagnitude(momentum+cut*strength,100f);
        }
        else state.velocity=direction.normalized*tuning.barrageSpeed*strength;
        match.CityChunks[slot]=state;
    }

#if UNITY_EDITOR
    internal static bool MeasureEditorAllocations;
    internal static int EditorAllocationSamples;
    internal static long EditorPeakAllocationBytes;
    private static int editorAllocationFrame = -1;
    private static long editorFrameAllocationBytes;
#endif

    private void FixedUpdate()
    {
#if UNITY_EDITOR
        if (MeasureEditorAllocations)
        {
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            UpdateDebris();
            long bytes = System.GC.GetAllocatedBytesForCurrentThread() - before;
            int frame = Time.frameCount;
            if (editorAllocationFrame != frame || EditorAllocationSamples == 0)
            {
                editorAllocationFrame = frame;
                editorFrameAllocationBytes = 0;
            }
            editorFrameAllocationBytes += bytes;
            EditorPeakAllocationBytes = System.Math.Max(EditorPeakAllocationBytes, editorFrameAllocationBytes);
            EditorAllocationSamples++;
            return;
        }
#endif
        UpdateDebris();
    }

    private void UpdateDebris()
    {
        if (!ready || !BoundarySkyline.Enabled) return;
        var director=BoundaryMatchController.Instance;
        if (director==null || director.gameObject.scene!=gameObject.scene) return;
        Bind(director);
        double now=match.NetworkTime;
        for(int i=glowing.Count-1;i>=0;i--)
        {
            Panel p=panels[glowing[i]];
            double age=now-p.state.changedAt;
            if (age<(p.state.broken ? 0.12f : 0.28f)) continue;
            if (p.state.broken && p.skin!=null) p.skin.enabled=false;
            SetProp(p.skin,Molten,0);
            glowing.RemoveAt(i);
        }
        foreach (var mover in recoverAfterBreak)
        {
            if (!mover || !mover.rb || !mover.TryGetComponent<CapsuleCollider>(out var capsule)) continue;
            Vector3 offset=Vector3.zero;
            var bounds=capsule.bounds;
            int found=gameObject.scene.GetPhysicsScene().OverlapBox(bounds.center,bounds.extents,nearBreak,
                Quaternion.identity,1<<3,QueryTriggerInteraction.Ignore);
            for (int i=0;i<found;i++)
            {
                Collider wall=nearBreak[i];
                if (Physics.ComputePenetration(capsule,capsule.transform.position+offset,capsule.transform.rotation,
                    wall,wall.transform.position,wall.transform.rotation,out var normal,out float depth) && depth>.025f)
                    offset+=normal*(depth+.01f);
            }
            if (offset.sqrMagnitude>0) mover.rb.position+=offset;
        }
        recoverAfterBreak.Clear();
        effects?.UpdateShards();
        if (pendingOffcuts.Count>0 || offcuts[0]!=null) UpdateOffcuts(now);
        ExpireBlackouts(now);
        for(int i=0;i<chunks.Length;i++)
        {
            Chunk c=chunks[i];
            if (!c.enabled) continue;
            float lifetime=c.modular ? (c.walkable && i<8 ? float.PositiveInfinity : 20f) :
                fallingRubble && c.walkable ? CityFractureRules.ResidueSeconds : 13f;
            double age=now-(c.modular ? c.spawnedAt : c.state.startedAt);
            if (c.state.motion==CityChunkMotion.Stasis && age>lifetime-1)
            {
                float remaining=Mathf.Clamp01(lifetime-(float)age);
                c.root.transform.localScale=c.state.size*remaining;
                if (remaining<=0 && director.isServer) { match.CityChunks.Remove(i); continue; }
            }
            ResolveFighter(ref c.state);
            var state=c.state;
#if !BOUNDARY_LEGACY_METROPOLIS
            if (IsWellChunk(state))
            {
                StepWellChunk(i, c, state, now);
                continue;
            }
#endif
            if (director.isServer && state.motion==CityChunkMotion.Shield &&
                (state.fighter==null || now-state.startedAt>=ShieldLifetime))
            {
                Launch(i,now,state.aim);
                continue;
            }
            SampleChunk(state,now,out Vector3 p,out Quaternion angle);
            // Free every slot that falls into the void, including temporary rubble.
            if (director.isServer && fallingRubble &&
                state.motion == CityChunkMotion.Stasis && p.y < BoundarySkyline.HorizonY)
            {
                match.CityChunks.Remove(i);
                continue;
            }
            if (ColiseumMap.Selected && director.isServer && NetworkProjectilePhysics.SingularityAt(p, gameObject.scene, 5f))
            {
                match.CityChunks.Remove(i);
                continue;
            }
            if (director.isServer && fallingRubble && state.motion==CityChunkMotion.Stasis &&
                state.velocity==Vector3.zero && c.support && !c.support.enabled)
            {
                state.velocity=Vector3.down*.25f;
                state.startedAt=now;
                match.CityChunks[i]=state;
                continue;
            }
            if (effects!=null && (!director.isServer || state.motion!=CityChunkMotion.Barrage) &&
                (!fallingRubble || state.motion!=CityChunkMotion.Stasis) &&
                state.motion!=CityChunkMotion.Shield && now-state.startedAt<CityFractureRules.StasisEnd)
            {
                float speed=(p-c.previous).magnitude/Time.fixedDeltaTime;
                // Wall stops for barrages arrive through ApplyChunk. Loose slabs follow an
                // analytic path, so sample crossed colliders without adding physics impulses.
                int mask=state.motion==CityChunkMotion.Stasis ? Physics.DefaultRaycastLayers : Physics.DefaultRaycastLayers & ~(1<<3);
                if (speed>=3f && Physics.Linecast(c.previous,p,out var contact,mask,QueryTriggerInteraction.Ignore) &&
                    contact.collider!=c.collider && (state.motion==CityChunkMotion.Stasis ||
                    contact.collider.GetComponentInParent<BoundaryPlayerState>()))
                    effects.Contact(contact.point,speed,now,state.size,c.glass, fighter: state.motion == CityChunkMotion.Barrage);
            }
            if (fallingRubble && director.isServer && state.motion==CityChunkMotion.Stasis && state.velocity!=Vector3.zero &&
                gameObject.scene.GetPhysicsScene().Raycast(c.previous,(p-c.previous).normalized,out var landing,
                    (p-c.previous).magnitude,1<<3,QueryTriggerInteraction.Ignore))
            {
                Vector3 incoming=state.velocity+RubbleGravity*(float)(now-state.startedAt);
                if (Vector3.Dot(incoming,landing.normal)<0)
                {
                    RubbleContact(c, landing, incoming, now);
                    float bulk=Mathf.Clamp01(c.body.mass/300f);
                    Vector3 tangent=Vector3.ProjectOnPlane(incoming,landing.normal);
                    Vector3 rebound=tangent*Mathf.Lerp(.76f,.48f,bulk)-
                        Vector3.Project(incoming,landing.normal)*Mathf.Lerp(.42f,.18f,bulk);
                    bool settle=landing.normal.y>.55f && rebound.sqrMagnitude<12f;
                    c.support=settle ? landing.collider : null;
                    state.velocity=settle ? Vector3.zero : rebound;
                    state.rotation=settle ? RestingPose(state.size,landing.normal,state.seed) : angle;
                    Vector3 local=Quaternion.Inverse(state.rotation)*landing.normal;
                    float extent=Vector3.Dot(new Vector3(Mathf.Abs(local.x),Mathf.Abs(local.y),Mathf.Abs(local.z)),state.size)*.5f;
                    state.origin=landing.point+landing.normal*(extent+.015f);
                    state.startedAt=now;
                    match.CityChunks[i]=state;
                    continue;
                }
            }
            if (fallingRubble && c.walkable) UpdateRiderContact(c);
            if (!c.modular || state.motion!=CityChunkMotion.Stasis || state.velocity!=Vector3.zero ||
                now-state.startedAt<1)
            {
                c.body.MovePosition(p);
                c.body.MoveRotation(angle);
            }
            if (director.isServer && state.motion==CityChunkMotion.Barrage)
            {
                if (now-state.startedAt>=CityFractureRules.StasisEnd)
                {
                    if (fallingRubble)
                    {
                        state.origin=p;
                        state.rotation=angle;
                        state.velocity=state.velocity.normalized*ChunkSpeed(state,now)+Vector3.down*.1f;
                        state.startedAt=now;
                    }
                    state.motion=CityChunkMotion.Stasis;
                    state.fighter=null;
                    match.CityChunks[i]=state;
                }
                else CheckBarrageContact(i,state,c.previous,ref p,now);
            }
            c.previous=p;
        }
    }

#if !BOUNDARY_LEGACY_METROPOLIS
    internal void ImplodeStructure(Vector3 center,Vector3 direction)
    {
        if (!ready || !fallingRubble || !match || !match.isServer) return;
        ApplyStrikeWithReserve(CityImpactKind.Attract,center,direction,82f,null,0,false);
    }

    internal int CaptureGravityWell(BoundaryPlayerState caster, Vector3 center, double now)
    {
        var director = BoundaryMatchController.Instance;
        if (!ready || !director || !director.isServer || !caster) return 0;
        Bind(director);

        int captured = 0;
        foreach (var chunk in chunks)
            if (chunk.enabled && chunk.state.fighter == caster && chunk.state.motion == CityChunkMotion.Shield && IsWellChunk(chunk.state)) captured++;

        for (int i = 0; i < CityFractureRules.ChunkCap && captured < WellVolleyCount; i++)
        {
            var chunk = chunks[i];
            if (!chunk.enabled || chunk.state.motion != CityChunkMotion.Stasis ||
                (i < 8 && chunk.walkable && chunk.modular && chunk.state.velocity==Vector3.zero) ||
                (chunk.body.position - center).sqrMagnitude > WellPullRadius * WellPullRadius) continue;
            if (Physics.Linecast(center, chunk.body.position, CityShotAim.CoverMask, QueryTriggerInteraction.Ignore))
                continue;
            var state = chunk.state;
            SampleChunk(state, now, out state.origin, out state.rotation);
            HoldWellChunk(i, state, caster, center, now);
            captured++;
        }

        if (captured >= WellVolleyCount) return captured;
        int count = gameObject.scene.GetPhysicsScene().OverlapSphere(center, WellPullRadius, wellProps,
            Physics.DefaultRaycastLayers & ~CityShotAim.CoverMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count && captured < WellVolleyCount; i++)
        {
            var body = wellProps[i].attachedRigidbody;
            if (!body || body.isKinematic || body.GetComponentInParent<PlayerMovement>() ||
                body.GetComponentInParent<NetworkProjectilePhysics>() ||
                (body.TryGetComponent<BoundaryHazard>(out var hazard) && hazard.IsArenaMass) ||
                Physics.Linecast(center, body.position, CityShotAim.CoverMask, QueryTriggerInteraction.Ignore)) continue;
            int slot = FreeWellShard();
            if (slot < 0) break;
            var chunk = chunks[slot];
            chunk.wellProp = body;
            chunk.propVelocity = body.linearVelocity;
            chunk.propSpin = body.angularVelocity;
            chunk.propCollisions = body.detectCollisions;
            Vector3 size = Vector3.Max(Vector3.one * .23f, Vector3.Min(Vector3.one * 1.5f, wellProps[i].bounds.size));
            body.isKinematic = true;
            body.detectCollisions = false;
            HoldWellChunk(slot, NewWellShard(body.position, body.rotation, size), caster, center, now);
            captured++;
        }
        return captured;
    }

    private void HoldWellChunk(int slot, CityChunkState state, BoundaryPlayerState caster, Vector3 center, double now)
    {
        state.motion = CityChunkMotion.Shield;
        state.impact = CityImpactKind.Attract;
        state.fighter = caster;
        state.fighterId = caster.id.GetValueOrDefault();
        state.aim = Vector3.zero;
        state.velocity = center;
        state.startedAt = now;
        match.CityChunks[slot] = state;
    }

    private int FreeWellShard()
    {
        for (int i = CityFractureRules.ChunkCap; i < chunks.Length; i++)
            if (!chunks[i].enabled) return i;
        return -1;
    }

    private CityChunkState NewWellShard(Vector3 origin, Quaternion rotation, Vector3 size) => new()
    {
        origin = origin, rotation = rotation, size = size, seed = -++serial
    };

    internal void FireGravityWell(BoundaryPlayerState caster, CosmicFieldState well,
        Vector3 target, float damage, double now)
    {
        var director = BoundaryMatchController.Instance;
        if (!ready || !director || !director.isServer || !caster) return;
        Bind(director);
        int volley = 0;
        for (int i = 0; i < wellVolleys.Length; i++)
        {
            if (wellVolleys[i].caster == caster) { volley = i; break; }
            if (!wellVolleys[i].caster || now - wellVolleys[i].started >= GravityWellFlightSeconds) volley = i;
        }
        wellVolleys[volley] = new WellVolley
        {
            caster = caster,
            damage = damage, started = now
        };
        // Collapse the remaining exposed rubble once, without stealing an
        // orbit, killing a live attack or removing a settled support underfoot.
        var physics=gameObject.scene.GetPhysicsScene();
        for (int i=0;i<CityFractureRules.ChunkCap;i++)
        {
            var loose=chunks[i];
            if (!loose.enabled || loose.state.motion!=CityChunkMotion.Stasis ||
                (loose.walkable && loose.state.velocity==Vector3.zero)) continue;
            var offset=loose.body.position-well.first.point;
            if (offset.sqrMagnitude<=WellPullRadius*WellPullRadius &&
                !physics.Raycast(well.first.point,offset.normalized,out _,offset.magnitude,CityShotAim.CoverMask,
                    QueryTriggerInteraction.Ignore)) match.CityChunks.Remove(i);
        }
        int launched = 0;
        for (int i = 0; i < chunks.Length; i++)
        {
            var chunk = chunks[i];
            if (!chunk.enabled || chunk.state.motion != CityChunkMotion.Shield || chunk.state.fighter != caster ||
                !IsWellChunk(chunk.state)) continue;
            var state = chunk.state;
            SampleWellChunk(state, now, out state.origin, out state.rotation);
            LaunchWellShard(i, state, caster, well.velocity, target, now);
            launched++;
        }
        for (int i = launched; i < WellVolleyCount; i++)
        {
            int slot = FreeWellShard();
            if (slot < 0) break;
            float angle = i * 2.399963f;
            Vector3 offset = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle * 2f), Mathf.Sin(angle)) * .22f;
            var state = NewWellShard(well.first.point + offset, Quaternion.identity, new Vector3(.28f,.42f,.28f));
            LaunchWellShard(slot, state, caster, well.velocity, target, now);
        }
    }

    private void LaunchWellShard(int slot, CityChunkState state, BoundaryPlayerState caster,
        Vector3 fallback, Vector3 target, double now)
    {
        Vector3 delta = target - state.origin;
        state.motion = CityChunkMotion.Barrage;
        state.impact = CityImpactKind.Attract;
        state.fighter = caster;
        state.fighterId = caster.id.GetValueOrDefault();
        state.velocity = (delta.sqrMagnitude > .01f ? delta.normalized : fallback) * WellFlightSpeed(delta.magnitude);
        state.startedAt = now;
        match.CityChunks[slot] = state;
    }

    internal void BlastBeamDebris(Vector3 start, Vector3 end, Bounds footing, double castTime)
    {
        if (!ready || !match || !match.isServer) return;
        Vector3 beam=end-start;
        float length=beam.magnitude;
        if (length<.01f) return;
        ImpulseLoose(CityImpactKind.Hollow,start,beam/length,length,HollowAbility.BlastRadius,
            65f,match.NetworkTime,null,castTime,footing);
    }

    internal void ClearGravityWell(BoundaryPlayerState caster)
    {
        if (!ready || !match || !match.isServer || !caster) return;
        for (int i = 0; i < chunks.Length; i++)
            if (chunks[i].enabled && chunks[i].state.fighter == caster && IsWellChunk(chunks[i].state))
                match.CityChunks.Remove(i);
        for (int i = 0; i < wellVolleys.Length; i++)
            if (wellVolleys[i].caster == caster) wellVolleys[i] = default;
    }

    private static void SampleWellChunk(CityChunkState state, double now, out Vector3 position, out Quaternion rotation)
    {
        float age = Mathf.Max(0f, (float)(now - state.startedAt));
        if (state.motion == CityChunkMotion.Barrage)
        {
            position = state.origin + state.velocity * Mathf.Min(age, GravityWellFlightSeconds);
            rotation = Quaternion.AngleAxis(age * 440f, Vector3.up) * state.rotation;
            return;
        }
        float radius = Mathf.Lerp(2.5f,4.4f,CityFractureRules.Noise(state.seed,1));
        float angle = (state.seed % 1021) * 2.399963f + age * (4.5f + CityFractureRules.Noise(state.seed,2)*2f);
        Vector3 orbit = new Vector3(Mathf.Cos(angle), .45f * Mathf.Sin(2f * angle), Mathf.Sin(angle)) * radius;
        position = Vector3.Lerp(state.origin, state.velocity + orbit, Mathf.SmoothStep(0f, 1f, age * 2.8f));
        rotation = Quaternion.Euler(0f, -angle * Mathf.Rad2Deg, 14f);
    }

    private void StepWellChunk(int slot, Chunk chunk, CityChunkState state, double now)
    {
        if (match.isServer && (!state.fighter || !state.fighter.isSpawned))
        {
            match.CityChunks.Remove(slot);
            return;
        }
        SampleWellChunk(state, now, out Vector3 position, out Quaternion rotation);
        if (match.isServer && state.motion == CityChunkMotion.Barrage)
        {
            bool hit = WellBarrageContact(state, chunk.previous, ref position);
            if (hit || now >= state.startedAt + GravityWellFlightSeconds)
            {
                if (chunk.wellProp)
                {
                    chunk.wellProp.position = hit ? Vector3.Lerp(position, chunk.previous, .25f) : position;
                    chunk.propVelocity = hit ? Vector3.zero : state.velocity * .06f;
                }
                match.CityChunks.Remove(slot);
                return;
            }
        }
        chunk.body.MovePosition(position);
        chunk.body.MoveRotation(rotation);
        chunk.previous = position;
        if (chunk.wellProp)
        {
            chunk.wellProp.MovePosition(position);
            chunk.wellProp.MoveRotation(rotation);
        }
    }

    private bool WellBarrageContact(CityChunkState state, Vector3 from, ref Vector3 end)
    {
        Vector3 delta = end - from;
        float length = delta.magnitude;
        if (length < .0001f) return false;
        Vector3 direction = delta / length;
        var physics = gameObject.scene.GetPhysicsScene();
        float radius = Mathf.Clamp(Mathf.Max(state.size.x, Mathf.Max(state.size.y, state.size.z)) * .35f, .12f, .45f);
        bool wall = physics.SphereCast(from, radius, direction, out var cover, length,
            CityShotAim.CoverMask, QueryTriggerInteraction.Ignore) ||
            physics.Raycast(from, direction, out cover, length, CityShotAim.CoverMask, QueryTriggerInteraction.Ignore);
        float reach = wall ? cover.distance : length;
        for (int i = 0; i < wellVolleys.Length; i++)
        {
            ref var volley = ref wellVolleys[i];
            if (!volley.caster || volley.caster != state.fighter || volley.started != state.startedAt) continue;
            // All four shards share the first cover plane, even after the
            // first contact removes its collider during this same simulation tick.
            if (volley.struckCover)
            {
                float approach=-Vector3.Dot(direction,volley.coverNormal);
                float gap=Vector3.Dot(from-volley.coverPoint,volley.coverNormal);
                if (approach>.001f && gap<=approach*reach)
                {
                    reach=Mathf.Max(0,gap/approach);
                    wall=true;
                }
            }
            var fighters = BoundaryPlayerState.Fighters;
            BoundaryPlayerState victim = null;
            int count = physics.SphereCast(from, radius, direction, wellContacts, reach,
                Physics.DefaultRaycastLayers & ~CityShotAim.CoverMask, QueryTriggerInteraction.Ignore);
            for (int index = 0; index < fighters.Count; index++)
            {
                var candidate = fighters[index];
                if (!volley.caster.IsOpponent(candidate)) continue;
                var body = candidate.RiderCollider;
                if (body && body.enabled && (body.ClosestPoint(from) - from).sqrMagnitude < radius * radius &&
                    CityShotAim.HasExposure(physics, from, body.bounds.center))
                {
                    reach = 0;
                    victim = candidate;
                    break;
                }
                for (int hit = 0; hit < count; hit++)
                {
                    var contact = wellContacts[hit];
                    if (contact.distance >= reach || !contact.collider.transform.IsChildOf(candidate.transform)) continue;
                    reach = contact.distance;
                    victim = candidate;
                }
            }
            if (victim)
            {
                end = from + direction * reach;
                effects?.Contact(end, WellShardSpeed, match.NetworkTime, state.size, fighter: true);
                // Two opposing seats may intercept different shards. Each takes
                // damage at most once per volley, even if multiple shards overlap.
                int bit = 1 << Mathf.Abs(victim.Seat);
                if ((volley.hitMask & bit) == 0 && !ShieldBlocks(victim, from) &&
                    victim.ServerTryApplyCityHit(volley.caster, volley.damage, direction, AbilityId.AttractThrow))
                {
                    volley.hitMask |= bit;
                    Vector3 impulse = direction * Mathf.Lerp(7.5f,18f,Mathf.InverseLerp(18f,65f,volley.damage));
                    victim.RecordOverthrowDisplacement(volley.caster,impulse);
                    victim.ServerPushOwner(impulse);
                }
                return true;
            }
            if (wall && !volley.struckCover)
            {
                if (cover.collider && panelByCollider.TryGetValue(cover.collider, out int index))
                {
                    var surface = panels[index];
                    effects?.Contact(cover.point, WellShardSpeed, match.NetworkTime, state.size,
                        surface.IsGlass, (ColiseumFinish)surface.palette);
                }
                volley.struckCover=true;
                volley.coverPoint=from+direction*reach;
                volley.coverNormal=-direction;
                ImplodeStructure(volley.coverPoint-direction*.12f,direction);
            }
            break;
        }
        if (wall) end = from + direction * reach;
        return wall;
    }
#endif

    private static Quaternion RestingPose(Vector3 size,Vector3 normal,int seed)
    {
        Vector3 thin=size.y<=size.x && size.y<=size.z ? Vector3.up : size.x<size.z ? Vector3.right : Vector3.forward;
        return Quaternion.AngleAxis(seed%360,normal)*Quaternion.FromToRotation(thin,normal);
    }

    private static float ChunkSpeed(CityChunkState state,double now)
    {
        float age=Mathf.Clamp((float)(now-state.startedAt),0,CityFractureRules.StasisEnd);
        float start=Mathf.Max(0,age-Time.fixedDeltaTime);
        if (age<=start) return state.velocity.magnitude;
        return state.velocity.magnitude*(CityFractureRules.TravelIntegral(age)-CityFractureRules.TravelIntegral(start))/(age-start);
    }

    private void CheckBarrageContact(int slot,CityChunkState state,Vector3 previous,ref Vector3 next,double now)
    {
        Vector3 path=next-previous;
        float length=path.magnitude;
        if (length<0.0001f) return;
        Vector3 direction=path/length;
        bool blocked=Physics.Raycast(previous,direction,out var wall,length,1<<3,QueryTriggerInteraction.Ignore);
        var fighter=state.fighter;
        float reach = blocked ? wall.distance : length;
        var fighters = BoundaryPlayerState.Fighters;
        BoundaryPlayerState victim = null;
        for (int i = 0; fighter && i < fighters.Count; i++)
        {
            var candidate = fighters[i];
            if (!fighter.IsOpponent(candidate)) continue;
            Vector3 offset = candidate.transform.position - previous;
            float projected = Mathf.Clamp(Vector3.Dot(offset, direction), 0, length);
            if (projected > reach || (direction * projected - offset).sqrMagnitude > 2.1f * 2.1f) continue;
            victim = candidate;
            reach = projected;
        }
        if (victim)
        {
            effects?.Contact(previous + direction * reach, length / Time.fixedDeltaTime, now, state.size, fighter: true);
            match.CityChunks.Remove(slot);
            if (ShieldBlocks(victim, previous) ||
                (lastBarrageDamage.TryGetValue(fighter, out double last) && now - last < 0.3f)) return;
            lastBarrageDamage[fighter] = now;
            victim.ServerTryApplyCityHit(fighter, 12f, direction);
            return;
        }
        if (!blocked) return;
        RubbleContact(chunks[slot], wall, path / Time.fixedDeltaTime, now);
        // A failed barrage still tears a chip from the hull it actually struck.
        Strike(match,CityImpactKind.Slam,wall.point,direction,Mathf.Min(48f,length/Time.fixedDeltaTime),fighter,0,
            secondaryImpact: true);
        state.motion=CityChunkMotion.Stasis;
        state.fighter=null;
        state.origin=wall.point+wall.normal*(Mathf.Max(state.size.x,state.size.z)*0.5f+0.08f);
        state.velocity=Vector3.zero;
        state.rotation=Quaternion.Euler(0,state.seed%360,0);
        state.startedAt=now-CityFractureRules.StasisEnd;
        match.CityChunks[slot]=state;
    }
#endif
}
