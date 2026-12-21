Shader "Katarune/Lakeside/Lake"
{
    Properties
    {
        _Panorama ("Shore", 2D) = "white" {}
        [Toggle] _Water ("Lake surface", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+20" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Panorama);
            SAMPLER(sampler_Panorama);
            CBUFFER_START(UnityPerMaterial)
                float _Water;
            CBUFFER_END
            struct Varyings { float4 pos : SV_POSITION; float3 world : TEXCOORD0; };

            Varyings vert(float3 p : POSITION)
            {
                Varyings o;
                o.world = TransformObjectToWorld(p);
                o.pos = TransformWorldToHClip(o.world);
                if (_Water < .5) o.pos.z = lerp(UNITY_RAW_FAR_CLIP_VALUE, .5, .000002) * o.pos.w;
                return o;
            }

            half3 Shore(float3 ray, float mip)
            {
                // A distant horizon, independent of the position of the observer.
                float2 uv = float2(.813 + atan2(ray.x, -ray.z) / TWO_PI,
                                   .501 + asin(clamp(ray.y, -.9999, .9999)) / PI);
                return SAMPLE_TEXTURE2D_LOD(_Panorama, sampler_Panorama, uv, mip).rgb;
            }

            float2 Waves(float2 p)
            {
                // Superpose waves with different directions and phase speeds.
                float2 slope = 0;
                float2 dir = float2(.53, .848);
                float freq = 2.7;
                [unroll] for (int k = 0; k < 7; ++k)
                {
                    float phase = dot(dir, p) * freq + _Time.y * sqrt(2.4 * freq);
                    slope += dir * sin(phase + .4 * slope.y) / (1 + .26 * k);
                    dir = mul(float2x2(.39, -.921, .921, .39), dir);
                    freq *= 1.69;
                }
                return slope;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 ray = normalize(i.world - _WorldSpaceCameraPos);
                float2 p = i.world.xz;
                // Intersect the same plane for the far water beyond the edge of the mesh.
                if (_Water < .5 && ray.y < -.001)
                    p = _WorldSpaceCameraPos.xz + ray.xz * ((-2.12 - _WorldSpaceCameraPos.y) / ray.y);
                float3 colour = Shore(ray, .25) * 1.38;
                if (ray.y < -.001)
                {
                    float2 ripple = Waves(p);
                    float3 n = normalize(float3(ripple.x * .026, 1, ripple.y * .024));
                    float3 r = reflect(ray, n);
                    float3 reflection = Shore(r, 2.5);
                    float fresnel = .09 + .91 * pow(1 - saturate(-dot(ray, n)), 4);
                    float3 water = lerp(float3(.015,.149,.164), reflection, fresnel);
                    water += pow(saturate(dot(r, normalize(float3(.36,.352,-.862)))), 680) * 1.3;
                    colour = lerp(colour, water, smoothstep(.001, .055, -ray.y));
                }
                return half4(colour, 1);
            }
            ENDHLSL
        }
    }
}
