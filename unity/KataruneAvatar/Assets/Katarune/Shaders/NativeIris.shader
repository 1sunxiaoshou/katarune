Shader "miHoYo/Avatar/Character_Eye_Uber"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Main Tex", 2D) = "white" {}
        _EyeInShadowTintColor ("Eye In Shadow Tint Color", Color) = (1,1,1,1)
        _EyeInShadowTintNightIntensity ("Eye In Shadow Tint Night Intensity", Float) = 0
        _EyeInShadowTintLightDirIntensity ("Eye In Shadow Tint Light Dir Intensity", Float) = 0
        [NoScaleOffset] _EyeMaskWithMatcap ("Eye Mask With Matcap", 2D) = "white" {}
        _EyeMaskRemap ("Eye Mask Remap", Vector) = (0,1,0,0)
        _RefractionSettings ("Refraction Settings", Float) = 0
        _isUVMirror ("is UVMirror", Float) = 0
        _ParallaxScale ("Parallax Scale", Float) = 0.100000001
        _EyeDiscCenter ("Eye Disc Center", Vector) = (0.5,0.5,0,0)
        _EyeDiscRadius ("Eye Disc Radius", Float) = 0.5
        _DepthPower ("Depth Power", Float) = 2
        _UV1IrisCenter ("UV1 Iris Center", Vector) = (0.5,0.5,0,0)
        _UV1IrisScale ("UV1 Iris Scale", Vector) = (1,1,0,0)
        _EyeDiscFeather ("Eye Disc Feather", Float) = 0.02
        _CausticsSettings ("Caustics Settings", Float) = 0
        _CausticCenter ("Caustic Center", Vector) = (0.5,0.5,0,0)
        [HDR] _CausticColor ("Caustic Color", Color) = (1,1,1,1)
        _CausticAngleResponse ("Caustic Angle Response", Float) = 1
        _CausticLightInfluence ("Caustic Light Influence", Float) = 0
        _CausticDirectionSharpness ("Caustic Direction Sharpness", Float) = 2
        _CausticLightDirectionOffset ("Caustic Light Direction Offset", Vector) = (0,0,0,0)
        _CausticFrontBackTransition ("Caustic Front Back Transition", Float) = 0.5
        _CausticBackLightMin ("Caustic Back Light Min", Float) = 0
        _CausticBinary ("Caustic Binary", Float) = 0
        _CausticThreshold ("Caustic Threshold", Float) = 0.5
        _UseNoiseRadialCaustic ("Use Noise Radial Caustic", Float) = 0
        [NoScaleOffset] _NoiseRadialCausticMap ("Noise Radial Caustic Map", 2D) = "white" {}
        _NoiseRadialSpeed ("Noise Radial Speed", Float) = 1
        _NoiseRadialTiling ("Noise Radial Tiling", Vector) = (2,2,0,0)
        _NoiseRadialIntensity ("Noise Radial Intensity", Float) = 1
        _NoiseRadialFlipU ("Noise Radial Flip U", Float) = 0
        _NoiseRadialFlipV ("Noise Radial Flip V", Float) = 0
        _UseViewRotation ("Use View Rotation", Float) = 0
        _ViewRotationSensitivity ("View Rotation Sensitivity", Float) = 1
        _CausticUseRefractedUV ("Caustic Use Refracted UV", Float) = 1
        _MatcapSettings ("Matcap Settings", Float) = 0
        [HDR] _EyeMatcapTint ("Eye Matcap Tint", Color) = (1,1,1,1)
        _EyeMatcapBlendMode ("Eye Matcap Blend Mode", Float) = 0
        _EyeMatcapIntensity ("Eye Matcap Intensity", Float) = 1
        _EyeMatcapSphericalNormalLerp ("Eye Matcap Spherical Normal Lerp", Float) = 1
        _EyeMatcapInvertUV ("Eye Matcap Invert UV", Vector) = (0,0,0,0)
        _EyeMatcapUseBinary ("Eye Matcap Use Binary", Float) = 0
        _EyeMatcapBinaryThreshold ("Eye Matcap Binary Threshold", Float) = 0.5
        _EyeMatcapBinarySmoothness ("Eye Matcap Binary Smoothness", Float) = 0.01
        _HighlightSettings ("Highlight Settings", Float) = 0
        [NoScaleOffset] _SDFGradientMap ("SDFGradient Map", 2D) = "white" {}
        [HDR] _HighlightColor ("Highlight Color", Color) = (1,1,1,1)
        _HighlightIntensity ("Highlight Intensity", Float) = 1
        _SDFCenterValue ("SDFCenter Value", Float) = 0.5
        _EyeCenterUV ("Eye Center UV", Vector) = (0.5,0.5,0,0)
        _InvertSDFMap ("Invert SDFMap", Float) = 0
        _RotationAngle ("Rotation Angle", Float) = 0
        _LightInfluence ("Light Influence", Float) = 1
        _LightDirectionOffset ("Light Direction Offset", Vector) = (0,0,0,0)
        _UseHighlightRamp ("Use Highlight Ramp", Float) = 0
        [NoScaleOffset] _PackedHighlightRampTex ("Packed Highlight Ramp Tex", 2D) = "white" {}
        _HighlightRampWidth ("Highlight Ramp Width", Float) = 1
        _EnableScaleJitter ("Enable Scale Jitter", Float) = 0
        _ScaleJitterStrength ("Scale Jitter Strength", Float) = 0.100000001
        _ScaleJitterSpeed ("Scale Jitter Speed", Float) = 10
        _EnablePositionJitter ("Enable Position Jitter", Float) = 0
        _PositionJitterStrength ("Position Jitter Strength", Float) = 0.01
        _PositionJitterSpeed ("Position Jitter Speed", Float) = 10
        _EnableRotationJitter ("Enable Rotation Jitter", Float) = 0
        _RotationJitterStrength ("Rotation Jitter Strength", Float) = 0.100000001
        _RotationJitterSpeed ("Rotation Jitter Speed", Float) = 10
        _EnableSteppedTime ("Enable Stepped Time", Float) = 0
        _FrameDurationMs ("Frame Duration Ms", Float) = 333.329986572
        _ParallaxLayer1 ("Parallax Layer1", Float) = 0
        [NoScaleOffset] _ParallaxLayer1Tex ("Parallax Layer1 Tex", 2D) = "white" {}
        _ParallaxLayer1ParallaxScale ("Parallax Layer1 Parallax Scale", Float) = 0
        [HDR] _ParallaxLayer1Tint ("Parallax Layer1 Tint", Color) = (1,1,1,1)
        _ParallaxLayer1Intensity ("Parallax Layer1 Intensity", Float) = 1
        _ParallaxLayer1BlendMode ("Parallax Layer1 Blend Mode", Float) = 0
        _ParallaxLayer1UVScrollAndScale ("Parallax Layer1 UVScroll And Scale", Vector) = (0,0,1,1)
        _ParallaxLayer1UVRotation ("Parallax Layer1 UVRotation", Vector) = (0.5,0.5,0,1)
        _ParallaxLayer1RotationOffset ("Parallax Layer1 Rotation Offset", Vector) = (1,0,0,0)
        _ParallaxLayer1UVSineMotion ("Parallax Layer1 UVSine Motion", Vector) = (0,0,0,0)
        _ParallaxLayer1UseClockTick ("Parallax Layer1 Use Clock Tick", Float) = 0
        _ParallaxLayer1UseRamp ("Parallax Layer1 Use Ramp", Float) = 0
        [NoScaleOffset] _PackedParallaxLayerRampTex ("Packed Parallax Layer Ramp Tex", 2D) = "white" {}
        _ParallaxLayer1RampParams ("Parallax Layer1 Ramp Params", Vector) = (1,0,0,0)
        _ParallaxLayer1RampStrength ("Parallax Layer1 Ramp Strength", Float) = 1
        _ParallaxLayer1RampBlendMode ("Parallax Layer1 Ramp Blend Mode", Float) = 0
        _ParallaxLayer2 ("Parallax Layer2", Float) = 0
        [NoScaleOffset] _ParallaxLayer2Tex ("Parallax Layer2 Tex", 2D) = "white" {}
        _ParallaxLayer2ParallaxScale ("Parallax Layer2 Parallax Scale", Float) = 0
        [HDR] _ParallaxLayer2Tint ("Parallax Layer2 Tint", Color) = (1,1,1,1)
        _ParallaxLayer2Intensity ("Parallax Layer2 Intensity", Float) = 1
        _ParallaxLayer2BlendMode ("Parallax Layer2 Blend Mode", Float) = 0
        _ParallaxLayer2UVScrollAndScale ("Parallax Layer2 UVScroll And Scale", Vector) = (0,0,1,1)
        _ParallaxLayer2UVRotation ("Parallax Layer2 UVRotation", Vector) = (0.5,0.5,0,1)
        _ParallaxLayer2RotationOffset ("Parallax Layer2 Rotation Offset", Vector) = (1,0,0,0)
        _ParallaxLayer2UVSineMotion ("Parallax Layer2 UVSine Motion", Vector) = (0,0,0,0)
        _ParallaxLayer2UseClockTick ("Parallax Layer2 Use Clock Tick", Float) = 0
        _ParallaxLayer2UseRamp ("Parallax Layer2 Use Ramp", Float) = 0
        _ParallaxLayer2RampParams ("Parallax Layer2 Ramp Params", Vector) = (1,0,0,0)
        _ParallaxLayer2RampStrength ("Parallax Layer2 Ramp Strength", Float) = 1
        _ParallaxLayer2RampBlendMode ("Parallax Layer2 Ramp Blend Mode", Float) = 0
        _ParallaxLayer3 ("Parallax Layer3", Float) = 0
        [NoScaleOffset] _ParallaxLayer3Tex ("Parallax Layer3 Tex", 2D) = "white" {}
        _ParallaxLayer3ParallaxScale ("Parallax Layer3 Parallax Scale", Float) = 0
        [HDR] _ParallaxLayer3Tint ("Parallax Layer3 Tint", Color) = (1,1,1,1)
        _ParallaxLayer3Intensity ("Parallax Layer3 Intensity", Float) = 1
        _ParallaxLayer3BlendMode ("Parallax Layer3 Blend Mode", Float) = 0
        _ParallaxLayer3UVScrollAndScale ("Parallax Layer3 UVScroll And Scale", Vector) = (0,0,1,1)
        _ParallaxLayer3UVRotation ("Parallax Layer3 UVRotation", Vector) = (0.5,0.5,0,1)
        _ParallaxLayer3RotationOffset ("Parallax Layer3 Rotation Offset", Vector) = (1,0,0,0)
        _ParallaxLayer3UVSineMotion ("Parallax Layer3 UVSine Motion", Vector) = (0,0,0,0)
        _ParallaxLayer3UseClockTick ("Parallax Layer3 Use Clock Tick", Float) = 0
        _ParallaxLayer3UseRamp ("Parallax Layer3 Use Ramp", Float) = 0
        _ParallaxLayer3RampParams ("Parallax Layer3 Ramp Params", Vector) = (1,0,0,0)
        _ParallaxLayer3RampStrength ("Parallax Layer3 Ramp Strength", Float) = 1
        _ParallaxLayer3RampBlendMode ("Parallax Layer3 Ramp Blend Mode", Float) = 0
        _HitColor ("Hit Color", Color) = (0,0,0,0)
        _ElementRimColor ("Element Rim Color", Color) = (0,0,0,0)
        _HitColorScaler ("Hit Color Scaler", Float) = 6
        _HitColorFresnelPower ("Hit Color Fresnel Power", Float) = 1.5
        _BaseMatcapSettings ("Base Matcap Settings", Float) = 0
        [NoScaleOffset] _BaseMatcapPackedTex ("Base Matcap Packed Tex", 2D) = "bump" {}
        [HDR] _BaseMatcapTint ("Base Matcap Tint", Color) = (1,1,1,1)
        _BaseMatcapSize ("Base Matcap Size", Float) = 1
        _BaseMatcapIntensity ("Base Matcap Intensity", Float) = 1
        _BaseMatcapBlendMode ("Base Matcap Blend Mode", Float) = 0
        _BaseMatcapFaceToCam ("Base Matcap Face To Cam", Float) = 0
        // Character_Eye_Columbina
        _CausticIntensity ("Caustic Intensity", Float) = 1
        _CausticTint ("Caustic Tint", Color) = (1, 1, 1, 1)
        _DepthCenterOffset ("Depth Center Offset (XY=Offset, Z=FollowScale, W=Cutoff)", Vector) = (0, 0, 1, 0.6999999881)
        _DepthMax ("Depth Max", Float) = 1
        _DepthMin ("Depth Min", Float) = 0
        _EnableDepthOffset ("Enable Depth Offset (Master)", Float) = 1
        _EnableViewAngleDepthOffset ("Enable View-Angle Depth Offset", Float) = 0
        _Layer1Enable ("Enable Layer 1", Float) = 0
        _Layer1Intensity ("Layer 1 Intensity", Float) = 1
        _Layer1ParallaxScale ("Layer 1 Parallax Scale", Float) = 0
        _Layer1UVScroll ("Layer 1 UV Scroll (XY)", Vector) = (0, 0, 0, 0)
        [NoScaleOffset] _LayersTex ("Layers Texture (R=L1, G=Shining1, B=Shining2)", 2D) = "white" {}
        [HDR] _ShiningColor ("shiningColor", Color) = (1, 1, 1, 1)
        [HDR] _ShiningColor2 ("shiningColor 2", Color) = (1, 1, 1, 1)
        _ShiningColorBlend ("ShiningColorBlend", Float) = 0
        _ShiningColorBlend2 ("ShiningColorBlend 2", Float) = 0
        _ShiningDensity ("ShiningDensity", Float) = 0.3000000119
        _ShiningDensity2 ("ShiningDensity 2", Float) = 0.3000000119
        _ShiningDepthScale ("ShiningDepthScale", Float) = 1
        _ShiningDepthScale2 ("ShiningDepthScale 2", Float) = 1
        _ShiningFarNearBlend ("ShiningFarAndNearBlend", Float) = 1
        _ShiningFarNearBlend2 ("ShiningFarAndNearBlend 2", Float) = 1
        _ShiningFrequencncy ("ShiningFrequencncy", Float) = 0
        _ShiningFrequencncy2 ("ShiningFrequencncy 2", Float) = 0
        _ShiningIntensity ("ShiningIntensity", Float) = 3
        _ShiningIntensity2 ("ShiningIntensity 2", Float) = 3
        _ShiningMaxDistance ("ShiningMaxDistance", Float) = 1
        _ShiningMaxDistance2 ("ShiningMaxDistance 2", Float) = 1
        _ShiningNotUseMask ("Shining Not Use LayersTex Mask", Float) = 0
        _ShiningNotUseMask2 ("Shining Not Use LayersTex Mask 2", Float) = 0
        _ShiningSize ("ShiningSize", Float) = 0.0500000007
        _ShiningSize2 ("ShiningSize 2", Float) = 0.0500000007
        _ShiningSizeFar ("ShiningFarSizeScale", Float) = 1
        _ShiningSizeFar2 ("ShiningFarSizeScale 2", Float) = 1
        _ShiningSizeNear ("ShiningNearSizeScale", Float) = 1
        _ShiningSizeNear2 ("ShiningNearSizeScale 2", Float) = 1
        _ShiningTiling ("ShiningTiling", Float) = 40
        _ShiningTiling2 ("ShiningTiling 2", Float) = 40
        _UV2Center ("UV2 Circle Center", Vector) = (0.5, 0.5, 0, 0)
        _UV2Feather ("UV2 Circle Feather", Float) = 0.0199999996
        _UV2Radius ("UV2 Circle Radius", Float) = 0.5
        _UseShiningPhaseCenterClamp ("Use Shining Phase Clamp", Float) = 0
        _UseShiningPhaseCenterClamp2 ("Use Shining Phase Clamp 2", Float) = 0
        _ViewAngleDepthOffsetStrength ("View-Angle Depth Offset Strength", Float) = 1
        _CullMode ("Cull Mode", Float) = 2
        _Zwrite ("Zwrite", Float) = 1
        _Ztest ("Ztest", Float) = 4
        _SrcBlendMode ("Src Blend Mode", Float) = 1
        _DstBlendMode ("Dst Blend Mode", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
        TEXTURE2D(_LayersTex); SAMPLER(sampler_LayersTex);
        TEXTURE2D(_EyeMaskWithMatcap); SAMPLER(sampler_EyeMaskWithMatcap);
        TEXTURE2D(_NoiseRadialCausticMap); SAMPLER(sampler_NoiseRadialCausticMap);
        TEXTURE2D(_SDFGradientMap); SAMPLER(sampler_SDFGradientMap);
        TEXTURE2D(_PackedHighlightRampTex); SAMPLER(sampler_PackedHighlightRampTex);
        TEXTURE2D(_ParallaxLayer1Tex); SAMPLER(sampler_ParallaxLayer1Tex);
        TEXTURE2D(_PackedParallaxLayerRampTex); SAMPLER(sampler_PackedParallaxLayerRampTex);
        TEXTURE2D(_ParallaxLayer2Tex); SAMPLER(sampler_ParallaxLayer2Tex);
        TEXTURE2D(_ParallaxLayer3Tex); SAMPLER(sampler_ParallaxLayer3Tex);
        TEXTURE2D(_BaseMatcapPackedTex); SAMPLER(sampler_BaseMatcapPackedTex);

        float4 _CharacterHeadCenterWorldPosition, _CharacterHeadCenterXDirWS, _CharacterFaceWorldDirection;
        float _CurTimeOfDay24;
        CBUFFER_START(UnityPerMaterial)
            float4 _EyeInShadowTintColor;
            float4 _EyeMaskRemap;
            float4 _EyeDiscCenter;
            float4 _UV1IrisCenter;
            float4 _UV1IrisScale;
            float4 _CausticCenter;
            float4 _CausticColor;
            float4 _CausticLightDirectionOffset;
            float4 _NoiseRadialTiling;
            float4 _EyeMatcapTint;
            float4 _EyeMatcapInvertUV;
            float4 _HighlightColor;
            float4 _EyeCenterUV;
            float4 _LightDirectionOffset;
            float4 _ParallaxLayer1Tint;
            float4 _ParallaxLayer1UVScrollAndScale;
            float4 _ParallaxLayer1UVRotation;
            float4 _ParallaxLayer1RotationOffset;
            float4 _ParallaxLayer1UVSineMotion;
            float4 _ParallaxLayer1RampParams;
            float4 _ParallaxLayer2Tint;
            float4 _ParallaxLayer2UVScrollAndScale;
            float4 _ParallaxLayer2UVRotation;
            float4 _ParallaxLayer2RotationOffset;
            float4 _ParallaxLayer2UVSineMotion;
            float4 _ParallaxLayer2RampParams;
            float4 _ParallaxLayer3Tint;
            float4 _ParallaxLayer3UVScrollAndScale;
            float4 _ParallaxLayer3UVRotation;
            float4 _ParallaxLayer3RotationOffset;
            float4 _ParallaxLayer3UVSineMotion;
            float4 _ParallaxLayer3RampParams;
            float4 _HitColor;
            float4 _ElementRimColor;
            float4 _BaseMatcapTint;
            float _EyeInShadowTintNightIntensity, _EyeInShadowTintLightDirIntensity, _RefractionSettings;
            float _isUVMirror, _ParallaxScale, _EyeDiscRadius;
            float _DepthPower, _EyeDiscFeather, _CausticsSettings;
            float _CausticAngleResponse, _CausticLightInfluence, _CausticDirectionSharpness;
            float _CausticFrontBackTransition, _CausticBackLightMin, _CausticBinary;
            float _CausticThreshold, _UseNoiseRadialCaustic, _NoiseRadialSpeed;
            float _NoiseRadialIntensity, _NoiseRadialFlipU, _NoiseRadialFlipV;
            float _UseViewRotation, _ViewRotationSensitivity, _CausticUseRefractedUV;
            float _MatcapSettings, _EyeMatcapBlendMode, _EyeMatcapIntensity;
            float _EyeMatcapSphericalNormalLerp, _EyeMatcapUseBinary, _EyeMatcapBinaryThreshold;
            float _EyeMatcapBinarySmoothness, _HighlightSettings, _HighlightIntensity;
            float _SDFCenterValue, _InvertSDFMap, _RotationAngle;
            float _LightInfluence, _UseHighlightRamp, _HighlightRampWidth;
            float _EnableScaleJitter, _ScaleJitterStrength, _ScaleJitterSpeed;
            float _EnablePositionJitter, _PositionJitterStrength, _PositionJitterSpeed;
            float _EnableRotationJitter, _RotationJitterStrength, _RotationJitterSpeed;
            float _EnableSteppedTime, _FrameDurationMs, _ParallaxLayer1;
            float _ParallaxLayer1ParallaxScale, _ParallaxLayer1Intensity, _ParallaxLayer1BlendMode;
            float _ParallaxLayer1UseClockTick, _ParallaxLayer1UseRamp, _ParallaxLayer1RampStrength;
            float _ParallaxLayer1RampBlendMode, _ParallaxLayer2, _ParallaxLayer2ParallaxScale;
            float _ParallaxLayer2Intensity, _ParallaxLayer2BlendMode, _ParallaxLayer2UseClockTick;
            float _ParallaxLayer2UseRamp, _ParallaxLayer2RampStrength, _ParallaxLayer2RampBlendMode;
            float _ParallaxLayer3, _ParallaxLayer3ParallaxScale, _ParallaxLayer3Intensity;
            float _ParallaxLayer3BlendMode, _ParallaxLayer3UseClockTick, _ParallaxLayer3UseRamp;
            float _ParallaxLayer3RampStrength, _ParallaxLayer3RampBlendMode, _HitColorScaler;
            float _HitColorFresnelPower, _BaseMatcapSettings, _BaseMatcapSize;
            float _BaseMatcapIntensity, _BaseMatcapBlendMode, _BaseMatcapFaceToCam;
            float _CullMode, _Zwrite, _Ztest;
            float _SrcBlendMode, _DstBlendMode;
            float4 _CausticTint, _DepthCenterOffset, _Layer1UVScroll;
            float4 _ShiningColor, _ShiningColor2, _UV2Center;
            float _CausticIntensity, _DepthMax, _DepthMin;
            float _EnableDepthOffset, _EnableViewAngleDepthOffset, _Layer1Enable;
            float _Layer1Intensity, _Layer1ParallaxScale, _ShiningColorBlend;
            float _ShiningColorBlend2, _ShiningDensity, _ShiningDensity2;
            float _ShiningDepthScale, _ShiningDepthScale2, _ShiningFarNearBlend;
            float _ShiningFarNearBlend2, _ShiningFrequencncy, _ShiningFrequencncy2;
            float _ShiningIntensity, _ShiningIntensity2, _ShiningMaxDistance;
            float _ShiningMaxDistance2, _ShiningNotUseMask, _ShiningNotUseMask2;
            float _ShiningSize, _ShiningSize2, _ShiningSizeFar;
            float _ShiningSizeFar2, _ShiningSizeNear, _ShiningSizeNear2;
            float _ShiningTiling, _ShiningTiling2, _UV2Feather;
            float _UV2Radius, _UseShiningPhaseCenterClamp, _UseShiningPhaseCenterClamp2;
            float _ViewAngleDepthOffsetStrength;
        CBUFFER_END

        #include "Modules/ToonIris.hlsl"
        #if defined(EYE_COLUMBINA)
        #include "Modules/ShiningSite.hlsl"
        #include "Modules/ColumbinaIris.hlsl"
        #endif
        struct Iris
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float3 positionWS : TEXCOORD2;
            float red : COLOR0;
            float2 discUV : TEXCOORD3;
        };

        Iris IrisVertex(float3 positionOS : POSITION, float3 normalOS : NORMAL, float2 uv : TEXCOORD0,
            float2 discUV : TEXCOORD2, float4 color : COLOR)
        {
            Iris o;
            o.positionWS = TransformObjectToWorld(positionOS);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.uv = uv;
            o.discUV = discUV;
            o.normalWS = TransformObjectToWorldNormal(normalOS);
            o.red = color.r;
            return o;
        }

        float4 IrisFragment(Iris i) : SV_Target
        {
            float3 V = SafeNormalize(_WorldSpaceCameraPos - i.positionWS);
            float3 L = SafeNormalize(GetMainLight().direction);
            #if defined(EYE_COLUMBINA)
            return float4(ShadeColumbinaIris(i.uv, i.discUV, i.positionWS, i.normalWS, V, L), 1);
            #else
            return float4(ShadeIris(i.uv, i.red, i.positionWS, i.normalWS, V, L), 1);
            #endif
        }

        #include "Modules/ToonDepth.hlsl"

        float4 IrisDepth(Iris input) : SV_Target
        {
            // Preserve every discard from the color pass. Unused lighting is optimized out.
            IrisFragment(input);
            return ToonDepthNormal(input.normalWS);
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull [_CullMode]
            ZWrite [_Zwrite]
            ZTest [_Ztest]
            // Both iris variants output alpha 1. Direct coverage writes keep opaque MSAA precision.
            Blend [_SrcBlendMode] [_DstBlendMode], One Zero

            HLSLPROGRAM
            #pragma target 4.5
            #pragma shader_feature_local _ EYE_COLUMBINA
            #pragma vertex IrisVertex
            #pragma fragment IrisFragment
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
            #pragma shader_feature_local _ EYE_COLUMBINA
            #pragma vertex IrisVertex
            #pragma fragment IrisMaterialID
            float IrisMaterialID(Iris input) : SV_Target
            {
                IrisFragment(input);
                return 4.0 / 255.0;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            Cull [_CullMode]
            ZWrite [_Zwrite]
            ZTest [_Ztest]
            HLSLPROGRAM
            #pragma target 4.5
            #pragma shader_feature_local _ EYE_COLUMBINA
            #pragma vertex IrisVertex
            #pragma fragment IrisDepth
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            Cull [_CullMode]
            ZWrite [_Zwrite]
            ZTest [_Ztest]
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma shader_feature_local _ EYE_COLUMBINA
            #pragma vertex IrisVertex
            #pragma fragment IrisDepth
            ENDHLSL
        }
    }
}
