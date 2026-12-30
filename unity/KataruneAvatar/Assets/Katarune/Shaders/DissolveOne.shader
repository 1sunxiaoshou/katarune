Shader "miHoYo/Particles/Dissolve_OneTex"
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
        _LerpColorDark ("LerpColorDark", Color) = (1, 0.93265718, 0.3897059, 0)
        _LerpColorLight ("LerpColorLight", Color) = (1, 0.26896551, 0, 0)
        _LerpAlphaScaler ("LerpAlphaScaler", Float) = 1
        _UseCustom2ColorToggle ("UseCustom2ColorToggle", Float) = 0
        _DissolveRemapToggle ("DissolveRemapToggle", Float) = 0
        _Alpha ("Alpha", Float) = 1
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
        #define DISSOLVE_ONE 1
        TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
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
            float _DissolveRemapToggle;
            float _Alpha;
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
