Shader "Boundary/Stasis Shard"
{
    Properties { _Hot("Edge emission", Range(0,8))=1.7 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Hot;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; half3 normalWS:TEXCOORD0; half2 uv:TEXCOORD1; };
            Varyings vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings o;
                o.positionCS=TransformObjectToHClip(input.positionOS.xyz);
                o.normalWS=TransformObjectToWorldNormal(input.normalOS);
                o.uv=input.uv;
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                half2 edges=min(i.uv,1-i.uv);
                half border=1-smoothstep(0.018h,0.065h,min(edges.x,edges.y));
                half fissure=1-smoothstep(0.003h,0.014h,abs(i.uv.y-0.45h-i.uv.x*0.12h-sin(i.uv.x*26)*0.036h));
                half3 lit=lerp(half3(0.035h,0.046h,0.069h),half3(0.12h,0.17h,0.24h),saturate(i.normalWS.y));
                half3 glow=half3(1,0.23h,0.045h)*(border+fissure*0.5h)*_Hot;
                return half4(lit+glow,1);
            }
            ENDHLSL
        }
    }
}
