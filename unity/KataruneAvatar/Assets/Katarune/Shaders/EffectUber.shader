Shader "miHoYo/Effects/Effect_Uber"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1, 1, 1, 1)
        _Alpha ("Alpha", Float) = 1
        _VertexColorRGBToggle ("VertexColorRGBToggle", Float) = 1
        _AutoExposureToggle ("AutoExposureToggle", Float) = 0
        _VertexColorAToggle ("VertexColorAToggle", Float) = 1
        _EnableAlphaCameraFade ("EnableAlphaCameraFade", Float) = 0
        _EnableAlphaOptimize ("EnableAlphaOptimize", Float) = 0
        _LocalZeroPos ("LocalZeroPos", Vector) = (0, 0, 0, 1)
        _CutOff ("CutOff", Float) = 0
        _DayColor ("DayColor", 2D) = "white" {}
        _ApplyLight ("ApplyLight", Float) = 1
        _ApplyAlphaCurve ("ApplyAlphaCurve", Float) = 1
        _AlphaCurve ("AlphaCurve", 2D) = "white" {}
        _BaseTex ("BaseTex", 2D) = "white" {}
        _BaseTexST ("BaseTexST", Vector) = (1, 1, 0, 0)
        _BaseTexColorChannelSwitch ("BaseTexColorChannelSwitch", Float) = 0
        _BaseTexAlphaChannelSwitch ("BaseTexAlphaChannelSwitch", Float) = 0
        _BaseTexAlphaBrightness ("BaseTexAlphaBrightness", Float) = 1
        _BaseTexURandomToggle ("BaseTexURandomToggle", Float) = 0
        _BaseTexVRandomToggle ("BaseTexVRandomToggle", Float) = 0
        _BaseTexRandomST ("BaseTexRandomST", Vector) = (1, 1, 0, 0)
        _BaseTex_Uspeed ("BaseTex_Uspeed", Float) = 1
        _BaseTex_Vspeed ("BaseTex_Vspeed", Float) = 1
        _BaseTex_Uoffset ("BaseTex_Uoffset", Float) = 0
        _BaseTex_Voffset ("BaseTex_Voffset", Float) = 0
        [HDR] _BaseColor ("BaseColor", Color) = (1, 1, 1, 1)
        [HDR] _BaseTexTintColor1 ("BaseTexTintColor1", Color) = (1, 1, 1, 1)
        [HDR] _BaseTexTintColor2 ("BaseTexTintColor2", Color) = (0, 0, 0, 0)
        _BaseTexTintScaler ("BaseTexTintScaler", Float) = 1
        _BaseTexUVSwitch ("BaseTexUVSwitch", Float) = 0
        _DepthThresh ("DepthThresh", Float) = 1
        _DepthFade ("DepthFade", Float) = 1
        _DepthColorToggle ("DepthColorToggle", Float) = 0
        _DepthColorScale ("DepthColorScale", Float) = 1
        _DepthColorOffset ("DepthColorOffset", Float) = 0
        _DepthColorSwitch ("DepthColorSwitch", Float) = 0
        [HDR] _DepthColor ("DepthColor", Color) = (1, 1, 1, 1)
        _UnderWaterDistanceDense ("UnderWaterDistanceDense", Float) = 0.079999998
        _UseEffectPool ("UseEffectPool", Float) = 1
        _UnderWaterDepthFadeToggle ("UnderWaterDepthFadeToggle", Float) = 0
        _Cull ("Cull", Float) = 2
        _MHYZBias ("MHYZBias", Float) = 0
        _PolygonOffsetFactor ("PolygonOffsetFactor", Float) = 0
        _PolygonOffsetUnit ("PolygonOffsetUnit", Float) = 0
        _Zwrite ("Zwrite", Float) = 0
        _Ztest ("Ztest", Float) = 4
        _ColorMask ("ColorMask", Float) = 15
        _StencilID ("StencilID", Float) = 0
        _StencilComp ("StencilComp", Float) = 0
        _StencilOp ("StencilOp", Float) = 0
        _StencilWriteMask ("StencilWriteMask", Float) = 255
        _StencilReadMask ("StencilReadMask", Float) = 255
        _SrcBlendMode ("SrcBlendMode", Float) = 1
        _DstBlendMode ("DstBlendMode", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "AllowDistortionVectors"="False" }
        Cull [_Cull]
        Offset [_PolygonOffsetFactor], [_PolygonOffsetUnit]
        Stencil { Ref [_StencilID] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] Comp [_StencilComp] Pass [_StencilOp] }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_DayColor); SAMPLER(sampler_DayColor);
        TEXTURE2D(_AlphaCurve); SAMPLER(sampler_AlphaCurve);
        TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
        CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float _Alpha;
            float _VertexColorRGBToggle;
            float _AutoExposureToggle;
            float _VertexColorAToggle;
            float _EnableAlphaCameraFade;
            float _EnableAlphaOptimize;
            float4 _LocalZeroPos;
            float _CutOff;
            float4 _DayColor_ST, _DayColor_TexelSize;
            float _ApplyLight;
            float _ApplyAlphaCurve;
            float4 _AlphaCurve_ST, _AlphaCurve_TexelSize;
            float4 _BaseTex_ST, _BaseTex_TexelSize;
            float4 _BaseTexST;
            float _BaseTexColorChannelSwitch;
            float _BaseTexAlphaChannelSwitch;
            float _BaseTexAlphaBrightness;
            float _BaseTexURandomToggle;
            float _BaseTexVRandomToggle;
            float4 _BaseTexRandomST;
            float _BaseTex_Uspeed;
            float _BaseTex_Vspeed;
            float _BaseTex_Uoffset;
            float _BaseTex_Voffset;
            float4 _BaseColor;
            float4 _BaseTexTintColor1;
            float4 _BaseTexTintColor2;
            float _BaseTexTintScaler;
            float _BaseTexUVSwitch;
            float _DepthThresh;
            float _DepthFade;
            float _DepthColorToggle;
            float _DepthColorScale;
            float _DepthColorOffset;
            float _DepthColorSwitch;
            float4 _DepthColor;
            float _UnderWaterDistanceDense;
            float _UseEffectPool;
            float _UnderWaterDepthFadeToggle;
            float _Cull;
            float _MHYZBias;
            float _PolygonOffsetFactor;
            float _PolygonOffsetUnit;
            float _Zwrite;
            float _Ztest;
            float _ColorMask;
            float _StencilID;
            float _StencilComp;
            float _StencilOp;
            float _StencilWriteMask;
            float _StencilReadMask;
            float _SrcBlendMode;
            float _DstBlendMode;
        CBUFFER_END
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Modules/ParticleView.hlsl"
        #include "Modules/ParticleSampling.hlsl"

        float _CurTimeOfDay24, _WaterPlaneHeight, _UseUnderWaterEffectFade, _IsUnderWaterRenderMode;
        TEXTURE2D(_SSRObjectsDepthRenderTexture); SAMPLER(sampler_SSRObjectsDepthRenderTexture);

        struct EffectInput
        {
            float3 positionOS : POSITION;
            float4 color : COLOR;
            float2 uv : TEXCOORD0;
            float2 random : TEXCOORD1;
        };

        struct EffectData
        {
            float4 positionCS : SV_POSITION;
            float4 color : COLOR;
            float4 uv : TEXCOORD0;
            float4 world : TEXCOORD1;
            float4 screen : TEXCOORD2;
        };

        float3 EffectWorld(EffectInput v)
        {
            float3 pos = _EnableAlphaOptimize == 1 && _Alpha == 0 ? _LocalZeroPos.xyz : v.positionOS;
            return TransformObjectToWorld(pos);
        }

        EffectData EffectVertex(EffectInput v)
        {
            EffectData i;
            float3 world = EffectWorld(v);
            i.positionCS = TransformWorldToHClip(world);
            i.screen = ComputeScreenPos(i.positionCS);
            i.positionCS.z -= _MHYZBias * i.positionCS.w;
            i.world = float4(world, -TransformWorldToView(world).z);
            i.uv = float4(v.uv, v.random);
            i.color = v.color;
            return i;
        }

        float4 EffectBase(EffectData i, float2 screenUV)
        {
            float2 uv = i.uv.xy;
            if (_BaseTexUVSwitch == 1)
            {
                float3 v = SafeNormalize(_WorldSpaceCameraPos - i.world.xyz);
                float x = v.x / max(abs(v.z) + abs(v.x), 1e-6) * 0.25 + 0.25;
                uv = float2(v.z > 0 ? -x : x, v.y * 0.5) + 0.5;
            }
            if (_BaseTexUVSwitch == 2) uv = screenUV;
            if (_BaseTexUVSwitch == 3) uv = 0;
            if (_BaseTexUVSwitch == 5) uv = i.uv.zw;
            uv = uv * _BaseTexST.xy + _BaseTexST.zw;
            uv += frac(LAYER_SCROLL(_BaseTex) + float2(_BaseTex_Uoffset, _BaseTex_Voffset));
            float2 random = i.uv.zw * _BaseTexRandomST.xy + _BaseTexRandomST.zw;
            uv += random * float2(_BaseTexURandomToggle, _BaseTexVRandomToggle);
            float4 texel = SAMPLE_TEXTURE2D(_BaseTex, sampler_BaseTex, uv);
            float3 color = texel.rgb;
            if (_BaseTexColorChannelSwitch)
            {
                float weight = Channel(texel, _BaseTexColorChannelSwitch - 1, 0);
                color = lerp(_BaseTexTintColor2.rgb, _BaseTexTintColor1.rgb, saturate(weight * _BaseTexTintScaler));
            }
            float opacity = _BaseTexAlphaChannelSwitch == 0 ? texel.a :
                _BaseTexAlphaChannelSwitch == 1 ? texel.r : _BaseTexAlphaChannelSwitch == 2 ? texel.g : texel.b;
            return float4(color * _BaseColor.rgb, opacity * (_BaseTexAlphaBrightness * _BaseColor.a));
        }

        float WaterFade(EffectData i, float2 screenUV, float opacity)
        {
            float result = opacity;
            if (_UnderWaterDepthFadeToggle)
            {
                float raw = SAMPLE_TEXTURE2D_LOD(_SSRObjectsDepthRenderTexture, sampler_SSRObjectsDepthRenderTexture, screenUV, 0).r;
                float gap = (1 - raw) * _ProjectionParams.z - i.screen.w;
                result = saturate(opacity) * min(1, exp(gap * _UnderWaterDistanceDense));
            }
            else if ((_UseEffectPool != 0 ? _UseUnderWaterEffectFade == 1 : _IsUnderWaterRenderMode == 0) &&
                     i.world.y <= _WaterPlaneHeight)
            {
                float depth = i.world.w * (_WaterPlaneHeight - i.world.y) / max(_WorldSpaceCameraPos.y - i.world.y, 0.0001);
                result = saturate(opacity) * min(1, exp(-depth * _UnderWaterDistanceDense));
            }
            return result;
        }

        float EffectAlpha(float opacity, float alpha, float distance)
        {
            if (_EnableAlphaCameraFade) opacity *= saturate(distance * 0.3 - 0.7);
            if (_VertexColorAToggle) opacity *= alpha;
            opacity = saturate(opacity * _Alpha);
            if (_EnableAlphaOptimize == 1 && opacity <= _CutOff && opacity < 0.01) discard;
            return opacity;
        }

        // The exported ENABLE_APPLY_ENV_ON variant uses the two time-of-day curves.
        // _ApplyLight is zero on the source material, so the local-light and reflection
        // accumulators contribute nothing to the final color.
        float4 EffectMain(EffectData i) : SV_Target
        {
            float2 screenUV = i.screen.xy / i.screen.w;
            float4 layer = EffectBase(i, screenUV);
            float gap = ParticleDepthGap(i.positionCS, i.screen.w);
            layer.a *= ParticleDepthFade(gap, _DepthFade, _DepthThresh);
            if (_DepthColorToggle)
            {
                float3 color = _DepthColor.rgb;
                if (_DepthColorSwitch == 1) color *= layer.rgb;
                if (_DepthColorSwitch == 2) color += layer.rgb;
                layer.rgb = lerp(color, layer.rgb, saturate(gap * _DepthColorScale + _DepthColorOffset));
            }
            float opacity = WaterFade(i, screenUV, layer.a);
            float3 color = layer.rgb;
            if (_VertexColorRGBToggle) color *= i.color.rgb;
            color *= _Color.rgb;
            if (!_AutoExposureToggle) color *= ParticleExposure();
            opacity = EffectAlpha(opacity, i.color.a, i.world.w);
            float hour = _CurTimeOfDay24 * 0.041666;
            color *= SAMPLE_TEXTURE2D(_DayColor, sampler_DayColor, float2(hour, 0.5)).rgb;
            float curve = SAMPLE_TEXTURE2D(_AlphaCurve, sampler_AlphaCurve, float2(hour, _AlphaCurve_ST.x / 128)).r;
            opacity *= lerp(1, curve * _AlphaCurve_ST.y + _AlphaCurve_ST.z, _ApplyAlphaCurve);
            return float4(color, opacity);
        }
        ENDHLSL

        Pass
        {
            Name "MAIN"
            Tags { "LightMode"="UniversalForward" }
            Blend [_SrcBlendMode] [_DstBlendMode], One OneMinusSrcAlpha
            ColorMask [_ColorMask]
            ZWrite [_Zwrite]
            ZTest [_Ztest]
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex EffectVertex
            #pragma fragment EffectMain
            ENDHLSL
        }
        Pass
        {
            Name "MOTIONVECTORS"
            Tags { "LightMode"="MotionVectors" }
            ColorMask RG
            ZWrite Off
            ZTest [_Ztest]
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex EffectVelocityVertex
            #pragma fragment EffectVelocityFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"
            struct VelocityData
            {
                float4 positionCS : SV_POSITION;
                float4 currentCS : TEXCOORD0;
                float4 previousCS : TEXCOORD1;
                float2 fade : TEXCOORD2;
            };
            VelocityData EffectVelocityVertex(EffectInput v)
            {
                VelocityData i;
                float4 world = float4(EffectWorld(v), 1);
                i.positionCS = TransformWorldToHClip(world.xyz);
                i.positionCS.z -= _MHYZBias * i.positionCS.w;
                i.currentCS = mul(_NonJitteredViewProjMatrix, world);
                i.previousCS = mul(_PrevViewProjMatrix, world);
                i.fade = float2(v.color.a, -TransformWorldToView(world.xyz).z);
                return i;
            }
            float4 EffectVelocityFragment(VelocityData i) : SV_Target
            {
                EffectAlpha(1, i.fade.x, i.fade.y);
                return float4(CalcNdcMotionVectorFromCsPositions(i.currentCS, i.previousCS), 0, 1);
            }
            ENDHLSL
        }
    }
}
