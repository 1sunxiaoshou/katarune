Shader "miHoYo/Particles/PreZ_Fresnel"
{
    Properties
    {
        _Opacity ("Opacity", Float) = 1
        [HDR] _MainColor ("MainColor", Color) = (1, 1, 1, 1)
        _MainTex ("MainTex", 2D) = "white" {}
        _AlphaByVertexColor ("AlphaByVertexColor", Float) = 0
        _Fresnal_Alpha ("Fresnal_Alpha", Float) = 1
        _Fresnal_Power ("Fresnal_Power", Float) = 4
        [HDR] _Fresnal_Color ("Fresnal_Color", Color) = (0, 1, 2, 1)
        _Fresnal_Invert ("Fresnal_Invert", Float) = 0
        _BaseTex ("BaseTex", 2D) = "white" {}
        _BaseTexColorChannelSwitch ("BaseTexColorChannelSwitch", Float) = 0
        _BaseTex_Uspeed ("BaseTex_Uspeed", Float) = 0
        _BaseTex_Vspeed ("BaseTex_Vspeed", Float) = 0.30000001
        _BaseTex_Alpha ("BaseTex_Alpha", Float) = 1
        [HDR] _LerpColorDark ("LerpColorDark", Color) = (0, 0, 0, 0)
        [HDR] _LerpColorLight ("LerpColorLight", Color) = (0, 1, 2, 1)
        _LerpAlphaScaler ("LerpAlphaScaler", Float) = 1
        _NoiseTex ("NoiseTex", 2D) = "white" {}
        _NoiseTex_Uspeed ("NoiseTex_Uspeed", Float) = 0
        _NoiseTex_Vspeed ("NoiseTex_Vspeed", Float) = 0
        _DistortionTexRG ("DistortionTexRG", 2D) = "white" {}
        _DistortionTexRG_Uspeed ("DistortionTexRG_Uspeed", Float) = 0
        _DistortionTexRG_Vspeed ("DistortionTexRG_Vspeed", Float) = 0.30000001
        _DistortionRScaler ("DistortionRScaler", Float) = 1
        _DistortionGScaler ("DistortionGScaler", Float) = 1
        _DistortionOpacity ("DistortionOpacity", Float) = 0.1
        _DistortionAdjust ("DistortionAdjust", Vector) = (0, 0, 0, 0)
        _MotionVectorsAlphaCutoff ("MotionVectorsAlphaCutoff", Float) = 0.1
        _Velocity_Z ("Velocity_Z", Float) = 0
        _Alpha ("Alpha", Float) = 1
        _DayColor ("DayColor", Color) = (1, 1, 1, 1)
        _Cull ("Cull", Float) = 2
        _MHYZBias ("MHYZBias", Float) = 0
        _PolygonOffsetFactor ("PolygonOffsetFactor", Float) = 0
        _PolygonOffsetUnit ("PolygonOffsetUnit", Float) = 0
        _SrcBlendMode ("SrcBlendMode", Float) = 1
        _DstBlendMode ("DstBlendMode", Float) = 0
        _BlendOP ("BlendOP", Float) = 0
        _Zwrite ("Zwrite", Float) = 1
        _Ztest ("Ztest", Float) = 4
        [HideInInspector] _MainTex_FlipU ("MainTex_FlipU", Float) = 0
        [HideInInspector] _MainTex_FlipV ("MainTex_FlipV", Float) = 0
        [HideInInspector] _MainTex_SwapUV ("MainTex_SwapUV", Float) = 0
        [HideInInspector] _MainTex_ClampU ("MainTex_ClampU", Float) = 0
        [HideInInspector] _MainTex_ClampV ("MainTex_ClampV", Float) = 0
        [HideInInspector] _BaseTex_FlipU ("BaseTex_FlipU", Float) = 0
        [HideInInspector] _BaseTex_FlipV ("BaseTex_FlipV", Float) = 0
        [HideInInspector] _BaseTex_SwapUV ("BaseTex_SwapUV", Float) = 0
        [HideInInspector] _BaseTex_ClampU ("BaseTex_ClampU", Float) = 0
        [HideInInspector] _BaseTex_ClampV ("BaseTex_ClampV", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "AllowDistortionVectors"="true" }
        Cull [_Cull]
        Offset [_PolygonOffsetFactor], [_PolygonOffsetUnit]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
        TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
        TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
        TEXTURE2D(_DistortionTexRG); SAMPLER(sampler_DistortionTexRG);
        CBUFFER_START(UnityPerMaterial)
            float _Opacity;
            float4 _MainColor;
            float4 _MainTex_ST, _MainTex_TexelSize;
            float _AlphaByVertexColor;
            float _Fresnal_Alpha;
            float _Fresnal_Power;
            float4 _Fresnal_Color;
            float _Fresnal_Invert;
            float4 _BaseTex_ST, _BaseTex_TexelSize;
            float _BaseTexColorChannelSwitch;
            float _BaseTex_Uspeed;
            float _BaseTex_Vspeed;
            float _BaseTex_Alpha;
            float4 _LerpColorDark;
            float4 _LerpColorLight;
            float _LerpAlphaScaler;
            float4 _NoiseTex_ST, _NoiseTex_TexelSize;
            float _NoiseTex_Uspeed;
            float _NoiseTex_Vspeed;
            float4 _DistortionTexRG_ST, _DistortionTexRG_TexelSize;
            float _DistortionTexRG_Uspeed;
            float _DistortionTexRG_Vspeed;
            float _DistortionRScaler;
            float _DistortionGScaler;
            float _DistortionOpacity;
            float4 _DistortionAdjust;
            float _MotionVectorsAlphaCutoff;
            float _Velocity_Z;
            float _Alpha;
            float4 _DayColor;
            float _Cull;
            float _MHYZBias;
            float _PolygonOffsetFactor;
            float _PolygonOffsetUnit;
            float _SrcBlendMode;
            float _DstBlendMode;
            float _BlendOP;
            float _Zwrite;
            float _Ztest;
            float _MainTex_FlipU;
            float _MainTex_FlipV;
            float _MainTex_SwapUV;
            float _MainTex_ClampU;
            float _MainTex_ClampV;
            float _BaseTex_FlipU;
            float _BaseTex_FlipV;
            float _BaseTex_SwapUV;
            float _BaseTex_ClampU;
            float _BaseTex_ClampV;
        CBUFFER_END
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Modules/ParticleView.hlsl"
        #include "Modules/ParticleSampling.hlsl"

        struct FresnelInput
        {
            float3 positionOS : POSITION;
            float4 color : COLOR;
            float2 uv : TEXCOORD0;
            float3 normalOS : NORMAL;
        };

        struct FresnelData
        {
            float4 positionCS : SV_POSITION;
            float4 uv : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float3 view : TEXCOORD2;
            float alpha : TEXCOORD3;
            float2 distortion : TEXCOORD4;
        };

        float4 PreZVertex(FresnelInput v) : SV_POSITION
        {
            return TransformObjectToHClip(v.positionOS);
        }

        float4 PreZFragment() : SV_Target { return 0; }

        FresnelData FresnelVertex(FresnelInput v)
        {
            FresnelData i;
            float3 world = TransformObjectToWorld(v.positionOS);
            i.positionCS = TransformWorldToHClip(world);
            i.positionCS.z -= _MHYZBias * i.positionCS.w;
            i.normalWS = TransformObjectToWorldNormal(v.normalOS);
            i.view = SafeNormalize(_WorldSpaceCameraPos - world);
            i.alpha = v.color.a;
            i.uv.xy = v.uv;
            i.uv.zw = TRANSFORM_TEX(v.uv, _BaseTex) + LAYER_SCROLL(_BaseTex);
            i.distortion = TRANSFORM_TEX(v.uv, _DistortionTexRG);
            return i;
        }

        float4 FresnelMain(FresnelData i) : SV_Target
        {
            float nv = dot(SafeNormalize(i.normalWS), SafeNormalize(i.view));
            float rim = max(0.0001, 1 - lerp(nv, 1 - nv, _Fresnal_Invert));
            float weight = min(1, rim);
            float power = max(1, _Fresnal_Power);
            float3 fresnel = weight * exp2(weight * power - power) * _Fresnal_Color.rgb;
            float3 diffuse = LAYER_SAMPLE(_MainTex, i.uv.xy).rgb;
            float4 texel = LAYER_SAMPLE(_BaseTex, i.uv.zw);
            float ramp = _BaseTexColorChannelSwitch < 4 ? saturate(Channel(texel, _BaseTexColorChannelSwitch, 0) * _LerpAlphaScaler) : 0;
            float3 base = lerp(_LerpColorDark.rgb, _LerpColorLight.rgb, ramp) * _BaseTex_Alpha;
            float3 color = lerp(fresnel * _Fresnal_Alpha + base, diffuse * _MainColor.rgb, _Opacity);
            float opacity = lerp(rim * _Fresnal_Alpha + ramp * _BaseTex_Alpha, 1, _Opacity);
            opacity = lerp(opacity, opacity * i.alpha, _AlphaByVertexColor);
            return float4(color * ParticleExposure(), opacity) * _DayColor;
        }

        float4 FresnelVectors(FresnelData i) : SV_Target
        {
            float2 uv = i.distortion + LAYER_SCROLL(_DistortionTexRG);
            float2 rg = SAMPLE_TEXTURE2D(_DistortionTexRG, sampler_DistortionTexRG, uv).rg;
            float2 shift = (rg - 0.5) * float2(-_DistortionRScaler, _DistortionGScaler);
            float2 encoded = saturate(shift + _DistortionAdjust.xy + 0.498);
            float opacity = _Alpha * _DistortionOpacity;
            return float4(lerp(encoded, 0.5, _Opacity), 0, lerp(opacity, opacity * i.alpha, _AlphaByVertexColor));
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            // The depth prepass returns zero and must preserve the existing coverage.
            Blend [_SrcBlendMode] [_DstBlendMode], Zero One
            ZWrite On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PreZVertex
            #pragma fragment PreZFragment
            ENDHLSL
        }
        Pass
        {
            Name "MAIN"
            Tags { "LightMode"="UniversalForward" }
            Blend [_SrcBlendMode] [_DstBlendMode], One OneMinusSrcAlpha
            BlendOp [_BlendOP], Add
            ZWrite [_Zwrite]
            ZTest [_Ztest]
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex FresnelVertex
            #pragma fragment FresnelMain
            ENDHLSL
        }
        Pass
        {
            Name "DISTORTIONVECTORS"
            Tags { "LightMode"="DistortionVectors" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex FresnelVertex
            #pragma fragment FresnelVectors
            ENDHLSL
        }
        Pass
        {
            Name "SHADOWCASTER"
            Tags { "LightMode"="ShadowCaster" }
            Cull Back
            ColorMask 0
            ZWrite On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PreZVertex
            #pragma fragment PreZFragment
            ENDHLSL
        }
        Pass
        {
            Name "MOTIONVECTORS"
            Tags { "LightMode"="MotionVectors" }
            ColorMask RG
            ZWrite Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VelocityVertex
            #pragma fragment VelocityFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"
            struct VelocityData
            {
                float4 positionCS : SV_POSITION;
                float4 currentCS : TEXCOORD0;
                float4 previousCS : TEXCOORD1;
            };
            VelocityData VelocityVertex(FresnelInput v)
            {
                VelocityData i;
                float4 world = float4(TransformObjectToWorld(v.positionOS), 1);
                i.positionCS = TransformWorldToHClip(world.xyz);
                i.positionCS.z -= _MHYZBias * i.positionCS.w;
                i.currentCS = mul(_NonJitteredViewProjMatrix, world);
                i.previousCS = mul(_PrevViewProjMatrix, world);
                return i;
            }
            float4 VelocityFragment(VelocityData i) : SV_Target
            {
                clip(_Alpha * _Opacity - _MotionVectorsAlphaCutoff);
                return float4(CalcNdcMotionVectorFromCsPositions(i.currentCS, i.previousCS), _Velocity_Z, 1);
            }
            ENDHLSL
        }
    }
}
