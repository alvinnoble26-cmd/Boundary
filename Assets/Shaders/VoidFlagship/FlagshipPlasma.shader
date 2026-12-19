Shader "Boundary/Void Flagship"
{
    Properties
    {
        _BaseMap("Armor and inlays", 2D) = "white" {}
        _MetallicGlossMap("Metal and smoothness", 2D) = "white" {}
        [Normal] _BumpMap("Panel engraving", 2D) = "bump" {}
        _EmissionMap("Plasma channels", 2D) = "black" {}
        _DamageTier("Damage tier", Range(0,3)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "SingularityRim.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_MetallicGlossMap); TEXTURE2D(_BumpMap); TEXTURE2D(_EmissionMap);
            CBUFFER_START(UnityPerMaterial)
            float _DamageTier;
            CBUFFER_END
            struct Input { float4 pos:POSITION; float3 normal:NORMAL; float4 tangent:TANGENT; float2 uv:TEXCOORD0; };
            struct Output { float4 pos:SV_POSITION; float3 world:TEXCOORD0; half3 n:TEXCOORD1;
                half4 t:TEXCOORD2; float2 uv:TEXCOORD3; half fog:TEXCOORD4; };
            Output Vert(Input v)
            {
                Output o;
                o.world = TransformObjectToWorld(v.pos.xyz);
                o.pos = TransformWorldToHClip(o.world);
                o.n = TransformObjectToWorldNormal(v.normal);
                o.t = half4(TransformObjectToWorldDir(v.tangent.xyz), v.tangent.w * GetOddNegativeScale());
                o.uv = v.uv;
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }
            half4 Frag(Output i):SV_Target
            {
                half3 base = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
                half4 metal = SAMPLE_TEXTURE2D(_MetallicGlossMap,sampler_BaseMap,i.uv);
                half3 detail = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap,sampler_BaseMap,i.uv));
                half3 n = normalize(i.n*detail.z + i.t.xyz*detail.x + cross(i.n,i.t.xyz)*i.t.w*detail.y);
                half3 v = GetWorldSpaceNormalizeViewDir(i.world);
                half rim = 1-saturate(dot(n,v));
                Light sun = GetMainLight();
                half spec = pow(saturate(dot(n,normalize(v+sun.direction))), exp2(3+metal.a*6));
                half3 f0 = lerp(.04h,base,metal.r);
                half3 color = base*(.35h+SampleSH(n)+saturate(dot(n,sun.direction))*sun.color)
                    + (spec*sun.color*3 + GlossyEnvironmentReflection(reflect(-v,n),1-metal.a,1))*f0;
                color *= 1-.18h*_DamageTier;
                float phase = i.uv.x*150 + i.world.z*.4 + _Time.y*3;
                half flow = .76h+.24h*sin(phase);
                half flicker = 1-saturate(_DamageTier*.36h)*saturate(sin(phase*2.7)*sin(_Time.y*17));
                half3 energy = SAMPLE_TEXTURE2D(_EmissionMap,sampler_BaseMap,i.uv).rgb;
                color += energy * (4.5h*flow*flicker*(1+rim*.2h)*(1-step(2.5h,_DamageTier)));
                if (_DamageTier > .5h && _DamageTier < 2.5h)
                {
                    // World-space fault lines stay continuous across atlas islands.
                    float2 plate = i.world.xz + i.world.y * float2(.47,.83);
                    float fault = plate.y*.28 + abs(frac(plate.x*.42)-.5)*.69
                        + abs(frac(plate.x*.93+plate.y*.07)-.5)*.14;
                    float edge = abs(frac(fault)-.5);
                    float width = .003 + .008*(_DamageTier-1);
                    half seam = 1-smoothstep(width,width+max(.002,fwidth(fault)),edge);
                    color += half3(.9,.085,2) * seam * flicker;
                }
                color += SingularityRim(n,rim*rim,i.world);
                return half4(MixFog(color,i.fog),1);
            }
            ENDHLSL
        }
    }
}
