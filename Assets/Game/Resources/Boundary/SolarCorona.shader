Shader "Boundary/SolarCorona"
{
    Properties { _Layer("Atmosphere layer",Float)=0 }
    SubShader
    {
        Tags { "Queue"="Transparent+2" "RenderType"="Transparent" }
        Pass
        {
            Cull Back ZWrite Off
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Layer, _DrawHeat;
            struct Varyings { float4 pos:SV_POSITION; float3 direction:TEXCOORD0; float3 eye:TEXCOORD1; };
            float plasma(float3 n,float t)
            {
                float flow=sin(dot(n,float3(4,7,-3))+t);
                return .5+.25*sin(dot(n,float3(11,-8,5))+2.8*flow-t)
                    +.17*sin(dot(n,float3(8,19,13))+3*flow+t)+.08*sin(dot(n,float3(-35,18,31))-t);
            }
            Varyings vert(appdata_base v)
            {
                Varyings o;
                float3 n=normalize(v.normal);
                float t=_Time.y*.65;
                if(_Layer>.5 && _Layer<2.5) v.vertex.xyz*=.95+.105*plasma(n,t+_Layer);
                o.pos=UnityObjectToClipPos(v.vertex);
                o.direction=n;
                o.eye=ObjSpaceViewDir(v.vertex);
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                float3 n=normalize(i.direction);
                float t=_Time.y*.65;
                float field=plasma(n,t+_Layer);
                if(_Layer>3.5)
                {
                    float front=saturate(dot(n,normalize(i.eye)));
                    float heat=saturate(front*front+.23*field);
                    return half4(lerp(half3(1.7,.35,.035),half3(4.5,3.35,1.65),heat),1);
                }
                if(_Layer<.5)
                    return half4(lerp(half3(1,.16,.006),half3(1.65,1.35,.43),smoothstep(.12,.86,field)) * (1 + .85 * _DrawHeat),1);
                float rim=pow(1-saturate(dot(n,normalize(i.eye))),1.4);
                if(_Layer>2.5)
                {
                    float opacity=.09+.48*rim;
                    return half4(half3(.08,1.15,1.65)*opacity,opacity);
                }
                float strands=1-smoothstep(.035,.23,abs(field-.55));
                float density=saturate(.042+.43*rim+.45*strands*rim+.19*strands*field);
                half3 fire=lerp(half3(.96,.10,.009),half3(1.55,.57,.047),strands);
                return half4(fire*density,density*.42);
            }
            ENDCG
        }
    }
}
