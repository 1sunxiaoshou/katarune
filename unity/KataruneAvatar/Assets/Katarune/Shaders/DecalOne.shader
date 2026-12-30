Shader "miHoYo/Particles/Decal_OneTex_New"
{
    Properties
    {
        _TurnOnAnnularUV ("TurnOnAnnularUV", Float) = 0
        _MaxClampAngleCos ("MaxClampAngleCos", Float) = 0.5
        _VerticalFadeExp ("VerticalFadeExp", Float) = 5
        _VerticalFadeStart ("VerticalFadeStart", Float) = 0.5
        _ColorBrightness ("ColorBrightness", Float) = 1
        _AlphaBrightness ("AlphaBrightness", Float) = 1
        _BaseTex ("BaseTex", 2D) = "white" {}
        _BaseTex_SwapUV ("BaseTex_SwapUV", Float) = 0
        _BaseTex_FlipU ("BaseTex_FlipU", Float) = 0
        _BaseTex_FlipV ("BaseTex_FlipV", Float) = 0
        _BaseTex_ClampU ("BaseTex_ClampU", Float) = 0
        _BaseTex_ClampV ("BaseTex_ClampV", Float) = 0
        _BaseTexColorChannelSwitch ("BaseTexColorChannelSwitch", Float) = 0
        _DayColor ("DayColor", Color) = (1, 1, 1, 1)
        _BaseTexAlphaChannelSwitch ("BaseTexAlphaChannelSwitch", Float) = 0
        _Ztest ("Ztest", Float) = 7
        [HideInInspector] _DecalParticleScale ("DecalParticleScale", Float) = 0
        [HideInInspector] _IsSubEmitterDecal ("IsSubEmitterDecal", Float) = 0
        [HideInInspector] _EulerAngleY ("EulerAngleY", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-3" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Front
        ZTest [_Ztest]
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Stencil { Ref 5 ReadMask 5 Comp NotEqual }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
        CBUFFER_START(UnityPerMaterial)
            float _TurnOnAnnularUV;
            float _MaxClampAngleCos;
            float _VerticalFadeExp;
            float _VerticalFadeStart;
            float _ColorBrightness;
            float _AlphaBrightness;
            float4 _BaseTex_ST, _BaseTex_TexelSize;
            float _BaseTex_SwapUV;
            float _BaseTex_FlipU;
            float _BaseTex_FlipV;
            float _BaseTex_ClampU;
            float _BaseTex_ClampV;
            float _BaseTexColorChannelSwitch;
            float4 _DayColor;
            float _BaseTexAlphaChannelSwitch;
            float _Ztest;
            float _DecalParticleScale;
            float _IsSubEmitterDecal;
            float _EulerAngleY;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DecalVertex
            #pragma fragment DecalFragment
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Modules/ParticleDecal.hlsl"
            ENDHLSL
        }
    }
}
