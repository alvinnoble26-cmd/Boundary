Shader "Boundary/Alien Metropolis"
{
 Properties
 {
    _Blackout("Sector blackout",Float)=0
    _Molten("Molten fault",Float)=0
    _Cell("Shared structural cell",Float)=0
    _Mode("Mode", Float)=0
    _Fracture("Foundation strain",Float)=0
    _Lantern("Neon emission",Float)=2.6
    _Paper("Window luminance",Float)=1.1
    _Fill("Obsidian fill",Float)=0.42
    _Rim("Rim light",Float)=0.35
    _Haze("Distance haze",Float)=0.35
    _Glow("Horizon glow",Float)=1.25
    _Horizon("Horizon tint",Color)=(1,0.32,0.085,1)
 }
 SubShader
 {
    Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
    Pass
    {
        Tags {"LightMode"="SRPDefaultUnlit"}
        Cull Off
        HLSLPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #pragma multi_compile_instancing
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _Horizon;
        float _Lantern,_Paper,_Fill,_Rim,_Haze,_Glow,_Mode,_Fracture,_Blackout,_Molten,_Cell;
        CBUFFER_END
        struct A {float3 p:POSITION; float3 n:NORMAL; float2 uv:TEXCOORD0; float2 kind:TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID};
        struct V {float4 p:SV_POSITION;float3 w:TEXCOORD0;half3 n:TEXCOORD1; float2 uv:TEXCOORD2;half kind:TEXCOORD3;float3 local:TEXCOORD4;};
        V vert(A a)
        {
            UNITY_SETUP_INSTANCE_ID(a);
            V v; v.w=TransformObjectToWorld(a.p);v.p=TransformWorldToHClip(v.w);
            v.local=a.p; v.n=TransformObjectToWorldNormal(a.n);v.uv=a.uv;v.kind=a.kind.x; return v;
        }
        float gridLine(float x,float width)
        {
            float f=abs(frac(x+0.5)-0.5);
            return 1-smoothstep(width,width+max(fwidth(x),0.004),f);
        }
        float hash21(float2 p)
        {
            float3 a=frac(float3(p.x,p.y,p.x)*0.1031);
            a+=dot(a,a.yzx+33.33);
            return frac((a.x+a.y)*a.z);
        }
        float noise2(float2 p)
        {
            float2 c=floor(p),f=frac(p); f=f*f*(3-2*f);
            return lerp(lerp(hash21(c),hash21(c+float2(1,0)),f.x),
                lerp(hash21(c+float2(0,1)),hash21(c+1),f.x),f.y);
        }
        float clouds(float2 uv)
        {
            return 0.54*noise2(uv)+0.26*noise2(uv*2.13+9)+0.13*noise2(uv*4.37+15)+0.07*noise2(uv*8.71);
        }
        float3 skyColor(float3 d)
        {
            float altitude=d.y;
            float az=atan2(d.z,d.x);
            float horizon=exp(-abs(altitude-0.025)*7.8);
            float3 sky=lerp(float3(0.08,0.075,0.17),float3(0.014,0.021,0.057),saturate(altitude*1.6));
            float dusk=saturate(dot(d,normalize(float3(0.7,0.05,0.6)))*0.6+0.4);
            sky+=horizon*_Glow*lerp(float3(0.10,0.22,0.32),_Horizon.rgb,dusk);
            float2 uv=float2(az*2.5,altitude*13.0);
            float vapor=clouds(uv+float2(clouds(uv*0.6)*1.9,0.3));
            sky+=smoothstep(0.37,0.78,vapor)*exp(-abs(altitude-0.10)*5)*lerp(float3(0.14,0.10,0.23),float3(0.67,0.32,0.21),dusk);
            float2 stars=float2(az*146,altitude*145);
            float star=(1-smoothstep(0.02,0.17,length(frac(stars)-0.5)))*step(0.978,hash21(floor(stars)));
            sky+=star*saturate(altitude*4)*float3(0.62,0.80,1.00);
            // A crisp eclipsed moon above the city. Spherical shading and a lit limb
            // keep it distinct from the lethal singularity directly below the player.
            float3 axis=normalize(float3(0.77,0.32,0.64));
            float3 right=normalize(cross(float3(0,1,0),axis)); float3 up=cross(axis,right);
            float2 q=float2(dot(d,right),dot(d,up))/0.138;
            float r=length(q);
            if(dot(d,axis)>0 && r<1.06)
            {
                float3 normal=float3(q,sqrt(saturate(1-dot(q,q))));
                float lit=saturate(dot(normal,normalize(float3(0.91,0.24,-0.10))));
                float continents=clouds(q*3.3)+0.2*sin(q.y*22+q.x*3);
                float3 moon=float3(0.092,0.105,0.163)+lit*(0.57+0.32*continents)*float3(0.70,0.72,0.83);
                sky=lerp(sky,moon,1-smoothstep(0.989,1.001,r));
                sky+=float3(0.66,0.85,1.05)*exp(-abs(r-1)*79)*(0.12+lit*0.9);
            }
            return sky;
        }
        half4 frag(V i):SV_Target
        {
            float3 view=normalize(_WorldSpaceCameraPos.xyz-i.w);
            if(_Mode>3.5) return half4(3.2,0.71,0.14,1);
            if(_Mode>2.5) return half4(skyColor(-view),1);
            if(_Mode>0.5)
            {
                float2 p=i.uv*2-1; float r=length(p); clip(1-r);
                if(_Mode>1.5){clip(r-0.995);return half4(1.3,0.38,0.17,1);}
                float angle=atan2(p.y,p.x), gas=0.5+0.5*cos(r*270+4*sin(angle*4-r*24+_Time.y*0.25));
                float disk=exp(-abs(r-0.49)*14)*(0.17+gas*0.83);
                return half4((disk*float3(0.79,0.18,0.48)+exp(-abs(r-0.31)*104)*float3(2.6,1.2,0.59))*smoothstep(0.299,0.313,r),1);
            }
            float k=i.kind;
            float3 n=normalize(i.n);
            float2 uv=i.uv;
            // Metric UVs on batched metal, world-scaled coordinates on instanced cells.
            if(_Cell>0.5)
                uv=abs(n.y)>0.55 ? i.w.xz : float2(abs(n.x)>0.68 ? i.w.z : i.w.x,i.w.y);
            float ndl=saturate(dot(n,normalize(float3(-0.43,0.83,0.36))));
            float rim=pow(1-saturate(abs(dot(n,view))),2.6)*_Rim;
            float seams=max(gridLine(uv.x/3.5,0.009),gridLine(uv.y/2.8,0.012));
            float3 metal=lerp(float3(0.072,0.097,0.155),float3(0.24,0.28,0.34),saturate(ndl*0.70+_Fill*0.45));
            float3 c=metal*(1-seams*0.55)+rim*float3(0.11,0.26,0.42);
            float light=1-saturate(_Blackout)*0.96;
            if(k>9.5) // Nonslip titanium decks, radial insets and repeating expansion joints
                c=(0.16+0.76*c)*(1-seams*0.39)+float3(0.015,0.030,0.038)*gridLine(uv.x*0.73+uv.y*0.73,0.07);
            else if(k>8.5) c*=0.52;
            else if(k>7.5) c=lerp(float3(1.0,0.12,0.028),float3(1.75,0.84,0.22),0.35+0.35*cos((uv.x+uv.y)*7))*_Lantern;
            else if(k>6.5) c*=0.29;
            else if(k>3.5) // Three distinct emissive navigation hues.
                c=(k<4.5 ? float3(0.025,0.90,1.36) : k<5.5 ? float3(1.23,0.12,0.83) : float3(1.55,0.39,0.065))*(_Lantern*light+0.025);
            else if(k>2.5) c*=0.65+0.18*gridLine(uv.y*1.7,0.06);
            else if(k>1.5)
            {
                float2 wuv=uv*float2(1.15,0.83);
                float2 w=abs(frac(wuv)-0.5);
                float id=hash21(floor(wuv));
                float windows=(1-smoothstep(0.21,0.36,w.x))*(1-smoothstep(0.12,0.28,w.y))*step(0.37,id);
                float3 tint=lerp(float3(0.03,0.47,0.78),float3(1.14,0.45,0.13),step(0.71,id));
                c=c*0.63+windows*tint*(0.25+id)*_Paper*light;
            }
            else if(k>0.5) c=c*1.3+0.06;
            float fault=abs(frac((i.w.y+0.38*sin(i.w.x*1.5+i.w.z)+0.16*sin(i.w.x*4.5))*0.40)-0.5);
            c+=float3(3.1,0.65,0.105)*(1-smoothstep(0.005,0.032,fault))*max(_Fracture,_Molten);
            float haze=_Haze*smoothstep(45,420,distance(i.w,_WorldSpaceCameraPos.xyz));
            return half4(lerp(c,float3(0.22,0.24,0.35),haze),1);
        }
        ENDHLSL
    }
 }
}
