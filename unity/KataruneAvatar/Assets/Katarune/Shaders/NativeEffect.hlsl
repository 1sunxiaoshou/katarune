#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Modules/ToonDissolve.hlsl"
#include "Modules/ParticleView.hlsl"

TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
TEXTURE2D(_MaskTex); SAMPLER(sampler_MaskTex);
TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
TEXTURE2D(_DissolveTex); SAMPLER(sampler_DissolveTex);
TEXTURE2D(_MatcapTex); SAMPLER(sampler_MatcapTex);

float _KataruneStudyHDR;

CBUFFER_START(UnityPerMaterial)
    float4 _BaseTex_ST;
    float4 _MaskTex_ST;
    float4 _NoiseTex_ST;
    float4 _DissolveTex_ST;
    float4 _Color;
    float4 _BaseChannels;
    float4 _BaseTexLerpColorDark;
    float4 _BaseTexLerpColorLight;
    float4 _EmissionColor;
    float4 _BaseSpeed;
    float4 _NoiseParams;
    float4 _DissolveEdgeColor;
    float4 _DissolveSpeed;
    float4 _FresnelColor;
    float4 _DynamicEmissionColor;
    float _EmissionScaler;
    float _AlphaScale;
    float _AlphaCutoff;
    float _MaskChannel;
    float _DissolveProgress;
    float _DissolveEdgeWidth;
    float _DissolveDirection;
    float _DitherAlpha;
    float _DynamicEmission;
    float _FresnelPower;
    float _MatcapIntensity;
CBUFFER_END

struct EffectAttributes
{
    float3 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 color : COLOR;
    float4 uv : TEXCOORD0;
    float4 customData : TEXCOORD1;
};

struct EffectVaryings
{
    float4 positionCS : SV_POSITION;
    float4 uv : TEXCOORD0;
    float4 customData : TEXCOORD1;
    float3 positionWS : TEXCOORD2;
    float3 normalWS : TEXCOORD3;
    float4 color : COLOR;
};

EffectVaryings EffectVertex(EffectAttributes input)
{
    EffectVaryings o;
    o.positionWS = TransformObjectToWorld(input.positionOS);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    o.normalWS = TransformObjectToWorldNormal(input.normalOS);
    o.uv = input.uv;
    o.customData = input.customData;
    o.color = input.color;
    return o;
}

float4 EffectFragment(EffectVaryings input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
{
    ApplyDitherAlpha(input.positionCS.xy, _DitherAlpha);

    float time = _Time.y;
    float2 noiseOffset = 0;
#if defined(_EFFECT_NOISE)
    float2 noiseUV = input.uv.xy * _NoiseTex_ST.xy + _NoiseTex_ST.zw + _NoiseParams.xy * time;
    float2 noiseSample = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseUV).rg * 2.0 - 1.0;
    noiseOffset = noiseSample * _NoiseParams.z;
#endif

    float2 baseUV = input.uv.xy * _BaseTex_ST.xy + _BaseTex_ST.zw + _BaseSpeed.xy * time + noiseOffset;
    float4 baseSample = SAMPLE_TEXTURE2D_BIAS(_BaseTex, sampler_BaseTex, baseUV, _HalfResParticleSamplingMipBias);

    float coverage = _BaseChannels.y == 4 ? 1 : SampleDissolveChannel(baseSample, _BaseChannels.y);
    if (_BaseChannels.w > 0.5) coverage = 1.0 - coverage;
    // Single-channel effects pack independent masks into the same texture.
    float3 baseColor = baseSample.rgb;
    if (_BaseChannels.x < 3.5)
    {
        float weight = SampleDissolveChannel(baseSample, _BaseChannels.x);
        if (_BaseChannels.z > 0.5) weight = 1.0 - weight;
        baseColor = lerp(_BaseTexLerpColorDark.rgb, _BaseTexLerpColorLight.rgb, weight);
    }
    else if (_BaseChannels.z > 0.5) baseColor = 1.0 - baseColor;
    else if (_BaseChannels.x == 5) baseColor = 1;
    float3 rgb = baseColor * _Color.rgb * input.color.rgb * _EmissionColor.rgb * _EmissionScaler;
    float alpha = coverage * _Color.a * input.color.a * _AlphaScale;

#if defined(_EFFECT_MASK)
    float2 maskUV = input.uv.xy * _MaskTex_ST.xy + _MaskTex_ST.zw + _BaseSpeed.zw * time + noiseOffset * 0.5;
    float maskVal = SampleDissolveChannel(SAMPLE_TEXTURE2D_BIAS(_MaskTex, sampler_MaskTex, maskUV,
        _HalfResParticleSamplingMipBias), _MaskChannel);
    alpha *= maskVal;
#endif

    float3 N = SafeNormalize(IS_FRONT_VFACE(facing, true, false) ? input.normalWS : -input.normalWS);
    float3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);

#if defined(_EFFECT_MATCAP)
    float2 mcUV = TransformWorldToViewNormal(N).xy * 0.5 + 0.5;
    rgb += SAMPLE_TEXTURE2D(_MatcapTex, sampler_MatcapTex, mcUV).rgb * _MatcapIntensity;
#endif

#if defined(_EFFECT_FRESNEL)
    float fresnel = pow(saturate(1.0 - saturate(dot(N, V))), max(0.05, _FresnelPower));
    rgb += _FresnelColor.rgb * fresnel;
    alpha = saturate(alpha + _FresnelColor.a * fresnel);
#endif

#if defined(_EFFECT_DISSOLVE)
    float progress = saturate(_DissolveProgress + input.customData.x);
    if (progress > 0.0001)
    {
        float edge = EvaluateDissolveEdge(
            TEXTURE2D_ARGS(_DissolveTex, sampler_DissolveTex),
            input.uv.xy, _DissolveTex_ST, _DissolveSpeed.xy, _DissolveSpeed.z, noiseOffset * 0.5,
            progress, _DissolveDirection);
        float edgeBand;
        float3 edgeGlow = ComputeDissolveEdgeGlow(edge, _DissolveEdgeWidth, _DissolveEdgeColor, _EmissionScaler, edgeBand);
        rgb = lerp(rgb, edgeGlow, edgeBand);
    }
#endif

    if (_DynamicEmission > 0.0001)
        rgb += _DynamicEmissionColor.rgb * _DynamicEmission;

    if (_AlphaCutoff > 0.001)
        clip(alpha - _AlphaCutoff);

    if (_KataruneStudyHDR > 0.5)
        return float4(rgb, saturate(alpha));
    float3 excess = max(rgb - 0.8, 0);
    return float4(min(rgb, 0.8) + excess / (1 + 5 * excess), saturate(alpha));
}
