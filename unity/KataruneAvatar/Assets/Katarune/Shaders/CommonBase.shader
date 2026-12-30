Shader "Katarune/Particles/Common_Base"
{
    Properties
    {
        _EnableCustomData ("EnableCustomData", Float) = 0
        _UseAsParticleTrails ("UseAsParticleTrails", Float) = 0
        _CustomData1_Vector ("CustomData1_Vector", Vector) = (0, 0, 0, 0)
        _CustomData2_Vector ("CustomData2_Vector", Vector) = (0, 0, 0, 0)
        _CustomData1_Color ("CustomData1_Color", Float) = 0
        _CustomData2_Color ("CustomData2_Color", Float) = 0
        _MainColor ("MainColor", Color) = (1, 1, 1, 1)
        _ColorBrightness ("ColorBrightness", Float) = 1
        _AlphaBrightness ("AlphaBrightness", Float) = 1
        _VertexColorRGBToggle ("VertexColorRGBToggle", Float) = 1
        _VertexColorAToggle ("VertexColorAToggle", Float) = 1
        _BaseTex ("BaseTex", 2D) = "white" {}
        _BaseTex_MirrorAdapt ("BaseTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _BaseTex_SwapUV ("BaseTex_SwapUV", Float) = 0
        _BaseTex_FlipU ("BaseTex_FlipU", Float) = 0
        _BaseTex_FlipV ("BaseTex_FlipV", Float) = 0
        _BaseTex_ClampU ("BaseTex_ClampU", Float) = 0
        _BaseTex_ClampV ("BaseTex_ClampV", Float) = 0
        _BaseTexMipBias ("BaseTexMipBias", Float) = 0
        _BaseTexUVSwitch ("BaseTexUVSwitch", Float) = 0
        _BaseTexColorChannelSwitch ("BaseTexColorChannelSwitch", Float) = 0
        _BaseTexColorChannelInvert ("BaseTexColorChannelInvert", Float) = 0
        _BaseTexAlphaChannelSwitch ("BaseTexAlphaChannelSwitch", Float) = 3
        _BaseTexAlphaChannelInvert ("BaseTexAlphaChannelInvert", Float) = 0
        _BaseTexAlphaBrightness ("BaseTexAlphaBrightness", Float) = 1
        _BaseTex_Uspeed ("BaseTex_Uspeed", Float) = 0
        _BaseTex_Vspeed ("BaseTex_Vspeed", Float) = 0
        _BaseTexUVRandomToggle ("BaseTexUVRandomToggle", Float) = 0
        _NoiseIntensityOnBaseTex ("NoiseIntensityOnBaseTex", Float) = 1
        [HDR] _BaseColor ("BaseColor", Color) = (1, 1, 1, 1)
        [HDR] _BaseTexLerpColorLight ("BaseTexLerpColorLight", Color) = (1, 1, 1, 1)
        [HDR] _BaseTexLerpColorDark ("BaseTexLerpColorDark", Color) = (0, 0, 0, 1)
        _BaseTexGradientOffset ("BaseTexGradientOffset", Float) = 0
        _BaseTexGradientSoftness ("BaseTexGradientSoftness", Float) = 1
        _NoiseTexToggle ("NoiseTexToggle", Float) = 0
        _NoiseTex ("NoiseTex", 2D) = "white" {}
        _NoiseTex_MirrorAdapt ("NoiseTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _NoiseTex_SwapUV ("NoiseTex_SwapUV", Float) = 0
        _NoiseTex_FlipU ("NoiseTex_FlipU", Float) = 0
        _NoiseTex_FlipV ("NoiseTex_FlipV", Float) = 0
        _NoiseTex_ClampU ("NoiseTex_ClampU", Float) = 0
        _NoiseTex_ClampV ("NoiseTex_ClampV", Float) = 0
        _NoiseTexUVSwitch ("NoiseTexUVSwitch", Float) = 0
        _NoiseTexChannelSwitch ("NoiseTexChannelSwitch", Float) = 0
        _NoiseTexChannelInvert ("NoiseTexChannelInvert", Float) = 0
        _NoiseTex_Uspeed ("NoiseTex_Uspeed", Float) = 0
        _NoiseTex_Vspeed ("NoiseTex_Vspeed", Float) = 0
        _NoiseTexUVRandomToggle ("NoiseTexUVRandomToggle", Float) = 0
        _Noise_Brightness ("Noise_Brightness", Float) = 0.2
        _Noise_Offset ("Noise_Offset", Float) = 0
        _EnableFresnel ("EnableFresnel", Float) = 0
        _FresnelColorRange ("FresnelColorRange", Float) = 0.25
        _FresnelColorEdgeFade ("FresnelColorEdgeFade", Float) = 0.5
        [HDR] _FresnelColor ("FresnelColor", Color) = (1, 1, 1, 1)
        _FresnelColorBlendMode ("FresnelColorBlendMode", Float) = 1
        _FresnelColorInvert ("FresnelColorInvert", Float) = 0
        _FresnelAlphaToggle ("FresnelAlphaToggle", Float) = 0
        _FresnelAlphaRange ("FresnelAlphaRange", Float) = 0.25
        _FresnelAlphaEdgeFade ("FresnelAlphaEdgeFade", Float) = 0.5
        _FresnelAlphaInvert ("FresnelAlphaInvert", Float) = 0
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
        _NoiseIntensityOnDissolve ("NoiseIntensityOnDissolve", Float) = 0
        _DissolveVal ("DissolveVal", Float) = 0
        _VertColADissolve ("VertColADissolve", Float) = 0
        _DissolveEdgeFade ("DissolveEdgeFade", Float) = 0.0001
        [HDR] _DissolveEdgeColor ("DissolveEdgeColor", Color) = (1, 1, 1, 1)
        _DissolveEdgeColorWidth ("DissolveEdgeColorWidth", Float) = 0
        _DissolveEdgeColorFade ("DissolveEdgeColorFade", Float) = 0.0001
        _DirectionDissolveToggle ("DirectionDissolveToggle", Float) = 0
        _DirectionDissolveValue ("DirectionDissolveValue", Float) = 0
        _VertColADirectionDissolve ("VertColADirectionDissolve", Float) = 0
        _DirectionDissolveMode ("DirectionDissolveMode", Float) = 0
        _DirectionDissolveDir ("DirectionDissolveDir", Vector) = (1, 0, 0, 0)
        _DirectionDissolveTexWeight ("DirectionDissolveTexWeight", Float) = 0.25
        _MaskTexToggle ("MaskTexToggle", Float) = 0
        _MaskTexBlendMode ("MaskTexBlendMode", Float) = 0
        _MaskTex ("MaskTex", 2D) = "white" {}
        _MaskTex_MirrorAdapt ("MaskTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _MaskTex_SwapUV ("MaskTex_SwapUV", Float) = 0
        _MaskTex_FlipU ("MaskTex_FlipU", Float) = 0
        _MaskTex_FlipV ("MaskTex_FlipV", Float) = 0
        _MaskTex_ClampU ("MaskTex_ClampU", Float) = 0
        _MaskTex_ClampV ("MaskTex_ClampV", Float) = 0
        _MaskTexMipBias ("MaskTexMipBias", Float) = 0
        _MaskTexUVSwitch ("MaskTexUVSwitch", Float) = 0
        _MaskTexChannelSwitch ("MaskTexChannelSwitch", Float) = 0
        _MaskTexChannelInvert ("MaskTexChannelInvert", Float) = 0
        _MaskTex_Uspeed ("MaskTex_Uspeed", Float) = 0
        _MaskTex_Vspeed ("MaskTex_Vspeed", Float) = 0
        _MaskTexUVRandomToggle ("MaskTexUVRandomToggle", Float) = 0
        _NoiseIntensityOnMask ("NoiseIntensityOnMask", Float) = 0
        _MaskTexGradientOffset ("MaskTexGradientOffset", Float) = 0
        _MaskTexGradientSoftness ("MaskTexGradientSoftness", Float) = 1
        _CustomLightToggle ("CustomLightToggle", Float) = 0
        _CustomLightType ("CustomLightType", Float) = 0
        _CustomDirectionLitghtDir ("CustomDirectionLitghtDir", Vector) = (0, 0, 1, 1)
        _CustomPointLightPos ("CustomPointLightPos", Vector) = (0, 0, 0, 1)
        _CustomPointLightRadius ("CustomPointLightRadius", Float) = 1
        _LightAreaRange ("LightAreaRange", Float) = 0
        _LightAreaFade ("LightAreaFade", Float) = 1
        [HDR] _DiffuseLightColor ("DiffuseLightColor", Color) = (1, 1, 1, 1)
        [HDR] _DiffuseDarkColor ("DiffuseDarkColor", Color) = (0.5, 0.5, 0.5, 1)
        _EnableVertexAnime ("EnableVertexAnime", Float) = 0
        _VertexAnimeTex ("VertexAnimeTex", 2D) = "white" {}
        _VertexAnimeTex_MirrorAdapt ("VertexAnimeTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _VertexAnimeTex_SwapUV ("VertexAnimeTex_SwapUV", Float) = 0
        _VertexAnimeTex_FlipU ("VertexAnimeTex_FlipU", Float) = 0
        _VertexAnimeTex_FlipV ("VertexAnimeTex_FlipV", Float) = 0
        _VertexAnimeTex_ClampU ("VertexAnimeTex_ClampU", Float) = 0
        _VertexAnimeTex_ClampV ("VertexAnimeTex_ClampV", Float) = 0
        _VertexAnimeTexUVSwitch ("VertexAnimeTexUVSwitch", Float) = 0
        _VertexAnimeTexChannelSwitch ("VertexAnimeTexChannelSwitch", Float) = 0
        _VertexAnimeTexChannelInvert ("VertexAnimeTexChannelInvert", Float) = 0
        _VertexAnimeTex_Uspeed ("VertexAnimeTex_Uspeed", Float) = 0
        _VertexAnimeTex_Vspeed ("VertexAnimeTex_Vspeed", Float) = 0
        _VertexAnimeIntensity ("VertexAnimeIntensity", Float) = 1
        _VertexAnimeOffset ("VertexAnimeOffset", Float) = 0
        _VertexAnimeMaskTexToggle ("VertexAnimeMaskTexToggle", Float) = 0
        _VertexAnimeMaskTex ("VertexAnimeMaskTex", 2D) = "white" {}
        _VertexAnimeMaskTex_MirrorAdapt ("VertexAnimeMaskTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _VertexAnimeMaskTex_SwapUV ("VertexAnimeMaskTex_SwapUV", Float) = 0
        _VertexAnimeMaskTex_FlipU ("VertexAnimeMaskTex_FlipU", Float) = 0
        _VertexAnimeMaskTex_FlipV ("VertexAnimeMaskTex_FlipV", Float) = 0
        _VertexAnimeMaskTex_ClampU ("VertexAnimeMaskTex_ClampU", Float) = 0
        _VertexAnimeMaskTex_ClampV ("VertexAnimeMaskTex_ClampV", Float) = 0
        _VertexAnimeMaskUVSwitch ("VertexAnimeMaskUVSwitch", Float) = 0
        _VertexAnimeMaskTexChannelSwitch ("VertexAnimeMaskTexChannelSwitch", Float) = 0
        _VertexAnimeMaskTex_Uspeed ("VertexAnimeMaskTex_Uspeed", Float) = 0
        _VertexAnimeMaskTex_Vspeed ("VertexAnimeMaskTex_Vspeed", Float) = 0
        _EnableAlphaDistanceFade ("EnableAlphaDistanceFade", Float) = 0
        _AlphaFadeDistance ("AlphaFadeDistance", Float) = 2
        _AlphaFadeOffset ("AlphaFadeOffset", Float) = 0
        _AlphaFadeDistanceInvertToggle ("AlphaFadeDistanceInvertToggle", Float) = 0
        _AlphaFadeDistanceTwoWayToggle ("AlphaFadeDistanceTwoWayToggle", Float) = 0
        _AlphaFadeDistanceTwoWay ("AlphaFadeDistanceTwoWay", Float) = 1000
        _AlphaFadeOffsetTwoWay ("AlphaFadeOffsetTwoWay", Float) = 0
        _DepthFadeToggle ("DepthFadeToggle", Float) = 0
        _DepthThresh ("DepthThresh", Float) = 1
        _DepthFade ("DepthFade", Float) = 1
        _ToonPerspectiveEnable ("ToonPerspectiveEnable", Float) = 0
        _ToonPerspectiveScale ("ToonPerspectiveScale", Float) = 0
        _ToonPerspectiveRadius ("ToonPerspectiveRadius", Float) = 0.1
        _ToonPerspectiveSmooth ("ToonPerspectiveSmooth", Float) = 0.050000001
        _ToonPerspectiveUseCamDistScale ("ToonPerspectiveUseCamDistScale", Float) = 1
        _ToonPerspectiveCamBeginDistance ("ToonPerspectiveCamBeginDistance", Float) = 1
        _ToonPerspectiveCamEndDistance ("ToonPerspectiveCamEndDistance", Float) = 2
        _ToonPerspectiveBeginScale ("ToonPerspectiveBeginScale", Float) = 0.1
        _ToonPerspectiveEndScale ("ToonPerspectiveEndScale", Float) = 1
        _ToonPerspectiveRootPosIndex ("ToonPerspectiveRootPosIndex", Float) = 0
        _AlphaClipToggle ("AlphaClipToggle", Float) = 0
        _CutOff ("CutOff", Float) = 0.1
        _MotionVectorsAlphaCutoff ("MotionVectorsAlphaCutoff", Float) = 0.1
        _Cull ("Cull", Float) = 2
        _MHYZBias ("MHYZBias", Float) = 0
        _PolygonOffsetUnit ("PolygonOffsetUnit", Float) = 0
        _PolygonOffsetFactor ("PolygonOffsetFactor", Float) = 0
        _StencilID ("StencilID", Float) = 0
        _StencilComp ("StencilComp", Float) = 0
        _StencilOp ("StencilOp", Float) = 0
        _SrcBlendMode ("SrcBlendMode", Float) = 1
        _DstBlendMode ("DstBlendMode", Float) = 0
        _BlendOP ("BlendOP", Float) = 0
        _Zwrite ("Zwrite", Float) = 1
        _Ztest ("Ztest", Float) = 4
        _EffectedByFog ("EffectedByFog", Float) = 0
        _DayColor ("DayColor", Color) = (1, 1, 1, 1)
        _Alpha ("Alpha", Float) = 1
        _UseBaseRamp ("UseBaseRamp", Float) = 0
        _BaseRampTex ("BaseRampTex", 2D) = "white" {}
        _UseFresnelRamp ("UseFresnelRamp", Float) = 0
        _FresnelRampTex ("FresnelRampTex", 2D) = "white" {}
        _UseDissolveEdgeColorRamp ("UseDissolveEdgeColorRamp", Float) = 0
        _DissolveEdgeColorRampTex ("DissolveEdgeColorRampTex", 2D) = "white" {}
        _UseDiffuseColorRamp ("UseDiffuseColorRamp", Float) = 0
        _DiffuseColorRampTex ("DiffuseColorRampTex", 2D) = "white" {}
        _UsingDitherAlpha ("UsingDitherAlpha", Float) = 0
        _MotionVectorsZBiasAdjust ("MotionVectorsZBiasAdjust", Float) = 0
        _DitherAlpha ("Dither Alpha", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull [_Cull]
        Offset [_PolygonOffsetFactor], [_PolygonOffsetUnit]
        Stencil { Ref [_StencilID] Comp [_StencilComp] Pass [_StencilOp] }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Modules/ToonDissolve.hlsl"

        TEXTURE2D(_BaseRampTex); SAMPLER(sampler_BaseRampTex);
        TEXTURE2D(_FresnelRampTex); SAMPLER(sampler_FresnelRampTex);
        TEXTURE2D(_DissolveEdgeColorRampTex); SAMPLER(sampler_DissolveEdgeColorRampTex);
        TEXTURE2D(_DiffuseColorRampTex); SAMPLER(sampler_DiffuseColorRampTex);
        TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
        TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
        TEXTURE2D(_DissolveTex); SAMPLER(sampler_DissolveTex);
        TEXTURE2D(_MaskTex); SAMPLER(sampler_MaskTex);
        TEXTURE2D(_VertexAnimeTex); SAMPLER(sampler_VertexAnimeTex);
        TEXTURE2D(_VertexAnimeMaskTex); SAMPLER(sampler_VertexAnimeMaskTex);

        CBUFFER_START(UnityPerMaterial)
            float _EnableCustomData;
            float _UseAsParticleTrails;
            float4 _CustomData1_Vector;
            float4 _CustomData2_Vector;
            float _CustomData1_Color;
            float _CustomData2_Color;
            float4 _MainColor;
            float _ColorBrightness;
            float _AlphaBrightness;
            float _VertexColorRGBToggle;
            float _VertexColorAToggle;
            float4 _BaseTex_ST, _BaseTex_TexelSize;
            float4 _BaseTex_MirrorAdapt;
            float _BaseTex_SwapUV;
            float _BaseTex_FlipU;
            float _BaseTex_FlipV;
            float _BaseTex_ClampU;
            float _BaseTex_ClampV;
            float _BaseTexMipBias;
            float _BaseTexUVSwitch;
            float _BaseTexColorChannelSwitch;
            float _BaseTexColorChannelInvert;
            float _BaseTexAlphaChannelSwitch;
            float _BaseTexAlphaChannelInvert;
            float _BaseTexAlphaBrightness;
            float _BaseTex_Uspeed;
            float _BaseTex_Vspeed;
            float _BaseTexUVRandomToggle;
            float _NoiseIntensityOnBaseTex;
            float4 _BaseColor;
            float4 _BaseTexLerpColorLight;
            float4 _BaseTexLerpColorDark;
            float _BaseTexGradientOffset;
            float _BaseTexGradientSoftness;
            float _NoiseTexToggle;
            float4 _NoiseTex_ST, _NoiseTex_TexelSize;
            float4 _NoiseTex_MirrorAdapt;
            float _NoiseTex_SwapUV;
            float _NoiseTex_FlipU;
            float _NoiseTex_FlipV;
            float _NoiseTex_ClampU;
            float _NoiseTex_ClampV;
            float _NoiseTexUVSwitch;
            float _NoiseTexChannelSwitch;
            float _NoiseTexChannelInvert;
            float _NoiseTex_Uspeed;
            float _NoiseTex_Vspeed;
            float _NoiseTexUVRandomToggle;
            float _Noise_Brightness;
            float _Noise_Offset;
            float _EnableFresnel;
            float _FresnelColorRange;
            float _FresnelColorEdgeFade;
            float4 _FresnelColor;
            float _FresnelColorBlendMode;
            float _FresnelColorInvert;
            float _FresnelAlphaToggle;
            float _FresnelAlphaRange;
            float _FresnelAlphaEdgeFade;
            float _FresnelAlphaInvert;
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
            float _NoiseIntensityOnDissolve;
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
            float _MaskTexToggle;
            float _MaskTexBlendMode;
            float4 _MaskTex_ST, _MaskTex_TexelSize;
            float4 _MaskTex_MirrorAdapt;
            float _MaskTex_SwapUV;
            float _MaskTex_FlipU;
            float _MaskTex_FlipV;
            float _MaskTex_ClampU;
            float _MaskTex_ClampV;
            float _MaskTexMipBias;
            float _MaskTexUVSwitch;
            float _MaskTexChannelSwitch;
            float _MaskTexChannelInvert;
            float _MaskTex_Uspeed;
            float _MaskTex_Vspeed;
            float _MaskTexUVRandomToggle;
            float _NoiseIntensityOnMask;
            float _MaskTexGradientOffset;
            float _MaskTexGradientSoftness;
            float _CustomLightToggle;
            float _CustomLightType;
            float4 _CustomDirectionLitghtDir;
            float4 _CustomPointLightPos;
            float _CustomPointLightRadius;
            float _LightAreaRange;
            float _LightAreaFade;
            float4 _DiffuseLightColor;
            float4 _DiffuseDarkColor;
            float _EnableVertexAnime;
            float4 _VertexAnimeTex_ST, _VertexAnimeTex_TexelSize;
            float4 _VertexAnimeTex_MirrorAdapt;
            float _VertexAnimeTex_SwapUV;
            float _VertexAnimeTex_FlipU;
            float _VertexAnimeTex_FlipV;
            float _VertexAnimeTex_ClampU;
            float _VertexAnimeTex_ClampV;
            float _VertexAnimeTexUVSwitch;
            float _VertexAnimeTexChannelSwitch;
            float _VertexAnimeTexChannelInvert;
            float _VertexAnimeTex_Uspeed;
            float _VertexAnimeTex_Vspeed;
            float _VertexAnimeIntensity;
            float _VertexAnimeOffset;
            float _VertexAnimeMaskTexToggle;
            float4 _VertexAnimeMaskTex_ST, _VertexAnimeMaskTex_TexelSize;
            float4 _VertexAnimeMaskTex_MirrorAdapt;
            float _VertexAnimeMaskTex_SwapUV;
            float _VertexAnimeMaskTex_FlipU;
            float _VertexAnimeMaskTex_FlipV;
            float _VertexAnimeMaskTex_ClampU;
            float _VertexAnimeMaskTex_ClampV;
            float _VertexAnimeMaskUVSwitch;
            float _VertexAnimeMaskTexChannelSwitch;
            float _VertexAnimeMaskTex_Uspeed;
            float _VertexAnimeMaskTex_Vspeed;
            float _EnableAlphaDistanceFade;
            float _AlphaFadeDistance;
            float _AlphaFadeOffset;
            float _AlphaFadeDistanceInvertToggle;
            float _AlphaFadeDistanceTwoWayToggle;
            float _AlphaFadeDistanceTwoWay;
            float _AlphaFadeOffsetTwoWay;
            float _DepthFadeToggle;
            float _DepthThresh;
            float _DepthFade;
            float _ToonPerspectiveEnable;
            float _ToonPerspectiveScale;
            float _ToonPerspectiveRadius;
            float _ToonPerspectiveSmooth;
            float _ToonPerspectiveUseCamDistScale;
            float _ToonPerspectiveCamBeginDistance;
            float _ToonPerspectiveCamEndDistance;
            float _ToonPerspectiveBeginScale;
            float _ToonPerspectiveEndScale;
            float _ToonPerspectiveRootPosIndex;
            float _AlphaClipToggle;
            float _CutOff;
            float _MotionVectorsAlphaCutoff;
            float _Cull;
            float _MHYZBias;
            float _PolygonOffsetUnit;
            float _PolygonOffsetFactor;
            float _StencilID;
            float _StencilComp;
            float _StencilOp;
            float _SrcBlendMode;
            float _DstBlendMode;
            float _BlendOP;
            float _Zwrite;
            float _Ztest;
            float _EffectedByFog;
            float4 _DayColor;
            float _Alpha;
            float _UseBaseRamp;
            float _UseFresnelRamp;
            float _UseDissolveEdgeColorRamp;
            float _UseDiffuseColorRamp;
            float _UsingDitherAlpha;
            float _MotionVectorsZBiasAdjust;
            float _DitherAlpha;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "MAIN"
            Tags { "LightMode"="UniversalForward" }
            Blend [_SrcBlendMode] [_DstBlendMode], One OneMinusSrcAlpha
            BlendOp [_BlendOP], Add
            ZWrite [_Zwrite]
            ZTest [_Ztest]
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CommonVertex
            #pragma fragment CommonFragment
            #pragma multi_compile_fog
            #include "CommonBase.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "MOTIONVECTORS"
            Tags { "LightMode"="MotionVectors" }
            ColorMask RG
            ZWrite Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CommonVertex
            #pragma fragment CommonFragment
            #define COMMON_MOTION 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"
            #include "CommonBase.hlsl"
            ENDHLSL
        }
    }
}
