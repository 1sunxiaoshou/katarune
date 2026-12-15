Shader "Katarune/MovementRange"
{
    Properties { _Tint("Tint", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct V { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; };
            float4 _Tint;
            V vert(float3 pos:POSITION, float3 normal:NORMAL)
            {
                V o;
                o.world = TransformObjectToWorld(pos);
                o.pos = TransformWorldToHClip(o.world);
                // Keep the sky at far depth, even from the opposite corner of the track.
                if (_Tint.a < .1) o.pos.z = lerp(UNITY_RAW_FAR_CLIP_VALUE, .5, .000002) * o.pos.w;
                o.normal = TransformObjectToWorldNormal(normal);
                return o;
            }
            float gridLine(float p, float w)
            {
                float d = abs(frac(p + .5) - .5);
                return 1 - smoothstep(w, w + max(.001, fwidth(p)), d);
            }
            float hash(float2 p)
            {
                float3 p3 = frac(p.xyx * .1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }
            float noise(float2 p)
            {
                float2 k = floor(p), t = smoothstep(0, 1, frac(p));
                return lerp(lerp(hash(k), hash(k+float2(1,0)), t.x),
                            lerp(hash(k+float2(0,1)), hash(k+1), t.x), t.y);
            }
            float3 horizon(float3 d)
            {
                float3 sky = lerp(float3(.96,.86,.68), float3(.24,.68,.94), smoothstep(-.06,.24,d.y));
                sky = lerp(sky,float3(.036,.25,.64),smoothstep(.14,.85,d.y));
                float sun = saturate(dot(d,normalize(float3(-.48,.45,1))));
                sky += float3(1,.75,.45) * (.52*pow(sun,16) + pow(sun,360) + 3*smoothstep(.999,.9993,sun));
                float2 uv = d.xz / max(.09,d.y+.09);
                float cloud = noise(uv*1.7) + .38*noise(uv*5) + .13*noise(uv*14);
                sky = lerp(sky, float3(1,.98,.93), smoothstep(.76,1.03,cloud) * smoothstep(.01,.22,d.y) * .9);
                float2 a = normalize(d.xz+1e-6);
                float ridge = .03 + .22*noise(a*6)+.05*noise(a*21)+.018*noise(a*65);
                sky = lerp(sky,float3(.45,.68,.79)+.12*noise(a*26+d.y*3),smoothstep(0,.006,ridge-d.y));
                float nearRidge = .12*noise(a*9+13)+.03*noise(a*32);
                return lerp(sky,float3(.19,.48,.6)+.1*noise(a*38),smoothstep(0,.004,nearRidge-d.y));
            }
            half4 frag(V i):SV_Target
            {
                float3 p = i.world;
                float3 ray = normalize(p - _WorldSpaceCameraPos);
                if (_Tint.a < .1) return half4(horizon(ray),1);
                float dist = distance(p,_WorldSpaceCameraPos);
                float lit = saturate(dot(normalize(i.normal),normalize(float3(-.55,1,-.4))));
                float3 c = _Tint.rgb * lerp(float3(.44,.54,.69),float3(1.14,1.07,.97),lit);
                if (_Tint.a > .9 && i.normal.y > .5 && i.normal.z < -.15 && p.x < -6 && p.z>1)
                {
                    float x = p.x + clamp(round((-p.x-9)/7),0,2)*7 + 9;
                    if (abs(abs(x)-2.26)<.043 || abs(abs(x)-2.14)<.015) c = float3(1,.76,.37);
                    if (abs(x)<.72 && frac((p.z+p.y+abs(x)*.55)*.4)<.072) c=float3(.64,.9,.76);
                }
                if (_Tint.a < .8 && i.normal.y > .7)
                {
                    float x = abs(p.x), z = abs(p.z);
                    float2 tile = p.xz / float2(2,1);
                    tile.x += .5*frac(floor(tile.y)*.5);
                    float surface = hash(floor(tile));
                    float seam = max(gridLine(tile.x,.003), gridLine(tile.y,.006));
                    c *= 1 + .08*(surface-.5) - .19*seam*saturate(1-dist/38);
                    float3 brass = float3(.93,.56,.18);
                    float3 ink = float3(.033,.17,.22);
                    float3 ivory = float3(1,.91,.68);
                    if (x < 2.68)
                    {
                        c = lerp(ink, c, .045 + .018*surface);
                        if (abs(x-2.54)<.055 || abs(x-2.37)<.014) c = brass;
                        if (x<.025 && frac(z*.5)<.55) c = ivory;
                        if (x>2.02 && x<2.32 && gridLine(z,.018)>.5) c = ivory;
                        if (x>1.46 && x<2.35 && gridLine(z*.2,.009)>.5) c = brass;
                        if (abs(z-35)<.18 && x<2.36 && frac(floor(p.x*4)*.5+step(35,z)*.5)<.25) c = ivory;
                    }
                    float r = length(p.xz);
                    if (r<2.24)
                    {
                        c = ink;
                        float2 q = abs(p.xz);
                        float2 k = abs(float2(p.x+p.z,p.x-p.z))*.7071;
                        float star = min(max(q.x,q.y)*.31+min(q.x,q.y), max(k.x,k.y)*.38+min(k.x,k.y));
                        if(abs(r-2.12)<.038 || abs(r-1.92)<.012 || abs(star-.51)<.022 || r<.15) c = brass;
                    }
                    // Soft contact at the base of the parapet and course structures.
                    float edge = min(32-x,40-z);
                    float2 stair = float2(abs(x-clamp(round((x-9)/6),0,2)*6-9)-2,abs(p.z-10.4)-7.8);
                    if (p.x>0) edge = min(edge,length(max(stair,0)));
                    c *= lerp(.64,1,smoothstep(0,1.2,edge));
                    float2 post = float2(x-3, p.z-round(p.z/5)*5);
                    float shade=0;
                    if(z>2.5 && z<37.5)
                    {
                        float t = clamp(dot(post,float2(.56,.42))/.49,0,1);
                        shade = 1-smoothstep(.085,.145,length(post-t*float2(.56,.42)));
                    }
                    float2 wall = p.xz-float2(0,.6);
                    float index=clamp(round((-wall.y-5)/5),0,5);
                    float2 bar = wall-float2(-9-4*fmod(index,2),-5-5*index);
                    if(abs(bar.y)<.92 && abs(bar.x-1.33*bar.y-.8)<2.65) shade=1;
                    float2 gate=float2(x-3.35,p.z-round(p.z/35)*35);
                    if(z>28 && gate.y>0 && gate.y<2.55 && abs(gate.x-sign(p.x)*gate.y*1.33)<.57) shade=1;
                    if (p.x>0 && p.z>2.6 && p.z<19.2)
                    {
                        float lane=clamp(round((p.x-9)/6),0,2);
                        float h=min((p.z-2.6)/.8,12)*(.08+.11*lane);
                        if (p.x-9-6*lane<2+h*.8 && p.x-9-6*lane>2 && p.z<18.2+h*.6) shade=1;
                    }
                    c *= lerp(float3(1,1,1),float3(.56,.65,.81),shade);
                }
                return half4(lerp(c,float3(.66,.81,.91),.43*smoothstep(24,92,dist)),1);
            }
            ENDHLSL
        }
    }
}
