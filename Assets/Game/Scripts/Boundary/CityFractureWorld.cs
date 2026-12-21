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
        internal int disabledRailMask;
        internal BoxCollider[] deckSegments;
        internal void SetSolid(bool enabled, ColiseumSurfaceBatches batches)
        {
            box.enabled = enabled;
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
        internal bool IsGlass => palette == (int)ColiseumFinish.Glass || box.name == "Atrium glass cell" || box.name == "Solid Glass";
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
        internal MeshFilter mesh;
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
    private readonly List<int> glowing=new();
    // Broad pulses and secondary debris impacts leave space for one authored direct hit.
    private const int DirectImpactReserve = 12;
    private Chunk[] chunks=new Chunk[CityFractureRules.ChunkCap];
    private const int WellVolleyCount = 4;
    internal const float GravityWellFlightSeconds = 1.2f;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    private const float WellPullRadius = 14f, WellShardSpeed = 105f;
    private readonly Collider[] wellProps = new Collider[32];
    private readonly RaycastHit[] wellContacts = new RaycastHit[32];
    private readonly WellVolley[] wellVolleys = new WellVolley[2];

    private struct WellVolley
    {
        internal BoundaryPlayerState caster, victim;
        internal Collider victimCollider;
        internal float damage;
        internal bool hit;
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
    private BoundaryPlayerState cyanRider, orangeRider;
    private Collider cyanCapsule, orangeCapsule;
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
        var surface=new Panel {tile=panel.GetComponent<ModularCityTile>(),sector=sector,box=panel,palette=palette,localBounds=localBounds,skin=skin,overlay=overlay,visibleAtRest=skin!=null && skin.enabled};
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
        for (int i=0;i<panels.Count;i++)
            if (panels[i].box==surface || (surface && surface.transform.parent==panels[i].box.transform && panels[i].deckSegments!=null)) { index = 6+CityFractureRules.ChunkCap+i; return true; }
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
        state.motion=CityChunkMotion.Stasis;
        state.origin=chunk.body.position;
        state.startedAt=match.NetworkTime;
        state.velocity=Vector3.ClampMagnitude((target-state.origin)/CityFractureRules.TravelIntegral(CityFractureRules.StasisEnd),100f);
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
        if (fallingRubble) chunks = new Chunk[CityFractureRules.ChunkCap + 2 * WellVolleyCount];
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
            if (kineticShard)
            {
                var shard = chunks[i];
                effects.StyleWellShard(shard.mesh, shard.skin, i, new Vector3(.28f,.42f,.28f));
                ((MeshCollider)col).sharedMesh = shard.mesh.sharedMesh;
            }
        }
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
        }
        glowing.Clear();
    }

#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
    internal void PresentFractureImpact(CityFractureEvent impact, double now)
    {
        if ((uint)impact.ModuleID >= panels.Count) return;
        effects?.Burst(impact.ImpactPoint, impact.ForceVector, now,
            CityFractureEffects.Cue.Shatter, impact.BurstRotation, glass: panels[impact.ModuleID].IsGlass);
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
            state.impulse, now, CityFractureEffects.Cue.Shatter, glass: true);
#else
        if (flash && state.broken) effects?.Burst(p.box.transform.TransformPoint(p.localBounds.center),state.impulse,now,CityFractureEffects.Cue.Shatter, glass: p.IsGlass);
#endif
        if (p.skin==null) return;
        p.skin.enabled=p.visibleAtRest && (!state.broken || flash);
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
        CityFractureRules.Pose(state,now,Carrier(state),out position,out rotation);
        if (!fallingRubble || state.motion!=CityChunkMotion.Stasis) return;
        float t=Mathf.Max(0,(float)(now-state.startedAt));
        if (state.velocity==Vector3.zero)
        {
            position=state.origin;
            rotation=state.rotation;
            return;
        }
        position=state.origin+state.velocity*t+RubbleGravity*(.5f*t*t);
        Vector3 axis=Vector3.Cross(state.velocity,state.rotation*new Vector3(.41f,.76f,-.49f));
        float spin=(state.seed%2==0 ? 1 : -1)*Mathf.Min(450f,18f*state.velocity.magnitude);
        rotation=Quaternion.AngleAxis(t*spin,axis)*state.rotation;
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
        // An authoritative wall hit replaces a barrage with a stationary slab at the contact.
        if (live && chunk.enabled && chunk.state.motion==CityChunkMotion.Barrage &&
            state.motion==CityChunkMotion.Stasis && state.seed==chunk.state.seed && state.velocity==Vector3.zero)
            effects?.Contact(state.origin,ChunkSpeed(chunk.state,state.startedAt+CityFractureRules.StasisEnd),now);
        if (live && fallingRubble && chunk.enabled && chunk.state.seed==state.seed &&
            chunk.state.motion==CityChunkMotion.Stasis && state.motion==CityChunkMotion.Stasis &&
            chunk.state.velocity!=Vector3.zero && !match.isServer && now-state.startedAt<.35)
        {
            float age=(float)(state.startedAt-chunk.state.startedAt);
            effects?.Contact(state.origin,(chunk.state.velocity+RubbleGravity*age).magnitude,now);
        }
        bool newPiece=!chunk.enabled || chunk.state.seed!=state.seed;
        chunk.enabled=true;
        ResolveFighter(ref state);
        // The panel index and pool generation share the existing deterministic seed.
        if (newPiece && panels.Count>0 && state.seed>=panels.Count)
        {
            var panel=panels[state.seed%panels.Count];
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
                if (fallingRubble && panel.tile)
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
        bool releasedOrbit = live && !newPiece && chunk.state.motion == CityChunkMotion.Shield &&
            state.motion == CityChunkMotion.Barrage;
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
        if (live && !IsWellChunk(state) && now-state.startedAt<CityFractureRules.BurstEnd &&
            (newPiece || state.motion!=CityChunkMotion.Stasis))
            effects?.Burst(state.origin, state.velocity, now, releasedOrbit
                ? CityFractureEffects.Cue.OrbitRelease : CityFractureEffects.Cue.Scatter,
                sliced: IsSliceImpact(state));
    }

    private void UpdateRiderContact(Chunk chunk)
    {
        if (!cyanRider || !orangeRider || !cyanRider.isSpawned || !orangeRider.isSpawned)
        {
            if (!BoundaryPlayerState.TryGetMatchPair(gameObject.scene,out cyanRider,out orangeRider)) return;
            cyanCapsule=cyanRider.GetComponent<Collider>();
            orangeCapsule=orangeRider.GetComponent<Collider>();
        }
        TopContact(cyanCapsule);
        TopContact(orangeCapsule);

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

    private int ApplyStrikeWithReserve(CityImpactKind kind, Vector3 origin, Vector3 direction, float force,
        BoundaryPlayerState fighter, float requestedTravel, bool secondaryImpact)
    {
        int reserve = fallingRubble && (secondaryImpact || kind == CityImpactKind.Attract) ? DirectImpactReserve : 0;
        float maxTravel=CityFractureRules.Reach(kind);
        float travel=requestedTravel<0 ? maxTravel : Mathf.Clamp(requestedTravel,0,maxTravel);
        if (!fallingRubble && force>=24) BoundarySkyline.ServerStrikeBridges(match,kind,origin,direction,travel,force);
        float radius=CityFractureRules.Radius(kind);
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
        if (shock)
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
        Collider struck = null;
        RaycastHit impact = default;
        bool fieldPulse = kind==CityImpactKind.Attract || kind==CityImpactKind.Repel || kind==CityImpactKind.Dwarf;
        var physics = gameObject.scene.GetPhysicsScene();
        bool demolition = fallingRubble && (kind == CityImpactKind.Jet || kind == CityImpactKind.Hollow);
        if (fallingRubble && !fieldPulse)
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
        if (struck != null)
        {
            if (!panelByCollider.TryGetValue(struck, out int panelId))
                return Flagship && Flagship.Hit(match, struck, impact.point, force) ? 1 : 0;
            Panel panel = panels[panelId];
            if (panel.state.broken || !panel.box.enabled || !panel.box.gameObject.activeInHierarchy) return 0;
            float proximity = CityFractureRules.Weight(kind, impact.point - origin, direction, travel);
            if (proximity > .001f)
                hits.Add(new Candidate { panel = panelId, proximity = proximity, along = impact.distance, contact = impact.point });
        }
        else
        foreach (Sector sector in sectors)
        {
            if (!sector.bounds.Intersects(query)) continue;
            foreach (int id in sector.panels)
            {
                Panel p=panels[id];
                if (p.state.broken || !p.box.enabled || !p.box.gameObject.activeInHierarchy) continue;
                Bounds bounds=p.box.bounds;
                if (!bounds.Intersects(query)) continue;
                float along=Mathf.Clamp(Vector3.Dot(bounds.center-origin,direction),0,travel);
                Vector3 probe=origin+direction*along;
                Vector3 sample;
                if (demolition && kind == CityImpactKind.Jet)
                {
                    along = Mathf.Clamp(bounds.center.y - origin.y, 0f, CityFractureRules.JetColumnHeight);
                    sample = p.Contact(origin + Vector3.up * along);
                    if (sample.y < origin.y - .1f || sample.y > origin.y + CityFractureRules.JetColumnHeight ||
                        !CityFractureRules.IsInsideJetRadius(sample - origin)) continue;
                }
                else if (fallingRubble && fieldPulse)
                {
                    Vector3 delta = p.Contact(origin)-origin;
                    float distance = delta.magnitude;
                    if (distance<.001f || distance>radius ||
                        !physics.Raycast(origin,delta/distance,out var pulseHit,distance+.04f,1<<3,QueryTriggerInteraction.Ignore) ||
                        (pulseHit.collider!=p.box && pulseHit.collider.transform.parent!=p.box.transform)) continue;
                    sample = pulseHit.point;
                }
                else if (travel>0 && p.box.Raycast(new Ray(origin,direction),out var surfaceHit,travel))
                    sample=surfaceHit.point;
                else
                    sample=p.Contact(probe);
                float proximity=CityFractureRules.Weight(kind,sample-origin,direction,travel);
                if (proximity>0.001f) hits.Add(new Candidate {panel=id,proximity=proximity,along=along,contact=sample});
            }
        }
        hits.Sort();
        int count=Mathf.Min(hits.Count,CityFractureRules.Budget(kind)),broken=0;
        bool placedFoothold=false;
        int residueSlot=-1;
        for (int i=0;i<count;i++)
        {
            Candidate hit=hits[i];
            Panel p=panels[hit.panel];
            float damage=CityFractureRules.Damage(force/Mathf.Max(0.01f,tuning.hullResistance),hit.proximity);
            if (demolition && hit.proximity >= .18f) damage = Mathf.Max(1f, damage);
            float strain=p.state.strain+damage;

            bool keepMoltenRim=kind==CityImpactKind.Hollow && hit.proximity<0.18f;
            if (keepMoltenRim) strain=Mathf.Min(0.95f,strain);
            bool breaks=damage>=0.38f && strain>=1;
            bool glassFloor = fallingRubble && p.glassFloor;
            if (breaks && glassFloor)
            {
                match.CityPanels[hit.panel] = new CityPanelState { strain = 1f, changedAt = now,
                    broken = true, impulse = Vector3.down * force };
                broken++;
                continue;
            }
            bool emitChunks = breaks;
            if (breaks && fallingRubble && p.tile)
            {
                int free = 0;
                int cap = Mathf.Clamp(tuning.activePlatforms,1,CityFractureRules.ChunkCap);
                for (int j=0; j<cap; j++) if (!chunks[j].enabled) free++;
                emitChunks = free >= p.tile.fragments.Length + reserve;
            }
            int slot = emitChunks ? NextSlot(now, reserve) : -1;
            // Once the physical debris pool fills, keep carving with visual shards only.
            breaks &= demolition || slot >= 0;
            match.CityPanels[hit.panel]=new CityPanelState {strain=Mathf.Min(strain,breaks ? 1f : .95f),changedAt=now,broken=breaks,impulse=direction*force};
            if (!breaks) continue;
            broken++;
            if (slot < 0)
            {
#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
                match.PublishFractureImpact(new CityFractureEvent
                {
                    ModuleID = hit.panel, ImpactPoint = hit.contact, ForceVector = direction * force,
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
                rotation=t.rotation, aim=direction, startedAt=now, seed=(1+(++serial % 8192))*panels.Count+hit.panel, fighter=capture ? fighter : null,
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
                ForceVector = direction * force,
                RandomSeed = state.seed
            });
#endif
            if (fallingRubble)
            {
                state.size = Vector3.Min(Vector3.one * 7.5f,scale * .72f);
                for (int axis=0; axis<3; axis++) if (scale[axis]<.05f) state.size[axis]=.27f;
                // An architectural slab receives the same impulse across far more mass.
                // Keep hero fragments close enough to become part of the broken structure.
                float bulk=state.size.x*state.size.y*state.size.z;
                state.velocity*=Mathf.Lerp(.68f,.23f,Mathf.Clamp01(bulk/7f));
                if (demolition) state.velocity *= 1.45f;
                if (kind != CityImpactKind.Attract && !(kind == CityImpactKind.Jet && away.y > 3))
                    state.velocity += Vector3.up * Mathf.Lerp(4,9,hit.proximity);
            }
            if (kind==CityImpactKind.Bullseye && !placedFoothold)
                placedFoothold=CityFractureRules.TryPeelFoothold(ref state,center,scale,t.rotation,origin,direction);
            if (fallingRubble && p.tile)
            {
                int countPieces = p.tile.fragments.Length;
                int firstGeneration = state.seed / panels.Count;
                for (int j=0; j<countPieces; j++)
                {
                    int pieceSlot = j==0 ? slot : NextSlot(now, reserve);
                    if (pieceSlot<0) break;
                    int generation = j==0 ? firstGeneration : 1+(++serial % 8192);
                    int piece = generation % countPieces;
                    state.seed = generation*panels.Count + hit.panel;
                    state.size = Vector3.Scale(scale,p.tile.spans[piece]);
                    state.origin = t.TransformPoint(p.tile.centers[piece]);
                    Vector3 scatter = (state.origin-hit.contact).normalized;
                    float speed = Mathf.Clamp(force * .23f, 2, 18);
                    if (demolition) speed *= 1.45f;
                    state.velocity = (eject + scatter*.35f + Vector3.up*.2f) * speed;
                    if (j>0 && capture) { state.motion=CityChunkMotion.Stasis; state.fighter=null; state.fighterId=default; }
                    match.CityChunks[pieceSlot] = state;
                }
                continue;
            }
            match.CityChunks[slot]=state;
            if(fallingRubble && kind==CityImpactKind.Hollow && damage>1.45f && residueSlot<0 &&
                CityFractureRules.SupportsFighter(state.size)) residueSlot=slot;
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
                    if (fallingRubble)
                    {
                        int splinter=NextSlot(now, reserve);
                        if (splinter>=0)
                        {
                            state.seed=(1+(++serial % 8192))*panels.Count+hit.panel;
                            state.size=Vector3.Scale(state.size,new Vector3(.28f,.48f,.74f));
                            state.velocity=state.velocity*1.32f-side*(force*.22f);
                            match.CityChunks[splinter]=state;
                        }
                    }
                }
            }
        }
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
        // Heavy cut faces topple onto the nearest surviving footing. Other pieces
        // keep their direct launch impulses. Resolve after every cut in the burst
        // so a landing surface removed by the same beam cannot be selected.
        if(residueSlot>=0 && match.CityChunks.TryGetValue(residueSlot,out var residue))
        {
            Vector3 bias=Vector3.ProjectOnPlane(residue.velocity,Vector3.up).normalized;
            float best=float.PositiveInfinity;
            Vector3 destination=default;
            for(int ring=0;ring<4;ring++)
            for(int j=0;j<(ring==0 ? 1 : 12);j++)
            {
                Vector3 dir=Quaternion.Euler(0,j*30,0)*Vector3.forward;
                Vector3 probe=residue.origin+dir*(ring*3.5f)+Vector3.up;
                if(!Physics.Raycast(probe,Vector3.down,out var support,28,1<<3,QueryTriggerInteraction.Ignore) ||
                    support.normal.y<.70f || !StarMatchState.InArena(support.point+Vector3.up)) continue;
                if (Vector3.Dot(support.point-residue.origin,bias)<.2f) continue;
                float cost=Vector3.Distance(residue.origin,support.point)-Vector3.Dot(dir,bias)*1.5f;
                if(cost>=best) continue;
                best=cost;
                destination=support.point+Vector3.up*.15f;
            }
            if(!float.IsInfinity(best))
            {
                const float flight=.95f;
                residue.velocity=(destination-residue.origin)/flight-RubbleGravity*(flight*.5f);
                match.CityChunks[residueSlot]=residue;
            }
        }
        return broken;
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
            if (chunk.state.motion!=CityChunkMotion.Stasis || now-chunk.state.startedAt<(fallingRubble && chunk.walkable ? 20f : CityFractureRules.BurstEnd)) continue;
            cursor=(slot+1)%cap;
            return slot;
        }
        return -1;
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
            if ((c.body.position-(from+delta*Mathf.Clamp01(t))).sqrMagnitude<=4f)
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
        if (!match || !match.isServer) return;
        for (int i=0;i<chunks.Length;i++)
        {
            var chunk=chunks[i];
            var delta=center-chunk.body.position;
            if (!chunk.enabled || chunk.state.motion!=CityChunkMotion.Stasis || delta.sqrMagnitude>=196f) continue;
            var state=chunk.state;
            state.origin=chunk.body.position;
            state.velocity=delta*.8f;
            state.startedAt=match.NetworkTime;
            match.CityChunks[i]=state;
        }
    }

    private static bool IsSliceImpact(CityChunkState state)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        return state.impact == CityImpactKind.Slice;
#else
        return false;
#endif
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
        state.velocity=direction.normalized*tuning.barrageSpeed*strength;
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
            if (ColiseumMap.Selected && director.isServer && NetworkProjectilePhysics.SingularityAt(p, gameObject.scene))
            {
                match.CityChunks.Remove(i);
                continue;
            }
            if (effects!=null && state.motion!=CityChunkMotion.Shield && now-state.startedAt<CityFractureRules.StasisEnd)
            {
                float speed=(p-c.previous).magnitude/Time.fixedDeltaTime;
                // Wall stops for barrages arrive through ApplyChunk. Loose slabs follow an
                // analytic path, so sample crossed colliders without adding physics impulses.
                int mask=state.motion==CityChunkMotion.Stasis ? Physics.DefaultRaycastLayers : Physics.DefaultRaycastLayers & ~(1<<3);
                if (speed>=3f && Physics.Linecast(c.previous,p,out var contact,mask,QueryTriggerInteraction.Ignore) &&
                    contact.collider!=c.collider && (state.motion==CityChunkMotion.Stasis ||
                    contact.collider.GetComponentInParent<BoundaryPlayerState>()))
                    effects.Contact(contact.point,speed,now);
            }
            if (fallingRubble && director.isServer && state.motion==CityChunkMotion.Stasis && state.velocity!=Vector3.zero &&
                Physics.Linecast(c.previous,p,out var landing,1<<3,QueryTriggerInteraction.Ignore))
            {
                Vector3 incoming=state.velocity+RubbleGravity*(float)(now-state.startedAt);
                if (Vector3.Dot(incoming,landing.normal)<0)
                {
                    effects?.Contact(landing.point,incoming.magnitude,now);
                    float bulk=Mathf.Clamp01(c.body.mass/300f);
                    Vector3 tangent=Vector3.ProjectOnPlane(incoming,landing.normal);
                    Vector3 rebound=tangent*Mathf.Lerp(.76f,.48f,bulk)-
                        Vector3.Project(incoming,landing.normal)*Mathf.Lerp(.42f,.18f,bulk);
                    bool settle=landing.normal.y>.45f && rebound.sqrMagnitude<12f;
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
    internal void CaptureGravityWell(BoundaryPlayerState caster, Vector3 center, double now)
    {
        var director = BoundaryMatchController.Instance;
        if (!ready || !director || !director.isServer || !caster) return;
        Bind(director);

        int captured = 0;
        foreach (var chunk in chunks)
            if (chunk.enabled && chunk.state.fighter == caster && IsWellChunk(chunk.state)) captured++;

        for (int i = 0; i < CityFractureRules.ChunkCap && captured < WellVolleyCount; i++)
        {
            var chunk = chunks[i];
            if (!chunk.enabled || chunk.state.motion != CityChunkMotion.Stasis ||
                (i < 8 && chunk.walkable && chunk.modular) ||
                (chunk.body.position - center).sqrMagnitude > WellPullRadius * WellPullRadius) continue;
            if (Physics.Linecast(center, chunk.body.position, CityShotAim.CoverMask, QueryTriggerInteraction.Ignore))
                continue;
            var state = chunk.state;
            SampleChunk(state, now, out state.origin, out state.rotation);
            HoldWellChunk(i, state, caster, center, now);
            captured++;
        }

        if (captured >= WellVolleyCount) return;
        int count = gameObject.scene.GetPhysicsScene().OverlapSphere(center, WellPullRadius, wellProps,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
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

    internal void FireGravityWell(BoundaryPlayerState caster, BoundaryPlayerState victim, CosmicFieldState well,
        Vector3 target, float damage, double now)
    {
        var director = BoundaryMatchController.Instance;
        if (!ready || !director || !director.isServer || !caster) return;
        Bind(director);
        int volley = wellVolleys[0].caster == caster || !wellVolleys[0].caster ||
            now - wellVolleys[0].started >= GravityWellFlightSeconds ? 0 : 1;
        wellVolleys[volley] = new WellVolley
        {
            caster = caster, victim = victim, victimCollider = victim ? victim.GetComponent<CapsuleCollider>() : null,
            damage = damage, started = now
        };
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
        state.velocity = (delta.sqrMagnitude > .01f ? delta.normalized : fallback) * WellShardSpeed;
        state.startedAt = now;
        match.CityChunks[slot] = state;
    }

    internal void VaporizeBeamDebris(Vector3 start, Vector3 end)
    {
        if (!ready || !match || !match.isServer) return;
        Vector3 beam = end - start;
        float length = beam.magnitude;
        if (length < .01f) return;
        Ray ray = new Ray(start, beam / length);
        for (int i = 0; i < chunks.Length; i++)
        {
            var chunk = chunks[i];
            if (!chunk.enabled) continue;
            Bounds bounds = chunk.collider.bounds;
            bounds.Expand(2f * HollowAbility.BlastRadius);
            if (bounds.Contains(start) || (bounds.IntersectRay(ray, out float distance) && distance <= length))
                match.CityChunks.Remove(i);
        }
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
        float charge = state.fighter && state.fighter.TryGetComponent<PlayerAbilities>(out var kit) &&
            kit.TryGetGravityWell(out var well) ? PlayerAbilities.GravityWellChargeProgress(well, now) : 0f;
        float radius = Mathf.Lerp(1.85f, .14f, Mathf.SmoothStep(0f, 1f, charge));
        float angle = (state.seed % 1021) * 2.399963f + age * 5.5f + charge * 3f;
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
                if (hit) effects?.Contact(position, WellShardSpeed, now);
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
            if (volley.caster != state.fighter || volley.started != state.startedAt || !volley.victim) continue;
            bool hitVictim = volley.victimCollider && volley.victimCollider.enabled &&
                (volley.victimCollider.ClosestPoint(from) - from).sqrMagnitude < radius * radius &&
                CityShotAim.HasExposure(physics, from, volley.victimCollider.bounds.center);
            if (hitVictim) reach = 0f;
            else
            {
                int count = physics.SphereCast(from, radius, direction, wellContacts, reach,
                    Physics.DefaultRaycastLayers & ~CityShotAim.CoverMask, QueryTriggerInteraction.Ignore);
                for (int hit = 0; hit < count; hit++)
                {
                    var contact = wellContacts[hit];
                    if (contact.distance >= reach || !contact.collider.transform.IsChildOf(volley.victim.transform)) continue;
                    reach = contact.distance;
                    hitVictim = true;
                }
            }
            if (hitVictim)
            {
                end = from + direction * reach;
                if (!volley.hit && !ShieldBlocks(volley.victim, from))
                {
                    volley.hit = volley.victim.ServerTryApplyCityHit(volley.caster, volley.damage, direction);
                    if (volley.hit)
                    {
                        Vector3 impulse = direction * Mathf.Lerp(5f,12f,Mathf.InverseLerp(12f,36f,volley.damage));
                        volley.victim.RecordOverthrowDisplacement(volley.caster,impulse);
                        volley.victim.ServerPushOwner(impulse);
                    }
                }
                return true;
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
        if (fighter!=null && BoundaryPlayerState.TryGetOpponent(fighter,out var victim))
        {
            float projected=Mathf.Clamp(Vector3.Dot(victim.transform.position-previous,direction),0,length);
            Vector3 closest=previous+direction*projected;
            if ((closest-victim.transform.position).sqrMagnitude<=2.1f*2.1f && projected<=reach)
            {
                effects?.Contact(closest,length/Time.fixedDeltaTime,now);
                match.CityChunks.Remove(slot);
                if (ShieldBlocks(victim,previous) ||
                    (lastBarrageDamage.TryGetValue(fighter,out double last) && now-last<0.3f)) return;
                lastBarrageDamage[fighter]=now;
                victim.ServerTryApplyCityHit(fighter,12f,direction);
                return;
            }
        }
        if (!blocked) return;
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
