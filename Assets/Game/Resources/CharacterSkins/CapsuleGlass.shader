Shader "Boundary/Capsule Glass"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Varyings
            {
                float4 clipPos : SV_POSITION;
                half3 n : TEXCOORD0;
                float3 v : TEXCOORD1;
            };
            Varyings vert(appdata_base input)
            {
                Varyings o;
                o.clipPos = UnityObjectToClipPos(input.vertex);
                o.n = mul((float3x3)UNITY_MATRIX_V, UnityObjectToWorldNormal(input.normal));
                o.v = -UnityObjectToViewPos(input.vertex);
                return o;
            }
            half4 frag(Varyings s) : SV_Target
            {
                half3 v = normalize(s.v), n = normalize(s.n);
                half3 r = reflect(-v,n);
                half edge = pow(1-saturate(dot(n,v)),2.4);
                half key = pow(saturate(dot(r,half3(-.443,.793,.42))),25);
                half fill = pow(saturate(dot(r,half3(.83,-.31,.46))),12);
                half3 tint = lerp(half3(.43,.57,1),half3(1,.67,.19),saturate(.5-r.y));
                return half4(tint + key*.91+fill*.35,saturate(edge*.91+.62*key+.23*fill+.023));
            }
            ENDCG
        }
    }
}
