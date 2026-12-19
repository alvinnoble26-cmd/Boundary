Shader "Boundary/Cel Field"
{
    Properties
    {
        _MainTex ("Shockwave", 2D) = "white" {}
        _Well ("Gravity well spectrum", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float _Well;
            struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = i.uv;
                o.color = i.color;
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                float angle = (i.uv.x - _Time.y * .24) * 6.28318;
                float2 sampleUV = .5 + (.30 + .17*i.uv.y)*float2(cos(angle),sin(angle));
                half4 shock = SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,sampleUV);
                half edge = smoothstep(.82,.91,i.uv.y);
                half ink = smoothstep(.035,.085,i.uv.y);
                half cut = smoothstep(.46,.49,frac(i.uv.x*3-.7*_Time.y+i.uv.y*.18));
                half3 c = i.color.rgb*(.65h+.35h*cut+.36h*shock.r);
                half corona = pow(saturate(sin(angle * 3 + 7*i.uv.y)),6);
                half3 wellColor = lerp(half3(.10,.025,.34),half3(.68,.29,1.9),cut)
                    + corona * half3(.54,1.35,1.6);
                c = lerp(c,wellColor,_Well);
                return half4(lerp(.024h.xxx,c*1.45h+edge*.65h,ink),.92h);
            }
            ENDHLSL
        }
    }
}
