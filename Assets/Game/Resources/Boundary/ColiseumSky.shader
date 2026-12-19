Shader "Boundary/Coliseum Violet Sky"
{
    Properties
    {
        _Zenith ("Deep violet", Color) = (0.087, 0.042, 0.160, 1)
        _LowSky ("Twilight violet", Color) = (0.234, 0.135, 0.337, 1)
        _Horizon ("Dusty horizon", Color) = (0.374, 0.301, 0.448, 1)
        _Abyss ("Abyss", Color) = (0.053, 0.029, 0.086, 1)
        _Dust ("Hot dust", Color) = (0.385, 0.142, 0.123, 1)
        _Nebula ("Nebula", Color) = (0.234, 0.175, 0.47, 1)
        _Veil ("Nebula strength", Range(0, 1.5)) = 0.8
        _Stars ("Starlight", Range(0, 2)) = 0.65
        [NoScaleOffset] _DustDetail ("Galactic dust grain", 2D) = "black" {}
        [HideInInspector] _CoreDepth ("Vortex height", Float) = -93
    }
    SubShader
    {
        // After the camera's own skybox, before city glass and the accretion volume.
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-400" "RenderType"="Background" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Zenith, _LowSky, _Horizon, _Abyss, _Dust, _Nebula;
                float _Veil, _Stars, _CoreDepth;
            CBUFFER_END
            TEXTURE2D(_DustDetail);
            SAMPLER(sampler_DustDetail);

            struct SkyVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
                float3 eyeToCore : TEXCOORD1;
            };

            SkyVaryings Vert(float4 positionOS : POSITION)
            {
                SkyVaryings output;
                float3 eye = GetCameraPositionWS();
                output.direction = positionOS.xyz;
                output.positionCS = TransformWorldToHClip(eye + positionOS.xyz);
                output.positionCS.z = UNITY_RAW_FAR_CLIP_VALUE * output.positionCS.w;
                float3 core = TransformObjectToWorld(float3(0,0,0)) + float3(0,_CoreDepth,0);
                output.eyeToCore = core - eye;
                return output;
            }

            float Hash(float2 cell)
            {
                float3 p = frac(cell.xyx * float3(0.1031,0.1030,0.0973));
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float Clouds(float2 p)
            {
                float2 cell = floor(p);
                float2 t = frac(p);
                t = t * t * (3.0 - 2.0 * t);
                return lerp(lerp(Hash(cell), Hash(cell + float2(1,0)), t.x),
                            lerp(Hash(cell + float2(0,1)), Hash(cell + 1.0), t.x), t.y);
            }

            float Stars(float3 direction)
            {
                // A wrapped longitude grid gives the entire ride a continuous star field.
                float2 uv = float2(atan2(direction.x, direction.z) * 0.15915494 + 0.5,
                                   asin(clamp(direction.y,-1.0,1.0)) * 0.31830989 + 0.5);
                const float columns = 514.0;
                float2 grid = uv * float2(columns,257.0);
                float2 cell = floor(grid);
                cell.x -= columns * floor(cell.x / columns);
                float seed = Hash(cell);
                float2 center = 0.21 + 0.58 * float2(Hash(cell + 19.31), Hash(cell + 67.48));
                float2 offset = frac(grid) - center;
                offset.x *= sqrt(saturate(1.0 - direction.y * direction.y));
                float radius = 0.018 + 0.040 * seed * seed * seed;
                float aa = max(0.018, length(fwidth(direction)) * 36.0);
                float coverage = 1.0 - smoothstep(max(0.0,radius-aa),radius+aa,length(offset));
                return coverage * saturate(radius / aa) * smoothstep(0.74,1.0,seed) *
                       smoothstep(-0.036,0.085,direction.y) * (1.0-smoothstep(0.92,1.0,abs(direction.y)));
            }

            half4 Frag(SkyVaryings input) : SV_Target
            {
                float3 ray = normalize(input.direction);
                float y = ray.y;
                half3 sky = lerp(_Horizon.rgb,_LowSky.rgb,smoothstep(-0.035,0.066,y));
                sky = lerp(sky,_Zenith.rgb,smoothstep(0.04,0.195,y));
                sky = lerp(sky,_Abyss.rgb,smoothstep(0.015,0.39,-y));

                // Two warped noise frequencies vein the inclined galactic band.
                float2 local = float2(ray.x*1.4+ray.z*0.41,ray.y*2.3+ray.z*0.35);
                float broad = Clouds(local*5.0 + 8.77);
                float fine = Clouds(local*23.0 + 1.7*broad);
                float grain = Clouds(local*89.0 + 1.4*fine);
                float plane = dot(ray,float3(-0.063,0.98,0.20)) - 0.341 + (broad - 0.5) * 0.105;
                float veil = exp2(-abs(plane) * 36.0) * (0.20+0.80*fine) * broad;
                float strand = exp2(-abs(plane+(fine-0.5)*0.047+(grain-0.5)*0.015)*202.0);
                sky += _Nebula.rgb * (_Veil * (veil + 0.90*strand*broad*fine) * smoothstep(0.015,0.10,y));
                // This tile contains only dust grain sampled from the reference's empty sky.
                float longitude=atan2(ray.x,ray.z);
                float2 dustUV=float2(longitude*1.43239+0.17*broad, y*3.78-0.12+0.13*fine);
                float dust=SAMPLE_TEXTURE2D(_DustDetail,sampler_DustDetail,dustUV).r;
                float highBand=smoothstep(0.025,0.129,y)*(1.0-smoothstep(0.22,0.37,y));
                sky += half3(0.023,0.029,0.105) * (dust * highBand * _Veil);
                // Two cold clouds follow the existing dust lane. The western cloud fans
                // downward into a softer mauve bank; the horizon elsewhere stays clear.
                float westOffset = longitude + 0.17 + 0.92 * (y - 0.035) + 0.05 * (fine - 0.5);
                float eastOffset = longitude - 0.245 + 0.045 * (broad - 0.5);
                float west = exp2(-157.0 * westOffset * westOffset);
                float east = exp2(-230.0 * eastOffset * eastOffset) * highBand;
                float altitude = smoothstep(-0.036,0.026,y) * (1.0-smoothstep(0.19,0.29,y));
                float bank = 1.0 - smoothstep(0.035,0.205,abs(plane));
                float structure = saturate(0.43 * fine + 0.30 * grain + 0.75 * dust);
                float cloud = _Veil * altitude * bank * (1.55 * west + 0.80 * east);
                float light = 0.22 + 0.94 * structure * structure + 0.31 * strand;
                sky += cloud * light * lerp(half3(0.037,0.026,0.039), half3(0.039,0.033,0.089), highBand);
                // Resolve the bright edge of each cloud into knots along its sheared dust lane.
                // The inter-cloud gap stays dark, and the cloud measures several pixels even on a phone.
                float ridge = exp2(-61.0 * abs(plane + 0.029 + 0.064*(fine-0.5) + 0.021*(grain-0.5)));
                float knots = smoothstep(0.29,0.76,0.47*fine + 0.34*grain + 0.39*dust);
                float fringe = smoothstep(0.02,0.73,cloud) * highBand * (0.19 + 0.81*ridge)
                    * (0.11 + 1.12*knots) * lerp(0.68,1.0,west);
                sky += fringe * half3(0.034,0.027,0.086) +
                    cloud * (1.0-highBand) * half3(0.0038,0.0035,0.0035);
                sky += _Stars * Stars(ray) * half3(0.36,0.42,0.54) * (0.50 + 0.9*veil);

                // The orange dust is tied to the actual singularity as seen from this camera.
                float warm = smoothstep(0.85,0.997,dot(ray,normalize(input.eyeToCore))) * smoothstep(0.05,0.43,-y);
                sky += _Dust.rgb * warm * (0.29+0.45*broad);
                // Far below the walkways, the heated dust sheet curves around the
                // wreckage. Intersect in world space so the clouds have parallax from
                // the orbit and remain stationed around the pit as the camera moves.
                if (y < -0.05 && input.eyeToCore.y < 12.0)
                {
                    float t = (input.eyeToCore.y - 12.0) / y;
                    float2 basin = t * ray.xz - input.eyeToCore.xz;
                    float radius = length(basin);
                    float falloff = (1.0 - smoothstep(72.0, 183.0, radius)) * smoothstep(0.05,0.22,-y);
                    if (falloff > 0.0)
                    {
                        float2 stream = float2(basin.x + 0.35 * basin.y, basin.y - radius * 0.82);
                        float smoke = Clouds(stream * float2(0.019,0.047) + 2.19);
                        float eddy = Clouds(stream * float2(0.047,0.136) + smoke * 2.9);
                        float heat = falloff * smoothstep(0.15,0.86,0.60 * smoke + 0.40 * eddy);
                        // Emission concentrates near the core; the outer dust stays patchy between the wrecks.
                        heat *= lerp(1.14, 0.82, smoothstep(38.0, 104.0, radius));
                        float coreDust = (1.0 - smoothstep(31.0,86.0,radius)) *
                            smoothstep(0.40,0.79,0.36*smoke + 0.64*eddy);
                        sky += falloff * half3(0.023,0.0038,0.0058) +
                            heat * half3(0.15,0.015,0.012) + heat * heat * half3(0.16,0.036,0.011) +
                            heat * coreDust * half3(0.24,0.067,0.04);
                    }
                }
                return half4(sky,1);
            }
            ENDHLSL
        }
    }
}
