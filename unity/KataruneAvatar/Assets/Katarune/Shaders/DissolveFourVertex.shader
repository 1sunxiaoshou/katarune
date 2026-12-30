Shader "miHoYo/Particles/Dissolve_4Texs_VertexAni_New"
{
    Properties
    {
        _MainColor ("MainColor", Color) = (1, 1, 1, 1)
        _ColorBrightness ("ColorBrightness", Float) = 1
        _AlphaBrightness ("AlphaBrightness", Float) = 1
        _AlphaEdgeFade ("AlphaEdgeFade", Float) = 4
        _BaseTex ("BaseTex", 2D) = "white" {}
        _BaseTex_MirrorAdapt ("BaseTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _BaseTex_SwapUV ("BaseTex_SwapUV", Float) = 0
        _BaseTex_FlipU ("BaseTex_FlipU", Float) = 0
        _BaseTex_FlipV ("BaseTex_FlipV", Float) = 0
        _BaseTex_ClampU ("BaseTex_ClampU", Float) = 0
        _BaseTex_ClampV ("BaseTex_ClampV", Float) = 0
        _BaseTexColorChannelSwitch ("BaseTexColorChannelSwitch", Float) = 1
        _BaseTexAlphaChannelSwitch ("BaseTexAlphaChannelSwitch", Float) = 3
        _BaseTex_Uspeed ("BaseTex_Uspeed", Float) = 0
        _BaseTex_Vspeed ("BaseTex_Vspeed", Float) = 0
        _LerpColorDark ("LerpColorDark", Color) = (1, 1, 1, 1)
        _LerpColorLight ("LerpColorLight", Color) = (1, 1, 1, 1)
        _LerpAlphaScaler ("LerpAlphaScaler", Float) = 1
        _UseCustom2ColorToggle ("UseCustom2ColorToggle", Float) = 0
        _DissolveTex ("DissolveTex", 2D) = "white" {}
        _DissolveTex_MirrorAdapt ("DissolveTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _DissolveTex_SwapUV ("DissolveTex_SwapUV", Float) = 0
        _DissolveTex_FlipU ("DissolveTex_FlipU", Float) = 0
        _DissolveTex_FlipV ("DissolveTex_FlipV", Float) = 0
        _DissolveTex_ClampU ("DissolveTex_ClampU", Float) = 0
        _DissolveTex_ClampV ("DissolveTex_ClampV", Float) = 0
        _DissolveTexChannelSwitch ("DissolveTexChannelSwitch", Float) = 0
        _DissolveTex_Uspeed ("DissolveTex_Uspeed", Float) = 0
        _DissolveTex_Vspeed ("DissolveTex_Vspeed", Float) = 0
        _Alpha ("Alpha", Float) = 1
        _DissolveTexUVRandomToggle ("DissolveTexUVRandomToggle", Float) = 0
        _NoiseTexToggle ("NoiseTexToggle", Float) = 0
        _NoiseTexToggleOnBaseTex ("NoiseTexToggleOnBaseTex", Float) = 0
        _NoiseTex ("NoiseTex", 2D) = "white" {}
        _NoiseTex_MirrorAdapt ("NoiseTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _NoiseTex_SwapUV ("NoiseTex_SwapUV", Float) = 0
        _NoiseTex_FlipU ("NoiseTex_FlipU", Float) = 0
        _NoiseTex_FlipV ("NoiseTex_FlipV", Float) = 0
        _NoiseTex_ClampU ("NoiseTex_ClampU", Float) = 0
        _NoiseTex_ClampV ("NoiseTex_ClampV", Float) = 0
        _NoiseTexChannelSwitch ("NoiseTexChannelSwitch", Float) = 0
        _NoiseTex_Uspeed ("NoiseTex_Uspeed", Float) = 0
        _NoiseTex_Vspeed ("NoiseTex_Vspeed", Float) = 0
        _Noise_Offset ("Noise_Offset", Float) = 0.5
        _Noise_Brightness ("Noise_Brightness", Float) = 0.2
        _NoiseTexUVRandomToggle ("NoiseTexUVRandomToggle", Float) = 0
        _MaskTexToggle ("MaskTexToggle", Float) = 0
        _MaskTex ("MaskTex", 2D) = "white" {}
        _MaskTex_MirrorAdapt ("MaskTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _MaskTex_SwapUV ("MaskTex_SwapUV", Float) = 0
        _MaskTex_FlipU ("MaskTex_FlipU", Float) = 0
        _MaskTex_FlipV ("MaskTex_FlipV", Float) = 0
        _MaskTex_ClampU ("MaskTex_ClampU", Float) = 0
        _MaskTex_ClampV ("MaskTex_ClampV", Float) = 0
        _MaskTexChannelSwitch ("MaskTexChannelSwitch", Float) = 0
        _MaskTexUspeed ("MaskTexUspeed", Float) = 0
        _MaskTexVspeed ("MaskTexVspeed", Float) = 0
        _NoiseIntensityOnMaskTex ("NoiseIntensityOnMaskTex", Float) = 0
        _MaskTexGradientOffset ("MaskTexGradientOffset", Float) = 0
        _MaskTexGradientSoftness ("MaskTexGradientSoftness", Float) = 1
        _SOFTPARTICLES ("SOFTPARTICLES", Float) = 0
        _DepthThresh ("DepthThresh", Float) = 1
        _DepthFade ("DepthFade", Float) = 1
        _DistortionTexRG ("DistortionTexRG", 2D) = "white" {}
        _DistortionTexRG_MirrorAdapt ("DistortionTexRG_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _DistortionTexRG_SwapUV ("DistortionTexRG_SwapUV", Float) = 0
        _DistortionTexRG_FlipU ("DistortionTexRG_FlipU", Float) = 0
        _DistortionTexRG_FlipV ("DistortionTexRG_FlipV", Float) = 0
        _DistortionTexRG_ClampU ("DistortionTexRG_ClampU", Float) = 0
        _DistortionTexRG_ClampV ("DistortionTexRG_ClampV", Float) = 0
        _DistortionTexRG_Uspeed ("DistortionTexRG_Uspeed", Float) = 0
        _DistortionTexRG_Vspeed ("DistortionTexRG_Vspeed", Float) = 0
        _DistortionRScaler ("DistortionRScaler", Float) = 2
        _DistortionGScaler ("DistortionGScaler", Float) = 2
        _DistortionMaskTex ("DistortionMaskTex", 2D) = "white" {}
        _DistortionMaskTex_SwapUV ("DistortionMaskTex_SwapUV", Float) = 0
        _DistortionMaskTex_FlipU ("DistortionMaskTex_FlipU", Float) = 0
        _DistortionMaskTex_FlipV ("DistortionMaskTex_FlipV", Float) = 0
        _DistortionMaskTex_ClampU ("DistortionMaskTex_ClampU", Float) = 0
        _DistortionMaskTex_ClampV ("DistortionMaskTex_ClampV", Float) = 0
        _DistortionMaskChannelToggle ("DistortionMaskChannelToggle", Float) = 2
        _DistortionOpacity ("DistortionOpacity", Float) = 0.5
        _VertexAniNoiseTex ("VertexAniNoiseTex", 2D) = "white" {}
        _VertexAniNoiseTex_MirrorAdapt ("VertexAniNoiseTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _VertexAniNoiseTex_SwapUV ("VertexAniNoiseTex_SwapUV", Float) = 0
        _VertexAniNoiseTex_FlipU ("VertexAniNoiseTex_FlipU", Float) = 0
        _VertexAniNoiseTex_FlipV ("VertexAniNoiseTex_FlipV", Float) = 0
        _VertexAniNoiseTex_ClampU ("VertexAniNoiseTex_ClampU", Float) = 0
        _VertexAniNoiseTex_ClampV ("VertexAniNoiseTex_ClampV", Float) = 0
        _VertexAniChannelSwitch ("VertexAniChannelSwitch", Float) = 0
        _VertexAniNoiseMaskTex ("VertexAniNoiseMaskTex", 2D) = "white" {}
        _VertexAniNoiseMaskTex_MirrorAdapt ("VertexAniNoiseMaskTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _VertexAniNoiseMaskTex_SwapUV ("VertexAniNoiseMaskTex_SwapUV", Float) = 0
        _VertexAniNoiseMaskTex_FlipU ("VertexAniNoiseMaskTex_FlipU", Float) = 0
        _VertexAniNoiseMaskTex_FlipV ("VertexAniNoiseMaskTex_FlipV", Float) = 0
        _VertexAniNoiseMaskTex_ClampU ("VertexAniNoiseMaskTex_ClampU", Float) = 0
        _VertexAniNoiseMaskTex_ClampV ("VertexAniNoiseMaskTex_ClampV", Float) = 0
        _VertexAniNoiseMaskUVPannerXY ("VertexAniNoiseMaskUVPannerXY", Vector) = (0, 0, 0, 0)
        _VertexAniNoiseUVPannerXY ("VertexAniNoiseUVPannerXY", Vector) = (0, 0, 0, 0)
        _VertexAniNoiseTexSubtract ("VertexAniNoiseTexSubtract", Float) = 0
        _VertexAniNosieChannelNum ("VertexAniNosieChannelNum", Float) = 1
        _VertexAni_IntensityMultiple ("VertexAni_IntensityMultiple", Float) = 1
        _Noise_VertexAniScale ("Noise_VertexAniScale", Float) = 0
        _Noise_VertexAniOffset ("Noise_VertexAniOffset", Float) = 0
        _DayColor ("DayColor", Color) = (1, 1, 1, 1)
        _MotionVectorsAlphaCutoff ("MotionVectorsAlphaCutoff", Float) = 0.1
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
        _DitherAlpha ("Dither Alpha", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "AllowDistortionVectors"="False" }
        Cull [_Cull]
        Offset [_PolygonOffsetFactor], [_PolygonOffsetUnit]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #define DISSOLVE_VERTEX 1
        TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
        TEXTURE2D(_DissolveTex); SAMPLER(sampler_DissolveTex);
        TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
        TEXTURE2D(_MaskTex); SAMPLER(sampler_MaskTex);
        TEXTURE2D(_DistortionTexRG); SAMPLER(sampler_DistortionTexRG);
        TEXTURE2D(_DistortionMaskTex); SAMPLER(sampler_DistortionMaskTex);
        TEXTURE2D(_VertexAniNoiseTex); SAMPLER(sampler_VertexAniNoiseTex);
        TEXTURE2D(_VertexAniNoiseMaskTex); SAMPLER(sampler_VertexAniNoiseMaskTex);
        CBUFFER_START(UnityPerMaterial)
            float4 _MainColor;
            float _ColorBrightness;
            float _AlphaBrightness;
            float _AlphaEdgeFade;
            float4 _BaseTex_ST, _BaseTex_TexelSize;
            float4 _BaseTex_MirrorAdapt;
            float _BaseTex_SwapUV;
            float _BaseTex_FlipU;
            float _BaseTex_FlipV;
            float _BaseTex_ClampU;
            float _BaseTex_ClampV;
            float _BaseTexColorChannelSwitch;
            float _BaseTexAlphaChannelSwitch;
            float _BaseTex_Uspeed;
            float _BaseTex_Vspeed;
            float4 _LerpColorDark;
            float4 _LerpColorLight;
            float _LerpAlphaScaler;
            float _UseCustom2ColorToggle;
            float4 _DissolveTex_ST, _DissolveTex_TexelSize;
            float4 _DissolveTex_MirrorAdapt;
            float _DissolveTex_SwapUV;
            float _DissolveTex_FlipU;
            float _DissolveTex_FlipV;
            float _DissolveTex_ClampU;
            float _DissolveTex_ClampV;
            float _DissolveTexChannelSwitch;
            float _DissolveTex_Uspeed;
            float _DissolveTex_Vspeed;
            float _Alpha;
            float _DissolveTexUVRandomToggle;
            float _NoiseTexToggle;
            float _NoiseTexToggleOnBaseTex;
            float4 _NoiseTex_ST, _NoiseTex_TexelSize;
            float4 _NoiseTex_MirrorAdapt;
            float _NoiseTex_SwapUV;
            float _NoiseTex_FlipU;
            float _NoiseTex_FlipV;
            float _NoiseTex_ClampU;
            float _NoiseTex_ClampV;
            float _NoiseTexChannelSwitch;
            float _NoiseTex_Uspeed;
            float _NoiseTex_Vspeed;
            float _Noise_Offset;
            float _Noise_Brightness;
            float _NoiseTexUVRandomToggle;
            float _MaskTexToggle;
            float4 _MaskTex_ST, _MaskTex_TexelSize;
            float4 _MaskTex_MirrorAdapt;
            float _MaskTex_SwapUV;
            float _MaskTex_FlipU;
            float _MaskTex_FlipV;
            float _MaskTex_ClampU;
            float _MaskTex_ClampV;
            float _MaskTexChannelSwitch;
            float _MaskTexUspeed;
            float _MaskTexVspeed;
            float _NoiseIntensityOnMaskTex;
            float _MaskTexGradientOffset;
            float _MaskTexGradientSoftness;
            float _SOFTPARTICLES;
            float _DepthThresh;
            float _DepthFade;
            float4 _DistortionTexRG_ST, _DistortionTexRG_TexelSize;
            float4 _DistortionTexRG_MirrorAdapt;
            float _DistortionTexRG_SwapUV;
            float _DistortionTexRG_FlipU;
            float _DistortionTexRG_FlipV;
            float _DistortionTexRG_ClampU;
            float _DistortionTexRG_ClampV;
            float _DistortionTexRG_Uspeed;
            float _DistortionTexRG_Vspeed;
            float _DistortionRScaler;
            float _DistortionGScaler;
            float4 _DistortionMaskTex_ST, _DistortionMaskTex_TexelSize;
            float _DistortionMaskTex_SwapUV;
            float _DistortionMaskTex_FlipU;
            float _DistortionMaskTex_FlipV;
            float _DistortionMaskTex_ClampU;
            float _DistortionMaskTex_ClampV;
            float _DistortionMaskChannelToggle;
            float _DistortionOpacity;
            float4 _VertexAniNoiseTex_ST, _VertexAniNoiseTex_TexelSize;
            float4 _VertexAniNoiseTex_MirrorAdapt;
            float _VertexAniNoiseTex_SwapUV;
            float _VertexAniNoiseTex_FlipU;
            float _VertexAniNoiseTex_FlipV;
            float _VertexAniNoiseTex_ClampU;
            float _VertexAniNoiseTex_ClampV;
            float _VertexAniChannelSwitch;
            float4 _VertexAniNoiseMaskTex_ST, _VertexAniNoiseMaskTex_TexelSize;
            float4 _VertexAniNoiseMaskTex_MirrorAdapt;
            float _VertexAniNoiseMaskTex_SwapUV;
            float _VertexAniNoiseMaskTex_FlipU;
            float _VertexAniNoiseMaskTex_FlipV;
            float _VertexAniNoiseMaskTex_ClampU;
            float _VertexAniNoiseMaskTex_ClampV;
            float4 _VertexAniNoiseMaskUVPannerXY;
            float4 _VertexAniNoiseUVPannerXY;
            float _VertexAniNoiseTexSubtract;
            float _VertexAniNosieChannelNum;
            float _VertexAni_IntensityMultiple;
            float _Noise_VertexAniScale;
            float _Noise_VertexAniOffset;
            float4 _DayColor;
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
            float _EffectedByFog;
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
            Name "DISTORTIONVECTORS"
            Tags { "LightMode"="DistortionVectors" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ParticleVertex
            #pragma fragment DistortionVectors
            #define PARTICLE_DISTORTION 1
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
