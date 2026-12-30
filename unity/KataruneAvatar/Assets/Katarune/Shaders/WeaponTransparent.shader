Shader "miHoYo/Effects/Weapon_Transparent"
{
    Properties
    {
        _MainTex ("Main texture", 2D) = "white" {}
        _MainColor ("Main color", Color) = (1,1,1,1)
        _MainAlpha ("Main alpha", Float) = 1
        _UseVertexColorAlpha ("Use vertex alpha", Float) = 0
        _EmissionScaler ("Emission", Float) = 1
        _WeaponPatternTex ("Weapon pattern", 2D) = "white" {}
        _WeaponDissolveTex ("Weapon dissolve", 2D) = "white" {}
        [HDR] _WeaponPatternColor ("Weapon pattern color", Color) = (1.682, 1.568729, 0.6554853, 0)
        _Pattern_Speed ("Pattern speed", Float) = -0.033
        _WeaponDissolveValue ("Weapon visibility", Range(0, 1)) = 0
        _DissolveDirection_Toggle ("Reverse dissolve", Float) = 0
        _SkillEmisssionColor ("Skill emission", Color) = (0,0,0,0)
        _SkillEmisssionPower ("Skill emission power", Float) = 0.6
        _SkillEmissionScaler ("Skill emission scale", Float) = 3.2
        _MHYZBias ("Depth bias", Float) = 0
        _Cull ("Cull", Float) = 2
        _ZWrite ("Depth write", Float) = 1
        _SrcBlendMode ("Source blend", Float) = 1
        _DstBlendMode ("Destination blend", Float) = 0
        _BlendOP ("Blend operation", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Name "WeaponTransparent"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite [_ZWrite]
            Blend [_SrcBlendMode] [_DstBlendMode], One OneMinusSrcAlpha
            BlendOp [_BlendOP], Add
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST, _MainColor;
                float _EmissionScaler, _MainAlpha, _UseVertexColorAlpha, _MHYZBias;
                float4 _WeaponPatternTex_ST, _WeaponDissolveTex_ST;
                float4 _WeaponPatternColor, _SkillEmisssionColor;
                float _WeaponDissolveValue, _DissolveDirection_Toggle, _Pattern_Speed;
                float _SkillEmisssionPower, _SkillEmissionScaler;
            CBUFFER_END
            #define WEAPON_TRANSPARENT 1
            #include "Modules/WeaponEffects.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float3 viewWS : TEXCOORD3;
                float alpha : COLOR;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(world);
                output.positionCS.z -= _MHYZBias * output.positionCS.w;
                output.uv = input.uv;
                output.uv1 = input.uv1;
                output.normalWS = TransformObjectToWorldDir(input.normalOS);
                output.viewWS = SafeNormalize(_WorldSpaceCameraPos - world);
                output.alpha = input.color.a;
                return output;
            }

            float4 Fragment(Varyings input) : SV_Target
            {
                float2 strip = WeaponStrip(input.uv1);
                float4 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv * _MainTex_ST.xy + _MainTex_ST.zw);
                float3 glow = WeaponGlow(input.uv1, strip.g, dot(input.normalWS, input.viewWS), false);
                float alpha = strip.r * albedo.a * _MainColor.a * _MainAlpha;
                if (_UseVertexColorAlpha == 1) alpha *= input.alpha;
                return float4(albedo.rgb * _MainColor.rgb * _EmissionScaler + glow, alpha);
            }
            ENDHLSL
        }
    }
}
