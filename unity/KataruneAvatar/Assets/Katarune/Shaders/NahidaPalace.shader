Shader "miHoYo/Effects/Nahida_Palace"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1, 1, 1, 1)
        _HolographicTex ("HolographicTex", 2D) = "white" {}
        [HDR] _HolographicColor ("HolographicColor", Color) = (0, 0, 0, 0)
        _DiffuseToHolographicLerp ("DiffuseToHolographicLerp", Float) = 2
        _BaseTex ("BaseTex", 2D) = "white" {}
        _BaseMaskTex ("BaseMaskTex", 2D) = "white" {}
        _NoiseTex ("NoiseTex", 2D) = "white" {}
        [HDR] _FlowLight_Color ("FlowLight_Color", Color) = (2.2051599, 2.6136401, 2.171628, 1)
        _FlowLightMask_SV ("FlowLightMask_SV", Vector) = (2, 3, 0.1, -0.30000001)
        [HDR] _Code_Color ("Code_Color", Color) = (0, 0, 0, 0)
        _Code_SV ("Code_SV", Vector) = (1, 1, 0, 0)
        [HDR] _Door_Color ("Door_Color", Color) = (0.3161765, 1, 0.4623732, 1)
        _Door_SV ("Door_SV", Vector) = (1, 1, 0, 0)
        _DiamondtTex ("DiamondtTex", 2D) = "white" {}
        [HDR] _DiamondColor ("DiamondColor", Color) = (0, 0, 0, 0)
        _DiamondSV ("DiamondSV", Vector) = (1, 1, 0, 0)
        [HDR] _DiamondColor_02 ("DiamondColor_02", Color) = (0, 0, 0, 0)
        _DiamondSV_02 ("DiamondSV_02", Vector) = (1, 1, 0, 0)
        _FlowLightTex ("FlowLightTex", 2D) = "white" {}
        _FlowLightPower ("FlowLightPower", Float) = 5
        _FlowLight_SV ("FlowLight_SV", Vector) = (0.050000001, -0.1, 0, 0)
        _DissloveRamp ("DissloveRamp", Float) = 0.3910414
        _DissloveSofe ("DissloveSofe", Float) = 10
        _DissloveNoisePower ("DissloveNoisePower", Float) = 0.1
        _DissloveBNoisePower ("DissloveBNoisePower", Float) = 0.1
        _DissloveNoiseTex ("DissloveNoiseTex", 2D) = "white" {}
        _DilssloveBNoiseSV ("DilssloveBNoiseSV", Vector) = (1, 1, 0, 0)
        _DilssloveNoiseSV ("DilssloveNoiseSV", Vector) = (1, 1, 0, 0)
        _DissloveEdge ("DissloveEdge", Float) = 1
        [HDR] _DissloveEdgeColor ("DissloveEdgeColor", Color) = (5.257, 3.32428, 3.32428, 0)
        _NormalTex ("NormalTex", 2D) = "bump" {}
        [HDR] _NormalColor ("NormalColor", Color) = (0, 0, 0, 0)
        _NormalFresnel ("NormalFresnel", Vector) = (0, 0, 0, 1)
        _AlphaFadeDistance ("AlphaFadeDistance", Float) = 2
        _AlphaFadeOffset ("AlphaFadeOffset", Float) = 0
        _AlphaScale ("AlphaScale", Float) = 0
        _AlphaFresnel ("AlphaFresnel", Float) = 0
        _AlphaBais ("AlphaBais", Float) = 0
        _Alphaness ("Alphaness", Float) = 0
        _DayColor ("DayColor", Color) = (1, 1, 1, 1)
        _VerOffsetLerp ("VerOffsetLerp", Float) = 0.5570538
        [HDR] _VertexColor ("VertexColor", Color) = (0, 0, 0, 0)
        _VerOffsetTex ("VerOffsetTex", 2D) = "white" {}
        _VerOffset_SV ("VerOffset_SV", Vector) = (3, 0.1, 0, 0)
        _SOFTPARTICLES ("SOFTPARTICLES", Float) = 0
        _DepthThresh ("DepthThresh", Float) = 1
        _DepthFade ("DepthFade", Float) = 1
        _Cull ("Cull", Float) = 2
        _MHYZBias ("MHYZBias", Float) = 0
        _PolygonOffsetUnit ("PolygonOffsetUnit", Float) = 0
        _PolygonOffsetFactor ("PolygonOffsetFactor", Float) = 0
        _SrcBlendMode ("SrcBlendMode", Float) = 1
        _DstBlendMode ("DstBlendMode", Float) = 0
        _BlendOP ("BlendOP", Float) = 0
        _Zwrite ("Zwrite", Float) = 1
        _Ztest ("Ztest", Float) = 4
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull [_Cull]
        Offset [_PolygonOffsetFactor], [_PolygonOffsetUnit]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_HolographicTex); SAMPLER(sampler_HolographicTex);
        TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
        TEXTURE2D(_BaseMaskTex); SAMPLER(sampler_BaseMaskTex);
        TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
        TEXTURE2D(_DiamondtTex); SAMPLER(sampler_DiamondtTex);
        TEXTURE2D(_FlowLightTex); SAMPLER(sampler_FlowLightTex);
        TEXTURE2D(_DissloveNoiseTex); SAMPLER(sampler_DissloveNoiseTex);
        TEXTURE2D(_NormalTex); SAMPLER(sampler_NormalTex);
        TEXTURE2D(_VerOffsetTex); SAMPLER(sampler_VerOffsetTex);
        CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float4 _HolographicTex_ST, _HolographicTex_TexelSize;
            float4 _HolographicColor;
            float _DiffuseToHolographicLerp;
            float4 _BaseTex_ST, _BaseTex_TexelSize;
            float4 _BaseMaskTex_ST, _BaseMaskTex_TexelSize;
            float4 _NoiseTex_ST, _NoiseTex_TexelSize;
            float4 _FlowLight_Color;
            float4 _FlowLightMask_SV;
            float4 _Code_Color;
            float4 _Code_SV;
            float4 _Door_Color;
            float4 _Door_SV;
            float4 _DiamondtTex_ST, _DiamondtTex_TexelSize;
            float4 _DiamondColor;
            float4 _DiamondSV;
            float4 _DiamondColor_02;
            float4 _DiamondSV_02;
            float4 _FlowLightTex_ST, _FlowLightTex_TexelSize;
            float _FlowLightPower;
            float4 _FlowLight_SV;
            float _DissloveRamp;
            float _DissloveSofe;
            float _DissloveNoisePower;
            float _DissloveBNoisePower;
            float4 _DissloveNoiseTex_ST, _DissloveNoiseTex_TexelSize;
            float4 _DilssloveBNoiseSV;
            float4 _DilssloveNoiseSV;
            float _DissloveEdge;
            float4 _DissloveEdgeColor;
            float4 _NormalTex_ST, _NormalTex_TexelSize;
            float4 _NormalColor;
            float4 _NormalFresnel;
            float _AlphaFadeDistance;
            float _AlphaFadeOffset;
            float _AlphaScale;
            float _AlphaFresnel;
            float _AlphaBais;
            float _Alphaness;
            float4 _DayColor;
            float _VerOffsetLerp;
            float4 _VertexColor;
            float4 _VerOffsetTex_ST, _VerOffsetTex_TexelSize;
            float4 _VerOffset_SV;
            float _SOFTPARTICLES;
            float _DepthThresh;
            float _DepthFade;
            float _Cull;
            float _MHYZBias;
            float _PolygonOffsetUnit;
            float _PolygonOffsetFactor;
            float _SrcBlendMode;
            float _DstBlendMode;
            float _BlendOP;
            float _Zwrite;
            float _Ztest;
        CBUFFER_END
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
            #pragma vertex PalaceVertex
            #pragma fragment PalaceFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Modules/ParticleView.hlsl"
            #include "Modules/ParticleSampling.hlsl"

            struct PalaceInput
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
            };

            struct PalaceData
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float4 uv : TEXCOORD0;
                float4 view : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float3 tangentWS : TEXCOORD3;
                float3 bitangentWS : TEXCOORD4;
                float4 flow : TEXCOORD6;
                float4 diamond : TEXCOORD7;
                float4 dissolve : TEXCOORD8;
                float4 mask : TEXCOORD9;
            };

            float2 Scroll(float2 uv, float4 sv)
            {
                return uv * sv.xy + frac(sv.zw * _Time.y);
            }

            PalaceData PalaceVertex(PalaceInput v)
            {
                PalaceData i;
                float3 world = TransformObjectToWorld(v.positionOS);
                i.positionCS = TransformWorldToHClip(world);
                i.positionCS.z -= _MHYZBias * i.positionCS.w;
                i.color = v.color;
                i.uv = float4(v.uv, v.uv2);
                i.view = float4(SafeNormalize(_WorldSpaceCameraPos - world), -TransformWorldToView(world).z);
                i.normalWS = TransformObjectToWorldNormal(v.normalOS);
                i.tangentWS = TransformObjectToWorldDir(v.tangentOS.xyz);
                i.bitangentWS = cross(i.normalWS, i.tangentWS) * (v.tangentOS.w * GetOddNegativeScale());
                i.flow.xy = Scroll(v.uv, _FlowLightMask_SV);
                i.flow.zw = TRANSFORM_TEX(v.uv, _FlowLightTex) + frac(_FlowLight_SV.xy * _Time.y);
                float2 uv = TRANSFORM_TEX(v.uv, _NoiseTex);
                i.diamond = float4(Scroll(uv, _DiamondSV), Scroll(uv, _DiamondSV_02));
                i.dissolve = float4(Scroll(v.uv2, _DilssloveBNoiseSV), Scroll(v.uv2, _DilssloveNoiseSV));
                i.mask = float4(TRANSFORM_TEX(v.uv2, _DissloveNoiseTex), TRANSFORM_TEX(v.uv2, _VerOffsetTex));
                return i;
            }

            #define PALACE_SAMPLE(T, uv) SAMPLE_TEXTURE2D(T, sampler##T, uv)

            float3 PalacePattern(PalaceData i, float3 flow)
            {
                float4 mask = PALACE_SAMPLE(_BaseMaskTex, i.uv.xy);
                float gate = PALACE_SAMPLE(_NoiseTex, i.flow.xy).g;
                float code = PALACE_SAMPLE(_NoiseTex, Scroll(i.uv.xy, _Code_SV)).r;
                float door = PALACE_SAMPLE(_NoiseTex, Scroll(i.uv.zw, _Door_SV)).b;
                float3 a = PALACE_SAMPLE(_DiamondtTex, i.diamond.xy).rgb;
                float3 b = PALACE_SAMPLE(_DiamondtTex, i.diamond.zw).rgb;
                float3 color = (gate * code * mask.b) * _Code_Color.rgb * _Code_Color.a;
                color += _FlowLight_Color.a * _FlowLight_Color.rgb * mask.r * gate * flow;
                color += door * _Door_Color.rgb * _Door_Color.a * mask.g * gate;
                color += a * _DiamondColor.rgb * _DiamondColor.a * mask.a * flow;
                color += b * mask.b * _DiamondColor_02.rgb * _DiamondColor_02.a * flow;
                return color;
            }

            float3 PalaceRim(PalaceData i, float3 view, float2 flow)
            {
                float3 texel = PALACE_SAMPLE(_NormalTex, i.uv.xy).xyz;
                float3 n = texel * 2 - 1;
                n.xy = n.xy * _NormalFresnel.w + flow;
                float3 normal = SafeNormalize(mul(SafeNormalize(n), float3x3(i.tangentWS, i.bitangentWS, i.normalWS)));
                float rim = pow(max(0.0001, 1 - dot(normal, view)), _NormalFresnel.z);
                rim = rim * _NormalFresnel.y + _NormalFresnel.x;
                return rim * _NormalColor.rgb * _NormalColor.a * (1 - texel.b);
            }

            float4 PalaceFragment(PalaceData i) : SV_Target
            {
                float3 view = SafeNormalize(i.view.xyz);
                float distance = i.view.w - _ProjectionParams.y;
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                float3 flow = PALACE_SAMPLE(_FlowLightTex, i.flow.zw).rgb * _FlowLightPower;
                float3 pattern = PalacePattern(i, flow);
                float3 rim = PalaceRim(i, view, flow.xy);
                float dissolve = PALACE_SAMPLE(_DissloveNoiseTex, i.mask.xy).r;
                dissolve += PALACE_SAMPLE(_DissloveNoiseTex, i.dissolve.xy).b * _DissloveNoisePower;
                dissolve += PALACE_SAMPLE(_DissloveNoiseTex, i.dissolve.zw).g * _DissloveBNoisePower;
                dissolve = saturate((dissolve - _DissloveRamp) * _DissloveSofe);
                float3 edge = frac(saturate(dissolve * _DissloveEdge)) * _DissloveEdgeColor.rgb;
                float4 base = PALACE_SAMPLE(_BaseTex, i.uv.xy);
                float3 surface = pattern + (base.rgb + (rim + edge));

                float facing = max(0.0001, 1 - saturate(dot(view, SafeNormalize(i.normalWS))));
                float fade = 1 - saturate((distance - 10) * 0.0125);
                float4 holo = PALACE_SAMPLE(_HolographicTex, i.uv.xy).r * _HolographicColor;
                // The rim tint and distance interval are literals in Nahida_Palace.
                holo.rgb += (facing * facing * facing * facing * facing) * fade * float3(0.2279412, 1, 0.64858007);
                float transition = saturate(_DiffuseToHolographicLerp - i.uv.w);
                float3 color = lerp(holo.rgb, surface, transition);
                float2 uv = screenUV * float2(_VerOffset_SV.x, (0.5 - 4 * _VerOffsetLerp) * _VerOffset_SV.y);
                uv += frac(_VerOffset_SV.zw * _Time.y);
                float offset = PALACE_SAMPLE(_VerOffsetTex, uv).g;
                color = lerp(color, offset * _VertexColor.rgb * flow, _VerOffsetLerp);

                float opacity = clamp((distance - _AlphaFadeOffset) / _AlphaFadeDistance, 0.2, 1) * _Alphaness * base.a;
                opacity = lerp(fade * holo.a, opacity, transition);
                float reveal = PALACE_SAMPLE(_VerOffsetTex, i.mask.zw).g - _VerOffsetLerp;
                opacity = lerp(opacity, saturate(base.a * reveal * 4), _VerOffsetLerp);
                float fresnel = saturate(1 - (pow(facing, _AlphaFresnel) * _AlphaScale + _AlphaBais));
                opacity *= i.color.a * _DayColor.a;
                opacity *= fresnel * dissolve;
                if (_SOFTPARTICLES)
                {
                    float gap = ParticleDepthGap(i.positionCS, rcp(i.positionCS.w));
                    opacity *= ParticleDepthFade(gap, _DepthFade, _DepthThresh);
                }
                color *= i.color.rgb * _Color.rgb * _DayColor.rgb;
                return float4(color * ParticleExposure(), saturate(opacity));
            }
            ENDHLSL
        }
    }
}
