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
            half4 frag(V i):SV_Target
            {
                if (_Tint.a < .1)
                {
                    float elevation = normalize(i.world - _WorldSpaceCameraPos).y;
                    return half4(lerp(float3(.88,.92,.96), float3(.44,.64,.82),
                                      smoothstep(0,.65,elevation)), 1);
                }

                float3 n = normalize(i.normal);
                float3 color = _Tint.rgb * (.74 + .26 * dot(n, normalize(float3(-.4,1,.32))));
                if (_Tint.a < .9 && n.y > .9)
                {
                    float2 p = abs(i.world.xz);
                    float2 aa = max(fwidth(p), .001);
                    // One short transverse tick every five metres along the centre line.
                    float tick = abs(p.y - 5 * round(p.y / 5));
                    float centerLine = 1 - smoothstep(.018, .018 + aa.x, p.x);
                    float mark = (1 - smoothstep(.42, .42 + aa.x, p.x))
                               * (1 - smoothstep(.045, .045 + aa.y, tick));
                    float fade = 1 - smoothstep(18, 42, distance(i.world, _WorldSpaceCameraPos));
                    color = lerp(color, float3(.12,.31,.39), fade * max(.55 * centerLine, mark));
                }
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
