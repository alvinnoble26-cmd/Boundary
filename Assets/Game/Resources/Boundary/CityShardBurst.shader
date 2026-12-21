Shader "Boundary/City Shard Burst"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _StartTime, _GlassShards;
            struct Input { float3 position:POSITION; float3 velocity:TEXCOORD0; };
            struct Output { float4 position:SV_POSITION; half alpha:TEXCOORD0; };
            Output Vert(Input v)
            {
                Output o;
                float t = clamp(_Time.y - _StartTime, 0, .75);
                float3 p = v.position * (1 - t/.75) + v.velocity*t;
                p.y -= 6*t*t + _GlassShards * (2.0 * v.velocity.y*t + 4*t*t);
                o.position = TransformObjectToHClip(p);
                o.alpha = saturate(1-t/.75);
                return o;
            }
            half4 Frag(Output i):SV_Target { return half4(lerp(half3(.84,.75,.60), half3(.78,.92,1.0), _GlassShards),i.alpha); }
            ENDHLSL
        }
    }
}
