Shader "miHoYo/Particles/UVmove_UVSlant_New"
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
        _BaseTexColorChannelSwitch ("BaseTexColorChannelSwitch", Float) = 0
        _BaseTexAlphaChannelSwitch ("BaseTexAlphaChannelSwitch", Float) = 0
        _BaseTex_USlantPower ("BaseTex_USlantPower", Float) = 1
        _BaseTex_VSlantPower ("BaseTex_VSlantPower", Float) = 0
        _BaseTexURandomToggle ("BaseTexURandomToggle", Float) = 0
        _BaseTexVRandomToggle ("BaseTexVRandomToggle", Float) = 0
        _BaseTex_Uspeed ("BaseTex_Uspeed", Float) = 1
        _BaseTex_Vspeed ("BaseTex_Vspeed", Float) = 1
        _2ColorToggle ("2ColorToggle", Float) = 0
        _LerpColorDark ("LerpColorDark", Color) = (1, 1, 1, 1)
        _LerpColorLight ("LerpColorLight", Color) = (1, 1, 1, 1)
        _Alpha ("Alpha", Float) = 1
        _NoiseTexToggle ("NoiseTexToggle", Float) = 0
        _NoiseTex ("NoiseTex", 2D) = "white" {}
        _NoiseTex_MirrorAdapt ("NoiseTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _NoiseTex_SwapUV ("NoiseTex_SwapUV", Float) = 0
        _NoiseTex_FlipU ("NoiseTex_FlipU", Float) = 0
        _NoiseTex_FlipV ("NoiseTex_FlipV", Float) = 0
        _NoiseTex_ClampU ("NoiseTex_ClampU", Float) = 0
        _NoiseTex_ClampV ("NoiseTex_ClampV", Float) = 0
        _NoiseTexChannelSwitch ("NoiseTexChannelSwitch", Float) = 0
        _NoiseTex_USlantPower ("NoiseTex_USlantPower", Float) = 0
        _NoiseTex_VSlantPower ("NoiseTex_VSlantPower", Float) = 0
        _NoiseTexUVRandomToggle ("NoiseTexUVRandomToggle", Float) = 0
        _NoiseTex_Uspeed ("NoiseTex_Uspeed", Float) = 1
        _NoiseTex_Vspeed ("NoiseTex_Vspeed", Float) = 1
        _Noise_Brightness ("Noise_Brightness", Float) = 1
        _Noise_Offset ("Noise_Offset", Float) = 0
        _MaskTexToggle ("MaskTexToggle", Float) = 0
        _MaskTexBlendModeToggle ("MaskTexBlendModeToggle", Float) = 0
        _MaskTex ("MaskTex", 2D) = "white" {}
        _MaskTex_MirrorAdapt ("MaskTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _MaskTex_SwapUV ("MaskTex_SwapUV", Float) = 0
        _MaskTex_FlipU ("MaskTex_FlipU", Float) = 0
        _MaskTex_FlipV ("MaskTex_FlipV", Float) = 0
        _MaskTex_ClampU ("MaskTex_ClampU", Float) = 0
        _MaskTex_ClampV ("MaskTex_ClampV", Float) = 0
        _MaskTexChannelSwitch ("MaskTexChannelSwitch", Float) = 2
        _MaskTex_Uspeed ("MaskTex_Uspeed", Float) = 0
        _MaskTex_Vspeed ("MaskTex_Vspeed", Float) = 0
        _MaskTexBrightness ("MaskTexBrightness", Float) = 1
        _AlphaSoftedgeToggle ("AlphaSoftedgeToggle", Float) = 0
        _AlphaSoftedgeTwoSideToggle ("AlphaSoftedgeTwoSideToggle", Float) = 0
        _AlphaSoftedgeScale ("AlphaSoftedgeScale", Float) = 1
        _AlphaSoftedgePower ("AlphaSoftedgePower", Float) = 1
        _SOFTPARTICLES ("SOFTPARTICLES", Float) = 0
        _DepthThresh ("DepthThresh", Float) = 1
        _DepthFade ("DepthFade", Float) = 1
        _TimeScale ("TimeScale", Float) = 1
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
        #define UVMOVE_SLANT 1
        TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
        TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
        TEXTURE2D(_MaskTex); SAMPLER(sampler_MaskTex);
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
            float _BaseTexColorChannelSwitch;
            float _BaseTexAlphaChannelSwitch;
            float _BaseTex_USlantPower;
            float _BaseTex_VSlantPower;
            float _BaseTexURandomToggle;
            float _BaseTexVRandomToggle;
            float _BaseTex_Uspeed;
            float _BaseTex_Vspeed;
            float _2ColorToggle;
            float4 _LerpColorDark;
            float4 _LerpColorLight;
            float _Alpha;
            float _NoiseTexToggle;
            float4 _NoiseTex_ST, _NoiseTex_TexelSize;
            float4 _NoiseTex_MirrorAdapt;
            float _NoiseTex_SwapUV;
            float _NoiseTex_FlipU;
            float _NoiseTex_FlipV;
            float _NoiseTex_ClampU;
            float _NoiseTex_ClampV;
            float _NoiseTexChannelSwitch;
            float _NoiseTex_USlantPower;
            float _NoiseTex_VSlantPower;
            float _NoiseTexUVRandomToggle;
            float _NoiseTex_Uspeed;
            float _NoiseTex_Vspeed;
            float _Noise_Brightness;
            float _Noise_Offset;
            float _MaskTexToggle;
            float _MaskTexBlendModeToggle;
            float4 _MaskTex_ST, _MaskTex_TexelSize;
            float4 _MaskTex_MirrorAdapt;
            float _MaskTex_SwapUV;
            float _MaskTex_FlipU;
            float _MaskTex_FlipV;
            float _MaskTex_ClampU;
            float _MaskTex_ClampV;
            float _MaskTexChannelSwitch;
            float _MaskTex_Uspeed;
            float _MaskTex_Vspeed;
            float _MaskTexBrightness;
            float _AlphaSoftedgeToggle;
            float _AlphaSoftedgeTwoSideToggle;
            float _AlphaSoftedgeScale;
            float _AlphaSoftedgePower;
            float _SOFTPARTICLES;
            float _DepthThresh;
            float _DepthFade;
            float _TimeScale;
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
