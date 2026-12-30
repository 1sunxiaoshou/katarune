Shader "miHoYo/Particles/Pixelate/Dissolve_4Texs_Pixelate"
{
    Properties
    {
        _MainColor ("MainColor", Color) = (1, 1, 1, 1)
        _ColorBrightness ("ColorBrightness", Float) = 1
        _AlphaBrightness ("AlphaBrightness", Float) = 1
        _AlphaEdgeFade ("AlphaEdgeFade", Float) = 4
        _GlobalUVSpeedScale ("GlobalUVSpeedScale", Float) = 1
        _Alpha ("Alpha", Float) = 1
        _BaseTex ("BaseTex", 2D) = "white" {}
        _BaseTexUVSwitch ("BaseTexUVSwitch", Float) = 0
        _BaseTexPolarUVToggle ("BaseTexPolarUVToggle", Float) = 0
        _BaseTexUVPixelToggle ("BaseTexUVPixelToggle", Float) = 0
        _BaseTexUVPixelScale ("BaseTexUVPixelScale", Vector) = (20, 20, 0, 0)
        _BaseTexColorChannelSwitch ("BaseTexColorChannelSwitch", Float) = 0
        _BaseTexAlphaChannelSwitch ("BaseTexAlphaChannelSwitch", Float) = 0
        _BaseTex_Uspeed ("BaseTex_Uspeed", Float) = 0
        _BaseTex_Vspeed ("BaseTex_Vspeed", Float) = 0
        _BaseTexSpeedPixelToggle ("BaseTexSpeedPixelToggle", Float) = 0
        _BaseTexSpeedPixelScale ("BaseTexSpeedPixelScale", Vector) = (20, 20, 0, 0)
        _BaseTexUVRandomToggle ("BaseTexUVRandomToggle", Float) = 0
        _LerpColorDark ("LerpColorDark", Color) = (1, 1, 1, 1)
        _LerpColorLight ("LerpColorLight", Color) = (1, 1, 1, 1)
        _UseRamp ("UseRamp", Float) = 0
        _RampTex ("RampTex", 2D) = "white" {}
        [HDR] _RampTintColor ("RampTintColor", Color) = (1, 1, 1, 1)
        _LerpAlphaScaler ("LerpAlphaScaler", Float) = 1
        _UseCustom2ColorToggle ("UseCustom2ColorToggle", Float) = 0
        _DetailTexToggle ("DetailTexToggle", Float) = 0
        _DetailTexColorBlendMode ("DetailTexColorBlendMode", Float) = 0
        _DetailTex ("DetailTex", 2D) = "white" {}
        _DetailTexUVSwitch ("DetailTexUVSwitch", Float) = 0
        _DetailTexPolarUVToggle ("DetailTexPolarUVToggle", Float) = 0
        _DetailTexUVPixelToggle ("DetailTexUVPixelToggle", Float) = 0
        _DetailTexUVPixelScale ("DetailTexUVPixelScale", Vector) = (20, 20, 0, 0)
        _DetailTexColorChannelSwitch ("DetailTexColorChannelSwitch", Float) = 0
        _DetailTexAlphaChannelSwitch ("DetailTexAlphaChannelSwitch", Float) = 0
        _DetailTex_Uspeed ("DetailTex_Uspeed", Float) = 0
        _DetailTex_Vspeed ("DetailTex_Vspeed", Float) = 0
        _DetailTexSpeedPixelToggle ("DetailTexSpeedPixelToggle", Float) = 0
        _DetailTexSpeedPixelScale ("DetailTexSpeedPixelScale", Vector) = (20, 20, 0, 0)
        [HDR] _DetailTexLerpColorDark ("DetailTexLerpColorDark", Color) = (0, 0, 0, 1)
        [HDR] _DetailTexLerpColorLight ("DetailTexLerpColorLight", Color) = (1, 1, 1, 1)
        _DetailTexLerpScaler ("DetailTexLerpScaler", Float) = 1
        _UseDetailCustom2ColorToggle ("UseDetailCustom2ColorToggle", Float) = 0
        _DissolveTex ("DissolveTex", 2D) = "white" {}
        _DissolveTexUVSwitch ("DissolveTexUVSwitch", Float) = 0
        _DissolveTexPolarUVToggle ("DissolveTexPolarUVToggle", Float) = 0
        _DissolveTexUVPixelToggle ("DissolveTexUVPixelToggle", Float) = 0
        _DissolveTexUVPixelScale ("DissolveTexUVPixelScale", Vector) = (20, 20, 0, 0)
        _DissolveTexChannelSwitch ("DissolveTexChannelSwitch", Float) = 0
        _DissolveTex_Uspeed ("DissolveTex_Uspeed", Float) = 0
        _DissolveTex_Vspeed ("DissolveTex_Vspeed", Float) = 0
        _DissolveTexSpeedPixelToggle ("DissolveTexSpeedPixelToggle", Float) = 0
        _DissolveTexSpeedPixelScale ("DissolveTexSpeedPixelScale", Vector) = (20, 20, 0, 0)
        _DissolveTexUVRandomToggle ("DissolveTexUVRandomToggle", Float) = 0
        _DissolveEdgeToggle ("DissolveEdgeToggle", Float) = 0
        _DissolveValue ("DissolveValue", Float) = 1
        _DissolveEdgeWidth ("DissolveEdgeWidth", Float) = 0.1
        [HDR] _DissolveEdgeCol ("DissolveEdgeCol", Color) = (1, 1, 1, 1)
        _MaskTexToggle ("MaskTexToggle", Float) = 0
        _MaskTex ("MaskTex", 2D) = "white" {}
        _MaskTexUVSwitch ("MaskTexUVSwitch", Float) = 0
        _MaskTexPolarUVToggle ("MaskTexPolarUVToggle", Float) = 0
        _MaskTexUVPixelToggle ("MaskTexUVPixelToggle", Float) = 0
        _MaskTexUVPixelScale ("MaskTexUVPixelScale", Vector) = (20, 20, 0, 0)
        _MaskTexChannelSwitch ("MaskTexChannelSwitch", Float) = 0
        _MaskTex_Uspeed ("MaskTex_Uspeed", Float) = 0
        _MaskTex_Vspeed ("MaskTex_Vspeed", Float) = 0
        _LightToggle ("LightToggle", Float) = 0
        [HDR] _DiffuseLightColor ("DiffuseLightColor", Color) = (1, 1, 1, 1)
        [HDR] _DiffuseDrakColor ("DiffuseDrakColor", Color) = (0.5, 0.5, 0.5, 1)
        _AlphaEdgeFadeToggle ("AlphaEdgeFadeToggle", Float) = 0
        _AlphaEdgeFadeInvertToggle ("AlphaEdgeFadeInvertToggle", Float) = 0
        _AlphaEdgeFadeScale ("AlphaEdgeFadeScale", Float) = 1
        _AlphaEdgeFadePower ("AlphaEdgeFadePower", Float) = 1
        _SOFTPARTICLES ("SOFTPARTICLES", Float) = 0
        _DepthThresh ("DepthThresh", Float) = 1
        _DepthFade ("DepthFade", Float) = 1
        _DayColor ("DayColor", Color) = (1, 1, 1, 1)
        _Cull ("Cull", Float) = 2
        _MHYZBias ("MHYZBias", Float) = 0
        _PolygonOffsetUnit ("PolygonOffsetUnit", Float) = 0
        _PolygonOffsetFactor ("PolygonOffsetFactor", Float) = 0
        _SrcBlendMode ("SrcBlendMode", Float) = 1
        _DstBlendMode ("DstBlendMode", Float) = 0
        _BlendOP ("BlendOP", Float) = 0
        _Zwrite ("Zwrite", Float) = 1
        _Ztest ("Ztest", Float) = 4
        _EffectedByFog ("EffectedByFog", Float) = 0
        _DitherAlpha ("Dither Alpha", Range(0, 1)) = 1
        [HideInInspector] _BaseTex_FlipU ("BaseTex_FlipU", Float) = 0
        [HideInInspector] _BaseTex_FlipV ("BaseTex_FlipV", Float) = 0
        [HideInInspector] _BaseTex_ClampU ("BaseTex_ClampU", Float) = 0
        [HideInInspector] _BaseTex_ClampV ("BaseTex_ClampV", Float) = 0
        [HideInInspector] _BaseTex_SwapUV ("BaseTex_SwapUV", Float) = 0
        [HideInInspector] _DissolveTex_FlipU ("DissolveTex_FlipU", Float) = 0
        [HideInInspector] _DissolveTex_FlipV ("DissolveTex_FlipV", Float) = 0
        [HideInInspector] _DissolveTex_ClampU ("DissolveTex_ClampU", Float) = 0
        [HideInInspector] _DissolveTex_ClampV ("DissolveTex_ClampV", Float) = 0
        [HideInInspector] _DissolveTex_SwapUV ("DissolveTex_SwapUV", Float) = 0
        [HideInInspector] _DetailTex_FlipU ("DetailTex_FlipU", Float) = 0
        [HideInInspector] _DetailTex_FlipV ("DetailTex_FlipV", Float) = 0
        [HideInInspector] _DetailTex_ClampU ("DetailTex_ClampU", Float) = 0
        [HideInInspector] _DetailTex_ClampV ("DetailTex_ClampV", Float) = 0
        [HideInInspector] _DetailTex_SwapUV ("DetailTex_SwapUV", Float) = 0
        [HideInInspector] _MaskTex_FlipU ("MaskTex_FlipU", Float) = 0
        [HideInInspector] _MaskTex_FlipV ("MaskTex_FlipV", Float) = 0
        [HideInInspector] _MaskTex_ClampU ("MaskTex_ClampU", Float) = 0
        [HideInInspector] _MaskTex_ClampV ("MaskTex_ClampV", Float) = 0
        [HideInInspector] _MaskTex_SwapUV ("MaskTex_SwapUV", Float) = 0
        [HideInInspector] _MotionVectorsAlphaCutoff ("MotionVectorsAlphaCutoff", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull [_Cull]
        Offset [_PolygonOffsetFactor], [_PolygonOffsetUnit]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #define DISSOLVE_PIXELATE 1
        TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
        TEXTURE2D(_RampTex); SAMPLER(sampler_RampTex);
        TEXTURE2D(_DetailTex); SAMPLER(sampler_DetailTex);
        TEXTURE2D(_DissolveTex); SAMPLER(sampler_DissolveTex);
        TEXTURE2D(_MaskTex); SAMPLER(sampler_MaskTex);
        CBUFFER_START(UnityPerMaterial)
            float4 _MainColor;
            float _ColorBrightness;
            float _AlphaBrightness;
            float _AlphaEdgeFade;
            float _GlobalUVSpeedScale;
            float _Alpha;
            float4 _BaseTex_ST, _BaseTex_TexelSize;
            float _BaseTexUVSwitch;
            float _BaseTexPolarUVToggle;
            float _BaseTexUVPixelToggle;
            float4 _BaseTexUVPixelScale;
            float _BaseTexColorChannelSwitch;
            float _BaseTexAlphaChannelSwitch;
            float _BaseTex_Uspeed;
            float _BaseTex_Vspeed;
            float _BaseTexSpeedPixelToggle;
            float4 _BaseTexSpeedPixelScale;
            float _BaseTexUVRandomToggle;
            float4 _LerpColorDark;
            float4 _LerpColorLight;
            float _UseRamp;
            float4 _RampTex_ST, _RampTex_TexelSize;
            float4 _RampTintColor;
            float _LerpAlphaScaler;
            float _UseCustom2ColorToggle;
            float _DetailTexToggle;
            float _DetailTexColorBlendMode;
            float4 _DetailTex_ST, _DetailTex_TexelSize;
            float _DetailTexUVSwitch;
            float _DetailTexPolarUVToggle;
            float _DetailTexUVPixelToggle;
            float4 _DetailTexUVPixelScale;
            float _DetailTexColorChannelSwitch;
            float _DetailTexAlphaChannelSwitch;
            float _DetailTex_Uspeed;
            float _DetailTex_Vspeed;
            float _DetailTexSpeedPixelToggle;
            float4 _DetailTexSpeedPixelScale;
            float4 _DetailTexLerpColorDark;
            float4 _DetailTexLerpColorLight;
            float _DetailTexLerpScaler;
            float _UseDetailCustom2ColorToggle;
            float4 _DissolveTex_ST, _DissolveTex_TexelSize;
            float _DissolveTexUVSwitch;
            float _DissolveTexPolarUVToggle;
            float _DissolveTexUVPixelToggle;
            float4 _DissolveTexUVPixelScale;
            float _DissolveTexChannelSwitch;
            float _DissolveTex_Uspeed;
            float _DissolveTex_Vspeed;
            float _DissolveTexSpeedPixelToggle;
            float4 _DissolveTexSpeedPixelScale;
            float _DissolveTexUVRandomToggle;
            float _DissolveEdgeToggle;
            float _DissolveValue;
            float _DissolveEdgeWidth;
            float4 _DissolveEdgeCol;
            float _MaskTexToggle;
            float4 _MaskTex_ST, _MaskTex_TexelSize;
            float _MaskTexUVSwitch;
            float _MaskTexPolarUVToggle;
            float _MaskTexUVPixelToggle;
            float4 _MaskTexUVPixelScale;
            float _MaskTexChannelSwitch;
            float _MaskTex_Uspeed;
            float _MaskTex_Vspeed;
            float _LightToggle;
            float4 _DiffuseLightColor;
            float4 _DiffuseDrakColor;
            float _AlphaEdgeFadeToggle;
            float _AlphaEdgeFadeInvertToggle;
            float _AlphaEdgeFadeScale;
            float _AlphaEdgeFadePower;
            float _SOFTPARTICLES;
            float _DepthThresh;
            float _DepthFade;
            float4 _DayColor;
            float _Cull;
            float _MHYZBias;
            float _PolygonOffsetUnit;
            float _PolygonOffsetFactor;
            float _SrcBlendMode;
            float _DstBlendMode;
            float _BlendOP;
            float _Zwrite;
            float _Ztest;
            float _EffectedByFog;
            float _DitherAlpha;
            float _BaseTex_FlipU;
            float _BaseTex_FlipV;
            float _BaseTex_ClampU;
            float _BaseTex_ClampV;
            float _BaseTex_SwapUV;
            float _DissolveTex_FlipU;
            float _DissolveTex_FlipV;
            float _DissolveTex_ClampU;
            float _DissolveTex_ClampV;
            float _DissolveTex_SwapUV;
            float _DetailTex_FlipU;
            float _DetailTex_FlipV;
            float _DetailTex_ClampU;
            float _DetailTex_ClampV;
            float _DetailTex_SwapUV;
            float _MaskTex_FlipU;
            float _MaskTex_FlipV;
            float _MaskTex_ClampU;
            float _MaskTex_ClampV;
            float _MaskTex_SwapUV;
            float _MotionVectorsAlphaCutoff;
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
            #pragma vertex ParticleVertex
            #pragma fragment ParticleFragment
            #pragma multi_compile_fog
            #include "Modules/ParticleLayers.hlsl"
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
            #pragma vertex ParticleVertex
            #pragma fragment ParticleFragment
            #define PARTICLE_MOTION 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"
            #include "Modules/ParticleLayers.hlsl"
            ENDHLSL
        }
    }
}
