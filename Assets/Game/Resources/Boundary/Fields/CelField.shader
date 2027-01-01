Shader "Boundary/Cel Field"
{
    Properties
    {
        _MainTex ("Shockwave", 2D) = "white" {}
        _Flow ("Ribbon 0, plasma 1, jet blast 2, magnetic arc -1", Float) = 0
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
            float _Well, _Flow;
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
                // The line renderers stretch U along the entire path and V across it.
                float x = i.uv.x;
                half d = abs(i.uv.y * 2 - 1);
                if (_Flow > .5)
                {
                    float flow = x * 51 + _Time.y * 13;
                    half ripple = sin(flow + sin(flow * .47)) * .09 + sin(flow * 2.71 + d * 9) * .045;
                    half shock = abs(sin(20*x + .35*sin(_Time.y*6)));
                    half r = d * (1.3 - .42 * shock) + ripple*d;
                    half heat = 1 - smoothstep(.06, .64, r);
                    half3 gas = lerp(half3(1.3,.12,.012), half3(2.6,1.24,.16), heat);
                    gas = lerp(gas, half3(3,2.8,1.9), 1-smoothstep(.02,.23,r));
                    // The hot core ripples inside a stable luminous edge at the damage radius.
                    half opacity = 1-smoothstep(.16,1,r);
                    if (_Flow > 1.5)
                    {
                        half rim = smoothstep(.91,.985,d);
                        gas += rim * half3(1.1,.86,.24);
                        opacity = max(opacity, .09 + .58*rim);
                    }
                    return half4(gas, opacity*i.color.a);
                }
                if (_Flow < -.5)
                {
                    half front = saturate(1 - 11 * abs(frac(x * 2 - _Time.y * 1.65) - .5));
                    half spine = 1 - smoothstep(.01,.28,d);
                    half3 field = i.color.rgb * (.8 + 1.6*front) + spine * (.35 + front);
                    return half4(field, (1-smoothstep(.04,1,d)) * i.color.a);
                }
                float angle = (i.uv.x - _Time.y * .24) * 6.28318;
                float2 sampleUV = .5 + (.30 + .17*i.uv.y)*float2(cos(angle),sin(angle));
                half4 shock = SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,sampleUV);
                if (_Well < .5)
                {
                    half swirl = .5 + .5*sin(angle*5 + i.uv.y*12 + shock.r*4);
                    half hot = saturate(.18 + .48*swirl + .49*shock.r - i.uv.y*.22);
                    half3 gas = lerp(half3(.7,.035,.005), half3(2.1,.78,.045), hot);
                    gas += half3(1,1,.8) * smoothstep(.72,1,hot);
                    return half4(gas, (.4 + .52*hot) * (1-smoothstep(.25,1,d)));
                }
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
