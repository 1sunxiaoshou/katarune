Shader "miHoYo/Particles/OneChannel_New"
{
    Properties
    {
        _MainColor ("MainColor", Color) = (0.50196081, 0.50196081, 0.50196081, 0.50196081)
        _ColorBrightness ("ColorBrightness", Float) = 1
        _AlphaBrightness ("AlphaBrightness", Float) = 1
        _BaseTex ("BaseTex", 2D) = "white" {}
        _BaseTex_SwapUV ("BaseTex_SwapUV", Float) = 0
        _BaseTex_FlipU ("BaseTex_FlipU", Float) = 0
        _BaseTex_FlipV ("BaseTex_FlipV", Float) = 0
        _BaseTex_ClampU ("BaseTex_ClampU", Float) = 0
        _BaseTex_ClampV ("BaseTex_ClampV", Float) = 0
        _BaseTexAlphaChannelSwitch ("BaseTexAlphaChannelSwitch", Float) = 0
        _UseCustom2ColorToggle ("UseCustom2ColorToggle", Float) = 0
        _BaseTexColorChannelSwitch ("BaseTexColorChannelSwitch", Float) = 1
        _SOFTPARTICLES ("SOFTPARTICLES", Float) = 0
        _DepthThresh ("DepthThresh", Float) = 1
        _DepthFade ("DepthFade", Float) = 1
        _DayColor ("DayColor", Color) = (1, 1, 1, 1)
        _Alpha ("Alpha", Float) = 1
        _UseLightProbe ("UseLightProbe", Float) = 0
        _LightProbeLerp ("LightProbeLerp", Float) = 0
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
        _ID ("ID", Float) = 0
        _SComp ("SComp", Float) = 0
        _SOp ("SOp", Float) = 0
        _DitherAlpha ("Dither Alpha", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull [_Cull]
        Offset [_PolygonOffsetFactor], [_PolygonOffsetUnit]
        Stencil { Ref [_ID] Comp [_SComp] Pass [_SOp] }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #define ONE_CHANNEL 1
        TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
        CBUFFER_START(UnityPerMaterial)
            float4 _MainColor;
            float _ColorBrightness;
            float _AlphaBrightness;
            float4 _BaseTex_ST, _BaseTex_TexelSize;
            float _BaseTex_SwapUV;
            float _BaseTex_FlipU;
            float _BaseTex_FlipV;
            float _BaseTex_ClampU;
            float _BaseTex_ClampV;
            float _BaseTexAlphaChannelSwitch;
            float _UseCustom2ColorToggle;
            float _BaseTexColorChannelSwitch;
            float _SOFTPARTICLES;
            float _DepthThresh;
            float _DepthFade;
            float4 _DayColor;
            float _Alpha;
            float _UseLightProbe;
            float _LightProbeLerp;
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
            float _SOp;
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
