using UnityEngine;
using UnityEngine.UI;
using static UnityEngine.Mathf;

// One static UI mesh per illustration. No textures, materials or extra cameras per badge.
internal sealed class AscentShopArt : MaskableGraphic
{
    internal enum Design { Card, Stage, Cup, Shard, Check, Spark, Spin, Flip, Wave, Capsule }
    static readonly Color Night = new Color32(6,13,48,255);
    static readonly Color Ice = new Color32(137,249,255,255);
    static readonly Color Amber = new Color32(255,178,34,255);
    Design design;
    VertexHelper mesh;
    int rank;

    internal void SetCapsule(int dots,Color paint)
    {
        if(rank==dots && color==paint) return;
        rank=dots;
        color=paint;
        SetVerticesDirty();
    }

    internal static RectTransform Draw(Transform parent,Design kind,Color paint,float x,float y,float width,float height)
    {
        var go=new GameObject(kind==Design.Capsule?"EZ Road eye":"EZ "+kind,typeof(RectTransform),typeof(CanvasRenderer));
        go.layer=parent.gameObject.layer;
        go.transform.SetParent(parent,false);
        var graphic=go.AddComponent<AscentShopArt>();
        graphic.raycastTarget=false;
        graphic.design=kind;
        graphic.color=paint;
        EZ.Center(graphic.rectTransform,new Vector2(width,height),new Vector2(x,y));
        return graphic.rectTransform;
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        mesh=vh;
        float x=rectTransform.rect.width*.5f,y=rectTransform.rect.height*.5f;
        switch(design)
        {
            case Design.Card: Backdrop(x,y,false); break;
            case Design.Stage: Backdrop(x,y,true); break;
            case Design.Capsule: Capsule(x); break;
            case Design.Cup: Trophy(x); break;
            case Design.Shard: Shard(x); break;
            case Design.Spin:
            case Design.Flip:
            case Design.Wave:
                MotionArrow(x,y);
                break;
            case Design.Check:
                Stroke(new(-x*.8f,0),new(-x*.22f,-x*.55f),x*.34f,color);
                Stroke(new(-x*.32f,-x*.56f),new(x*.84f,x*.66f),x*.34f,color);
                break;
            case Design.Spark:
                for(int i=0;i<4;i++)
                {
                    var axis=Dir(i*PI*.5f);
                    Tri(axis*x,Dir(i*PI*.5f+.7854f)*x*.23f,Vector2.zero,color);
                    Tri(axis*x,Vector2.zero,Dir(i*PI*.5f-.7854f)*x*.23f,color);
                }
                break;
        }
        mesh=null;
    }

    static Vector2 Dir(float angle)=>new(Cos(angle),Sin(angle));
    static Color Alpha(Color c,float alpha) { c.a=alpha; return c; }

    void Tri(Vector2 a,Vector2 b,Vector2 c,Color paint)
    {
        int n=mesh.currentVertCount;
        mesh.AddVert(a,paint,Vector2.zero);
        mesh.AddVert(b,paint,Vector2.zero);
        mesh.AddVert(c,paint,Vector2.zero);
        mesh.AddTriangle(n,n+1,n+2);
    }

    void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color bottom,Color top)
    {
        int n=mesh.currentVertCount;
        mesh.AddVert(a,bottom,Vector2.zero);
        mesh.AddVert(b,bottom,Vector2.zero);
        mesh.AddVert(c,top,Vector2.zero);
        mesh.AddVert(d,top,Vector2.zero);
        mesh.AddTriangle(n,n+1,n+2);
        mesh.AddTriangle(n,n+2,n+3);
    }

    void Stroke(Vector2 a,Vector2 b,float width,Color paint)
    {
        var edge=Vector2.Perpendicular(b-a).normalized*(width*.5f);
        Quad(a-edge,b-edge,b+edge,a+edge,paint,paint);
    }

    void Oval(float y,float rx,float ry,Color paint,int count=36)
    {
        Vector2 c=new(0,y),scale=new(rx,ry);
        var from=c+new Vector2(rx,0);
        for(int i=1;i<=count;i++)
        {
            var to=c+Vector2.Scale(Dir(i*2*PI/count),scale);
            Tri(c,from,to,paint);
            from=to;
        }
    }

    // Small, pooled Road rows use the eye in a single vector mesh rather than
    // running a separate 3D camera for each visible reward.
    void Capsule(float r)
    {
        Color pearl=Color.Lerp(color,Color.white,.8f);
        Oval(0,r*.92f,r*.92f,Night);
        Oval(0,r*.88f,r*.88f,color);
        Oval(0,r*.82f,r*.82f,Night);
        int points=rank switch {2=>4,3=>6,4=>4,5=>10,_=>0};
        for(int i=0;i<points;i++)
        {
            float a=rank==2 ? (i<2?1:-1)*(i%2==0?70:110)*Deg2Rad : i*2*PI/points;
            var d=new Vector2(Sin(a),Cos(a))*r;
            var v=Vector2.Perpendicular(d)*.17f;
            var tip=d*(rank==2 || i%2==0?1.1f:.92f);
            Tri(d*.67f-v,tip,d*.54f,pearl);
            Tri(d*.54f,tip,d*.67f+v,color);
        }
        for(int i=0;i<8;i++)
        {
            float a=PI*.25f*i;
            Stroke(Dir(a-.23f)*r*.69f,Dir(a+.23f)*r*.69f,r*.16f,i%3==1?pearl:color);
        }
        if(rank==4)
            for(int i=0;i<12;i++) Stroke(Dir(i*.23f)*r*.91f,Dir((i+1)*.23f)*r*.91f,r*.09f,pearl);
        Oval(0,r*.55f,r*.55f,pearl);
        Oval(0,r*.48f,r*.48f,Night);
        Oval(0,r*.34f,r*.29f,color);
        Oval(0,r*.18f,r*.18f,Night);
        Oval(r*.1f,r*.075f,r*.075f,Color.white,10);
    }

    void Backdrop(float x,float y,bool stage)
    {
        // Offset the vanishing point behind the character. Keep the name and price strips dark.
        var top=Color.Lerp(Night,color,stage?.22f:.38f);
        var mid=Color.Lerp(Night,color,stage?.64f:.82f);
        float focus=stage?34:6;
        float bottom=stage?-y:-y+15, ceiling=stage?y:y-15;
        Quad(new(-x,bottom),new(x,bottom),new(x,focus),new(-x,focus),Night,mid);
        Quad(new(-x,focus),new(x,focus),new(x,ceiling),new(-x,ceiling),mid,top);
        for(int side=-1;side<=1;side+=2)
        {
            Color stripe=Alpha(Color.white,.095f);
            for(int i=-2;i<=2;i++)
            {
                float h=focus+i*y*.34f;
                Tri(new(0,focus),new(side*x,h-y*.08f),new(side*x,h+y*.06f),stripe);
            }
            // Printed half-tone edge, fading towards the centre.
            for(int i=0;i<5;i++)
            for(int j=0;j<6;j++)
            {
                float dx=side*(x-9-i*10-(j%2)*4);
                float dy=(stage?y-16:66)-j*10;
                float radius=2.6f-.36f*i;
                Quad(new(dx-radius,dy),new(dx,dy-radius),new(dx+radius,dy),new(dx,dy+radius),
                    Alpha(Color.white,.28f),Alpha(Color.white,.12f));
            }
        }
        if(!stage)
        {
            Quad(new(-x,71),new(x,94),new(x,y-15),new(-x,y-15),Alpha(Night,.6f),Alpha(Night,.16f));
            Stroke(new(-x,71),new(x,94),2,Alpha(Color.white,.25f));
            return;
        }
        // Floating victory dais with a glowing rim and a shadow directly under the model.
        Oval(-97,170,22,Night,64);
        Oval(-90,170,22,color,64);
        Oval(-87,170,22,Night,64);
        Oval(-87,153,18,Alpha(Ice,.86f),64);
        Oval(-87,145,16,Color.Lerp(Night,color,.44f),64);
        Oval(-87,84,10,Alpha(Night,.48f));
    }

    // Different silhouettes make the three moves readable even when animation is reduced.
    void MotionArrow(float x,float y)
    {
        Vector2 Path(float t)
        {
            if(design==Design.Wave) return new(x*(2*t-1),y*(.44f*Sin(2*PI*t)-.24f+t*.5f));
            var dir=Dir((design==Design.Flip ? 1.15f : .63f)*PI-1.68f*PI*t);
            return Vector2.Scale(dir,design==Design.Flip ? new(x*.66f,y*.87f) : new(x*.92f,y*.42f));
        }
        Vector2 from=Path(0),direction=Vector2.right;
        for(int i=1;i<=36;i++)
        {
            float t=i/36f;
            Vector2 to=Path(t);
            direction=(to-from).normalized;
            Stroke(from-direction*.5f,to+direction*.5f,1+t*6,Alpha(color,.12f+.88f*t));
            from=to;
        }
        var wing=Vector2.Perpendicular(direction)*12;
        Tri(from+direction*15,from-direction*5+wing,from-direction*5-wing,color);
    }

    void Shard(float x)
    {
        Vector2 top=new(0,x),bottom=new(0,-x),left=new(-x*.73f,x*.12f),right=new(x*.73f,x*.12f);
        Vector2 pivot=new(-x*.18f,x*.23f);
        Tri(top,left,pivot,Color.white);
        Tri(top,pivot,right,Ice);
        Tri(left,bottom,pivot,new Color32(23,183,253,255));
        Tri(pivot,bottom,right,new Color32(55,102,239,255));
        Stroke(left,bottom,x*.09f,Ice);
        Stroke(bottom,right,x*.09f,Ice);
    }

    void Trophy(float x)
    {
        var light=new Color32(255,240,129,255);
        var shade=new Color32(238,97,18,255);
        for(int sign=-1;sign<=1;sign+=2)
        {
            Vector2 a=new(sign*.42f*x,.56f*x), b=new(sign*.84f*x,.56f*x);
            Vector2 c=new(sign*.71f*x,.14f*x), d=new(sign*.3f*x,-.06f*x);
            Stroke(a,b,x*.117f,light);
            Stroke(b,c,x*.112f,Amber);
            Stroke(c,d,x*.11f,shade);
        }
        Stroke(new(0,-.15f*x),new(0,-.61f*x),.23f*x,Amber);
        Quad(new(-.51f*x,.73f*x),new(.51f*x,.73f*x),new(.39f*x,.07f*x),new(-.39f*x,.07f*x),light,Amber);
        Tri(new(-.39f*x,.07f*x),new(.39f*x,.07f*x),new(0,-.32f*x),Amber);
        Tri(new(0,-.32f*x),new(.39f*x,.07f*x),new(.51f*x,.73f*x),shade);
        Stroke(new(-.57f*x,.76f*x),new(.57f*x,.76f*x),x*.1f,light);
        Stroke(new(-.34f*x,.61f*x),new(-.28f*x,.25f*x),x*.062f,Color.white);
        Quad(new(-.42f*x,-.72f*x),new(.42f*x,-.72f*x),new(.28f*x,-.51f*x),new(-.28f*x,-.51f*x),shade,light);
        Stroke(new(-.48f*x,-.77f*x),new(.48f*x,-.77f*x),x*.11f,light);
        for(int i=0;i<5;i++)
        {
            float a=PI*.5f+i*PI*.4f;
            Vector2 center=new(0,.32f*x),tip=center+Dir(a)*x*.237f;
            Tri(center,tip,center+Dir(a-.6283f)*x*.113f,Night);
            Tri(center,center+Dir(a+.6283f)*x*.113f,tip,Night);
        }
    }
}
