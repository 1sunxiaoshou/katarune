Shader "miHoYo/Effect/Katarune_Effect_Uber"
{
    Properties
    {
        _BaseTex ("Base Texture", 2D) = "white" {}
        _MainTex ("Fallback Albedo", 2D) = "white" {}
        _MaskTex ("Mask Texture", 2D) = "white" {}
        _NoiseTex ("Noise Texture", 2D) = "gray" {}
        _DissolveTex ("Dissolve Texture", 2D) = "white" {}
        _MatcapTex ("MatCap Texture", 2D) = "black" {}

        _Color ("Tint Color", Color) = (1,1,1,1)
        _BaseChannels ("Color and alpha selectors, inversion flags", Vector) = (4,3,0,0)
        [HDR] _BaseTexLerpColorDark ("Gradient dark", Color) = (0,0,0,1)
        [HDR] _BaseTexLerpColorLight ("Gradient light", Color) = (1,1,1,1)
        _EmissionColor ("Emission Color", Color) = (1,1,1,1)
        _EmissionScaler ("Emission Scale", Float) = 1
        _AlphaScale ("Alpha Scale", Float) = 1
        _AlphaCutoff ("Alpha Cutoff", Range(0, 1)) = 0

        _BaseSpeed ("Base UV Speed (XY) / Mask Speed (ZW)", Vector) = (0,0,0,0)
        _NoiseParams ("Noise Speed (XY) / Strength (Z) / Unused (W)", Vector) = (0,0,0,0)
        _MaskChannel ("Mask Channel (0=R,1=G,2=B,3=A)", Float) = 0

        _DissolveProgress ("Dissolve Progress", Range(0, 1)) = 0
        _DissolveEdgeWidth ("Dissolve Edge Width", Range(0, 0.5)) = 0.05
        _DissolveEdgeColor ("Dissolve Edge Color", Color) = (1,1,1,1)
        _DissolveDirection ("Dissolve Direction Weight", Float) = 0
        _DissolveSpeed ("Dissolve UV Speed (XY) / Channel (Z)", Vector) = (0,0,0,0)
        _DitherAlpha ("Dither Alpha", Range(0, 1)) = 1
        _DynamicEmission ("Dynamic Emission Boost", Float) = 0
        _DynamicEmissionColor ("Dynamic Emission Color", Color) = (1,1,1,1)

        _FresnelColor ("Fresnel Color", Color) = (0,0,0,0)
        _FresnelPower ("Fresnel Power", Float) = 3
        _MatcapIntensity ("MatCap Intensity", Float) = 0

        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 10
        [Enum(UnityEngine.Rendering.BlendOp)] _BlendOp ("Blend Op", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _CullMode ("Cull", Float) = 0
        _ZWrite ("ZWrite", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }

        Pass
        {
            Name "EffectForward"
            Tags { "LightMode"="UniversalForward" }
            Blend [_SrcBlend] [_DstBlend], One OneMinusSrcAlpha
            BlendOp [_BlendOp], Add
            Cull [_CullMode]
            ZWrite [_ZWrite]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex EffectVertex
            #pragma fragment EffectFragment
            #pragma shader_feature_local_fragment _ _EFFECT_MASK
            #pragma shader_feature_local_fragment _ _EFFECT_NOISE
            #pragma shader_feature_local_fragment _ _EFFECT_DISSOLVE
            #pragma shader_feature_local_fragment _ _EFFECT_MATCAP
            #pragma shader_feature_local_fragment _ _EFFECT_FRESNEL
            #include "NativeEffect.hlsl"
            ENDHLSL
        }
    }
}
