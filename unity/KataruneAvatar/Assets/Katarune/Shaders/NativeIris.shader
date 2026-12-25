Shader "miHoYo/Avatar/Character_Eye_Uber"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Iris", 2D) = "black" {}
        [NoScaleOffset] _ParallaxLayer1Tex ("Pattern", 2D) = "black" {}
        [NoScaleOffset] _ParallaxLayer2Tex ("Reflection", 2D) = "black" {}
        [NoScaleOffset] _ParallaxLayer3Tex ("Pupil", 2D) = "black" {}
        [NoScaleOffset] _EyeMaskWithMatcap ("Eye reflection mask", 2D) = "black" {}
        [NoScaleOffset] _BaseMatcapPackedTex ("Lens normal and reflection", 2D) = "black" {}
        _BaseMatcapIntensity ("Base lens strength", Float) = 0
        _BaseMatcapTint ("Base lens tint", Vector) = (1,1,1,1)
        _ParallaxLayer1UseRamp ("Pattern ramp", Float) = 1
        _ParallaxLayer2UseRamp ("Reflection ramp", Float) = 1
        _ParallaxLayer2 ("Reflection enabled", Float) = 1
        _ParallaxLayer3 ("Pupil enabled", Float) = 1
        [NoScaleOffset] _PackedHighlightRampTex ("Catchlight gradient", 2D) = "black" {}
        [NoScaleOffset] _PackedParallaxLayerRampTex ("Layer gradients", 2D) = "black" {}
        [NoScaleOffset] _SDFGradientMap ("Catchlight SDF", 2D) = "black" {}
        _CullMode ("Cull", Float) = 2
        _BaseColor ("Iris color", Color) = (1,1,1,1)
        _ParallaxLayer1Intensity ("Intensity 1", Float) = 1
        _ParallaxLayer1ParallaxScale ("Offset 1", Float) = 0.04
        _ParallaxLayer1Tint ("Tint 1", Vector) = (1,1,1,1)
        _ParallaxLayer1RampParams ("Gradient axis 1", Vector) = (0,-1,0,0)
        _ParallaxLayer2Intensity ("Intensity 2", Float) = 1
        _ParallaxLayer2ParallaxScale ("Offset 2", Float) = 0.04
        _ParallaxLayer2Tint ("Tint 2", Vector) = (1,1,1,1)
        _ParallaxLayer2RampParams ("Gradient axis 2", Vector) = (0,1,0,0)
        _ParallaxLayer3Intensity ("Intensity 3", Float) = 1
        _ParallaxLayer3ParallaxScale ("Offset 3", Float) = 0.04
        _ParallaxLayer3Tint ("Tint 3", Vector) = (1,1,1,1)
        _EyeMatcapTint ("Reflection tint", Vector) = (1,1,1,1)
        _EyeMatcapIntensity ("Reflection strength", Float) = 0.31
        _EyeMatcapInvertUV ("Reflection flip", Vector) = (1,0,0,0)
        _HighlightIntensity ("Catchlight strength", Float) = 2
        _HighlightColor ("Catchlight tint", Color) = (1,1,1,1)
        _SDFCenterValue ("SDF center", Float) = 0.5
        _EyeDiscCenter ("Lens center", Vector) = (.5,.5,0,0)
        _HighlightRampWidth ("Catchlight falloff", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull [_CullMode]
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex IrisVertex
            #pragma fragment IrisFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_ParallaxLayer1Tex); SAMPLER(sampler_ParallaxLayer1Tex);
            TEXTURE2D(_ParallaxLayer2Tex); SAMPLER(sampler_ParallaxLayer2Tex);
            TEXTURE2D(_ParallaxLayer3Tex); SAMPLER(sampler_ParallaxLayer3Tex);
            TEXTURE2D(_EyeMaskWithMatcap); SAMPLER(sampler_EyeMaskWithMatcap);
            TEXTURE2D(_BaseMatcapPackedTex); SAMPLER(sampler_BaseMatcapPackedTex);
            TEXTURE2D(_PackedHighlightRampTex); SAMPLER(sampler_PackedHighlightRampTex);
            TEXTURE2D(_PackedParallaxLayerRampTex); SAMPLER(sampler_PackedParallaxLayerRampTex);
            TEXTURE2D(_SDFGradientMap); SAMPLER(sampler_SDFGradientMap);

            float _KataruneStudyHDR;
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _BaseMatcapTint;
                float _ParallaxLayer1UseRamp, _ParallaxLayer2UseRamp, _ParallaxLayer2, _ParallaxLayer3;
                float _BaseMatcapIntensity;
                float4 _ParallaxLayer1Tint;
                float4 _ParallaxLayer1RampParams;
                float4 _ParallaxLayer2Tint;
                float4 _ParallaxLayer2RampParams;
                float4 _ParallaxLayer3Tint;
                float4 _EyeMatcapTint;
                float4 _EyeMatcapInvertUV;
                float4 _HighlightColor;
                float4 _EyeDiscCenter;
                float _CullMode, _ParallaxLayer1Intensity, _ParallaxLayer1ParallaxScale, _ParallaxLayer2Intensity;
                float _ParallaxLayer2ParallaxScale, _ParallaxLayer3Intensity, _ParallaxLayer3ParallaxScale, _EyeMatcapIntensity;
                float _HighlightIntensity, _SDFCenterValue, _HighlightRampWidth;
            CBUFFER_END

            struct Iris
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 tilt : TEXCOORD1;
            };

            Iris IrisVertex(float3 positionOS : POSITION, float3 normalOS : NORMAL, float2 uv : TEXCOORD0)
            {
                Iris o;
                o.positionCS = TransformObjectToHClip(positionOS);
                o.uv = uv;
                o.tilt = TransformWorldToViewNormal(TransformObjectToWorldNormal(normalOS)).xy;
                return o;
            }

            float3 Pattern(float4 layer, float3 tint, float3 under, float2 uv, float2 axis, float row, float useRamp)
            {
                if (useRamp < 0.5) return lerp(under, layer.rgb * tint, layer.a);
                float t = saturate(dot(uv - _EyeDiscCenter.xy, axis) + 0.5);
                float3 grad = SAMPLE_TEXTURE2D_LOD(_PackedParallaxLayerRampTex,
                    sampler_PackedParallaxLayerRampTex, float2(t, row), 0).rgb;
                float3 dark = 2 * grad * layer.rgb;
                float3 light = 1 - (1 - layer.rgb) * 2 * (1 - grad);
                return lerp(under, lerp(dark, light, step(0.5, grad)) * tint, layer.a);
            }

            float4 IrisFragment(Iris i) : SV_Target
            {
                float2 uv = i.uv;
                float3 iris = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb * _BaseColor.rgb;
                float4 pattern = SAMPLE_TEXTURE2D(_ParallaxLayer1Tex, sampler_ParallaxLayer1Tex,
                    saturate(uv + i.tilt * _ParallaxLayer1ParallaxScale));
                float4 reflection = SAMPLE_TEXTURE2D(_ParallaxLayer2Tex, sampler_ParallaxLayer2Tex,
                    saturate(uv + i.tilt * _ParallaxLayer2ParallaxScale));
                float4 pupil = SAMPLE_TEXTURE2D(_ParallaxLayer3Tex, sampler_ParallaxLayer3Tex,
                    saturate(uv + i.tilt * _ParallaxLayer3ParallaxScale));
                iris = Pattern(pattern, _ParallaxLayer1Intensity * _ParallaxLayer1Tint.rgb, iris,
                    uv, _ParallaxLayer1RampParams.xy, 0.875, _ParallaxLayer1UseRamp);
                reflection.a = saturate(reflection.a * _ParallaxLayer2Intensity) * _ParallaxLayer2;
                iris = Pattern(reflection, _ParallaxLayer2Intensity * _ParallaxLayer2Tint.rgb, iris,
                    uv, _ParallaxLayer2RampParams.xy, 0.625, _ParallaxLayer2UseRamp);
                iris = lerp(iris, pupil.rgb * _ParallaxLayer3Tint.rgb * _ParallaxLayer3Intensity, pupil.a * _ParallaxLayer3);

                // Project a shallow lens in iris UV space. The mesh itself is nearly planar.
                float2 lens = saturate(uv + 0.4 * i.tilt);
                lens = lerp(lens, 1 - lens, _EyeMatcapInvertUV.xy);
                float4 mask = SAMPLE_TEXTURE2D(_EyeMaskWithMatcap, sampler_EyeMaskWithMatcap, lens);
                float disc = SAMPLE_TEXTURE2D(_EyeMaskWithMatcap, sampler_EyeMaskWithMatcap, uv).a;
                if (_BaseMatcapIntensity > 0)
                {
                    float3 packed = SAMPLE_TEXTURE2D(_BaseMatcapPackedTex, sampler_BaseMatcapPackedTex, uv).rgb;
                    float2 normal = packed.rg * 2 - 1;
                    float light = saturate(1 - dot(normal, normal));
                    float strength = disc * light * packed.b * _BaseMatcapIntensity;
                    iris += iris * _BaseMatcapTint.rgb * strength;
                }
                iris += mask.rgb * disc * _EyeMatcapTint.rgb * _EyeMatcapIntensity;
                float sdf = SAMPLE_TEXTURE2D(_SDFGradientMap, sampler_SDFGradientMap, uv).r;
                float edge = max(0.002, fwidth(sdf) * 0.5);
                float d = sdf - _SDFCenterValue;
                float glow = smoothstep(-edge, edge, d) * disc;
                float3 ramp = SAMPLE_TEXTURE2D_LOD(_PackedHighlightRampTex, sampler_PackedHighlightRampTex,
                    float2(saturate(d / max(0.01, _HighlightRampWidth)), 0.875), 0).rgb;
                iris += glow * ramp * _HighlightColor.rgb * _HighlightIntensity;
                if (_KataruneStudyHDR > 0.5) return float4(iris, 1);
                float3 excess = max(0, iris - 0.7);
                return float4(min(iris, 0.7) + excess / (1 + excess / 0.3), 1);
            }
            ENDHLSL
        }
    }
}
