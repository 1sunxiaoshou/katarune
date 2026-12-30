Shader "miHoYo/Avatar/Character_Uber_TransparentVeil"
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
        _CameraFOVSlopeScale ("CameraFOVSlopeScale", Float) = 1
        _EnableCameraDirFade ("EnableCameraDirFade", Float) = 0
        _CameraDirFadeHorizontalMin ("CameraDirFadeHorizontalMin", Float) = 0
        _CameraDirFadeHorizontalMax ("CameraDirFadeHorizontalMax", Float) = 1
        _CameraDirFadeAlphaMin ("CameraDirFadeAlphaMin", Float) = 0
        _CameraDirFadeAlphaMax ("CameraDirFadeAlphaMax", Float) = 1
        _EnableTransAlphaDistFade ("EnableTransAlphaDistFade", Float) = 0
        _TransparentAlphaDistanceMin ("TransparentAlphaDistanceMin", Float) = 1
        _TransparentAlphaDistanceMax ("TransparentAlphaDistanceMax", Float) = 5
        _TransparentAlphaDistanceAlphaMin ("TransparentAlphaDistanceAlphaMin", Float) = 0.60000002
        _TransparentAlphaDistanceAlphaMax ("TransparentAlphaDistanceAlphaMax", Float) = 0
        [NoScaleOffset] _CharacterDissolveV2Tex ("CharacterDissolveV2Tex", 2D) = "white" {}
        [NoScaleOffset] _CharacterDissolveV2EdgeColorRampTex ("CharacterDissolveV2EdgeColorRampTex", 2D) = "white" {}
        [NoScaleOffset] _CharacterDirectionDissolveTex ("CharacterDirectionDissolveTex", 2D) = "white" {}
        [NoScaleOffset] _CharacterDirectionDissolveEdgeRamp ("CharacterDirectionDissolveEdgeRamp", 2D) = "white" {}
        _EnableCharacterDissolveV2 ("EnableCharacterDissolveV2", Float) = 0
        _CharacterDissolveV2TexUVSwitch ("CharacterDissolveV2TexUVSwitch", Float) = 0
        _CharacterDissolveV2TexST ("CharacterDissolveV2TexST", Vector) = (1, 1, 1, 1)
        _CharacterDissolveV2Tex_Uspeed ("CharacterDissolveV2Tex_Uspeed", Float) = 0
        _CharacterDissolveV2Tex_Vspeed ("CharacterDissolveV2Tex_Vspeed", Float) = 0
        _CharacterDissolveV2TexChannelSwitch ("CharacterDissolveV2TexChannelSwitch", Float) = 0
        _CharacterDissolveV2TexChannelInvert ("CharacterDissolveV2TexChannelInvert", Float) = 0
        _CharacterDissolveV2EdgeColorWidth ("CharacterDissolveV2EdgeColorWidth", Float) = 0
        _CharacterDissolveV2Val ("CharacterDissolveV2Val", Float) = 0
        _CharacterDissolveV2EdgeColorFade ("CharacterDissolveV2EdgeColorFade", Float) = 0.000099999997
        [HDR] _CharacterDissolveV2EdgeColor ("CharacterDissolveV2EdgeColor", Color) = (1, 1, 1, 1)
        _EnableCharacterDirectionDissolve ("EnableCharacterDirectionDissolve", Float) = 0
        _CharacterDirectionDissolveUVSwitch ("CharacterDirectionDissolveUVSwitch", Float) = 0
        _CharacterDirectionDissolveTexST ("CharacterDirectionDissolveTexST", Vector) = (1, 1, 0, 0)
        _CharacterDirectionDissolveTex_Uspeed ("CharacterDirectionDissolveTex_Uspeed", Float) = 0
        _CharacterDirectionDissolveTex_Vspeed ("CharacterDirectionDissolveTex_Vspeed", Float) = 0
        _CharacterDirectionDissolveTexChannelSwitch ("CharacterDirectionDissolveTexChannelSwitch", Float) = 0
        _CharacterDirectionDissolveDir ("CharacterDirectionDissolveDir", Vector) = (1, 0, 0, 0)
        _CharacterDirectionDissolveMode ("CharacterDirectionDissolveMode", Float) = 0
        _CharacterDirectionDissolveTexWeight ("CharacterDirectionDissolveTexWeight", Float) = 0.5
        _CharacterDirectionDissolveVal ("CharacterDirectionDissolveVal", Float) = -2
        _CharacterDirectionDissolveEdgeColorWidth ("CharacterDirectionDissolveEdgeColorWidth", Float) = 0.000099999997
        _CharacterDirectionDissolveEdgeColorFade ("CharacterDirectionDissolveEdgeColorFade", Float) = 0.000099999997
        [HDR] _CharacterDirectionDissolveEdgeColor ("CharacterDirectionDissolveEdgeColor", Color) = (1, 1, 1, 1)
        _CharacterDirectionDissolveEdgeRampToggle ("CharacterDirectionDissolveEdgeRampToggle", Float) = 0
        _EyeTransAlpha ("EyeTransAlpha", Float) = 0.5
        _EnableEyeTransDistFade ("EnableEyeTransDistFade", Float) = 0
        _EyeTransDistanceMin ("EyeTransDistanceMin", Float) = 1
        _EyeTransDistanceMax ("EyeTransDistanceMax", Float) = 5
        _EyeTransDistanceAlphaMin ("EyeTransDistanceAlphaMin", Float) = 0.60000002
        _EyeTransDistanceAlphaMax ("EyeTransDistanceAlphaMax", Float) = 0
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
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+5" "CharacterMaterialID"="Required" }
        Cull [_CullMode]
        Offset [_PolygonOffsetFactor], [_PolygonOffsetUnit]
        ZTest [_Ztest]

        HLSLINCLUDE
        #define CHARACTER_TRANSPARENT_VEIL 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
        TEXTURE2D(_LightMapTex); SAMPLER(sampler_LightMapTex);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST, _FirstShadowMultColor, _CoolShadowMultColor;
            float4 _Color, _SpecularColor, _ShiningColor;
            float4 _EmissionColor_MHY, _EmissionColor_MHY1, _ElementRimColor;
            float4 _HitColor, _EmissionBloomColor, _CharacterDissolveV2TexST;
            float4 _CharacterDissolveV2EdgeColor, _CharacterDirectionDissolveTexST, _CharacterDirectionDissolveDir;
            float4 _CharacterDirectionDissolveEdgeColor;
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
            float _CameraFOVSlopeScale, _EnableCameraDirFade, _CameraDirFadeHorizontalMin;
            float _CameraDirFadeHorizontalMax, _CameraDirFadeAlphaMin, _CameraDirFadeAlphaMax;
            float _EnableTransAlphaDistFade, _TransparentAlphaDistanceMin, _TransparentAlphaDistanceMax;
            float _TransparentAlphaDistanceAlphaMin, _TransparentAlphaDistanceAlphaMax, _EnableCharacterDissolveV2;
            float _CharacterDissolveV2TexUVSwitch, _CharacterDissolveV2Tex_Uspeed, _CharacterDissolveV2Tex_Vspeed;
            float _CharacterDissolveV2TexChannelSwitch, _CharacterDissolveV2TexChannelInvert, _CharacterDissolveV2EdgeColorWidth;
            float _CharacterDissolveV2Val, _CharacterDissolveV2EdgeColorFade, _EnableCharacterDirectionDissolve;
            float _CharacterDirectionDissolveUVSwitch, _CharacterDirectionDissolveTex_Uspeed, _CharacterDirectionDissolveTex_Vspeed;
            float _CharacterDirectionDissolveTexChannelSwitch, _CharacterDirectionDissolveMode, _CharacterDirectionDissolveTexWeight;
            float _CharacterDirectionDissolveVal, _CharacterDirectionDissolveEdgeColorWidth, _CharacterDirectionDissolveEdgeColorFade;
            float _CharacterDirectionDissolveEdgeRampToggle, _EyeTransAlpha, _EnableEyeTransDistFade;
            float _EyeTransDistanceMin, _EyeTransDistanceMax, _EyeTransDistanceAlphaMin;
            float _EyeTransDistanceAlphaMax, _ES_CharacterColorTone, _ES_CharacterMainLightBrightness;
        CBUFFER_END
        #include "Modules/CharacterTransparent.hlsl"
        ENDHLSL

        Pass
        {
            Name "FORWARDTRANSPARENTOUTEYE"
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
            ENDHLSL
        }
        Pass
        {
            Name "TRANSPARENTDEPTH"
            Tags { "LightMode"="KataruneTransparentDepth" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex TransparentVertex
            #pragma fragment TransparentDepth
            ENDHLSL
        }
    }
}
