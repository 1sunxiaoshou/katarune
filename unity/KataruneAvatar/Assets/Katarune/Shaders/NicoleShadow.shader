Shader "miHoYo/Effects/Eff_Nicole_Shadow"
{
    Properties
    {
        [HDR] _MainColor ("MainColor", Color) = (1, 1, 1, 1)
        _ColorBrightness ("ColorBrightness", Float) = 1
        _AlphaBrightness ("AlphaBrightness", Float) = 1
        _BaseTex ("BaseTex", 2D) = "white" {}
        _BaseTex_MirrorAdapt ("BaseTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _BaseTex_SwapUV ("BaseTex_SwapUV", Float) = 0
        _BaseTex_FlipU ("BaseTex_FlipU", Float) = 0
        _BaseTex_FlipV ("BaseTex_FlipV", Float) = 0
        _BaseTex_ClampU ("BaseTex_ClampU", Float) = 0
        _BaseTex_ClampV ("BaseTex_ClampV", Float) = 0
        _BaseTexMipBias ("BaseTexMipBias", Float) = 0
        _BaseTexBackFace2UToggle ("BaseTexBackFace2UToggle", Float) = 0
        _BaseTexColorChannelSwitch ("BaseTexColorChannelSwitch", Float) = 4
        _BaseTexColorChannelInvert ("BaseTexColorChannelInvert", Float) = 0
        _BaseTexAlphaChannelSwitch ("BaseTexAlphaChannelSwitch", Float) = 3
        _BaseTexAlphaChannelInvert ("BaseTexAlphaChannelInvert", Float) = 0
        _BaseTexAlphaBrightness ("BaseTexAlphaBrightness", Float) = 1
        _BaseTex_Uspeed ("BaseTex_Uspeed", Float) = 0
        _BaseTex_Vspeed ("BaseTex_Vspeed", Float) = 0
        [HDR] _BaseColor ("BaseColor", Color) = (1, 1, 1, 1)
        [HDR] _BaseTexLerpColorLight ("BaseTexLerpColorLight", Color) = (1, 1, 1, 1)
        [HDR] _BaseTexLerpColorDark ("BaseTexLerpColorDark", Color) = (0, 0, 0, 1)
        _BaseTexGradientOffset ("BaseTexGradientOffset", Float) = 0
        _BaseTexGradientSoftness ("BaseTexGradientSoftness", Float) = 1
        _DetailTexToggle ("DetailTexToggle", Float) = 0
        _DetailTexColorBlendMode ("DetailTexColorBlendMode", Float) = 0
        _DetailTex ("DetailTex", 2D) = "white" {}
        _DetailTexUVSwitch ("DetailTexUVSwitch", Float) = 0
        _DetailTexColorChannelSwitch ("DetailTexColorChannelSwitch", Float) = 0
        _DetailTexAlphaChannelSwitch ("DetailTexAlphaChannelSwitch", Float) = 0
        _DetailTex_Uspeed ("DetailTex_Uspeed", Float) = 0
        _DetailTex_Vspeed ("DetailTex_Vspeed", Float) = 0
        [HDR] _DetailTexLerpColorLight ("DetailTexLerpColorLight", Color) = (1, 1, 1, 1)
        [HDR] _DetailTexLerpColorDark ("DetailTexLerpColorDark", Color) = (0, 0, 0, 1)
        _DetailMask ("DetailMask", 2D) = "white" {}
        _DetailMaskChannelSwitch ("DetailMaskChannelSwitch", Float) = 0
        _DetailMaskAlphaBrightness ("DetailMaskAlphaBrightness", Float) = 1
        _EnableFresnel ("EnableFresnel", Float) = 0
        _FresnelColorRange ("FresnelColorRange", Float) = 0.25
        _FresnelColorEdgeFade ("FresnelColorEdgeFade", Float) = 0.5
        [HDR] _FresnelColor ("FresnelColor", Color) = (1, 1, 1, 1)
        _FresnelColorBlendMode ("FresnelColorBlendMode", Float) = 0
        _FresnelColorInvert ("FresnelColorInvert", Float) = 0
        _DissolveTexToggle ("DissolveTexToggle", Float) = 0
        _DissolveTex ("DissolveTex", 2D) = "white" {}
        _DissolveTex_MirrorAdapt ("DissolveTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _DissolveTex_SwapUV ("DissolveTex_SwapUV", Float) = 0
        _DissolveTex_FlipU ("DissolveTex_FlipU", Float) = 0
        _DissolveTex_FlipV ("DissolveTex_FlipV", Float) = 0
        _DissolveTex_ClampU ("DissolveTex_ClampU", Float) = 0
        _DissolveTex_ClampV ("DissolveTex_ClampV", Float) = 0
        _DissolveTexUVSwitch ("DissolveTexUVSwitch", Float) = 0
        _DissolveTexChannelSwitch ("DissolveTexChannelSwitch", Float) = 0
        _DissolveTexChannelInvert ("DissolveTexChannelInvert", Float) = 0
        _DissolveTex_Uspeed ("DissolveTex_Uspeed", Float) = 0
        _DissolveTex_Vspeed ("DissolveTex_Vspeed", Float) = 0
        _DissolveTexUVRandomToggle ("DissolveTexUVRandomToggle", Float) = 0
        _DissolveVal ("DissolveVal", Float) = 0
        _VertColADissolve ("VertColADissolve", Float) = 0
        _DissolveEdgeFade ("DissolveEdgeFade", Float) = 0.000099999997
        [HDR] _DissolveEdgeColor ("DissolveEdgeColor", Color) = (1, 1, 1, 1)
        _DissolveEdgeColorWidth ("DissolveEdgeColorWidth", Float) = 0
        _DissolveEdgeColorFade ("DissolveEdgeColorFade", Float) = 0.000099999997
        _DirectionDissolveToggle ("DirectionDissolveToggle", Float) = 0
        _DirectionDissolveValue ("DirectionDissolveValue", Float) = 0
        _VertColADirectionDissolve ("VertColADirectionDissolve", Float) = 0
        _DirectionDissolveMode ("DirectionDissolveMode", Float) = 0
        _DirectionDissolveDir ("DirectionDissolveDir", Vector) = (1, 0, 0, 0)
        _DirectionDissolveTexWeight ("DirectionDissolveTexWeight", Float) = 0.25
        [HDR] _OutlineColor ("OutlineColor", Color) = (1, 1, 1, 1)
        _OutlineAlphaBrightness ("OutlineAlphaBrightness", Float) = 1
        _MaxOutlineZOffset ("MaxOutlineZOffset", Float) = 1
        _OutlineWidthAdjustZs ("OutlineWidthAdjustZs", Vector) = (0.0099999998, 2, 6, 0)
        _OutlineWidthAdjustScales ("OutlineWidthAdjustScales", Vector) = (0.105, 0.245, 0.60000002, 0)
        _OutlineWidth ("OutlineWidth", Float) = 0.050000001
        _DayColor ("DayColor", Color) = (1, 1, 1, 1)
        _Alpha ("Alpha", Float) = 1
        _PreDepthCutOff ("PreDepthCutOff", Float) = 0.1
        _MotionVectorsAlphaCutoff ("MotionVectorsAlphaCutoff", Float) = 0.1
        _Cull ("Cull", Float) = 2
        _MHYZBias ("MHYZBias", Float) = 0
        _PolygonOffsetFactor ("PolygonOffsetFactor", Float) = 0
        _PolygonOffsetUnit ("PolygonOffsetUnit", Float) = 0
        _SrcBlendMode ("SrcBlendMode", Float) = 1
        _DstBlendMode ("DstBlendMode", Float) = 0
        _BlendOP ("BlendOP", Float) = 0
        _Zwrite ("Zwrite", Float) = 0
        _Ztest ("Ztest", Float) = 4
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Offset [_PolygonOffsetFactor], [_PolygonOffsetUnit]
        Blend [_SrcBlendMode] [_DstBlendMode], One OneMinusSrcAlpha

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"
        #include "Modules/ToonDissolve.hlsl"
        #include "Modules/ParticleView.hlsl"
        #define NICOLE_SHADOW 1
        #include "Modules/ParticleSampling.hlsl"

        TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
        TEXTURE2D(_DetailTex); SAMPLER(sampler_DetailTex);
        TEXTURE2D(_DetailMask); SAMPLER(sampler_DetailMask);
        TEXTURE2D(_DissolveTex); SAMPLER(sampler_DissolveTex);
        CBUFFER_START(UnityPerMaterial)
            float4 _MainColor;
            float _ColorBrightness;
            float _AlphaBrightness;
            float4 _BaseTex_ST, _BaseTex_TexelSize;
            float4 _BaseTex_MirrorAdapt;
            float _BaseTex_SwapUV;
            float _BaseTex_FlipU;
            float _BaseTex_FlipV;
            float _BaseTex_ClampU;
            float _BaseTex_ClampV;
            float _BaseTexMipBias;
            float _BaseTexBackFace2UToggle;
            float _BaseTexColorChannelSwitch;
            float _BaseTexColorChannelInvert;
            float _BaseTexAlphaChannelSwitch;
            float _BaseTexAlphaChannelInvert;
            float _BaseTexAlphaBrightness;
            float _BaseTex_Uspeed;
            float _BaseTex_Vspeed;
            float4 _BaseColor;
            float4 _BaseTexLerpColorLight;
            float4 _BaseTexLerpColorDark;
            float _BaseTexGradientOffset;
            float _BaseTexGradientSoftness;
            float _DetailTexToggle;
            float _DetailTexColorBlendMode;
            float4 _DetailTex_ST, _DetailTex_TexelSize;
            float _DetailTexUVSwitch;
            float _DetailTexColorChannelSwitch;
            float _DetailTexAlphaChannelSwitch;
            float _DetailTex_Uspeed;
            float _DetailTex_Vspeed;
            float4 _DetailTexLerpColorLight;
            float4 _DetailTexLerpColorDark;
            float4 _DetailMask_ST, _DetailMask_TexelSize;
            float _DetailMaskChannelSwitch;
            float _DetailMaskAlphaBrightness;
            float _EnableFresnel;
            float _FresnelColorRange;
            float _FresnelColorEdgeFade;
            float4 _FresnelColor;
            float _FresnelColorBlendMode;
            float _FresnelColorInvert;
            float _DissolveTexToggle;
            float4 _DissolveTex_ST, _DissolveTex_TexelSize;
            float4 _DissolveTex_MirrorAdapt;
            float _DissolveTex_SwapUV;
            float _DissolveTex_FlipU;
            float _DissolveTex_FlipV;
            float _DissolveTex_ClampU;
            float _DissolveTex_ClampV;
            float _DissolveTexUVSwitch;
            float _DissolveTexChannelSwitch;
            float _DissolveTexChannelInvert;
            float _DissolveTex_Uspeed;
            float _DissolveTex_Vspeed;
            float _DissolveTexUVRandomToggle;
            float _DissolveVal;
            float _VertColADissolve;
            float _DissolveEdgeFade;
            float4 _DissolveEdgeColor;
            float _DissolveEdgeColorWidth;
            float _DissolveEdgeColorFade;
            float _DirectionDissolveToggle;
            float _DirectionDissolveValue;
            float _VertColADirectionDissolve;
            float _DirectionDissolveMode;
            float4 _DirectionDissolveDir;
            float _DirectionDissolveTexWeight;
            float4 _OutlineColor;
            float _OutlineAlphaBrightness;
            float _MaxOutlineZOffset;
            float4 _OutlineWidthAdjustZs;
            float4 _OutlineWidthAdjustScales;
            float _OutlineWidth;
            float4 _DayColor;
            float _Alpha;
            float _PreDepthCutOff;
            float _MotionVectorsAlphaCutoff;
            float _MHYZBias;
        CBUFFER_END

        struct Attributes
        {
            float3 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            float4 color : COLOR;
            float2 uv : TEXCOORD0;
            float2 uv1 : TEXCOORD1;
            float2 uv2 : TEXCOORD2;
            float3 previousOS : TEXCOORD4;
        };
        #include "Modules/ToonOutline.hlsl"
        #include "Modules/EffectShadow.hlsl"

        struct ShadowInput
        {
            float4 positionCS : SV_POSITION;
            float4 uv : TEXCOORD0;
            float2 uv2 : TEXCOORD1;
            float3 screenXYW : TEXCOORD2;
            float3 normalWS : TEXCOORD3;
            float3 viewWS : TEXCOORD4;
            float alpha : TEXCOORD5;
            float4 currentCS : TEXCOORD6;
            float4 previousCS : TEXCOORD7;
        };

        ShadowInput ShadowVertex(Attributes v)
        {
            ShadowInput i;
            float3 world = TransformObjectToWorld(v.positionOS);
            i.positionCS = TransformWorldToHClip(world);
            i.screenXYW = ComputeScreenPos(i.positionCS).xyw;
            i.positionCS.z -= _MHYZBias * i.positionCS.w;
            i.uv = float4(v.uv, v.uv1);
            i.uv2 = v.uv2;
            i.viewWS = SafeNormalize(_WorldSpaceCameraPos - world);
            i.normalWS = TransformObjectToWorldNormal(v.normalOS);
            i.alpha = v.color.a;
            float3 previous = unity_MotionVectorsParams.x > 0 ? v.previousOS : v.positionOS;
            i.previousCS = mul(_PrevViewProjMatrix, mul(UNITY_PREV_MATRIX_M, float4(previous, 1)));
            i.currentCS = mul(_NonJitteredViewProjMatrix, float4(world, 1));
            return i;
        }

        ShadowInput ShadowDepthVertex(Attributes v)
        {
            ShadowInput i = ShadowVertex(v);
            i.positionCS = TransformObjectToHClip(v.positionOS);
            return i;
        }

        ShadowInput ShadowStrokeVertex(Attributes v)
        {
            ShadowInput i = ShadowVertex(v);
            i.positionCS = OutlinePosition(v);
            i.screenXYW = ComputeScreenPos(i.positionCS).xyw;
            return i;
        }

        float2 ShadowUV(ShadowInput i, float source)
        {
            if (source == 0) return i.uv.xy;
            if (source == 1) return i.uv.zw;
            if (source == 2) return i.uv2;
            return source == 3 ? i.screenXYW.xy * rcp(i.screenXYW.z) : 0;
        }

        float4 DissolveShadow(ShadowInput i, float4 surface, float vertexAlpha)
        {
            if (!_DissolveTexToggle) return surface;
            float2 uv = TransformUV(ShadowUV(i, _DissolveTexUVSwitch), _DissolveTex_ST,
                float2(_DissolveTex_Uspeed, _DissolveTex_Vspeed), _DissolveTex_MirrorAdapt.xy, 0,
                float2(_DissolveTex_FlipU, _DissolveTex_FlipV), _DissolveTex_SwapUV,
                float2(_DissolveTex_ClampU, _DissolveTex_ClampV), _DissolveTex_TexelSize.xy,
                i.uv.zw * _DissolveTexUVRandomToggle);
            float4 sampleValue = SAMPLE_TEXTURE2D_BIAS(_DissolveTex, sampler_DissolveTex, uv, _HalfResParticleSamplingMipBias);
            float value = Channel(sampleValue, _DissolveTexChannelSwitch, _DissolveTexChannelInvert);
            float progress = _VertColADissolve ? 1 - vertexAlpha : _DissolveVal;
            if (_DirectionDissolveToggle)
            {
                progress = _VertColADirectionDissolve ? 1 - vertexAlpha : _DirectionDissolveValue;
                float projected = _DirectionDissolveMode > 2 ? i.uv.x :
                    dot(ShadowUV(i, _DirectionDissolveMode), SafeNormalize(_DirectionDissolveDir.xyz).xy);
                value = lerp(projected, value, _DirectionDissolveTexWeight);
            }
            float margin = max(_DissolveEdgeFade, _DissolveEdgeColorWidth);
            float edge = progress * (2 * margin + 1) - margin;
            surface.a *= saturate((value - edge) / _DissolveEdgeFade);
            float t = saturate((value - (edge + _DissolveEdgeColorWidth) + _DissolveEdgeColorFade) / _DissolveEdgeColorFade);
            surface.rgb = lerp(_DissolveEdgeColor.rgb, surface.rgb, t);
            return surface;
        }

        // Depth and outline use the dissolve mask without the main pass's alpha.
        // The authored shadow can have a transparent fill and an opaque stroke.
        float4 ShadowDepth(ShadowInput i) : SV_Target
        {
            clip(DissolveShadow(i, 1, 1).a - _PreDepthCutOff);
            return 0;
        }

        float4 ShadowFragment(ShadowInput i, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
        {
            float2 uv = _BaseTexBackFace2UToggle && !IS_FRONT_VFACE(facing, true, false) ? i.uv.zw : i.uv.xy;
            float4 layer = ShadowBase(uv);
            ShadowDetail(layer, ShadowUV(i, _DetailTexUVSwitch), i.uv.xy, i.viewWS, i.normalWS);
            layer = DissolveShadow(i, layer, i.alpha);
            layer.rgb *= _ColorBrightness * _MainColor.rgb * _DayColor.rgb * ParticleExposure();
            layer.a = ShadowOpacity(layer.a);
            return layer;
        }

        float4 ShadowStroke(ShadowInput i) : SV_Target
        {
            float4 layer = DissolveShadow(i, 1, 1);
            layer.rgb *= _OutlineColor.rgb * _DayColor.rgb * _ColorBrightness * _MainColor.rgb * ParticleExposure();
            layer.a = saturate(layer.a * _AlphaBrightness * _DayColor.a * _MainColor.a * _OutlineAlphaBrightness);
            return layer;
        }

        float4 ShadowMotion(ShadowInput i) : SV_Target
        {
            float4 layer = DissolveShadow(i, ShadowBase(i.uv.xy), i.alpha);
            clip(ShadowOpacity(layer.a) - _MotionVectorsAlphaCutoff);
            return float4(CalcNdcMotionVectorFromCsPositions(i.currentCS, i.previousCS), 0, 1);
        }
        ENDHLSL

        Pass
        {
            Name "PRE DEPTH&STENCIL"
            Tags { "LightMode"="KataruneTransparentDepth" }
            Cull [_Cull]
            ZWrite On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShadowDepthVertex
            #pragma fragment ShadowDepth
            ENDHLSL
        }
        Pass
        {
            Name "MAIN"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull [_Cull]
            ZTest [_Ztest]
            ZWrite [_Zwrite]
            BlendOp [_BlendOP], Add
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            ENDHLSL
        }
        Pass
        {
            Name "OUTLINE"
            Tags { "LightMode"="UniversalForward" }
            Cull Front
            ZWrite On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShadowStrokeVertex
            #pragma fragment ShadowStroke
            ENDHLSL
        }
        Pass
        {
            Name "MOTIONVECTORS"
            Tags { "LightMode"="MotionVectors" }
            Cull [_Cull]
            Blend One Zero
            ColorMask RG
            ZWrite Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShadowVertex
            #pragma fragment ShadowMotion
            ENDHLSL
        }
    }
}
