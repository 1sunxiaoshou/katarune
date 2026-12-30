Shader "miHoYo/Character/Character_Base_Uber"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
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
        [HideInInspector] _TextureBiasWhenDithering ("Texture Bias When Dithering", Float) = -1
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
        _ShiningColor ("Sparkle tint", Color) = (1,1,1,1)
        _ShiningIntensity ("Sparkle gain", Float) = 1
        _ShiningDensity ("Sparkle density", Float) = 0.1
        _ShiningSize ("Sparkle radius", Float) = 0.05
        _ShiningTiling ("Sparkle tiling", Float) = 50
        _UseCharacterShining_V2 ("Enable sparkle_V2", Float) = 0
        [HDR] _ShiningColor_V2 ("Sparkle tint_V2", Color) = (1,1,1,1)
        [HDR] _ShiningColor_V2_Far ("Sparkle far tint", Color) = (1,1,1,1)
        _ShiningColor_V2_DistanceMin ("Sparkle tint near distance", Float) = 3
        _ShiningColor_V2_DistanceMax ("Sparkle tint far distance", Float) = 5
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
        _EmissionStrengthLerp ("Emission Strength Lerp", Float) = 0
        [NoScaleOffset] _EmissRampColorTex ("Emission ramp", 2D) = "black" {}
        _EmissRampTexID ("Emission ramp row", Float) = 0
        _EmissRampScaler ("Emission ramp intensity", Float) = 1
        _EmissRampBeginThreshold ("Emission ramp threshold", Float) = 0.08
        _HitColor ("Hit Color", Color) = (0,0,0,0)
        _ElementRimColor ("Element Rim Color", Color) = (0,0,0,0)
        _HitColorScaler ("Hit Color Scale", Float) = 6
        _HitColorFresnelPower ("Hit Color Fresnel Power", Float) = 1.5
        _EnableFrostOverlay ("Ice Block", Float) = 0
        _EnableShiningPattern ("Shining Pattern", Float) = 0
        [NoScaleOffset] _FrostEnvCube ("Environment Cubemap", Cube) = "unity_DefaultCube" {}
        [HDR] _FrostFresnelColor ("Fresnel Color", Color) = (0.5, 0.6999999881, 0.8999999762, 1)
        _FrostFresnelIntensity ("Fresnel Intensity", Float) = 0.6000000238
        _FrostFresnelPower ("Fresnel Power", Float) = 2
        _FrostIOR ("IOR", Float) = 1.3099999428
        [HDR] _FrostIceTint ("Ice Tint", Color) = (0.6999999881, 0.8500000238, 1, 1)
        _FrostNormalScale ("Ice Normal Scale", Float) = 0.5
        [NoScaleOffset] _FrostNormalTex ("Ice Normal Tex", 2D) = "bump" {}
        _FrostNormalTiling ("Ice Normal Tiling", Float) = 1
        [HDR] _FrostPatternColor ("Pattern Color", Color) = (0.8500000238, 0.8999999762, 0.9499999881, 1)
        _FrostPatternFresnelPower ("Pattern Fresnel Power", Float) = 2
        _FrostPatternIntensity ("Pattern Intensity", Float) = 0.400000006
        [NoScaleOffset] _FrostPatternTex ("Frost Pattern Mask", 2D) = "black" {}
        _FrostPatternTiling ("Pattern Tiling", Float) = 2
        _FrostPatternUseVtxMask ("Use Vertex Color Mask", Float) = 0
        _FrostRefractRoughness ("Refract Roughness", Float) = 1
        _FrostUseBindPose ("Use BindPose Data", Float) = 0
        _FrostVtxMaskSmoothRange ("VtxColor G Smooth Range", Vector) = (0, 1, 0, 0)
        _RefIntensity ("Ref Intensity", Float) = 0.3330000043
        _RefLumSmoothRange ("Lum Smooth Range", Vector) = (0, 1, 0, 0)
        _ShiningEnvFrequency ("Env Frequency", Float) = 8
        _ShiningEnvThreshold ("Env Threshold", Float) = 0.3000000119
        _ShiningFresnelIntensity ("Fresnel Intensity", Float) = 0
        _ShiningFresnelPow ("Fresnel Power", Float) = 2
        [HDR] _ShiningPatternColor ("Shining Color", Color) = (1, 1, 1, 1)
        _ShiningPatternIntensity ("Intensity", Float) = 10
        _ShiningPatternPow ("Sharpness", Float) = 50
        _ShiningPatternScale ("Scale", Float) = 50
        _NbrBaseAOByLightmapG ("Use Lightmap.g For NbrBase AO", Float) = 0
        [HDR] _NbrBaseColor ("NbrBaseColor", Color) = (0, 0, 0, 1)
        _NbrRefBlur ("NbrRefBlur", Float) = 0.5
        _NbrRefScale ("NbrRefScale", Float) = 0
        [NoScaleOffset] _NbrRefTex ("NbrRefTex", 2D) = "black" {}
        _NbrRefTiling ("NbrRefTiling", Float) = 1
        _NbrRoughness ("NbrRoughness", Float) = 0.5
        _NbrScale ("NbrScale", Float) = 0.5
        _EnableEmissionBloom ("Enable Emission Bloom", Float) = 0
        [HDR] _EmissionBloomColor ("Emission Bloom Color", Color) = (1,1,1,1)
        _EmissionBloomScale ("Emission Bloom Scale", Range(0,5)) = 1.3
        _EmissionColor_MHY ("Emission tint", Color) = (1,1,1,1)
        _ContrastScale ("Contrast Scale", Float) = 0
        _DesaturateScale ("Desaturate Scale", Float) = 0
        _MaxOutlineZOffset ("Max Outline Z Offset", Float) = 1
        _OutlineOffsetBlockBChannel ("Offset Block B Channel", Float) = 0
        _OutlineVertexColorPassthrough ("Outline Vertex Color Passthrough", Float) = 0
        _OutlineWidthAdjustScales ("Outline Width Adjust Scale (near, middle, far)", Vector) = (0.105,0.245,0.6,0)
        _OutlineWidthAdjustZs ("Outline Width Adjust Dist Start (near, middle, far)", Vector) = (0.01,2,6,0)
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
        _MTUseSpecularRamp ("Use metal specular ramp", Float) = 1
        _MTSpecularColor ("Metal specular color", Color) = (1,1,1,1)
        _MTSpecularAttenInShadow ("Metal highlight in shadow", Float) = 0.2
        _MTSharpLayerOffset ("Metal glint threshold", Float) = 0.95
        _MTSharpLayerColor ("Metal glint tint", Color) = (1,1,1,1)
        _MTMapLightColor ("Metal light tint", Color) = (1,1,1,1)
        _MTMapDarkColor ("Metal dark tint", Color) = (1,1,1,1)
        _MTShadowMultiColor ("Metal shadow tint", Color) = (1,1,1,1)
        _UseShadowRamp ("Use packed shadow ramp", Float) = 0
        _ShadowTransitionRange ("Shadow transition range 1", Float) = 0.01
        _ShadowTransitionSoftness ("Shadow transition softness 1", Float) = 0.5
        _ShadowTransitionRange2 ("Shadow transition range 2", Float) = 0.01
        _ShadowTransitionSoftness2 ("Shadow transition softness 2", Float) = 0.5
        _ShadowTransitionRange3 ("Shadow transition range 3", Float) = 0.01
        _ShadowTransitionSoftness3 ("Shadow transition softness 3", Float) = 0.5
        _ShadowTransitionRange4 ("Shadow transition range 4", Float) = 0.01
        _ShadowTransitionSoftness4 ("Shadow transition softness 4", Float) = 0.5
        _ShadowTransitionRange5 ("Shadow transition range 5", Float) = 0.01
        _ShadowTransitionSoftness5 ("Shadow transition softness 5", Float) = 0.5
        _FirstShadowMultColor ("Face shadow", Color) = (1,1,1,1)
        _CoolShadowMultColor ("Cool face shadow", Color) = (1,1,1,1)
        _CoolShadowMultColor2 ("Cool face shadow 2", Color) = (1,1,1,1)
        _CoolShadowMultColor3 ("Cool face shadow 3", Color) = (1,1,1,1)
        _WriteFaceMatID ("Write Face Material ID", Float) = 0
        _WriteTransEyeMatID ("Write transparent eye material ID", Float) = 0
        _ES_CharacterColorTone ("Cool to warm shadow blend", Range(0,1)) = 1
        _ES_CharacterMainLightBrightness ("Character key light multiplier", Float) = 1
        [NoScaleOffset] _FaceMapTex ("Face Map Tex", 2D) = "gray" {}
        [NoScaleOffset] _EyeMask ("Eye Mask", 2D) = "white" {}
        _UseEyeMask ("Use Eye Mask", Float) = 0
        _UseFaceSDF ("Use Face SDF", Float) = 0
        _UseFaceMapNew ("Use Face Map New", Float) = 0
        _FaceMapRotateOffset ("Face Map Rotate Offset", Float) = 0
        _FaceMapSoftness ("Face Map Softness", Float) = 0.000001
        _FaceFlipFactor ("Face Flip Factor", Float) = 0
        _NewShadowRampMin ("New Shadow Ramp Min", Float) = 0
        _NewShadowRampMax ("New Shadow Ramp Max", Float) = 1
        _EnableSdfSpecA ("Enable Sdf Spec A", Float) = 0
        _SdfSpecA_Strength ("Sdf Spec A Strength", Float) = 1
        _SdfSpecA_Sharpness ("Sdf Spec A Sharpness", Float) = 10
        _SdfSpecA_BacklightIntensity ("Sdf Spec A Backlight Intensity", Float) = 0
        _SdfSpecA_RegionParams ("Sdf Spec A Region Params", Vector) = (1,1,1,1)
        _SdfSpecA_UvBaseOffset ("Sdf Spec A Uv Base Offset", Vector) = (0,0.5,0,0)
        _SdfSpecA_UvOffsetRegions ("Sdf Spec A Uv Offset Regions", Vector) = (0,0,0,0)
        _SdfSpecA_UvSplitY ("Sdf Spec A Uv Split Y", Float) = 0.5
        _SdfSpecA_Vertical ("Sdf Spec A Vertical", Float) = 0
        _SdfSpecA_FlipUv ("Sdf Spec A Flip Uv", Float) = 1
        _SdfSpecA_InvertStrength ("Sdf Spec A Invert Strength", Float) = 0
        _FirstShadowMultColor4 ("First Shadow Mult Color4", Color) = (0.9,0.7,0.75,1)
        _FirstShadowMultColor5 ("First Shadow Mult Color5", Color) = (0.9,0.7,0.75,1)
        _CoolShadowMultColor4 ("Cool Shadow Mult Color4", Color) = (0.9,0.7,0.75,1)
        _CoolShadowMultColor5 ("Cool Shadow Mult Color5", Color) = (0.9,0.7,0.75,1)
        _UseCoolShadowColorOrTex ("Use Cool Shadow Color Or Tex", Float) = 0
        _FacialUVExpressionEnable ("Facial UVExpression Enable", Float) = 0
        [NoScaleOffset] _FacialExpAtlasTex ("Facial Exp Atlas Tex", 2D) = "black" {}
        _FacialExpIndex ("Facial Exp Index", Float) = 0
        _FacialExpEnable ("Facial Exp Enable", Float) = 0
        _FacialExpAtlasRows ("Facial Exp Atlas Rows", Float) = 8
        _FacialExpSplitIndex ("Facial Exp Split Index", Float) = 0
        _FacialExpLeftIndex ("Facial Exp Left Index", Float) = 0
        _FacialExpRightHoriFlip ("Facial Exp Right Hori Flip", Float) = 0
        _FacialExpRightScale ("Facial Exp Right Scale", Float) = 5
        _FacialExpRightScaleX ("Facial Exp Right Scale X", Float) = 1
        _FacialExpRightScaleY ("Facial Exp Right Scale Y", Float) = 1
        _FacialExpRightOffsetX ("Facial Exp Right Offset X", Float) = -0.13
        _FacialExpRightOffsetY ("Facial Exp Right Offset Y", Float) = -0.05
        _FacialExpRightRotateAngle ("Facial Exp Right Rotate Angle", Float) = 0
        _FacialExpRightRotateSpeed ("Facial Exp Right Rotate Speed", Float) = 0
        _FacialExpMirror ("Facial Exp Mirror", Float) = 1
        _FacialExpLeftHoriFlip ("Facial Exp Left Hori Flip", Float) = 0
        _FacialExpLeftScale ("Facial Exp Left Scale", Float) = 5
        _FacialExpLeftScaleX ("Facial Exp Left Scale X", Float) = 1
        _FacialExpLeftScaleY ("Facial Exp Left Scale Y", Float) = 1
        _FacialExpLeftOffsetX ("Facial Exp Left Offset X", Float) = -0.13
        _FacialExpLeftOffsetY ("Facial Exp Left Offset Y", Float) = -0.05
        _FacialExpLeftRotateAngle ("Facial Exp Left Rotate Angle", Float) = 0
        _FacialExpLeftRotateSpeed ("Facial Exp Left Rotate Speed", Float) = 0
        _FacialExpAdditionEnable ("Facial Exp Addition Enable", Float) = 0
        _FacialExpAdditionIndex ("Facial Exp Addition Index", Float) = 0
        _FacialExpAdditionSplitIndex ("Facial Exp Addition Split Index", Float) = 0
        _FacialExpAdditionLeftIndex ("Facial Exp Addition Left Index", Float) = 0
        _FacialExpAdditionRightHoriFlip ("Facial Exp Addition Right Hori Flip", Float) = 0
        _FacialExpAdditionRightScale ("Facial Exp Addition Right Scale", Float) = 5
        _FacialExpAdditionRightScaleX ("Facial Exp Addition Right Scale X", Float) = 1
        _FacialExpAdditionRightScaleY ("Facial Exp Addition Right Scale Y", Float) = 1
        _FacialExpAdditionRightOffsetX ("Facial Exp Addition Right Offset X", Float) = -0.13
        _FacialExpAdditionRightOffsetY ("Facial Exp Addition Right Offset Y", Float) = -0.05
        _FacialExpAdditionRightRotateAngle ("Facial Exp Addition Right Rotate Angle", Float) = 0
        _FacialExpAdditionRightRotateSpeed ("Facial Exp Addition Right Rotate Speed", Float) = 0
        _FacialExpAdditionMirror ("Facial Exp Addition Mirror", Float) = 1
        _FacialExpAdditionLeftHoriFlip ("Facial Exp Addition Left Hori Flip", Float) = 0
        _FacialExpAdditionLeftScale ("Facial Exp Addition Left Scale", Float) = 5
        _FacialExpAdditionLeftScaleX ("Facial Exp Addition Left Scale X", Float) = 1
        _FacialExpAdditionLeftScaleY ("Facial Exp Addition Left Scale Y", Float) = 1
        _FacialExpAdditionLeftOffsetX ("Facial Exp Addition Left Offset X", Float) = -0.13
        _FacialExpAdditionLeftOffsetY ("Facial Exp Addition Left Offset Y", Float) = -0.05
        _FacialExpAdditionLeftRotateAngle ("Facial Exp Addition Left Rotate Angle", Float) = 0
        _FacialExpAdditionLeftRotateSpeed ("Facial Exp Addition Left Rotate Speed", Float) = 0
        _FacialExpShadowThreshold ("Facial Exp Shadow Threshold", Float) = 0
        _FacialExpShadowSoftness ("Facial Exp Shadow Softness", Float) = 0.5
        _FacialExpShadowStrength ("Facial Exp Shadow Strength", Float) = 0.5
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
        _StockingsSpecularColor ("Fabric highlight", Color) = (1,1,1,1)
        _StockingsSpecularDetailColor ("Fabric detail highlight", Color) = (1,1,1,1)
        _StockingsLightColor ("Fabric light", Color) = (1,1,1,1)
        _StockingsLightDarkColor ("Fabric shade", Color) = (1,1,1,1)
        _StockingsShadowColor ("Fabric shadow", Color) = (1,1,1,1)
        _StockingsDetailPattenColor ("Fabric pattern", Color) = (1,1,1,1)
        _AOShadowWarpScale ("AO ShadowWarpScale", Float) = 1
        _DummyFixedForNormal ("Fixed Normal", Float) = 0
        _EmissionColor_MHY1 ("Emission Color 1", Color) = (1,1,1,1)
        _EmissionColor_MHY2 ("Emission Color 2", Color) = (1,1,1,1)
        _EmissionColor_MHY3 ("Emission Color 3", Color) = (1,1,1,1)
        _EmissionColor_MHY4 ("Emission Color 4", Color) = (1,1,1,1)
        _EmissionColor_MHY5 ("Emission Color 5", Color) = (1,1,1,1)
        _EmissionScaler1 ("Emission Scaler 1", Float) = 1
        _EmissionScaler2 ("Emission Scaler 2", Float) = 1
        _EmissionScaler3 ("Emission Scaler 3", Float) = 1
        _EmissionScaler4 ("Emission Scaler 4", Float) = 1
        _EmissionScaler5 ("Emission Scaler 5", Float) = 1
        _HairMapAntiAlias ("HairMap AO AntiAlias", Float) = 0
        _isNativeMainNormal ("Native Main Normal Toggle", Float) = 0
        _MTSpecularAO ("Specular Affected by AO", Float) = 0
        _MTSpecularOffset ("Specular  Offset", Float) = 0
        _MTSpecularShadowScale ("MTSpecular ShadowScale", Float) = 0
        _NormalMapLayerEnum ("Normal Map Layer Enum", Float) = 0
        _NormalMapOffset ("Normal Map Offset", Float) = 0
        _NormalMapScale ("Normal Map Scale", Float) = 0
        [NoScaleOffset] _NormalPackageMap ("Package Normal Map", 2D) = "white" {}
        _PackageNormalMapToggle ("Package Normal Map Toggle", Float) = 0
        _SelectMatID ("Select MatID", Float) = 0
        _shadowSoftRange ("shadow SoftRange", Float) = 1
        _shadowSoftRange2 ("ShadowMap SoftRange", Float) = 0
        _shadowSoftRange3 ("ShadowMap SoftRange", Float) = 0
        _shadowSoftRange4 ("ShadowMap SoftRange", Float) = 0
        _shadowSoftRange5 ("ShadowMap SoftRange", Float) = 0
        _UseBumpMap ("Bump Map", Float) = 0
        _UseHairMap ("Hair Map", Float) = 0
        _useShadowSoft ("use ShadowSoft?", Float) = 0
        _useShadowSoft2 ("ShadowMap Soft", Float) = 0
        _useShadowSoft3 ("ShadowMap Soft", Float) = 0
        _useShadowSoft4 ("ShadowMap Soft", Float) = 0
        _useShadowSoft5 ("ShadowMap Soft", Float) = 0
        _UseShadowTransition ("Use Shadow Transition (only work when shadow ramp is off)", Float) = 0
        _UseVertexRampWidth ("Use Vertex Shadow Ramp Width", Float) = 0
        _StockingsGradientDarkColor ("Stockings Gradient Dark Color", Color) = (1,1,1,1)
        _StockingsGradientLength ("Stockings Gradient Length", Float) = 1
        _StockingsGradientLightColor ("Stockings Gradient Light Color", Color) = (1,1,1,1)
        _StockingsGradientStrength ("Stockings Gradient Strength", Float) = 0.5
        _StockingsGradientTypeChoose ("Stockings Gradient Type Choose", Float) = 0
        _StockingsLightRange ("Stockings LightRange", Float) = 1
        _StockingsSecondShadowColor ("Stockings ShadowColor2", Color) = (1,1,1,1)
        _StockingsSecondShadowRange ("Stockings ShadowRange", Float) = 0.5
        _StockingsSecondShadowSoft ("Stockings ShadowRange2", Float) = 0.01
        [NoScaleOffset] _StockingsShadowRamp ("Stockings Shadow Ramp", 2D) = "grey" {}
        _StockingsShadowRange ("Stockings ShadowRange", Float) = 1
        _StockingsSpecularDistance ("Stockings SpecularDistance", Float) = 3
        _StockingsSpecularFade ("Stockings SpecularFade", Float) = 1
        _UseGradientStocking ("Use Gradient Stocking", Float) = 0
        _UseGradientStockingRampColor ("Use Gradient Stocking RampColor", Float) = 0
        _UseSecondFresnel ("Use Gradient Stocking RampColor", Float) = 0
        _UseStockingWhite ("Use Stocking White", Float) = 0
        _ShiningCameraOffset ("ShiningCameraOffset", Float) = 2.5
        _ShiningColor_ID2 ("shiningColor ID2", Color) = (1,1,1,1)
        _ShiningColor_ID3 ("shiningColor ID3", Color) = (1,1,1,1)
        _ShiningColor_ID4 ("shiningColor ID4", Color) = (1,1,1,1)
        _ShiningColor_ID5 ("shiningColor ID5", Color) = (1,1,1,1)
        _ShiningColorBlend ("ShiningColorBlendID1", Float) = 0
        _ShiningColorBlend_ID2 ("ShiningColorBlend ID1", Float) = 0
        _ShiningColorBlend_ID3 ("ShiningColorBlend ID3", Float) = 0
        _ShiningColorBlend_ID4 ("ShiningColorBlend ID4", Float) = 0
        _ShiningColorBlend_ID5 ("ShiningColorBlend ID5", Float) = 0
        _ShiningDensity_ID2 ("ShiningDensity ID2", Float) = 0.300000012
        _ShiningDensity_ID3 ("ShiningDensity ID3", Float) = 0.300000012
        _ShiningDensity_ID4 ("ShiningDensity ID4", Float) = 0.300000012
        _ShiningDensity_ID5 ("ShiningDensity ID5", Float) = 0.300000012
        _ShiningFarNearBlend ("ShiningFarAndNearBlend", Float) = 1
        _ShiningFrequencncy ("ShiningFrequencncyID1", Float) = 0
        _ShiningFrequencncy_ID2 ("ShiningFrequencncy ID2", Float) = 0
        _ShiningFrequencncy_ID3 ("ShiningFrequencncy ID3", Float) = 0
        _ShiningFrequencncy_ID4 ("ShiningFrequencncy ID4", Float) = 0
        _ShiningFrequencncy_ID5 ("ShiningFrequencncy ID5", Float) = 0
        _ShiningIntensity_ID2 ("ShiningIntensity ID2", Float) = 3
        _ShiningIntensity_ID3 ("ShiningIntensity ID3", Float) = 3
        _ShiningIntensity_ID4 ("ShiningIntensity ID4", Float) = 3
        _ShiningIntensity_ID5 ("ShiningIntensity ID5", Float) = 3
        _ShiningMaxDistance ("ShiningMaxDistance", Float) = 1
        _ShiningNotUseMask ("Not Use Mask for Shining", Float) = 0
        _ShiningSize_ID2 ("ShiningSize ID2", Float) = 0.050000001
        _ShiningSize_ID3 ("ShiningSize ID3", Float) = 0.050000001
        _ShiningSize_ID4 ("ShiningSize ID4", Float) = 0.050000001
        _ShiningSize_ID5 ("ShiningSize ID5", Float) = 0.050000001
        _ShiningSizeFar ("ShiningFarSizeScale", Float) = 1
        _ShiningSizeNear ("ShiningNearSizeScale", Float) = 1
        _ShiningTiling_ID2 ("ShiningTiling ID2", Float) = 40
        _ShiningTiling_ID3 ("ShiningTiling ID3", Float) = 40
        _ShiningTiling_ID4 ("ShiningTiling ID4", Float) = 40
        _ShiningTiling_ID5 ("ShiningTiling ID5", Float) = 40
        _UseID2Shining ("UseID2Shining", Float) = 0
        _UseID3Shining ("UseID3Shining", Float) = 0
        _UseID4Shining ("UseID4Shining", Float) = 0
        _UseID5Shining ("UseID5Shining", Float) = 0
        _UseMultipleShining ("UseMultipleShining", Float) = 0
        _UseShiningPhaseCenterClamp ("Use Shining Phase Clamp", Float) = 0
        _Alpha ("Alpha", Float) = 0
        _AlphaCutCH ("AlphaCutCH", Float) = 0
        _BlendMode ("Blend Mode", Float) = 0
        _ColorBlendHDRProtect ("HDR Protect", Float) = 0
        _CrystalMaskCH ("CrystalMaskCH", Float) = 0
        _CubeMapDirInverseToggle ("Cube Map Direct Inverse", Float) = 0
        _EmissionFix ("Fix Emission Part Lighting", Float) = 0
        _EnableBaseOne ("EnableBaseOne", Float) = 0
        _EnableFakeDiamondInternalLight ("EnableFakeDiamondInternalLight", Float) = 0
        _EnablePBRLighting ("EnablePBRLighting", Float) = 0
        _EnableRefraction ("EnableRefraction", Float) = 0
        _ExactSphereMappingToggle ("Exact Sphere Mapping Toggle", Float) = 0
        _ExactSpherePos ("Sphere Position (Obj Space)", Vector) = (0.5,0.5,0.5,0)
        _ExactSphereScale ("Sphere Scale (Obj Space)", Float) = 1
        _F0 ("Reflectance", Float) = 0.039999999
        _FaceToCamToggle ("Material Capture Face To Cam Toggle", Float) = 0
        _InternalLightColor ("Internal Light Color", Color) = (1,1,1,1)
        _MatCapHueShift ("Material Capture Hue Shift", Float) = 0
        _Metallic ("Metallic", Float) = 0
        [NoScaleOffset] _NormalTex ("Facet Normal Map Tex", 2D) = "bump" {}
        _PowerExponent ("Power Exponent", Float) = 1
        _RefractionIOR ("Refraction IOR", Float) = 1.399999976
        _Roughness ("Roughness", Float) = 0.5
        _SpecCol ("Specular Color", Color) = (1,1,1,1)
        _TexScale ("Texture Scale", Float) = 1
        _UseInput ("Use Crystal Mask", Float) = 0
        _EnableFresnel ("EnableFresnel", Float) = 0
        _FresnelColor ("Fresnel Color", Color) = (1,1,1,1)
        _FresnelColorAdditive ("Fresnel Color Additive Toggle", Float) = 0
        _FresnelInvert ("Fresnel Invert", Float) = 0
        _FresnelPower ("Fresnel Power", Float) = 5
        _FresnelScale ("Fresnel Scale", Float) = 1
        _ScanPatternTex ("Weapon scan pattern", 2D) = "black" {}
        _ScanColor ("Scan color", Color) = (0.8970588,0.8970588,0.8970588,1)
        _ScanColorScaler ("Scan intensity", Float) = 1
        _ScanDirection_Switch ("Reverse scan", Float) = 0
        _ScanSpeed ("Scan speed", Float) = 0.8
        _WeaponPatternTex ("Weapon pattern", 2D) = "white" {}
        _WeaponDissolveTex ("Weapon dissolve", 2D) = "white" {}
        [HDR] _WeaponPatternColor ("Weapon pattern color", Color) = (1.682, 1.568729, 0.6554853, 0)
        _Pattern_Speed ("Pattern speed", Float) = -0.033
        _WeaponDissolveValue ("Weapon visibility", Range(0, 1)) = 0
        _DissolveDirection_Toggle ("Reverse dissolve", Float) = 0
        [HDR] _SkillEmisssionColor ("Skill emission", Color) = (0,0,0,0)
        _SkillEmisssionPower ("Skill emission power", Float) = 0.6
        _SkillEmissionScaler ("Skill emission scale", Float) = 3.2
        _EmissionMaskID2 ("Mask skill emission to ID 2", Float) = 0
        _KeepWeaponEffectsOverEmission ("Keep weapon effects over emission", Float) = 0
        _CharacterDirectionDissolveDir ("Direction Dissolve Dir", Vector) = (1, 0, 0, 0)
        [HDR] _CharacterDirectionDissolveEdgeColor ("Direction Dissolve Edge Color", Color) = (1, 1, 1, 1)
        _CharacterDirectionDissolveEdgeColorFade ("Direction Dissolve Edge Color Fade", Float) = 0.0001
        _CharacterDirectionDissolveEdgeColorWidth ("Direction Dissolve Edge Color Width", Float) = 0.0001
        [NoScaleOffset] _CharacterDirectionDissolveEdgeRamp ("Direction Dissolve Edge Ramp", 2D) = "white" {}
        _CharacterDirectionDissolveEdgeRampToggle ("Direction Dissolve Edge Ramp Toggle", Float) = 0
        _CharacterDirectionDissolveMode ("Direction Dissolve Mode", Float) = 0
        [NoScaleOffset] _CharacterDirectionDissolveTex ("Direction Dissolve Tex", 2D) = "white" {}
        _CharacterDirectionDissolveTexChannelSwitch ("Direction Dissolve Tex Channel Switch", Float) = 0
        _CharacterDirectionDissolveTexST ("Direction Dissolve Tex ST", Vector) = (1, 1, 0, 0)
        _CharacterDirectionDissolveTexWeight ("Direction Dissolve Tex Weight", Float) = 0.5
        _CharacterDirectionDissolveTex_Uspeed ("Direction Dissolve Tex_Uspeed", Float) = 0
        _CharacterDirectionDissolveTex_Vspeed ("Direction Dissolve Tex_Vspeed", Float) = 0
        _CharacterDirectionDissolveUVSwitch ("Direction Dissolve UV Switch", Float) = 0
        _CharacterDirectionDissolveVal ("Direction Dissolve Value", Float) = 0
        [HDR] _CharacterDissolveV2EdgeColor ("Character Dissolve Edge Color", Color) = (1, 1, 1, 1)
        _CharacterDissolveV2EdgeColorFade ("Character Dissolve Edge Color Fade", Float) = 0.0001
        [NoScaleOffset] _CharacterDissolveV2EdgeColorRampTex ("Character Dissolve Edge Color Ramp Tex", 2D) = "white" {}
        _CharacterDissolveV2EdgeColorWidth ("Character Dissolve Edge Color Width", Float) = 0
        [NoScaleOffset] _CharacterDissolveV2Tex ("Dissolve Tex", 2D) = "white" {}
        _CharacterDissolveV2TexChannelInvert ("Character Dissolve Tex Channel Invert", Float) = 0
        _CharacterDissolveV2TexChannelSwitch ("Character Dissolve Tex Channel Switch", Float) = 0
        _CharacterDissolveV2TexST ("Character Dissolve Tex ST", Vector) = (1, 1, 1, 1)
        _CharacterDissolveV2TexUVSwitch ("Character Dissolve Tex UV Switch", Float) = 0
        _CharacterDissolveV2Tex_Uspeed ("Character Dissolve Tex_Uspeed", Float) = 0
        _CharacterDissolveV2Tex_Vspeed ("Character Dissolve Tex_Vspeed", Float) = 0
        _CharacterDissolveV2Val ("Character Dissolve Val", Float) = 0
        _EnableCharacterDirectionDissolve ("Character Direction Dissolve", Float) = 0
        _EnableCharacterDissolveV2 ("Character Dissolve V2", Float) = 0
        _EnableNoiseTex ("Noise Texture", Float) = 0
        _NoiseIntensityOnCharacterDirectionDissolve ("Noise Intensity On Direction Dissolve", Float) = 0
        _NoiseIntensityOnCharacterDissolveV2 ("Noise Intensity On Character Dissolve", Float) = 0
        _NoiseMaskToggle ("Noise Mask Toggle", Float) = 0
        _NoiseMask_Brightness ("Noise Mask Brightness", Float) = 1
        _NoiseMask_Offset ("Noise Mask Offset", Float) = 0
        _NoiseRandomNoiseIntensity ("World Random Intensity", Float) = 1
        _NoiseRandomNoiseSeed ("World Random Seed", Float) = 1024
        _NoiseRandomNoiseToggle ("World Random UV Toggle", Float) = 0
        _NoiseRandomNoiseUVMask ("World Random UVSpace Mask", Vector) = (1, 1, 0, 0)
        [NoScaleOffset] _NoiseTex ("Noise Tex", 2D) = "white" {}
        _NoiseTexChannelSwitch ("Noise Tex Channel Switch", Float) = 0
        _NoiseTexMaskChannelSwitch ("Noise Tex Mask Channel Switch", Float) = 0
        _NoiseTexMaskST ("Noise Tex Mask Tilling And Offset", Vector) = (1, 1, 0, 0)
        _NoiseTexST ("Noise Tex Tilling And Offset", Vector) = (1, 1, 0, 0)
        _NoiseTexUVRandomST ("Noise Tex UV Random Tilling And Offset", Vector) = (1, 1, 0, 0)
        _NoiseTexUVRandomToggle ("Noise Tex UV Random Toggle", Float) = 0
        _NoiseTexUVSwitch ("Noise Tex UV Switch", Float) = 0
        _NoiseTex_Uspeed ("Noise Tex U Speed", Float) = 1
        _NoiseTex_Vspeed ("Noise Tex V Speed", Float) = 1
        _Noise_Brightness ("Noise Brightness", Float) = 1
        _Noise_Offset ("Noise Offset", Float) = 0
        _TurbulentDistanceScale ("Turbulent Distance Scale", Float) = 0
        _DissolveTex ("Dissolve noise", 2D) = "white" {}
        _DissolveProgress ("Dissolve progress", Range(0, 1)) = 0
        _DissolveEdgeWidth ("Dissolve edge width", Range(0, 0.5)) = 0.05
        _DissolveEdgeColor ("Dissolve edge tint", Color) = (1,1,1,1)
        _DissolveDirection ("Dissolve direction weight", Float) = 0
        _DissolveSpeed ("Dissolve UV speed (XY) / channel (Z)", Vector) = (0,0,0,0)
        _DissolveMap ("UV set / invert / noise weight / edge fade", Vector) = (0,0,1,0)
        _DissolveAxis ("Dissolve axis", Vector) = (0,1,0,0)
        _UsingDitherAlpha ("Using Dither Alpha", Float) = 0
        _DitherAlpha ("Dither alpha", Range(0, 1)) = 1

        // Character_Uber_NPC_MoonFairy
        _BaseOneSwitchTex ("BaseOneSwitchTex", Float) = 0
        _BaseOneTexture ("BaseOneTexture", 2D) = "white" {}
        _BaseOneTextureST ("BaseOneTextureST", Vector) = (1, 1, 0, 0)
        _BaseOneRamp ("BaseOneRamp", 2D) = "white" {}
        _RampID ("RampID", Float) = 0
        _BaseOneUVSwitch ("BaseOneUVSwitch", Float) = 0
        _BaseOneUSpeed ("BaseOneUSpeed", Float) = 0
        _BaseOneVSpeed ("BaseOneVSpeed", Float) = 0
        _StarEmissionStrength ("StarEmissionStrength", Float) = 1
        _StarTex ("StarTex", 2D) = "black" {}
        _StarTexST ("StarTexST", Vector) = (1, 1, 0, 0)
        _StarTexChannelSwitch ("StarTexChannelSwitch", Float) = 2
        _StarTexSpeed ("StarTexSpeed", Vector) = (0, 0, 0, 0)
        [HDR] _StarColor ("StarColor", Color) = (1, 1, 1, 1)
        _StarFlickToggle ("StarFlickToggle", Float) = 0
        [HDR] _StarFlickColor ("StarFlickColor", Color) = (1, 1, 1, 1)
        _StarFlickRange ("StarFlickRange", Float) = 0.2
        _BlockHighlightMask ("BlockHighlightMask", 2D) = "black" {}
        _BlockHighlightViewWeight ("BlockHighlightViewWeight", Float) = 0.5
        _BlockHighlightRange ("BlockHighlightRange", Float) = 0.89999998
        _BlockHighlightSoftness ("BlockHighlightSoftness", Float) = 0
        [HDR] _BlockHighlightColor ("BlockHighlightColor", Color) = (1, 1, 1, 1)
        _StarMask ("StarMask", 2D) = "white" {}
        _BrightLineTex ("BrightLineTex", 2D) = "black" {}
        _BrightLineTexChannelSwitch ("BrightLineTexChannelSwitch", Float) = 3
        _BrightLineMask ("BrightLineMask", 2D) = "white" {}
        _BrightLineMaskChannelSwitch ("BrightLineMaskChannelSwitch", Float) = 3
        _BrightLineMaskSpeed ("BrightLineMaskSpeed", Vector) = (0, 0, 0, 0)
        [HDR] _BrightLineColor ("BrightLineColor", Color) = (1, 1, 1, 1)
        _BrightLineMaskContrast ("BrightLineMaskContrast", Float) = 1
        _FresnelPower_CopyID_1 ("FresnelPower_CopyID_1", Float) = 5
        _FresnelScale_CopyID_1 ("FresnelScale_CopyID_1", Float) = 1
        [HDR] _FresnelColor_CopyID_1 ("FresnelColor_CopyID_1", Color) = (1, 1, 1, 1)
        _FresnelColorAdditive_CopyID_1 ("FresnelColorAdditive_CopyID_1", Float) = 0
        _FresnelInvert_CopyID_1 ("FresnelInvert_CopyID_1", Float) = 0
        _EnableColorBlend ("EnableColorBlend", Float) = 0
        _EnableColorBlend_CopyID_1 ("EnableColorBlend_CopyID_1", Float) = 0
        _UseInput_CopyID_1 ("UseInput_CopyID_1", Float) = 0
        _Alpha_CopyID_1 ("Alpha_CopyID_1", Float) = 0
        _BlendMode_CopyID_1 ("BlendMode_CopyID_1", Float) = 0
        _EnableColorBlend_CopyID_2 ("EnableColorBlend_CopyID_2", Float) = 0
        _UseInput_CopyID_2 ("UseInput_CopyID_2", Float) = 0
        _Alpha_CopyID_2 ("Alpha_CopyID_2", Float) = 0
        _BlendMode_CopyID_2 ("BlendMode_CopyID_2", Float) = 0
        _EnableColorBlend_CopyID_3 ("EnableColorBlend_CopyID_3", Float) = 0
        _UseInput_CopyID_3 ("UseInput_CopyID_3", Float) = 0
        _Alpha_CopyID_3 ("Alpha_CopyID_3", Float) = 0
        _BlendMode_CopyID_3 ("BlendMode_CopyID_3", Float) = 0
        _CharacterEmissionTwoColorTex ("CharacterEmissionTwoColorTex", 2D) = "white" {}
        _CharacterEmissionTwoColorTexUVSwitch ("CharacterEmissionTwoColorTexUVSwitch", Float) = 0
        _CharacterEmissionTwoColorTexST ("CharacterEmissionTwoColorTexST", Vector) = (1, 1, 0, 0)
        _CharacterEmissionTwoColorTexBias ("CharacterEmissionTwoColorTexBias", Float) = 0
        _CharacterEmissionTwoColorTexChannelSwitch ("CharacterEmissionTwoColorTexChannelSwitch", Float) = 0
        [HDR] _CharacterEmissionColorLight ("CharacterEmissionColorLight", Color) = (1, 1, 1, 1)
        [HDR] _CharacterEmissionColorDark ("CharacterEmissionColorDark", Color) = (0, 0, 0, 1)
        _CharacterEmissionTwoColorTexGradientOffset ("CharacterEmissionTwoColorTexGradientOffset", Float) = 0
        _CharacterEmissionTwoColorTexGradientSoftness ("CharacterEmissionTwoColorTexGradientSoftness", Float) = 1
        _CharacterEmissionTwoColorEmissionStrength ("CharacterEmissionTwoColorEmissionStrength", Float) = 1
        _CharacterEmissionTwoColorMask ("CharacterEmissionTwoColorMask", 2D) = "white" {}
        _CharacterEmissionTwoColorMaskUVSwitch ("CharacterEmissionTwoColorMaskUVSwitch", Float) = 0
        _CharacterEmissionTwoColorMaskST ("CharacterEmissionTwoColorMaskST", Vector) = (1, 1, 0, 0)
        _CharacterEmissionTwoColorMaskBias ("CharacterEmissionTwoColorMaskBias", Float) = 0
        _CharacterEmissionTwoColorMaskChannelSwitch ("CharacterEmissionTwoColorMaskChannelSwitch", Float) = 0
        _CharacterEmissionTwoColorMaskBrightne ("CharacterEmissionTwoColorMaskBrightne", Float) = 1
        _DynamicEmission ("Dynamic emission boost", Float) = 0
        _DynamicEmissionColor ("Dynamic emission tint", Color) = (1,1,1,1)
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "NativeToon.hlsl"
        #include "Modules/ToonDepth.hlsl"

        float4 SurfaceDepth(Surface input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
        {
            // Preserve every discard from the color pass. Unused lighting is optimized out.
            SurfaceFragment(input, facing);
            return ToonDepthNormal(IS_FRONT_VFACE(facing, input.normalWS, -input.normalWS));
        }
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
            #pragma shader_feature_local _ _TOON_SHINING STOCKINGS_NEW_SHINING MARIONETTE_NEW_SHINING ODETTE_BODY ODETTE_BODY01 ODETTE_DRESS01
            #pragma shader_feature_local _ _TOON_REFLECTION CHARACTER_UBER_CRYSTAL ODETTE_CRYSTAL ODETTE_PARTNER NPC_MOON_FAIRY
            #pragma shader_feature_local_fragment _ _TOON_SILK ENABLE_EMISSION_RAMP_COLOR_ON ENABLE_CHARACTER_NBRBASE_ON
            #pragma shader_feature_local_fragment _ _TOON_DISSOLVE ENABLE_CHARACTER_WEAPON_EFFECTS_ON WEAPONS_DISSOLVE CHARACTER_DISSOLVE_V2 ENABLE_CHARACTER_DIRECTION_DISSOLVE_ON
            #pragma shader_feature_local _ ENABLE_FACE_SDF_ON FACE_MAP_NEW_ON _PROP_SIMPLE
            ENDHLSL
        }
        Pass
        {
            Name "CharacterMaterialID"
            Tags { "LightMode"="KataruneMaterialID" }
            Cull [_CullMode]
            ZTest Equal
            ZWrite Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex SurfaceVertex
            #pragma fragment SurfaceMaterialID
            #pragma shader_feature_local _ CHARACTER_UBER_CRYSTAL ODETTE_CRYSTAL
            #pragma shader_feature_local_fragment _ _TOON_DISSOLVE ENABLE_CHARACTER_WEAPON_EFFECTS_ON WEAPONS_DISSOLVE CHARACTER_DISSOLVE_V2 ENABLE_CHARACTER_DIRECTION_DISSOLVE_ON
            #pragma shader_feature_local _ ENABLE_FACE_SDF_ON FACE_MAP_NEW_ON _PROP_SIMPLE
            float SurfaceMaterialID(Surface input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                SurfaceFragment(input, facing);
                #if defined(ENABLE_FACE_SDF_ON) || defined(FACE_MAP_NEW_ON)
                // Combine the two complementary _DrawAlphaClipEye draws into
                // one depth-equal ID pass without clipping the color surface.
                if (_UseEyeMask != 0 && _WriteTransEyeMatID > 0 &&
                    SAMPLE_TEXTURE2D(_EyeMask, sampler_EyeMask, input.uv.xy).r >= 0.5)
                    return 21.0 / 255.0;
                #endif
                return (_WriteFaceMatID > 0 ? 22.0 : 4.0) / 255.0;
            }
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
            #pragma shader_feature_local_fragment _ CHARACTER_UBER_CRYSTAL
            #pragma shader_feature_local_fragment _ _TOON_DISSOLVE ENABLE_CHARACTER_WEAPON_EFFECTS_ON WEAPONS_DISSOLVE CHARACTER_DISSOLVE_V2 ENABLE_CHARACTER_DIRECTION_DISSOLVE_ON
            #pragma shader_feature_local _ ENABLE_FACE_SDF_ON FACE_MAP_NEW_ON _PROP_SIMPLE
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            Cull [_CullMode]
            ZWrite On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex SurfaceVertex
            #pragma fragment SurfaceDepth
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma shader_feature_local _ CHARACTER_UBER_CRYSTAL ODETTE_CRYSTAL
            #pragma shader_feature_local_fragment _ _TOON_DISSOLVE ENABLE_CHARACTER_WEAPON_EFFECTS_ON WEAPONS_DISSOLVE CHARACTER_DISSOLVE_V2 ENABLE_CHARACTER_DIRECTION_DISSOLVE_ON
            #pragma shader_feature_local _ ENABLE_FACE_SDF_ON FACE_MAP_NEW_ON _PROP_SIMPLE
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            Cull [_CullMode]
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex SurfaceVertex
            #pragma fragment SurfaceDepth
            #pragma shader_feature_local _ CHARACTER_UBER_CRYSTAL ODETTE_CRYSTAL
            #pragma shader_feature_local_fragment _ _TOON_DISSOLVE ENABLE_CHARACTER_WEAPON_EFFECTS_ON WEAPONS_DISSOLVE CHARACTER_DISSOLVE_V2 ENABLE_CHARACTER_DIRECTION_DISSOLVE_ON
            #pragma shader_feature_local _ ENABLE_FACE_SDF_ON FACE_MAP_NEW_ON _PROP_SIMPLE
            ENDHLSL
        }
    }
}
