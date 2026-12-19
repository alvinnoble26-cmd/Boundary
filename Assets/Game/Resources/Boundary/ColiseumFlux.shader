Shader "Boundary/Coliseum Skybridge Flux"
{
    Properties
    {
        _Flow("Travel speed", Range(0, 2)) = 0.31
        _Glow("Edge radiance", Range(0, 3)) = 1.1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+1" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Flow;
                float _Glow;
            CBUFFER_END
            struct Input { float4 pos : POSITION; float2 uv : TEXCOORD0; };
            struct Vary { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Vary Vert(Input v)
            {
                Vary o;
                o.pos = TransformObjectToHClip(v.pos.xyz);
                o.uv = v.uv;
                return o;
            }
            half4 Frag(Vary i) : SV_Target
            {
                float x = abs(i.uv.x - 0.5) * 2.0;
                float edge = 0.59;
                float inside = 1.0 - smoothstep(edge - 0.006, edge + 0.006, x);
                float halo = exp2(-13.0 * max(0.0, x - edge));
                float lamp = exp2(-26.0 * abs(x - 0.48));
                float groove = 1.0 - smoothstep(0.002, max(0.008, fwidth(x)*1.6), abs(x - 0.36));
                float stream = 0.5 + 0.5 * cos(i.uv.y * 38.0 - _Time.y * _Flow * 4.0);
                // Each recessed panel runs between the matching alloy joints on the physical span.
                // Fade the recess at distance before the joints become subpixel on a phone.
                float bays = i.uv.y * 31.0;
                float seam = abs(frac(bays + 0.5) - 0.5);
                float filterWidth = max(fwidth(bays), 0.001);
                float recess = (1.0 - smoothstep(0.009, 0.015 + filterWidth, seam))
                    * (1.0 - smoothstep(0.04, 0.16, filterWidth));
                half3 gas = half3(0.79, 0.091, 0.025) * (0.90 + 0.12 * stream);
                gas *= 1.0 - 0.16 * recess;
                gas += _Glow * lamp * half3(0.70, 0.17, 0.035);
                gas = lerp(gas, half3(0.22, 0.045, 0.018), groove * 0.78);
                half alpha = inside * 0.84 + (1.0 - inside) * 0.22 * halo * _Glow;
                return half4(gas, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
