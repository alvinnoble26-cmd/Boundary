Shader "Hidden/Boundary/VictoryStage"
{
    Properties
    {
        _Mode ("Mode", Float) = 0
        _WriteDepth ("Write depth", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Cull Off
            ZWrite [_WriteDepth]
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Vertex { float4 position : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct Pixel { float4 position : SV_POSITION; float3 sphere : TEXCOORD0; float2 uv : TEXCOORD1; };

            float _Mode, _Seconds, _Aspect, _Void, _Open, _Blast, _Radius, _GlintPower;
            float2 _Hole, _Glint;
            float3 _Tint;
            float _ViewYaw;

            Pixel Vert(Vertex input)
            {
                Pixel result;
                result.position = TransformObjectToHClip(input.position.xyz);
                result.sphere = input.normal;
                result.uv = input.uv;
                return result;
            }

            float Hash(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * .1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(Hash(i),Hash(i+float2(1,0)),f.x),
                            lerp(Hash(i+float2(0,1)),Hash(i+1),f.x),f.y);
            }

            float Turbulence(float2 p)
            {
                return .55*Noise(p) + .27*Noise(p*2.06+17) + .13*Noise(p*4.16-24)
                    + .05*Noise(p*8.21+13);
            }

            float3 Stars(float2 p, float density, float seed)
            {
                float2 cell = floor(p*density);
                float id = Hash(cell+seed);
                float2 center = .19 + .62*float2(Hash(cell+3.23+seed),Hash(cell+18.7-seed));
                float r = length(frac(p*density)-center);
                float core = exp(-r*r*420) + exp(-r*r*38)*.09;
                float3 color = lerp(float3(.31,.48,.94), float3(1,.72,.45), Hash(cell+20.1));
                return color * core * step(.91,id) * (.25+.75*pow(id,10));
            }

            float3 Starfield(float2 p)
            {
                float2 drift = p + float2(_ViewYaw*.0022, 0);
                float cloud = Turbulence(drift*3 + 4);
                float mist = pow(cloud,4)*exp(-abs(p.y+.08+p.x*.29)*4);
                return float3(.002,.004,.011) + float3(.045,.016,.085)*mist
                    + Stars(drift,68,10)*.52 + Stars(drift,44,31)*.86 + Stars(drift,115,4)*.23;
            }

            float4 Frag(Pixel input) : SV_Target
            {
                if (_Mode == 1)
                {
                    float3 n = normalize(input.sphere);
                    float facing = saturate(dot(TransformObjectToWorldNormal(n),
                        normalize(_WorldSpaceCameraPos - TransformObjectToWorld(float3(0,0,0)))));
                    float2 s = float2(atan2(n.z,n.x)*.15915494, asin(n.y)*.31830989);
                    float warp = Turbulence(s*19 + _Seconds*.14);
                    float granule = Turbulence(s*113+warp*8+float2(_Seconds*.9,-_Seconds*.23));
                    float cells = Turbulence(s*34+float2(warp*3,_Seconds*.18));
                    float convection = smoothstep(.26,.66,cells*.65+granule*.35);
                    float channels = smoothstep(.38,.49,granule);
                    float heat = saturate(convection*.72 + channels*.25 + pow(facing,2)*.13);
                    float3 plasma = lerp(float3(.28,.014,.001), float3(1.65,.37,.016), heat);
                    plasma += float3(1.1,.65,.12)*pow(heat,7);
                    plasma *= .59+.41*pow(facing,.32);
                    return float4(plasma,1);
                }

                float2 screen = (input.uv-.5)*float2(_Aspect,1);
                if (_Mode >= 2)
                {
                    float2 p = (input.uv-.5)*2;
                    float r = length(p);
                    if (_Mode == 4)
                    {
                        float lobe = exp(-pow((p.x+p.y*.37)*4.6,2) - p.y*p.y*5.7);
                        return float4(float3(.42,.61,.81), lobe*_GlintPower*.65);
                    }
                    if (_Mode == 5)
                    {
                        float density = Turbulence(p*6 + _Seconds*.33);
                        return float4(float3(.29,.26,.23),
                            smoothstep(.98,.18,r)*density*_GlintPower);
                    }
                    if (_Mode == 2)
                    {
                        float ray = exp(-abs(p.x)*90)*exp(-abs(p.y)*5)
                            + exp(-abs(p.y)*130)*exp(-abs(p.x)*3);
                        float fine = exp(-abs(p.x+p.y)*65-abs(p.x-p.y)*9)*.23;
                        float spec = exp(-dot(p,p)*430)*.8 + ray*.5 + fine;
                        return float4(float3(.82,.94,1), saturate((spec+exp(-r*r*32)*.12)*_GlintPower));
                    }
                    float angle = atan2(p.y,p.x);
                    float turbulence = Turbulence(p*12 + _Seconds*.29);
                    float corona = exp(-max(0,r-.40)*(7+6*turbulence))*.31;
                    corona += exp(-abs(r-.37)*42)*.52;
                    float bend = angle + .22*(r-.38) + .12*turbulence;
                    float jets = pow(saturate(.44+.35*sin(bend*11+_Seconds*.8)+.21*sin(bend*23)),5);
                    corona += jets*exp(-max(0,r-.38)*5)*.55;
                    float loopHeight = .11*(.68+.32*sin(angle*13+_Seconds*1.25));
                    float loop = exp(-abs(r-.40-loopHeight*max(0,sin(angle*8+_Seconds*.31)))*82);
                    corona += loop*smoothstep(.22,.72,jets)*.73;
                    corona *= smoothstep(.98,.67,r)*smoothstep(.31,.39,r);
                    return float4(lerp(float3(1,.14,.01),float3(1,.66,.18),saturate(corona*1.5)), saturate(corona));
                }

                float horizon = exp(-abs(screen.y+.13)*6);
                float shaft = exp(-abs(screen.x+.17+screen.y*.27)*3.7);
                float flecks = Stars(screen+float2(0,_Seconds*.017),75,4).r*.11;
                float3 arena = float3(.004,.006,.010) + _Tint*(.32*horizon + .23*shaft + flecks);
                float2 pHole = (input.uv-_Hole)*float2(_Aspect,1);
                float rHole = length(pHole);
                float lens = _Radius*_Radius*.76 / max(dot(pHole,pHole),.0001);
                float3 space = Starfield(screen + pHole*lens*_Open*saturate(1-_Blast*5));
                float churning = Turbulence(pHole*34 + _Seconds*.12);
                float2 disk = float2(pHole.x*.969+pHole.y*.247,pHole.y*.969-pHole.x*.247);
                float angleDisk = atan2(disk.y*4.7,disk.x);
                float diskR = length(disk*float2(1,4.7)) / max(_Radius,.001);
                float material = .64+.36*sin(angleDisk*12+diskR*13-_Seconds*4+churning*7);
                float span = smoothstep(1,1.5,diskR)*exp(-max(0,diskR-1.54)*1.17);
                float banding = .73 + .27*sin(diskR*20+angleDisk*1.5);
                float arc = exp(-abs(rHole/max(_Radius,.001)-1.13)*17)*
                    (.43+.57*pow(saturate(-pHole.y/max(_Radius,.001)+.28),2));
                float hole = smoothstep(.94,1.0,rHole/max(_Radius,.001));
                float screenDisk = (span * material * banding * (.7+.3*cos(angleDisk-.9)) *
                    max(hole,smoothstep(.04,-.09,disk.y/max(_Radius,.001))) + arc*.69);
                float3 accretion = float3(1.5,.61,.17)*screenDisk + float3(.38,.20,.75)*arc*.39;
                space = lerp(space,space*hole+accretion, _Open*(1-saturate(_Blast*6)));
                if (_Blast > 0)
                {
                    float front = _Radius + _Blast*.68;
                    float radial = rHole-front;
                    float shell = exp(-abs(radial)*71) *
                        (.55 + .45*sin(churning*12+atan2(pHole.y,pHole.x)*15));
                    float swept = exp(-abs(radial+.045)*20)*churning;
                    float torn = Turbulence(pHole*23/max(.2,1+_Blast*2)+
                        atan2(pHole.y,pHole.x)*.15);
                    float rays = pow(saturate(.52+.31*sin(atan2(pHole.y,pHole.x)*27+torn*6)
                        +.17*sin(atan2(pHole.y,pHole.x)*53)),3);
                    float afterglow = exp(-rHole/(.10+_Blast*.25)) * exp(-_Blast*3.7);
                    float dry = (1-smoothstep(.68,1,_Blast));
                    space += float3(.94,.19,.064)*(shell*.5+swept*.49+rays*afterglow*1.7)*dry;
                    space += float3(.54,.67,1)*(shell*.58+swept*.16)*dry;
                    space += float3(2.3,.93,.24)*afterglow*(1+exp(-_Blast*38)*6);
                }
                return float4(lerp(arena,space,_Void),1);
            }
            ENDHLSL
        }
    }
}
