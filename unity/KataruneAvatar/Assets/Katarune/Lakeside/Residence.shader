Shader "Katarune/Lakeside/Residence"
{
    Properties
    {
        [MainTexture] _BaseMap ("Surface", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1,1,1,1)
        [Normal] _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal strength", Float) = .5
        _Metallic ("Metal", Range(0,1)) = 0
        _Smoothness ("Polish", Range(0,1)) = .28
        _Emission ("Light", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _LIGHT_LAYERS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _BumpScale, _Metallic, _Smoothness, _Emission;
            CBUFFER_END

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                float2 uv : TEXCOORD1;
                half3 normal : TEXCOORD2;
                half4 tangent : TEXCOORD3;
                half2 visibility : TEXCOORD4;
            };

            Varyings vert(float3 p : POSITION, float3 n : NORMAL, float4 tangent : TANGENT,
                          float2 uv : TEXCOORD0, float4 visibility : COLOR)
            {
                Varyings o;
                o.world = TransformObjectToWorld(p);
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(n);
                o.tangent = half4(TransformObjectToWorldDir(tangent.xyz), tangent.w * GetOddNegativeScale());
                o.uv = uv;
                o.visibility = visibility.rg;
                return o;
            }

            half4 frag(Varyings i, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                half3 tn = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                half3 b = cross(i.normal, i.tangent.xyz) * i.tangent.w;
                half3 n = normalize(tn.x * i.tangent.xyz + tn.y * b + tn.z * i.normal);
                n *= IS_FRONT_VFACE(facing, 1, -1);
                half3 eye = GetWorldSpaceNormalizeViewDir(i.world);
                // Red stores local ambient visibility, green stores the fraction of visible sky.
                half ao = saturate(i.visibility.r);
                half sky = saturate(i.visibility.g);
                half3 indirect = (half3(.40,.345,.295) + half3(.66,.87,1.08) * sky) * ao;
                half3 reflected = reflect(-eye, n);
                float2 window = i.world.xy + reflected.xy * ((-5.6 - i.world.z) / min(-.01, reflected.z));
                float edge = min(6.1 - abs(window.x), min(window.y, 4.5 - window.y));
                half gloss = smoothstep(-1.2,1.1,edge) * saturate(-reflected.z * 4);
                half3 environment = half3(.28,.24,.2) + half3(.96,1.12,1.24) * gloss;
                half alpha = 1;
                BRDFData brdf;
                InitializeBRDFData(albedo, _Metallic, half3(0,0,0), _Smoothness, alpha, brdf);
                half3 light = EnvironmentBRDF(brdf, indirect, environment * ao * _Smoothness,
                    Pow4(1 - saturate(dot(n,eye))));
                #if defined(_ADDITIONAL_LIGHTS)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = i.world;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.pos);
                    uint count = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)
                        Light source = GetAdditionalLight(lightIndex, i.world, half4(1,1,1,1));
                        #if defined(_LIGHT_LAYERS)
                            if (IsMatchingLightLayer(source.layerMask, GetMeshRenderingLayer()))
                        #endif
                        light += LightingPhysicallyBased(brdf, source, n, eye);
                    LIGHT_LOOP_END
                #endif
                light += _Emission * albedo;
                half3 highlight = max(0, light - .65);
                light -= highlight * highlight / (.35 + highlight);
                return half4(light,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
