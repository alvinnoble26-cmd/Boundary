Shader "Boundary/StarContainment" {
    SubShader {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Input { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; };
            struct Output {float4 position:SV_POSITION; float3 normal:TEXCOORD0; float3 eye:TEXCOORD1;float2 uv:TEXCOORD2;};
            Output vert(Input v){
                Output o; o.position=UnityObjectToClipPos(v.vertex);
                o.normal=UnityObjectToWorldNormal(v.normal); o.eye=WorldSpaceViewDir(v.vertex);
                o.uv=v.uv;return o;
            }
            half4 frag(Output i):SV_Target {
                float rim=pow(1-saturate(dot(normalize(i.normal),normalize(i.eye))),1.8);
                float2 panel=abs(frac(i.uv*float2(22,12)+.5)-.5);
                float seam=1-smoothstep(.017,.038,min(panel.x,panel.y));
                half3 color=lerp(half3(1,.045,.52),half3(1,.48,.85),rim);
                return half4(lerp(color,half3(.13,.014,.19),seam),saturate(.18+.8*rim+.55*seam));
            }
            ENDCG
        }
    }
}
