Shader "miHoYo/Particles/Liquid_Common_New"
{
    Properties
    {
        _LiquidTex ("LiquidTex", 2D) = "white" {}
        _LiquidTex_MirrorAdapt ("LiquidTex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _LiquidTex_SwapUV ("LiquidTex_SwapUV", Float) = 0
        _LiquidTex_FlipU ("LiquidTex_FlipU", Float) = 0
        _LiquidTex_FlipV ("LiquidTex_FlipV", Float) = 0
        _LiquidTex_ClampU ("LiquidTex_ClampU", Float) = 0
        _LiquidTex_ClampV ("LiquidTex_ClampV", Float) = 0
        _Normalmap ("Normalmap", 2D) = "bump" {}
        _Normalmap_MirrorAdapt ("Normalmap_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _Normalmap_SwapUV ("Normalmap_SwapUV", Float) = 0
        _Normalmap_FlipU ("Normalmap_FlipU", Float) = 0
        _Normalmap_FlipV ("Normalmap_FlipV", Float) = 0
        _Normalmap_ClampU ("Normalmap_ClampU", Float) = 0
        _Normalmap_ClampV ("Normalmap_ClampV", Float) = 0
        _NormalIntensity ("NormalIntensity", Float) = 1
        _MatcapSize ("MatcapSize", Float) = 1
        _Matcap ("Matcap", 2D) = "white" {}
        _Matcap_SwapUV ("Matcap_SwapUV", Float) = 0
        _Matcap_FlipU ("Matcap_FlipU", Float) = 0
        _Matcap_FlipV ("Matcap_FlipV", Float) = 0
        _Matcap_ClampU ("Matcap_ClampU", Float) = 0
        _Matcap_ClampV ("Matcap_ClampV", Float) = 0
        _Matcap_ColorChannelSwitch ("Matcap_ColorChannelSwitch", Float) = 0
        [HDR] _Matcap_LightColor ("Matcap_LightColor", Color) = (1, 1, 1, 1)
        [HDR] _Matcap_DarkColor ("Matcap_DarkColor", Color) = (0, 0, 0, 1)
        _ColorBrightnessMax ("ColorBrightnessMax", Float) = 1.05
        _ColorBrightness ("ColorBrightness", Float) = 1
        _AlphaBrightness ("AlphaBrightness", Float) = 2
        _Alpha ("Alpha", Float) = 1
        _MatcapAlphaToggle ("MatcapAlphaToggle", Float) = 0
        [HDR] _Color ("Color", Color) = (1, 1, 1, 1)
        _UspeedToggle ("UspeedToggle", Float) = 0
        _Uspeed ("Uspeed", Float) = 0
        _NoiseToggle ("NoiseToggle", Float) = 0
        _NoiseRandomToggle ("NoiseRandomToggle", Float) = 0
        _Noise_Tex ("Noise_Tex", 2D) = "white" {}
        _Noise_Tex_MirrorAdapt ("Noise_Tex_MirrorAdapt", Vector) = (1, 1, 0, 0)
        _Noise_Tex_SwapUV ("Noise_Tex_SwapUV", Float) = 0
        _Noise_Tex_FlipU ("Noise_Tex_FlipU", Float) = 0
        _Noise_Tex_FlipV ("Noise_Tex_FlipV", Float) = 0
        _Noise_Tex_ClampU ("Noise_Tex_ClampU", Float) = 0
        _Noise_Tex_ClampV ("Noise_Tex_ClampV", Float) = 0
        _Noise_Uspeed ("Noise_Uspeed", Float) = 0
        _Noise_Vspeed ("Noise_Vspeed", Float) = 0
        _Noise_Offset ("Noise_Offset", Float) = 0.5
        _Noise_Brightness ("Noise_Brightness", Float) = 0.1
        _VertexColorForLiquidColorToggle ("VertexColorForLiquidColorToggle", Float) = 0
        _VertexRForLiquidOpacityToggle ("VertexRForLiquidOpacityToggle", Float) = 0
        _UseDissolveThresholdToggle ("UseDissolveThresholdToggle", Float) = 0
        _LiquidDissolveThreshold ("LiquidDissolveThreshold", Float) = 0
        _SOFTPARTICLES ("SOFTPARTICLES", Float) = 0
        _DepthThresh ("DepthThresh", Float) = 1
        _DepthFade ("DepthFade", Float) = 1
        _DayColor ("DayColor", Color) = (1, 1, 1, 1)
        _Fade ("Fade", Float) = 0
        _FadeLength ("FadeLength", Float) = 10
        _FadeOffset ("FadeOffset", Float) = 10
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

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_LiquidTex); SAMPLER(sampler_LiquidTex);
        TEXTURE2D(_Normalmap); SAMPLER(sampler_Normalmap);
        TEXTURE2D(_Matcap); SAMPLER(sampler_Matcap);
        TEXTURE2D(_Noise_Tex); SAMPLER(sampler_Noise_Tex);
        CBUFFER_START(UnityPerMaterial)
            float4 _LiquidTex_ST, _LiquidTex_TexelSize;
            float4 _LiquidTex_MirrorAdapt;
            float _LiquidTex_SwapUV;
            float _LiquidTex_FlipU;
            float _LiquidTex_FlipV;
            float _LiquidTex_ClampU;
            float _LiquidTex_ClampV;
            float4 _Normalmap_ST, _Normalmap_TexelSize;
            float4 _Normalmap_MirrorAdapt;
            float _Normalmap_SwapUV;
            float _Normalmap_FlipU;
            float _Normalmap_FlipV;
            float _Normalmap_ClampU;
            float _Normalmap_ClampV;
            float _NormalIntensity;
            float _MatcapSize;
            float4 _Matcap_ST, _Matcap_TexelSize;
            float _Matcap_SwapUV;
            float _Matcap_FlipU;
            float _Matcap_FlipV;
            float _Matcap_ClampU;
            float _Matcap_ClampV;
            float _Matcap_ColorChannelSwitch;
            float4 _Matcap_LightColor;
            float4 _Matcap_DarkColor;
            float _ColorBrightnessMax;
            float _ColorBrightness;
            float _AlphaBrightness;
            float _Alpha;
            float _MatcapAlphaToggle;
            float4 _Color;
            float _UspeedToggle;
            float _Uspeed;
            float _NoiseToggle;
            float _NoiseRandomToggle;
            float4 _Noise_Tex_ST, _Noise_Tex_TexelSize;
            float4 _Noise_Tex_MirrorAdapt;
            float _Noise_Tex_SwapUV;
            float _Noise_Tex_FlipU;
            float _Noise_Tex_FlipV;
            float _Noise_Tex_ClampU;
            float _Noise_Tex_ClampV;
            float _Noise_Uspeed;
            float _Noise_Vspeed;
            float _Noise_Offset;
            float _Noise_Brightness;
            float _VertexColorForLiquidColorToggle;
            float _VertexRForLiquidOpacityToggle;
            float _UseDissolveThresholdToggle;
            float _LiquidDissolveThreshold;
            float _SOFTPARTICLES;
            float _DepthThresh;
            float _DepthFade;
            float4 _DayColor;
            float _Fade;
            float _FadeLength;
            float _FadeOffset;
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
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Modules/ParticleView.hlsl"
        #include "Modules/ParticleSampling.hlsl"
        #include "Modules/ToonDissolve.hlsl"

        struct LiquidInput
        {
            float3 positionOS : POSITION;
            float4 color : COLOR;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            float2 uv : TEXCOORD0;
            float2 random : TEXCOORD1;
        };

        struct LiquidData
        {
            float4 positionCS : SV_POSITION;
            float4 color : COLOR;
            float4 uv : TEXCOORD0;
            float2 normalUV : TEXCOORD1;
            float3 tangentWS : TEXCOORD2;
            float3 normalWS : TEXCOORD3;
            float3 bitangentWS : TEXCOORD4;
            float4 screen : TEXCOORD5;
            float fade : TEXCOORD8;
        };

        LiquidData LiquidVertex(LiquidInput v)
        {
            LiquidData i = (LiquidData)0;
            float3 world = TransformObjectToWorld(v.positionOS);
            i.fade = 1;
            if (_Fade)
            {
                i.fade = saturate((-TransformWorldToView(world).z - _FadeOffset) / _FadeLength);
                if (i.fade <= 0) return i;
            }
            i.positionCS = TransformWorldToHClip(world);
            i.screen = ComputeScreenPos(i.positionCS);
            i.positionCS.z -= _MHYZBias * i.positionCS.w;
            i.color = v.color;
            // The source adds the unscaled U coordinate to the scrolling term.
            float scroll = (frac(_Uspeed * _Time.y) + v.uv.x) * _UspeedToggle;
            i.uv.xy = LAYER_UV(_LiquidTex, v.uv, float2(scroll, 0));
            i.normalUV = LAYER_UV(_Normalmap, v.uv, float2(scroll, 0));
            i.uv.zw = LAYER_UV(_Noise_Tex, v.uv, frac(float2(_Noise_Uspeed, _Noise_Vspeed) * _Time.y));
            i.uv.zw += v.random * _Noise_Tex_MirrorAdapt.xy * _NoiseRandomToggle;
            i.tangentWS = TransformObjectToWorldDir(v.tangentOS.xyz);
            i.normalWS = TransformObjectToWorldNormal(v.normalOS);
            i.bitangentWS = cross(i.normalWS, i.tangentWS) * (v.tangentOS.w * GetOddNegativeScale());
            return i;
        }

        float4 LiquidFragment(LiquidData i) : SV_Target
        {
            ApplyDitherAlpha(i.positionCS.xy, _DitherAlpha);
            float noise = 0;
            if (_NoiseToggle)
                noise = (LAYER_SAMPLE(_Noise_Tex, i.uv.zw).r - _Noise_Offset) * _Noise_Brightness;
            float2 liquid = LAYER_SAMPLE(_LiquidTex, i.uv.xy + noise * _LiquidTex_MirrorAdapt.xy).rg;
            float threshold = 1 - i.color.a;
            float2 uv = i.normalUV + noise * _Normalmap_MirrorAdapt.xy;
            uv += (threshold * _NormalIntensity) * uv;
            float3 n = LAYER_SAMPLE(_Normalmap, uv).rgb * 2 - 1;
            float3 world = n.x * i.tangentWS + n.y * i.bitangentWS + n.z * i.normalWS;
            float2 coord = mul((float3x3)UNITY_MATRIX_V, world).xy * _MatcapSize * 0.5 + 0.5;
            float4 matcap = LAYER_SAMPLE(_Matcap, coord);
            if (_Matcap_ColorChannelSwitch != 0)
                matcap = lerp(_Matcap_DarkColor, _Matcap_LightColor, Channel(matcap, _Matcap_ColorChannelSwitch - 1, 0));
            float3 tint = _VertexColorForLiquidColorToggle == 1 ? i.color.rgb : _Color.rgb;
            float3 color = clamp(matcap.rgb * (tint * _ColorBrightness), 0, _ColorBrightnessMax);
            if (_UseDissolveThresholdToggle == 1) threshold = max(threshold, _LiquidDissolveThreshold);
            float alpha = liquid.r > threshold ? liquid.g : 0;
            if (_MatcapAlphaToggle == 1) alpha *= matcap.a;
            alpha *= _AlphaBrightness;
            if (_VertexRForLiquidOpacityToggle != 1) alpha *= i.color.r;
            alpha = saturate(alpha * _Alpha * _DayColor.a);
            if (_SOFTPARTICLES)
            {
                float gap = ParticleDepthGap(i.positionCS, i.screen.w);
                alpha *= ParticleDepthFade(gap, _DepthFade, _DepthThresh);
            }
            return float4(color * _DayColor.rgb * ParticleExposure(), alpha * i.fade);
        }
        ENDHLSL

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
            #pragma vertex LiquidVertex
            #pragma fragment LiquidFragment
            ENDHLSL
        }
    }
}
