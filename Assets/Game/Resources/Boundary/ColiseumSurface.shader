Shader "Boundary/Coliseum Surface"
{
    Properties
    {
        [HideInInspector] _EnergizedEdges("Energized seams", Vector) = (0,0,0,0)
        [HideInInspector] _Molten("Impact response", Float) = 0
        _BaseColor("Reference colour", Color) = (0.075, 0.08, 0.15, 1)
        _Emission("Neon luminance", Range(0, 4)) = 0
        _Ink("Contour strength", Range(0, 1)) = 0.72
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 0
        _Glass("Glass response", Range(0, 1)) = 0
        _ArmorSheen("Armor reflection", Range(0, 1)) = 0
        _PanelDetail("Alloy panel detail", Range(0, 1)) = 0
        _LampChroma("Lamp spectral response", Vector) = (1,1,1,0)
        _CyanLens("Cyan core response", Range(0, 1)) = 0
        [HideInInspector] _UsePalette("Packed vertex palette", Float) = 0
        [HideInInspector] _CyanLight("Eye spill", Vector) = (0,0,0,0)
        [HideInInspector] _VioletLight("Station spill", Vector) = (0,0,0,0)
        [HideInInspector] _SrcBlend("Source blend", Float) = 1
        [HideInInspector] _DstBlend("Destination blend", Float) = 0
        [HideInInspector] _ZWrite("Depth write", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite [_ZWrite]
            Blend [_SrcBlend] [_DstBlend]
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _LampChroma;
                float _Emission, _Ink, _Glass, _ArmorSheen, _SrcBlend, _DstBlend, _ZWrite;
                float _PanelDetail, _CyanLens;
                float4 _CyanLight, _VioletLight;
                float4 _DomainDistrict0, _DomainDistrict1, _DomainDistrict2;
                float4 _PaletteColor[10], _PaletteResponse[10];
                float _UsePalette, _Molten;
                float4 _EnergizedEdges;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 faceUV : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float3 faceUV : TEXCOORD2;
                half2 fog : TEXCOORD3;
                half4 finishColor : TEXCOORD4;
                half4 finishResponse : TEXCOORD5;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionWS += _Molten * 0.045 * sin(_Time.y*75.0) * TransformObjectToWorldNormal(input.normalOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.faceUV = input.faceUV.xyz;
                if (_UsePalette > 0)
                {
                    int finish = (int)input.faceUV.w;
                    output.finishColor = _PaletteColor[finish];
                    output.finishResponse = _PaletteResponse[finish];
                }
                else
                {
                    output.finishColor = half4(_BaseColor.rgb * _LampChroma.rgb, _Emission);
                    output.finishResponse = half4(_Ink, _ArmorSheen, _PanelDetail, _CyanLens);
                }
                float3 toCamera = GetCameraPositionWS() - output.positionWS;
                // Far blocks recede into the same violet atmosphere as the sky. The nearby
                // rims and navigable foreground retain their black contours at phone resolution.
                output.fog = half2(ComputeFogFactor(output.positionCS.z),
                    smoothstep(240.0 * 240.0, 650.0 * 650.0, dot(toCamera, toCamera)));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.faceUV.xy;
                float3 sides = float3(uv, 1.0 - uv.x - uv.y);
                // Screen derivatives give a crisp, approximately one-pixel stroke at player height.
                // Suppress the stroke as a whole face shrinks below a few pixels to avoid distant moire.
                float3 derivative = max(fwidth(sides), 0.00001);
                float2 quadDist = min(uv, 1.0 - uv) / derivative.xy;
                float3 triDist = sides / derivative;
                float distancePx = input.faceUV.z > 0.5
                    ? min(min(triDist.x, triDist.y), triDist.z) : min(quadDist.x, quadDist.y);
                half ink = input.finishResponse.x * (1.0 - smoothstep(0.1, 1.15, distancePx)) *
                    (1.0 - smoothstep(0.12, 0.45, max(derivative.x, derivative.y)));

                half3 n = normalize(input.normalWS);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half grazing = 1.0h - saturate(dot(n, view));
                half rim = grazing * grazing * grazing;
                Light sun = GetMainLight();
                half facet = saturate(dot(n, sun.direction) * 0.5h + 0.5h);
                half3 tint = input.finishColor.rgb * (0.78h + 0.68h * facet + input.finishColor.a);
                // Keep unlit alloy dark under the player's HDR grade. Bright lamps retain their range.
                if (input.finishColor.a < 0.01h && _Glass < 0.5h)
                    tint *= 0.57h + 0.18h * facet;
                if (input.finishResponse.w > 0 && input.faceUV.z > 0.5)
                {
                    // A triangle fan runs from its center at UV (0,0) to its outside arc at x+y=1.
                    half hot = 1.0h - smoothstep(0.08h, 1.0h, uv.x + uv.y);
                    tint *= 0.78h + 0.6h * hot;
                    tint += hot * half3(0.22h, 0.34h, 0.29h);
                }
                if (input.finishResponse.z > 0)
                {
                    // Project large service panels in world units. Distant subpixel joints fade away.
                    float2 tangent = float2(n.z, -n.x);
                    float2 wall = float2(dot(input.positionWS.xz, tangent) * rsqrt(max(dot(tangent, tangent), 0.0001)), input.positionWS.y);
                    float2 p = lerp(wall, input.positionWS.xz, step(0.73, abs(n.y))) * float2(0.215, 0.139);
                    float2 footprint = max(fwidth(p), 0.0001);
                    p.x += 0.5 * fmod(abs(floor(p.y)), 2.0);
                    float2 within = frac(p);
                    float2 edge = min(within, 1.0 - within);
                    float2 seam = saturate((0.022 + 0.5 * footprint - edge) / footprint)
                        * saturate(0.06 / footprint);
                    half faceShade = frac(dot(floor(p), float2(0.75488, 0.56984))) - 0.5;
                    half polish = smoothstep(0.0, 0.2, within.x) * (1.0h - smoothstep(0.25, 0.85, within.x));
                    half detailFade = 1.0h - smoothstep(0.14, 0.5, max(footprint.x, footprint.y));
                    tint *= 1.0h + detailFade * (faceShade * 0.12h + polish * 0.045h) - max(seam.x, seam.y) * 0.17h;
                    half skyFacing = saturate(n.y * 0.5h + 0.5h);
                    tint += (0.35h + 0.65h * skyFacing) * half3(0.0028h, 0.0013h, 0.004h);
                    float3 toEye = input.positionWS - _CyanLight.xyz;
                    float3 toStation = input.positionWS - _VioletLight.xyz;
                    half eyeSpill = _CyanLight.w > 0 ? saturate(1.0 - dot(toEye, toEye) * _CyanLight.w) : 0;
                    half violetSpill = _VioletLight.w > 0 ? saturate(1.0 - dot(toStation, toStation) * _VioletLight.w) : 0;
                    tint += eyeSpill * eyeSpill * half3(0.001h, 0.028h, 0.041h)
                        + violetSpill * violetSpill * half3(0.016h, 0.0018h, 0.019h);
                }
                // The coloured edge reflection is intentionally modest on obsidian, stronger on panes.
                tint += rim * half3(0.004h, 0.010h, 0.019h) * (1.0h + _Glass * 3.0h);
                // Narrow cool reflections follow curved armor while the panel seams keep their ink.
                half reflection = saturate(dot(reflect(-view, n), sun.direction));
                half glossy = reflection * reflection;
                glossy *= glossy;
                glossy *= glossy;
                tint += input.finishResponse.y * (glossy * glossy + 0.22h * rim) * half3(0.105h, 0.019h, 0.135h);
                tint *= 1.0h - 0.76h * ink;
                if (_EnergizedEdges.w > 0)
                {
                    float reach = length(TransformWorldToObject(input.positionWS).xz);
                    half edge = 1.0h - smoothstep(0.6h, 2.7h, distancePx);
                    tint += _EnergizedEdges.rgb * edge * saturate((_EnergizedEdges.w-reach)*3.0);
                }
                half alpha = lerp(1.0h, 0.21h + 0.29h * rim + 0.20h * ink, _Glass);
                // Keep the walkable face readable when viewed straight down.
                half floorPane = _Glass * smoothstep(0.94h, 0.99h, abs(n.y));
                tint = lerp(tint, half3(0.30h, 0.34h, 0.37h), _Glass * 0.72h);
                alpha = lerp(alpha, 0.38h + 0.16h * rim + 0.12h * ink, floorPane);
                half underside = smoothstep(0.88h, 0.99h, abs(n.y)) * step(view.y, 0.0h);
                tint += underside * half3(0.034h, 0.071h, 0.12h) * (1.0h - 0.5h * ink);
                alpha = lerp(alpha, max(alpha, 0.68h), floorPane * underside);
                if (input.finishColor.a < 0.01h && _Glass < 0.5h)
                {
                    half depth = input.fog.y;
                    tint = lerp(tint, half3(0.034h, 0.024h, 0.057h), 0.42h * depth);
                    // Violet sky fill separates broad distant faces. Bare ink and
                    // emissive details keep their original values at every distance.
                    half skyFace = saturate(0.60h + 0.40h * n.x - 0.20h * n.z);
                    half fill = depth * (1.60h - 0.60h * depth) * skyFace *
                        input.finishResponse.z * (1.0h - 0.76h * ink);
                    tint += fill * half3(0.014h, 0.018h, 0.044h);
                }
                if (_UsePalette > 0.5 && input.finishColor.a > 0.01h)
                {
                    float3 a = input.positionWS - _DomainDistrict0.xyz;
                    float3 b = input.positionWS - _DomainDistrict1.xyz;
                    float3 c = input.positionWS - _DomainDistrict2.xyz;
                    half owner = _DomainDistrict0.w * step(dot(a,a),625.0)
                        + _DomainDistrict1.w * step(dot(b,b),625.0)
                        + _DomainDistrict2.w * step(dot(c,c),625.0);
                    half3 claim = owner > 0 ? half3(0.04h,0.83h,1.0h) : half3(1.0h,0.21h,0.035h);
                    tint = lerp(tint, claim * max(0.45h,max(tint.r,max(tint.g,tint.b))), saturate(abs(owner)));
                }
                return half4(MixFog(tint, input.fog.x), alpha);
            }
            ENDHLSL
        }
    }
}
