Shader "miHoYo/Character/Character_Base_Uber"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Albedo", 2D) = "white" {}
        [NoScaleOffset] _LightMapTex ("Material masks", 2D) = "gray" {}
        [NoScaleOffset] _BumpMap ("Tangent normals RG", 2D) = "gray" {}
        [NoScaleOffset] _PackedShadowRampTex ("Shadow bands", 2D) = "white" {}
        [NoScaleOffset] _MTMap ("Metal reflection", 2D) = "gray" {}
        [NoScaleOffset] _MTSpecularRamp ("Metal highlights", 2D) = "black" {}
        [NoScaleOffset] _FaceSdfMap ("Face SDF", 2D) = "white" {}
        _CullMode ("Cull", Float) = 2
        _UseBackFaceUV2 ("Back faces use UV2", Float) = 0
        _BumpScale ("Normal strength", Float) = 0.5
        _UseLightMapColorAO ("Use occlusion mask", Float) = 1
        _UseVertexColorAO ("Use vertex occlusion", Float) = 1
        _LightArea ("Light threshold", Float) = 0.5
        _ShadowRampWidth ("Shadow band width", Float) = 0.5
        _BackFaceLighting ("Light back faces", Float) = 0
        _MainTexAlphaCutoff ("Cutout threshold", Float) = 0.5
        _OutlinePolygonOffsetFactor ("Contour slope bias", Float) = 1
        _OutlinePolygonOffsetUnit ("Contour depth units", Float) = 1
        _OutLineZOffset ("Additional contour depth", Float) = 0
        _DrawBackFace ("Double-sided sheet", Float) = 0
        [NoScaleOffset] _CubeMap ("Environment reflection", Cube) = "black" {}
        _EnableCubeMap ("Enable environment reflection", Float) = 0
        _CubeMapBrightness ("Environment gain", Float) = 1
        [NoScaleOffset] _MatCap ("View-space reflection", 2D) = "black" {}
        _EnableMatCap ("Enable MatCap", Float) = 0
        _MatCapIntensity ("Reflection gain", Float) = 1
        _MatCapSize ("Reflection size", Float) = 1
        [NoScaleOffset] _ShiningCustomIDMask_V2 ("Sparkle masks", 2D) = "black" {}
        _ShiningCustomIDMaskChannel_V2 ("Sparkle mask channel", Float) = 0
        _ShiningUVSwitch_V2 ("Sparkle UV set", Float) = 0
        _UseShiningVColorMask_V2 ("Use vertex mask", Float) = 0
        _ShiningVColorMaskChannel_V2 ("Vertex mask channel", Float) = 0
        [NoScaleOffset] _AnisoSilkThreadMap ("Silk thread detail", 2D) = "black" {}
        _AnisoSilkUseThreadMapMask ("Enable silk thread mask", Float) = 0
        _AnisoSilkMaskChannel ("Thread mask channel", Float) = 3
        _AnisoSilkThreadUVSelect ("Thread UV set", Float) = 0
        _AnisoSilkThreadMapST ("Thread scale and offset", Vector) = (1,1,0,0)
        _AnisoSilkAnisotropy ("Thread anisotropy", Float) = 0.5
        _AnisoSilkSmoothnessMin ("Minimum smoothness", Float) = 0.2
        _AnisoSilkSmoothnessMax ("Maximum smoothness", Float) = 0.8
        _AnisoSilkSpecularColor ("Silk tint", Vector) = (1,1,1,1)
        _AnisoSilkSpecularIntensity ("Silk gain", Float) = 1
        _AnisoSilkSpecularFinalIntensity ("Silk final gain", Float) = 1
        _UseCharacterShining ("Enable sparkle", Float) = 0
        _ShiningColor ("Sparkle tint", Vector) = (1,1,1,1)
        _ShiningIntensity ("Sparkle gain", Float) = 1
        _ShiningDensity ("Sparkle density", Float) = 0.1
        _ShiningSize ("Sparkle radius", Float) = 0.05
        _ShiningTiling ("Sparkle tiling", Float) = 50
        _UseCharacterShining_V2 ("Enable sparkle_V2", Float) = 0
        _ShiningColor_V2 ("Sparkle tint_V2", Vector) = (1,1,1,1)
        _ShiningIntensity_V2 ("Sparkle gain_V2", Float) = 1
        _ShiningDensity_V2 ("Sparkle density_V2", Float) = 0.1
        _ShiningSize_V2 ("Sparkle radius_V2", Float) = 0.05
        _ShiningTiling_V2 ("Sparkle tiling_V2", Float) = 50
        [HideInInspector] _PackedSparkles ("Packed sparkle regions", Float) = 0
        [HideInInspector] _SparkRotation ("Rotation variation", Vector) = (0,0,0,0)
        [HideInInspector] _SparkSaturation ("Saturation", Vector) = (1,1,1,1)
        [HideInInspector] _SparkMinSize ("Minimum size scale", Vector) = (1,1,1,1)
        [HideInInspector] _SparkMaxSize ("Maximum size scale", Vector) = (1,1,1,1)
        [HideInInspector] _SparkThreshold ("Specular threshold", Vector) = (0,0,0,0)
        [HideInInspector] _SparkSoftness ("Specular softness", Vector) = (0,0,0,0)
        [HideInInspector] _SparkStrength ("Highlight strength", Vector) = (1,1,1,1)
        [HideInInspector] _SparkTint0 ("Tint 0", Vector) = (0,0,0,0)
        [HideInInspector] _SparkTint1 ("Tint 1", Vector) = (0,0,0,0)
        [HideInInspector] _SparkTint2 ("Tint 2", Vector) = (0,0,0,0)
        [HideInInspector] _SparkTint3 ("Tint 3", Vector) = (0,0,0,0)
        [HideInInspector] _SparkGrid0 ("Grid 0", Vector) = (0,0,0,0)
        [HideInInspector] _SparkGrid1 ("Grid 1", Vector) = (0,0,0,0)
        [HideInInspector] _SparkGrid2 ("Grid 2", Vector) = (0,0,0,0)
        [HideInInspector] _SparkGrid3 ("Grid 3", Vector) = (0,0,0,0)
        [HideInInspector] _SparkMask0 ("Mask 0", Vector) = (0,0,0,0)
        [HideInInspector] _SparkMask1 ("Mask 1", Vector) = (0,0,0,0)
        [HideInInspector] _SparkMask2 ("Mask 2", Vector) = (0,0,0,0)
        [HideInInspector] _SparkMask3 ("Mask 3", Vector) = (0,0,0,0)
        _MainTexAlphaUse ("Albedo alpha mode", Float) = 0
        _EmissionScaler ("Emission", Float) = 1
        _EmissionColor_MHY ("Emission tint", Color) = (1,1,1,1)
        _OutlineWidth ("Contour width", Float) = 0.03
        _OutLineIntensity ("Contour albedo mix 1", Float) = 1
        _Color ("Tint 1", Color) = (1,1,1,1)
        _OutlineColor ("Contour 1", Color) = (.25,.2,.2,1)
        _SpecularColor ("Highlight tint 1", Color) = (1,1,1,1)
        _SpecMulti ("Highlight gain 1", Float) = 0.1
        _Shininess ("Gloss 1", Float) = 10
        _SpecOpacity ("Highlight albedo mix 1", Float) = 0
        _UseMaterial2 ("Enable region 2", Float) = 0
        _Color2 ("Tint 2", Color) = (1,1,1,1)
        _OutlineColor2 ("Contour 2", Color) = (.25,.2,.2,1)
        _SpecularColor2 ("Highlight tint 2", Color) = (1,1,1,1)
        _SpecMulti2 ("Highlight gain 2", Float) = 0.1
        _Shininess2 ("Gloss 2", Float) = 10
        _SpecOpacity2 ("Highlight albedo mix 2", Float) = 0
        _UseMaterial3 ("Enable region 3", Float) = 0
        _Color3 ("Tint 3", Color) = (1,1,1,1)
        _OutlineColor3 ("Contour 3", Color) = (.25,.2,.2,1)
        _SpecularColor3 ("Highlight tint 3", Color) = (1,1,1,1)
        _SpecMulti3 ("Highlight gain 3", Float) = 0.1
        _Shininess3 ("Gloss 3", Float) = 10
        _SpecOpacity3 ("Highlight albedo mix 3", Float) = 0
        _UseMaterial4 ("Enable region 4", Float) = 0
        _Color4 ("Tint 4", Color) = (1,1,1,1)
        _OutlineColor4 ("Contour 4", Color) = (.25,.2,.2,1)
        _SpecularColor4 ("Highlight tint 4", Color) = (1,1,1,1)
        _SpecMulti4 ("Highlight gain 4", Float) = 0.1
        _Shininess4 ("Gloss 4", Float) = 10
        _SpecOpacity4 ("Highlight albedo mix 4", Float) = 0
        _UseMaterial5 ("Enable region 5", Float) = 0
        _Color5 ("Tint 5", Color) = (1,1,1,1)
        _OutlineColor5 ("Contour 5", Color) = (.25,.2,.2,1)
        _SpecularColor5 ("Highlight tint 5", Color) = (1,1,1,1)
        _SpecMulti5 ("Highlight gain 5", Float) = 0.1
        _Shininess5 ("Gloss 5", Float) = 10
        _SpecOpacity5 ("Highlight albedo mix 5", Float) = 0
        _SpecualrInShaow ("Highlights in shadow", Float) = 0.1
        _MetalMaterial ("Use metal regions", Float) = 1
        _MTMapBrightness ("Metal contrast", Float) = 3
        _MTMapTileScale ("Metal projection scale", Float) = 1
        _MTShininess ("Metal gloss", Float) = 4
        _MTSpecularScale ("Metal highlight gain", Float) = 1
        _MTSpecularAttenInShadow ("Metal highlight in shadow", Float) = 0.2
        _MTSharpLayerOffset ("Metal glint threshold", Float) = 0.95
        _MTSharpLayerColor ("Metal glint tint", Color) = (1,1,1,1)
        _MTMapLightColor ("Metal light tint", Color) = (1,1,1,1)
        _MTMapDarkColor ("Metal dark tint", Color) = (1,1,1,1)
        _MTShadowMultiColor ("Metal shadow tint", Color) = (1,1,1,1)
        _FirstShadowMultColor ("Face shadow", Color) = (1,1,1,1)
        _CoolShadowMultColor ("Cool face shadow", Color) = (1,1,1,1)
        _CoolShadowMultColor2 ("Cool face shadow 2", Color) = (1,1,1,1)
        _CoolShadowMultColor3 ("Cool face shadow 3", Color) = (1,1,1,1)
        _ES_CharacterColorTone ("Cool to warm shadow blend", Range(0,1)) = 1
        _ES_CharacterMainLightBrightness ("Character key light multiplier", Float) = 1
        _FaceBlushColor ("Blush", Color) = (1,1,1,1)
        _FaceBlushStrength ("Blush strength", Float) = 0
        _FaceSdfShadowSharpness ("Face edge sharpness", Float) = 100
        _FaceDirection ("Head forward", Vector) = (0,0,1,0)
        _HeadRight ("Head right", Vector) = (1,0,0,0)
        _OutLineIntensity2 ("Contour albedo mix 2", Float) = 0
        _OutLineIntensity3 ("Contour albedo mix 3", Float) = 0
        _OutLineIntensity4 ("Contour albedo mix 4", Float) = 0
        _OutLineIntensity5 ("Contour albedo mix 5", Float) = 0
        _FirstShadowMultColor2 ("Face shadow 2", Color) = (1,1,1,1)
        _FirstShadowMultColor3 ("Face shadow 3", Color) = (1,1,1,1)
        _SdfThresholdClamp ("SDF bounds", Vector) = (.03,.97,0,0)
        _NewFaceShadowOffset ("SDF bias", Float) = 0
        [NoScaleOffset] _StockingsDetailTex ("Fabric weave (UV3)", 2D) = "gray" {}
        _UseCharacterStockings ("Use fabric region", Float) = 0
        _StockingsDetailScale ("Fabric Detail strength", Float) = 2.2
        _StockingsDetailTilingNear ("Fabric UV3 tiling", Float) = 40
        _StockingsDetailPattenTiling ("Fabric Pattern tiling", Float) = 250
        _StockingsDetailPattenScale ("Fabric Pattern contrast", Float) = 0
        _StockingsSpecularShift ("Fabric Highlight shift", Float) = -0.06
        _StockingsSpecularRange ("Fabric Gloss", Float) = 6.4
        _StockingsSpecularSharpe ("Fabric Highlight edge", Float) = 0.844
        _StockingsSpecularScale ("Fabric Highlight gain", Float) = 0.099
        _StockingsSpecularDetailRange ("Fabric Detail gloss", Float) = 5
        _StockingsSpecularDetailSharpe ("Fabric Detail edge", Float) = 0.773
        _StockingsSpecularDetailScale ("Fabric Detail highlight gain", Float) = 0.4
        _StockingsLightScale ("Fabric Key gain", Float) = 1.3
        _StockingsLightScaleInShadow ("Fabric Shadow gain", Float) = 1
        _StockingsSpecularColor ("Fabric highlight", Vector) = (1,1,1,1)
        _StockingsSpecularDetailColor ("Fabric detail highlight", Vector) = (1,1,1,1)
        _StockingsLightColor ("Fabric light", Vector) = (1,1,1,1)
        _StockingsLightDarkColor ("Fabric shade", Vector) = (1,1,1,1)
        _StockingsShadowColor ("Fabric shadow", Vector) = (1,1,1,1)
        _StockingsDetailPattenColor ("Fabric pattern", Vector) = (1,1,1,1)
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "NativeToon.hlsl"
        ENDHLSL

        Pass
        {
            Name "Surface"
            Tags { "LightMode"="UniversalForward" }
            Cull [_CullMode]
            ZWrite On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex SurfaceVertex
            #pragma fragment SurfaceFragment
            #pragma shader_feature_local_fragment _ _TOON_STOCKINGS
            #pragma shader_feature_local_fragment _ _TOON_SHINING
            #pragma shader_feature_local_fragment _ _TOON_REFLECTION
            #pragma shader_feature_local_fragment _ _TOON_SILK
            #pragma shader_feature_local _ _FACE_SDF _FACE_LEGACY_MAP
            ENDHLSL
        }
        Pass
        {
            Name "Contour"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front
            Offset [_OutlinePolygonOffsetFactor], [_OutlinePolygonOffsetUnit]
            ZWrite On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ContourVertex
            #pragma fragment ContourFragment
            #pragma shader_feature_local _ _FACE_SDF _FACE_LEGACY_MAP
            ENDHLSL
        }
    }
}
