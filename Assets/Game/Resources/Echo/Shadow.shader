Shader "Boundary/EchoShadow"
{
    Properties
    {
        _MainTex ("Skin", 2D) = "white" {}
        _Color ("Skin tint", Color) = (1,1,1,1)
        _Fade ("Visibility", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_ST, _Color;
            float _Fade;
            struct Output { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float light:TEXCOORD1; };
            Output vert(appdata_base v)
            {
                Output o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.light = saturate(UnityObjectToWorldNormal(v.normal).y * .5 + .5);
                return o;
            }
            fixed4 frag(Output i):SV_Target
            {
                fixed4 skin = tex2D(_MainTex, i.uv) * _Color;
                return fixed4(lerp(skin.rgb, float3(.87,.96,1), .35 + .42*i.light), skin.a * .68 * _Fade);
            }
            ENDCG
        }
    }
}
