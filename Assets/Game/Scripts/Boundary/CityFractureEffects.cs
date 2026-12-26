using UnityEngine;

// Five shared impact voices plus a spatial source carried by each pooled solid.
internal sealed class CityFractureEffects
{
    internal enum Cue { Shatter, Scatter, Impact, OrbitRelease }
    private readonly ColiseumAudio audio = ColiseumAudio.Bank;
    private AudioClip glassBreak, sliceBreak, clatter;
    private AudioClip[] ruptures;
    private int lastRupture=-1;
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
        clatter = Resources.Load<AudioClip>("Boundary/RubbleClatter");
        ruptures = new[] { Resources.Load<AudioClip>("Boundary/HullRuptureA"),
            Resources.Load<AudioClip>("Boundary/HullRuptureB"), Resources.Load<AudioClip>("Boundary/HullRuptureC") };
        sliceBreak = Resources.Load<AudioClip>("Boundary/SliceBreak");
        shardMaterial = new Material(Resources.Load<Shader>("Boundary/CityShardBurst"));
        const int count = 38;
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
        shardMesh.bounds = new Bounds(Vector3.zero, Vector3.one*52);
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
            source.spatialBlend=.83f;
            source.minDistance=22;
            source.maxDistance=155;
            source.dopplerLevel=0;
            source.priority=85;
            source.outputAudioMixerGroup=AudioSettingsInitializer.Master;
            source.rolloffMode=AudioRolloffMode.Linear;
            speakers[i]=source;
        }
    }

    internal static AudioSource AddPieceVoice(GameObject go)
    {
        var source=go.AddComponent<AudioSource>();
        source.playOnAwake=false;
        source.outputAudioMixerGroup=AudioSettingsInitializer.Master;
        source.spatialBlend=.9f;
        source.rolloffMode=AudioRolloffMode.Linear;
        source.minDistance=12;
        source.maxDistance=105;
        source.dopplerLevel=0;
        source.priority=145;
        return source;
    }

    internal void SoundPiece(AudioSource source,CityChunkState state,bool glass,float speed,bool landing)
    {
        if (!source || !audio || !Application.isPlaying || (landing && speed<1.5f)) return;
        float bulk=Mathf.Clamp01(state.size.x*state.size.y*state.size.z/16f);
        int lane=landing ? 73 : 70;
        float variant=CityFractureRules.Noise(state.seed,lane);
        AudioClip clip=glass ? glassBreak :
            landing ? (bulk>.35f || speed>18 ? audio.debrisImpact : clatter) :
            IsSlice(state) ? sliceBreak :
            variant<.33f ? clatter : variant<.67f ? audio.debrisScatter : audio.structureShatter;
        if (!clip) return;
        // Stagger the transients and give the bigger plates a deeper resonance.
        // The main crack has its own reserved voice even in a full-pool collapse.
        source.clip=clip;
        source.pitch=Mathf.Lerp(1.18f,.78f,bulk)+.24f*(CityFractureRules.Noise(state.seed,lane+1)-.5f);
        float gain=landing ? Mathf.Lerp(.09f,.34f,Mathf.InverseLerp(1.5f,26f,speed)) : .115f;
        source.volume=gain*(source.outputAudioMixerGroup ? 1f : Mathf.Clamp01(SettingsMenu.GetSavedVolume()/100f));
        source.PlayDelayed(landing ? 0 : .16f*CityFractureRules.Noise(state.seed,lane+2));
    }

    internal static bool IsSlice(CityChunkState state)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        return state.impact==CityImpactKind.Slice;
#else
        return false;
#endif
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
        shardProperties.SetFloat("_BurstSeed",(float)random.NextDouble()*127f);
        shardProperties.SetVector("_Impulse",Vector3.ClampMagnitude(direction*.3f,22f));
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
        if (!replacement && ruptures!=null && cue==Cue.Shatter)
        {
            lastRupture=(lastRupture+1+random.Next(0,ruptures.Length-1))%ruptures.Length;
            replacement=ruptures[lastRupture];
        }
        if (!replacement && clatter && cue==Cue.Impact && speed<32f) replacement=clatter;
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
        float gain = cue==Cue.Shatter ? Mathf.Lerp(.52f,.86f,Mathf.InverseLerp(18f,76f,speed)) :
            Mathf.Lerp(0.28f,0.61f,Mathf.InverseLerp(3f,60f,speed));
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
        WriteMesh(filter);
    }

    private void WriteMesh(MeshFilter filter)
    {
        if (!faceMeshes.TryGetValue(filter,out var mesh))
        {
            mesh=new Mesh{name="Cut architectural plate"};
            mesh.MarkDynamic();
            faceMeshes.Add(filter,mesh);
        }
        mesh.Clear(); mesh.SetVertices(faceVertices); mesh.SetUVs(0,faceUv); mesh.SetTriangles(faceIndices,0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds(); filter.sharedMesh=mesh;
    }

    // A plate has a convex, seeded perimeter and two parallel walking faces.
    // Use the source atlas island, never the whole atlas, for the exposed skin.
    private readonly Vector2[] rim=new Vector2[8];
    private readonly System.Collections.Generic.List<Vector3> trimPoints=new();
    private readonly System.Collections.Generic.List<Vector4> trimUv=new();
    private readonly System.Collections.Generic.List<int> trimIndices=new();
    private readonly ClipVertex[] clipA=new ClipVertex[12], clipB=new ClipVertex[12];
    private struct ClipVertex { internal Vector3 point; internal Vector4 uv; }

    internal void StylePlate(MeshFilter filter, MeshFilter trim, Mesh decoration, Mesh atlas,
        Vector3 size, int palette, int seed)
    {
        float Cut(int lane) => Mathf.Lerp(.035f,.455f,CityFractureRules.Noise(seed,lane));
        rim[0]=new(-.5f+Cut(51),-.5f); rim[1]=new(.5f-Cut(52),-.5f);
        rim[2]=new(.5f,-.5f+Cut(53)); rim[3]=new(.5f,.5f-Cut(54));
        rim[4]=new(.5f-Cut(55),.5f); rim[5]=new(-.5f+Cut(56),.5f);
        rim[6]=new(-.5f,.5f-Cut(57)); rim[7]=new(-.5f,-.5f+Cut(58));
        int count=8;
        // Cut whole corners off some slabs, leaving wedges and pentagons.
        if (Cut(59)<.26f)
        {
            rim[1]=rim[2]; rim[2]=rim[4]; rim[3]=rim[6]; rim[4]=rim[7];
            count=Cut(60)<.2f ? 4 : 5;
        }
        int thin=size.y<=size.x && size.y<=size.z ? 1 : size.x<size.z ? 0 : 2;
        int u=(thin+1)%3,v=(thin+2)%3;
        Vector3 Point(Vector2 p,float h)
        {
            var result=Vector3.zero;
            result[u]=p.x; result[v]=p.y; result[thin]=h;
            return result;
        }
        Vector2 lo=Vector2.zero,hi=Vector2.one;
        if (atlas)
        {
            atlas.GetUVs(0,trimUv);
            if (trimUv.Count>0)
            {
                lo=hi=trimUv[0];
                foreach (var uv in trimUv) { lo=Vector2.Min(lo,uv); hi=Vector2.Max(hi,uv); }
            }
        }
        void Vertex(Vector2 p,float h)
        {
            faceIndices.Add(faceVertices.Count);
            faceVertices.Add(Point(p,h));
            faceUv.Add(new Vector4(Mathf.Lerp(lo.x,hi.x,p.x+.5f),Mathf.Lerp(lo.y,hi.y,p.y+.5f),0,palette));
        }
        faceVertices.Clear(); faceIndices.Clear(); faceUv.Clear();
        for (int i=0;i<count;i++)
        {
            Vector2 a=rim[i],b=rim[(i+1)%count];
            Vertex(Vector2.zero,.5f); Vertex(a,.5f); Vertex(b,.5f);
            Vertex(Vector2.zero,-.5f); Vertex(b,-.5f); Vertex(a,-.5f);
            Vertex(a,.5f); Vertex(a,-.5f); Vertex(b,-.5f);
            Vertex(a,.5f); Vertex(b,-.5f); Vertex(b,.5f);
        }
        WriteMesh(filter);
        if (!trim || !decoration) return;

        // Select an actual patch of this storey's windows/trim. Project its
        // original triangles and packed palette UVs through the cut perimeter.
        decoration.GetVertices(trimPoints);
        decoration.GetUVs(0,trimUv);
        decoration.GetTriangles(trimIndices,0);
        int triangles=trimIndices.Count/3;
        int first=(int)(CityFractureRules.Noise(seed,62)*triangles);
        float best=-1;
        Vector3 center=default,normal=default;
        for (int j=0;j<triangles;j++)
        {
            int k=((first+j)%triangles)*3;
            int a=trimIndices[k],b=trimIndices[k+1],c=trimIndices[k+2];
            var cross=Vector3.Cross(trimPoints[b]-trimPoints[a],trimPoints[c]-trimPoints[a]);
            if (cross.sqrMagnitude<.000001f) continue;
            float score=Mathf.Min(cross.magnitude,2f)+(trimUv[a].w is 4 or 5 or 8 ? 4f : 0f);
            if (score<=best) continue;
            best=score;
            center=(trimPoints[a]+trimPoints[b]+trimPoints[c])/3;
            normal=cross.normalized;
            if (score>4.15f) break;
        }
        if (best<0) return;
        var right=Vector3.Cross(Mathf.Abs(normal.y)>.95f ? Vector3.forward : Vector3.up,normal).normalized;
        var up=Vector3.Cross(normal,right);
        faceVertices.Clear(); faceIndices.Clear(); faceUv.Clear();
        for (int i=0;i<trimIndices.Count;i+=3)
        {
            for (int k=0;k<3;k++)
            {
                int index=trimIndices[i+k];
                Vector3 delta=trimPoints[index]-center;
                clipA[k]=new ClipVertex {point=new Vector3(Vector3.Dot(delta,right)/size[u],
                    Vector3.Dot(delta,up)/size[v],Vector3.Dot(delta,normal)),uv=trimUv[index]};
            }
            if (Mathf.Abs(clipA[0].point.z)>.7f || Mathf.Abs(clipA[1].point.z)>.7f || Mathf.Abs(clipA[2].point.z)>.7f) continue;
            int n=3;
            var input=clipA; var output=clipB;
            for (int edge=0;edge<count && n>0;edge++)
            {
                var start=rim[edge]; var line=rim[(edge+1)%count]-start;
                var inward=new Vector2(-line.y,line.x);
                int written=0;
                ClipVertex prev=input[n-1];
                float d=Vector2.Dot(inward,(Vector2)prev.point-start);
                for (int k=0;k<n;k++)
                {
                    var next=input[k];
                    float e=Vector2.Dot(inward,(Vector2)next.point-start);
                    if ((d<0)!=(e<0))
                    {
                        float f=d/(d-e);
                        output[written++]=new ClipVertex {point=Vector3.Lerp(prev.point,next.point,f),
                            uv=Vector4.Lerp(prev.uv,next.uv,f)};
                    }
                    if (e>=0) output[written++]=next;
                    prev=next; d=e;
                }
                n=written;
                (input,output)=(output,input);
            }
            if (n<3) continue;
            int offset=faceVertices.Count;
            for (int k=0;k<n;k++)
            {
                var q=input[k];
                faceVertices.Add(Point(q.point,.512f+q.point.z*.014f));
                faceUv.Add(q.uv);
                if (k<2) continue;
                faceIndices.Add(offset); faceIndices.Add(offset+k-1); faceIndices.Add(offset+k);
            }
        }
        WriteMesh(trim);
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
