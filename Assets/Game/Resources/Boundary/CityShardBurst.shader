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
            float _StartTime, _GlassShards, _BurstSeed;
            float3 _Impulse;
            struct Input { float3 position:POSITION; float3 velocity:TEXCOORD0; };
            struct Output { float4 position:SV_POSITION; half alpha:TEXCOORD0; };
            Output Vert(Input v)
            {
                Output o;
                float t = clamp(_Time.y - _StartTime, 0, .75);
                // Each triangle shares its velocity key across all three vertices.
                float3 n = frac(sin(dot(v.velocity,float3(17.17,9.73,6.31)) +
                    _BurstSeed + float3(.17,2.41,4.73)) * 4283.71);
                float life = .39 + .36*n.z;
                float fade = saturate(1-t/life);
                float3 axis = normalize(n-.5 + float3(.001,0,0));
                float a = t*(n.y-.5)*37;
                float3 vertex = v.position*lerp(.58,2.25,n.x)*fade;
                float3 spin = vertex*cos(a)+cross(axis,vertex)*sin(a)+axis*dot(axis,vertex)*(1-cos(a));
                float3 scatter = (n-.5)*13;
                scatter.y += lerp(2.4,-5.8,_GlassShards);
                float3 velocity = _Impulse*(.38+.68*n.y)+scatter;
                float3 world = TransformObjectToWorld(spin)+velocity*t;
                world.y -= 4.905*t*t;
                o.position = TransformWorldToHClip(world);
                o.alpha = saturate(fade*2);
                return o;
            }
            half4 Frag(Output i):SV_Target { return half4(lerp(half3(.84,.75,.60), half3(.78,.92,1.0), _GlassShards),i.alpha); }
            ENDHLSL
        }
    }
}
