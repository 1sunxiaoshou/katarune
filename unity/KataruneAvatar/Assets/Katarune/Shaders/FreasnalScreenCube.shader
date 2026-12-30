Shader "miHoYo/Particles/Freasnal_Screen_Cube_New"
{
    Properties
    {
        _FakeLightingScale ("FakeLightingScale", Float) = 0
        _FakeWorldNormalScale ("FakeWorldNormalScale", Float) = 1
        [HDR] _FakeDarkColor ("FakeDarkColor", Color) = (0, 0, 0, 0)
        [HDR] _FakeLightColor ("FakeLightColor", Color) = (1, 1, 1, 0)
        _ColorBrightness ("ColorBrightness", Float) = 1
        _AlphaBrightness ("AlphaBrightness", Float) = 1
        _Alpha ("Alpha", Float) = 1
        _MaskTex ("MaskTex", 2D) = "white" {}
        _MaskTexColorChannelSwitch ("MaskTexColorChannelSwitch", Float) = 0
        _MaskTexAlphaChannelSwitch ("MaskTexAlphaChannelSwitch", Float) = 0
        _MaskTexUspeed ("MaskTexUspeed", Float) = 0
        _MaskTexVspeed ("MaskTexVspeed", Float) = 0
        _MaskAlphaNoiseScaleShineTex ("MaskAlphaNoiseScaleShineTex", Float) = 0
        _MaskEgdePower ("MaskEgdePower", Float) = 0
        _CubeMap ("CubeMap", Cube) = "white" {}
        _CubeScreenLerp ("CubeScreenLerp", Float) = 0.5
        _DissolveSwitchLerpOff_On ("DissolveSwitchLerpOff_On", Float) = 0
        _DissolveTex ("DissolveTex", 2D) = "white" {}
        _DissolveTexChannelSwitch ("DissolveTexChannelSwitch", Float) = 0
        _DissolveTexUspeed ("DissolveTexUspeed", Float) = 0
        _DissolveTexVspeed ("DissolveTexVspeed", Float) = 0
        _DissolveEdgeFade ("DissolveEdgeFade", Float) = 4
        _ScreenTex ("ScreenTex", 2D) = "white" {}
        _ScreenTex_UTiling ("ScreenTex_UTiling", Float) = 1
        _ScreenTex_VTiling ("ScreenTex_VTiling", Float) = 1
        _ScreenTex_USpeed ("ScreenTex_USpeed", Float) = 1
        _ScreenTex_VSpeed ("ScreenTex_VSpeed", Float) = 1
        _ShineTex ("ShineTex", 2D) = "white" {}
        _ShineBrightness ("ShineBrightness", Float) = 200
        _ShinePower ("ShinePower", Float) = 2
        _ShineTexSwitch ("ShineTexSwitch", Float) = 1
        _ShineTex_UTiling ("ShineTex_UTiling", Float) = 1
        _ShineTex_VTiling ("ShineTex_VTiling", Float) = 1
        _ShineTex_USpeed ("ShineTex_USpeed", Float) = 1
        _ShineTex_VSpeed ("ShineTex_VSpeed", Float) = 1
        _Fresnal_Scale ("Fresnal_Scale", Float) = 0.5
        _Fresnal_Power ("Fresnal_Power", Float) = 1
        [HDR] _Fresnal_Color ("Fresnal_Color", Color) = (1, 1, 1, 0)
        _FresnalColorBrightness ("FresnalColorBrightness", Float) = 0.5
        _Blur_Scale ("Blur_Scale", Float) = 1
        _Blur_Power ("Blur_Power", Float) = 1
        _StencilComp ("StencilComp", Float) = 8
        _Stencil ("Stencil", Float) = 0
        _StencilOp ("StencilOp", Float) = 0
        _Cull ("Cull", Float) = 2
        _MHYZBias ("MHYZBias", Float) = 0
        _PolygonOffsetUnit ("PolygonOffsetUnit", Float) = 0
        _PolygonOffsetFactor ("PolygonOffsetFactor", Float) = 0
        _SrcBlendMode ("SrcBlendMode", Float) = 1
        _DstBlendMode ("DstBlendMode", Float) = 0
        _BlendOP ("BlendOP", Float) = 0
        _Zwrite ("Zwrite", Float) = 1
        _Ztest ("Ztest", Float) = 4
        _DitherAlpha ("Dither Alpha", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull [_Cull]
        Offset [_PolygonOffsetFactor], [_PolygonOffsetUnit]
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_MaskTex); SAMPLER(sampler_MaskTex);
        TEXTURECUBE(_CubeMap); SAMPLER(sampler_CubeMap);
        TEXTURE2D(_DissolveTex); SAMPLER(sampler_DissolveTex);
        TEXTURE2D(_ScreenTex); SAMPLER(sampler_ScreenTex);
        TEXTURE2D(_ShineTex); SAMPLER(sampler_ShineTex);
        CBUFFER_START(UnityPerMaterial)
            float _FakeLightingScale;
            float _FakeWorldNormalScale;
            float4 _FakeDarkColor;
            float4 _FakeLightColor;
            float _ColorBrightness;
            float _AlphaBrightness;
            float _Alpha;
            float4 _MaskTex_ST, _MaskTex_TexelSize;
            float _MaskTexColorChannelSwitch;
            float _MaskTexAlphaChannelSwitch;
            float _MaskTexUspeed;
            float _MaskTexVspeed;
            float _MaskAlphaNoiseScaleShineTex;
            float _MaskEgdePower;
            float _CubeScreenLerp;
            float _DissolveSwitchLerpOff_On;
            float4 _DissolveTex_ST, _DissolveTex_TexelSize;
            float _DissolveTexChannelSwitch;
            float _DissolveTexUspeed;
            float _DissolveTexVspeed;
            float _DissolveEdgeFade;
            float4 _ScreenTex_ST, _ScreenTex_TexelSize;
            float _ScreenTex_UTiling;
            float _ScreenTex_VTiling;
            float _ScreenTex_USpeed;
            float _ScreenTex_VSpeed;
            float4 _ShineTex_ST, _ShineTex_TexelSize;
            float _ShineBrightness;
            float _ShinePower;
            float _ShineTexSwitch;
            float _ShineTex_UTiling;
            float _ShineTex_VTiling;
            float _ShineTex_USpeed;
            float _ShineTex_VSpeed;
            float _Fresnal_Scale;
            float _Fresnal_Power;
            float4 _Fresnal_Color;
            float _FresnalColorBrightness;
            float _Blur_Scale;
            float _Blur_Power;
            float _StencilComp;
            float _Stencil;
            float _StencilOp;
            float _Cull;
            float _MHYZBias;
            float _PolygonOffsetUnit;
            float _PolygonOffsetFactor;
            float _SrcBlendMode;
            float _DstBlendMode;
            float _BlendOP;
            float _Zwrite;
            float _Ztest;
            float _DitherAlpha;
        CBUFFER_END
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Modules/ParticleView.hlsl"
        #include "Modules/ParticleSampling.hlsl"
        #include "Modules/ToonDissolve.hlsl"

        struct ScreenInput
        {
            float3 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 color : COLOR;
            float2 uv : TEXCOORD0;
        };

        struct ScreenData
        {
            float4 positionCS : SV_POSITION;
            float4 color : COLOR;
            float2 uv : TEXCOORD0;
            float3 normalWS : TEXCOORD6;
            float3 viewWS : TEXCOORD8;
            float4 screen : TEXCOORD9;
        };

        ScreenData ScreenVertex(ScreenInput v)
        {
            ScreenData i;
            float3 world = TransformObjectToWorld(v.positionOS);
            i.positionCS = TransformWorldToHClip(world);
            i.screen = ComputeScreenPos(i.positionCS);
            i.positionCS.z -= _MHYZBias * i.positionCS.w;
            i.normalWS = TransformObjectToWorldNormal(v.normalOS);
            i.viewWS = SafeNormalize(_WorldSpaceCameraPos - world);
            i.color = v.color;
            i.uv = v.uv;
            return i;
        }

        float4 ScreenFragment(ScreenData i) : SV_Target
        {
            ApplyDitherAlpha(i.positionCS.xy, _DitherAlpha);
            float3 normal = normalize(i.normalWS);
            float3 view = normalize(i.viewWS);
            float3 fakeNormal = (normal + _FakeLightingScale) * _FakeWorldNormalScale;
            float light = saturate(dot(normalize(GetMainLight().direction), fakeNormal));
            float3 lighting = lerp(_FakeDarkColor.rgb, _FakeLightColor.rgb, light);

            // This shader uses the camera's OrthoParams.z for both horizontal tilings.
            float2 screen = i.screen.xy / i.screen.w;
            float2 uv = screen * float2(_ScreenTex_UTiling * unity_OrthoParams.z, _ScreenTex_VTiling);
            uv += _Time.y * float2(_ScreenTex_USpeed, _ScreenTex_VSpeed);
            float3 cube = SAMPLE_TEXTURECUBE(_CubeMap, sampler_CubeMap, -view).rgb;
            float3 background = SAMPLE_TEXTURE2D_BIAS(_ScreenTex, sampler_ScreenTex, uv, _HalfResParticleSamplingMipBias).rgb;
            float3 color = lerp(cube, background, _CubeScreenLerp) * (i.color.rgb * _ColorBrightness);
            uv = screen * float2(_ShineTex_UTiling * unity_OrthoParams.z, _ShineTex_VTiling);
            uv += _Time.y * float2(_ShineTex_USpeed, _ShineTex_VSpeed);
            float4 shimmer = SAMPLE_TEXTURE2D_BIAS(_ShineTex, sampler_ShineTex, uv, _HalfResParticleSamplingMipBias);
            float shine = Channel(shimmer, _ShineTexSwitch, 0);
            color = lerp(color, pow(max(color, 0.0001), _ShinePower) * _ShineBrightness, shine);

            uv = i.uv * _MaskTex_ST.xy + _MaskTex_ST.zw + frac(float2(_MaskTexUspeed, _MaskTexVspeed) * _Time.y);
            float noise = shine * _MaskAlphaNoiseScaleShineTex;
            uv += (uv - 0.5) * noise;
            float4 mask = SAMPLE_TEXTURE2D_BIAS(_MaskTex, sampler_MaskTex, uv, _HalfResParticleSamplingMipBias);
            color *= Channel(mask, max(0, _MaskTexColorChannelSwitch - 1), 0);
            float angle = dot(view, normal);
            float rim = pow(max((1 - angle) * _Fresnal_Scale, 0.0001), _Fresnal_Power);
            color = lerp(color, _Fresnal_Color.rgb * _FresnalColorBrightness * rim, rim);

            float alpha = _MaskTexAlphaChannelSwitch == 0 ? mask.a : Channel(mask, _MaskTexAlphaChannelSwitch - 1, 0);
            if (_MaskTexAlphaChannelSwitch == 4) alpha = 1;
            alpha = lerp(alpha, alpha * (alpha + noise), _MaskEgdePower);
            uv = i.uv * _DissolveTex_ST.xy + _DissolveTex_ST.zw + frac(float2(_DissolveTexUspeed, _DissolveTexVspeed) * _Time.y);
            float4 texel = SAMPLE_TEXTURE2D_BIAS(_DissolveTex, sampler_DissolveTex, uv, _HalfResParticleSamplingMipBias);
            float coverage = saturate(alpha) * Channel(texel, _DissolveTexChannelSwitch, 0) - (1 - i.color.a);
            alpha *= lerp(i.color.a, coverage * _DissolveEdgeFade, _DissolveSwitchLerpOff_On);
            float visibility = pow(max(angle * _Blur_Scale, 0.0001), _Blur_Power);
            return float4(lighting * color * ParticleExposure(), saturate(alpha * _AlphaBrightness * visibility) * _Alpha);
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend [_SrcBlendMode] [_DstBlendMode], One OneMinusSrcAlpha
            BlendOp [_BlendOP], Add
            ZWrite [_Zwrite]
            ZTest [_Ztest]
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ScreenVertex
            #pragma fragment ScreenFragment
            ENDHLSL
        }
    }
}
