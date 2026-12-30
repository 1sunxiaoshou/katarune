Shader "miHoYo/Avatar/Character_Uber_TransparentVeilShadow"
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
        _HairShadowExtrusion ("HairShadowExtrusion", Float) = 1
        _HairShadowStencilShift ("HairShadowStencilShift", Vector) = (0, 0, 0, 0)
        _HairShadowVerticalRemap ("HairShadowVerticalRemap", Vector) = (0, 1, 1, 0)
        _HairShadowLightShift ("HairShadowLightShift", Float) = 0.69999999
        _CullMode ("CullMode", Float) = 2
        _SrcBlendMode ("SrcBlendMode", Float) = 1
        _DstBlendMode ("DstBlendMode", Float) = 0
        _BlendOP ("BlendOP", Float) = 0
        _Zwrite ("Zwrite", Float) = 1
        _Ztest ("Ztest", Float) = 4
        _PolygonOffsetUnit ("PolygonOffsetUnit", Float) = 0
        _PolygonOffsetFactor ("PolygonOffsetFactor", Float) = 0
        _ES_CharacterColorTone ("Cool to warm shadow blend", Range(0,1)) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+5" "CharacterMaterialID"="Required" }
        Cull [_CullMode]
        Offset [_PolygonOffsetFactor], [_PolygonOffsetUnit]
        ZTest [_Ztest]

        HLSLINCLUDE
        #define CHARACTER_VEIL_SHADOW 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST, _FirstShadowMultColor, _CoolShadowMultColor;
            float4 _CharacterDissolveV2TexST, _CharacterDissolveV2EdgeColor, _CharacterDirectionDissolveTexST;
            float4 _CharacterDirectionDissolveDir, _CharacterDirectionDissolveEdgeColor, _HairShadowStencilShift;
            float4 _HairShadowVerticalRemap;
            float _TextureBiasWhenDithering, _UsingDitherAlpha, _DitherAlpha;
            float _MainTexAlphaUse, _MainTexAlphaCutoff, _UseCoolShadowColorOrTex;
            float _TransparentAlpha, _CameraFOVSlopeScale, _EnableCameraDirFade;
            float _CameraDirFadeHorizontalMin, _CameraDirFadeHorizontalMax, _CameraDirFadeAlphaMin;
            float _CameraDirFadeAlphaMax, _EnableTransAlphaDistFade, _TransparentAlphaDistanceMin;
            float _TransparentAlphaDistanceMax, _TransparentAlphaDistanceAlphaMin, _TransparentAlphaDistanceAlphaMax;
            float _EnableCharacterDissolveV2, _CharacterDissolveV2TexUVSwitch, _CharacterDissolveV2Tex_Uspeed;
            float _CharacterDissolveV2Tex_Vspeed, _CharacterDissolveV2TexChannelSwitch, _CharacterDissolveV2TexChannelInvert;
            float _CharacterDissolveV2EdgeColorWidth, _CharacterDissolveV2Val, _CharacterDissolveV2EdgeColorFade;
            float _EnableCharacterDirectionDissolve, _CharacterDirectionDissolveUVSwitch, _CharacterDirectionDissolveTex_Uspeed;
            float _CharacterDirectionDissolveTex_Vspeed, _CharacterDirectionDissolveTexChannelSwitch, _CharacterDirectionDissolveMode;
            float _CharacterDirectionDissolveTexWeight, _CharacterDirectionDissolveVal, _CharacterDirectionDissolveEdgeColorWidth;
            float _CharacterDirectionDissolveEdgeColorFade, _CharacterDirectionDissolveEdgeRampToggle, _HairShadowExtrusion;
            float _HairShadowLightShift, _ES_CharacterColorTone;
        CBUFFER_END
        #include "Modules/CharacterTransparent.hlsl"
        ENDHLSL

        Pass
        {
            Name "FORWARDTRANSPARENT"
            Tags { "LightMode"="UniversalForward" }
            ZWrite [_Zwrite]
            // The shadow modulates an existing surface without adding coverage.
            Blend [_SrcBlendMode] [_DstBlendMode], Zero One
            BlendOp [_BlendOP], Add
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex TransparentVertex
            #pragma fragment TransparentFragment
            ENDHLSL
        }
    }
}
