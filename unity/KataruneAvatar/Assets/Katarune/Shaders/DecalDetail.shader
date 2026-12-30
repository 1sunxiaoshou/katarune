Shader "miHoYo/Particles/Decal_OneTexWithDetail_New"
{
    Properties
    {
        _TurnOnAnnularUV ("TurnOnAnnularUV", Float) = 0
        _MaxClampAngleCos ("MaxClampAngleCos", Float) = 0.5
        _VerticalFadeExp ("VerticalFadeExp", Float) = 5
        _VerticalFadeStart ("VerticalFadeStart", Float) = 0.5
        _ColorBrightness ("ColorBrightness", Float) = 1
        _AlphaBrightness ("AlphaBrightness", Float) = 1
        _BaseColor ("BaseColor", Color) = (1, 1, 1, 0)
        _BaseTex ("BaseTex", 2D) = "black" {}
        _BaseTex_MirrorAdapt ("BaseTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _BaseTex_SwapUV ("BaseTex_SwapUV", Float) = 0
        _BaseTex_FlipU ("BaseTex_FlipU", Float) = 0
        _BaseTex_FlipV ("BaseTex_FlipV", Float) = 0
        _BaseTex_ClampU ("BaseTex_ClampU", Float) = 0
        _BaseTex_ClampV ("BaseTex_ClampV", Float) = 0
        _BaseTexColorChannelSwitch ("BaseTexColorChannelSwitch", Float) = 0
        _BaseTexAlphaChannelSwitch ("BaseTexAlphaChannelSwitch", Float) = 0
        _BaseTex_Uspeed ("BaseTex_Uspeed", Float) = 0
        _BaseTex_Vspeed ("BaseTex_Vspeed", Float) = 0
        _DetailColor ("DetailColor", Color) = (1, 1, 1, 0)
        _DetailTex ("DetailTex", 2D) = "white" {}
        _DetailTex_MirrorAdapt ("DetailTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _DetailTex_SwapUV ("DetailTex_SwapUV", Float) = 0
        _DetailTex_FlipU ("DetailTex_FlipU", Float) = 0
        _DetailTex_FlipV ("DetailTex_FlipV", Float) = 0
        _DetailTex_ClampU ("DetailTex_ClampU", Float) = 0
        _DetailTex_ClampV ("DetailTex_ClampV", Float) = 0
        _DetailTexColorChannelSwitch ("DetailTexColorChannelSwitch", Float) = 0
        _DetailTexAlphaChannelSwitch ("DetailTexAlphaChannelSwitch", Float) = 3
        _DetailTex_Uspeed ("DetailTex_Uspeed", Float) = 0
        _DetailTex_Vspeed ("DetailTex_Vspeed", Float) = 0
        _MaskTex ("MaskTex", 2D) = "white" {}
        _MaskTex_MirrorAdapt ("MaskTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _MaskTex_SwapUV ("MaskTex_SwapUV", Float) = 0
        _MaskTex_FlipU ("MaskTex_FlipU", Float) = 0
        _MaskTex_FlipV ("MaskTex_FlipV", Float) = 0
        _MaskTex_ClampU ("MaskTex_ClampU", Float) = 0
        _MaskTex_ClampV ("MaskTex_ClampV", Float) = 0
        _MaskTexChannelSwitch ("MaskTexChannelSwitch", Float) = 0
        _MaskTex_Uspeed ("MaskTex_Uspeed", Float) = 0
        _MaskTex_Vspeed ("MaskTex_Vspeed", Float) = 0
        _NoiseTexToggleOnDetail ("NoiseTexToggleOnDetail", Float) = 0
        _NoiseTex ("NoiseTex", 2D) = "black" {}
        _NoiseTex_MirrorAdapt ("NoiseTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _NoiseTex_SwapUV ("NoiseTex_SwapUV", Float) = 0
        _NoiseTex_FlipU ("NoiseTex_FlipU", Float) = 0
        _NoiseTex_FlipV ("NoiseTex_FlipV", Float) = 0
        _NoiseTex_ClampU ("NoiseTex_ClampU", Float) = 0
        _NoiseTex_ClampV ("NoiseTex_ClampV", Float) = 0
        _NoiseTexChannelSwitch ("NoiseTexChannelSwitch", Float) = 0
        _NoiseTex_Uspeed ("NoiseTex_Uspeed", Float) = 0.1
        _NoiseTex_Vspeed ("NoiseTex_Vspeed", Float) = 0.1
        _Noise_Brightness ("Noise_Brightness", Float) = 1
        _Noise_Offset ("Noise_Offset", Float) = 0
        _DayColor ("DayColor", Color) = (1, 1, 1, 1)
        _DecalParticleScale ("DecalParticleScale", Float) = 0
        _Ztest ("Ztest", Float) = 7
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
        #define DECAL_DETAIL 1
        TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
        TEXTURE2D(_DetailTex); SAMPLER(sampler_DetailTex);
        TEXTURE2D(_MaskTex); SAMPLER(sampler_MaskTex);
        TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
        CBUFFER_START(UnityPerMaterial)
            float _TurnOnAnnularUV;
            float _MaxClampAngleCos;
            float _VerticalFadeExp;
            float _VerticalFadeStart;
            float _ColorBrightness;
            float _AlphaBrightness;
            float4 _BaseColor;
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
            float4 _DetailColor;
            float4 _DetailTex_ST, _DetailTex_TexelSize;
            float4 _DetailTex_MirrorAdapt;
            float _DetailTex_SwapUV;
            float _DetailTex_FlipU;
            float _DetailTex_FlipV;
            float _DetailTex_ClampU;
            float _DetailTex_ClampV;
            float _DetailTexColorChannelSwitch;
            float _DetailTexAlphaChannelSwitch;
            float _DetailTex_Uspeed;
            float _DetailTex_Vspeed;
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
            float _NoiseTexToggleOnDetail;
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
            float _Noise_Brightness;
            float _Noise_Offset;
            float4 _DayColor;
            float _DecalParticleScale;
            float _Ztest;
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
