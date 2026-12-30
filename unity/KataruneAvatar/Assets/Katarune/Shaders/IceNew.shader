Shader "miHoYo/Particles/Ice_New"
{
    Properties
    {
        [HDR] _Highlight_Color ("Highlight_Color", Color) = (0.7334559, 0.89700818, 0.97794122, 1)
        _Fresnal_Scale ("Fresnal_Scale", Float) = 6.9699998
        _Fresnal_Power ("Fresnal_Power", Float) = 5.6799998
        _FresnalEffectCubemap ("FresnalEffectCubemap", Float) = 0
        [HDR] _IceLightColor ("IceLightColor", Color) = (0.50735289, 0.96921033, 1, 1)
        [HDR] _IceDarkColor ("IceDarkColor", Color) = (0.1098039, 0.1686275, 0.17254899, 1)
        _UseVertexColorToggle ("UseVertexColorToggle", Float) = 1
        _CubeMap ("CubeMap", Cube) = "white" {}
        _CubeMapBrightness ("CubeMapBrightness", Float) = 1
        _Matcap ("Matcap", 2D) = "white" {}
        _MatCapSize ("MatCapSize", Float) = 1
        _Matcap_ColorChannelSwitch ("Matcap_ColorChannelSwitch", Float) = 0
        [HDR] _MatCapColor ("MatCapColor", Color) = (1, 1, 1, 1)
        [HDR] _Matcap_LightColor ("Matcap_LightColor", Color) = (1, 1, 1, 1)
        [HDR] _Matcap_DarkColor ("Matcap_DarkColor", Color) = (0, 0, 0, 1)
        _UseMatcap02Toggle ("UseMatcap02Toggle", Float) = 0
        _Matcap02 ("Matcap02", 2D) = "white" {}
        _Matcap02_ColorChannelSwitch ("Matcap02_ColorChannelSwitch", Float) = 0
        [HDR] _MatCap02Color ("MatCap02Color", Color) = (1, 1, 1, 1)
        [HDR] _Matcap02_LightColor ("Matcap02_LightColor", Color) = (1, 1, 1, 1)
        [HDR] _Matcap02_DarkColor ("Matcap02_DarkColor", Color) = (0, 0, 0, 1)
        _NormalMap ("NormalMap", 2D) = "bump" {}
        _NormalIntensity ("NormalIntensity", Color) = (1, 1, 0.91600001, 1)
        _GradientColorToggle ("GradientColorToggle", Float) = 0
        _GradientColor ("GradientColor", Color) = (0.2352941, 0.43042561, 1, 0)
        _GradientRange ("GradientRange", Float) = 1
        _Alpha ("Alpha", Float) = 1
        _GradientOffset ("GradientOffset", Float) = 0
        [HDR] _DayColor ("DayColor", Color) = (1, 1, 1, 1)
        _AlphaBrightness ("AlphaBrightness", Float) = 1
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
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURECUBE(_CubeMap); SAMPLER(sampler_CubeMap);
        TEXTURE2D(_Matcap); SAMPLER(sampler_Matcap);
        TEXTURE2D(_Matcap02); SAMPLER(sampler_Matcap02);
        TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
        float _HalfResParticleSamplingMipBias;
        CBUFFER_START(UnityPerMaterial)
            float4 _NormalMap_ST;
            float4 _Highlight_Color;
            float _Fresnal_Scale;
            float _Fresnal_Power;
            float _FresnalEffectCubemap;
            float4 _IceLightColor;
            float4 _IceDarkColor;
            float _UseVertexColorToggle;
            float _CubeMapBrightness;
            float _MatCapSize;
            float _Matcap_ColorChannelSwitch;
            float4 _MatCapColor;
            float4 _Matcap_LightColor;
            float4 _Matcap_DarkColor;
            float _UseMatcap02Toggle;
            float _Matcap02_ColorChannelSwitch;
            float4 _MatCap02Color;
            float4 _Matcap02_LightColor;
            float4 _Matcap02_DarkColor;
            float4 _NormalIntensity;
            float _GradientColorToggle;
            float4 _GradientColor;
            float _GradientRange;
            float _Alpha;
            float _GradientOffset;
            float4 _DayColor;
            float _AlphaBrightness;
            float _MHYZBias;
        CBUFFER_END

        struct IceAttributes
        {
            float3 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            float2 uv : TEXCOORD0;
            float4 color : COLOR;
        };
        struct IceSurface
        {
            float4 positionCS : SV_POSITION;
            float4 color : COLOR;
            float2 uv : TEXCOORD0;
            float3 view : TEXCOORD1;
            float3 tangent : TEXCOORD2;
            float3 normal : TEXCOORD3;
            float3 bitangent : TEXCOORD4;
        };
        IceSurface IceVertex(IceAttributes v)
        {
            IceSurface i;
            float3 world = TransformObjectToWorld(v.positionOS);
            i.positionCS = TransformWorldToHClip(world);
            i.positionCS.z -= _MHYZBias * i.positionCS.w;
            i.color = v.color;
            i.uv = TRANSFORM_TEX(v.uv, _NormalMap);
            i.view = _WorldSpaceCameraPos - world;
            i.tangent = TransformObjectToWorldDir(v.tangentOS.xyz);
            i.normal = TransformObjectToWorldNormal(v.normalOS);
            i.bitangent = cross(i.normal, i.tangent) * (v.tangentOS.w * GetOddNegativeScale());
            return i;
        }

        float3 IceMatcap(float4 texel, float channel, float3 dark, float3 light, float3 tint)
        {
            float mask = texel[clamp((int)channel - 1, 0, 3)];
            return (channel == 0 ? texel.rgb : lerp(dark, light, mask)) * tint;
        }

        float4 IceFragment(IceSurface i) : SV_Target
        {
            float3 V = SafeNormalize(i.view);
            float bias = _HalfResParticleSamplingMipBias;
            float3 raw = SAMPLE_TEXTURE2D_BIAS(_NormalMap, sampler_NormalMap, i.uv, bias).xyz * 2 - 1;
            // Ice_New uses two distinct normals. Intensity only affects the
            // reflection and Fresnel term, never the two MatCap lookups.
            float3 scaled = raw * _NormalIntensity.rgb;
            float3 N = i.tangent * scaled.x + i.bitangent * scaled.y + i.normal * scaled.z;
            float rim = max(0.0001, 1 - dot(N, V));
            float fresnel = pow(max(0.0001, saturate(rim * rim * rim * _Fresnal_Scale)), _Fresnal_Power);
            float3 direction = SafeNormalize(reflect(-V, N));
            float cube = SAMPLE_TEXTURECUBE(_CubeMap, sampler_CubeMap, direction).r;
            float3 ice = lerp(_IceDarkColor.rgb, _IceLightColor.rgb, saturate(cube * _CubeMapBrightness));
            if (_FresnalEffectCubemap != 0) ice *= fresnel;
            if (_GradientColorToggle != 0)
                ice = lerp(ice, _GradientColor.rgb * ice, saturate(i.uv.y * _GradientRange + _GradientOffset));

            float3 rawN = i.tangent * raw.x + i.bitangent * raw.y + i.normal * raw.z;
            float2 coord = TransformWorldToViewDir(rawN, false).xy * (_MatCapSize * 0.5) + 0.5;
            float4 texel = SAMPLE_TEXTURE2D_BIAS(_Matcap, sampler_Matcap, coord, bias);
            float3 cap = IceMatcap(texel, _Matcap_ColorChannelSwitch, _Matcap_DarkColor.rgb,
                _Matcap_LightColor.rgb, _MatCapColor.rgb);
            if (_UseMatcap02Toggle == 1)
            {
                float4 second = SAMPLE_TEXTURE2D_BIAS(_Matcap02, sampler_Matcap02, coord, bias);
                float3 cap2 = IceMatcap(second, _Matcap02_ColorChannelSwitch, _Matcap02_DarkColor.rgb,
                    _Matcap02_LightColor.rgb, _MatCap02Color.rgb);
                cap = lerp(cap, cap2, fresnel);
            }

            if (_FresnalEffectCubemap == 0) ice += _Highlight_Color.rgb * fresnel;
            float4 color = _UseVertexColorToggle != 0 ? i.color : 1;
            return float4(color.rgb * ((ice + cap) * _DayColor.rgb), color.a * _DayColor.a * _AlphaBrightness * _Alpha);
        }
        ENDHLSL
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite [_Zwrite]
            ZTest [_Ztest]
            Offset [_PolygonOffsetFactor], [_PolygonOffsetUnit]
            Blend [_SrcBlendMode] [_DstBlendMode], One OneMinusSrcAlpha
            BlendOp [_BlendOP], Add
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex IceVertex
            #pragma fragment IceFragment
            ENDHLSL
        }
    }
}
