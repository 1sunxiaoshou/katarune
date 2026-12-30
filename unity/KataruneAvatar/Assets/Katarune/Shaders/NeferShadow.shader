Shader "miHoYo/Effects/Eff_Nefer_Shadow"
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
        [HDR] _OutlineColor ("OutlineColor", Color) = (1, 1, 1, 1)
        _OutlineAlphaBrightness ("OutlineAlphaBrightness", Float) = 1
        [HDR] _InnerStrokeOutlineColor ("InnerStrokeOutlineColor", Color) = (1, 1, 1, 1)
        _InnerStrokeOutlineAlphaBrightness ("InnerStrokeOutlineAlphaBrightness", Float) = 1
        _OutlineWidthAdjustZs ("OutlineWidthAdjustZs", Vector) = (0.0099999998, 2, 6, 0)
        _OutlineWidthAdjustScales ("OutlineWidthAdjustScales", Vector) = (0.105, 0.245, 0.60000002, 0)
        _OutlineWidth ("OutlineWidth", Float) = 0.050000001
        _OutLineZOffset ("OutLineZOffset", Float) = 0
        _StencilID ("StencilID", Float) = 20
        _StencilOp ("StencilOp", Float) = 2
        _DayColor ("DayColor", Color) = (1, 1, 1, 1)
        _Alpha ("Alpha", Float) = 1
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
        _DitherAlpha ("Dither Alpha", Range(0, 1)) = 1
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
        #define NEFER_SHADOW 1
        #include "Modules/ParticleSampling.hlsl"

        TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
        TEXTURE2D(_DetailTex); SAMPLER(sampler_DetailTex);
        TEXTURE2D(_DetailMask); SAMPLER(sampler_DetailMask);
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
            float4 _OutlineColor;
            float _OutlineAlphaBrightness;
            float4 _InnerStrokeOutlineColor;
            float _InnerStrokeOutlineAlphaBrightness;
            float4 _OutlineWidthAdjustZs;
            float4 _OutlineWidthAdjustScales;
            float _OutlineWidth;
            float _OutLineZOffset;
            float _StencilID;
            float _StencilOp;
            float4 _DayColor;
            float _Alpha;
            float _MotionVectorsAlphaCutoff;
            float _Cull;
            float _MHYZBias;
            float _PolygonOffsetFactor;
            float _PolygonOffsetUnit;
            float _SrcBlendMode;
            float _DstBlendMode;
            float _BlendOP;
            float _Zwrite;
            float _Ztest;
            float _DitherAlpha;
        CBUFFER_END

        struct Attributes
        {
            float3 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            float4 color : COLOR;
            float2 uv : TEXCOORD0;
            float3 previousOS : TEXCOORD4;
        };
        #include "Modules/ToonOutline.hlsl"

        struct ShadowInput
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float3 viewWS : TEXCOORD2;
            float4 currentCS : TEXCOORD3;
            float4 previousCS : TEXCOORD4;
            float3 screenXYW : TEXCOORD5;
        };

        float4 PreDepthVertex(Attributes v) : SV_POSITION
        {
            return TransformObjectToHClip(v.positionOS);
        }

        float4 PreDepthFragment() : SV_Target { return 0; }

        ShadowInput ShadowVertex(Attributes v)
        {
            ShadowInput o;
            float3 world = TransformObjectToWorld(v.positionOS);
            o.positionCS = TransformWorldToHClip(world);
            o.screenXYW = ComputeScreenPos(o.positionCS).xyw;
            o.positionCS.z -= _MHYZBias * o.positionCS.w;
            o.uv = v.uv;
            o.normalWS = TransformObjectToWorldNormal(v.normalOS);
            o.viewWS = SafeNormalize(_WorldSpaceCameraPos - world);
            float3 previous = unity_MotionVectorsParams.x > 0 ? v.previousOS : v.positionOS;
            o.previousCS = mul(_PrevViewProjMatrix, mul(UNITY_PREV_MATRIX_M, float4(previous, 1)));
            o.currentCS = mul(_NonJitteredViewProjMatrix, float4(world, 1));
            return o;
        }

        #include "Modules/EffectShadow.hlsl"

        float4 ShadowFragment(ShadowInput i) : SV_Target
        {
            ApplyDitherAlpha(i.positionCS.xy, _DitherAlpha);
            float4 layer = ShadowBase(i.uv);
            float2 coord = _DetailTexUVSwitch ? i.screenXYW.xy / i.screenXYW.z : i.uv;
            ShadowDetail(layer, coord, i.uv, i.viewWS, i.normalWS);
            layer.a = ShadowOpacity(layer.a);
            layer.rgb *= _ColorBrightness * _MainColor.rgb * _DayColor.rgb * ParticleExposure();
            return layer;
        }

        float4 StrokeVertex(Attributes v) : SV_POSITION { return OutlinePosition(v); }

        float4 Stroke(float3 color, float alpha)
        {
            return float4(color * _DayColor.rgb * _ColorBrightness * _MainColor.rgb * ParticleExposure(),
                saturate(_DayColor.a * _AlphaBrightness * _MainColor.a * alpha));
        }

        float4 OuterStroke() : SV_Target { return Stroke(_OutlineColor.rgb, _OutlineAlphaBrightness); }
        float4 InnerStroke() : SV_Target { return Stroke(_InnerStrokeOutlineColor.rgb, _InnerStrokeOutlineAlphaBrightness); }

        float4 ShadowMotion(ShadowInput i) : SV_Target
        {
            clip(ShadowOpacity(ShadowBase(i.uv).a) - _MotionVectorsAlphaCutoff);
            return float4(CalcNdcMotionVectorFromCsPositions(i.currentCS, i.previousCS), 0, 1);
        }
        ENDHLSL

        // The desktop renderer schedules this tag before its three transparent color passes.
        Pass
        {
            Name "PRE DEPTH&STENCIL"
            Tags { "LightMode"="KataruneTransparentDepth" }
            Cull [_Cull]
            ZWrite On
            Stencil { Ref [_StencilID] Pass [_StencilOp] }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PreDepthVertex
            #pragma fragment PreDepthFragment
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
            Stencil { Ref [_StencilID] Comp NotEqual }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex StrokeVertex
            #pragma fragment OuterStroke
            ENDHLSL
        }
        Pass
        {
            Name "INNER STROKE OUTLINE"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Front
            ZWrite On
            Stencil { Ref [_StencilID] Comp Equal }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex StrokeVertex
            #pragma fragment InnerStroke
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
