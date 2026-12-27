Shader "Entropy/AscentSky"
{
    Properties { [PerRendererData] _MainTex ("UI",2D)="white" {} _Color ("Tint",Color)=(0,0.5,1,1) _Phase ("Phase",Vector)=(0,0,0,0) }
    SubShader {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Pass {
            CGPROGRAM
            #pragma editor_sync_compilation
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Phase, _Color;
            struct v2f {float4 pos:SV_POSITION; float4 screen:TEXCOORD0;};
            v2f vert(appdata_base v) {
                v2f o; o.pos=UnityObjectToClipPos(v.vertex);
                o.screen=ComputeScreenPos(o.pos); return o;
            }
            float hash(float2 p) {return frac(52.982*frac(dot(p,float2(.06711,.005837))));}
            fixed4 frag(v2f i):SV_Target {
                float2 p=i.screen.xy/i.screen.w-.5;
                p.x*=_ScreenParams.x/_ScreenParams.y;
                p.y-=.062;
                float t=_Phase.x,tier=_Phase.y,shock=_Phase.z,collapse=_Phase.w;
                float r=length(p),a=atan2(p.y,p.x+.00001);
                float3 tint=_Color.rgb;
                float lens=(tier>=3?.33:.06)+collapse*.8;
                float spiral=a-lens/(r+.09)+t*.18;
                float2 q=float2(cos(spiral),sin(spiral))*r;
                float3 col=float3(.009,.024,.071)+tint*(.025+.22*exp(-5*r));
                float fog=sin(spiral*3+r*12)*sin(spiral*5-r*9+t*.3);
                col+=tint*(.15+.085*fog)*exp(-8*abs(r-.26));
                if(tier<.5) {
                    float u=abs(p.x)*9;
                    col+=tint*.09*step(.93,frac(u))*smoothstep(.18,.74,abs(p.x));
                } else if(tier<1.5) {
                    float2 field=q*float2(9,6);
                    float v=hash(floor(field));
                    float2 cell=abs(frac(field)-.5);
                    float edge=cell.x+cell.y*.55;
                    float facet=step(edge,.105)*(.42+.44*step(cell.x,.04));
                    col+=tint*(facet+.1*exp(-20*abs(edge-.1)))*step(.55,v)*smoothstep(.27,.38,r);
                } else if(tier<2.5) {
                    col+=float3(.24,.022,.29)*(.5+.5*fog)*exp(-3*r);
                    float2 orbit=float2(p.x,p.y*1.69+p.x*.65);
                    float d=length(orbit);
                    float angle=atan2(orbit.y,orbit.x+.0001);
                    float bead=length(float2((d-.486)*11,sin(3*angle+t*.9)));
                    col+=tint*(.22*exp(-200*abs(d-.486))+.66*exp(-6*bead));
                    col+=float3(.9,.65,1)*(1-smoothstep(.045,.135,bead));
                } else {
                    float corona=abs(r-.261-.012*fog);
                    col+=tint*(.36+shock*.22)*exp(-60*corona);
                    if(tier<3.5) {
                        col*=.18+.82*smoothstep(.204,.25,r);
                        float zig=.19*sin(r*112+t*4)+.06*sin(r*260+t*6);
                        float bolt=abs(sin(a*3+zig+r*4+t*.52));
                        col+=tint*(.15+.5*shock)*exp(-26*bolt)*smoothstep(.23,.27,r)*saturate(2-r*3);
                    } else {
                        float ray=pow(saturate(.5+.5*sin(a*47+fog*3+t*.74)),6);
                        col+=float3(.55,.14,.02)*pow(saturate(1-r*2.85),2);
                        col+=tint*(.11+.38*ray)*exp(-14*abs(r-.27));
                    }
                }
                float2 uv=q*43;
                float rnd=hash(floor(uv));
                col+=step(.9,rnd)*pow(saturate(1-length(frac(uv)-.5)*10),2)*(.7+.25*sin(t*3+80*rnd));
                float streak=pow(saturate(cos(spiral*35+sin(spiral*17))),16);
                col+=tint*streak*(shock+collapse)*.24*smoothstep(.16,.32,r);
                float boundary=.32+.04*shock-.31*collapse;
                col+=tint*(.25+shock*.6)*exp(-410*abs(r-boundary));
                if(p.y<-.17){
                    float2 floorUV=float2(p.x,1)/(-p.y-.1);
                    float2 grid=abs(frac(floorUV*float2(1,1)+float2(0,t*.16))-.5);
                    float cracks=abs(sin(floorUV.x*2.8+sin(floorUV.y*3)*.15));
                    col+=tint*(.08*step(min(grid.x,grid.y),.024)+collapse*step(cracks,.042))*
                        smoothstep(.17,.37,-p.y);
                }
                col*=1-.57*smoothstep(.41,1.02,r);
                #ifndef UNITY_COLORSPACE_GAMMA
                    col=GammaToLinearSpace(col);
                #endif
                return float4(col,1);
            }
            ENDCG
        }
    }
}
