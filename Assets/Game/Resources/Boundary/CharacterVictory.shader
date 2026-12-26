Shader "Boundary/Character Victory"
{
    Properties
    {
        [PerRendererData] _MainTex ("Live arena", 2D) = "black" {}
        _CastTex ("Performers", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Opaque" }
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma multi_compile_local __ BURPONAUT FLIPSHRED
            #include "UnityCG.cginc"
            sampler2D _MainTex, _CastTex;
            float4 _Shot, _Focus, _MainTex_TexelSize;

            float hash21(float2 p)
            {
                float3 v=frac(p.xyx*float3(.1031,.1030,.0973));
                v+=dot(v,v.yzx+33.33);
                return frac((v.x+v.y)*v.z);
            }

            float noise2d(float2 p)
            {
                float2 base=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(hash21(base),hash21(base+float2(1,0)),f.x),
                    lerp(hash21(base+float2(0,1)),hash21(base+1),f.x),f.y);
            }

            float2 uvFor(float2 p) { return p/float2(_Shot.y,1)+.5; }
            half3 over(half3 sky, half4 cast) { return sky*(1-cast.a)+cast.rgb; }

            half3 dust(float2 p,float t)
            {
                float2 grid=(p+float2(.001*t,-.003*t))*56;
                float star=hash21(floor(grid));
                float2 delta=frac(grid)-float2(.5,.25+.5*frac(star*194));
                return half3(.67,.85,1.)*step(.932,star)*exp2(-dot(delta,delta)*280)*star;
            }

            half3 star(half3 back,float2 delta,float radius,float t)
            {
                float2 p=delta/max(.0001,radius);
                float r=length(p);
                if (r>3.25 || radius<.002) return back;
                float a=atan2(p.y,p.x+.00001);
                float fizz=noise2d(p*14+t*.62)*.58+noise2d(p*40-t)*.42;
                float edge=r-1+.03*fizz+.012*sin(a*31+t*9);
                float ray=sin(17*a+fizz*4+t)*sin(44*a+t*1.3);
                float heat=saturate(.5-.41*r+.73*fizz);
                half3 surface=lerp(half3(1,.14,.002),half3(1,.99,.48),heat);
                float glow=exp2(-max(0,edge)*(6.4+2*ray))*(.70+.30*fizz);
                float spark=exp2(-abs(edge)*38);
                return lerp(surface,back,smoothstep(-.012,.014,edge))
                    + half3(1,.48,.045)*(glow+spark)*smoothstep(.60,.96,r);
            }

            #if defined(BURPONAUT)
            half3 burponaut(float2 p,float2 uv,float t)
            {
                float release=smoothstep(3.29,3.7,t);
                float close=smoothstep(4.45,4.79,t);
                float open=release*(1-close);
                float2 center=lerp(_Focus.xy,float2(.153*_Shot.z,.068),release);
                float2 d=p-center;
                float r=length(d);
                float rad=.0001+.208*open;
                float angle=open*(.22/(.025+dot(d,d))+.38);
                float sn,cs;
                sincos(angle,sn,cs);
                float2 bent=float2(cs*d.x-sn*d.y, sn*d.x+cs*d.y);
                float2 world=center+bent*(1+open*(.16/(r+.05)+2.2*smoothstep(3.7,4.48,t)));
                float2 coord=uvFor(world);
                half3 sky=tex2D(_MainTex,saturate(coord)).rgb*.72;
                float inside=1-smoothstep(.46,.505,max(abs(coord.x-.5),abs(coord.y-.5)));
                float swallowed=smoothstep(3.98,4.64,t);
                sky=lerp(half3(.003,.008,.022)+dust(p,t), sky,inside*(1-swallowed));
                if (t<2.02)
                {
                    float sip=smoothstep(.74,1.935,t);
                    float2 orb=lerp(float2(.213*_Shot.z,.206),_Focus.xy,sip);
                    orb.y+=.07*sin(3.14159*sip);
                    sky=star(sky,p-orb,.128*(1-sip),t);
                    float2 axis=orb-_Focus.xy;
                    float2 start=p-_Focus.xy;
                    float u=dot(start,axis)/max(.0001,dot(axis,axis));
                    float width=.005+.045*saturate(u);
                    float off=length(start-axis*u)/width;
                    float stream=sin(87*u+t*52+12*off);
                    sky+=half3(1,.43,.09)*sin(3.14159*sip)*step(0,u)*step(u,1)*
                        exp2(-off*off)*(.6+.32*stream);
                }
                half4 fish=tex2D(_CastTex,uv);
                half3 frame=over(sky,fish);
                if (open>.001)
                {
                    float2 dn=d/rad;
                    float ring=length(dn);
                    float2 belt=float2(dn.x+.21*dn.y,dn.y-.21*dn.x);
                    belt.y*=5;
                    float br=length(belt), a=atan2(belt.y,belt.x+.00001);
                    float flow=.72+.28*sin(a*7-14*br+t*18+sin(4*a+32*br));
                    float disk=smoothstep(.93,1.5,br)*exp2(-max(0,br-1.55)*1.45)*flow;
                    float arc=exp2(-abs(ring-1)*54)+.32*exp2(-abs(ring-1.12)*9);
                    frame*=smoothstep(.96,1.02,ring);
                    frame+=half3(1,.51,.105)*(arc+disk*(1.1-.3*sin(a))*step(.98,ring));
                    frame+=half3(.18,.12,.65)*exp2(-abs(ring-1.26)*5);
                    frame=lerp(frame,fish.rgb,fish.a*smoothstep(.4,.83,release));
                }
                if (t>5.12)
                {
                    float breath=smoothstep(5.18,5.89,t);
                    float2 bubble=p-_Focus.xy-float2(.24*breath+.015*sin(breath*7),.224*breath);
                    float br=length(bubble)/(.0001+.037*breath);
                    float rim=exp2(-abs(br-1)*11);
                    frame+=half3(.26,.77,1)*rim*(1-smoothstep(5.61,5.69,t));
                    frame+=half3(1,1,.92)*exp2(-length(bubble-float2(-.011,.015))*230)*step(.50,breath)*(1-smoothstep(5.61,5.69,t));
                    float pop=smoothstep(5.62,5.83,t);
                    frame+=half3(.61,.93,1)*exp2(-abs(br-1-1.2*pop)*22)*4*pop*(1-pop);
                }
                return frame;
            }
            #elif defined(FLIPSHRED)
            float luma(half3 ink) { return dot(ink,half3(.2126,.7152,.0722)); }
            half3 flipshred(float2 p,float2 uv,float t)
            {
                float tear=smoothstep(2.21,2.92,t);
                float2 dx=float2(abs(_MainTex_TexelSize.x),0)*1.65;
                float2 dy=float2(0,abs(_MainTex_TexelSize.y))*1.65;
                float paperGrain=hash21(floor(p*920));
                float nib=noise2d(float2(p.y*62,floor(t*11)));
                float rippedEdge=.22*p.y+.023*(nib-.5)+.008*(paperGrain-.5)+.006*sin(p.y*177);
                float side=sign(p.x-rippedEdge);
                float gap=tear*(.015+.10*(p.y+.5)+.25*tear);
                float distanceToTear=abs(p.x-rippedEdge)-gap;
                float2 xy=p-float2(gap*side,-side*gap*.11);
                float2 coords=uvFor(xy)+(nib-.5)*.0011;
                half3 raw=tex2D(_MainTex,coords).rgb;
                half4 cast=tex2D(_CastTex,uv);
                float opponent=step(.025,p.x)*step(t,2.83);
                half3 surface=over(raw,cast*opponent);
                float shade=sqrt(saturate(luma(surface)));
                float h=luma(tex2D(_MainTex,coords+dx).rgb)-luma(tex2D(_MainTex,coords-dx).rgb);
                float v=luma(tex2D(_MainTex,coords+dy).rgb)-luma(tex2D(_MainTex,coords-dy).rgb);
                float outline=saturate(4*length(float2(h,v))+8*(abs(ddx(shade))+abs(ddy(shade))));
                float hatch=sin(840*(xy.x+xy.y)+nib*3+paperGrain*1.7);
                float hatch2=sin(561*(xy.y-.64*xy.x)+nib*3);
                float lead=saturate(.17*(1-shade)+.76*outline+
                    (.22*step(.67,hatch)+.13*step(.82,hatch2))*(1-shade)+.04*paperGrain);
                half3 white=half3(1,.959,.862);
                half3 ink=lerp(white,half3(.016,.023,.047),lead);
                float brush=p.y-.32*p.x+.02+(.5-nib)*.012;
                float streak=abs(brush)+paperGrain*.01;
                float slash=step(p.x,lerp(-.39,1.28,smoothstep(.58,.85,t)));
                float mark=slash*smoothstep(.55,.7,t)*(1-smoothstep(.95,1.50,t));
                float drawn=smoothstep(.70,1.68,t-.68*abs(brush));
                half3 background=lerp(surface,ink,drawn);
                background=lerp(background,half3(.008,.008,.014),mark*(1-smoothstep(.012,.039,streak)));
                background+=half3(.91,.047,.01)*mark*exp2(-abs(brush+.029)*250);
                float torn=step(.001,tear)*(1-smoothstep(-.002,.002,distanceToTear));
                half3 b=lerp(background,half3(.023,.034,.068),torn);
                b+=step(.001,tear)*white*exp2(-abs(distanceToTear-.005)*180);
                float fold=smoothstep(2.79,3.21,t);
                float skyGlow=.925+.049*p.y+.026*paperGrain;
                half3 sky=lerp(white*skyGlow,half3(.996,.995,.982),smoothstep(3.9,5.62,t));
                b=lerp(b,sky,fold);
                return over(b,cast*(1-opponent));
            }
            #else
            float fault(float2 p, float t)
            {
                float r=length(p);
                float a=atan2(p.y,p.x+.00001);
                float warp=.16*sin(35*r)+.14*sin(94*r)+.08*sin(p.y*316)+.06*sin(p.x*163);
                float fissure=abs(sin(6*a+warp+1.24*sin(a*3)));
                float expansion=1-smoothstep(t*.96,t*.96+.11,r);
                return expansion*smoothstep(.16,.33,r)*(exp2(-fissure*72)+.36*exp2(-fissure*13));
            }

            half3 solmolt(float2 p,float2 uv,float t)
            {
                float veil=smoothstep(1.26,2.24,t);
                float reveal=smoothstep(3.56,4.67,t);
                float pull=_Focus.w;
                float2 offset=p-float2(0,.12);
                float radius=length(offset);
                half3 gold=half3(1,.52,.095);
                half3 sky=tex2D(_MainTex,uv).rgb;
                float above=smoothstep(-.32,-.07,p.y);
                float obscure=veil*(.61+.39*above);
                sky=lerp(sky,half3(.002,.006,.016)+dust(p,t),obscure);
                sky+=half3(.002,.102,.091)*exp2(-abs(offset.y+.32)*8)*veil;
                float sun=.155+.06*veil;
                sky=star(sky,offset,sun,t);
                float2 moon=offset+float2(.43*(1-veil),.035*(1-veil));
                float edge=length(moon)-sun*.985;
                sky=lerp(sky,half3(.003,.006,.013),(1-smoothstep(-.002,.002,edge))*veil);
                sky+=gold*exp2(-abs(edge)*69)*veil;
                float lightning=fault(offset,smoothstep(2.79,3.63,t))*(1-smoothstep(3.68,4.69,t));
                sky=lerp(sky,sky*(1-.91*above)+half3(.008,.016,.046)*above,reveal);
                sky+=gold*lightning;
                if (reveal>.001)
                {
                    float span=lerp(.35*_Focus.z,.257*_Shot.z,reveal);
                    float2 d=float2(abs(p.x)-span,p.y-lerp(_Focus.y+.026,.108,reveal));
                    float r=length(d);
                    float size=lerp(.051,.145+.036*pull,reveal);
                    float a=atan2(d.y,d.x+.00001);
                    float fire=.55+.22*sin(a*29+1.8*t)+.19*sin(a*57-2.4*t);
                    float aperture=smoothstep(3.59,4.46,t);
                    float lens=abs(d.y)+.49*d.x*d.x/size-.83*size*aperture;
                    float eye=(1-smoothstep(.0,.008,lens))*aperture;
                    float pupil=length(d*float2(2.55,.88));
                    float iris=(1-smoothstep(size*.69,size*.84,r))*smoothstep(.47*size,.49*size,pupil);
                    float flare=exp2(-abs(r-size)*95)+exp2(-abs(r-size)*19)*.39;
                    float plume=exp2(-abs(r-size)*21)*fire*smoothstep(.48*size,.95*size,pupil);
                    sky=lerp(sky,half3(.001,.004,.011),saturate(eye+step(r,size)*reveal));
                    sky+=gold*(flare*(.77+.45*fire)+.38*plume+.55*iris*fire*eye)*reveal;
                    sky+=half3(.06,.43,.32)*(plume+.64*exp2(-abs(lens)*93))*reveal;
                    sky+=half3(.69,.51,.24)*exp2(-abs(lens)*186)*eye;
                    sky=lerp(sky,half3(.003,.005,.014),eye*(1-smoothstep(.42*size,.49*size,pupil)));
                }
                half4 character=tex2D(_CastTex,uv);
                float dark=veil*(1-smoothstep(2.36,3.37,t));
                character.rgb*=1-.74*dark;
                return over(sky,character);
            }
            #endif

            half4 frag(v2f_img i) : SV_Target
            {
                float2 p=(i.uv-.5)*float2(_Shot.y,1.);
                float t=_Shot.x;
                #if defined(BURPONAUT)
                    half3 rgb=burponaut(p,i.uv,t);
                #elif defined(FLIPSHRED)
                    half3 rgb=flipshred(p,i.uv,t);
                #else
                    half3 rgb=solmolt(p,i.uv,t);
                #endif
                return half4(rgb*(1-.19*smoothstep(.23,.71,length(i.uv-.5))),1);
            }
            ENDCG
        }
    }
}
