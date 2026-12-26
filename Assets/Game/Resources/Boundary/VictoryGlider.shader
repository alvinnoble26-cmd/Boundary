Shader "Boundary/Victory Glider"
{
    Properties { _City ("Page surface", 2D) = "white" {} _Fold ("Fold",Float) = 0 }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Cull Off ZWrite On
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _City;
            float _Fold;
            struct Pixel { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 world:TEXCOORD1; };
            Pixel vert(appdata_base v)
            {
                Pixel o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.texcoord.xy;
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                return o;
            }
            half4 frag(Pixel p):SV_Target
            {
                float3 n=normalize(cross(ddy(p.world),ddx(p.world)));
                float lighting=.45+.49*abs(dot(n,normalize(float3(.47,1,-.22))));
                half3 rgb=half3(.98,.93,.79);
                float sketch=dot(tex2D(_City,p.uv).rgb,half3(.21,.72,.07));
                float edge=saturate((abs(ddx(sketch))+abs(ddy(sketch)))*4);
                rgb*=1-(.30+.46*(1-_Fold))*edge;
                float rule=abs(frac(p.uv.y*21)-.5);
                rgb=lerp(rgb,half3(.031,.16,.27),.54*(1-smoothstep(.009,.047,rule)));
                float margin=abs(abs(p.uv.x-.5)-.336);
                rgb=lerp(rgb,half3(.8,.027,.007),1-smoothstep(.008,.015,margin));
                return half4(rgb*lighting,1);
            }
            ENDCG
        }
    }
}
