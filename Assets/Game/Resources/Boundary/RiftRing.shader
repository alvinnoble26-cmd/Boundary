Shader "Boundary/Rift Ring"
{
    Properties { _Tint ("Ring color", Color) = (0.55,0.25,1,1) }
    SubShader
    {
        Tags { "Queue"="Transparent+40" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Tint;
            CBUFFER_END
            struct Attr { float4 positionOS : POSITION; float2 uv:TEXCOORD0; };
            struct Vary { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            Vary vert(Attr v)
            {
                Vary o;
                o.pos = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv * 2 - 1;
                return o;
            }
            half4 frag(Vary v) : SV_Target
            {
                float2 p=v.uv;
                float r=length(p);
                float a=atan2(p.y,p.x) - _Time.y * 1.9;
                float aa=max(.008,fwidth(r));
                float glow=exp(-abs(r-.55)*9);
                float band=1-smoothstep(.028,.045+aa,abs(r-.56));
                float sweep=pow(saturate(.5+.5*cos(a*2)),6);
                float streak=(1-smoothstep(.008,.018+aa,abs(r-.67)))*saturate(.25+cos(3*a));
                float2 tilted=float2(.92*p.x+.39*p.y,-.39*p.x+.92*p.y);
                float arc=length(tilted*float2(1.14,4.6));
                float orbit=(1-smoothstep(.03,.06+fwidth(arc),abs(arc-1)))*step(0.0,max(-tilted.y,r-.57));
                float rim=band+streak*.93+orbit*.96;
                float3 color=_Tint.rgb*(.8+glow+rim) + (sweep*band+.65*orbit+streak)*float3(.95,.88,.74);
                color=lerp(float3(.016,.006,.047),color,smoothstep(.39,.56,r)+saturate(orbit)*(1-smoothstep(.39,.56,r)));
                float alpha=saturate(glow*.73+rim+(1-smoothstep(.48,.55,r))*.92);
                return half4(color,alpha*_Tint.a);
            }
            ENDHLSL
        }
    }
}
