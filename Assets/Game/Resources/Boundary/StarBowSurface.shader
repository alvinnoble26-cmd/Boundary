Shader "Boundary/Solar Receiver"
{
    Properties
    {
        _Pulse("Discharge",Float)=1
        _Load("Cell power",Float)=1
        _Veins("Flowing seams",Float)=0
        _SrgbInk("Painted vertex colors",Float)=0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Pulse,_Load,_Veins,_SrgbInk;
            float4 _CellPosition,_BorePosition;
            struct Vertex { float4 vertex:POSITION; float3 normal:NORMAL; half4 color:COLOR; };
            struct Surface { float4 vertex:SV_POSITION; half4 color:COLOR; float3 n:TEXCOORD0; float3 v:TEXCOORD1; float depth:TEXCOORD2; };
            Surface vert(Vertex i)
            {
                Surface o;
                o.vertex=UnityObjectToClipPos(i.vertex);
                o.color=i.color;
                // The painted equipment is exported as sRGB corner attributes.
                // Unity samples mesh colors directly, unlike sRGB textures.
                #ifndef UNITY_COLORSPACE_GAMMA
                if (_SrgbInk > .5) o.color.rgb = GammaToLinearSpace(i.color.rgb);
                #endif
                // Pulse the emissive veins along the cuff in mesh space, even
                // when a first-person arm rotates independently of the camera.
                if (_Veins > .5 && i.color.a < .6)
                    o.color.rgb *= .8 + .55 * sin(dot(i.vertex.xyz,float3(.057,.112,.185)) - 7*_Time.y);
                o.n=UnityObjectToWorldNormal(i.normal);
                o.v=WorldSpaceViewDir(i.vertex);
                float3 axis=_BorePosition.xyz-_CellPosition.xyz;
                float3 pos=mul(unity_ObjectToWorld,i.vertex).xyz;
                o.depth=dot(pos-_CellPosition.xyz,axis)/max(.000001,dot(axis,axis));
                return o;
            }
            half4 frag(Surface i):SV_Target
            {
                float3 n=normalize(i.n),v=normalize(i.v),l=normalize(float3(-.35,.78,.42));
                float rim=pow(1-saturate(dot(n,v)),3);
                float3 reflected=reflect(-v,n);
                float strip=pow(saturate(1-abs(reflected.y-.43)*2.5),5);
                half3 metal=i.color.rgb*(.29+.8*saturate(dot(n,l)))+
                    half3(.70,.78,.85)*(.11*rim+.26*strip)+
                    .72*pow(saturate(dot(n,normalize(v+l))),32);
                // Face light keeps the inward-facing fins and page folds visible
                // even when the local camera looks along the length of the bore.
                metal += _SrgbInk * i.color.rgb * (.16 + .24*saturate(dot(n,v)));
                float wave=(1-_Pulse) * lerp(.35,1,saturate(i.depth));
                half3 plasma=i.color.rgb*(1.2+1.45*_Load+3.8*wave);
                return half4(lerp(plasma,metal,step(.6,i.color.a)),1);
            }
            ENDCG
        }
    }
}
