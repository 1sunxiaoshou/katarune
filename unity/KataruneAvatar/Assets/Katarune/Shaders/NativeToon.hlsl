#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Modules/ToonDissolve.hlsl"

TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
TEXTURE2D(_LightMapTex); SAMPLER(sampler_LightMapTex);
TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
TEXTURE2D(_PackedShadowRampTex); SAMPLER(sampler_PackedShadowRampTex);
TEXTURE2D(_MTMap); SAMPLER(sampler_MTMap);
#if defined(ENABLE_EMISSION_RAMP_COLOR_ON)
    TEXTURE2D(_EmissRampColorTex); SAMPLER(sampler_EmissRampColorTex);
#endif
TEXTURE2D(_MTSpecularRamp); SAMPLER(sampler_MTSpecularRamp);

#if defined(ODETTE_CRYSTAL)
    #define CHARACTER_UBER_CRYSTAL 1
#endif

float _KataruneStudyHDR;
float _KataruneSceneUI;
float _CharacterForceInShadow, _OutlineCorrectionWidth;
#if defined(NPC_MOON_FAIRY)
    TEXTURE2D(_BaseOneTexture); SAMPLER(sampler_BaseOneTexture);
    TEXTURE2D(_BaseOneRamp); SAMPLER(sampler_BaseOneRamp);
    TEXTURE2D(_StarTex); SAMPLER(sampler_StarTex);
    TEXTURE2D(_BlockHighlightMask); SAMPLER(sampler_BlockHighlightMask);
    TEXTURE2D(_StarMask); SAMPLER(sampler_StarMask);
    TEXTURE2D(_BrightLineTex); SAMPLER(sampler_BrightLineTex);
    TEXTURE2D(_BrightLineMask); SAMPLER(sampler_BrightLineMask);
    TEXTURE2D(_CharacterEmissionTwoColorTex); SAMPLER(sampler_CharacterEmissionTwoColorTex);
    TEXTURE2D(_CharacterEmissionTwoColorMask); SAMPLER(sampler_CharacterEmissionTwoColorMask);
#endif

CBUFFER_START(UnityPerMaterial)
    float _EnableCubeMap, _CubeMapBrightness;
    float _MainTexAlphaCutoff, _OutLineZOffset, _DrawBackFace, _EnableMatCap;
    float _MatCapIntensity, _MatCapSize, _UseCharacterShining, _UseCharacterShining_V2;
    float4 _ShiningColor, _ShiningColor_V2, _ShiningColor_V2_Far;
    float _ShiningColor_V2_DistanceMin, _ShiningColor_V2_DistanceMax;
    float4 _EmissionColor_MHY1, _EmissionColor_MHY2, _EmissionColor_MHY3;
    float4 _EmissionColor_MHY4, _EmissionColor_MHY5, _StockingsGradientDarkColor;
    float4 _StockingsGradientLightColor, _StockingsSecondShadowColor, _ShiningColor_ID2;
    float4 _ShiningColor_ID3, _ShiningColor_ID4, _ShiningColor_ID5;
    float _AOShadowWarpScale, _DummyFixedForNormal, _EmissionScaler1;
    float _EmissionScaler2, _EmissionScaler3, _EmissionScaler4;
    float _EmissionScaler5, _HairMapAntiAlias, _isNativeMainNormal;
    float _MTSpecularAO, _MTSpecularOffset, _MTSpecularShadowScale;
    float _NormalMapLayerEnum, _NormalMapOffset, _NormalMapScale;
    float _PackageNormalMapToggle, _SelectMatID, _shadowSoftRange;
    float _shadowSoftRange2, _shadowSoftRange3, _shadowSoftRange4;
    float _shadowSoftRange5, _UseBumpMap, _UseHairMap;
    float _useShadowSoft, _useShadowSoft2, _useShadowSoft3;
    float _useShadowSoft4, _useShadowSoft5, _UseShadowTransition;
    float _UseVertexRampWidth, _StockingsGradientLength, _StockingsGradientStrength;
    float _StockingsGradientTypeChoose, _StockingsLightRange, _StockingsSecondShadowRange;
    float _StockingsSecondShadowSoft, _StockingsShadowRange, _StockingsSpecularDistance;
    float _StockingsSpecularFade, _UseGradientStocking, _UseGradientStockingRampColor;
    float _UseSecondFresnel, _UseStockingWhite, _ShiningCameraOffset;
    float _ShiningColorBlend, _ShiningColorBlend_ID2, _ShiningColorBlend_ID3;
    float _ShiningColorBlend_ID4, _ShiningColorBlend_ID5, _ShiningDensity_ID2;
    float _ShiningDensity_ID3, _ShiningDensity_ID4, _ShiningDensity_ID5;
    float _ShiningFarNearBlend, _ShiningFrequencncy, _ShiningFrequencncy_ID2;
    float _ShiningFrequencncy_ID3, _ShiningFrequencncy_ID4, _ShiningFrequencncy_ID5;
    float _ShiningIntensity_ID2, _ShiningIntensity_ID3, _ShiningIntensity_ID4;
    float _ShiningIntensity_ID5, _ShiningMaxDistance, _ShiningNotUseMask;
    float _ShiningSize_ID2, _ShiningSize_ID3, _ShiningSize_ID4;
    float _ShiningSize_ID5, _ShiningSizeFar, _ShiningSizeNear;
    float _ShiningTiling_ID2, _ShiningTiling_ID3, _ShiningTiling_ID4;
    float _ShiningTiling_ID5, _UseID2Shining, _UseID3Shining;
    float _UseID4Shining, _UseID5Shining, _UseMultipleShining;
    float _UseShiningPhaseCenterClamp;
    float4 _ExactSpherePos, _InternalLightColor, _SpecCol;
    float4 _FresnelColor;
    float _Alpha, _AlphaCutCH, _BlendMode;
    float _ColorBlendHDRProtect, _CrystalMaskCH, _CubeMapDirInverseToggle;
    float _EmissionStrengthLerp, _EnableEmissionBloom, _EmissionBloomScale;
    float4 _NbrBaseColor;
    float _NbrBaseAOByLightmapG, _NbrRefBlur, _NbrRefScale;
    float _NbrRefTiling, _NbrRoughness, _NbrScale;
    float4 _EmissionBloomColor;
    float4 _MainTex_ST;
    float _EmissRampTexID, _EmissRampScaler, _EmissRampBeginThreshold;
    float4 _HitColor, _ElementRimColor;
    float _HitColorScaler, _HitColorFresnelPower;
    float4 _FrostFresnelColor, _FrostIceTint, _FrostPatternColor;
    float4 _FrostVtxMaskSmoothRange, _RefLumSmoothRange, _ShiningPatternColor;
    float _EnableFrostOverlay, _EnableShiningPattern, _FrostFresnelIntensity;
    float _FrostFresnelPower, _FrostIOR, _FrostNormalScale;
    float _FrostNormalTiling, _FrostPatternFresnelPower, _FrostPatternIntensity;
    float _FrostPatternTiling, _FrostPatternUseVtxMask, _FrostRefractRoughness;
    float _FrostUseBindPose, _RefIntensity, _ShiningEnvFrequency;
    float _ShiningEnvThreshold, _ShiningFresnelIntensity, _ShiningFresnelPow;
    float _ShiningPatternIntensity, _ShiningPatternPow, _ShiningPatternScale;
    float _EmissionFix, _EnableBaseOne, _EnableFakeDiamondInternalLight;
    float _EnablePBRLighting, _EnableRefraction, _ExactSphereMappingToggle;
    float _ExactSphereScale, _F0, _FaceToCamToggle;
    float _MatCapHueShift, _Metallic, _PowerExponent;
    float _RefractionIOR, _Roughness, _TexScale;
    float _UseInput, _EnableFresnel, _FresnelColorAdditive;
    float _FresnelInvert, _FresnelPower, _FresnelScale;
    float4 _OutlineWidthAdjustScales, _OutlineWidthAdjustZs;
    float _ContrastScale, _DesaturateScale, _MaxOutlineZOffset;
    float _OutlineOffsetBlockBChannel, _OutlineVertexColorPassthrough;
    float _PackedSparkles;
    float4 _SparkRotation, _SparkSaturation;
    float4 _SparkMinSize, _SparkMaxSize, _SparkThreshold, _SparkSoftness, _SparkStrength;
    float4 _SparkGrid0, _SparkGrid1, _SparkGrid2, _SparkGrid3;
    float4 _SparkTint0, _SparkTint1, _SparkTint2, _SparkTint3;
    float4 _SparkMask0, _SparkMask1, _SparkMask2, _SparkMask3;
    float _ShiningIntensity, _ShiningDensity, _ShiningSize, _ShiningTiling;
    float _ShiningIntensity_V2, _ShiningDensity_V2, _ShiningSize_V2, _ShiningTiling_V2;
    float _ShiningCustomIDMaskChannel_V2, _ShiningUVSwitch_V2, _UseShiningVColorMask_V2, _ShiningVColorMaskChannel_V2;
    float4 _AnisoSilkThreadMapST, _AnisoSilkSpecularColor;
    float _AnisoSilkUseThreadMapMask, _AnisoSilkMaskChannel, _AnisoSilkThreadUVSelect, _AnisoSilkAnisotropy;
    float _AnisoSilkSmoothnessMin, _AnisoSilkSmoothnessMax, _AnisoSilkSpecularIntensity, _AnisoSilkSpecularFinalIntensity;
    float4 _EmissionColor_MHY;
    float4 _Color;
    float4 _OutlineColor;
    float4 _SpecularColor;
    float4 _Color2;
    float4 _OutlineColor2;
    float4 _SpecularColor2;
    float4 _Color3;
    float4 _OutlineColor3;
    float4 _SpecularColor3;
    float4 _Color4;
    float4 _OutlineColor4;
    float4 _SpecularColor4;
    float4 _Color5;
    float4 _OutlineColor5;
    float4 _SpecularColor5;
    float4 _MTSharpLayerColor;
    float4 _MTSpecularColor;
    float _MTUseSpecularRamp;
    float4 _MTMapLightColor;
    float4 _MTMapDarkColor;
    float4 _MTShadowMultiColor;
    float4 _FirstShadowMultColor;
    float4 _CoolShadowMultColor;
    float4 _CoolShadowMultColor2;
    float4 _CoolShadowMultColor3;
    float _WriteFaceMatID, _WriteTransEyeMatID;
    float _ES_CharacterColorTone;
    float _ES_CharacterMainLightBrightness;
    float4 _SdfSpecA_RegionParams;
    float4 _SdfSpecA_UvBaseOffset;
    float4 _SdfSpecA_UvOffsetRegions;
    float4 _FirstShadowMultColor4;
    float4 _FirstShadowMultColor5;
    float4 _CoolShadowMultColor4;
    float4 _CoolShadowMultColor5;
    float _UseEyeMask, _UseFaceSDF, _UseFaceMapNew;
    float _FaceMapRotateOffset, _FaceMapSoftness, _FaceFlipFactor;
    float _NewShadowRampMin, _NewShadowRampMax, _EnableSdfSpecA;
    float _SdfSpecA_Strength, _SdfSpecA_Sharpness, _SdfSpecA_BacklightIntensity;
    float _SdfSpecA_UvSplitY, _SdfSpecA_Vertical, _SdfSpecA_FlipUv;
    float _SdfSpecA_InvertStrength, _UseCoolShadowColorOrTex, _FacialUVExpressionEnable;
    float _FacialExpIndex, _FacialExpEnable, _FacialExpAtlasRows;
    float _FacialExpSplitIndex, _FacialExpLeftIndex, _FacialExpRightHoriFlip;
    float _FacialExpRightScale, _FacialExpRightScaleX, _FacialExpRightScaleY;
    float _FacialExpRightOffsetX, _FacialExpRightOffsetY, _FacialExpRightRotateAngle;
    float _FacialExpRightRotateSpeed, _FacialExpMirror, _FacialExpLeftHoriFlip;
    float _FacialExpLeftScale, _FacialExpLeftScaleX, _FacialExpLeftScaleY;
    float _FacialExpLeftOffsetX, _FacialExpLeftOffsetY, _FacialExpLeftRotateAngle;
    float _FacialExpLeftRotateSpeed, _FacialExpAdditionEnable, _FacialExpAdditionIndex;
    float _FacialExpAdditionSplitIndex, _FacialExpAdditionLeftIndex, _FacialExpAdditionRightHoriFlip;
    float _FacialExpAdditionRightScale, _FacialExpAdditionRightScaleX, _FacialExpAdditionRightScaleY;
    float _FacialExpAdditionRightOffsetX, _FacialExpAdditionRightOffsetY, _FacialExpAdditionRightRotateAngle;
    float _FacialExpAdditionRightRotateSpeed, _FacialExpAdditionMirror, _FacialExpAdditionLeftHoriFlip;
    float _FacialExpAdditionLeftScale, _FacialExpAdditionLeftScaleX, _FacialExpAdditionLeftScaleY;
    float _FacialExpAdditionLeftOffsetX, _FacialExpAdditionLeftOffsetY, _FacialExpAdditionLeftRotateAngle;
    float _FacialExpAdditionLeftRotateSpeed, _FacialExpShadowThreshold, _FacialExpShadowSoftness;
    float _FacialExpShadowStrength;
    float4 _FaceBlushColor;
    float4 _FaceDirection;
    float4 _HeadRight;
    float4 _FirstShadowMultColor2;
    float4 _FirstShadowMultColor3;
    float4 _SdfThresholdClamp;
    float4 _StockingsSpecularColor;
    float4 _StockingsSpecularDetailColor;
    float4 _StockingsLightColor;
    float4 _StockingsLightDarkColor;
    float4 _StockingsShadowColor;
    float4 _StockingsDetailPattenColor;
    float _CullMode, _UseBackFaceUV2, _BumpScale, _UseLightMapColorAO;
    float _UseShadowRamp;
    float _ShadowTransitionRange, _ShadowTransitionSoftness;
    float _ShadowTransitionRange2, _ShadowTransitionSoftness2;
    float _ShadowTransitionRange3, _ShadowTransitionSoftness3;
    float _ShadowTransitionRange4, _ShadowTransitionSoftness4;
    float _ShadowTransitionRange5, _ShadowTransitionSoftness5;
    float _UseVertexColorAO, _LightArea, _ShadowRampWidth, _BackFaceLighting;
    float _MainTexAlphaUse, _EmissionScaler, _OutlineWidth, _OutLineIntensity;
    float _SpecMulti, _Shininess, _SpecOpacity, _UseMaterial2;
    float _SpecMulti2, _Shininess2, _SpecOpacity2, _UseMaterial3;
    float _SpecMulti3, _Shininess3, _SpecOpacity3, _UseMaterial4;
    float _SpecMulti4, _Shininess4, _SpecOpacity4, _UseMaterial5;
    float _SpecMulti5, _Shininess5, _SpecOpacity5, _SpecualrInShaow;
    float _MetalMaterial, _MTMapBrightness, _MTMapTileScale, _MTShininess;
    float _MTSpecularScale, _MTSpecularAttenInShadow, _MTSharpLayerOffset, _FaceBlushStrength;
    float _FaceSdfShadowSharpness, _OutLineIntensity2, _OutLineIntensity3, _OutLineIntensity4;
    float _OutLineIntensity5, _NewFaceShadowOffset, _UseCharacterStockings, _StockingsDetailScale;
    float _StockingsDetailTilingNear, _StockingsDetailPattenTiling, _StockingsDetailPattenScale, _StockingsSpecularShift;
    float _StockingsSpecularRange, _StockingsSpecularSharpe, _StockingsSpecularScale, _StockingsSpecularDetailRange;
    float _StockingsSpecularDetailSharpe, _StockingsSpecularDetailScale, _StockingsLightScale, _StockingsLightScaleInShadow;
    float4 _DissolveTex_ST;
    float4 _DissolveEdgeColor;
    float4 _DissolveSpeed;
    float4 _DissolveMap, _DissolveAxis;
    float4 _DynamicEmissionColor;
    float _DissolveProgress;
    float _DissolveEdgeWidth;
    float _DissolveDirection;
    float _UsingDitherAlpha, _DitherAlpha, _TextureBiasWhenDithering;
    float _DynamicEmission;
    float4 _WeaponPatternTex_ST, _WeaponDissolveTex_ST;
    float4 _ScanPatternTex_ST, _ScanColor;
    float _ScanColorScaler, _ScanDirection_Switch, _ScanSpeed;
    float4 _WeaponPatternColor, _SkillEmisssionColor;
    float _WeaponDissolveValue, _DissolveDirection_Toggle, _Pattern_Speed;
    float _SkillEmisssionPower, _SkillEmissionScaler;
    float _EmissionMaskID2, _KeepWeaponEffectsOverEmission;
    float4 _CharacterDirectionDissolveDir, _CharacterDirectionDissolveEdgeColor, _CharacterDirectionDissolveTexST;
    float4 _CharacterDissolveV2EdgeColor, _CharacterDissolveV2TexST, _NoiseRandomNoiseUVMask;
    float4 _NoiseTexMaskST, _NoiseTexST, _NoiseTexUVRandomST;
    float _CharacterDirectionDissolveEdgeColorFade, _CharacterDirectionDissolveEdgeColorWidth, _CharacterDirectionDissolveEdgeRampToggle;
    float _CharacterDirectionDissolveMode, _CharacterDirectionDissolveTexChannelSwitch, _CharacterDirectionDissolveTexWeight;
    float _CharacterDirectionDissolveTex_Uspeed, _CharacterDirectionDissolveTex_Vspeed, _CharacterDirectionDissolveUVSwitch;
    float _CharacterDirectionDissolveVal, _CharacterDissolveV2EdgeColorFade, _CharacterDissolveV2EdgeColorWidth;
    float _CharacterDissolveV2TexChannelInvert, _CharacterDissolveV2TexChannelSwitch, _CharacterDissolveV2TexUVSwitch;
    float _CharacterDissolveV2Tex_Uspeed, _CharacterDissolveV2Tex_Vspeed, _CharacterDissolveV2Val;
    float _EnableCharacterDirectionDissolve, _EnableCharacterDissolveV2, _EnableNoiseTex;
    float _NoiseIntensityOnCharacterDirectionDissolve, _NoiseIntensityOnCharacterDissolveV2, _NoiseMaskToggle;
    float _NoiseMask_Brightness, _NoiseMask_Offset, _NoiseRandomNoiseIntensity;
    float _NoiseRandomNoiseSeed, _NoiseRandomNoiseToggle, _NoiseTexChannelSwitch;
    float _NoiseTexMaskChannelSwitch, _NoiseTexUVRandomToggle, _NoiseTexUVSwitch;
    float _NoiseTex_Uspeed, _NoiseTex_Vspeed, _Noise_Brightness;
    float _Noise_Offset, _TurbulentDistanceScale;
    // Character_Uber_NPC_MoonFairy
    float _BaseOneSwitchTex;
    float4 _BaseOneTextureST;
    float _RampID;
    float _BaseOneUVSwitch;
    float _BaseOneUSpeed;
    float _BaseOneVSpeed;
    float _StarEmissionStrength;
    float4 _StarTexST;
    float _StarTexChannelSwitch;
    float4 _StarTexSpeed;
    float4 _StarColor;
    float _StarFlickToggle;
    float4 _StarFlickColor;
    float _StarFlickRange;
    float _BlockHighlightViewWeight;
    float _BlockHighlightRange;
    float _BlockHighlightSoftness;
    float4 _BlockHighlightColor;
    float _BrightLineTexChannelSwitch;
    float _BrightLineMaskChannelSwitch;
    float4 _BrightLineMaskSpeed;
    float4 _BrightLineColor;
    float _BrightLineMaskContrast;
    float _FresnelPower_CopyID_1;
    float _FresnelScale_CopyID_1;
    float4 _FresnelColor_CopyID_1;
    float _FresnelColorAdditive_CopyID_1;
    float _FresnelInvert_CopyID_1;
    float _EnableColorBlend;
    float _EnableColorBlend_CopyID_1;
    float _UseInput_CopyID_1;
    float _Alpha_CopyID_1;
    float _BlendMode_CopyID_1;
    float _EnableColorBlend_CopyID_2;
    float _UseInput_CopyID_2;
    float _Alpha_CopyID_2;
    float _BlendMode_CopyID_2;
    float _EnableColorBlend_CopyID_3;
    float _UseInput_CopyID_3;
    float _Alpha_CopyID_3;
    float _BlendMode_CopyID_3;
    float _CharacterEmissionTwoColorTexUVSwitch;
    float4 _CharacterEmissionTwoColorTexST;
    float _CharacterEmissionTwoColorTexBias;
    float _CharacterEmissionTwoColorTexChannelSwitch;
    float4 _CharacterEmissionColorLight;
    float4 _CharacterEmissionColorDark;
    float _CharacterEmissionTwoColorTexGradientOffset;
    float _CharacterEmissionTwoColorTexGradientSoftness;
    float _CharacterEmissionTwoColorEmissionStrength;
    float _CharacterEmissionTwoColorMaskUVSwitch;
    float4 _CharacterEmissionTwoColorMaskST;
    float _CharacterEmissionTwoColorMaskBias;
    float _CharacterEmissionTwoColorMaskChannelSwitch;
    float _CharacterEmissionTwoColorMaskBrightne;
CBUFFER_END

#if defined(ENABLE_CHARACTER_WEAPON_EFFECTS_ON) || defined(WEAPONS_DISSOLVE)
#include "Modules/WeaponEffects.hlsl"
#endif

struct Attributes
{
    float3 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float4 color : COLOR;
    float2 uv : TEXCOORD0;
    float2 backUV : TEXCOORD1;
    float2 fabricUV : TEXCOORD2;
#if defined(ODETTE_PARTNER)
    float2 normalYZ : TEXCOORD3;
#elif defined(NPC_MOON_FAIRY)
    float2 uv3 : TEXCOORD3;
#endif
};

struct Surface
{
    float4 positionCS : SV_POSITION;
    float4 uv : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    float3 normalWS : TEXCOORD2;
    float4 vertexColor : TEXCOORD3;
    float2 fabricUV : TEXCOORD4;
    float halfLight : TEXCOORD5;
#if defined(CHARACTER_UBER_CRYSTAL) || defined(ODETTE_PARTNER) || defined(ODETTE_BODY) || defined(NPC_MOON_FAIRY)
    float3 viewWS : TEXCOORD6;
#endif
#if defined(ODETTE_PARTNER)
    float3 bindNormal : TEXCOORD7;
#elif defined(NPC_MOON_FAIRY)
    float4 rawUV : TEXCOORD7;
    float2 uv3 : TEXCOORD8;
    float4 screen : TEXCOORD9;
#endif
};

#if defined(ENABLE_FACE_SDF_ON) || defined(FACE_MAP_NEW_ON)
// The UV3 tag chooses complementary triangle sets for the neutral and atlas eyes.
bool HideExpressionLayer(Attributes input)
{
    return _FacialUVExpressionEnable > 0 && ((input.fabricUV.x > 0.05) != (_FacialExpEnable > 0));
}
#endif

Surface SurfaceVertex(Attributes input)
{
    Surface o;
    o.positionWS = TransformObjectToWorld(input.positionOS);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    o.normalWS = TransformObjectToWorldNormal(input.normalOS);
    o.uv = float4(input.uv, input.backUV) * _MainTex_ST.xyxy + _MainTex_ST.zwzw;
    o.vertexColor = input.color;
    o.fabricUV = input.fabricUV;
#if defined(ODETTE_PARTNER)
    o.bindNormal = float3(input.fabricUV.y, input.normalYZ);
#elif defined(NPC_MOON_FAIRY)
    o.rawUV = float4(input.uv, input.backUV);
    o.uv3 = input.uv3;
    o.screen = ComputeScreenPos(o.positionCS);
#endif
#if defined(CHARACTER_UBER_CRYSTAL) || defined(ODETTE_PARTNER) || defined(ODETTE_BODY) || defined(NPC_MOON_FAIRY)
    // These programs interpolate a per-vertex unit ray as TEXCOORD4 in the source.
    o.viewWS = SafeNormalize(_WorldSpaceCameraPos - o.positionWS);
#endif
    o.halfLight = dot(o.normalWS, GetMainLight().direction) * 0.4975 + 0.5;
#if defined(ENABLE_FACE_SDF_ON) || defined(FACE_MAP_NEW_ON)
    if (HideExpressionLayer(input)) o.positionCS = float4(0, 0, 0, 1);
#endif
    return o;
}

// The mask codes are permuted. An enabled region selects the same row for tint, gloss and ink.
int Region(float mask)
{
    if (mask >= 0.8) return _UseMaterial2 > 0.5 ? 2 : 1;
    if (mask >= 0.6) return _UseMaterial5 > 0.5 ? 5 : 1;
    if (mask >= 0.4) return _UseMaterial3 > 0.5 ? 3 : 1;
    if (mask >= 0.2) return _UseMaterial4 > 0.5 ? 4 : 1;
    return 1;
}

struct Finish
{
    float3 tint;
    float3 ink;
    float inkMix;
    float3 highlight;
    float gloss;
    float albedoMix;
};

Finish SelectFinish(int id)
{
    Finish material;
    if (id == 2)
    {
        material.tint = _Color2.rgb;
        material.ink = _OutlineColor2.rgb;
        material.inkMix = _OutLineIntensity2;
        material.highlight = _SpecularColor2.rgb * _SpecMulti2;
        material.gloss = _Shininess2;
        material.albedoMix = _SpecOpacity2;
    }
    else if (id == 3)
    {
        material.tint = _Color3.rgb;
        material.ink = _OutlineColor3.rgb;
        material.inkMix = _OutLineIntensity3;
        material.highlight = _SpecularColor3.rgb * _SpecMulti3;
        material.gloss = _Shininess3;
        material.albedoMix = _SpecOpacity3;
    }
    else if (id == 4)
    {
        material.tint = _Color4.rgb;
        material.ink = _OutlineColor4.rgb;
        material.inkMix = _OutLineIntensity4;
        material.highlight = _SpecularColor4.rgb * _SpecMulti4;
        material.gloss = _Shininess4;
        material.albedoMix = _SpecOpacity4;
    }
    else if (id == 5)
    {
        material.tint = _Color5.rgb;
        material.ink = _OutlineColor5.rgb;
        material.inkMix = _OutLineIntensity5;
        material.highlight = _SpecularColor5.rgb * _SpecMulti5;
        material.gloss = _Shininess5;
        material.albedoMix = _SpecOpacity5;
    }
    else
    {
        material.tint = _Color.rgb;
        material.ink = _OutlineColor.rgb;
        material.inkMix = _OutLineIntensity;
        material.highlight = _SpecularColor.rgb * _SpecMulti;
        material.gloss = _Shininess;
        material.albedoMix = _SpecOpacity;
    }
    return material;
}

#include "Modules/ToonLighting.hlsl"

void ClipAlbedo(float alpha)
{
#if !defined(ENABLE_CHARACTER_WEAPON_EFFECTS_ON)
    if (_MainTexAlphaUse == 1) clip(alpha - _MainTexAlphaCutoff);
#endif
}

float MaskChannel(float4 value, float channel)
{
    return value[clamp((int)channel, 0, 3)];
}

float2 DetailUV(Surface input, float2 uv, float index)
{
    if (index == 1) return input.uv.zw;
    if (index == 2) return input.fabricUV;
    return uv;
}

#if defined(CHARACTER_DISSOLVE_V2) || defined(ENABLE_CHARACTER_DIRECTION_DISSOLVE_ON)
    #include "Modules/CharacterDissolve.hlsl"
#elif defined(_TOON_DISSOLVE)
    TEXTURE2D(_DissolveTex); SAMPLER(sampler_DissolveTex);

    // The contour must clip against the same field as the body, including
    // secondary UVs. Visibility at the endpoints is independent of texture noise.
    float ToonDissolveEdge(float2 uv0, float2 uv1)
    {
        if (_DissolveProgress >= 1) discard;
        float2 uv = _DissolveMap.x > .5 ? uv1 : uv0;
        float2 scroll = uv * _DissolveTex_ST.xy + _DissolveTex_ST.zw + _Time.y * _DissolveSpeed.xy;
        float field = SampleDissolveChannel(SAMPLE_TEXTURE2D(_DissolveTex, sampler_DissolveTex, scroll), _DissolveSpeed.z);
        if (_DissolveMap.y > .5) field = 1 - field;
        float direction = dot(uv, _DissolveAxis.xy);
        field = lerp(field, lerp(direction, field, _DissolveMap.z), saturate(_DissolveDirection));
        float edge = field - _DissolveProgress;
        clip(edge);
        return edge;
    }
#endif

#if defined(ENABLE_FACE_SDF_ON) || defined(FACE_MAP_NEW_ON)
    #include "Modules/ToonFace.hlsl"
#else
    #if defined(_TOON_STOCKINGS)
        #include "Modules/ToonStockings.hlsl"
    #endif
    #if defined(MARIONETTE_NEW_SHINING) || defined(STOCKINGS_NEW_SHINING)
        #define _TOON_SHINING 1
    #endif
    #if defined(_TOON_SHINING)
        #include "Modules/ToonShining.hlsl"
    #endif
    #if defined(_TOON_REFLECTION) || defined(_TOON_SILK) || defined(CHARACTER_UBER_CRYSTAL) || defined(ODETTE_BODY)
        #include "Modules/ToonMatCap.hlsl"
    #endif
    #if defined(ODETTE_BODY) || defined(ODETTE_BODY01) || defined(ODETTE_DRESS01)
        #include "Modules/OdetteShining.hlsl"
    #endif
    #if defined(ODETTE_BODY)
        #include "Modules/OdetteSilk.hlsl"
    #endif
#endif

#if defined(ODETTE_PARTNER)
    #include "Modules/OdettePartner.hlsl"
#endif

#if defined(NPC_MOON_FAIRY)
    #include "Modules/MoonFairy.hlsl"
#endif

float3 CharacterTone(float3 color)
{
    float gray = dot(color, float3(0.039682, 0.458022, 0.006097));
    color = lerp(color, gray, _DesaturateScale);
    return (color - 0.5) * (1 + _ContrastScale) + 0.5;
}

// SceneUISetup -> EnviroUISceneSetting -> ESP_UI_01_CharacterLight.
// HYBRIDDEFERRED stores normalized color and a separate sqrt(HDR / 20).
// SDF glints and Shining contribute to the latter even below white.
// Internal-DeferredShading then limits non-emissive peaks (IDs 4 and 22).
float3 ResolveSceneUI(float3 color, float extraPeak, float emissionWeight)
{
    float peak = max(1, max(color.r, max(color.g, color.b)));
    // Character_Base_Uber can replace the stored peak and force the
    // emissive weight to one, after normalization and before contrast.
    if (_EnableEmissionBloom > 0)
        return CharacterTone(color / peak * _EmissionBloomColor.rgb) * clamp(_EmissionBloomScale, 0, 20);
    float stored = min(peak + max(extraPeak, 0), 20);
    float3 decoded = CharacterTone(color / peak) * stored;
    float decodedPeak = max(1, max(decoded.r, max(decoded.g, decoded.b)));
    return decoded * lerp(min(1, 1.1 / decodedPeak), 1, emissionWeight);
}

float4 SurfaceFragment(Surface input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
{
    // Cull Off can also select a one-sided lighting program (e.g. Character_Uber_Crystal).
    bool front = _DrawBackFace == 0 || IS_FRONT_VFACE(facing, true, false);
    float2 uv = !front && _UseBackFaceUV2 > 0.5 ? input.uv.zw : input.uv.xy;
    if (_UsingDitherAlpha != 0 && _DitherAlpha < 0.95) ApplyDitherAlpha(input.positionCS.xy, _DitherAlpha);
#if defined(_TOON_DISSOLVE)
    float3 dissolveEdgeGlow = 0;
    float dissolveEdgeBand = 0;
    if (_DissolveProgress > 0.0001)
    {
        float dissEdge = ToonDissolveEdge(uv, input.uv.zw);
        float softness = _DissolveMap.w > 0 ? max(fwidth(dissEdge), _DissolveMap.w) : _DissolveEdgeWidth;
        dissolveEdgeBand = 1 - smoothstep(_DissolveEdgeWidth - softness, _DissolveEdgeWidth + .0001, dissEdge);
        dissolveEdgeGlow = _DissolveEdgeColor.rgb * _DissolveEdgeColor.a;
    }
#endif
#if defined(ENABLE_FACE_SDF_ON) || defined(FACE_MAP_NEW_ON)
    uv = input.uv.xy;
    float2 mainUV = _FacialUVExpressionEnable > 0 ? input.uv.zw : uv;
#else
    float2 mainUV = uv;
#endif
    // HYBRIDDEFERRED uses this bias for the base and light maps only.
    // The face field, normal map, expression atlas and ramps retain their own LOD.
    float bias = _TextureBiasWhenDithering - 1;
    float4 albedo = SAMPLE_TEXTURE2D_BIAS(_MainTex, sampler_MainTex, mainUV, bias);
    ClipAlbedo(albedo.a);
#if defined(_PROP_SIMPLE)
    // Character_Base_Uber and Base without TOON_LIGHTMAP_ON use half
    // specular strength, neutral AO, a half specular threshold and region 1.
    float4 mask = float4(0.5, 0.5, 0.5, 0);
#else
    float4 mask = SAMPLE_TEXTURE2D_BIAS(_LightMapTex, sampler_LightMapTex, uv, bias);
#endif
    Light key = GetMainLight();
    float3 L = SafeNormalize(key.direction);
    float3 N = front ? input.normalWS : -input.normalWS;
    float3 color;
    float3 emission = 0;
#if defined(ENABLE_FACE_SDF_ON) || defined(FACE_MAP_NEW_ON)
    float extraPeak;
    color = ShadeFace(albedo, input, L, SafeNormalize(N), mask, extraPeak);
    float emissionWeight = 0;
    N = _FaceDirection.xyz;
#else
    int id = Region(mask.a);
    Finish finish = SelectFinish(id);
    float3 base = albedo.rgb * finish.tint;
    float4 bump = SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv);
    bool strand = _UseHairMap > 0 && (_SelectMatID == 0 || id == _SelectMatID);
    float ao = strand ? (_HairMapAntiAlias > 0 && bump.r < 0.25 ? 0 : bump.r) : mask.g;
    ToonBasis frame = ToonFrame(N, input.positionWS, uv);
    float3 mapped = DetailNormal(frame, N, uv, strand ? float2(0.5, 0.5) : bump.rg);
    bool fabric = false;
#if defined(_TOON_STOCKINGS)
    fabric = StockingRegion(mask.a);
    if (fabric) mapped = StockingNormal(frame, N, mapped, input.fabricUV, mask.b);
#endif
    N = SafeNormalize(mapped);
    float halfLight = _UseBumpMap != 0 ? 0.5 + 0.4975 * dot(N, L) : input.halfLight;
    ToonShadow shadow = ToonShadowAt(halfLight, ao, input.vertexColor.rg, front, strand, id);
    float3 V = SafeNormalize(_WorldSpaceCameraPos - input.positionWS);
    float3 H = SafeNormalize(V + L);
    ToonLight surface;
    bool metal = _MetalMaterial > 0.5 && mask.r > 0.9 && !fabric;
#if defined(ENABLE_CHARACTER_NBRBASE_ON)
    bool nbr = mask.a >= 0.8;
    metal = metal && !nbr;
#endif
    if (metal)
        surface = ShadeMetal(base, N, L, V, H, mask.b, shadow);
    else
        surface = ShadeCloth(base, N, H, mask.rgb, id, finish, shadow);
#if defined(_TOON_STOCKINGS)
    if (fabric)
        surface = Fabric(surface, input.fabricUV, N, L, V, mask.rgb, distance(_WorldSpaceCameraPos, input.positionWS));
#endif
#if defined(ENABLE_CHARACTER_NBRBASE_ON)
    if (nbr) surface.specular += NbrSpecular(base, mask.rgb, N, L, H);
#endif
    color = surface.diffuse + surface.specular;
#if defined(_TOON_REFLECTION)
    color += Reflections(base, N, V);
#endif
#if defined(_TOON_SILK)
    color += SilkHighlight(input, uv, N, H) * shadow.ramp;
#endif
    float extraPeak = 0;
#if defined(_TOON_SHINING)
    float3 sparkle = Shining(input, uv, mask.rgb, bump, N, H);
    color += sparkle;
    extraPeak = max(sparkle.r, max(sparkle.g, sparkle.b));
#endif
#if defined(ENABLE_CHARACTER_WEAPON_EFFECTS_ON)
    float2 strip = WeaponStrip(input.uv.zw);
    clip(strip.r - 0.001);
    float3 weapon = WeaponGlow(input.uv.zw, strip.g, dot(N, V), mask.a >= 0.8);
    bool emissive = _MainTexAlphaUse == 1 && albedo.a > 0.01;
#else
    bool emissive = _MainTexAlphaUse == 2 && albedo.a > 0.01;
#endif
    float emissionWeight = emissive ? albedo.a : 0;
    if (emissive)
    {
        float3 glow = EmissionByRegion(base, id);
        if (_EmissionFix >= 0.5) glow += surface.specular;
        emission = albedo.a * glow;
        color *= 1 - albedo.a;
    }
#if defined(ENABLE_EMISSION_RAMP_COLOR_ON)
    float2 rampUV = float2(emissionWeight, _EmissRampTexID);
    float3 ramp = SAMPLE_TEXTURE2D(_EmissRampColorTex, sampler_EmissRampColorTex, rampUV).rgb;
    emissionWeight = step(_EmissRampBeginThreshold, emissionWeight);
    if (emissionWeight > 0)
    {
        color = 0;
        emission = ramp * base * _EmissRampScaler;
    }
#endif
#if defined(ENABLE_CHARACTER_WEAPON_EFFECTS_ON)
    emission += weapon * (emissive && _KeepWeaponEffectsOverEmission <= 0.5 ? 1 - albedo.a : 1);
    emissionWeight = saturate(albedo.a + weapon.r);
#elif defined(WEAPONS_DISSOLVE)
    float2 strip = WeaponStrip(input.uv.zw);
    clip(strip.r - 0.001);
    float pattern = WeaponPattern(input.uv.zw, strip.g, dot(N, V));
    float3 glow = WeaponSkill(dot(N, V)) + WeaponScan(input.uv.zw);
    emission += pattern * _WeaponPatternColor.rgb + glow;
    // WeaponsDissolve adds the uncolored pattern to the bloom mask.
    emissionWeight = saturate(emissionWeight + pattern + glow.r);
#endif
#if defined(CHARACTER_UBER_CRYSTAL)
    // Crystal blending follows emission, including for non-linear modes such as Overlay.
    float3 crystal = ApplyCrystal(input, N, L, V, id, bump, color + emission);
    float weight = emissive ? albedo.a : 0;
    emission = crystal * weight;
    color = crystal - emission;
#elif defined(NPC_MOON_FAIRY)
    float3 fairy = MoonFairySurface(input, L, base, color + emission, emissionWeight);
    emission = fairy * emissionWeight;
    color = fairy - emission;
#endif
#if defined(CHARACTER_DISSOLVE_V2) || defined(ENABLE_CHARACTER_DIRECTION_DISSOLVE_ON)
    float4 edge = CharacterDissolve(input.uv, input.fabricUV, input.positionWS, input.positionCS);
    color *= 1 - edge.a;
    emission = lerp(emission, edge.rgb, edge.a);
    emissionWeight = lerp(emissionWeight, 1, edge.a);
#endif
#if defined(ODETTE_PARTNER)
    float3 bindPos = float3(input.uv.zw, input.fabricUV.x);
    float3 view = SafeNormalize(input.viewWS);
    float3 original = color + emission;
    if (_EnableFrostOverlay > 0.5)
        color = FrostOverlay(input, original, N, view, bindPos) - emission;
    if (_EnableShiningPattern > 0.5)
    {
        float3 shine = PartnerShining(bindPos, original, N, view);
        emission += shine;
        emissionWeight += max(shine.r, max(shine.g, shine.b));
    }
#endif
    // These variants accumulate a separate emissive weight for every layer.
#if defined(ODETTE_BODY) || defined(ODETTE_BODY01) || defined(ODETTE_DRESS01)
    #if defined(ODETTE_BODY)
        color += OdetteSilk(input, N, L, color + emission, mask.rgb);
        OdetteShine sparkle = OdetteBodyShining(input, bump.b, mask.b);
    #else
        OdetteShine sparkle = OdetteShining(input, bump.b, N, V, L);
    #endif
    color += sparkle.light;
    emissionWeight += sparkle.emission;
#endif
    // Base and Character_Base_Uber use the larger of the two rim tints per channel.
    float3 hitTint = max(_HitColor.rgb, _ElementRimColor.rgb);
    if (any(hitTint != 0))
        emission += hitTint * _HitColorScaler * pow(max(0.0001, 1 - saturate(dot(N, V))), _HitColorFresnelPower);
#endif
    float3 lit;
    if (_KataruneSceneUI > 0)
    {
        emissionWeight = lerp(emissionWeight, 1, _EmissionStrengthLerp);
        lit = ResolveSceneUI(color + emission, extraPeak, emissionWeight);
    }
    else lit = CharacterTone(color * (key.color + max(0, SampleSH(N))) + emission);
#if defined(_TOON_DISSOLVE)
    lit = lerp(lit, dissolveEdgeGlow, dissolveEdgeBand);
    if (_DynamicEmission > 0.0001)
        lit += _DynamicEmissionColor.rgb * _DynamicEmission;
#endif
    if (_KataruneStudyHDR > 0.5) return float4(lit, 1);
    // Keep the original SDR comparison when the HDR resolve is absent.
    float3 excess = max(lit - 0.8, 0);
    return float4(min(lit, 0.8) + excess / (1 + 5 * excess), 1);
}

#include "Modules/ToonOutline.hlsl"

struct Contour
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float2 uv1 : TEXCOORD1;
    float2 uv2 : TEXCOORD2;
    float3 positionWS : TEXCOORD3;
    float3 ink : COLOR;
};

Contour ContourVertex(Attributes input)
{
    Contour o;
    o.positionCS = OutlinePosition(input);
#if defined(ENABLE_FACE_SDF_ON) || defined(FACE_MAP_NEW_ON)
    if (HideExpressionLayer(input)) o.positionCS = float4(0, 0, 0, 1);
#endif
    o.uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
    o.uv1 = input.backUV * _MainTex_ST.xy + _MainTex_ST.zw;
    o.uv2 = input.fabricUV;
    o.positionWS = TransformObjectToWorld(input.positionOS);
    o.ink = _OutlineVertexColorPassthrough > 0.5 ? input.color.rgb : _OutlineColor.rgb;
    return o;
}

float4 ContourFragment(Contour input) : SV_Target
{
#if defined(ENABLE_CHARACTER_WEAPON_EFFECTS_ON) || defined(WEAPONS_DISSOLVE)
    clip(WeaponStrip(input.uv1).r - 0.001);
#elif defined(CHARACTER_DISSOLVE_V2) || defined(ENABLE_CHARACTER_DIRECTION_DISSOLVE_ON)
    CharacterDissolve(float4(input.uv, input.uv1), input.uv2, input.positionWS, input.positionCS);
#endif
#if defined(ENABLE_FACE_SDF_ON) || defined(FACE_MAP_NEW_ON)
    ClipFaceMask(input.uv);
#endif
    if (_UsingDitherAlpha != 0 && _DitherAlpha < 0.95) ApplyDitherAlpha(input.positionCS.xy, _DitherAlpha);
#if defined(_TOON_DISSOLVE)
    if (_DissolveProgress > 0.0001)
    {
        ToonDissolveEdge(input.uv, input.uv1);
    }
#endif
#if defined(_PROP_SIMPLE)
    float mask = 0;
#else
    float mask = SAMPLE_TEXTURE2D(_LightMapTex, sampler_LightMapTex, input.uv).a;
#endif
    float4 texel = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
    ClipAlbedo(texel.a);
    float3 diffuse = texel.rgb;
    Finish material = SelectFinish(Region(mask));
#if defined(CHARACTER_UBER_CRYSTAL)
    if (_EnableBaseOne != 0 && _AlphaCutCH != 2)
    {
        float4 packed = SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv);
        clip(0.499 - (_AlphaCutCH == 0 ? packed.a : packed.b));
    }
#endif
    bool regions = _UseMaterial2 != 0 || _UseMaterial3 != 0 || _UseMaterial4 != 0 || _UseMaterial5 != 0;
    float3 ink = regions ? material.ink * material.tint : input.ink;
    return float4(CharacterTone(lerp(ink, 0.2 * diffuse, material.inkMix)), 1);
}
