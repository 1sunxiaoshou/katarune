Shader "miHoYo/Effects/Furina_Bubble"
{
    Properties
    {
        _Color ("Color", Color) = (0, 0.1940666, 0.65441167, 1)
        [HDR] _MeshEmissionColor ("MeshEmissionColor", Color) = (0, 0, 0, 0)
        _Brightness ("Brightness", Float) = 1
        _VetexAlpha_Enum ("VetexAlpha_Enum", Float) = 1
        _Alphaness ("Alphaness", Float) = 0.2
        _AlphaEdge ("AlphaEdge", Float) = 4
        _BaseTex ("BaseTex", 2D) = "white" {}
        _BaseTex_ColorChannelSwitch ("BaseTex_ColorChannelSwitch", Float) = 0
        _BaseTex_AlphaChannelSwitch ("BaseTex_AlphaChannelSwitch", Float) = 0
        _Screentex ("Screentex", 2D) = "white" {}
        _Screentex_UTile ("Screentex_UTile", Float) = 2
        _Screentex_VTile ("Screentex_VTile", Float) = 2
        _Screentex_Uspeed ("Screentex_Uspeed", Float) = 0
        _Screentex_Vspeed ("Screentex_Vspeed", Float) = -0.1
        _NoiseOnScreentex_Brightness ("NoiseOnScreentex_Brightness", Float) = 0.15000001
        [HDR] _ScreenColor_Light ("ScreenColor_Light", Color) = (1, 1, 1, 0)
        [HDR] _ScreenColor_Dark ("ScreenColor_Dark", Color) = (0.3602941, 0.3602941, 0.3602941, 0)
        _ScreenColorLerp_FresenelScale ("ScreenColorLerp_FresenelScale", Float) = 0
        _ScreenColorLerp_FresenelPower ("ScreenColorLerp_FresenelPower", Float) = 0
        _NoiseTex ("NoiseTex", 2D) = "white" {}
        _NoiseTex_ChannelSwich ("NoiseTex_ChannelSwich", Float) = 0
        _NoiseTex_Utile ("NoiseTex_Utile", Float) = 2
        _NoiseTex_Vtile ("NoiseTex_Vtile", Float) = 2
        _Noise_Offset ("Noise_Offset", Float) = 0
        _Noisetex_Uspeed ("Noisetex_Uspeed", Float) = 0
        _Noisetex_Vspeed ("Noisetex_Vspeed", Float) = -0.15000001
        _VerTex ("VerTex", 2D) = "bump" {}
        _Vertex_ChannelSwitch ("Vertex_ChannelSwitch", Float) = 0
        _Vertex_Uspeed ("Vertex_Uspeed", Float) = 0
        _Vertex_Vspeed ("Vertex_Vspeed", Float) = -0.15000001
        _VertexBrightness ("VertexBrightness", Float) = 1
        _Vertex_Mask ("Vertex_Mask", 2D) = "white" {}
        _VertexMask_ChannelSwitch ("VertexMask_ChannelSwitch", Float) = 0
        _MatcapTex ("MatcapTex", 2D) = "white" {}
        _NoiseOnMatcap_Brightness ("NoiseOnMatcap_Brightness", Float) = 0.050000001
        _Matcap_ChannelSwitch ("Matcap_ChannelSwitch", Float) = 1
        [HDR] _Matcap_Color ("Matcap_Color", Color) = (3.840353, 4.2396698, 5.0220022, 1)
        _Matcap_Size ("Matcap_Size", Float) = 1
        _ColorMatcapTex ("ColorMatcapTex", 2D) = "white" {}
        _NoiseOnColorTex_Brightness ("NoiseOnColorTex_Brightness", Float) = 0.30000001
        _ColorTex_Uspeed ("ColorTex_Uspeed", Float) = 0
        _ColorTex_Vspeed ("ColorTex_Vspeed", Float) = -0.15000001
        _DissloveTex ("DissloveTex", 2D) = "white" {}
        _DissloveTex_ChannelSwitch ("DissloveTex_ChannelSwitch", Float) = 0
        _DissloveTex_Uspeed ("DissloveTex_Uspeed", Float) = 0
        _DissloveTex_Vspeed ("DissloveTex_Vspeed", Float) = -0.15000001
        _NoiseOnDissloveTex_Brightness ("NoiseOnDissloveTex_Brightness", Float) = 0.30000001
        _DissloveGrandient ("DissloveGrandient", 2D) = "white" {}
        _DissloveGrandient_ChannelSwitch ("DissloveGrandient_ChannelSwitch", Float) = 0
        _DissloveGrandient_AlphaEdge ("DissloveGrandient_AlphaEdge", Float) = 0
        _SOFTPARTICLES ("SOFTPARTICLES", Float) = 0
        _DepthThresh ("DepthThresh", Float) = 1
        _DepthFade ("DepthFade", Float) = 1
        _DayColor ("DayColor", Color) = (1, 1, 1, 1)
        _MotionVectorsAlphaCutoff ("MotionVectorsAlphaCutoff", Float) = 0.1
        _Cull ("Cull", Float) = 2
        _MHYZBias ("MHYZBias", Float) = 0
        _PolygonOffsetFactor ("PolygonOffsetFactor", Float) = 0
        _PolygonOffsetUnit ("PolygonOffsetUnit", Float) = 0
        _SrcBlendMode ("SrcBlendMode", Float) = 1
        _DstBlendMode ("DstBlendMode", Float) = 0
        _BlendOP ("BlendOP", Float) = 0
        _Zwrite ("Zwrite", Float) = 1
        _Ztest ("Ztest", Float) = 4
        _EffectedByFog ("EffectedByFog", Float) = 0
        _ToonPerspectiveEnable ("ToonPerspectiveEnable", Float) = 0
        _ToonPerspectiveScale ("ToonPerspectiveScale", Float) = 1
        _ToonPerspectiveRadius ("ToonPerspectiveRadius", Float) = 1
        _ToonPerspectiveSmooth ("ToonPerspectiveSmooth", Float) = 1
        _ToonPerspectiveUseCamDistScale ("ToonPerspectiveUseCamDistScale", Float) = 0
        _ToonPerspectiveCamBeginDistance ("ToonPerspectiveCamBeginDistance", Float) = 0
        _ToonPerspectiveCamEndDistance ("ToonPerspectiveCamEndDistance", Float) = 1
        _ToonPerspectiveBeginScale ("ToonPerspectiveBeginScale", Float) = 1
        _ToonPerspectiveEndScale ("ToonPerspectiveEndScale", Float) = 1
        _ToonPerspectiveRootPosIndex ("ToonPerspectiveRootPosIndex", Float) = 0
        _DitherAlpha ("Dither Alpha", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "AllowDistortionVectors"="False" }
        Cull [_Cull]
        Offset [_PolygonOffsetFactor], [_PolygonOffsetUnit]
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Modules/ToonDissolve.hlsl"
        #include "Modules/ParticleView.hlsl"
        TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
        TEXTURE2D(_Screentex); SAMPLER(sampler_Screentex);
        TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
        TEXTURE2D(_VerTex); SAMPLER(sampler_VerTex);
        TEXTURE2D(_Vertex_Mask); SAMPLER(sampler_Vertex_Mask);
        TEXTURE2D(_MatcapTex); SAMPLER(sampler_MatcapTex);
        TEXTURE2D(_ColorMatcapTex); SAMPLER(sampler_ColorMatcapTex);
        TEXTURE2D(_DissloveTex); SAMPLER(sampler_DissloveTex);
        TEXTURE2D(_DissloveGrandient); SAMPLER(sampler_DissloveGrandient);
        CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float4 _MeshEmissionColor;
            float _Brightness;
            float _VetexAlpha_Enum;
            float _Alphaness;
            float _AlphaEdge;
            float4 _BaseTex_ST, _BaseTex_TexelSize;
            float _BaseTex_ColorChannelSwitch;
            float _BaseTex_AlphaChannelSwitch;
            float4 _Screentex_ST, _Screentex_TexelSize;
            float _Screentex_UTile;
            float _Screentex_VTile;
            float _Screentex_Uspeed;
            float _Screentex_Vspeed;
            float _NoiseOnScreentex_Brightness;
            float4 _ScreenColor_Light;
            float4 _ScreenColor_Dark;
            float _ScreenColorLerp_FresenelScale;
            float _ScreenColorLerp_FresenelPower;
            float4 _NoiseTex_ST, _NoiseTex_TexelSize;
            float _NoiseTex_ChannelSwich;
            float _NoiseTex_Utile;
            float _NoiseTex_Vtile;
            float _Noise_Offset;
            float _Noisetex_Uspeed;
            float _Noisetex_Vspeed;
            float4 _VerTex_ST, _VerTex_TexelSize;
            float _Vertex_ChannelSwitch;
            float _Vertex_Uspeed;
            float _Vertex_Vspeed;
            float _VertexBrightness;
            float4 _Vertex_Mask_ST, _Vertex_Mask_TexelSize;
            float _VertexMask_ChannelSwitch;
            float4 _MatcapTex_ST, _MatcapTex_TexelSize;
            float _NoiseOnMatcap_Brightness;
            float _Matcap_ChannelSwitch;
            float4 _Matcap_Color;
            float _Matcap_Size;
            float4 _ColorMatcapTex_ST, _ColorMatcapTex_TexelSize;
            float _NoiseOnColorTex_Brightness;
            float _ColorTex_Uspeed;
            float _ColorTex_Vspeed;
            float4 _DissloveTex_ST, _DissloveTex_TexelSize;
            float _DissloveTex_ChannelSwitch;
            float _DissloveTex_Uspeed;
            float _DissloveTex_Vspeed;
            float _NoiseOnDissloveTex_Brightness;
            float4 _DissloveGrandient_ST, _DissloveGrandient_TexelSize;
            float _DissloveGrandient_ChannelSwitch;
            float _DissloveGrandient_AlphaEdge;
            float _SOFTPARTICLES;
            float _DepthThresh;
            float _DepthFade;
            float4 _DayColor;
            float _MotionVectorsAlphaCutoff;
            float _MHYZBias;
            float _EffectedByFog;
            float _ToonPerspectiveEnable;
            float _ToonPerspectiveScale;
            float _ToonPerspectiveRadius;
            float _ToonPerspectiveSmooth;
            float _ToonPerspectiveUseCamDistScale;
            float _ToonPerspectiveCamBeginDistance;
            float _ToonPerspectiveCamEndDistance;
            float _ToonPerspectiveBeginScale;
            float _ToonPerspectiveEndScale;
            float _ToonPerspectiveRootPosIndex;
            float _DitherAlpha;
        CBUFFER_END
        #define PARTICLE_PERSPECTIVE 1
        #include "Modules/ParticleSampling.hlsl"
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
            #pragma vertex BubbleVertex
            #pragma fragment BubbleFragment
            #pragma multi_compile_fog
            #include "Modules/FurinaBubble.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "MOTIONVECTORS"
            Tags { "LightMode"="MotionVectors" }
            ColorMask RG
            ZWrite On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex BubbleVertex
            #pragma fragment BubbleFragment
            #define PARTICLE_MOTION 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"
            #include "Modules/FurinaBubble.hlsl"
            ENDHLSL
        }
    }
}
