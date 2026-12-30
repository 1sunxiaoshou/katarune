Shader "miHoYo/Particles/Ghost"
{
    Properties
    {
        _MainColor ("MainColor", Color) = (1, 1, 1, 1)
        _ColorBrightness ("ColorBrightness", Float) = 1
        _AlphaBrightness ("AlphaBrightness", Float) = 1
        _VertexColorRGBToggle ("VertexColorRGBToggle", Float) = 0
        _VertexColorAToggle ("VertexColorAToggle", Float) = 0
        _MainTex ("MainTex", 2D) = "white" {}
        _MainTex_MirrorAdapt ("MainTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _MainTex_SwapUV ("MainTex_SwapUV", Float) = 0
        _MainTex_FlipU ("MainTex_FlipU", Float) = 0
        _MainTex_FlipV ("MainTex_FlipV", Float) = 0
        _MainTex_ClampU ("MainTex_ClampU", Float) = 0
        _MainTex_ClampV ("MainTex_ClampV", Float) = 0
        _BaseTexMipBias ("BaseTexMipBias", Float) = 0
        _BaseTexUVSwitch ("BaseTexUVSwitch", Float) = 0
        _BaseTexColorChannelSwitch ("BaseTexColorChannelSwitch", Float) = 4
        _BaseTexColorChannelInvert ("BaseTexColorChannelInvert", Float) = 0
        _BaseTexAlphaChannelSwitch ("BaseTexAlphaChannelSwitch", Float) = 4
        _BaseTexAlphaChannelInvert ("BaseTexAlphaChannelInvert", Float) = 0
        _BaseTexAlphaBrightness ("BaseTexAlphaBrightness", Float) = 1
        _BaseTex_Uspeed ("BaseTex_Uspeed", Float) = 0
        _BaseTex_Vspeed ("BaseTex_Vspeed", Float) = 0
        _BaseTexUVRandomToggle ("BaseTexUVRandomToggle", Float) = 0
        _NoiseIntensityOnBaseTex_U ("NoiseIntensityOnBaseTex_U", Float) = 1
        _NoiseIntensityOnBaseTex_V ("NoiseIntensityOnBaseTex_V", Float) = 1
        _BaseTexSaturation ("BaseTexSaturation", Float) = 1
        _BaseTexContrast ("BaseTexContrast", Float) = 1
        [HDR] _BaseColor ("BaseColor", Color) = (1, 1, 1, 1)
        [HDR] _BaseTexLerpColorLight ("BaseTexLerpColorLight", Color) = (1, 1, 1, 1)
        [HDR] _BaseTexLerpColorDark ("BaseTexLerpColorDark", Color) = (0, 0, 0, 1)
        _BaseTexGradientOffset ("BaseTexGradientOffset", Float) = 0
        _BaseTexGradientSoftness ("BaseTexGradientSoftness", Float) = 1
        _DetailToggle ("DetailToggle", Float) = 0
        _DetailColorBlendMode ("DetailColorBlendMode", Float) = 1
        _DetailAlphaBlendMode ("DetailAlphaBlendMode", Float) = 2
        _DetailTex ("DetailTex", 2D) = "white" {}
        _DetailTex_MirrorAdapt ("DetailTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _DetailTex_SwapUV ("DetailTex_SwapUV", Float) = 0
        _DetailTex_FlipU ("DetailTex_FlipU", Float) = 0
        _DetailTex_FlipV ("DetailTex_FlipV", Float) = 0
        _DetailTex_ClampU ("DetailTex_ClampU", Float) = 0
        _DetailTex_ClampV ("DetailTex_ClampV", Float) = 0
        _DetailTexMipBias ("DetailTexMipBias", Float) = 0
        _DetailTexUVSwitch ("DetailTexUVSwitch", Float) = 0
        _DetailTexColorChannelSwitch ("DetailTexColorChannelSwitch", Float) = 0
        _DetailTexColorChannelInvert ("DetailTexColorChannelInvert", Float) = 0
        _DetailTexAlphaChannelSwitch ("DetailTexAlphaChannelSwitch", Float) = 3
        _DetailTexAlphaChannelInvert ("DetailTexAlphaChannelInvert", Float) = 0
        _DetailTexAlphaBrightness ("DetailTexAlphaBrightness", Float) = 1
        _DetailTex_Uspeed ("DetailTex_Uspeed", Float) = 0
        _DetailTex_Vspeed ("DetailTex_Vspeed", Float) = 0
        _DetailTexUVRandomToggle ("DetailTexUVRandomToggle", Float) = 0
        [HDR] _DetailColor ("DetailColor", Color) = (1, 1, 1, 1)
        [HDR] _DetailTexLerpColorLight ("DetailTexLerpColorLight", Color) = (1, 1, 1, 1)
        [HDR] _DetailTexLerpColorDark ("DetailTexLerpColorDark", Color) = (0, 0, 0, 1)
        _DetailTexGradientOffset ("DetailTexGradientOffset", Float) = 0
        _DetailTexGradientSoftness ("DetailTexGradientSoftness", Float) = 1
        _Detail2ColorBlendMode ("Detail2ColorBlendMode", Float) = 1
        _Detail2AlphaBlendMode ("Detail2AlphaBlendMode", Float) = 2
        _Detail2Tex ("Detail2Tex", 2D) = "white" {}
        _Detail2Tex_MirrorAdapt ("Detail2Tex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _Detail2Tex_SwapUV ("Detail2Tex_SwapUV", Float) = 0
        _Detail2Tex_FlipU ("Detail2Tex_FlipU", Float) = 0
        _Detail2Tex_FlipV ("Detail2Tex_FlipV", Float) = 0
        _Detail2Tex_ClampU ("Detail2Tex_ClampU", Float) = 0
        _Detail2Tex_ClampV ("Detail2Tex_ClampV", Float) = 0
        _Detail2TexMipBias ("Detail2TexMipBias", Float) = 0
        _Detail2TexUVSwitch ("Detail2TexUVSwitch", Float) = 0
        _Detail2TexColorChannelSwitch ("Detail2TexColorChannelSwitch", Float) = 0
        _Detail2TexColorChannelInvert ("Detail2TexColorChannelInvert", Float) = 0
        _Detail2TexAlphaChannelSwitch ("Detail2TexAlphaChannelSwitch", Float) = 3
        _Detail2TexAlphaChannelInvert ("Detail2TexAlphaChannelInvert", Float) = 0
        _Detail2TexAlphaBrightness ("Detail2TexAlphaBrightness", Float) = 1
        _Detail2Tex_Uspeed ("Detail2Tex_Uspeed", Float) = 0
        _Detail2Tex_Vspeed ("Detail2Tex_Vspeed", Float) = 0
        _Detail2TexUVRandomToggle ("Detail2TexUVRandomToggle", Float) = 0
        [HDR] _Detail2Color ("Detail2Color", Color) = (1, 1, 1, 1)
        [HDR] _Detail2TexLerpColorLight ("Detail2TexLerpColorLight", Color) = (1, 1, 1, 1)
        [HDR] _Detail2TexLerpColorDark ("Detail2TexLerpColorDark", Color) = (0, 0, 0, 1)
        _Detail2TexGradientOffset ("Detail2TexGradientOffset", Float) = 0
        _Detail2TexGradientSoftness ("Detail2TexGradientSoftness", Float) = 1
        _DirectionGradientToggle ("DirectionGradientToggle", Float) = 0
        _DirectionGradientTex ("DirectionGradientTex", 2D) = "white" {}
        [HDR] _DirectionGradientTint ("DirectionGradientTint", Color) = (1, 1, 1, 1)
        _DirectionGradientScale ("DirectionGradientScale", Float) = 1
        _DirectionGradientOffset ("DirectionGradientOffset", Float) = 0
        _DirectionGradientMode ("DirectionGradientMode", Float) = 0
        _DirectionGradientDir ("DirectionGradientDir", Vector) = (1, 0, 0, 0)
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
        _Noise_U_Scale ("Noise_U_Scale", Float) = 0.2
        _Noise_V_Scale ("Noise_V_Scale", Float) = 0.2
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
        _NoiseIntensityOnDissolve_U ("NoiseIntensityOnDissolve_U", Float) = 0
        _NoiseIntensityOnDissolve_V ("NoiseIntensityOnDissolve_V", Float) = 0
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
        _NoiseIntensityOnMask_U ("NoiseIntensityOnMask_U", Float) = 0
        _NoiseIntensityOnMask_V ("NoiseIntensityOnMask_V", Float) = 0
        _MaskTexGradientOffset ("MaskTexGradientOffset", Float) = 0
        _MaskTexGradientSoftness ("MaskTexGradientSoftness", Float) = 1
        _CustomLightToggle ("CustomLightToggle", Float) = 0
        _EnableVertexAnime ("EnableVertexAnime", Float) = 0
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
        _UsingDitherAlpha ("UsingDitherAlpha", Float) = 0
        _DitherAlpha ("DitherAlpha", Float) = 1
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
        [HideInInspector] _MotionVectorsZBiasAdjust ("MotionVectorsZBiasAdjust", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull [_Cull]
        Offset [_PolygonOffsetFactor], [_PolygonOffsetUnit]
        Stencil { Ref [_StencilID] Comp [_StencilComp] Pass [_StencilOp] }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #define PARTICLE_GHOST 1
        TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
        TEXTURE2D(_DetailTex); SAMPLER(sampler_DetailTex);
        TEXTURE2D(_Detail2Tex); SAMPLER(sampler_Detail2Tex);
        TEXTURE2D(_DirectionGradientTex); SAMPLER(sampler_DirectionGradientTex);
        TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
        TEXTURE2D(_DissolveTex); SAMPLER(sampler_DissolveTex);
        TEXTURE2D(_MaskTex); SAMPLER(sampler_MaskTex);
        CBUFFER_START(UnityPerMaterial)
            float4 _MainColor;
            float _ColorBrightness;
            float _AlphaBrightness;
            float _VertexColorRGBToggle;
            float _VertexColorAToggle;
            float4 _MainTex_ST, _MainTex_TexelSize;
            float4 _MainTex_MirrorAdapt;
            float _MainTex_SwapUV;
            float _MainTex_FlipU;
            float _MainTex_FlipV;
            float _MainTex_ClampU;
            float _MainTex_ClampV;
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
            float _NoiseIntensityOnBaseTex_U;
            float _NoiseIntensityOnBaseTex_V;
            float _BaseTexSaturation;
            float _BaseTexContrast;
            float4 _BaseColor;
            float4 _BaseTexLerpColorLight;
            float4 _BaseTexLerpColorDark;
            float _BaseTexGradientOffset;
            float _BaseTexGradientSoftness;
            float _DetailToggle;
            float _DetailColorBlendMode;
            float _DetailAlphaBlendMode;
            float4 _DetailTex_ST, _DetailTex_TexelSize;
            float4 _DetailTex_MirrorAdapt;
            float _DetailTex_SwapUV;
            float _DetailTex_FlipU;
            float _DetailTex_FlipV;
            float _DetailTex_ClampU;
            float _DetailTex_ClampV;
            float _DetailTexMipBias;
            float _DetailTexUVSwitch;
            float _DetailTexColorChannelSwitch;
            float _DetailTexColorChannelInvert;
            float _DetailTexAlphaChannelSwitch;
            float _DetailTexAlphaChannelInvert;
            float _DetailTexAlphaBrightness;
            float _DetailTex_Uspeed;
            float _DetailTex_Vspeed;
            float _DetailTexUVRandomToggle;
            float4 _DetailColor;
            float4 _DetailTexLerpColorLight;
            float4 _DetailTexLerpColorDark;
            float _DetailTexGradientOffset;
            float _DetailTexGradientSoftness;
            float _Detail2ColorBlendMode;
            float _Detail2AlphaBlendMode;
            float4 _Detail2Tex_ST, _Detail2Tex_TexelSize;
            float4 _Detail2Tex_MirrorAdapt;
            float _Detail2Tex_SwapUV;
            float _Detail2Tex_FlipU;
            float _Detail2Tex_FlipV;
            float _Detail2Tex_ClampU;
            float _Detail2Tex_ClampV;
            float _Detail2TexMipBias;
            float _Detail2TexUVSwitch;
            float _Detail2TexColorChannelSwitch;
            float _Detail2TexColorChannelInvert;
            float _Detail2TexAlphaChannelSwitch;
            float _Detail2TexAlphaChannelInvert;
            float _Detail2TexAlphaBrightness;
            float _Detail2Tex_Uspeed;
            float _Detail2Tex_Vspeed;
            float _Detail2TexUVRandomToggle;
            float4 _Detail2Color;
            float4 _Detail2TexLerpColorLight;
            float4 _Detail2TexLerpColorDark;
            float _Detail2TexGradientOffset;
            float _Detail2TexGradientSoftness;
            float _DirectionGradientToggle;
            float4 _DirectionGradientTex_ST, _DirectionGradientTex_TexelSize;
            float4 _DirectionGradientTint;
            float _DirectionGradientScale;
            float _DirectionGradientOffset;
            float _DirectionGradientMode;
            float4 _DirectionGradientDir;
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
            float _Noise_U_Scale;
            float _Noise_V_Scale;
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
            float _NoiseIntensityOnDissolve_U;
            float _NoiseIntensityOnDissolve_V;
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
            float _NoiseIntensityOnMask_U;
            float _NoiseIntensityOnMask_V;
            float _MaskTexGradientOffset;
            float _MaskTexGradientSoftness;
            float _CustomLightToggle;
            float _EnableVertexAnime;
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
            float _UsingDitherAlpha;
            float _DitherAlpha;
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
            float _MotionVectorsZBiasAdjust;
        CBUFFER_END
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Modules/ToonDissolve.hlsl"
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
