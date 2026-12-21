using UnityEngine;

// Source finishes share cut meshes and five spatial emitters per city.
internal sealed class CityFractureEffects
{
    internal enum Cue { Shatter, Scatter, Impact, OrbitRelease }
    private readonly ColiseumAudio audio = ColiseumAudio.Bank;
    private AudioClip glassBreak, sliceBreak;
    private readonly double[] nextSound = new double[5];
    private double nextBurst, nextGlassBurst;
    private readonly System.Random random = new();
    private readonly AudioSource[] speakers=new AudioSource[5];
    private readonly float[] voiceGain=new float[5];

    private readonly MeshRenderer[] shardBursts = new MeshRenderer[8];
    private readonly MaterialPropertyBlock shardProperties = new();
    private static readonly int StartTime = Shader.PropertyToID("_StartTime");
    private Material shardMaterial;
    private Mesh shardMesh;
    private Material wellShardMaterial;
    private readonly float[] shardEndTimes = new float[8];
    private int nextEmitter;
    internal void UpdateShards()
    {
        for (int i=0; i<shardBursts.Length; i++)
            if (shardBursts[i] && shardBursts[i].enabled && Time.time>=shardEndTimes[i])
                shardBursts[i].enabled = false;
    }

    private void BuildShardPool(Transform parent)
    {
        glassBreak = Resources.Load<AudioClip>("Boundary/GlassBreak");
        sliceBreak = Resources.Load<AudioClip>("Boundary/SliceBreak");
        shardMaterial = new Material(Resources.Load<Shader>("Boundary/CityShardBurst"));
        const int count = 24;
        var positions = new Vector3[count*3];
        var velocities = new System.Collections.Generic.List<Vector3>(count*3);
        var indices = new int[count*3];
        for (int i=0; i<count; i++)
        {
            Vector3 side = Quaternion.Euler(0, i*137.5f, 0) * Vector3.right;
            Vector3 velocity = side*(2+i%5) + Vector3.up*(1+i%6);
            int j = i*3;
            positions[j] = -side*.08f;
            positions[j+1] = side*.08f;
            positions[j+2] = Vector3.up*(.10f+.025f*(i%4));
            for (int k=0; k<3; k++) { velocities.Add(velocity); indices[j+k]=j+k; }
        }
        shardMesh = new Mesh { name="City GPU shards", vertices=positions, triangles=indices };
        shardMesh.SetUVs(0, velocities);
        shardMesh.bounds = new Bounds(Vector3.zero, Vector3.one*14);
        for (int i=0; i<shardBursts.Length; i++)
        {
            var node = new GameObject("City shard burst", typeof(MeshFilter), typeof(MeshRenderer));
            node.transform.SetParent(parent,false);
            node.GetComponent<MeshFilter>().sharedMesh = shardMesh;
            var render = node.GetComponent<MeshRenderer>();
            render.sharedMaterial = shardMaterial;
            render.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            render.receiveShadows = false;
            render.enabled = false;
            shardBursts[i] = render;
        }
    }

    internal CityFractureEffects(Transform parent)
    {
        if (!parent) return;
        var root=new GameObject("Fracture audio");
        root.transform.SetParent(parent,false);
        if (ColiseumMap.Selected)
        {
            BuildShardPool(root.transform);
            wellShardMaterial = new Material(Shader.Find("Sprites/Default")) { color = new Color(.78f,.42f,1f) };
        }
        for (int i=0;i<speakers.Length;i++)
        {
            var emitter=new GameObject("Hull impact");
            emitter.transform.SetParent(root.transform,false);
            var source=emitter.AddComponent<AudioSource>();
            source.playOnAwake=false;
            source.spatialBlend=1;
            source.minDistance=13;
            source.maxDistance=130;
            source.dopplerLevel=0;
            source.priority=85;
            source.outputAudioMixerGroup=AudioSettingsInitializer.Master;
            source.rolloffMode=AudioRolloffMode.Linear;
            speakers[i]=source;
        }
    }

    internal Renderer AddChunk(GameObject go)
    {
        go.AddComponent<MeshFilter>();
        var r=go.AddComponent<MeshRenderer>();
        r.enabled=false;
        r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows=false;
        return r;
    }

    internal void StyleWellShard(MeshFilter mesh, Renderer skin, int seed, Vector3 size)
    {
        StyleChunk(mesh, (int)ColiseumFinish.Glass, seed, null, size);
        if (!skin) return;
        skin.sharedMaterial = wellShardMaterial;
        skin.enabled = true;
    }

    internal void Burst(Vector3 position, Vector3 direction,double now,Cue cue, Quaternion? rotation = null, bool glass = false, bool sliced = false)
    {
        if (!Application.isPlaying || !speakers[0]) return;
        Play(cue,position,direction.magnitude,now,glass ? glassBreak : sliced ? sliceBreak : null);
        if (cue != Cue.Shatter || now < (glass ? nextGlassBurst : nextBurst) || !ColiseumMap.Selected) return;
        if (glass) nextGlassBurst = now + .06;
        else nextBurst = now + .12;
        var burst = shardBursts[nextEmitter];
        shardEndTimes[nextEmitter] = Time.time+.75f;
        nextEmitter = (nextEmitter+1)%shardBursts.Length;
        if (!burst) return;
        burst.transform.SetPositionAndRotation(position, rotation ?? Quaternion.identity);
        shardProperties.SetFloat(StartTime, Time.time);
        shardProperties.SetFloat("_GlassShards", glass ? 1f : 0f);
        burst.SetPropertyBlock(shardProperties);
        burst.enabled = true;
    }

    internal void Contact(Vector3 point,float speed,double now)
    {
        if (speed >= 3f) Play(speed >= 20f ? Cue.Impact : Cue.Scatter,point,speed,now);
    }

    private void Play(Cue cue,Vector3 point,float speed,double now, AudioClip replacement = null)
    {
        if (!speakers[0] || !audio) return;
        int channel = replacement && replacement == glassBreak ? 4 : cue == Cue.OrbitRelease ? (int)Cue.Scatter : (int)cue;
        if (now < nextSound[channel]) return;
        AudioClip clip = replacement ? replacement : cue == Cue.Shatter ? audio.structureShatter :
            cue == Cue.Impact ? audio.debrisImpact :
            cue == Cue.OrbitRelease && audio.gravityWellRelease ? audio.gravityWellRelease : audio.debrisScatter;
        if (!clip) return;
        // Reserve one voice per cue so a burst of rubble cannot mask the first heavy hit.
        int voice = channel != 4 && speakers[channel].isPlaying ? 3 : channel;
        if (channel == 4) speakers[voice].Stop();
        AudioSource source = speakers[voice];
        if (source.isPlaying) return;
        nextSound[channel] = now + 0.16;
        source.transform.position = point;
        source.pitch = 0.88f + (float)random.NextDouble() * 0.24f;
        float gain = Mathf.Lerp(0.28f,0.61f,Mathf.InverseLerp(3f,60f,speed));
        voiceGain[voice] = gain;
        float total=gain;
        for (int i=0;i<speakers.Length;i++)
            if (i!=voice && speakers[i].isPlaying) total+=voiceGain[i];
        float headroom=Mathf.Min(1f,.92f/total);
        float volume=source.outputAudioMixerGroup ? 1f : Mathf.Clamp01(SettingsMenu.GetSavedVolume()/100f);
        for (int i=0;i<speakers.Length;i++)
            if (i==voice || speakers[i].isPlaying) speakers[i].volume=voiceGain[i]*headroom*volume;
        source.clip = clip;
        source.Play();
    }

    private readonly System.Collections.Generic.Dictionary<int,Mesh> shapes=new();
    internal void StyleChunk(MeshFilter filter,int palette,int seed,Material source,Vector3 size)
    {
        bool glass=palette==(int)ColiseumFinish.Glass || source && (source.renderQueue>=3000 || (source.HasProperty("_Glass") && source.GetFloat("_Glass")>.5f));
        int variant=(glass ? 4 : 0)+((seed^(seed>>8)^(seed>>16))&3);
        int thinAxis=size.y<=size.x && size.y<=size.z ? 1 : size.x<size.z ? 0 : 2;
        int key=(palette*8+variant)*3+thinAxis;
        if (!shapes.TryGetValue(key,out var mesh))
        {
            mesh=MakeShard(variant,palette,thinAxis);
            shapes.Add(key,mesh);
        }
        filter.sharedMesh=mesh;
    }

    internal static Color Accent(CityImpactKind kind) => kind switch
    {
        CityImpactKind.Attract => new Color(.6f,.15f,1.4f),
        CityImpactKind.Repel => new Color(.13f,1.3f,1.5f),
        CityImpactKind.Hollow => new Color(1.6f,.18f,.56f),
        CityImpactKind.Dwarf => new Color(1.6f,1.25f,.83f),
        CityImpactKind.Slice => new Color(.68f,.9f,1.6f),
        _ => new Color(1.4f,.49f,.16f)
    };

    // Each pool slot owns one reusable mesh. Clip the corners of the struck architectural
    // triangle and extrude its cut face, retaining the actual slope and winding of the hull.
    private readonly System.Collections.Generic.Dictionary<MeshFilter,Mesh> faceMeshes = new();
    private readonly System.Collections.Generic.List<Vector3> faceVertices = new(72);
    private readonly System.Collections.Generic.List<Vector4> faceUv = new(72);
    private readonly System.Collections.Generic.List<int> faceIndices = new(72);
    private readonly Vector3[] outline = new Vector3[6];
    private readonly Vector4[] outlineUV = new Vector4[6];

    internal void StyleFace(MeshFilter filter,Vector3[] points,int[] indices,System.Collections.Generic.List<Vector4> sourceUV,Vector3 hit,int palette,int seed)
    {
        int nearest=0;
        float best=float.PositiveInfinity;
        for (int i=0;i<indices.Length;i+=3)
        {
            Vector3 mid=(points[indices[i]]+points[indices[i+1]]+points[indices[i+2]])/3;
            float d=(mid-hit).sqrMagnitude;
            if (d<best) { best=d; nearest=i; }
        }
        Vector3 a=points[indices[nearest]], b=points[indices[nearest+1]], c=points[indices[nearest+2]];
        Vector3 normal=Vector3.Cross(b-a,c-a).normalized;
        float cut=.08f+(seed&7)*.014f;
        outline[0]=Vector3.Lerp(a,b,cut); outline[1]=Vector3.Lerp(b,a,cut);
        outline[2]=Vector3.Lerp(b,c,cut); outline[3]=Vector3.Lerp(c,b,cut);
        outline[4]=Vector3.Lerp(c,a,cut); outline[5]=Vector3.Lerp(a,c,cut);
        bool mapped=sourceUV.Count==points.Length;
        var uvA=mapped ? sourceUV[indices[nearest]] : new Vector4(0,0,1,palette);
        var uvB=mapped ? sourceUV[indices[nearest+1]] : new Vector4(1,0,1,palette);
        var uvC=mapped ? sourceUV[indices[nearest+2]] : new Vector4(0,1,1,palette);
        outlineUV[0]=Vector4.Lerp(uvA,uvB,cut); outlineUV[1]=Vector4.Lerp(uvB,uvA,cut);
        outlineUV[2]=Vector4.Lerp(uvB,uvC,cut); outlineUV[3]=Vector4.Lerp(uvC,uvB,cut);
        outlineUV[4]=Vector4.Lerp(uvC,uvA,cut); outlineUV[5]=Vector4.Lerp(uvA,uvC,cut);
        Vector4 midUV=(uvA+uvB+uvC)/3;
        Vector3 depth=normal*Mathf.Clamp(Mathf.Min((a-b).magnitude,(b-c).magnitude)*.12f,.18f,.9f);
        var bounds=new Bounds(outline[0],Vector3.zero);
        foreach (Vector3 p in outline) { bounds.Encapsulate(p); bounds.Encapsulate(p-depth); }
        Vector3 center=bounds.center;
        Vector3 span=Vector3.Max(bounds.size,Vector3.one*.001f);
        faceVertices.Clear(); faceUv.Clear(); faceIndices.Clear();
        void Vertex(Vector3 v,Vector4 uv)
        {
            v-=center;
            faceIndices.Add(faceVertices.Count);
            faceVertices.Add(new Vector3(v.x/span.x,v.y/span.y,v.z/span.z));
            faceUv.Add(uv);
        }
        for (int i=0;i<6;i++)
        {
            Vector3 p=outline[i],q=outline[(i+1)%6],mid=(a+b+c)/3;
            var uvP=outlineUV[i]; var uvQ=outlineUV[(i+1)%6];
            Vertex(mid,midUV); Vertex(p,uvP); Vertex(q,uvQ);
            Vertex(mid-depth,midUV); Vertex(q-depth,uvQ); Vertex(p-depth,uvP);
            // The fresh cut has its own edge coordinate. The two broad faces retain
            // the source UVs, including the Coliseum shader's material channels.
            Vector4 insetP=uvP+new Vector4(0,.12f,0,0), insetQ=uvQ+new Vector4(0,.12f,0,0);
            Vertex(p,uvP); Vertex(p-depth,insetP); Vertex(q,uvQ);
            Vertex(q,uvQ); Vertex(p-depth,insetP); Vertex(q-depth,insetQ);
        }
        if (!faceMeshes.TryGetValue(filter,out var mesh))
        {
            mesh=new Mesh{name="Cut architectural plate"};
            mesh.MarkDynamic();
            faceMeshes.Add(filter,mesh);
        }
        mesh.Clear(); mesh.SetVertices(faceVertices); mesh.SetUVs(0,faceUv); mesh.SetTriangles(faceIndices,0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds(); filter.sharedMesh=mesh;
    }

    private static Mesh MakeShard(int variant,int palette,int thinAxis)
    {
        var p=new[] {new Vector2(-.5f,-.28f), new Vector2(-.32f,-.5f),new Vector2(.37f,-.5f),
            new Vector2(.5f,-.34f),new Vector2(.46f,.32f),new Vector2(.23f,.5f),
            new Vector2(-.39f,.47f),new Vector2(-.5f,.24f)};
        if (variant>=4) p=new[]{new Vector2(-.5f,-.5f),new Vector2(.5f,-.26f+.12f*(variant-4)),new Vector2(-.18f+.09f*(variant-4),.5f)};
        else if (variant>0) p=new[]{new Vector2(-.5f,-.33f),new Vector2(.19f,-.5f),new Vector2(.5f,.08f*variant),new Vector2(.22f,.5f),new Vector2(-.3f,.42f-.1f*variant)};
        var vertices=new System.Collections.Generic.List<Vector3>();
        var uv=new System.Collections.Generic.List<Vector2>();
        var triangles=new System.Collections.Generic.List<int>();
        for(int i=0;i<p.Length;i++)
        {
            Vector2 a=p[i],b=p[(i+1)%p.Length];
            Vector3 top=new Vector3(a.x,0.5f,a.y),next=new Vector3(b.x,0.5f,b.y);
            int s=vertices.Count;
            vertices.Add(top);vertices.Add(next);vertices.Add(next-Vector3.up);vertices.Add(top-Vector3.up);
            uv.Add(Vector2.zero);uv.Add(Vector2.right);uv.Add(Vector2.one);uv.Add(Vector2.up);
            triangles.Add(s);triangles.Add(s+1);triangles.Add(s+2);triangles.Add(s);triangles.Add(s+2);triangles.Add(s+3);
            for(int face=0;face<2;face++)
            {
                float h=face==0 ? 0.5f : -0.5f;
                s=vertices.Count;
                vertices.Add(new Vector3(0,h,0));
                vertices.Add(new Vector3(a.x,h,a.y));
                vertices.Add(new Vector3(b.x,h,b.y));
                uv.Add(new Vector2(.5f,1));uv.Add(Vector2.zero);uv.Add(Vector2.right);
                triangles.Add(s);triangles.Add(s+(face==0 ? 2 : 1));triangles.Add(s+(face==0 ? 1 : 2));
            }
        }
        // The cut polygon lies in XZ. Align its narrow extrusion with the source
        // panel thickness so a vertical window shows a triangular face head-on.
        if (thinAxis!=1)
        {
            for (int i=0;i<vertices.Count;i++)
            {
                Vector3 v=vertices[i];
                vertices[i]=thinAxis==0 ? new Vector3(v.y,-v.x,v.z) : new Vector3(v.x,-v.z,v.y);
            }
        }
        var mesh=new Mesh{name="Broken hull slab"};
        mesh.SetVertices(vertices);mesh.SetUVs(0,uv.ConvertAll(v=>new Vector4(v.x,v.y,0,palette)));mesh.SetTriangles(triangles,0);
        mesh.RecalculateNormals();mesh.RecalculateBounds();
        return mesh;
    }

    internal void Dispose()
    {
        if (shardMesh) Release(shardMesh);
        if (wellShardMaterial) Release(wellShardMaterial);
        if (shardMaterial) Release(shardMaterial);
        foreach (var mesh in shapes.Values) Release(mesh);
        foreach (var mesh in faceMeshes.Values) Release(mesh);
    }

    private static void Release(Object item)
    {
        if (Application.isPlaying) Object.Destroy(item); else Object.DestroyImmediate(item);
    }
}
