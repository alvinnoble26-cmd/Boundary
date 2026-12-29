using UnityEngine;
using UnityEngine.SceneManagement;

// Presentation of a replicated arrival. The shell has no physics or network identity.
internal sealed class ColiseumRespawnPod : MonoBehaviour
{
    private Transform shell, exhaust;
    private LineRenderer releaseRing;
    private Material hull, metal, glass, light;


    internal static ColiseumRespawnPod Create(Scene scene)
    {
        var root=new GameObject("Star containment bubble");
        SceneManager.MoveGameObjectToScene(root,scene);
        var pod=root.AddComponent<ColiseumRespawnPod>();
        pod.Build();
        return pod;
    }

    private void Build()
    {
        hull=new Material(Resources.Load<Shader>("Boundary/StarContainment")) { name="Rose containment panels" };
        metal=Finish("Titanium seams",new Color(.13f,.045f,.15f),.88f,.04f);
        glass=Finish("Magenta viewport",new Color(.31f,.035f,.34f),.55f,1.2f);
        light=Finish("Pod plasma",new Color(1,.22f,.66f),.13f,2.1f);
        shell=new GameObject("Segmented descent shell").transform;
        shell.SetParent(transform,false);
        Ellipsoid("Pressure hull",Vector3.zero,new Vector3(2.8f,2.66f,2.8f),hull);
        Ellipsoid("Viewport housing",new Vector3(0,.2f,-1.21f),new Vector3(1.88f,1.23f,.46f),metal);
        Ellipsoid("Rose quartz cockpit",new Vector3(0,.21f,-1.41f),new Vector3(1.61f,.99f,.31f),glass);
        Ellipsoid("Cockpit core",new Vector3(0,.24f,-1.56f),new Vector3(.91f,.25f,.09f),light);
        for(int side=-1;side<=1;side+=2)
        {
            var window=Ellipsoid("Side navigation port",new Vector3(side*1.31f,.12f,-.12f),
                new Vector3(.23f,.56f,.82f),metal);
            Ellipsoid("Port light",window.localPosition+Vector3.right*side*.10f,new Vector3(.12f,.31f,.56f),light);
        }
        Loop(shell,"Equatorial weld",1.385f,0,.095f,metal);
        Loop(shell,"Lower light band",1.265f,-.54f,.048f,light);
        for(int i=0;i<3;i++)
        {
            var seam=Loop(shell,"Meridian plate seam",1.395f,0,.033f,metal);
            seam.transform.localRotation=Quaternion.Euler(90,60*i,0);
            seam.transform.localScale=new Vector3(1,1,.96f);
        }
        exhaust=Ellipsoid("Warp exhaust",Vector3.down*1.57f,new Vector3(.67f,1.6f,.67f),light);
        releaseRing=Loop(transform,"Arrival wave",1,0,.095f,light);
    }

    private static Material Finish(string label,Color color,float metallic,float glow)
    {
        var shader=Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var mat=new Material(shader){name=label};
        if(mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor",color); else mat.color=color;
        mat.SetFloat("_Metallic",metallic);
        if(mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness",.76f);
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor",color*glow);
        return mat;
    }

    private Transform Ellipsoid(string label,Vector3 position,Vector3 size,Material material)
    {
        var obj=GameObject.CreatePrimitive(PrimitiveType.Sphere);
        var col=obj.GetComponent<Collider>();
        col.enabled=false;
        Destroy(col);
        obj.name=label;
        obj.transform.SetParent(shell,false);
        obj.transform.localPosition=position;
        obj.transform.localScale=size;
        obj.GetComponent<Renderer>().sharedMaterial=material;
        return obj.transform;
    }

    private static LineRenderer Loop(Transform parent,string label,float radius,float height,float width,Material mat)
    {
        var t=new GameObject(label).transform;
        t.SetParent(parent,false);
        var line=t.gameObject.AddComponent<LineRenderer>();
        line.useWorldSpace=false; line.loop=true; line.sharedMaterial=mat;
        line.widthMultiplier=width; line.positionCount=56;
        for(int i=0;i<56;i++)
        {
            float a=i*(2*Mathf.PI/56);
            line.SetPosition(i,new Vector3(radius*Mathf.Sin(a),height,radius*Mathf.Cos(a)));
        }
        return line;
    }

    internal void Contain(Vector3 center,bool contained)
    {
        if(gameObject.activeSelf && !contained)
            ImpactJuice.Sparks(transform.position,Vector3.up,Color.white,Color.magenta,26,7,19,.16f,.48f);
        transform.position=center;
        transform.localScale=Vector3.one*.82f;
        shell.localRotation=Quaternion.Euler(0,Time.time*24,0);
        exhaust.gameObject.SetActive(false);
        releaseRing.enabled=false;
        if(gameObject.activeSelf!=contained) gameObject.SetActive(contained);
    }
    private void OnDestroy() {Destroy(hull); Destroy(metal); Destroy(glass); Destroy(light);}
}

internal sealed class AlienRematerialization : MonoBehaviour
{
    private Transform image;
    private LineRenderer scan,baseRing;
    private readonly LineRenderer[] lattice=new LineRenderer[6];
    private bool opening;
    private AudioSource reassembly;
    private LineRenderer Beam(string label,bool loop,int count,float width,Color color)
    {
        var go=new GameObject(label);
        go.transform.SetParent(transform,false);
        var line=go.AddComponent<LineRenderer>(); line.useWorldSpace=false;
        line.sharedMaterial=ImpactJuice.GlowMaterial();line.loop=loop;line.positionCount=count;
        line.startColor=line.endColor=color;line.widthMultiplier=width;
        return line;
    }
    private readonly System.Collections.Generic.List<Mesh> baked=new();
    private double snapshot=-1;
    private float bottom,top;
    private readonly System.Collections.Generic.List<Material> skins=new();
    internal static AlienRematerialization Create(Transform fighter)
    {
        var go=new GameObject("Alien rematerializer");
        SceneManager.MoveGameObjectToScene(go,fighter.gameObject.scene);
        return go.AddComponent<AlienRematerialization>();
    }
    internal void Draw(Vector3 site,float remaining,bool waiting,double deadline,Transform fighter, Color? accent = null)
    {
        gameObject.SetActive(true);
        transform.position=site;
        if(snapshot!=deadline)
        {
            snapshot=deadline; opening=false;
            if(image) { image.gameObject.SetActive(false); Destroy(image.gameObject); }
            foreach(var mesh in baked) Destroy(mesh);
            baked.Clear();
            foreach(var m in skins) Destroy(m);
            skins.Clear(); bottom=float.PositiveInfinity; top=float.NegativeInfinity;
            var shader=Resources.Load<Shader>("Boundary/AlienAssembly");
            image=new GameObject("Skin reconstruction").transform;
            image.SetParent(transform,false);
            var tilt=fighter.Find("Visual/Tilt");
            foreach(var root in new[]{fighter.Find("Visual"),fighter.Find("eye")})
            {
                if(!root || !root.gameObject.activeInHierarchy) continue;
                foreach(var src in root.GetComponentsInChildren<Renderer>())
                {
                    if(!src.enabled || src.GetComponentInParent<PlayerOutlineCloneMarker>() || src.GetComponentInParent<PlayerHitFlashCloneMarker>()) continue;
                    Mesh mesh=null;
                    if(src is SkinnedMeshRenderer skin){mesh=new Mesh();skin.BakeMesh(mesh);baked.Add(mesh);}
                    else if(src is MeshRenderer && src.TryGetComponent<MeshFilter>(out var filter)) mesh=filter.sharedMesh;
                    if(!mesh) continue;
                    var part=new GameObject(src.name);
                    part.transform.SetParent(image,false);
                    PlayerMovement.UprightPartPose(fighter,tilt,src.transform,out var position,out var rotation);
                    part.transform.localPosition=position-fighter.position;
                    part.transform.rotation=rotation;
                    part.transform.localScale=src.transform.lossyScale;
                    part.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var draw=part.AddComponent<MeshRenderer>();
                    var materials=src.sharedMaterials;
                    for(int m=0;m<materials.Length;m++)
                    {
                        var original=materials[m];
                        var assembly=new Material(shader);
                        if (accent.HasValue) assembly.SetColor("_Accent", accent.Value);
                        if(original)
                        {
                            string tex=original.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
                            if(original.HasProperty(tex)) { assembly.mainTexture=original.GetTexture(tex); assembly.mainTextureScale=original.GetTextureScale(tex); assembly.mainTextureOffset=original.GetTextureOffset(tex); }
                            if(original.HasProperty("_BaseColor")) assembly.SetColor("_Tint",original.GetColor("_BaseColor"));
                            else if(original.HasProperty("_Color")) assembly.SetColor("_Tint",original.color);
                        }
                        skins.Add(assembly); materials[m]=assembly;
                    }
                    draw.sharedMaterials=materials;
                    bottom=Mathf.Min(bottom,draw.bounds.min.y-site.y); top=Mathf.Max(top,draw.bounds.max.y-site.y);
                    var props=new MaterialPropertyBlock();
                    src.GetPropertyBlock(props); draw.SetPropertyBlock(props);
                }
            }
            if(!scan)
            {
                baseRing=Beam("Hexagonal emitter array",true,6,.055f,new Color(.18f,1,.8f));
                for(int i=0;i<6;i++) lattice[i]=Beam("Projection filament",false,3,.023f,new Color(.28f,.72f,1));
                scan=gameObject.AddComponent<LineRenderer>();
                scan.sharedMaterial=ImpactJuice.GlowMaterial(); scan.loop=true; scan.useWorldSpace=false;
                scan.startColor=scan.endColor=Color.cyan; scan.widthMultiplier=.055f;scan.positionCount=32;
            }
        }
        float progress=Mathf.SmoothStep(0,1,1-Mathf.Clamp01(remaining/1.25f));
        image.gameObject.SetActive(waiting && progress>0);
        float plane=Mathf.Lerp(bottom-.02f,top+.04f,progress);
        foreach(var material in skins) material.SetFloat("_Plane",site.y+plane);
        scan.enabled=remaining<1.35f && remaining>-.4f;
        baseRing.enabled=scan.enabled;
        for(int i=0;i<6;i++)
        {
            var line=lattice[i]; line.enabled=waiting && progress>0;
            float a=i*Mathf.PI/3;
            Vector3 axis=new Vector3(Mathf.Sin(a),0,Mathf.Cos(a));
            var emitter=axis*1.22f+Vector3.up*bottom;
            baseRing.SetPosition(i,emitter);
            if(line.enabled)
            {
                line.SetPosition(0,emitter);
                line.SetPosition(1,emitter+Vector3.up*.32f-axis*.08f);
                line.SetPosition(2,axis*.4f+Vector3.up*plane);
            }
        }
        if(progress>0 && waiting && !opening)
        {
            opening=true;
            SfxManager.PlayReassembly(ref reassembly,transform,remaining);
            ImpactJuice.Sparks(site+Vector3.up*bottom,Vector3.up,Color.cyan,Color.white,18,2,5,.12f,.38f);
        }
        for(int i=0;scan.enabled && i<32;i++)
        {
            float a=i*Mathf.PI/16;
            scan.SetPosition(i,new Vector3(Mathf.Sin(a)*.92f,plane,Mathf.Cos(a)*.92f));
        }
        if(!waiting && opening)
        {
            opening=false;
            if(reassembly) reassembly.Stop();
            if(scan.enabled) { scan.startColor=Color.white; SfxManager.PlayRescueArrival(site); }
        }
        if(waiting) scan.startColor=Color.cyan;
    }
    private void OnDestroy(){foreach(var mesh in baked) Destroy(mesh);foreach(var mat in skins) Destroy(mat);}
}
