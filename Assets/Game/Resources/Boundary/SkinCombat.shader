Shader "Boundary/Skin Combat"
{
    Properties
    {
        _Style ("Stroke", Float) = 0
        _MainTex ("Scroll", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Style;
            float4 _MainTex_ST;
            struct Vertex { float4 vertex:POSITION; float2 tex:TEXCOORD0; half4 color:COLOR; };
            struct Surface { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            Surface vert(Vertex i)
            {
                Surface o;
                o.pos = UnityObjectToClipPos(i.vertex);
                o.color = i.color;
                o.uv = i.tex;
                return o;
            }
            float edge(float d) { return 1-smoothstep(-.012,.012,d); }
            half4 frag(Surface i):SV_Target
            {
                float2 p=i.uv*2-1;
                float r=length(p);
                float seed=i.color.r;
                float a=i.color.a;
                half3 gold=half3(1.95,.73,.079);
                half3 ink=half3(.012,.014,.034);
                half3 rose=half3(1.37,.033,.025);
                half3 paper=half3(1.04,.958,.83);
                if (_Style < .5)
                {
                    float rim=smoothstep(.58,.94,r);
                    float sparkle=1-smoothstep(.055,.18,length(p-float2(-.39,.51)));
                    half3 col=lerp(half3(.08,.57,.96),half3(1.18,.35,.06),saturate(p.x*.68-p.y*.72+.42));
                    return half4(col + .7*rim + sparkle,a*edge(r-.96)*(.09+.87*rim+sparkle));
                }
                if (_Style < 1.5)
                {
                    float tear=.067*sin(p.x*17)+.032*sin(p.x*42);
                    float shape=edge(max(abs(p.x)-.78,abs(p.y+.23*p.x)-.42+tear));
                    float ruling=1-smoothstep(.03,.048,abs(p.x+.33));
                    half3 c=seed<.12 ? rose : lerp(paper,half3(.13,.16,.3),ruling);
                    return half4(c,a*shape);
                }
                if (_Style < 2.5)
                {
                    float leaf=abs(p.y)*.58+abs(p.x)-.51;
                    float shine=1-smoothstep(0,.15,abs(p.x+.11));
                    return half4(lerp(half3(.06,.66,.55),gold+shine,step(.13,seed)),a*edge(leaf));
                }
                if (_Style < 3.5)
                {
                    float x=abs(p.x)/(.68+.27*sin(_Time.y*36+seed*29));
                    float2 uv=float2(x,p.y);
                    float2 part=uv-float2(.46,.23);
                    float2 wing=float2(.844*part.x+.536*part.y,-.536*part.x+.844*part.y);
                    float upper=length(wing*float2(1.91,3.48))-1;
                    float lower=length((uv-float2(.31,-.29))*float2(3,2.57))-1;
                    float d=min(min(upper,lower),length(uv*float2(11,2))-1);
                    float eclipse=length(uv-float2(.51,.26))-.139;
                    float rim=max(smoothstep(-.24,-.1,d),1-smoothstep(.028,.075,abs(eclipse)));
                    half3 enamel=lerp(ink,half3(.025,.82,.72),smoothstep(-.055,0,eclipse));
                    return half4(lerp(enamel,gold*1.24,rim),a*edge(d));
                }
                if (_Style < 4.5)
                {
                    float u=i.uv.x*2.3;
                    float fold=.86+.14*cos(u*6.2832);
                    float ruling=1-smoothstep(.033,.067,abs(frac(u*1.5)-.5));
                    float margin=1-smoothstep(.04,.08,abs(p.y-.59));
                    return half4(lerp(lerp(paper*fold,half3(.25,.29,.48),ruling),rose,margin),a);
                }
                if (_Style < 5.5)
                {
                    float u=i.uv.x + _MainTex_ST.z*.66;
                    float grain=.071*sin(49*u)+.03*sin(163*u+p.y*33);
                    float rim=abs(p.y+grain)+.11*sin(u*14);
                    half3 color=rim<.46 ? ink : (rim<.69 ? rose : paper);
                    float torn=.07*sin(117*u)+.04*sin(293*u);
                    return half4(color,a*edge(rim-.87+torn));
                }
                // Three increasingly unfinished flipbook poses. The newest loses
                // fill and then sections of its contour, leaving a pencil study.
                p.x+=.026*sin(27*p.y+seed*6);
                float capsule=length(float2(p.x,max(0,abs(p.y)-.39)))-.49;
                float band=abs(p.y-.23+.094*p.x)-.149;
                float eye=length(float2((abs(p.x)-.208)*7,(p.y-.19-abs(p.x)*.36)*27))-1;
                float scrawl=step(.09+seed*.49,frac(p.y*4.67+.35*sin(p.x*11)));
                float contour=edge(abs(capsule)-.034);
                float fill=seed<.09 ? .78 : seed<.65 ? .37 : .04;
                float shape=edge(capsule)*max(fill,edge(band)) + contour*scrawl;
                float stripe=abs(frac(8*p.y)-.5);
                float scarf=edge(abs(p.y+.035+.085*sin(p.x*8))-.058)*step(.414,p.x);
                half3 c=lerp(paper,ink,saturate(edge(band)+contour*.85+.46*edge(stripe-.03)));
                c=lerp(c,paper,edge(eye));
                c=lerp(c,rose,scarf);
                return half4(c,a*saturate(shape+scarf)*.76);
            }
            ENDCG
        }
    }
}
