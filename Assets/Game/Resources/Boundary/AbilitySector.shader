Shader "Boundary/AbilitySector"
{
    Properties { _Progress("Recharge per half",Vector)=(-1,-1,0,0) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Progress;
            struct Data { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            Data vert(appdata_full v)
            {
                Data o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.texcoord.xy; o.color=v.color; return o;
            }
            fixed4 frag(Data i):SV_Target
            {
                float amount=i.uv.x<.5 ? _Progress.x : _Progress.y;
                fixed4 c=i.color;
                if(amount>=0)
                    c.rgb=lerp(float3(.025,.065,.085),float3(.10,.55,.65),step(i.uv.y,amount));
                return c;
            }
            ENDCG
        }
    }
}
