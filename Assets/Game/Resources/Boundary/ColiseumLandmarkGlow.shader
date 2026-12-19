Shader "Boundary/Coliseum Landmark Radiance"
{
    Properties
    {
        _Crown ("Crown radiance", Range(0,2)) = 1
        _Iris ("Iris radiance", Range(0,2)) = 0.68
        [HideInInspector] _Centre ("Sphere centre",Vector)=(0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-25" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite Off
            Cull Back
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Centre;
                float _Iris,_Crown;
            CBUFFER_END
            struct Varyings {float4 clip:SV_POSITION; float4 uv:TEXCOORD0; float3 radial:TEXCOORD1; float3 view:TEXCOORD2;};
            Varyings Vert(float4 p:POSITION,float4 uv:TEXCOORD0)
            {
                Varyings o;
                o.clip=TransformObjectToHClip(p.xyz);
                o.uv=uv;
                o.radial=p.xyz-_Centre.xyz;
                o.view=GetCameraPositionWS()-TransformObjectToWorld(p.xyz);
                return o;
            }
            float Plate(float2 uv,float2 center,float2 halfSize)
            {
                // Pixel-sized feather keeps service engravings legible while the sphere recedes.
                float2 outside=(abs(uv-center)-halfSize)/max(fwidth(uv),float2(0.001,0.001));
                return 1.0-smoothstep(-0.55,0.65,max(outside.x,outside.y));
            }
            half4 Frag(Varyings i):SV_Target
            {
                if(i.uv.z>0.5)
                {
                    float2 q=i.uv.xy*2.0-1.0;
                    float r=length(q);
                    half hotspot=exp2(-dot(q-float2(-0.045,0.08),q-float2(-0.045,0.08))*45.0);
                    half rim=exp2(-abs(r-0.54)*25.0);
                    half glow=exp2(-r*r*5.6)*(1.0-smoothstep(0.76,1.0,r));
                    // Replace the underlying high-luminance navigation cyan inside the
                    // aperture. Otherwise additive highlights desaturate the entire iris in ACES.
                    float aa=max(0.001,fwidth(r)*0.65);
                    half disc=1.0-smoothstep(0.329-aa,0.329+aa,r);
                    half sectors=smoothstep(0.353-aa,0.353+aa,r)*
                        (1.0-smoothstep(0.554-aa,0.554+aa,r));
                    half lens=saturate(disc+sectors);
                    half3 optic=disc*(half3(0.010,1.28,1.73)+half3(0.042,0.24,0.33)*hotspot)+
                        sectors*half3(0.003,0.99,1.36);
                    half3 halo=half3(0.003,0.16,0.21)*glow+half3(0.003,0.08,0.12)*rim;
                    return half4(_Iris*(optic+halo*(1.0-lens)),lens);
                }
                float3 n=normalize(i.radial);
                half limb=pow(saturate(1.0-dot(n,normalize(i.view))),2.1);
                float crown=exp2(-abs(n.y-0.68)*10.5);
                float heel=exp2(-abs(n.y+0.76)*11.3);
                float side=0.48+0.52*saturate(dot(n,normalize(float3(-0.48,0.30,-0.85))));
                float spec=pow(saturate(dot(n,normalize(float3(-0.36,0.77,-0.53)))),10);
                float2 face=min(i.uv.xy,1.0-i.uv.xy);
                float stroke=smoothstep(0.0,0.027,min(face.x,face.y));
                float glow=side*(0.014+0.60*crown+0.33*heel+0.10*spec+0.048*limb);
                float belt=1.0-smoothstep(0.24,0.65,abs(n.y));
                float sector=floor(atan2(n.x,n.z)*5.092958+32.0);
                float seed=frac((sector+step(0.0,n.y)*4.0)*0.618034);
                float2 uv=i.uv.xy;
                float panel=Plate(uv,float2(0.57,0.35),float2(0.30,0.14));
                float inset=Plate(uv,float2(0.57,0.35),float2(0.275,0.105));
                float ledZone=Plate(uv,float2(0.55,0.35),float2(0.235,0.041));
                float vents=ledZone*(1.0-smoothstep(0.22,0.47,abs(frac(uv.x*28.0+seed)-0.5)));
                float led=Plate(uv,float2(0.19+0.34*seed,0.69),float2(0.11,0.012))+
                          Plate(uv,float2(0.75,0.74),float2(0.043,0.010));
                float data=smoothstep(0.14,0.54,seed)*smoothstep(-0.82,-0.34,n.y)*
                    (1.0-smoothstep(0.52,0.79,n.y));
                float occlusion=stroke*saturate(0.68*belt+data*(0.16*inset+0.1*(panel-inset)));
                half3 light=glow*half3(1.18,0.033,1.15) +
                    data*(led*half3(0.26,0.018,0.29)+vents*half3(0.081,0.008,0.10)) +
                    belt*half3(0.002,0.0035,0.007);
                return half4(_Crown*stroke*light,occlusion);
            }
            ENDHLSL
        }
    }
}
