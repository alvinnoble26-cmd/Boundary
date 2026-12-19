Shader "Boundary/Coliseum Accretion"
{
    Properties
    {
        _Emission ("Disk radiance", Range(0,3)) = 1.25
        _FlowRate ("Orbital flow rate", Range(0,2)) = 0.65
        _AccretionScale ("Accretion scale", Range(0.75,1.15)) = 1.1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "RenderType"="Transparent" }
        Pass
        {
            Name "Accretion"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front
            ZWrite Off
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ COLISEUM_OUTFLOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Emission;
                float _FlowRate;
                float _AccretionScale;
            CBUFFER_END

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 viewRay : TEXCOORD0;
                #if defined(COLISEUM_OUTFLOW)
                float3 outward : TEXCOORD1;
                float2 flowUV : TEXCOORD2;
                #else
                float3 eyeFromCore : TEXCOORD1;
                #endif
            };

            Varyings Vert(float4 pos : POSITION, float3 normal : NORMAL, float2 uv : TEXCOORD0)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(pos.xyz);
                o.clip = TransformWorldToHClip(world);
                o.viewRay = world - GetCameraPositionWS();
                #if defined(COLISEUM_OUTFLOW)
                o.outward = TransformObjectToWorldNormal(normal);
                o.flowUV = uv;
                #else
                o.eyeFromCore = GetCameraPositionWS() - TransformObjectToWorld(float3(0,0,0));
                #endif
                return o;
            }

            float Grain(float2 cell)
            {
                float3 q = frac(cell.xyx * float3(0.1031, 0.11369, 0.13787));
                q += dot(q, q.yzx + 19.19);
                return frac((q.x + q.y) * q.z);
            }

            float Cloud(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Grain(cell), Grain(cell + float2(1,0)), f.x),
                    lerp(Grain(cell + float2(0,1)), Grain(cell + 1.0), f.x), f.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                #if defined(COLISEUM_OUTFLOW)
                float along = i.flowUV.x;
                float angle = i.flowUV.y * 6.2831853;
                float elapsed = _Time.y * _FlowRate;
                float2 orbit = float2(cos(angle), sin(angle));
                float churn = Cloud(orbit * 1.42 + float2(along * 11.7 - elapsed * 0.20, along * 5.8));
                float gust = Cloud(orbit * 3.14 + float2(along * 23.0 - elapsed * 0.37, churn * 3.7));
                float helix = angle * 2.0 - along * 24.8 + 5.3 * churn + 1.5 * gust;
                float warp = abs(sin(helix));
                float contour = exp2(-warp * 9.8) + 0.24 * exp2(-abs(warp - 0.31) * 15.0);
                float taper = smoothstep(0.0,0.13,along) * (1.0 - smoothstep(0.76,1.0,along));
                float thickness = abs(dot(normalize(i.outward), normalize(i.viewRay)));
                // Expose gaps between the curled fingers. A bright, continuous tube
                // reads as a second bridge when seen from the high promenade.
                float feather = smoothstep(0.05,0.72,thickness + 0.30 * (gust - 0.5)) * taper;
                float finger = feather * smoothstep(0.24,0.72,churn * 0.57 + gust * 0.43) * contour;
                float cloud = feather * smoothstep(0.24,0.70,churn * gust + 0.29 * contour);
                float3 glow = cloud * float3(1.25,0.105,0.020) + finger * float3(2.23,0.43,0.045);
                // The crest of a strand goes incandescent while light still falls through the gaps.
                float spark = finger * smoothstep(0.42,0.79,gust) * saturate(contour);
                glow += finger * finger * float3(0.72,1.02,0.32) + spark * float3(2.20,1.64,0.81);
                return half4(glow * _Emission, saturate(cloud * 0.69 + finger * 0.83));
                #else
                // Intersect a thin tilted disk and project a circular photon rim analytically.
                // No ray marching, textures, camera-specific geometry or per-frame C# work.
                float3 d = normalize(i.viewRay);
                float3 eye = i.eyeFromCore / _AccretionScale;
                float closest = -dot(eye, d);
                if (closest < 0.0) discard;
                float3 offset = eye + d * closest;
                float impact = length(offset);
                const float shadowRadius = 16.0;
                float aa = max(0.07, fwidth(impact));
                float shadow = 1.0 - smoothstep(shadowRadius - aa, shadowRadius + aa, impact);

                const float3 planeNormal = float3(-0.18, 0.911, 0.371);
                float latitude = dot(offset, planeNormal) / max(impact, 0.1);
                float edge = max(0.0, impact - shadowRadius);
                float photon = exp2(-edge * 3.15) * (1.0 - shadow);
                float aureole = exp2(-edge * 0.125) * (1.0 - shadow);
                // A lensed image of the far-side gas curls above and below the shadow.
                // The upper arc is hotter and broader; the horizon stays visible between arcs.
                float lensDust = Cloud(offset.xz * 0.12 + _Time.y * _FlowRate * float2(0.016,0.026));
                float upperLimb = smoothstep(-0.23, 0.55, latitude);
                float archRadius = 20.8 + 1.55 * (lensDust - 0.5) + 0.48 * sin(5.5 * latitude + 1.4 * lensDust);
                float lensRadius = impact - archRadius;
                float limbMask = smoothstep(0.035, 0.42, abs(latitude)) * (1.0 - shadow);
                float arch = exp2(-abs(lensRadius) * lerp(0.94,0.51,upperLimb)) * limbMask;
                float veil = 0.92 + 0.08 * sin((impact - 16.0) * 1.64 + 2.1 * latitude + 3.8 * lensDust);
                // A thin white horizon borders a dark copper gap under the disk.
                // Far-side rays sweep higher into a warm turbulent atmosphere.
                float upperDust = aureole * (0.51 + 1.18 * lensDust) * (0.66 + 0.34 * upperLimb);
                float basin = (1.0 - smoothstep(21.0,48.0,impact)) * (1.0 - shadow) *
                    (0.18 + 0.51 * lensDust) * (0.5 + 0.5 * upperLimb);
                float darkEdge = saturate(impact / shadowRadius);
                darkEdge *= darkEdge;
                float3 light = _Emission * (photon * float3(3.55,2.73,2.15) +
                    upperDust * float3(0.75,0.11,0.043) + basin * float3(0.54,0.065,0.025) +
                    arch * veil * lerp(float3(1.42,0.39,0.18),float3(3.02,1.19,0.74),upperLimb) +
                    shadow * darkEdge * darkEdge * float3(0.22,0.052,0.043));
                float opacity = saturate(shadow + 0.96 * photon + 0.44 * aureole + 0.92 * arch);

                float denom = dot(d, planeNormal);
                if (abs(denom) > 0.0001)
                {
                    float t = -dot(eye, planeNormal) / denom;
                    float3 p = eye + d * t;
                    float r = length(p);
                    if (t > 0.0 && r < 88.0 && r > 15.9)
                    {
                        float a = atan2(p.z, p.x);
                        float fade = 1.0 - smoothstep(43.0, 88.0, r);
                        float flow = _Time.y * _FlowRate;
                        float disc = smoothstep(15.9, 18.0, r) * fade;
                        float nearSide = 1.0 - shadow * step(closest, t);
                        float knots = Cloud(p.xz * 0.083 + float2(flow * 0.047, -flow * 0.031));
                        float wisps = Cloud(p.xz * 0.21 + knots * 2.4 - flow * 0.024);
                        float curl = sin(3.0 * a + 0.15 * r - flow * 0.36) + knots * 3.1;
                        float stream = 0.5 + 0.5 * sin(r * 0.91 + 5.0 * a + curl * 1.7 - flow * 0.55);
                        float fine = 0.5 + 0.5 * sin(r * 3.13 - 9.0 * a + 2.2 * curl - flow * 0.69);
                        float lane = 0.5 + 0.5 * sin(r * 0.37 + 2.0 * a + 0.88 * curl - flow * 0.28);
                        float torus = exp2(-max(0.0, r - 20.0) * 0.077);
                        float heat = disc * nearSide * torus * (0.35 + 0.65 * stream) *
                            (0.46 + 0.54 * lane) * (0.72 + 0.28 * fine) * (0.5 + 0.92 * knots);
                        float dust = disc * nearSide * (0.07 + 0.14 * lane + 0.19 * wisps);
                        float hotRadius = 23.7 + 1.55 * sin(2.0 * a + curl * 0.28) + 2.4 * (knots - 0.5);
                        float belt = disc * nearSide * exp2(-abs(r - hotRadius) * 0.18) *
                            (0.62 + 0.38 * stream) * (0.67 + 0.33 * wisps);
                        // Warped, broken streamers peel away on the leading limb.
                        // Their orange glow breaks the regularity of the projected lensed rings.
                        float plumeRadius = 47.0 + 8.3 * sin(2.0 * a + curl * 0.48) + 8.0 * (wisps - 0.5);
                        float strandDistance = abs(r - plumeRadius);
                        float strand = exp2(-strandDistance * 0.64) + 0.47 * exp2(-abs(strandDistance - 4.1) * 0.86);
                        float plume = disc * nearSide * smoothstep(-0.25,0.72,-p.x / r) * strand *
                            smoothstep(0.18,0.69,0.61 * wisps + 0.39 * stream);
                        float alpha = saturate(dust + heat * 1.25 + belt * 0.85 + plume * 0.68);
                        float3 gas = dust * float3(1.38,0.16,0.070) + plume * float3(2.45,0.46,0.076) +
                            heat * float3(3.05,1.12,0.45) + heat * heat * float3(1.2,1.7,1.5) +
                            belt * float3(3.65,2.08,1.38);
                        float caustic = belt * smoothstep(0.39,0.75,0.57*wisps + 0.43*knots);
                        gas += caustic * float3(0.94,0.80,0.74);
                        light = light * (1.0 - alpha) + gas * _Emission;
                        opacity += (1.0 - opacity) * alpha;
                    }
                }
                // Preserve copper filaments when the mobile output is LDR. Only the
                // hottest caustics cross 1.0 and feed the local HDR bloom.
                float crest = saturate((light.g - 1.70) * 0.72);
                light = 1.18 * (1.0 - exp2(-light * 1.52)) + crest * crest * float3(0.82,0.72,0.49);
                return half4(light, opacity);
                #endif
            }
            ENDHLSL
        }
    }
}
