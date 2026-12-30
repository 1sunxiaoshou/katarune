Shader "miHoYo/Particles/UVmove_2Mask_New"
{
    Properties
    {
        _DayColor ("DayColor", Color) = (1, 1, 1, 1)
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
        _BaseTexColorChannelToggle ("BaseTexColorChannelToggle", Float) = 0
        _BaseTexAlphaChannelToggle ("BaseTexAlphaChannelToggle", Float) = 0
        _BaseTexAlphaScaler ("BaseTexAlphaScaler", Float) = 1
        _UmoveRandomToggle ("UmoveRandomToggle", Float) = 0
        _VmoveRandomToggle ("VmoveRandomToggle", Float) = 0
        _BaseTex_Uspeed ("BaseTex_Uspeed", Float) = 1
        _BaseTex_Vspeed ("BaseTex_Vspeed", Float) = 1
        _NoiseTexToggle ("NoiseTexToggle", Float) = 0
        _NoiseTex01 ("NoiseTex01", 2D) = "white" {}
        _NoiseTex01_MirrorAdapt ("NoiseTex01_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _NoiseTex01_SwapUV ("NoiseTex01_SwapUV", Float) = 0
        _NoiseTex01_FlipU ("NoiseTex01_FlipU", Float) = 0
        _NoiseTex01_FlipV ("NoiseTex01_FlipV", Float) = 0
        _NoiseTex01_ClampU ("NoiseTex01_ClampU", Float) = 0
        _NoiseTex01_ClampV ("NoiseTex01_ClampV", Float) = 0
        _NoiseTex01ChannelToggle ("NoiseTex01ChannelToggle", Float) = 0
        _NoiseTex01_Uspeed ("NoiseTex01_Uspeed", Float) = 1
        _Alpha ("Alpha", Float) = 1
        _NoiseTex01_Vspeed ("NoiseTex01_Vspeed", Float) = 1
        _Noise_Brightness ("Noise_Brightness", Float) = 1
        _Noise_Offset ("Noise_Offset", Float) = 0
        _NoiseTex01UVmoveRandomToggle ("NoiseTex01UVmoveRandomToggle", Float) = 0
        _NoiseIntensityOnMask02 ("NoiseIntensityOnMask02", Float) = 0
        _NoiseIntensityOnMask ("NoiseIntensityOnMask", Float) = 0
        _2MaskTexBlendModeToggle ("2MaskTexBlendModeToggle", Float) = 0
        _MaskTexture ("MaskTexture", 2D) = "white" {}
        _MaskTexture_MirrorAdapt ("MaskTexture_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _MaskTexture_SwapUV ("MaskTexture_SwapUV", Float) = 0
        _MaskTexture_FlipU ("MaskTexture_FlipU", Float) = 0
        _MaskTexture_FlipV ("MaskTexture_FlipV", Float) = 0
        _MaskTexture_ClampU ("MaskTexture_ClampU", Float) = 0
        _MaskTexture_ClampV ("MaskTexture_ClampV", Float) = 0
        _MaskTexChannelToggle ("MaskTexChannelToggle", Float) = 0
        _MaskTex_Uspeed ("MaskTex_Uspeed", Float) = 0
        _MaskTex_Vspeed ("MaskTex_Vspeed", Float) = 0
        _MaskTexScaler ("MaskTexScaler", Float) = 1
        _MaskTexture02 ("MaskTexture02", 2D) = "white" {}
        _MaskTexture02_MirrorAdapt ("MaskTexture02_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _MaskTexture02_SwapUV ("MaskTexture02_SwapUV", Float) = 0
        _MaskTexture02_FlipU ("MaskTexture02_FlipU", Float) = 0
        _MaskTexture02_FlipV ("MaskTexture02_FlipV", Float) = 0
        _MaskTexture02_ClampU ("MaskTexture02_ClampU", Float) = 0
        _MaskTexture02_ClampV ("MaskTexture02_ClampV", Float) = 0
        _MaskTex02ChannelToggle ("MaskTex02ChannelToggle", Float) = 1
        _MaskTex02_Uspeed ("MaskTex02_Uspeed", Float) = 0
        _MaskTex02_Vspeed ("MaskTex02_Vspeed", Float) = 0
        _MaskTex02Scaler ("MaskTex02Scaler", Float) = 1
        _MaskTexBlendModeToggle ("MaskTexBlendModeToggle", Float) = 0
        _AlphaSoftedgeToggle ("AlphaSoftedgeToggle", Float) = 0
        _AlphaSoftedgeTwoSideToggle ("AlphaSoftedgeTwoSideToggle", Float) = 0
        _AlphaSoftedgeScale ("AlphaSoftedgeScale", Float) = 1
        _AlphaSoftedgePower ("AlphaSoftedgePower", Float) = 1
        _SOFTPARTICLES ("SOFTPARTICLES", Float) = 0
        _DepthThresh ("DepthThresh", Float) = 1
        _DepthFade ("DepthFade", Float) = 1
        _DepthBrightnessColor ("DepthBrightnessColor", Color) = (1, 1, 1, 1)
        _DepthBrightnessColorScale ("DepthBrightnessColorScale", Float) = 1
        _DepthBrightnessThrshold ("DepthBrightnessThrshold", Float) = 0
        _DepthBrightnessScale ("DepthBrightnessScale", Float) = 1
        _MotionVectorsAlphaCutoff ("MotionVectorsAlphaCutoff", Float) = 0.1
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
        _Cull ("Cull", Float) = 2
        _MHYZBias ("MHYZBias", Float) = 0
        _PolygonOffsetFactor ("PolygonOffsetFactor", Float) = 0
        _PolygonOffsetUnit ("PolygonOffsetUnit", Float) = 0
        _SrcBlendMode ("SrcBlendMode", Float) = 1
        _DstBlendMode ("DstBlendMode", Float) = 0
        _BlendOP ("BlendOP", Float) = 0
        _Zwrite ("Zwrite", Float) = 1
        _Ztest ("Ztest", Float) = 4
        _EffectedByFog ("EffectedByFog", Float) = 0
        _ID ("ID", Float) = 133
        _SComp ("SComp", Float) = 0
        _DitherAlpha ("Dither Alpha", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull [_Cull]
        Offset [_PolygonOffsetFactor], [_PolygonOffsetUnit]
        Stencil { Ref [_ID] Comp [_SComp] }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #define UVMOVE_TWO_MASKS 1
        TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
        TEXTURE2D(_NoiseTex01); SAMPLER(sampler_NoiseTex01);
        TEXTURE2D(_MaskTexture); SAMPLER(sampler_MaskTexture);
        TEXTURE2D(_MaskTexture02); SAMPLER(sampler_MaskTexture02);
        CBUFFER_START(UnityPerMaterial)
            float4 _DayColor;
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
            float _BaseTexColorChannelToggle;
            float _BaseTexAlphaChannelToggle;
            float _BaseTexAlphaScaler;
            float _UmoveRandomToggle;
            float _VmoveRandomToggle;
            float _BaseTex_Uspeed;
            float _BaseTex_Vspeed;
            float _NoiseTexToggle;
            float4 _NoiseTex01_ST, _NoiseTex01_TexelSize;
            float4 _NoiseTex01_MirrorAdapt;
            float _NoiseTex01_SwapUV;
            float _NoiseTex01_FlipU;
            float _NoiseTex01_FlipV;
            float _NoiseTex01_ClampU;
            float _NoiseTex01_ClampV;
            float _NoiseTex01ChannelToggle;
            float _NoiseTex01_Uspeed;
            float _Alpha;
            float _NoiseTex01_Vspeed;
            float _Noise_Brightness;
            float _Noise_Offset;
            float _NoiseTex01UVmoveRandomToggle;
            float _NoiseIntensityOnMask02;
            float _NoiseIntensityOnMask;
            float _2MaskTexBlendModeToggle;
            float4 _MaskTexture_ST, _MaskTexture_TexelSize;
            float4 _MaskTexture_MirrorAdapt;
            float _MaskTexture_SwapUV;
            float _MaskTexture_FlipU;
            float _MaskTexture_FlipV;
            float _MaskTexture_ClampU;
            float _MaskTexture_ClampV;
            float _MaskTexChannelToggle;
            float _MaskTex_Uspeed;
            float _MaskTex_Vspeed;
            float _MaskTexScaler;
            float4 _MaskTexture02_ST, _MaskTexture02_TexelSize;
            float4 _MaskTexture02_MirrorAdapt;
            float _MaskTexture02_SwapUV;
            float _MaskTexture02_FlipU;
            float _MaskTexture02_FlipV;
            float _MaskTexture02_ClampU;
            float _MaskTexture02_ClampV;
            float _MaskTex02ChannelToggle;
            float _MaskTex02_Uspeed;
            float _MaskTex02_Vspeed;
            float _MaskTex02Scaler;
            float _MaskTexBlendModeToggle;
            float _AlphaSoftedgeToggle;
            float _AlphaSoftedgeTwoSideToggle;
            float _AlphaSoftedgeScale;
            float _AlphaSoftedgePower;
            float _SOFTPARTICLES;
            float _DepthThresh;
            float _DepthFade;
            float4 _DepthBrightnessColor;
            float _DepthBrightnessColorScale;
            float _DepthBrightnessThrshold;
            float _DepthBrightnessScale;
            float _MotionVectorsAlphaCutoff;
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
            float _Cull;
            float _MHYZBias;
            float _PolygonOffsetFactor;
            float _PolygonOffsetUnit;
            float _SrcBlendMode;
            float _DstBlendMode;
            float _BlendOP;
            float _Zwrite;
            float _Ztest;
            float _EffectedByFog;
            float _ID;
            float _SComp;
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
