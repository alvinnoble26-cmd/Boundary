Shader "Boundary/Metropolis Glass"
{
    Properties {
        _Blackout("Sector blackout", Float)=0
        _Molten("Molten fault", Float)=0
        _Opacity("Glass opacity", Range(0,1))=0.19
    }
    SubShader {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Blackout,_Molten,_Opacity;
            CBUFFER_END
            struct Input {float3 p:POSITION;float3 n:NORMAL;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct V {float4 p:SV_POSITION;float3 w:TEXCOORD0;float3 n:TEXCOORD1;};
            V vert(Input a){ UNITY_SETUP_INSTANCE_ID(a); V o;
                o.w=TransformObjectToWorld(a.p); o.p=TransformWorldToHClip(o.w); o.n=TransformObjectToWorldNormal(a.n); return o; }
            half4 frag(V i):SV_Target {
                float3 v=normalize(_WorldSpaceCameraPos.xyz-i.w);
                float rim=pow(1-abs(dot(normalize(i.n),v)),3);
                float filament=saturate(1-abs(frac(i.w.y*0.29+i.w.x*0.035)-0.5)*28);
                float heat=_Molten*saturate(1-abs(frac(i.w.y*0.95+sin(i.w.x*2+i.w.z)*0.44)-0.5)*18);
                float3 col=float3(0.095,0.51,0.68)*(0.42+0.65*(1-_Blackout))+rim*float3(0.39,0.71,0.83)+float3(2.5,0.48,0.08)*heat;
                return half4(col,saturate(_Opacity+0.28*rim+filament*0.16+heat));
            }
            ENDHLSL
        }
    }
}
