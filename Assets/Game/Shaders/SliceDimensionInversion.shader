Shader "Boundary/Slice Dimension Inversion"
{
    Properties
    {
        _Tint ("Nebula Tint", Color) = (0.22, 0.06, 0.65, 1)
        _Distortion ("Distortion", Range(0, 0.04)) = 0.012
        _FullFrame ("Full-frame impact inversion", Float) = 0
        _ImpactAlpha ("Impact flash alpha", Range(0, 1)) = 1
        _ZTest ("Depth test", Float) = 4
        _Silhouette ("Actor silhouette", Float) = 0
        [MainColor] _Color ("Silhouette color", Color) = (0, 0, 0, 1)
        _ImpactAge ("Impact age", Float) = 0
        _ImpactAspect ("Impact aspect", Float) = 1.7778
        _ImpactSeed ("Impact seed", Float) = 0
        _ImpactFocus ("Impact focus", Vector) = (0.5, 0.5, 0, 0)
        _ImpactStages ("Impact timing", Vector) = (0.05, 0.1, 0.16, 0.2)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+40" "RenderType"="Transparent" }
        Pass
        {
            Name "DimensionInversion"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            ZTest [_ZTest]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 screenPos : TEXCOORD0;
                float4 color : COLOR;
                float2 uv : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float _Distortion;
                float _FullFrame;
                float _ImpactAlpha;
                float _Silhouette;
                half4 _Color;
                float _ImpactAge;
                float _ImpactAspect;
                float _ImpactSeed;
                float4 _ImpactFocus;
                float4 _ImpactStages;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positionInputs.positionCS;
                output.screenPos = ComputeScreenPos(output.positionCS);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                if (_Silhouette > 0.5)
                    return _Color;
                float2 screenUV = input.screenPos.xy / input.screenPos.w;
                float movingNoise = sin(input.uv.x * 47.0 + _Time.y * 5.0) *
                    cos(input.uv.x * 19.0 - _Time.y * 7.0);
                float2 offset = float2(movingNoise, sin(input.uv.x * 31.0 + _Time.y * 4.0)) *
                    _Distortion;
                half3 scene = SampleSceneColor(screenUV + offset);
                half3 inverted = 1.0h - scene;
                if (_FullFrame > 0.5)
                {
                    // Two held impact plates, then a real scene inversion.
                    // Actor clones draw after this pass as black/white cutouts.
                    bool negativePlate = _ImpactAge >= _ImpactStages.x &&
                        _ImpactAge < _ImpactStages.y;
                    half3 paper = _ImpactAge < _ImpactStages.x ? half3(2, 2, 2) : half3(0, 0, 0);
                    if (_ImpactAge >= _ImpactStages.y)
                        paper = lerp(inverted, scene,
                            smoothstep(_ImpactStages.y + 0.02, _ImpactStages.z, _ImpactAge));

                    float2 delta = (screenUV - _ImpactFocus.xy) * float2(_ImpactAspect, 1);
                    float radius = length(delta);
                    float angle = atan2(delta.y, delta.x) + 3.141593;
                    const float count = 28.0;
                    float sector = floor(angle * count / 6.283185);
                    float noise = frac(sin(sector * 12.9898 + _ImpactSeed) * 43758.5453);
                    float rayAngle = (sector + 0.5 + (noise - 0.5) * 0.28) * 6.283185 / count;
                    float angularDistance = abs(sin(angle - rayAngle)) * radius;
                    float travel = saturate((_ImpactAge - _ImpactStages.y) / 0.1);
                    float inner = lerp(0.11, 0.28, noise) + travel * 0.32;
                    float width = max(0, radius - inner) * lerp(0.12, 0.38, noise);
                    float outer = lerp(0.62, 1.7, noise) + travel;
                    float ray = step(inner, radius) * step(angularDistance, width) * step(radius, outer);
                    // Narrow adjacent splinters break up the large ink wedges.
                    float splinter = step(inner + 0.14, radius) *
                        step(abs(angularDistance - width * 1.5), width * 0.045);
                    half3 ink = negativePlate ? half3(2, 2, 2) : half3(0, 0, 0);
                    if (noise > 0.67)
                        ink = half3(2.2, 0.10, 0.015);
                    float rayFade = 1 - smoothstep(_ImpactStages.z, _ImpactStages.w, _ImpactAge);
                    half3 frame = lerp(paper, ink, saturate(ray + splinter) * rayFade);
                    return half4(frame, (1 - smoothstep(_ImpactStages.z, _ImpactStages.w,
                        _ImpactAge)) * _ImpactAlpha);
                }
                float across = saturate(1.0 - abs(input.uv.y * 2.0 - 1.0));
                float softRibbon = smoothstep(0.02, 0.24, across);
                float star = pow(saturate(sin(input.uv.x * 173.0 + 1.4) *
                    sin(input.uv.x * 97.0 - 0.7)), 28.0);
                half3 nebula = _Tint.rgb * (0.20h + 0.35h * movingNoise) +
                    half3(0.08h, 0.28h, 0.75h) * (0.28h + 0.25h * movingNoise);
                half3 dimension = lerp(inverted, inverted * 0.52h + nebula, 0.42h) + star;
                return half4(dimension, softRibbon * input.color.a * 0.96h * _ImpactAlpha);
            }
            ENDHLSL
        }
    }
}
