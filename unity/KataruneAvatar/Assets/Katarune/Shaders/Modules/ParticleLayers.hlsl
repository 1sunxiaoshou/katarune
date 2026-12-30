#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "ToonDissolve.hlsl"
#include "ParticleView.hlsl"
#if defined(ONE_CHANNEL) || defined(UVMOVE_SINGLE) || defined(UVMOVE_TWO_MASKS) || (defined(DISSOLVE_FOUR) && !defined(PARTICLE_DISTORTION))
#define PARTICLE_PERSPECTIVE 1
#endif
#include "ParticleSampling.hlsl"

// The particle families use different TEXCOORD layouts and alpha formulas.
struct ParticleInput
{
    float3 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 color : COLOR;
    float4 uv : TEXCOORD0;
    float4 uv1 : TEXCOORD1;
    float4 uv2 : TEXCOORD2;
#ifdef PARTICLE_MOTION
    float3 previousOS : TEXCOORD4;
#endif
};

struct ParticleData
{
    float4 positionCS : SV_POSITION;
    float4 color : COLOR;
    float4 uv : TEXCOORD0;
    float4 uv1 : TEXCOORD1;
    float4 uv2 : TEXCOORD2;
    float4 baseNoise : TEXCOORD3;
    float4 masks : TEXCOORD4;
    float4 viewAndDepth : TEXCOORD5;
    float3 normalWS : TEXCOORD6;
    float fog : TEXCOORD7;
#ifdef PARTICLE_MOTION
    float4 currentCS : TEXCOORD8;
    float4 previousCS : TEXCOORD9;
#endif
};

#if defined(DISSOLVE_VERTEX)
float3 AnimatedDissolvePosition(ParticleInput v)
{
    // Vertex noise uses a coarser mip than the displacement and its mask.
    float2 noiseUV = LAYER_UV(_NoiseTex, v.uv.xy, LAYER_SCROLL(_NoiseTex));
    if (_NoiseTexUVRandomToggle == 1) noiseUV += v.uv.zw * _NoiseTex_MirrorAdapt.xy;
    float4 texel = LAYER_LOD(_NoiseTex, noiseUV, max(0, _HalfResParticleSamplingMipBias + 1));
    float noise = (Channel(texel, _NoiseTexChannelSwitch, 0) - _Noise_VertexAniOffset) * _Noise_VertexAniScale;
    float2 uv = LAYER_UV(_VertexAniNoiseTex, v.uv.xy, _VertexAniNoiseUVPannerXY.xy * _Time.y);
    float2 maskUV = LAYER_UV(_VertexAniNoiseMaskTex, v.uv.xy, _VertexAniNoiseMaskUVPannerXY.xy * _Time.y);
    uv += noise * _VertexAniNoiseTex_MirrorAdapt.xy;
    maskUV += noise * _VertexAniNoiseMaskTex_MirrorAdapt.xy;
    float level = max(0, _HalfResParticleSamplingMipBias);
    float3 wave = LAYER_LOD(_VertexAniNoiseTex, uv, level).rgb;
    // The exported channel switch maps both 0 and 1 to red, 2 to green, 3 to blue.
    float value = wave[clamp((int)_VertexAniChannelSwitch - 1, 0, 2)];
    float offset = (value - _VertexAniNoiseTexSubtract) * (_VertexAni_IntensityMultiple * _VertexAniNosieChannelNum);
    float mask = LAYER_LOD(_VertexAniNoiseMaskTex, maskUV, level).r;
    return v.positionOS + offset * mask * v.normalOS;
}
#endif

ParticleData ParticleVertex(ParticleInput v)
{
    ParticleData i = (ParticleData)0;
#if defined(DISSOLVE_VERTEX)
    float3 positionOS = AnimatedDissolvePosition(v);
#elif defined(PARTICLE_PERSPECTIVE)
    float3 positionOS = PerspectivePosition(v.positionOS);
#else
    float3 positionOS = v.positionOS;
#endif
    float3 world = TransformObjectToWorld(positionOS);
    i.positionCS = TransformWorldToHClip(world);
    i.positionCS.z -= _MHYZBias * i.positionCS.w;
    i.viewAndDepth = float4(SafeNormalize(_WorldSpaceCameraPos - world), -TransformWorldToView(world).z);
    i.normalWS = TransformObjectToWorldNormal(v.normalOS);
    i.fog = ComputeFogFactor(i.positionCS.z);
    i.color = v.color;
    i.uv = v.uv;
    i.uv1 = v.uv1;
    i.uv2 = v.uv2;
#if defined(DISTORTION_NEW)
    i.masks.xy = LAYER_UV(_DistortionTexRG, v.uv.xy, LAYER_SCROLL(_DistortionTexRG));
    i.masks.zw = v.uv.xy * _DistortionMask_ST.xy + _DistortionMask_ST.zw;
#elif defined(ONE_CHANNEL)
    i.uv.xy = v.uv.xy * _BaseTex_ST.xy + _BaseTex_ST.zw;
#elif defined(PARTICLE_DISTORTION)
#if defined(DISSOLVE_VERTEX)
    i.masks.xy = LAYER_UV(_DistortionTexRG, v.uv.xy, LAYER_SCROLL(_DistortionTexRG));
#else
    i.masks.xy = v.uv.xy * _DistortionTexRG_ST.xy + _DistortionTexRG_ST.zw;
    i.masks.zw = v.uv.xy * _DistortionMaskTex_ST.xy + _DistortionMaskTex_ST.zw;
#endif
#elif defined(DISSOLVE_VERTEX)
    i.baseNoise.xy = LAYER_UV(_BaseTex, v.uv.xy, LAYER_SCROLL(_BaseTex));
    i.baseNoise.zw = LAYER_UV(_NoiseTex, v.uv.xy, LAYER_SCROLL(_NoiseTex));
#elif defined(DISSOLVE_FOUR)
    // Only the mask wraps its offset before the per-texture flip and clamp.
    i.baseNoise.xy = LAYER_UV(_BaseTex, v.uv.xy, LAYER_SCROLL(_BaseTex));
    i.baseNoise.zw = LAYER_UV(_NoiseTex, v.uv.xy, LAYER_SCROLL(_NoiseTex));
    i.masks.xy = LAYER_UV(_DissolveTex, v.uv.xy, LAYER_SCROLL(_DissolveTex));
    i.masks.zw = LAYER_UV(_MaskTex, v.uv.xy, frac(float2(_MaskTexUspeed, _MaskTexVspeed) * _Time.y));
#elif defined(UVMOVE_SLANT)
    float2 baseUV = LAYER_UV(_BaseTex, v.uv.xy, frac(LAYER_SCROLL(_BaseTex)));
    baseUV += v.uv.yx * float2(_BaseTex_USlantPower, _BaseTex_VSlantPower) * _BaseTex_MirrorAdapt.xy;
    i.uv.zw = baseUV + v.uv1.xy * float2(_BaseTexURandomToggle, _BaseTexVRandomToggle) * _BaseTex_MirrorAdapt.xy;
    float2 speed = float2(_NoiseTex_Uspeed, _NoiseTex_Vspeed) * (_TimeScale * _Time.y);
    float2 noiseUV = LAYER_UV(_NoiseTex, v.uv.xy, frac(speed));
    noiseUV += v.uv.yx * float2(_NoiseTex_USlantPower, _NoiseTex_VSlantPower) * _NoiseTex_MirrorAdapt.xy;
    i.uv.xy = noiseUV + v.uv1.xy * _NoiseTexUVRandomToggle * _NoiseTex_MirrorAdapt.xy;
    i.masks.xy = LAYER_UV(_MaskTex, v.uv.xy, frac(LAYER_SCROLL(_MaskTex)));
#elif defined(UVMOVE_SINGLE)
    i.uv.xy = LAYER_UV(_NoiseTex, v.uv.xy, frac(LAYER_SCROLL(_NoiseTex)) + v.uv1.xy * _NoiseTexUVRandomToggle);
    i.uv.zw = LAYER_UV(_BaseTex, v.uv.xy, frac(LAYER_SCROLL(_BaseTex)) + v.uv1.xy * float2(_BaseTexURandomToggle, _BaseTexVRandomToggle));
    i.masks.xy = LAYER_UV(_MaskTex, v.uv.xy, frac(LAYER_SCROLL(_MaskTex)));
#elif defined(UVMOVE_TWO_MASKS)
    i.uv.xy = LAYER_UV(_NoiseTex01, v.uv.xy, frac(LAYER_SCROLL(_NoiseTex01)) + v.uv1.xy * _NoiseTex01UVmoveRandomToggle);
    i.uv.zw = LAYER_UV(_BaseTex, v.uv.xy, frac(LAYER_SCROLL(_BaseTex)) + v.uv1.xy * float2(_UmoveRandomToggle, _VmoveRandomToggle));
    i.masks.xy = LAYER_UV(_MaskTexture, v.uv.xy, frac(LAYER_SCROLL(_MaskTex)));
    i.masks.zw = LAYER_UV(_MaskTexture02, v.uv.xy, frac(LAYER_SCROLL(_MaskTex02)));
#endif
#ifdef PARTICLE_MOTION
    float3 previous = unity_MotionVectorsParams.x > 0 ? v.previousOS : positionOS;
    i.previousCS = mul(_PrevViewProjMatrix, mul(UNITY_PREV_MATRIX_M, float4(previous, 1)));
    i.currentCS = mul(_NonJitteredViewProjMatrix, float4(world, 1));
#endif
    return i;
}

float ParticleVisibility(ParticleData i)
{
#if defined(DISTORTION_NEW) || defined(DISSOLVE_ONE)
    return 1;
#else
    if (!_SOFTPARTICLES) return 1;
    float gap = ParticleDepthGap(i.positionCS, i.viewAndDepth.w);
    return ParticleDepthFade(gap, _DepthFade, _DepthThresh);
#endif
}

#if defined(DISSOLVE_REMAP) || defined(DISSOLVE_PIXELATE)
void ApplyRemappedDissolve(inout float3 color, inout float opacity, float amount, float dissolve)
{
#ifdef PARTICLE_MOTION
    amount *= _DissolveValue;
#else
    if (_DissolveEdgeToggle)
    {
        amount *= _DissolveValue;
        float inner = saturate((dissolve + 2 * amount * (1 - _DissolveEdgeWidth) - 1) * _AlphaEdgeFade);
        color = lerp(color, _DissolveEdgeCol.rgb, 1 - saturate(inner * _AlphaBrightness));
    }
#endif
    float coverage = saturate((dissolve + 2 * amount * _MainColor.a - 1) * _AlphaEdgeFade);
    opacity = saturate(coverage * (opacity * _AlphaBrightness));
}
#endif

#if defined(DISTORTION_NEW)
// MAIN is intentionally transparent. Only the DISTORTIONVECTORS pass
// encodes displacement for the later SceneUI resolve.
float4 ParticleLayer(ParticleData i)
{
    return float4(i.color.rgb * ParticleExposure(), 0);
}

float4 DistortionVectors(ParticleData i) : SV_Target
{
    float2 rg = LAYER_SAMPLE(_DistortionTexRG, i.masks.xy).rg;
    float2 shift = (rg - 0.5) * float2(-_DistortionRScaler, _DistortionGScaler);
    float4 mask = LAYER_SAMPLE(_DistortionMask, i.masks.zw);
    float alpha = Channel(mask, _DistortionMaskChannelToggle, 0) * i.color.a * _DistortionOpacity * _Alpha;
    return float4(saturate(shift + 0.498), 0, alpha);
}
#elif defined(DISSOLVE_ONE)
float4 ParticleLayer(ParticleData i)
{
    float2 uv = LAYER_UV(_BaseTex, i.uv.xy, LAYER_SCROLL(_BaseTex));
    float4 texel = LAYER_SAMPLE(_BaseTex, uv);
    float weight = _BaseTexColorChannelSwitch < 4 ? saturate(Channel(texel, _BaseTexColorChannelSwitch, 0) * _LerpAlphaScaler) : 0;
    float3 color = _UseCustom2ColorToggle == 1 ? lerp(i.uv1.rgb, i.uv2.rgb, weight)
        : lerp(_LerpColorDark.rgb, _LerpColorLight.rgb, weight);
    color *= i.color.rgb * _MainColor.rgb;
    float threshold = 1 - i.color.a * _MainColor.a;
    if (_DissolveRemapToggle == 1) threshold = lerp(-1 / _AlphaEdgeFade, 1, threshold);
    float mask = _BaseTexAlphaChannelSwitch < 4 ? Channel(texel, _BaseTexAlphaChannelSwitch, 0) : 0;
    float alpha = saturate((mask - threshold) * _AlphaEdgeFade);
    return float4(color * _ColorBrightness * _DayColor.rgb, saturate(alpha * _AlphaBrightness) * _DayColor.a * _Alpha);
}

// This material overwrites earlier vectors with the source's neutral value.
float4 DistortionVectors(ParticleData i) : SV_Target { return float4(0.498, 0.498, 0, 1); }
#elif defined(DISSOLVE_PIXELATE)
#include "Pixelate.hlsl"
#elif defined(ONE_CHANNEL)
float4 ParticleLayer(ParticleData i)
{
    float4 texel = LAYER_SAMPLE(_BaseTex, i.uv.xy);
    float value = Channel(texel, _BaseTexColorChannelSwitch, 0);
    float3 gradient = lerp(i.uv1.rgb, i.uv2.rgb, value);
    float3 color = lerp(_MainColor.rgb, gradient, _UseCustom2ColorToggle);
    color *= _ColorBrightness * i.color.rgb * _DayColor.rgb * 2;
    if (_UseLightProbe == 1)
        color *= lerp(1, saturate(SampleSH(SafeNormalize(i.normalWS))), _LightProbeLerp);
    float opacity = Channel(texel, _BaseTexAlphaChannelSwitch, 0) * i.color.a * _MainColor.a;
    opacity = saturate(opacity * ParticleVisibility(i) * _AlphaBrightness * 2);
    return float4(color, opacity * _DayColor.a * _Alpha);
}
#elif defined(DISSOLVE_FOUR) || defined(DISSOLVE_VERTEX)
#if defined(PARTICLE_DISTORTION)
float4 DistortionVectors(ParticleData i) : SV_Target
{
    float2 uv = i.masks.xy;
#if defined(DISSOLVE_VERTEX)
    float2 maskUV = i.uv.xy * _DistortionMaskTex_ST.xy + _DistortionMaskTex_ST.zw;
#else
    uv += LAYER_SCROLL(_DistortionTexRG) * _DistortionTexRG_MirrorAdapt.xy;
    float2 maskUV = i.masks.zw;
#endif
    float2 rg = LAYER_SAMPLE(_DistortionTexRG, uv).rg;
    float2 shift = (rg - 0.5) * float2(-_DistortionRScaler, _DistortionGScaler);
    float4 mask = LAYER_SAMPLE(_DistortionMaskTex, maskUV);
    float alpha = i.color.a * _MainColor.a * Channel(mask, _DistortionMaskChannelToggle, 0) * _DistortionOpacity;
#if !defined(DISSOLVE_VERTEX)
    alpha = (alpha * _Alpha) * ParticleVisibility(i);
#endif
    return float4(saturate(shift + 0.498), 0, alpha);
}
#endif

float4 ParticleLayer(ParticleData i)
{
    float noise = 0;
    if (_NoiseTexToggle || _NoiseTexToggleOnBaseTex)
    {
        float2 uv = i.baseNoise.zw + _NoiseTexUVRandomToggle * i.uv.zw * _NoiseTex_MirrorAdapt.xy;
        float4 sampleNoise = LAYER_SAMPLE(_NoiseTex, uv);
        noise = (Channel(sampleNoise, _NoiseTexChannelSwitch, 0) - _Noise_Offset) * _Noise_Brightness;
    }
    float2 baseUV = i.baseNoise.xy + _NoiseTexToggleOnBaseTex * noise * _BaseTex_MirrorAdapt.xy;
    float4 texel = LAYER_SAMPLE(_BaseTex, baseUV);
    float3 dark = _UseCustom2ColorToggle == 1 ? i.uv1.rgb : _LerpColorDark.rgb;
    float3 light = _UseCustom2ColorToggle == 1 ? i.uv2.rgb : _LerpColorLight.rgb;
    float weight = saturate(Channel(texel, _BaseTexColorChannelSwitch, 0) * _LerpAlphaScaler);
    float3 color = _BaseTexColorChannelSwitch == 4 ? texel.rgb : lerp(dark, light, weight);
    color *= _ColorBrightness * i.color.rgb * _MainColor.rgb;
#if defined(DISSOLVE_VERTEX)
    float2 dissolveUV = LAYER_UV(_DissolveTex, i.uv.xy, LAYER_SCROLL(_DissolveTex));
    dissolveUV += _NoiseTexToggle * noise * _DissolveTex_MirrorAdapt.xy;
    if (_DissolveTexUVRandomToggle == 1) dissolveUV += i.uv.zw * _DissolveTex_MirrorAdapt.xy;
    i.masks.zw = LAYER_UV(_MaskTex, i.uv.xy, frac(float2(_MaskTexUspeed, _MaskTexVspeed) * _Time.y));
#else
    float2 dissolveUV = i.masks.xy + (_NoiseTexToggle * noise + i.uv.zw * _DissolveTexUVRandomToggle) * _DissolveTex_MirrorAdapt.xy;
#endif
    float dissolve = Channel(LAYER_SAMPLE(_DissolveTex, dissolveUV), _DissolveTexChannelSwitch, 0);
    float opacity = Channel(texel, _BaseTexAlphaChannelSwitch, 0);
#if defined(DISSOLVE_REMAP)
    // Remap keeps the base alpha outside the threshold. Its edge uses a
    // separate ramp with the same dissolve sample and a different width.
    ApplyRemappedDissolve(color, opacity, i.color.a, dissolve);
#else
    float visibility = ParticleVisibility(i);
#if !defined(DISSOLVE_VERTEX)
    if (_AlphaFadeByDistanceToggle)
    {
        float distance = i.viewAndDepth.w - _ProjectionParams.y;
        float fade = saturate((distance - _AlphaFadeOffset) / max(_AlphaFadeDistance, 1e-6));
        if (!_AlphaFadeDistanceInvertToggle) fade = 1 - fade;
        if (_AlphaFadeDistanceTwoWayToggle)
            fade = min(fade, 1 - saturate((distance - _AlphaFadeOffsetTwoWay) / max(_AlphaFadeDistanceTwoWay, 1e-6)));
        visibility *= fade;
    }
#endif
    opacity = saturate((opacity * dissolve - (1 - i.color.a * _MainColor.a)) * _AlphaEdgeFade);
    opacity = saturate(opacity * visibility * _AlphaBrightness);
#endif
    if (_MaskTexToggle)
    {
        float2 uv = i.masks.zw + _NoiseTexToggle * noise * _NoiseIntensityOnMaskTex;
        float mask = Channel(LAYER_SAMPLE(_MaskTex, uv), _MaskTexChannelSwitch, 0);
        opacity *= saturate((mask + _MaskTexGradientOffset) / max(_MaskTexGradientSoftness, 1e-6));
    }
#if defined(DISSOLVE_REMAP) && !defined(PARTICLE_MOTION)
    opacity *= ParticleVisibility(i);
#endif
    color *= _DayColor.rgb * ParticleExposure();
#if defined(DISSOLVE_REMAP) && defined(PARTICLE_MOTION)
    return float4(color, opacity * _DayColor.a);
#else
    return float4(color, opacity * _DayColor.a * _Alpha);
#endif
}
#elif defined(UVMOVE_SINGLE) || defined(UVMOVE_TWO_MASKS) || defined(UVMOVE_SLANT)
// UVmove programs use RGB/R/G/B/A for color and A/R/G/B/One for alpha.
float4 UVMoveBase(float4 sampleValue, float colorChannel, float alphaChannel)
{
    float3 color = colorChannel == 0 ? sampleValue.rgb : Channel(sampleValue, colorChannel - 1, 0);
    float opacity = alphaChannel == 0 ? sampleValue.a : alphaChannel == 4 ? 1 : Channel(sampleValue, alphaChannel - 1, 0);
    return float4(color, opacity);
}

#if defined(UVMOVE_TWO_MASKS) || defined(UVMOVE_SLANT)
float ParticleSoftEdge(ParticleData i)
{
    if (!_AlphaSoftedgeToggle) return 1;
    float nv = dot(SafeNormalize(i.viewAndDepth.xyz), SafeNormalize(i.normalWS));
    nv = lerp(nv, abs(nv), _AlphaSoftedgeTwoSideToggle);
    return 1 - saturate(pow(max(0.0001, 1 - clamp(nv, -1, 1)), _AlphaSoftedgePower) * _AlphaSoftedgeScale);
}
#endif

#if defined(UVMOVE_SINGLE) || defined(UVMOVE_SLANT)
float4 ParticleLayer(ParticleData i)
{
    float noise = 0;
    if (_NoiseTexToggle)
    {
        float4 texel = LAYER_SAMPLE(_NoiseTex, i.uv.xy);
        noise = mad(_Noise_Brightness, Channel(texel, _NoiseTexChannelSwitch, 0), _Noise_Brightness * _Noise_Offset);
    }
#if defined(UVMOVE_SLANT)
    float2 uv = i.uv.zw + noise * _BaseTex_MirrorAdapt.xy;
    float2 maskUV = i.masks.xy;
#else
    float2 uv = i.uv.zw + noise * _NoiseIntensityOnBaseTex * _BaseTex_MirrorAdapt.xy;
    float2 maskUV = i.masks.xy + noise * _NoiseIntensityOnMask * _MaskTex_MirrorAdapt.xy;
#endif
    float4 base = UVMoveBase(LAYER_SAMPLE(_BaseTex, uv), _BaseTexColorChannelSwitch, _BaseTexAlphaChannelSwitch);
#if defined(UVMOVE_SLANT)
    if (_2ColorToggle) base.rgb = lerp(_LerpColorDark.rgb, _LerpColorLight.rgb, base.r);
    float opacity = base.a;
#else
    float opacity = base.a * _BaseTexAlphaBrightness;
#endif
    if (_MaskTexToggle)
    {
        float mask = Channel(LAYER_SAMPLE(_MaskTex, maskUV), _MaskTexChannelSwitch, 0) * _MaskTexBrightness;
        opacity = _MaskTexBlendModeToggle ? opacity + mask : opacity * mask;
    }
#if defined(UVMOVE_SLANT)
    float3 color = base.rgb * _ColorBrightness * i.color.rgb * _MainColor.rgb * _DayColor.rgb;
    opacity *= ParticleSoftEdge(i) * ParticleVisibility(i);
    opacity = saturate(opacity * (_DayColor.a * _AlphaBrightness * i.color.a * _MainColor.a) * _Alpha);
#else
    float3 color = base.rgb * _ColorBrightness * _MainColor.rgb * i.color.rgb * _DayColor.rgb;
    opacity *= ParticleVisibility(i);
    opacity = saturate(opacity * _AlphaBrightness * _MainColor.a * (i.color.a * _DayColor.a) * _Alpha);
#endif
    return float4(color * ParticleExposure(), opacity);
}
#else
float4 ParticleLayer(ParticleData i)
{
    float noise = 0;
    if (_NoiseTexToggle)
    {
        float4 texel = LAYER_SAMPLE(_NoiseTex01, i.uv.xy);
        noise = mad(_Noise_Brightness, Channel(texel, _NoiseTex01ChannelToggle, 0), _Noise_Brightness * _Noise_Offset);
    }
    float4 base = UVMoveBase(LAYER_SAMPLE(_BaseTex, i.uv.zw + noise * _BaseTex_MirrorAdapt.xy),
        _BaseTexColorChannelToggle, _BaseTexAlphaChannelToggle);
    float3 color = base.rgb;
    float opacity = base.a * _BaseTexAlphaScaler;
    float2 uv = i.masks.xy + noise * _MaskTexture_MirrorAdapt.xy * _NoiseIntensityOnMask;
    float2 uv2 = i.masks.zw + noise * _MaskTexture02_MirrorAdapt.xy * _NoiseIntensityOnMask02;
    float a = Channel(LAYER_SAMPLE(_MaskTexture, uv), _MaskTexChannelToggle, 0) * _MaskTexScaler;
    float b = Channel(LAYER_SAMPLE(_MaskTexture02, uv2), _MaskTex02ChannelToggle, 0) * _MaskTex02Scaler;
    float mask = _2MaskTexBlendModeToggle ? a + b : a * b;
    opacity = _MaskTexBlendModeToggle ? opacity + mask : opacity * mask;
    float coverage = opacity;
    opacity *= ParticleSoftEdge(i);
    color *= _ColorBrightness * i.color.rgb * _MainColor.rgb;
    if (_SOFTPARTICLES)
    {
        float gap = ParticleDepthGap(i.positionCS, i.viewAndDepth.w);
        if (_DepthBrightnessThrshold > 0.0001)
        {
            float edge = 1 - saturate(abs(gap / _DepthBrightnessThrshold));
            color += _DepthBrightnessColor.rgb * _DepthBrightnessColorScale * saturate(coverage * edge * _DepthBrightnessScale);
        }
        opacity *= ParticleDepthFade(gap, _DepthFade, _DepthThresh);
    }
    opacity = saturate(opacity * _DayColor.a * _AlphaBrightness * i.color.a * _MainColor.a * _Alpha);
    return float4(color * ParticleExposure() * _DayColor.rgb, opacity);
}
#endif
#endif

float4 ParticleFragment(ParticleData i) : SV_Target
{
    ApplyDitherAlpha(i.positionCS.xy, _DitherAlpha);
    float4 layer = ParticleLayer(i);
#ifdef PARTICLE_MOTION
    clip(layer.a - _MotionVectorsAlphaCutoff);
    return float4(CalcNdcMotionVectorFromCsPositions(i.currentCS, i.previousCS), 0, 1);
#else
    if (_EffectedByFog) layer.rgb = MixFog(layer.rgb, i.fog);
    return layer;
#endif
}
