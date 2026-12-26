Shader "Boundary/Ascent Enamel"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Vertex { float4 p : POSITION; float3 n : NORMAL; half4 paint : COLOR; };
            struct Pixel { float4 pos : SV_POSITION; half4 paint : COLOR; half3 n : TEXCOORD0; float3 view : TEXCOORD1; };
            Pixel vert(Vertex v)
            {
                Pixel o;
                o.pos=UnityObjectToClipPos(v.p);
                o.view=-UnityObjectToViewPos(v.p);
                o.n=mul((float3x3)UNITY_MATRIX_V,UnityObjectToWorldNormal(v.n));
                o.paint=v.paint;
                return o;
            }
            half4 frag(Pixel i) : SV_Target
            {
                half3 v=normalize(i.view), n=normalize(i.n);
                if (dot(v,n)<0) n=-n;
                half3 light=normalize(half3(-.52,.8,.64));
                half rim=1-saturate(dot(n,v));
                half facing=saturate(dot(n,light)*.65+.35);
                half shine=saturate(dot(normalize(light+v),n));
                half3 color=i.paint.rgb*lerp(half3(.46,.52,.71),half3(1.12,1.07,1.03),facing);
                color+=half3(.26,.33,.45)*rim*rim + .32*pow(shine,36);
                color=lerp(color,i.paint.rgb*1.18,i.paint.a);
                #ifndef UNITY_COLORSPACE_GAMMA
                color=GammaToLinearSpace(color);
                #endif
                return half4(color,1);
            }
            ENDCG
        }
    }
}
