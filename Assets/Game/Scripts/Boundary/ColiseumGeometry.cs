using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;

public enum ColiseumFinish { Obsidian, Slate, Edge, Glass, Cyan, Amber, Gold, Metal, Magenta, Violet }

/// <summary>Builds static architecture in the local coordinates of the supplied arena root.</summary>
public sealed class ColiseumGeometry : IDisposable
{
    private const float CellSize = 96f;
    private const float OpaqueCellSize = 192f;
    private const int GroundLayer = 3;
    private readonly Dictionary<(Vector2Int, bool), FaceBuffer> skins = new();
    private readonly Dictionary<Vector2Int, FaceBuffer> hulls = new();
    private readonly List<MeshRenderer> batchTiles = new();
    private readonly List<GameObject> batchSurfaces = new();
    // Keep the authored building boundary. Nearby roofs and transit decks must
    // never become supports just because their world bounds overlap.
    private sealed class Tower
    {
        internal readonly List<Collider> cells = new();
        internal readonly HashSet<FaceBuffer> walls = new();
        internal readonly FaceBuffer detail = new(true);
        internal readonly List<(int first, Vector3 center)> parts = new();
        internal Quaternion frame;
        internal bool suspended;
        internal Material alloy;
    }

    private Tower tower;
    private readonly List<Tower> towers = new();
    private bool buildingTower => tower != null;
    // Replay retired ornament into the exclusion index only. Keep the original
    // triangle addresses in the shipped collision bake without creating solids.
    internal bool OmittingDetails { get; set; }
    private readonly FaceBuffer replacedDetails = new(false);
    internal bool DrawFacade => Visuals || buildingTower || OmittingDetails;

    private Material voidAlloy;

    internal void BeginTower(Quaternion frame = default, bool suspended = false, bool atVoid = false)
    {
        if (!Fracture) return;
        tower = new Tower { frame = frame.Equals(default(Quaternion)) ? Quaternion.identity : frame, suspended = suspended };
        if (renderCity && atVoid)
        {
            if (!voidAlloy)
            {
                voidAlloy = new Material(Material(ColiseumFinish.Metal)) { name = "Void black alloy" };
                voidAlloy.SetColor("_BaseColor", new Color32(26, 21, 37, 255));
                voidAlloy.SetFloat("_ArmorSheen", .16f);
                lifetime.Own(voidAlloy);
            }
            tower.alloy = voidAlloy;
        }
        towers.Add(tower);
    }

    internal void TrackCell(Collider cell) => tower?.cells.Add(cell);
    internal void EndTower() => tower = null;

    private FaceBuffer Wall(Vector3 center, ColiseumFinish finish)
    {
        var wall = Buffer(station ? stationFaces : fractureFaces,(Vector3Int.FloorToInt(center / 10f),finish),true);
        tower?.walls.Add(wall);
        return wall;
    }

    private void BindTowers()
    {
        if (towers.Count == 0) return;
        Physics.SyncTransforms();
        var cladding = new Dictionary<Collider,FaceBuffer>();
        foreach (var building in towers)
        {
            foreach (var wall in building.walls) building.cells.Add(wall.surface);
            Fracture.RegisterTower(building.cells,building.frame,building.suspended);
            var parts = building.parts;
            for (int i=0;i<parts.Count;i++)
            {
                var source = building.detail;
                var support = Fracture.NearestCell(building.cells,Root.TransformPoint(parts[i].center));
                int end = i+1<parts.Count ? parts[i+1].first : source.IndexCount;
                source.CopyFaces(parts[i].first,end,Buffer(cladding,support,renderCity));
            }
        }
        foreach (var pair in cladding)
        {
            var obj=Child("Tower cladding",true);
            var mesh=pair.Value.Make(obj.name);
            lifetime.Own(mesh);
            var detail=obj.AddComponent<MeshCollider>();
            detail.sharedMesh=mesh;
            MeshRenderer ink=null;
            if (renderCity)
            {
                obj.AddComponent<MeshFilter>().sharedMesh=mesh;
                ink=obj.AddComponent<MeshRenderer>();
                ink.sharedMaterial=PackedOpaque();
                ink.receiveShadows=false;
                RegisterStaticSurface(ink);
            }
            Fracture.AttachCladding(pair.Key,detail,ink);
        }
        towers.Clear();
    }

    internal void RegisterStaticSurface(MeshRenderer ink)
    {
        ink.shadowCastingMode = ShadowCastingMode.Off;
        batchSurfaces.Add(ink.gameObject);
    }

    internal void RegisterMarking(MeshRenderer ink, Vector3 point)
    {
        RegisterStaticSurface(ink);
        if (Fracture) Fracture.RegisterFloorMarking(ink, point);
    }
    internal CityFractureWorld Fracture { get; set; }
    private readonly Dictionary<(Vector3Int, ColiseumFinish), FaceBuffer> fractureFaces = new();
    private readonly Material[] finishes = new Material[Palette.Length];
    private readonly ColiseumMeshLifetime lifetime;
    private Material packedOpaque;
    private Vector4 cyanLight;
    private Vector4 violetLight;
    private bool baked;
    private bool disposed;

    public Transform Root { get; }
    private readonly bool renderCity;
    private bool station;
    private readonly Dictionary<Vector3Int,List<(Vector3,Vector3,Vector3)>> stationDetail=new();
    private readonly Dictionary<(Vector3Int,ColiseumFinish),FaceBuffer> stationFaces=new();
    public bool Visuals => renderCity || station;
    internal bool RendersCity => renderCity;

    private readonly Dictionary<(Vector3Int,ColiseumFinish), List<(Vector3,Quaternion,Vector3)>> ringDecks = new();

    internal void RegisterRingDeck(float a,float b,float inner,float outer,float y,ColiseumFinish finish)
    {
        if (!Fracture || station) return;
        Vector3 start = Polar(a,(inner+outer)*.5f,y);
        Vector3 end = Polar(b,(inner+outer)*.5f,y);
        Vector3 center = (start+end)*.5f;
        var key = (Vector3Int.FloorToInt(center/10f),finish);
        if (!ringDecks.TryGetValue(key,out var decks)) ringDecks[key] = decks = new();
        // The visual top still supplies exact wedge contacts at the inner edge.
        float chord = Vector3.Distance(Polar(a,outer,y),Polar(b,outer,y));
        decks.Add((center-Vector3.up*.11f,Quaternion.LookRotation(end-start),
            new Vector3((outer-inner)*Mathf.Cos((b-a)*Mathf.Deg2Rad*.5f),.20f,chord+.04f)));
    }

    internal void BuildStation(System.Action<ColiseumGeometry> build)
    {
        var starts=new Dictionary<FaceBuffer,int>();
        foreach(var buffer in skins.Values) starts[buffer]=buffer.IndexCount;
        station=true;
        try { build(this); }
        finally { station=false; }
        foreach(var buffer in skins.Values)
        {
            starts.TryGetValue(buffer,out int first);
            buffer.IndexFaces(stationDetail, first);
        }
        if(!renderCity) skins.Clear();
    }

    public ColiseumGeometry(Transform parent, bool visuals)
    {
        if (!parent) throw new ArgumentNullException(nameof(parent));
        var group = new GameObject("Coliseum geometry");
        group.transform.SetParent(parent, false);
        Root = group.transform;
        lifetime = group.AddComponent<ColiseumMeshLifetime>();
        renderCity = visuals;
    }

    // Angle zero faces +Z. Match Quaternion.Euler(0, degrees, 0), including at the seam.
    public static Vector3 Polar(float degrees, float radius, float y)
    {
        float radians = Mathf.Repeat(degrees, 360f) * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(radians) * radius, y, Mathf.Cos(radians) * radius);
    }

    private static Vector2Int Cell(Vector3 point, float size = CellSize) =>
        new(Mathf.FloorToInt(point.x / size), Mathf.FloorToInt(point.z / size));

    private FaceBuffer Skin(Vector3 center, ColiseumFinish finish, int triangles = 2)
    {
        bool glass = finish == ColiseumFinish.Glass;
        if ((buildingTower || OmittingDetails) && !glass)
        {
            // The collision bake addresses the original decorative triangle offsets.
            if (renderCity && !architectureIncluded)
                Buffer(skins,(Cell(center,OpaqueCellSize),false),true).Reserve(triangles);
            if (OmittingDetails) return replacedDetails;
            tower.parts.Add((tower.detail.IndexCount,center));
            return tower.detail;
        }
        return Buffer(skins, (Cell(center, glass ? CellSize : OpaqueCellSize), glass), true);
    }

    private static FaceBuffer Buffer<TKey>(Dictionary<TKey, FaceBuffer> batches, TKey key, bool visual)
    {
        if (!batches.TryGetValue(key, out var buffer))
        {
            buffer = new FaceBuffer(visual);
            batches.Add(key, buffer);
        }
        return buffer;
    }

    private void CheckWritable()
    {
        if (disposed || !lifetime) throw new ObjectDisposedException(nameof(ColiseumGeometry));
        if (baked) throw new InvalidOperationException("This geometry has already been baked.");
    }

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, ColiseumFinish finish, bool solid = false, bool visible = true)
    {
        CheckWritable();
        var center = (a + b + c + d) * 0.25f;
        if (solid && OmittingDetails) return;
        if (solid && Fracture && visible)
        {
            Wall(center,finish).Add(a,b,c,d,true,finish);
            return;
        }
        if (DrawFacade && visible) Skin(center, finish).Add(a, b, c, d, true, finish);
        if (solid) Buffer(hulls, Cell(center), false).Add(a, b, c, d, true);
    }

    // The packed opaque shader interpolates the two existing palette swatches per vertex.
    // a/b are the near edge and c/d the far edge of the reflected light.
    public void VisualFade(Vector3 a, Vector3 b, Vector3 c, Vector3 d, ColiseumFinish near, ColiseumFinish far)
    {
        CheckWritable();
        if (DrawFacade) Skin((a+b+c+d) * 0.25f, near).Add(a, b, c, d, true, near, far);
    }

    public void Tri(Vector3 a, Vector3 b, Vector3 c, ColiseumFinish finish, bool solid = false)
    {
        CheckWritable();
        var center = (a + b + c) / 3f;
        if (solid && OmittingDetails) return;
        if (solid && Fracture)
        {
            Wall(center,finish).Add(a,b,c,default,false,finish);
            return;
        }
        if (DrawFacade) Skin(center, finish, 1).Add(a, b, c, default, false, finish);
        if (solid) Buffer(hulls, Cell(center), false).Add(a, b, c, default, false);
    }

    // The architecture bake addresses triangles by their original position in each
    // decorative batch. Keep those offsets when a face moves to a panel or is cut away.
    internal void ReserveAlloyFaces(Vector3 center, int count)
    {
        if (renderCity) Skin(center, ColiseumFinish.Edge).Reserve(count);
    }

    internal void LandingEdge(Vector3 a, Vector3 b, Vector3 floorCenter)
    {
        Vector3 drop = Vector3.down * .44f;
        if (!Fracture)
        {
            Quad(a, a + drop, b + drop, b, ColiseumFinish.Edge, true);
            return;
        }
        ReserveAlloyFaces((a + b + drop) * .5f, 2);
        var floor = (Vector3Int.FloorToInt(floorCenter / 10f), ColiseumFinish.Obsidian);
        fractureFaces[floor].Add(a, a + drop, b + drop, b, true, ColiseumFinish.Edge);
    }

    private readonly Dictionary<string, ModularCityTile> tilePrefabs = new();

    internal GameObject Tile(string name, bool direct = false)
    {
        if (!tilePrefabs.TryGetValue(name, out var prefab))
        {
            prefab = Resources.Load<GameObject>("ModularCity/" + name).GetComponent<ModularCityTile>();
            tilePrefabs.Add(name, prefab);
        }
        var instance = ModularCityTile.Create(prefab, renderCity);
        if (renderCity)
        {
            var renderer = instance.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            if (name == "AtriumGlass") renderer.sharedMaterial = Material(ColiseumFinish.Glass);
            if (!direct) batchTiles.Add(renderer);
        }
        return instance;
    }

    public void Box(Vector3 center, Vector3 size, Quaternion rotation, ColiseumFinish finish, bool solid = false) =>
        BuildBox(center,size,rotation,finish,solid,null);

    internal void FinishedPanel(Vector3 center, Vector3 size, Quaternion rotation, ColiseumFinish finish) =>
        BuildBox(center, size, rotation, finish, true, null, useFinishMaterial: true);

    internal void RampBox(Vector3 center, Vector3 size, Quaternion rotation) =>
        BuildBox(center, size, rotation, ColiseumFinish.Obsidian, true, null, useFinishMaterial: true);

    private void BuildBox(Vector3 center, Vector3 size, Quaternion rotation, ColiseumFinish finish, bool solid,
        string tileName, bool useFinishMaterial = false, bool fixedRail = false)
    {
        CheckWritable();
        if (solid && OmittingDetails) return;
        if (size.x <= 0 || size.y <= 0 || size.z <= 0) return;
        // A single oriented collider keeps approach ramps continuous and feet off the seam of a triangulated box.
        if (solid)
        {
            if (Fracture)
            {
                if (tower != null && tower.alloy) useFinishMaterial = true;
                var cells = new Vector3Int(Mathf.CeilToInt(size.x / 14f), Mathf.CeilToInt(size.y / 14f), Mathf.CeilToInt(size.z / 14f));
                var part = new Vector3(size.x / cells.x, size.y / cells.y, size.z / cells.z);
                int sector = (center.x >= 0f ? 1 : 0) + (center.z >= 0f ? 2 : 0);
                for (int y = 0; y < cells.y; y++)
                for (int row = 0; row < cells.z; row++)
                for (int col = 0; col < cells.x; col++)
                {
                    string model = finish == ColiseumFinish.Glass ? "AtriumGlass" :
                        part.y > Mathf.Max(part.x, part.z) * 2 ? "Pillar" :
                        part.y > Mathf.Min(part.x, part.z) ? "WallPanel" :
                        Mathf.Max(part.x, part.z) > Mathf.Min(part.x, part.z) * 3 ? "TrimLedge" : "FloorSlab";
                    // The final finish is assigned below, before Bake groups the static
                    // tiles by material and atlas. Damage removes each source individually.
                    var cell = Tile(tileName ?? model, useFinishMaterial);
                    cell.name = "Solid " + finish;
                    cell.layer = GroundLayer;
                    cell.tag = "Wall";
                    cell.transform.SetParent(Root, false);
                    Vector3 offset = Vector3.Scale(new Vector3(col + .5f,y + .5f,row + .5f), part) - size * .5f;
                    cell.transform.SetLocalPositionAndRotation(center + rotation * offset, rotation);
                    cell.transform.localScale = part;
                    var renderer = cell.GetComponent<Renderer>();
                    if (renderer)
                    {
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                        if (useFinishMaterial)
                        {
                            renderer.sharedMaterial = tower != null && tower.alloy ? tower.alloy : Material(finish);
                            if (renderCity) batchSurfaces.Add(cell);
                        }
                    }

                    var box=cell.GetComponent<BoxCollider>();
                    if (!station) Fracture.RegisterPanel(sector,box,renderer);
                    TrackCell(box);
                }
                return;
            }
            var body = Child("Solid " + finish, true);
            body.transform.SetLocalPositionAndRotation(center, rotation);
            body.AddComponent<BoxCollider>().size = size;
        }
        if (!DrawFacade && !fixedRail) return;
        Vector3 x = rotation * (Vector3.right * (0.5f * size.x));
        Vector3 up = rotation * (Vector3.up * size.y);
        Vector3 z = rotation * (Vector3.forward * (0.5f * size.z));
        Vector3 baseCenter = center - 0.5f * up;
        Vector3 a = baseCenter - x - z, b = baseCenter + x - z;
        Vector3 c = baseCenter + x + z, d = baseCenter - x + z;
        // A continuous neon mullion can span several stacked modules. Split
        // it at the original floor seams, keeping its unsplit bake address.
        if (buildingTower && size.y>4f && Vector3.Dot(rotation*Vector3.up,tower.frame*Vector3.up)>.9999f)
        {
            if (!architectureIncluded)
            {
                if (renderCity) Buffer(skins,(Cell(center,OpaqueCellSize),false),true).Reserve(12);
                Emit(replacedDetails);
            }
            Vector3 axis=rotation*Vector3.up;
            float start=0;
            while (start<size.y)
            {
                float end=size.y;
                foreach (var cell in tower.cells)
                {
                    var t=cell.transform;
                    if (Vector3.Dot(t.localRotation*Vector3.up,axis)<.9999f) continue;
                    float seam=Vector3.Dot(t.localPosition-baseCenter,axis)+t.localScale.y*.5f;
                    if (seam>start+.02f && seam<end-.02f) end=seam;
                }
                up=axis*(end-start);
                tower.parts.Add((tower.detail.IndexCount,baseCenter+axis*((start+end)*.5f)));
                Emit(tower.detail);
                a+=up; b+=up; c+=up; d+=up;
                start=end;
            }
            return;
        }
        if (DrawFacade) Emit(Skin(center, finish, 12));
        // The permanent express track uses the same vertices in the static hull bake.
        // Creating modular panels here would renumber the replicated fracture table.
        if (fixedRail) Emit(Buffer(hulls, Cell(center), false));

        void Emit(FaceBuffer skin)
        {
            skin.Add(a, b, c, d, true, finish);
            skin.Add(a + up, d + up, c + up, b + up, true, finish);
            skin.Add(a, a + up, b + up, b, true, finish);
            skin.Add(b, b + up, c + up, c, true, finish);
            skin.Add(c, c + up, d + up, d, true, finish);
            skin.Add(d, d + up, a + up, a, true, finish);
        }
    }

    internal void GuideSegment(Vector3 from,Vector3 to)
    {
        var direction = to-from;
        BuildBox((from+to)*.5f,new Vector3(.36f,direction.magnitude,.36f),
            Quaternion.FromToRotation(Vector3.up,direction.normalized),ColiseumFinish.Slate,true,"RingBridge");
    }

    public void Beam(Vector3 from, Vector3 to, float width, ColiseumFinish finish, bool solid = false) =>
        BuildBeam(from, to, width, finish, solid, false);

    internal void RailBeam(Vector3 from, Vector3 to, float width, ColiseumFinish finish) =>
        BuildBeam(from, to, width, finish, false, true);

    private void BuildBeam(Vector3 from, Vector3 to, float width, ColiseumFinish finish, bool solid, bool fixedRail)
    {
        Vector3 axis = to - from;
        float length = axis.magnitude;
        if (length < 0.0001f) return;
        BuildBox((from + to) * 0.5f, new Vector3(width, length, width),
            Quaternion.FromToRotation(Vector3.up, axis / length), finish, solid, null, fixedRail: fixedRail);
    }

    private GameObject Child(string name, bool solid)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(Root, false);
        if (solid)
        {
            obj.layer = GroundLayer;
            obj.tag = "Wall";
        }
        return obj;
    }

    // Color32 values are sRGB swatches from Docs/Reference/ConcentricMap_Ref.jpeg.
    private static readonly Color32[] Palette =
    {
        new(15, 20, 41, 255), new(41, 45, 72, 255), new(8, 7, 25, 255), new(140, 155, 165, 255),
        new(44, 178, 215, 255), new(253, 137, 76, 255), new(252, 224, 200, 255), new(56, 71, 92, 255),
        new(247, 60, 247, 255), new(85, 19, 108, 255)
    };

    public Material Material(ColiseumFinish finish)
    {
        if (disposed || !lifetime) throw new ObjectDisposedException(nameof(ColiseumGeometry));
        if (!Visuals) throw new InvalidOperationException("A physics-only arena has no render materials.");
        int index = (int)finish;
        if (finishes[index]) return finishes[index];
        var shader = Resources.Load<Shader>("Boundary/ColiseumSurface");
        if (!shader) throw new InvalidOperationException("Missing Boundary/ColiseumSurface shader.");
        var material = new Material(shader) { name = "Coliseum " + finish, enableInstancing = true };
        lifetime.Own(material);
        material.SetColor("_BaseColor", Palette[index]);
        bool glass = finish == ColiseumFinish.Glass;
        bool accent = finish == ColiseumFinish.Cyan || finish == ColiseumFinish.Amber
            || finish == ColiseumFinish.Gold || finish == ColiseumFinish.Magenta;
        material.SetFloat("_Emission", accent ? (finish == ColiseumFinish.Cyan ? 2.35f : 1.42f) : 0);
        // The red channel can bloom on an orange span without clipping green to pale yellow.
        material.SetVector("_LampChroma", finish == ColiseumFinish.Amber
            ? new Vector4(1.30f, 0.50f, 0.32f, 0) : Vector4.one);
        material.SetFloat("_CyanLens", finish == ColiseumFinish.Cyan ? 1 : 0);
        material.SetFloat("_Ink", accent ? 0 : glass ? 0.28f : 0.55f);
        material.SetFloat("_Glass", glass ? 1 : 0);
        material.SetFloat("_ArmorSheen", finish == ColiseumFinish.Violet ? 1 : 0);
        material.SetFloat("_PanelDetail", accent || glass || finish == ColiseumFinish.Edge ? 0 : 1);
        if (glass)
        {
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0);
        }
        material.SetVector("_CyanLight", cyanLight);
        material.SetVector("_VioletLight", violetLight);
        finishes[index] = material;
        return material;
    }

    // Bake the spatially separate opaque batches with a single shared material. A face's stable finish
    // index rides in UV0.w; uniform lookup happens at each vertex, never once per pixel.
    internal Material PackedOpaque()
    {
        if (packedOpaque) return packedOpaque;
        packedOpaque = new Material(Material(ColiseumFinish.Obsidian)) { name = "Coliseum opaque palette" };
        lifetime.Own(packedOpaque);
        var colors = new Vector4[Palette.Length];
        var responses = new Vector4[Palette.Length];
        bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
        for (int i = 0; i < Palette.Length; i++)
        {
            Material source = Material((ColiseumFinish)i);
            Color color = source.GetColor("_BaseColor");
            if (linear) color = color.linear;
            Vector4 chroma = source.GetVector("_LampChroma");
            colors[i] = new Vector4(color.r * chroma.x, color.g * chroma.y, color.b * chroma.z,
                source.GetFloat("_Emission"));
            responses[i] = new Vector4(source.GetFloat("_Ink"), source.GetFloat("_ArmorSheen"),
                source.GetFloat("_PanelDetail"), source.GetFloat("_CyanLens"));
        }
        packedOpaque.SetFloat("_UsePalette", 1);
        packedOpaque.SetVectorArray("_PaletteColor", colors);
        packedOpaque.SetVectorArray("_PaletteResponse", responses);
        return packedOpaque;
    }

    /// <summary>Local emissive spill on adjacent metal, using the same scene-owned material batches.</summary>
    public void SetLandmarkLights(Vector3 eye, Vector3 station)
    {
        CheckWritable();
        eye = Root.TransformPoint(eye);
        station = Root.TransformPoint(station);
        cyanLight = new Vector4(eye.x, eye.y, eye.z, 1f / (32f * 32f));
        violetLight = new Vector4(station.x, station.y, station.z, 1f / (58f * 58f));
        foreach (var material in finishes)
        {
            if (!material) continue;
            material.SetVector("_CyanLight", cyanLight);
            material.SetVector("_VioletLight", violetLight);
        }
    }

    // Supplemental architecture is baked from the city renderer by StructuralCollisionAudit.
    // Move its original triangles out of the decoration batch and into breakable render/collision
    // batches. A dedicated server uses the same asset without constructing a single visual mesh.
    private bool architectureIncluded;
    internal void IncludeArchitecturalHull()
    {
#if UNITY_EDITOR
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("BOUNDARY_BAKE_COLLISIONS"))) return;
#endif
        architectureIncluded=true;
        // Some windows and ledges were also exported as independent hulls.
        // Their collision now belongs to the same panel as their artwork.
        var trim = new Dictionary<Vector3Int,List<(Vector3,Vector3,Vector3)>>();
        foreach (var building in towers) building.detail.IndexFaces(trim);
        replacedDetails.IndexFaces(trim);
        var asset=Resources.Load<TextAsset>("Boundary/ColiseumStructureFaces");
        if (!asset) throw new InvalidOperationException("Missing Coliseum architectural collision bake.");
        using var bytes=new MemoryStream(asset.bytes,false);
        using var zip=new GZipStream(bytes,CompressionMode.Decompress);
        using var reader=new BinaryReader(zip);
        if (reader.ReadInt32()!=1) throw new InvalidDataException("Unknown Coliseum collision bake.");
        var originals=new Dictionary<string,FaceBuffer>();
        foreach(var entry in skins)
            originals.Add((entry.Key.Item2 ? "Glass " : "Alloy ")+entry.Key.Item1,entry.Value);
        int count=reader.ReadInt32();
        for(int i=0;i<count;i++)
        {
            string batch=reader.ReadString();
            int triangle=reader.ReadInt32();
            Vector3 a=Point(); Vector4 u=Uv();
            Vector3 b=Point(); Vector4 v=Uv();
            Vector3 c=Point(); Vector4 w=Uv();
            // The bake owns collision. Removing a duplicate decorative face must
            // never stop the map, spawn markers and HUD from being installed.
            if (Visuals && originals.TryGetValue(batch, out var source))
                source.Omit(triangle,a,b,c);
            if (FaceBuffer.ContainsFace(trim,a,b,c)) continue;
            var key=(Vector3Int.FloorToInt((a+b+c)/30f),(ColiseumFinish)Mathf.RoundToInt(u.w));
            Buffer(FaceBuffer.ContainsFace(stationDetail,a,b,c) ? stationFaces : fractureFaces,key,true).AddTriangle(a,b,c,u,v,w);
        }
        Vector3 Point()=>new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
        Vector4 Uv()=>new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
    }

    /// <summary>Finish before spawning fighters. The same solid input creates the same hulls on a headless host.</summary>
    public void Bake()
    {
        if (disposed || !lifetime) throw new ObjectDisposedException(nameof(ColiseumGeometry));
        if (baked) return;
        try
        {
            BakeRegions(out int firstAlloy);
            if (renderCity && Application.isPlaying)
                Resources.Load<ModularCityLightmaps>("ModularCity/CityLightmaps")?.Apply(Root);
            if (renderCity && Application.isPlaying)
            {
                int endAlloy = batchSurfaces.Count;
                foreach (var tile in batchTiles)
                    if (tile.lightmapIndex is >= 0 and < 65534 || !SystemInfo.supportsInstancing)
                        batchSurfaces.Add(tile.gameObject);
                if (SystemInfo.supportsInstancing)
                    Root.gameObject.AddComponent<ModularCityInstances>().Build(batchTiles);
                var batches = Root.gameObject.AddComponent<ColiseumSurfaceBatches>();
                if (Fracture && Fracture.Flagship)
                {
                    foreach (var part in Fracture.Flagship.GetComponentsInChildren<VoidFlagshipDestructiblePart>())
                        part.Batches = batches;
                    // Both the fixed core and the destructible armor sit under
                    // a hull collider. Exclude pooled shards and particle effects.
                    foreach (var armor in Fracture.Flagship.GetComponentsInChildren<MeshRenderer>())
                        if (armor.transform.parent.TryGetComponent<MeshCollider>(out _))
                            batchSurfaces.Add(armor.gameObject);
                }
                batches.Build(batchSurfaces, lifetime);
                // The combined buffers now own their copies. Release the CPU
                // data for the original static decorations as before.
                for (int i = firstAlloy; i < endAlloy; i++)
                    batchSurfaces[i].GetComponent<MeshFilter>().sharedMesh.UploadMeshData(true);
                if (Fracture) Fracture.SurfaceBatches = batches;
            }
            batchSurfaces.Clear();
            batchTiles.Clear();
            hulls.Clear();
            skins.Clear();
            Physics.SyncTransforms();
            baked = true;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void BakeRegions(out int firstAlloy)
    {
        BakeSurfaces(fractureFaces,false);
        BakeSurfaces(stationFaces,true);
        BindTowers();
        stationDetail.Clear();
        ringDecks.Clear();
        firstAlloy = batchSurfaces.Count;
        BakeStaticGeometry();
    }

    private void BakeSurfaces(Dictionary<(Vector3Int,ColiseumFinish),FaceBuffer> faces,bool permanent)
    {
        foreach (var entry in faces)
        {
            var obj = Child((permanent ? "Station hull " : "Fracturable ") + entry.Key.Item2, true);
            var mesh = entry.Value.Make(obj.name);
            lifetime.Own(mesh);
            var collider = obj.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            entry.Value.surface = collider;
            Renderer skin = null;
            if (Visuals)
            {
                obj.AddComponent<MeshFilter>().sharedMesh = mesh;
                skin = obj.AddComponent<MeshRenderer>();
                skin.sharedMaterial = entry.Key.Item2 == ColiseumFinish.Glass ? Material(ColiseumFinish.Glass) : PackedOpaque();
                skin.shadowCastingMode = ShadowCastingMode.Off;
                batchSurfaces.Add(obj);
            }
            var center = mesh.bounds.center;
            int sector = (center.x >= 0 ? 1 : 0) + (center.z >= 0 ? 2 : 0);
            if (!permanent && ringDecks.TryGetValue(entry.Key,out var decks))
            {
                foreach (var deck in decks)
                {
                    var segment = Child("Ring deck collider",true);
                    segment.transform.SetParent(obj.transform,false);
                    segment.transform.SetLocalPositionAndRotation(deck.Item1, deck.Item2);
                    segment.AddComponent<BoxCollider>().size = deck.Item3;
                }
            }
            if(!permanent) Fracture.RegisterSurface(sector, collider, skin, mesh.bounds,(int)entry.Key.Item2);
        }
        faces.Clear();
    }

    private void BakeStaticGeometry()
    {
        foreach (var entry in hulls)
        {
            var obj = Child("Hull " + entry.Key, true);
            Mesh mesh = entry.Value.Make(obj.name);
            lifetime.Own(mesh);
            obj.AddComponent<MeshCollider>().sharedMesh = mesh;
        }
        foreach (var entry in skins)
        {
            var (cell, glass) = entry.Key;
            var obj = Child((glass ? "Glass " : "Alloy ") + cell, false);
            Mesh mesh = entry.Value.Make(obj.name);
            lifetime.Own(mesh);
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = glass ? Material(ColiseumFinish.Glass) : PackedOpaque();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (!glass && renderCity && Application.isPlaying) batchSurfaces.Add(obj);
            else mesh.UploadMeshData(true);
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        hulls.Clear();
        skins.Clear();
        if (!Root) return;
        Root.gameObject.SetActive(false);
        ColiseumMeshLifetime.Release(Root.gameObject);
    }

    private sealed class FaceBuffer
    {
        private readonly List<Vector3> points = new();
        private readonly List<int> indices = new();
        private readonly List<Vector3> normals;
        private readonly List<Vector4> faceCoordinates;

        internal MeshCollider surface;
        internal int IndexCount => indices.Count;

        internal void CopyFaces(int first,int end,FaceBuffer target)
        {
            for (int i=first;i<end;i+=3)
            {
                int a=indices[i], b=indices[i+1], c=indices[i+2];
                target.AddTriangle(points[a],points[b],points[c],faceCoordinates[a],faceCoordinates[b],faceCoordinates[c]);
            }
        }

        internal void IndexFaces(Dictionary<Vector3Int,List<(Vector3,Vector3,Vector3)>> lookup, int first=0)
        {
            for (int i=first;i<indices.Count;i+=3)
            {
                var a=points[indices[i]];
                var key=Vector3Int.FloorToInt(a);
                if (!lookup.TryGetValue(key,out var faces)) lookup[key]=faces=new();
                faces.Add((a,points[indices[i+1]],points[indices[i+2]]));
            }
        }

        internal static bool ContainsFace(Dictionary<Vector3Int,List<(Vector3,Vector3,Vector3)>> lookup,
            Vector3 a,Vector3 b,Vector3 c)
        {
            // Check adjacent buckets only on a metre seam. ARM and desktop
            // trigonometry differ slightly, as in Omit below.
            var lo=Vector3Int.FloorToInt(a-Vector3.one*.001f);
            var hi=Vector3Int.FloorToInt(a+Vector3.one*.001f);
            for (int x=lo.x;x<=hi.x;x++)
            for (int y=lo.y;y<=hi.y;y++)
            for (int z=lo.z;z<=hi.z;z++)
                if (lookup.TryGetValue(new Vector3Int(x,y,z),out var faces))
                    foreach (var (p,q,r) in faces)
                        if ((a-p).sqrMagnitude<1e-6f && (b-q).sqrMagnitude<1e-6f && (c-r).sqrMagnitude<1e-6f) return true;
            return false;
        }
        internal FaceBuffer(bool visual)
        {
            if (!visual) return;
            normals = new List<Vector3>();
            faceCoordinates = new List<Vector4>();
        }

        internal void Add(Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool quad,
            ColiseumFinish finish = ColiseumFinish.Obsidian, ColiseumFinish? far = null)
        {
            int start = points.Count;
            points.Add(a);
            points.Add(b);
            points.Add(c);
            indices.Add(start);
            indices.Add(start + 1);
            indices.Add(start + 2);
            if (quad)
            {
                points.Add(d);
                indices.Add(start);
                indices.Add(start + 2);
                indices.Add(start + 3);
            }
            if (normals == null) return;
            var cross = Vector3.Cross(b - a, c - a);
            if (quad) cross += Vector3.Cross(c - a, d - a);
            Vector3 normal = cross.normalized;
            int corners = quad ? 4 : 3;
            for (int i = 0; i < corners; i++) normals.Add(normal);
            // z selects either a four-sided UV perimeter or the three barycentric boundaries.
            // Thus a triangulated quad has no false ink line across its diagonal.
            faceCoordinates.Add(new Vector4(0, 0, quad ? 0 : 1, (int)finish));
            faceCoordinates.Add(new Vector4(1, 0, quad ? 0 : 1, (int)finish));
            int farFinish = (int)(far ?? finish);
            faceCoordinates.Add(quad ? new Vector4(1, 1, 0, farFinish) : new Vector4(0, 1, 1, farFinish));
            if (quad) faceCoordinates.Add(new Vector4(0, 1, 0, farFinish));
        }

        private HashSet<int> omitted;
        // The collision exporter needs the original addresses, including the
        // degenerate placeholders. Normal builds always strip those placeholders.
#if UNITY_EDITOR
        private static readonly bool ExportingHull =
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("BOUNDARY_BAKE_COLLISIONS"));
#else
        private const bool ExportingHull = false;
#endif
        internal void Reserve(int count)
        {
            if (!ExportingHull) omitted ??= new HashSet<int>();
            for (int i=0;i<count;i++)
            {
                if (!ExportingHull) omitted.Add(indices.Count / 3);
                indices.Add(0);
                indices.Add(0);
                indices.Add(0);
            }
        }

        internal void Omit(int triangle,Vector3 a,Vector3 b,Vector3 c)
        {
            // ARM and desktop trigonometry can differ by a few float ULPs at
            // city scale. Keep the original decoration if the face really changed.
            const float toleranceSquared = 0.001f * 0.001f;
            if ((uint)triangle >= (uint)(indices.Count / 3) || omitted?.Contains(triangle) == true) return;
            int at = triangle * 3;
            if ((points[indices[at]] - a).sqrMagnitude > toleranceSquared ||
                (points[indices[at+1]] - b).sqrMagnitude > toleranceSquared ||
                (points[indices[at+2]] - c).sqrMagnitude > toleranceSquared) return;
            (omitted ??= new HashSet<int>()).Add(triangle);
        }

        internal void AddTriangle(Vector3 a,Vector3 b,Vector3 c,Vector4 u,Vector4 v,Vector4 w)
        {
            Add(a,b,c,default,false);
            if (faceCoordinates == null) return;
            int last=faceCoordinates.Count-3;
            faceCoordinates[last]=u; faceCoordinates[last+1]=v; faceCoordinates[last+2]=w;
        }

        internal Mesh Make(string name)
        {
            var mesh = new Mesh { name = name };
            if (points.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(points);
            if (normals != null)
            {
                mesh.SetNormals(normals);
                mesh.SetUVs(0, faceCoordinates);
            }
            if (omitted!=null)
            {
                int write=0;
                for(int i=0;i<indices.Count;i+=3)
                {
                    if(omitted.Contains(i/3)) continue;
                    for(int k=0;k<3;k++) indices[write++]=indices[i+k];
                }
                indices.RemoveRange(write,indices.Count-write);
            }
            mesh.SetTriangles(indices, 0);
            return mesh;
        }
    }
}

// Unity does not dispose meshes and materials when the last referring renderer is destroyed.
internal sealed class ColiseumMeshLifetime : MonoBehaviour
{
    private readonly List<UnityEngine.Object> owned = new();
    internal void Own(UnityEngine.Object obj) => owned.Add(obj);

    internal static void Release(UnityEngine.Object obj)
    {
        if (!obj) return;
        if (Application.isPlaying) Destroy(obj);
        else DestroyImmediate(obj);
    }

    private void OnDestroy()
    {
        foreach (var obj in owned) Release(obj);
        owned.Clear();
    }
}
