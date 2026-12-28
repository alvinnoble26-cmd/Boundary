Shader "Boundary/Void Enemy Outline"
{
    Properties
    {
        [HDR] _OutlineColor ("Outline Color", Color) = (1.8, 0.01, 0.01, 1)
        _OutlineWidth ("Outline Width", Range(0.001, 0.12)) = 0.025
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Depth Test", Float) = 4
        [HideInInspector] _RiftPixels ("Rift width", Float) = 0
        [HideInInspector] _RiftCenter ("Fighter center", Vector) = (0,0,0,0)
        [HideInInspector] _MaskTest ("Silhouette test", Float) = 8
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Overlay" "RenderType"="Transparent" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
        };

        struct Varyings
        {
            float4 positionHCS : SV_POSITION;
        };

        CBUFFER_START(UnityPerMaterial)
            half4 _OutlineColor;
            float _OutlineWidth;
            float _RiftPixels;
            float4 _RiftCenter;
        CBUFFER_END

        // Increase the apparent size only at long range, around one shared
        // pivot for the whole skin so separate limbs stay connected.
        float4 RiftPosition(float3 positionOS)
        {
            float4 pos = TransformObjectToHClip(positionOS);
            float4 center = TransformWorldToHClip(_RiftCenter.xyz);
            float scale = clamp(.028 * center.w / abs(UNITY_MATRIX_P._m11), 1.0, 16.0);
            pos.xy += (scale - 1.0) * (pos.xy - center.xy * pos.w / max(.001, center.w));
            return pos;
        }
        ENDHLSL

        // Only enabled for Rift. A faint interior plus a masked outer stroke
        // keeps the model legible instead of painting over its entire face.
        Pass
        {
            Name "Rift Silhouette"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Back ZWrite Off ZTest Always
            Stencil { Ref 1 ReadMask 1 WriteMask 1 Comp NotEqual Pass Replace }
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex MaskVert
            #pragma fragment MaskFrag

            Varyings MaskVert(Attributes input)
            {
                Varyings output;
                output.positionHCS = RiftPosition(input.positionOS.xyz);
                return output;
            }

            half4 MaskFrag(Varyings input) : SV_Target
            {
                clip(_RiftPixels - .01);
                return half4(_OutlineColor.rgb * .45h, .22h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Player Red Outline"
            Tags { "LightMode"="UniversalForward" }
            Cull Front
            ZWrite Off
            ZTest [_ZTest]
            Stencil { Ref 1 ReadMask 1 WriteMask 0 Comp [_MaskTest] }
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            Varyings Vert(Attributes input)
            {
                Varyings output;
                if (_RiftPixels > 0)
                {
                    float4 pos = RiftPosition(input.positionOS.xyz);
                    float3 normal = TransformObjectToWorldNormal(input.normalOS);
                    float2 dir = TransformWorldToViewDir(normal).xy;
                    dir.y *= _ProjectionParams.x;
                    pos.xy += dir / max(.2, length(dir)) * (2.0 * _RiftPixels / _ScaledScreenParams.xy) * pos.w;
                    output.positionHCS = pos;
                }
                else
                {
                    float3 expanded = input.positionOS.xyz + normalize(input.normalOS) * _OutlineWidth;
                    output.positionHCS = TransformObjectToHClip(expanded);
                }
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return _OutlineColor;
            }
            ENDHLSL
        }
    }
}
