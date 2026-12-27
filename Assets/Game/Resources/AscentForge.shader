Shader "Entropy/AscentForge"
{
    Properties { _Color ("Enamel", Color) = (1,1,1,1) _Glow ("Glow", Range(0,1)) = 0 }
    SubShader {
        Tags { "RenderType"="Opaque" }
        Pass {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct v2f { float4 pos : SV_POSITION; float3 n:TEXCOORD0; float3 v:TEXCOORD1; };
            float4 _Color;
            float _Glow;
            v2f vert(appdata_base v) {
                v2f o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.n=mul((float3x3)UNITY_MATRIX_IT_MV,v.normal);
                o.v=-UnityObjectToViewPos(v.vertex);
                return o;
            }
            fixed4 frag(v2f i):SV_Target {
                float3 n=normalize(i.n),v=normalize(i.v);
                if(dot(n,v)<0) n=-n;
                float3 h=normalize(float3(-.65,.8,1)+v);
                float f=1-saturate(dot(n,v));
                float spec=pow(saturate(dot(n,h)),42);
                float3 c=_Color.rgb;
                float3 lit=c*(.29+.86*saturate(dot(n,normalize(float3(-.45,.85,.57)))))+
                    float3(.22,.55,1)*pow(f,2)+spec*.76+.22*pow(saturate(dot(n,normalize(float3(.6,-.7,.25)))),9);
                return float4(lerp(lit,c*1.22+.09+pow(f,4)*.23,_Glow),1);
            }
            ENDCG
        }
    }
}
