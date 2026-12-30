Shader "miHoYo/Avatar/Character_Uber_Transparent"
{
    Properties
    {
        _MainTex ("MainTex", 2D) = "white" {}
        _TextureBiasWhenDithering ("TextureBiasWhenDithering", Float) = -1
        _UsingDitherAlpha ("UsingDitherAlpha", Float) = 0
        _DitherAlpha ("DitherAlpha", Float) = 1
        _MainTexAlphaUse ("MainTexAlphaUse", Float) = 0
        _MainTexAlphaCutoff ("MainTexAlphaCutoff", Float) = 0.5
        _UseCoolShadowColorOrTex ("UseCoolShadowColorOrTex", Float) = 0
        _FirstShadowMultColor ("FirstShadowMultColor", Color) = (0.89999998, 0.69999999, 0.75, 1)
        _CoolShadowMultColor ("CoolShadowMultColor", Color) = (0.89999998, 0.69999999, 0.75, 1)
        _TransparentAlpha ("TransparentAlpha", Float) = 1
        [NoScaleOffset] _LightMapTex ("LightMapTex", 2D) = "gray" {}
        [NoScaleOffset] _BumpMap ("BumpMap", 2D) = "black" {}
        _BumpScale ("BumpScale", Float) = 1
        _UseLightMapColorAO ("UseLightMapColorAO", Float) = 1
        _UseVertexColorAO ("UseVertexColorAO", Float) = 1
        _LightArea ("LightArea", Float) = 0.5
        _ShadowTransitionRange ("ShadowTransitionRange", Float) = 0.0099999998
        _ShadowTransitionSoftness ("ShadowTransitionSoftness", Float) = 0.5
        _UseShadowTransition ("UseShadowTransition", Float) = 0
        _Color ("Color", Color) = (1, 1, 1, 1)
        _Shininess ("Shininess", Float) = 10
        [HDR] _SpecularColor ("SpecularColor", Color) = (1, 1, 1, 1)
        _SpecMulti ("SpecMulti", Float) = 0.1
        _SpecOpacity ("SpecOpacity", Float) = 0
        _ShiningTiling ("ShiningTiling", Float) = 40
        _ShiningSize ("ShiningSize", Float) = 0.050000001
        _ShiningDensity ("ShiningDensity", Float) = 0.30000001
        _ShiningFrequencncy ("ShiningFrequencncy", Float) = 0
        _ShiningIntensity ("ShiningIntensity", Float) = 3
        [HDR] _ShiningColor ("ShiningColor", Color) = (1, 1, 1, 1)
        _ShiningColorBlend ("ShiningColorBlend", Float) = 0
        _ShiningMaxDistance ("ShiningMaxDistance", Float) = 1
        _ShiningFarNearBlend ("ShiningFarNearBlend", Float) = 1
        _ShiningSizeNear ("ShiningSizeNear", Float) = 1
        _ShiningSizeFar ("ShiningSizeFar", Float) = 1
        _ShiningNotUseMask ("ShiningNotUseMask", Float) = 0
        _UseShiningPhaseCenterClamp ("UseShiningPhaseCenterClamp", Float) = 0
        _EmissionColor_MHY ("EmissionColor_MHY", Color) = (1, 1, 1, 1)
        [HDR] _EmissionColor_MHY1 ("EmissionColor_MHY1", Color) = (1, 1, 1, 1)
        _EmissionScaler ("EmissionScaler", Float) = 1
        _EmissionScaler1 ("EmissionScaler1", Float) = 1
        _HitColorFresnelPower ("HitColorFresnelPower", Float) = 1.5
        _ElementRimColor ("ElementRimColor", Color) = (0, 0, 0, 0)
        _HitColor ("HitColor", Color) = (0, 0, 0, 0)
        _HitColorScaler ("HitColorScaler", Float) = 6
        _EnableEmissionBloom ("EnableEmissionBloom", Float) = 0
        [HDR] _EmissionBloomColor ("EmissionBloomColor", Color) = (1, 1, 1, 1)
        _EmissionBloomScale ("EmissionBloomScale", Float) = 1.3
        _DesaturateScale ("DesaturateScale", Float) = 0
        _UseBackFaceUV2 ("UseBackFaceUV2", Float) = 1
        _BackFaceAlphaClipWithUV1 ("BackFaceAlphaClipWithUV1", Float) = 0
        _DummyFixedForNormal ("DummyFixedForNormal", Float) = 0
        _DrawBackFace ("DrawBackFace", Float) = 0
        _BackFaceLighting ("BackFaceLighting", Float) = 0
        _FresnelPower ("FresnelPower", Float) = 5
        _FresnelScale ("FresnelScale", Float) = 1
        _FresnelInvert ("FresnelInvert", Float) = 0
        [HDR] _FresnelColor ("FresnelColor", Color) = (1, 1, 1, 1)
        _FresnelColorAdditive ("FresnelColorAdditive", Float) = 0
        _CullMode ("CullMode", Float) = 2
        _SrcBlendMode ("SrcBlendMode", Float) = 1
        _DstBlendMode ("DstBlendMode", Float) = 0
        _BlendOP ("BlendOP", Float) = 0
        _Zwrite ("Zwrite", Float) = 1
        _Ztest ("Ztest", Float) = 4
        _PolygonOffsetUnit ("PolygonOffsetUnit", Float) = 0
        _PolygonOffsetFactor ("PolygonOffsetFactor", Float) = 0
        _ES_CharacterColorTone ("Cool to warm shadow blend", Range(0,1)) = 1
        _ES_CharacterMainLightBrightness ("Character key light multiplier", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+5" }
        Cull [_CullMode]
        Offset [_PolygonOffsetFactor], [_PolygonOffsetUnit]
        ZTest [_Ztest]

        HLSLINCLUDE
        #define CHARACTER_TRANSPARENT 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
        TEXTURE2D(_LightMapTex); SAMPLER(sampler_LightMapTex);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST, _FirstShadowMultColor, _CoolShadowMultColor;
            float4 _Color, _SpecularColor, _ShiningColor;
            float4 _EmissionColor_MHY, _EmissionColor_MHY1, _ElementRimColor;
            float4 _HitColor, _EmissionBloomColor, _FresnelColor;
            float _TextureBiasWhenDithering, _UsingDitherAlpha, _DitherAlpha;
            float _MainTexAlphaUse, _MainTexAlphaCutoff, _UseCoolShadowColorOrTex;
            float _TransparentAlpha, _BumpScale, _UseLightMapColorAO;
            float _UseVertexColorAO, _LightArea, _ShadowTransitionRange;
            float _ShadowTransitionSoftness, _UseShadowTransition, _Shininess;
            float _SpecMulti, _SpecOpacity, _ShiningTiling;
            float _ShiningSize, _ShiningDensity, _ShiningFrequencncy;
            float _ShiningIntensity, _ShiningColorBlend, _ShiningMaxDistance;
            float _ShiningFarNearBlend, _ShiningSizeNear, _ShiningSizeFar;
            float _ShiningNotUseMask, _UseShiningPhaseCenterClamp, _EmissionScaler;
            float _EmissionScaler1, _HitColorFresnelPower, _HitColorScaler;
            float _EnableEmissionBloom, _EmissionBloomScale, _DesaturateScale;
            float _UseBackFaceUV2, _BackFaceAlphaClipWithUV1, _DummyFixedForNormal;
            float _DrawBackFace, _BackFaceLighting, _FresnelPower;
            float _FresnelScale, _FresnelInvert, _FresnelColorAdditive;
            float _ES_CharacterColorTone, _ES_CharacterMainLightBrightness;
        CBUFFER_END
        #include "Modules/CharacterTransparent.hlsl"
        ENDHLSL

        Pass
        {
            Name "FORWARDTRANSPARENT"
            Tags { "LightMode"="UniversalForward" }
            ZWrite [_Zwrite]
            Blend [_SrcBlendMode] [_DstBlendMode], One OneMinusSrcAlpha
            BlendOp [_BlendOP], Add
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex TransparentVertex
            #pragma fragment TransparentFragment
            #pragma shader_feature_local_fragment _ BUMP_TEXTURELINE_MAP
            #pragma shader_feature_local_fragment _ ENABLE_CHARACTER_SHINING_ON
            #pragma shader_feature_local_fragment _ ENABLE_FRESNEL_ON
            ENDHLSL
        }
        Pass
        {
            Name "TRANSPARENTDEPTH"
            Tags { "LightMode"="KataruneTransparentDepth" }
            ZWrite [_Zwrite]
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex TransparentVertex
            #pragma fragment TransparentDepth
            ENDHLSL
        }
    }
}
