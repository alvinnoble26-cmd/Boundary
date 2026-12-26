using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

// A suit is made of three vertex-painted meshes. Build once per appearance, then
// animate the two rigid accessory pivots without touching the player's transform.
internal sealed class AscentSuit : MonoBehaviour
{
    static readonly Color32 Ink = Paint(0x101932), Trim = Paint(0x354063), White = Paint(0xe3f7ff);
    static Color32 Paint(int rgb, bool lit=false) =>
        new((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,lit ? (byte)255 : (byte)0);

    Material enamel;
    readonly Mesh[] parts = new Mesh[3];
    Transform gear, lights;
    string style;
    internal string Style => style;
    bool animate;
    float clock;

    internal static AscentSuit Create(Transform parent,string id)
    {
        var root = new GameObject("EquippedSkin") { layer=parent.gameObject.layer };
        root.transform.SetParent(parent,false);
        var suit = root.AddComponent<AscentSuit>();
        suit.style=id;
        suit.animate=PlayerPrefs.GetInt("ascent.motion",1)!=0;
        suit.enamel=new Material(Resources.Load<Shader>("AscentEnamel")) {name="Ascent enamel"};
        suit.Build();
        suit.Sample(0);
        return suit;
    }

    Transform Finish(Shape form,int slot,string label,Vector3 pivot)
    {
        var group=new GameObject(label) {layer=gameObject.layer};
        group.transform.SetParent(transform,false);
        group.transform.localPosition=pivot;
        var mesh=parts[slot]=form.Bake(label,pivot);
        group.AddComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=group.AddComponent<MeshRenderer>();
        renderer.sharedMaterial=enamel;
        renderer.shadowCastingMode=ShadowCastingMode.Off;
        renderer.receiveShadows=false;
        return group.transform;
    }

    void Build()
    {
        var shell=new Shape();
        var ornament=new Shape();
        var glow=new Shape();
        var (baseColor,accentColor,lightColor)=style switch {
            "road-250" => (0xf69a26,0xffdc66,0x99fff9), // underground engineer
            "road-1000" => (0xd9f5fa,0x3166c9,0x62ffec), // air courier
            "rare-1" => (0x794cce,0xe79bff,0x79fff9),
            "rare-2" => (0xe34e27,0xffbb25,0xfff396),
            "rare-3" => (0x16558d,0x12bbbf,0x84fff5),
            "rare-4" => (0x5b2544,0xe63c36,0xff9d30),
            "epic-1" => (0x33246f,0x8b5af4,0x54faff),
            "epic-2" => (0xffedc4,0xf4a426,0xfff188),
            _ => throw new System.ArgumentException("Unknown suit",nameof(style))
        };
        Color32 body=Paint(baseColor), accent=Paint(accentColor), neon=Paint(lightColor,true);
        bool epic=style.StartsWith("epic-",System.StringComparison.Ordinal);
        bool deep=style=="rare-3", work=style=="road-250", fire=style=="rare-4";
        float faceY=deep?.29f:.33f;
        var pivot=new Vector3(0,.33f,0);
        // Flexible undersuit, enamel breastplate, segmented boots and gorget.
        shell.Pod(Ink,0,-.31f,0,.415f,.65f,.39f);
        shell.Pod(body,0,-.26f,0,.446f,.325f,.412f,.64f);
        shell.Pod(accent,0,-.10f,0,.458f,.108f,.425f,.6f);
        shell.Pod(Ink,0,-.054f,0,.464f,.080f,.43f,.57f);
        shell.Pod(Trim,0,-.61f,0,.393f,.091f,.377f,.48f);
        shell.Pod(accent,0,-.653f,0,.39f,.035f,.368f);
        shell.Pod(Ink,0,-.284f,.402f,.145f,.145f,.037f,.42f,45);
        shell.Pod(neon,0,-.284f,.438f,.084f,.084f,.016f,.38f,45);
        shell.Pod(White,0,-.265f,.453f,.027f,.042f,.01f);
        for(int s=-1;s<=1;s+=2)
        {
            shell.Pod(body,s*.164f,-.789f,.026f,.196f,.203f,.34f,.66f);
            shell.Pod(Ink,s*.17f,-.912f,.044f,.191f,.075f,.321f,.52f);
            shell.Pod(accent,s*.17f,-.805f,.342f,.109f,.025f,.03f);
            shell.Pod(Trim,s*.414f,-.332f,0,.119f,.254f,.165f,.74f,s*8);
            shell.Pod(body,s*.455f,-.20f,.019f,.136f,.172f,.192f,.63f,s*10);
            shell.Pod(accent,s*.473f,-.176f,.181f,.082f,.055f,.026f,.54f,s*10);
            for(int j=0;j<3;j++) shell.Pod(Trim,s*(.196f-.023f*j),-.397f-.046f*j,.37f,.057f,.013f,.023f,.55f,s*12);
        }
        // Helmet and recessed glass. The eyes are a separate blink pivot.
        shell.Pod(body,0,.361f,0,.501f,.485f,.46f,deep?1:.73f);
        shell.Pod(accent,0,faceY,.269f,.469f,.287f,.25f,deep?1:.7f);
        shell.Pod(Ink,0,faceY,.304f,.446f,.25f,.251f,deep?1:.69f);
        shell.Pod(Trim,0,faceY+.132f,.474f,.315f,.062f,.055f);
        for(int s=-1;s<=1;s+=2)
        {
            shell.Pod(Trim,s*.478f,.334f,0,.077f,.173f,.171f);
            shell.Pod(accent,s*.511f,.334f,0,.065f,.119f,.118f);
            shell.Pod(neon,s*.559f,.334f,0,.022f,.067f,.064f);
            if(!deep)
            {
                glow.Pod(neon,s*.16f,faceY,.541f,.048f,work?.053f:.095f,.034f,.72f,
                    fire?s*37:epic?s*21:0);
                glow.Pod(White,s*.149f,faceY+.029f,.572f,.019f,.026f,.008f);
            }
            shell.Pod(accent,s*.267f,.155f,.476f,.062f,.012f,.021f,.5f,s*20);
        }
        switch(style)
        {
            case "road-250":
                shell.Pod(accent,0,.615f,.03f,.548f,.272f,.51f,.73f);
                shell.Pod(body,0,.57f,.09f,.598f,.056f,.559f,.62f);
                shell.Pod(Trim,0,.712f,.477f,.159f,.143f,.10f);
                shell.Pod(neon,0,.712f,.556f,.099f,.09f,.038f);
                pivot=new Vector3(.4f,.57f,-.08f);
                ornament.Rod(Ink,pivot,new(.52f,.999f,-.1f),.024f);
                ornament.Pod(neon,.52f,1,-.1f,.054f,.054f,.054f);
                for(int i=-2;i<=2;i++) shell.Pod(Ink,i*.085f,-.125f,.415f,.021f,.049f,.01f,.48f,-24);
                break;
            case "road-1000":
                shell.Pod(accent,0,.675f,.229f,.111f,.17f,.206f,.44f,45);
                shell.Pod(neon,0,.69f,.406f,.057f,.084f,.024f,.5f,45);
                for(int s=-1;s<=1;s+=2)
                {
                    for(int i=0;i<3;i++)
                        ornament.Fin(i==1?accent:White,new(.38f*s,.34f-.14f*i,-.14f),
                            new((.875f-.065f*i)*s,.83f-.26f*i,-.35f),.118f);
                    shell.Pod(accent,.38f*s,.49f,.328f,.039f,.23f,.067f,.66f,-s*37);
                }
                break;
            case "rare-1":
                for(int s=-1;s<=1;s+=2)
                {
                    ornament.Fin(accent,new(.28f*s,.60f,0),new(.48f*s,1.038f,-.06f),.184f);
                    ornament.Fin(Ink,new(.31f*s,.699f,.058f),new(.44f*s,.962f,.019f),.096f);
                    ornament.Pod(neon,.355f*s,.778f,.111f,.04f,.06f,.025f,.6f,-s*25);
                    for(int j=0;j<2;j++) shell.Rod(White,new(s*.29f,.256f-.05f*j,.489f),new(s*.54f,.29f-.13f*j,.48f),.012f);
                }
                shell.Pod(neon,0,.636f,.437f,.086f,.086f,.038f,.45f,45);
                break;
            case "rare-2":
                for(int i=0;i<13;i++)
                {
                    float theta=i*2*PI/13;
                    var dir=new Vector3(Cos(theta),Sin(theta),0);
                    var c=new Vector3(0,.33f,-.233f);
                    ornament.Fin(i%2==0?body:accent,c+.382f*dir,c+dir*(.68f+.054f*(i%2)),.147f);
                }
                shell.Pod(accent,0,.657f,.383f,.137f,.142f,.071f);
                shell.Pod(neon,0,.663f,.44f,.071f,.074f,.022f);
                break;
            case "rare-3":
                shell.Pod(White,0,.207f,.32f,.456f,.235f,.207f);
                shell.Pod(Ink,0,.303f,.429f,.392f,.206f,.133f);
                glow.Pod(accent,0,.309f,.545f,.129f,.129f,.028f);
                glow.Pod(neon,0,.309f,.569f,.079f,.079f,.026f);
                ornament.Fin(body,new(0,.69f,-.06f),new(-.195f,1.068f,-.203f),.189f);
                for(int s=-1;s<=1;s+=2)
                {
                    ornament.Fin(accent,new(.387f*s,.32f,0),new(.796f*s,.12f,-.18f),.122f);
                    for(int j=0;j<3;j++) shell.Pod(accent,s*(.316f+.036f*j),.547f,.302f-j*.059f,.018f,.088f,.024f,.7f,-s*20);
                }
                break;
            case "rare-4":
                shell.Pod(accent,0,.604f,.238f,.433f,.136f,.204f,.75f);
                for(int s=-1;s<=1;s+=2)
                {
                    shell.Fin(Ink,new(s*.316f,.665f,0),new(s*.53f,1.02f,.084f),.154f);
                    shell.Fin(neon,new(s*.424f,.837f,.042f),new(s*.53f,1.02f,.084f),.062f);
                    shell.Fin(body,new(.096f*s,.398f,.557f),new(.485f*s,.577f,.402f),.073f);
                }
                for(int i=-1;i<=1;i++)
                    ornament.Fin(i==0?neon:accent,new(i*.126f,.704f,.061f),new(i*.216f+.052f,1.147f-Abs(i)*.17f,-.154f),.115f);
                break;
            case "epic-1":
                pivot=new Vector3(0,.32f,-.16f);
                ornament.Ring(accent,pivot,.697f,.038f);
                ornament.Ring(neon,pivot,.771f,.011f);
                for(int i=0;i<6;i++)
                {
                    float angle=i*PI/3;
                    var p=pivot+new Vector3(Cos(angle),Sin(angle),0)*.701f;
                    ornament.Pod(i%2==0?neon:White,p.x,p.y,p.z,.074f,.074f,.054f,.35f,45);
                }
                for(int i=-1;i<=1;i++) shell.Fin(accent,new(i*.15f,.627f,.308f),
                    new(i*.267f,1.037f-Abs(i)*.145f,.26f),.09f);
                shell.Pod(neon,0,.751f,.4f,.072f,.126f,.035f,.45f);
                break;
            case "epic-2":
                pivot=new Vector3(0,.95f,-.03f);
                ornament.Ring(accent,pivot,.395f,.045f,65);
                ornament.Ring(neon,pivot,.292f,.019f,65);
                for(int s=-1;s<=1;s+=2)
                {
                    for(int i=0;i<4;i++) shell.Fin(i%2==0?White:accent,new(.29f*s,.235f-i*.119f,-.164f),
                        new(s*(.92f-.063f*i),.707f-i*.276f,-.235f),.113f);
                    shell.Fin(accent,new(.15f*s,.54f,.451f),new(.462f*s,.865f,.12f),.103f);
                }
                shell.Pod(accent,0,.583f,.427f,.094f,.152f,.092f,.42f,45);
                shell.Pod(neon,0,.613f,.512f,.047f,.063f,.025f);
                break;
        }
        Finish(shell,0,"Chassis",Vector3.zero);
        gear=Finish(ornament,1,"Crest",pivot);
        lights=Finish(glow,2,"Optics",new Vector3(0,faceY,.54f));
    }

    void Update()
    {
        if(animate) Sample(clock+=Time.unscaledDeltaTime);
    }

    internal void Sample(float t)
    {
        float wave=Sin(t*3.2f);
        float blink=SmoothStep(.09f,1,Abs(Repeat(t,3.9f)-3.52f)*11);
        lights.localScale=new Vector3(1,blink,1);
        gear.localRotation=style switch {
            "road-250"=>Quaternion.Euler(0,0,9*Sin(5*t)),
            "road-1000"=>Quaternion.Euler(7*wave,0,0),
            "rare-1"=>Quaternion.Euler(0,0,9*Pow(Max(0,Sin(t*4)),8)),
            "rare-2"=>Quaternion.Euler(0,0,16*t),
            "rare-3"=>Quaternion.Euler(0,13*Sin(t*2.4f),0),
            "rare-4"=>Quaternion.Euler(0,0,4*Sin(t*7)),
            "epic-1"=>Quaternion.Euler(0,15*wave,-36*t),
            _=>Quaternion.Euler(0,0,10*wave)
        };
        if(style=="rare-4") gear.localScale=new Vector3(1,1+.08f*Sin(9*t)+.035f*Sin(19*t),1);
        if(style=="epic-2") gear.localPosition=new Vector3(0,.953f+.044f*wave,-.03f);
    }

    void OnDestroy()
    {
        foreach(var mesh in parts) Release(mesh);
        Release(enamel);
    }

    static void Release(Object obj)
    {
        if(!obj) return;
        if(Application.isPlaying) Destroy(obj);
        else DestroyImmediate(obj);
    }

    sealed class Shape
    {
        readonly List<Vector3> vertices=new();
        readonly List<int> indices=new();
        readonly List<Color32> colors=new();

        void Row(int start,int count)
        {
            for(int j=0;j<count;j++)
            {
                int a=start+j,b=start+(j+1)%count;
                indices.Add(a); indices.Add(b); indices.Add(a+count);
                indices.Add(b); indices.Add(b+count); indices.Add(a+count);
            }
        }

        static float Curve(float x,float power)=>Sign(x)*Pow(Abs(x),power);
        internal void Pod(Color32 paint,float x,float y,float z,float rx,float ry,float rz,float curve=1,float angle=0)
        {
            var rot=Quaternion.Euler(0,0,angle);
            int count=rx>.29f?24:12;
            int rows=count/2;
            for(int i=0;i<=rows;i++)
            {
                float a=PI*(i/(float)rows-.5f);
                float radius=Curve(Max(.0001f,Cos(a)),curve);
                int start=vertices.Count;
                for(int j=0;j<count;j++)
                {
                    float b=j*2*PI/count;
                    vertices.Add(new Vector3(x,y,z)+rot*new Vector3(rx*radius*Curve(Sin(b),curve),
                        ry*Curve(Sin(a),curve),rz*radius*Curve(Cos(b),curve)));
                    colors.Add(paint);
                }
                if(i>0) Row(start-count,count);
            }
        }

        internal void Fin(Color32 paint,Vector3 a,Vector3 b,float width)=>Blade(paint,a,b,width,.005f,.46f);
        internal void Rod(Color32 paint,Vector3 a,Vector3 b,float width)=>Blade(paint,a,b,width,width,1);
        void Blade(Color32 paint,Vector3 a,Vector3 b,float width,float end,float depth)
        {
            Vector3 right=Vector3.Cross(b-a,Vector3.forward).normalized;
            Vector3 front=Vector3.Cross(right,b-a).normalized;
            int start=vertices.Count;
            for(int i=0;i<2;i++)
            for(int j=0;j<8;j++)
            {
                float angle=j*PI/4;
                vertices.Add((i==0?a:b)+(i==0?width:end)*(Sin(angle)*right+Cos(angle)*front*depth));
                colors.Add(paint);
            }
            Row(start,8);
        }

        internal void Ring(Color32 paint,Vector3 center,float radius,float width,float tilt=0)
        {
            var rotation=Quaternion.Euler(tilt,0,0);
            for(int i=0;i<=48;i++)
            {
                float a=2*PI*i/48;
                var radial=new Vector3(Cos(a),Sin(a),0);
                int start=vertices.Count;
                for(int j=0;j<8;j++)
                {
                    float b=PI*j/4;
                    vertices.Add(center+rotation*(radial*(radius+width*Sin(b))+Vector3.forward*(width*Cos(b))));
                    colors.Add(paint);
                }
                if(i>0) Row(start-8,8);
            }
        }

        internal Mesh Bake(string name,Vector3 pivot)
        {
            for(int i=0;i<vertices.Count;i++) vertices[i]-=pivot;
            var mesh=new Mesh {name=name};
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
