Shader "Boundary/AlienAssembly"
{
    Properties
    {
        _MainTex ("Skin", 2D) = "white" {}
        _Tint ("Tint", Color) = (1,1,1,1)
        _Plane ("Assembly height", Float) = 0
        _Accent ("Assembly accent", Color) = (0.1,0.95,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Input { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct Output { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 world : TEXCOORD1; float light : TEXCOORD2; };
            sampler2D _MainTex;
            float4 _Tint, _MainTex_ST, _Accent;
            float _Plane;
            Output vert(Input v) {
                Output o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.light=.62+.38*saturate(dot(UnityObjectToWorldNormal(v.normal),normalize(float3(.4,.8,.3))));
                o.uv=TRANSFORM_TEX(v.uv,_MainTex);
                return o;
            }
            half4 frag(Output i) : SV_Target {
                float depth=_Plane-i.world.y;
                clip(depth);
                half3 skin=tex2D(_MainTex,i.uv).rgb*_Tint.rgb*i.light;
                float bands=pow(saturate(cos(i.world.y*85)),10);
                return half4(skin+_Accent.rgb*(1-smoothstep(0,.09,depth)+.15*bands),1);
            }
            ENDCG
        }
    }
}
