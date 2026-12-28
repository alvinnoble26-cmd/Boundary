using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class SkinPreview3D
{
    Transform reactor, iris, rim, innerRotor, stabilizer;
    Transform[] plates, chips, fins;
    Transform halo, crescent;
    int reactorTier = -1;
    Material plasma, enamel;
    List<Mesh> rotorMeshes;
    Color alloy;
    internal Material ReactorSky()
    {
        var mat=new Material(Resources.Load<Shader>("AscentSky"));
        previewMaterials.Add(mat);
        return mat;
    }

    // Build a bevelled section of a torus in the camera-facing XY plane.
    Mesh Shell(float radius,float thickness,float depth,float span,int segments)
    {
        var vertices=new List<Vector3>();
        var triangles=new List<int>();
        for(int i=0;i<=segments;i++)
        {
            float a=(i/(float)segments-.5f)*span*Mathf.Deg2Rad;
            for(int j=0;j<8;j++)
            {
                float b=(j+.5f)*Mathf.PI/4;
                float r=radius+Mathf.Cos(b)*thickness;
                vertices.Add(new Vector3(Mathf.Sin(a)*r,Mathf.Cos(a)*r,Mathf.Sin(b)*depth));
                if(i==0) continue;
                int x=(i-1)*8+j, y=(i-1)*8+(j+1)%8;
                triangles.Add(x); triangles.Add(y); triangles.Add(x+8);
                triangles.Add(y); triangles.Add(y+8); triangles.Add(x+8);
            }
        }
        if(span<360) for(int i=1;i<7;i++)
        {
            int e=segments*8;
            triangles.Add(0); triangles.Add(i); triangles.Add(i+1);
            triangles.Add(e); triangles.Add(e+i+1); triangles.Add(e+i);
        }
        var mesh=new Mesh {name="Forge ring"};
        mesh.SetVertices(vertices); mesh.SetTriangles(triangles,0); mesh.RecalculateNormals();
        rotorMeshes.Add(mesh);
        return mesh;
    }

    internal void BuildReactor(int chapter,int tier=0,bool portrait=false)
    {
        rotorMeshes=new List<Mesh>();
        int resolution=portrait?352:640;
        texture=new RenderTexture(resolution,resolution,16,RenderTextureFormat.ARGB32)
            {antiAliasing=2,name=portrait?"Ascent portrait":"Ascent reactor"};
        texture.Create();
        var target=GetComponent<RawImage>();
        target.texture=texture;
        target.raycastTarget=false;
        previewWorld=new GameObject("Capsule studio"){hideFlags=HideFlags.HideAndDontSave};
        previewWorld.transform.position=new Vector3(9000+20*(nextPreviewIndex++%200),-12000,9000);
        modelPivot=new GameObject("Reactor").gameObject;
        reactor=modelPivot.transform;
        reactor.SetParent(previewWorld.transform,false);
        var shader=Resources.Load<Shader>("AscentForge");
        Material Coat(Color color,float glow=0)
        {
            var m=new Material(shader){color=color};
            m.SetFloat("_Glow",glow);
            (previewMaterials??=new List<Material>()).Add(m);
            return m;
        }
        Transform Part(string label,Transform parent,Mesh mesh,Material paint,float z=0,float angle=0)
        {
            var go=new GameObject(label,typeof(MeshFilter),typeof(MeshRenderer));
            var t=go.transform;
            t.SetParent(parent,false);
            t.localPosition=Vector3.forward*z;
            t.localRotation=Quaternion.Euler(0,0,angle);
            go.GetComponent<MeshFilter>().sharedMesh=mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial=paint;
            return t;
        }
        alloy=Color.Lerp(new Color32(87,143,215,255),new Color32(242,248,255,255),chapter/17f);
        var dark=Coat(new Color32(18,36,73,255));
        var pearl=Coat(new Color32(223,245,255,255));
        var white=Coat(Color.white,1);
        var bronze=Coat(new Color32(255,178,51,255));
        plasma=Coat(Color.cyan,1);
        enamel=Coat(alloy);
        Transform Ball(string name,Material m,float z,Vector3 scale) =>
            CreatePrimitive(name,PrimitiveType.Sphere,new Vector3(0,0,z),scale,Vector3.zero,m).transform;
        Ball("Power cell",plasma,0,Vector3.one*1.49f);
        Ball("Visor",dark,.56f,new Vector3(1.15f,1.04f,.55f));
        Part("Lens bezel",reactor,Shell(.55f,.066f,.06f,360,52),pearl,.59f);
        Part("Lens strip",reactor,Shell(.46f,.018f,.016f,360,56),plasma,.74f);
        iris=Ball("Sensor",plasma,.839f,new Vector3(.49f,.39f,.09f));
        var pupil=Ball("Optic",dark,.884f,new Vector3(.25f,.24f,.044f));
        pupil.SetParent(iris,true);
        var glint=Ball("Reflection",white,.916f,Vector3.one*.096f);
        glint.localPosition+=new Vector3(.067f,.064f,0);
        glint.SetParent(iris,true);
        rim=Part("Main bearing",reactor,Shell(.92f,.11f,.25f,360,64),dark);
        innerRotor=Part("Flywheel",reactor,Shell(.79f,.036f,.08f,360,64),plasma,.26f);
        stabilizer=Part("Magnetic cage",reactor,Shell(1.235f,.024f,.022f,360,90),plasma);
        // One silhouette per tier, independent of the chapter in which it was earned.
        int count=8;
        plates=new Transform[count];
        var panel=Shell(.914f,.17f,.255f,310f/count,10);
        var inset=Shell(.91f,.072f,.038f,225f/count,8);
        var seam=Shell(.918f,.024f,.029f,150f/count,8);
        var clamp=Shell(1.237f,.054f,.05f,14,5);
        for(int i=0;i<count;i++)
        {
            var t=plates[i]=Part("Shield",rim,panel,i%3==1?pearl:enamel,0,i*360f/count);
            Part("Vent",t,inset,dark,.246f);
            Part("Thruster",t,seam,plasma,.285f);
            Part("Magnet",stabilizer,clamp,i%2==0?bronze:pearl,0,360f*i/count);
        }
        var tab=Shell(.683f,.06f,.054f,19,6);
        for(int i=0;i<8;i++) Part("Lock",innerRotor,tab,i%2==0?bronze:pearl,.15f,i*45f);
        chips=new Transform[12];
        var chip=Shell(.02f,.012f,.032f,150,3);
        for(int i=0;i<chips.Length;i++) chips[i]=Part("Debris",reactor,chip,i%2==0?plasma:pearl);
        // Glowing inset blades share one faceted mesh. An upgrade reconfigures the
        // existing rig between swipes without rebuilding the render target.
        var blade=new Mesh{name="Reactor prism"};
        blade.vertices=new[]{new Vector3(0,.47f,0),new Vector3(.16f,.04f,0),new Vector3(0,-.15f,0),
            new Vector3(-.16f,.04f,0),new Vector3(.025f,.085f,.155f),new Vector3(0,.06f,-.1f)};
        blade.triangles=new[]{0,1,4,1,2,4,2,3,4,3,0,4,1,0,5,2,1,5,3,2,5,0,3,5};
        blade.RecalculateNormals();
        rotorMeshes.Add(blade);
        halo=Part("Corona",reactor,Shell(1.088f,.026f,.03f,360,72),plasma);
        crescent=Part("Eclipse arc",halo,Shell(1.11f,.094f,.07f,158,44),pearl,.06f);
        fins=new Transform[10];
        for(int i=0;i<fins.Length;i++)
        {
            var fin=fins[i]=Part("Prism",halo,blade,enamel);
            var inlay=Part("Prism light",fin,blade,plasma,.092f);
            inlay.localScale=new Vector3(.31f,.8f,.62f);
        }
        SetReactorTier(tier);
        SetLayer(previewWorld);
        CreateLightingAndCamera();
        previewCamera.backgroundColor=Color.clear;
        previewCamera.farClipPlane=12;
    }

    // Ion has the bare mechanical eye. Prism has twin refracting wings, Nova
    // a three-point turbine, Eclipse a tilted crescent and Supernova a sunburst.
    internal void SetReactorTier(int tier)
    {
        if(reactorTier==tier) return;
        reactorTier=tier;
        int count=tier switch {1=>4,2=>6,3=>4,4=>10,_=>0};
        halo.gameObject.SetActive(tier>0);
        crescent.gameObject.SetActive(tier==3);
        for(int i=0;i<fins.Length;i++)
        {
            var fin=fins[i];
            fin.gameObject.SetActive(i<count);
            if(i>=count) continue;
            float angle=tier==1 ? (i<2?1:-1)*(i%2==0?70:110) : 360f*i/count;
            float length=tier switch {1=>.86f,2=>i%2==0?1f:.38f,3=>.55f,_=>i%2==0?1.05f:.54f};
            fin.localRotation=Quaternion.Euler(0,0,angle);
            fin.localPosition=fin.localRotation*Vector3.up*1.045f+Vector3.forward*.13f;
            fin.localScale=new Vector3(tier==1?1.29f:tier==3?.65f:1,length,1);
        }
    }

    internal void Charge(float time,float progress,float impulse,float release,Vector2 aim,Color color,bool animate)
    {
        float t=animate?time:0;
        if(!animate) { impulse=0; aim=Vector2.zero; }
        float sweep=progress*90+impulse*27+release*138;
        float orbit=(reactorTier==1?.48f:.32f)*Mathf.Sin(t*1.15f)+aim.x*.23f;
        float spin=reactorTier switch {
            1=>11*Mathf.Sin(t*2.1f)+impulse*15,
            2=>-t*29-sweep*1.24f,
            3=>t*18+sweep*.65f,
            4=>t*43+sweep*1.72f,
            _=>0
        };
        halo.localRotation=Quaternion.Euler(reactorTier==3?23:0,reactorTier==1?Mathf.Sin(t*2)*22:0,spin);
        float expansion=1+impulse*.07f+release*.54f;
        halo.localScale=new Vector3(expansion,expansion,1);
        if(reactorTier==3) orbit*=.62f;
        float distance=(reactorTier==0?5.95f:6.32f)-impulse*.36f+release*1.7f;
        previewCamera.transform.localPosition=new Vector3(Mathf.Sin(orbit)*distance,.48f*Mathf.Cos(t),Mathf.Cos(orbit)*distance);
        previewCamera.transform.LookAt(previewWorld.transform.position);
        reactor.localPosition=new Vector3(aim.x*.09f,aim.y*.09f+.045f*Mathf.Sin(t*3)+(progress>.7f?.1f:0),0);
        reactor.localRotation=Quaternion.Euler(aim.y*16,aim.x*12,impulse*6);
        plasma.color=color;
        enamel.color=Color.Lerp(alloy,color,reactorTier==0?.56f:.82f);
        float blink=animate?Mathf.Clamp01(Mathf.Abs(Mathf.Repeat(t,3.4f)-2.7f)*13):1;
        iris.localScale=new Vector3(.49f,.39f*Mathf.Max(.08f,blink)*(1-release),.09f)*(1+impulse*.19f);
        iris.localPosition=new Vector3(.12f*aim.x,.11f*aim.y,.839f);
        rim.localRotation=Quaternion.Euler(0,0,t*9+progress*84-impulse*19);
        innerRotor.localRotation=Quaternion.Euler(0,0,-t*35-progress*140);
        stabilizer.localRotation=reactorTier==3 ? Quaternion.Euler(62,10,-t*44-sweep) :
            Quaternion.Euler(29*Mathf.Sin(t*2),35*Mathf.Cos(t*1.3f),-t*43-sweep*.44f);
        for(int i=0;i<plates.Length;i++)
        {
            var part=plates[i];
            float lift=reactorTier switch {
                1=>Mathf.Abs((part.localRotation*Vector3.up).x),
                2=>.6f+.4f*Mathf.Cos(i*Mathf.PI*.75f-t*4),
                3=>i%2==0?1:.15f,4=>1,_=>0
            };
            part.localPosition=part.localRotation*Vector3.up*(progress*.15f+impulse*.08f+release*1.4f+lift*(.055f+impulse*.09f));
        }
        for(int i=0;i<chips.Length;i++)
        {
            float a=i*2.4f+t*(.72f+i%3*.23f);
            float radius=(1.33f+.12f*Mathf.Sin(t*3+i))*(1-release);
            chips[i].localPosition=new Vector3(Mathf.Cos(a)*radius,Mathf.Sin(a)*radius,Mathf.Sin(i+t)*.58f);
            chips[i].localRotation=Quaternion.Euler(t*78,i*23,t*90);
        }
        reactor.localScale=Vector3.one*(1-release*.88f);
    }

    Vector2? entranceStart;
    internal void Entrance(float t,string id)
    {
        if(reducedMotion || !modelPivot || dragging || pose>0) return;
        float lift=Mathf.Sin(t*Mathf.PI), rest=1-t;
        float spin=id=="turtle"?720:id=="flipshred"?360:id=="solmolt"?205:55;
        float roll=id=="flipshred"?360*rest:id=="burponaut"?Mathf.Sin(t*18)*rest*25:
            id=="beard"?lift*11:id=="stripes"?lift*-23:0;
        // Move the full camera image so fast landings cannot clip against the texture's top edge.
        var frame=(RectTransform)transform;
        entranceStart??=frame.anchoredPosition;
        float drop=id=="sun_ducker" || id=="solmolt"?rest*rest*.24f:
            id=="burponaut"?(.12f+.04f*Mathf.Sin(t*20))*rest:
            id=="flipshred"?.155f*lift:id=="beard"?.105f*lift:.058f*lift;
        frame.anchoredPosition=entranceStart.Value+new Vector2(id=="stripes"?-rest*rest*frame.rect.width*.48f:0,frame.rect.height*drop);
        modelPivot.transform.localRotation=Quaternion.Euler(pitch,yaw+spin*rest,roll);
        float squash=id=="turtle"?.53f*lift:id=="beard"?.16f*Mathf.Exp(-95*(t-.76f)*(t-.76f)):0;
        modelPivot.transform.localScale=new Vector3(1,1-squash,1)*(1-lift*(id=="flipshred"?.19f:.07f));
    }
}
