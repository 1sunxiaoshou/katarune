#include "Modules/ParticleView.hlsl"
#define PARTICLE_PERSPECTIVE 1
#include "Modules/ParticleSampling.hlsl"

// Reconstructed Common_Base material semantics. Uniform switches keep particle material
// combinations available when the character is loaded from an independent AssetBundle.
float _MotionVectorDepthBias;
float4 _mhyForwardConfig;

struct Attributes
{
    float3 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 color : COLOR;
    float4 uv : TEXCOORD0;
    float4 uv2 : TEXCOORD1;
    float4 custom1 : TEXCOORD2;
    float4 custom2 : TEXCOORD3;
#ifdef COMMON_MOTION
    float3 previousOS : TEXCOORD4;
#endif
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float4 color : COLOR;
    float4 uv : TEXCOORD0;
    float4 uv2 : TEXCOORD1;
    float4 custom1 : TEXCOORD2;
    float4 custom2 : TEXCOORD3;
    float3 positionOS : TEXCOORD4;
    float3 positionWS : TEXCOORD5;
    float3 normalWS : TEXCOORD6;
    float4 viewAndDepth : TEXCOORD7;
    float fog : TEXCOORD8;
    float3 screenXYW : TEXCOORD11;
#ifdef COMMON_MOTION
    float4 currentCS : TEXCOORD9;
    float4 previousCS : TEXCOORD10;
#endif
};

#ifdef PARTICLE_GHOST
#define Parameter(i, id, value) (value)
#define Tint(i, id, value) (value)
#define UVOffset(i, id) 0
#define DISSOLVE_NOISE(i) float2(_NoiseIntensityOnDissolve_U, _NoiseIntensityOnDissolve_V)
#define MASK_NOISE(i) float2(_NoiseIntensityOnMask_U, _NoiseIntensityOnMask_V)
float2 SelectUV(Varyings i, float mode)
{
    if (mode == 0) return i.uv.xy;
    if (mode == 1) return i.uv2.xy;
    if (mode == 2) return i.custom1.xy;
    return mode == 3 ? i.screenXYW.xy / i.screenXYW.z : 0;
}
#else
#define DISSOLVE_NOISE(i) Parameter(i, 18, _NoiseIntensityOnDissolve)
#define MASK_NOISE(i) Parameter(i, 27, _NoiseIntensityOnMask)
// The first matching component wins. Custom1 adds UV offsets, Custom2 replaces scalars.
float SelectComponent(float4 codes, float4 values, float id, float fallback)
{
    bool4 match = codes == id;
    return match.x ? values.x : match.y ? values.y : match.z ? values.z : match.w ? values.w : fallback;
}

float Parameter(Varyings i, float id, float fallback)
{
    return _EnableCustomData ? SelectComponent(_CustomData2_Vector, i.custom2, id, fallback) : fallback;
}

float4 Tint(Varyings i, float id, float4 fallback)
{
    if (_EnableCustomData && _CustomData1_Color == id) return i.custom1;
    if (_EnableCustomData && _CustomData2_Color == id) return i.custom2;
    return fallback;
}

float2 UVOffset(Varyings i, float id)
{
    if (!_EnableCustomData) return 0;
    return float2(SelectComponent(_CustomData1_Vector, i.custom1, id, 0),
                  SelectComponent(_CustomData1_Vector, i.custom1, id + 1, 0));
}

float2 SelectUV(Varyings i, float mode)
{
    return mode == 2 ? i.screenXYW.xy * rcp(i.screenXYW.z) : mode == 1 ? i.uv2.xy : i.uv.xy;
}

#endif

// Each texture has a separate transform and sampler. Clamp after swapping axes.
#define MAP_UV(T, coord, speed, extra, randomUV, noise) TransformUV(coord, T##_ST, speed, T##_MirrorAdapt.xy, extra, \
    float2(T##_FlipU, T##_FlipV), T##_SwapUV, float2(T##_ClampU, T##_ClampV), T##_TexelSize.xy, randomUV, noise)
#define SCROLL(T, id) float2(Parameter(i, id, T##_Uspeed), Parameter(i, id + 1, T##_Vspeed))

#ifndef PARTICLE_GHOST
float3 VertexDisplacement(Varyings i, float3 normalOS)
{
    if (!_EnableVertexAnime) return 0;
    float2 uv = MAP_UV(_VertexAnimeTex, _VertexAnimeTexUVSwitch ? i.uv2.xy : i.uv.xy,
                      SCROLL(_VertexAnimeTex, 28), UVOffset(i, 9), 0, 0);
    float4 v = SAMPLE_TEXTURE2D_LOD(_VertexAnimeTex, sampler_VertexAnimeTex, uv, 0);
    float displacement = Parameter(i, 30, _VertexAnimeIntensity) *
        (Channel(v, _VertexAnimeTexChannelSwitch, _VertexAnimeTexChannelInvert) + Parameter(i, 31, _VertexAnimeOffset));
    if (_VertexAnimeMaskTexToggle)
    {
        uv = MAP_UV(_VertexAnimeMaskTex, _VertexAnimeMaskUVSwitch ? i.uv2.xy : i.uv.xy,
                    SCROLL(_VertexAnimeMaskTex, 32), UVOffset(i, 11), 0, 0);
        v = SAMPLE_TEXTURE2D_LOD(_VertexAnimeMaskTex, sampler_VertexAnimeMaskTex, uv, 0);
        displacement *= Channel(v, _VertexAnimeMaskTexChannelSwitch, 0);
    }
    return normalOS * displacement;
}

#endif

Varyings CommonVertex(Attributes input)
{
    Varyings i = (Varyings)0;
    i.color = input.color;
    i.uv = input.uv;
    i.uv2 = input.uv2;
    i.custom1 = input.custom1;
    i.custom2 = input.custom2;
    i.positionOS = PerspectivePosition(input.positionOS);
#ifndef PARTICLE_GHOST
    if (_UseAsParticleTrails)
    {
        i.uv.zw = input.custom2.xy;
        i.uv2 = input.uv;
        i.custom1 = input.uv2;
        i.custom2 = input.custom1;
    }
    i.positionOS += VertexDisplacement(i, input.normalOS);
#endif
    i.positionWS = TransformObjectToWorld(i.positionOS);
    i.positionCS = TransformWorldToHClip(i.positionWS);
    i.screenXYW = ComputeScreenPos(i.positionCS).xyw;
    float bias = _MHYZBias;
#ifdef COMMON_MOTION
    bias += 2 * _MotionVectorDepthBias + _MotionVectorsZBiasAdjust;
#endif
    i.positionCS.z -= bias * i.positionCS.w;
    i.normalWS = TransformObjectToWorldNormal(input.normalOS);
    i.viewAndDepth = float4(SafeNormalize(_WorldSpaceCameraPos - i.positionWS), -TransformWorldToView(i.positionWS).z);
    i.fog = ComputeFogFactor(i.positionCS.z);
#ifdef COMMON_MOTION
    float3 previous = unity_MotionVectorsParams.x > 0 ? input.previousOS : i.positionOS;
    i.previousCS = mul(_PrevViewProjMatrix, mul(UNITY_PREV_MATRIX_M, float4(previous, 1)));
    i.currentCS = mul(_NonJitteredViewProjMatrix, float4(i.positionWS, 1));
#endif
    return i;
}

#ifdef PARTICLE_GHOST
#include "Modules/GhostLayers.hlsl"
#else
float2 NoiseValue(Varyings i)
{
    if (!_NoiseTexToggle) return 0;
    float2 uv = MAP_UV(_NoiseTex, SelectUV(i, _NoiseTexUVSwitch), SCROLL(_NoiseTex, 8),
        UVOffset(i, 3), i.uv.zw * _NoiseTexUVRandomToggle, 0);
    float4 v = SAMPLE_TEXTURE2D_BIAS(_NoiseTex, sampler_NoiseTex, uv, _HalfResParticleSamplingMipBias);
    float intensity = Parameter(i, 10, _Noise_Brightness);
    return mad(intensity, Channel(v, _NoiseTexChannelSwitch, _NoiseTexChannelInvert),
               intensity * Parameter(i, 11, _Noise_Offset));
}

float4 BaseLayer(Varyings i, float2 noise)
{
    float2 uv = MAP_UV(_BaseTex, SelectUV(i, _BaseTexUVSwitch), SCROLL(_BaseTex, 4),
        UVOffset(i, 1), i.uv.zw * _BaseTexUVRandomToggle, noise * Parameter(i, 6, _NoiseIntensityOnBaseTex));
    float4 v = SAMPLE_TEXTURE2D_BIAS(_BaseTex, sampler_BaseTex, uv, _BaseTexMipBias + _HalfResParticleSamplingMipBias);
    float3 rgb = v.rgb;
    if (_BaseTexColorChannelSwitch != 4)
    {
        float value = _BaseTexColorChannelSwitch == 5 ? 1 : Channel(v, _BaseTexColorChannelSwitch, 0);
        if (_BaseTexColorChannelInvert) value = 1 - value;
        float gradient = saturate((value + Parameter(i, 40, _BaseTexGradientOffset)) /
                                  max(Parameter(i, 41, _BaseTexGradientSoftness), 1e-6));
        // Common_Ramp samples the diagonal of the original ramp, with no ST transform.
        if (_UseBaseRamp) rgb = SAMPLE_TEXTURE2D(_BaseRampTex, sampler_BaseRampTex, gradient.xx).rgb;
        else rgb = lerp(Tint(i, 4, _BaseTexLerpColorDark).rgb, Tint(i, 3, _BaseTexLerpColorLight).rgb, gradient);
    }
    float alpha = Channel(v, _BaseTexAlphaChannelSwitch, _BaseTexAlphaChannelInvert);
    return float4(rgb * Tint(i, 2, _BaseColor).rgb, alpha * Parameter(i, 3, _BaseTexAlphaBrightness));
}

#endif

void ApplyDissolve(Varyings i, float2 noise, inout float4 layer)
{
    if (!_DissolveTexToggle) return;
    float2 uv = MAP_UV(_DissolveTex, SelectUV(i, _DissolveTexUVSwitch), SCROLL(_DissolveTex, 16),
        UVOffset(i, 5), i.uv.zw * _DissolveTexUVRandomToggle, noise * DISSOLVE_NOISE(i));
    float4 v = SAMPLE_TEXTURE2D_BIAS(_DissolveTex, sampler_DissolveTex, uv, _HalfResParticleSamplingMipBias);
    float value = Channel(v, _DissolveTexChannelSwitch, _DissolveTexChannelInvert);
    float progress = _VertColADissolve ? 1 - i.color.a : Parameter(i, 19, _DissolveVal);
    if (_DirectionDissolveToggle)
    {
        progress = _VertColADirectionDissolve ? 1 - i.color.a : Parameter(i, 23, _DirectionDissolveValue);
        float3 dir = SafeNormalize(_DirectionDissolveDir.xyz);
        float projected = _DirectionDissolveMode == 3 ? dot(i.positionWS - GetObjectToWorldMatrix()._m03_m13_m23, dir)
                        : _DirectionDissolveMode == 2 ? dot(i.positionOS, dir)
                        : _DirectionDissolveMode == 1 ? dot(i.uv2.xy, dir.xy) : dot(i.uv.xy, dir.xy);
        value = lerp(projected, value, Parameter(i, 24, _DirectionDissolveTexWeight));
    }
    float fade = max(Parameter(i, 20, _DissolveEdgeFade), 1e-6);
    float width = Parameter(i, 21, _DissolveEdgeColorWidth);
    float edgeFade = max(Parameter(i, 22, _DissolveEdgeColorFade), 1e-6);
    float margin = max(fade, width);
    float distanceToEdge = value - (progress * (1 + 2 * margin) - margin);
    layer.a *= saturate(distanceToEdge / fade);
    float t = saturate((distanceToEdge - width + edgeFade) / edgeFade);
    float3 edge = Tint(i, 6, _DissolveEdgeColor).rgb;
#ifndef PARTICLE_GHOST
    if (_UseDissolveEdgeColorRamp)
        edge *= SAMPLE_TEXTURE2D(_DissolveEdgeColorRampTex, sampler_DissolveEdgeColorRampTex, t.xx).rgb;
#endif
    layer.rgb = lerp(edge, layer.rgb, t);
}

void ApplyFresnel(Varyings i, inout float4 layer)
{
    if (!_EnableFresnel) return;
    float angle = abs(dot(i.viewAndDepth.xyz, i.normalWS));
    float start = Parameter(i, 12, _FresnelColorRange);
    float f = smoothstep(start, start + max(1e-6, Parameter(i, 13, _FresnelColorEdgeFade)), angle);
    if (!_FresnelColorInvert) f = 1 - f;
    float4 color = Tint(i, 5, _FresnelColor);
#ifndef PARTICLE_GHOST
    if (_UseFresnelRamp)
        color.rgb *= SAMPLE_TEXTURE2D(_FresnelRampTex, sampler_FresnelRampTex, f.xx).rgb;
#endif
    if (_FresnelColorBlendMode == 1) layer.rgb += f * color.rgb;
    if (_FresnelColorBlendMode == 2) layer.rgb *= lerp(1, color.rgb, f);
    if (_FresnelColorBlendMode == 3) layer.rgb = lerp(layer.rgb, color.rgb, f * color.a);
    if (_FresnelAlphaToggle)
    {
        start = Parameter(i, 14, _FresnelAlphaRange);
        f = smoothstep(start, start + max(1e-6, Parameter(i, 15, _FresnelAlphaEdgeFade)), angle);
        layer.a *= _FresnelAlphaInvert ? f : 1 - f;
    }
}

float MaskAlpha(Varyings i, float2 noise, float alpha)
{
    if (!_MaskTexToggle) return alpha;
    float2 uv = MAP_UV(_MaskTex, SelectUV(i, _MaskTexUVSwitch), SCROLL(_MaskTex, 25),
        UVOffset(i, 7), i.uv.zw * _MaskTexUVRandomToggle, noise * MASK_NOISE(i));
    float4 mask = SAMPLE_TEXTURE2D_BIAS(_MaskTex, sampler_MaskTex, uv, _MaskTexMipBias + _HalfResParticleSamplingMipBias);
    float value = Channel(mask, _MaskTexChannelSwitch, _MaskTexChannelInvert);
    value = saturate((value + Parameter(i, 42, _MaskTexGradientOffset)) / max(Parameter(i, 43, _MaskTexGradientSoftness), 1e-6));
    return _MaskTexBlendMode ? alpha + value : alpha * value;
}

float Visibility(Varyings i)
{
    float visibility = 1;
    if (_EnableAlphaDistanceFade)
    {
        float d = i.viewAndDepth.w - _ProjectionParams.y;
        visibility = saturate((d - Parameter(i, 35, _AlphaFadeOffset)) / max(Parameter(i, 34, _AlphaFadeDistance), 1e-6));
        if (!_AlphaFadeDistanceInvertToggle) visibility = 1 - visibility;
        if (_AlphaFadeDistanceTwoWayToggle)
            visibility = min(visibility, 1 - saturate((d - Parameter(i, 37, _AlphaFadeOffsetTwoWay)) /
                             max(Parameter(i, 36, _AlphaFadeDistanceTwoWay), 1e-6)));
    }
    if (_DepthFadeToggle)
    {
        float gap = ParticleDepthGap(i.positionCS, i.viewAndDepth.w);
        visibility *= ParticleDepthFade(gap, Parameter(i, 39, _DepthFade), Parameter(i, 38, _DepthThresh));
    }
    return visibility;
}

float3 ParticleLight(Varyings i)
{
#ifdef PARTICLE_GHOST
    return 1;
#else
    if (!_CustomLightToggle) return 1;
    float3 delta = _CustomPointLightPos.xyz - i.positionWS;
    float3 direction = _CustomLightType ? SafeNormalize(delta) : -SafeNormalize(_CustomDirectionLitghtDir.xyz);
    float atten = _CustomLightType ? saturate(1 - length(delta) / max(_CustomPointLightRadius, 1e-6)) : 1;
    float light = saturate((dot(SafeNormalize(i.normalWS), direction) + _LightAreaRange) / max(_LightAreaFade, 1e-6));
    float t = atten * light;
    if (_UseDiffuseColorRamp)
        return SAMPLE_TEXTURE2D(_DiffuseColorRampTex, sampler_DiffuseColorRampTex, t.xx).rgb * _DiffuseLightColor.rgb;
    return lerp(_DiffuseDarkColor.rgb, _DiffuseLightColor.rgb, t);
#endif
}

float4 CommonFragment(Varyings i) : SV_Target
{
#ifndef COMMON_MOTION
    if (_UsingDitherAlpha)
    {
        float2 uv = i.screenXYW.xy * rcp(i.screenXYW.z);
        float2 size = _ScreenParams.xy * (_mhyForwardConfig.y > 0 ? 0.5 : 1);
        uint2 p = (uint2)(uv * size) & 3u;
        clip(_DitherAlpha * 17 - _DITHERMATRIX[p.x][p.y] - 0.01);
    }
#endif
    float2 noise = NoiseValue(i);
    float4 layer = BaseLayer(i, noise);
    ApplyFresnel(i, layer);
    ApplyDissolve(i, noise, layer);
    layer.a = MaskAlpha(i, noise, layer.a) * Visibility(i);
    layer.a *= Parameter(i, 2, _AlphaBrightness) * _DayColor.a * _Alpha;
    layer.a = saturate(layer.a * (_VertexColorAToggle ? i.color.a : 1));
    if (_AlphaClipToggle) clip(layer.a - _CutOff);
#ifdef COMMON_MOTION
    clip(layer.a - _MotionVectorsAlphaCutoff);
    return float4(CalcNdcMotionVectorFromCsPositions(i.currentCS, i.previousCS), 0, 1);
#else
    layer.rgb *= ParticleLight(i) * Tint(i, 1, _MainColor).rgb * Parameter(i, 1, _ColorBrightness) * _DayColor.rgb;
    if (_VertexColorRGBToggle) layer.rgb *= i.color.rgb;
    layer.rgb *= ParticleExposure();
    if (_EffectedByFog) layer.rgb = MixFog(layer.rgb, i.fog);
    return layer;
#endif
}
