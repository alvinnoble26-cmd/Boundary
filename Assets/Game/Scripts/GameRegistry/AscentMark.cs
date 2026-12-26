using UnityEngine;
using UnityEngine.UI;
using static UnityEngine.Mathf;

// One untextured UI mesh for each crest or expression, shared by world-space
// callouts, lobby flair and shop previews. Coordinates are in a 200-unit box.
internal sealed class AscentMark : MaskableGraphic
{
    static readonly Color Ink=new(.04f,.073f,.16f), Snow=new(.96f,.99f,1), Pink=new(1,.37f,.53f);
    enum Design { Icon, Banner, Frame, Pennant, Insignia, Emote, Pulse, Badge, Trail, Mastery, Speed }
    Design design;
    int variant;
    Color paint, shade;
    VertexHelper mesh;
    bool motion, world;
    float age, duration;
    Camera viewer;

    internal static AscentMark Draw(Transform parent,AscentCatalog.Item item)
    {
        var go=new GameObject("Ascent "+item.name,typeof(RectTransform),typeof(CanvasRenderer));
        go.layer=parent.gameObject.layer;
        go.transform.SetParent(parent,false);
        var mark=go.AddComponent<AscentMark>();
        mark.rectTransform.sizeDelta=new Vector2(240,210);
        mark.raycastTarget=false;
        mark.motion=EZTheme.MotionEnabled && PlayerPrefs.GetInt("ascent.motion",1)!=0;
        mark.paint=AscentStyle.Tint(item.id);
        mark.shade=Color.Lerp(Ink,mark.paint,.27f);
        string category=item.id.Split('-')[0];
        mark.variant=item.id.StartsWith("road-",System.StringComparison.Ordinal) ? item.at/1000 : item.id[^1]-'0';
        mark.design=item.at switch {
            100=>Design.Trail, 150=>Design.Emote, 200=>Design.Banner, 400=>Design.Pulse, 800=>Design.Frame,
            >=2000=>Design.Badge,
            _=>category switch {
                "frame"=>Design.Frame, "insignia"=>Design.Insignia, "banner"=>Design.Banner,
                "pennant"=>Design.Pennant, "trail"=>Design.Trail, "emote"=>Design.Emote,
                "mastery"=>Design.Mastery, _=>Design.Icon
            }
        };
        mark.SetVerticesDirty();
        return mark;
    }

    internal static AscentMark InWorld(Transform anchor,AscentCatalog.Item item,bool knockout)
    {
        var go=new GameObject("Ascent callout",typeof(RectTransform),typeof(Canvas));
        go.layer=5;
        var canvas=go.GetComponent<Canvas>();
        canvas.renderMode=RenderMode.WorldSpace;
        go.transform.SetParent(anchor,false);
        go.transform.position=anchor.position+Vector3.up*(knockout?.48f:3.17f);
        go.transform.localScale=Vector3.one*(knockout?.017f:.0095f);
        var mark=Draw(go.transform,item);
        mark.duration=knockout?.84f:2.1f;
        mark.world=true;
        mark.viewer=Camera.main;
        return mark;
    }

    internal void Restart() => age=0;
    internal void ShowBriefly() => duration=2.1f;
    internal void SpeedLines()
    {
        design=Design.Speed;
        SetVerticesDirty();
    }

    void LateUpdate()
    {
        age+=duration>0 ? Time.deltaTime : Time.unscaledDeltaTime;
        if(duration>0)
        {
            if(age>=duration) { Destroy(transform.parent.gameObject); return; }
            if(world && viewer) transform.parent.rotation=viewer.transform.rotation;
            float envelope=Clamp01(Min(age*9,(duration-age)*6));
            canvasRenderer.SetAlpha(envelope);
            if(motion && design==Design.Emote)
                rectTransform.localScale=Vector3.one*(envelope+.1f*Sin(age*15)*Exp(-3*age));
        }
        if(motion && (design==Design.Emote || design==Design.Pulse || design==Design.Trail)) SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        mesh=vh;
        vh.Clear();
        float t=motion?age:.34f;
        if(design==Design.Speed)
        {
            // Taper toward the centre of the screen, well outside the aiming area.
            for(int i=0;i<(variant==1 ? 4 : 3);i++)
            {
                float y=64-i*46;
                Vector2 tip=new(variant==3 ? 63 : 87-i*18,y*.53f);
                Tri(new(-120,y+8),new(-120,y-8),tip,paint);
                Tri(new(-120,y+3),new(-120,y-3),tip*.85f,Snow);
            }
        }
        else if(design==Design.Emote) Face(t);
        else if(design==Design.Pulse) Pulse(world?t/.84f:Repeat(t,.15f+1f)/1.15f);
        else if(design==Design.Trail) Trail(t);
        else if(design==Design.Mastery) Mastery();
        else Crest();
        mesh=null;
    }

    static Vector2 Dir(float a)=>new(Cos(a),Sin(a));
    void Tri(Vector2 a,Vector2 b,Vector2 c,Color col)
    {
        int n=mesh.currentVertCount;
        mesh.AddVert(a,col,Vector2.zero);
        mesh.AddVert(b,col,Vector2.zero);
        mesh.AddVert(c,col,Vector2.zero);
        mesh.AddTriangle(n,n+1,n+2);
    }
    void Line(Vector2 a,Vector2 b,float w,Color col)
    {
        var side=Vector2.Perpendicular(b-a).normalized*(w*.5f);
        Tri(a-side,a+side,b+side,col);
        Tri(b+side,b-side,a-side,col);
    }
    void Disc(float x,float y,float rx,float ry,Color col,int count=28,float phase=0)
    {
        var c=new Vector2(x,y);
        for(int i=0;i<count;i++)
        {
            float a=i*2*PI/count+phase,b=(i+1)*2*PI/count+phase;
            Tri(c,c+new Vector2(rx*Cos(a),ry*Sin(a)),c+new Vector2(rx*Cos(b),ry*Sin(b)),col);
        }
    }
    void Arc(Vector2 center,float radius,float start,float sweep,float width,Color col)
    {
        int n=Max(6,CeilToInt(Abs(sweep)*radius*.14f));
        for(int i=0;i<n;i++)
        {
            var a=Dir(start+i*sweep/n);
            var b=Dir(start+(i+1)*sweep/n);
            float r=radius-width;
            Tri(center+a*r,center+a*radius,center+b*radius,col);
            Tri(center+a*r,center+b*radius,center+b*r,col);
        }
    }
    void Star(Vector2 c,float r,int points,Color col,float angle=0)
    {
        for(int i=0;i<points;i++)
        {
            float a=angle+i*2*PI/points;
            var tip=c+Dir(a)*r;
            Tri(c,c+Dir(a-PI/points)*r*.42f,tip,col);
            Tri(c,tip,c+Dir(a+PI/points)*r*.42f,col);
        }
    }

    void Face(float t)
    {
        float bounce=Sin(5*t);
        Disc(0,-3,74,74,Ink,48);
        Disc(0,0,69,69,paint,48);
        Disc(0,0,61,61,shade,48);
        Disc(0,-4,59,55,Ink,48);
        Arc(Vector2.zero,67,.74f,1.16f,3,Snow);
        for(int s=-1;s<=1;s+=2)
        {
            float x=s*25;
            Disc(s*38,-8,9,4,Pink);
            switch(variant)
            {
                case 0: // waving glove
                    if(s<0) Arc(new(x,8),13,.15f,2.85f,5,paint);
                    else Disc(x,13,6,11,paint);
                    break;
                case 1: Star(new(x,14),18+2*bounce,4,paint,t*s); break;
                case 2:
                    Disc(x,12,23,16,paint,8,PI/8);
                    Disc(x,13,19,12,Ink,8,PI/8);
                    Line(new(x-9+bounce*5,6),new(x+2+bounce*5,21),5,Snow);
                    break;
                case 3:
                    Arc(new(x,4),14,.12f,2.9f,6,paint);
                    Disc(s*(37+6*bounce),-17+6*bounce,5,10,paint);
                    break;
                case 4:
                    Line(new(s*9,6),new(s*41,24+3*bounce),8,paint);
                    Disc(x,5,6,7,Snow);
                    Tri(new(s*43,36),new(s*(57+6*bounce),88+6*bounce),new(s*18,53),paint);
                    break;
                case 5:
                    Arc(new(x,11),16,t*s*5,5.3f,5,paint);
                    Disc(x,11,5,5,Snow);
                    break;
                case 6:
                    Disc(x-7,17,9,10,paint);
                    Disc(x+7,17,9,10,paint);
                    Tri(new(x-15,14),new(x+15,14),new(x,-3-3*bounce),paint);
                    break;
            }
        }
        if(variant==0)
        {
            var hand=new Vector2(70+10*bounce,4+7*Cos(t*5));
            Disc(hand.x,hand.y,22,24,Ink);
            Disc(hand.x,hand.y,18,20,paint);
            for(int i=-2;i<=1;i++) Line(hand+new Vector2(i*7,4),hand+new Vector2(i*9+11*bounce,34-Abs(i)*3),7,paint);
            Arc(hand,44,.33f,1.19f,4,Snow);
            Arc(hand,54,.56f,.93f,3,paint);
        }
        else if(variant==2)
        {
            Line(new(-7,14),new(7,14),4,paint);
            Star(new(54,55),13+4*bounce,4,Snow);
        }
        else if(variant==3 || variant==5)
        {
            Disc(0,-22,variant==3?19:9,13+4*bounce,paint);
            Disc(0,-23,variant==3?14:5,8+3*bounce,Ink);
            return;
        }
        else if(variant==4)
        {
            Arc(new(0,-37),21,.28f,2.57f,5,Snow);
            return;
        }
        else Star(new(62,51+6*bounce),11,4,Snow,t);
        Arc(new(0,-3),24,PI+.29f,2.56f,6,Snow);
    }

    void Mastery()
    {
        // A winged medal with the earned objective at its centre.
        Color gold=new Color32(255,196,71,255);
        for(int side=-1;side<=1;side+=2)
        for(int i=0;i<3;i++)
        {
            float h=47-i*24;
            Tri(new Vector2(side*43,h),new Vector2(side*(116-i*11),h+20),new Vector2(side*52,h-32),i==1?gold:paint);
        }
        Disc(0,0,79,92,Ink,6,PI/2);
        Disc(0,0,74,86,gold,6,PI/2);
        Disc(0,0,67,79,shade,6,PI/2);
        Disc(0,0,59,69,Ink,6,PI/2);
        Star(new Vector2(0,-65),13,4,Snow);
        if(variant==1)
        {
            Arc(Vector2.zero,43,.44f,4.8f,6,paint);
            Star(Vector2.zero,37,5,gold,PI/2);
            Star(new Vector2(35,22),14,4,Snow);
        }
        else if(variant==2)
        {
            for(int side=-1;side<=1;side+=2)
                Arc(new Vector2(side*13,side*11),26,0,2*PI,8,side==1?paint:gold);
            Star(new Vector2(32,31),13,4,Snow);
        }
        else
        {
            Line(new Vector2(-29,-38),new Vector2(18,29),8,paint);
            Line(new Vector2(18,29),new Vector2(23,1),8,paint);
            Line(new Vector2(18,29),new Vector2(-11,22),8,paint);
            Star(new Vector2(26,37),17,5,gold,PI/2);
            Star(new Vector2(-29,-38),12,4,Snow);
        }
    }

    void Crest()
    {
        bool frame=design==Design.Frame;
        bool badge=design==Design.Badge;
        bool flag=design==Design.Banner || design==Design.Pennant;
        if(flag)
        {
            for(int s=-1;s<=1;s+=2)
            {
                Tri(new(0,42),new(119*s,42),new(88*s,0),paint);
                Tri(new(0,-42),new(119*s,-42),new(88*s,0),paint);
                Tri(new(0,42),new(0,-42),new(88*s,0),paint);
                for(int i=0;i<3;i++)
                    Line(new(s*(54+i*13),-27),new(s*(72+i*13),27),7,shade);
            }
        }
        int sides=frame?4:badge?6:design==Design.Insignia?8:48;
        float radius=flag?62:82;
        float angle=frame?PI/4:PI/2;
        Disc(0,-3,radius+4,radius+4,Ink,sides,angle);
        Disc(0,0,radius,radius,paint,sides,angle);
        Disc(0,0,radius-7,radius-7,shade,sides,angle);
        Disc(0,0,radius-14,radius-14,Ink,sides,angle);
        if(design==Design.Pennant)
            Tri(new(-34,-37),new(34,-37),new(0,-88),paint);
        if(badge)
        {
            for(int j=0;j<variant;j++)
            {
                var dir=Dir(j*2*PI/Max(20,variant)+PI/2);
                Line(dir*85,dir*92,4,j%5==0?Snow:paint);
            }
            return;
        }
        if(frame) for(int i=0;i<4;i++) Star(Dir(PI/4+i*PI/2)*74,13,4,Snow);
        if(design==Design.Insignia) for(int i=-1;i<=1;i++) Disc(i*14,-51,3,3,Snow);
        switch(variant)
        {
            case 0:
                if(flag) for(int i=-2;i<=2;i++) Line(new(i*13,-24),new(i*13,31-Abs(i)*11),10,paint);
                else for(int i=0;i<3;i++) Arc(new(0,-16),16+i*15,.42f,2.3f,7,paint);
                break;
            case 1:
                Star(Vector2.zero,45,4,paint);
                Star(new(24,24),14,4,Snow);
                Disc(0,0,9,9,Snow);
                break;
            case 2:
                Disc(0,0,21,21,paint);
                for(int i=0;i<10;i++) Line(Dir(i*PI/5)*26,Dir(i*PI/5)*39,5,paint);
                Disc(-5,6,6,6,Snow);
                break;
            case 3:
                for(int j=0;j<3;j++) for(int i=-6;i<6;i++)
                    Line(new(i*6,16*j-16+6*Sin(i*.55f)),new(i*6+6,16*j-16+6*Sin((i+1)*.55f)),6,j==1?Snow:paint);
                break;
            case 4:
                Disc(0,-11,24,23,paint);
                Tri(new(-24,-10),new(5,41),new(20,-11),paint);
                Tri(new(-12,-24),new(4,7),new(13,-24),Snow);
                break;
            case 5:
                Tri(new(16,42),new(-27,-4),new(6,-4),paint);
                Tri(new(-15,-42),new(27,4),new(-6,4),Snow);
                break;
            case 6:
                for(int i=-2;i<=2;i++) Line(new(i*14,-29+Abs(i)*7),new(i*14,32-Abs(i)*7),7,i==0?Snow:paint);
                break;
            case 7: Arc(Vector2.zero,34,0,2*PI,7,paint); Star(new(26,20),15,4,Snow); break;
            case 8: Disc(0,0,35,35,paint); Disc(13,8,29,29,Ink); Star(new(21,12),13,4,Snow); break;
        }
    }

    void Pulse(float t)
    {
        float burst=1-Pow(1-Clamp01(t),3);
        var fade=paint;
        fade.a=1-t;
        for(int i=0;i<3;i++)
        {
            float r=Max(0,burst*91-i*16);
            if(r>6) Arc(Vector2.zero,r,i*.33f,2*PI,Max(1,6-t*6),fade);
        }
        for(int i=0;i<16;i++)
        {
            var dir=Dir(i*PI/8+.15f*burst);
            float r=(i%2==0?95:75)*burst;
            Line(dir*r*.85f,dir*r,4*(1-t),fade);
        }
        Star(Vector2.zero,46*(1-t),6,fade,t);
    }

    void Trail(float t)
    {
        for(int strand=0;strand<2;strand++)
        {
            Vector2 last=default;
            for(int i=0;i<=42;i++)
            {
                float u=i/42f;
                var p=new Vector2(-93+180*u,(31+strand*9)*Sin(u*(4+variant)+t*3)+strand*12);
                if(i>0) Line(last,p,(strand==0?13:5)*u,strand==0?paint:Snow);
                last=p;
            }
            Disc(last.x,last.y,6,6,Snow);
        }
    }
}
