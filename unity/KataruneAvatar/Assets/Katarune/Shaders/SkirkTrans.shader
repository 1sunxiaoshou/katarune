Shader "miHoYo/Avatar/Character_Base_SkirkTrans"
{
    Properties
    {
        _MainColor ("MainColor", Color) = (1, 1, 1, 1)
        _MainTex ("MainTex", 2D) = "white" {}
        _MainColorScaler ("MainColorScaler", Float) = 1
        _MainAlpha ("MainAlpha", Float) = 1
        _SpecularColors ("SpecularColors", Color) = (1, 1, 1, 1)
        _SpecularRanges ("SpecularRanges", Float) = 0.1
        _SpecularScales ("SpecularScales", Float) = 1
        _SpecularShadowScales ("SpecularShadowScales", Float) = 0.5
        _LightsColor ("LightsColor", Color) = (1, 1, 1, 1)
        _ShadowsColor ("ShadowsColor", Color) = (0.5, 0.5, 0.5, 1)
        _ShadowArea ("ShadowArea", Float) = 0.55000001
        _UsingDitherAlpha ("UsingDitherAlpha", Float) = 0
        _DitherAlpha ("DitherAlpha", Float) = 1
        _UnderWaterDistanceDense ("UnderWaterDistanceDense", Float) = 0.15000001
        _Zwrite ("Zwrite", Float) = 1
        _Ztest ("Ztest", Float) = 4
        _PreStencilZwrite ("PreStencilZwrite", Float) = 0
        _CullMode ("CullMode", Float) = 2
        _PolygonOffsetFactor ("PolygonOffsetFactor", Float) = 0
        _PolygonOffsetUnit ("PolygonOffsetUnit", Float) = 0
        _SrcBlendMode ("SrcBlendMode", Float) = 1
        _DstBlendMode ("DstBlendMode", Float) = 0
        _BlendOP ("BlendOP", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull [_CullMode]
        Offset [_PolygonOffsetFactor], [_PolygonOffsetUnit]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
        CBUFFER_START(UnityPerMaterial)
            float4 _MainColor;
            float4 _MainTex_ST, _MainTex_TexelSize;
            float _MainColorScaler;
            float _MainAlpha;
            float4 _SpecularColors;
            float _SpecularRanges;
            float _SpecularScales;
            float _SpecularShadowScales;
            float4 _LightsColor;
            float4 _ShadowsColor;
            float _ShadowArea;
            float _UsingDitherAlpha;
            float _DitherAlpha;
            float _UnderWaterDistanceDense;
            float _Zwrite;
            float _Ztest;
            float _PreStencilZwrite;
            float _CullMode;
            float _PolygonOffsetFactor;
            float _PolygonOffsetUnit;
            float _SrcBlendMode;
            float _DstBlendMode;
            float _BlendOP;
        CBUFFER_END
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_SSRObjectsDepthRenderTexture); SAMPLER(sampler_SSRObjectsDepthRenderTexture);
        float4 mhy_AvatarLightDir, mhy_CharacterOverrideLightDir;
        float4 _ClipPos, _ClipNormal, _mhyJittered, _mhyForwardConfig;
        float4x4 _DITHERMATRIX;

        struct SkirkInput
        {
            float3 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
        };

        struct SkirkData
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float3 view : TEXCOORD2;
            float3 world : TEXCOORD3;
            float4 screen : TEXCOORD4;
        };

        SkirkData SkirkVertex(SkirkInput v)
        {
            SkirkData i;
            i.world = TransformObjectToWorld(v.positionOS);
            i.positionCS = TransformWorldToHClip(i.world);
            if (_UsingDitherAlpha && _DitherAlpha < 0.95)
                i.positionCS.xy += 2 * i.positionCS.w * _mhyJittered.zw * float2(1, _ProjectionParams.x);
            i.screen = ComputeScreenPos(i.positionCS);
            i.uv = v.uv;
            i.normalWS = TransformObjectToWorldNormal(v.normalOS);
            i.view = SafeNormalize(_WorldSpaceCameraPos - i.world);
            return i;
        }

        void ClipSurface(SkirkData i)
        {
            if (_UsingDitherAlpha && _DitherAlpha < 0.95)
            {
                float2 size = _ScreenParams.xy * (_mhyForwardConfig.y > 0 ? 0.5 : 1);
                uint2 p = (uint2)(i.screen.xy / i.screen.w * size) & 3u;
                if (_DitherAlpha * 17 - _DITHERMATRIX[p.x][p.y] <= 0.01) discard;
            }
            clip(dot(i.world - _ClipPos.xyz, _ClipNormal.xyz));
        }

        float4 PreStencil(SkirkData i) : SV_Target
        {
            ClipSurface(i);
            return 0;
        }

        float4 SkirkFragment(SkirkData i, bool front : SV_IsFrontFace) : SV_Target
        {
            ClipSurface(i);
            float4 texel = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
            float3 n = SafeNormalize(i.normalWS) * (front ? 1 : -1);
            float3 light = mhy_CharacterOverrideLightDir.w > 0 ? mhy_CharacterOverrideLightDir.xyz : mhy_AvatarLightDir.xyz;
            if (!any(light)) light = GetMainLight().direction;
            bool lit = dot(n, light) >= _ShadowArea;
            float3 halfVector = SafeNormalize(light + i.view);
            float shine = step(1 - _SpecularRanges, saturate(dot(n, halfVector)));
            float3 specular = shine * _SpecularScales * _SpecularColors.rgb;
            if (!lit) specular *= _SpecularShadowScales;
            float3 base = texel.rgb * _MainColor.rgb;
            float3 diffuse = lit ? base * _MainColorScaler * _LightsColor.rgb : base * _ShadowsColor.rgb;
            float depth = SAMPLE_TEXTURE2D(_SSRObjectsDepthRenderTexture, sampler_SSRObjectsDepthRenderTexture, i.screen.xy / i.screen.w).r;
            float distance = (1 - depth) * _ProjectionParams.z - i.screen.w;
            float density = distance < 0 ? min(1, exp(distance * _UnderWaterDistanceDense)) : 1;
            return float4(diffuse + specular, saturate(texel.a + specular.r) * density * _MainAlpha);
        }
        ENDHLSL

        Pass
        {
            Name "TRANSPARENTPRESTENCIL"
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite [_PreStencilZwrite]
            ColorMask 0
            Stencil { Ref 133 Comp Always Pass Replace }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex SkirkVertex
            #pragma fragment PreStencil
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
            #pragma vertex SkirkVertex
            #pragma fragment SkirkFragment
            ENDHLSL
        }
        Pass
        {
            Name "SHADOWCASTER"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            ZWrite On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex SkirkVertex
            #pragma fragment PreStencil
            ENDHLSL
        }
    }
}
