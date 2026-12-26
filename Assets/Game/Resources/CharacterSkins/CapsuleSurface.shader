Shader "Boundary/Capsule Surface"
{
    Properties
    {
        _MainTex ("Pigment atlas", 2D) = "white" {}
        _Energy ("Core charge", Float) = 0
        _MoltDissolve ("Moth transition", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        // Thin paper, membranes and feathers have two visible faces.
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            half _Energy, _MoltDissolve;

            struct MeshVertex
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 texcoord : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 clipPos : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 n : TEXCOORD1;
                float3 v : TEXCOORD2;
                half contact : TEXCOORD3;
            };

            Varyings vert(MeshVertex input)
            {
                Varyings o;
                float2 uv = input.texcoord.xy * 4;
                half tile = floor(uv.x) + 4 * floor(uv.y);
                // A segmented paper tail carries its own root-to-tip bend mask.
                if (input.color.r > .5)
                {
                    float wave = sin(9*frac(uv.x) - _Time.y * 5);
                    input.vertex.xyz += float3(.003,.021,.015) * wave * frac(uv.x) * length(input.vertex.xyz);
                }
                if (tile == 8)
                {
                    float beat = floor(12 * _Time.y);
                    input.texcoord.x += .00056 * sin(beat * 2.6 + 21 * uv.y);
                }
                o.clipPos = UnityObjectToClipPos(input.vertex);
                o.uv = input.texcoord.xy;
                o.contact = input.color.a;
                o.n = mul((float3x3)UNITY_MATRIX_V, UnityObjectToWorldNormal(input.normal));
                o.v = -UnityObjectToViewPos(input.vertex);
                return o;
            }

            half4 frag(Varyings s) : SV_Target
            {
                half3 v = normalize(s.v), n = normalize(s.n);
                n *= dot(n,v) < 0 ? -1 : 1;
                half nv = saturate(dot(n,v));
                half3 r = reflect(-v,n);
                half grazing = 1-nv;
                half rim = grazing*grazing;
                float2 uv = s.uv * 4;
                half tile = floor(uv.x) + 4*floor(uv.y);
                half2 local = (frac(uv)-.5)*2.04;
                // Cap the footprint of thin ink strokes and grazing edges to
                // the baked gutter. Coarser mips would sample a neighbouring tile.
                const float gutter = 4.0 / 2048;
                float2 dx = clamp(ddx(s.uv),-gutter,gutter);
                float2 dy = clamp(ddy(s.uv),-gutter,gutter);
                half3 dye = tex2Dgrad(_MainTex,s.uv,dx,dy).rgb;
                // A stable studio key and backlight keep the capsule readable
                // in both the isolated inventory camera and shadowed alleys.
                half warm = saturate(dot(n,half3(-.49,.73,.451)));
                half cold = saturate(dot(n,half3(.72,.28,-.63)));
                half spec = pow(saturate(dot(r,half3(-.507,.721,.472))),38);
                half edgeLine = pow(saturate(1-abs(r.x-.91)*1.62),9) * saturate(r.y+.55);
                half3 edge = (half3(.80,.42,.17)*saturate(.49-n.x) +
                              half3(.14,.64,.83)*saturate(.38+n.x)) * rim;
                half3 col = dye * (half3(.57,.49,.51) + warm * half3(.61,.58,.57)
                            + cold*half3(.13,.31,.41)) + .2*edge + spec*.09;
                if (tile < 3)
                {
                    col += half3(1,.53,.12) * (.43*rim + .15*spec);
                    if (tile==2) col += half3(.11,.022,.002)*saturate(-n.y+.22);
                }
                else if (tile == 3)
                {
                    half box = pow(saturate(1-abs(r.y-.45)*2.55),8) * saturate(.20-r.x);
                    col = dye*.58 + .63*edge + .25*edgeLine*half3(.64,.81,.98)
                        + .24*box*half3(.95,.84,.90)+.14*spec;
                }
                else if (tile == 4)
                {
                    half d = length(local);
                    half3 field = tex2Dgrad(_MainTex,s.uv + half2(-local.y,local.x)*.005*sin(1.7*_Time.y),dx,dy).rgb;
                    col = lerp(dye,field,.37)*half3(1.34,1.02,.76)
                        + half3(.54,.24,.002)*saturate(1-d*1.38) + edge*.19;
                }
                else if (tile == 6) col = dye*1.81;
                else if (tile == 7 || tile == 9)
                {
                    col = dye * (half3(.59,.53,.52) + .57*warm + half3(.13,.18,.22)*cold) + .14*edge;
                }
                else if (tile == 8) col = dye * .66;
                else if (tile == 10)
                {
                    half fleck = smoothstep(.21,.72,dye.r);
                    half3 pearly = lerp(half3(.11,.03,.19),half3(.004,.27,.31),saturate(n.x*.63+.42));
                    col = dye*(.63+.85*warm)+pearly*(.53*rim+.05*edgeLine) + spec*.21 + edge*.43;
                    col += half3(1,.43,.08)*fleck*max(0,.7+_Energy);
                    col *= 1+min(_Energy,0)*.49;
                }
                else if (tile == 11)
                {
                    col = dye*(.87+warm*.53)+.39*spec+.19*edge;
                }
                else if (tile == 12)
                {
                    half halo = smoothstep(.56,.94,dye.r);
                    col = dye*(1+.17*n.x+.22*warm) + half3(.10,.71,.59)*.13*rim;
                    col += halo * half3(.74,.29,.042)*(.88+.12*sin(_Time.y*3));
                }
                else if (tile == 14) col = dye;
                else if (tile == 15)
                {
                    col = dye*half3(1.78,1.18,.42) + half3(.86,.30,.07)*rim;
                    col += half3(1,.61,.17) * max(0,_Energy) * (.71+.12*sin(_Time.y*12));
                }
                if (tile == 0 || tile == 2 || tile == 7 || tile == 10) col *= max(.24,s.contact);
                if (_MoltDissolve > 0)
                {
                    half d = frac(sin(dot(floor(uv*83),float2(11.37,43.9)))*1701.39);
                    half burn = .65*frac(uv.y)+.28*d+.07*dye.g-_MoltDissolve;
                    clip(burn);
                    col += half3(2,.6,.06)*(1-smoothstep(.0,.075,burn));
                }
                return half4(col,1);
            }
            ENDCG
        }
    }
}
