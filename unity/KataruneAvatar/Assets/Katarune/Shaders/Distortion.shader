Shader "miHoYo/Particles/Distortion_New"
{
    Properties
    {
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
        _DistortionMask ("DistortionMask", 2D) = "white" {}
        _DistortionMask_SwapUV ("DistortionMask_SwapUV", Float) = 0
        _DistortionMask_FlipU ("DistortionMask_FlipU", Float) = 0
        _DistortionMask_FlipV ("DistortionMask_FlipV", Float) = 0
        _DistortionMask_ClampU ("DistortionMask_ClampU", Float) = 0
        _DistortionMask_ClampV ("DistortionMask_ClampV", Float) = 0
        _DistortionMaskChannelToggle ("DistortionMaskChannelToggle", Float) = 2
        _DistortionOpacity ("DistortionOpacity", Float) = 0.5
        _Alpha ("Alpha", Float) = 1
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
        #define DISTORTION_NEW 1
        TEXTURE2D(_DistortionTexRG); SAMPLER(sampler_DistortionTexRG);
        TEXTURE2D(_DistortionMask); SAMPLER(sampler_DistortionMask);
        CBUFFER_START(UnityPerMaterial)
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
            float4 _DistortionMask_ST, _DistortionMask_TexelSize;
            float _DistortionMask_SwapUV;
            float _DistortionMask_FlipU;
            float _DistortionMask_FlipV;
            float _DistortionMask_ClampU;
            float _DistortionMask_ClampV;
            float _DistortionMaskChannelToggle;
            float _DistortionOpacity;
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
