#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"
#include "ParticleView.hlsl"
#include "ParticleSampling.hlsl"

// The particle renderer packs Center, Rotation3D and SizeXYZ consecutively.
struct DecalInput
{
    float3 positionOS : POSITION;
    float4 color : COLOR;
    float4 centerRotationX : TEXCOORD0;
    float4 rotationYZSizeXY : TEXCOORD1;
    float2 sizeZAndAngle : TEXCOORD2;
};

struct DecalData
{
    float4 positionCS : SV_POSITION;
    float4 screen : TEXCOORD0;
    float3 ray : TEXCOORD1;
    float4 axisX : TEXCOORD3;
    float4 axisY : TEXCOORD4;
    float4 axisZ : TEXCOORD5;
    float4 color : TEXCOORD6;
    float4 scroll : TEXCOORD7;
    float2 noise : TEXCOORD8;
};

// Convert the three inverse projector axes to camera space before interpolation.
float4 DecalAxis(float3 axis, float3 center)
{
    float3 origin = unity_CameraToWorld._m03_m13_m23;
    return float4(mul(axis, (float3x3)unity_CameraToWorld), dot(axis, origin - center));
}

DecalData DecalVertex(DecalInput v)
{
    DecalData i = (DecalData)0;
    float3 world = TransformObjectToWorld(v.positionOS);
    i.positionCS = TransformWorldToHClip(world);
    i.screen = ComputeScreenPos(i.positionCS);
    i.ray = TransformWorldToView(world) * float3(-1, -1, 1);
    i.color = float4(_ColorBrightness * _DayColor.rgb, _DayColor.a * _AlphaBrightness) * v.color;
#if defined(DECAL_DETAIL)
    i.scroll = frac(float4(LAYER_SCROLL(_MaskTex), LAYER_SCROLL(_DetailTex)));
    i.noise = frac(LAYER_SCROLL(_NoiseTex));
#elif defined(DECAL_MASK)
    i.scroll.xy = frac(LAYER_SCROLL(_BaseTex));
#endif
    float3 center = v.centerRotationX.xyz;
    float3 euler = float3(v.centerRotationX.w, v.rotationYZSizeXY.xy);
    euler.y += _IsSubEmitterDecal ? v.sizeZAndAngle.y : _EulerAngleY;
    float3 s, c;
    sincos(euler, s, c);
    float3 size = float3(v.rotationYZSizeXY.zw, v.sizeZAndAngle.x);
    if (_DecalParticleScale > 0) size *= _DecalParticleScale;
    float3 invSize = rcp(size);
    float3 x = float3(c.y * c.z + s.y * s.z * s.x, s.z * c.x, c.y * s.z * s.x - s.y * c.z);
    float3 y = float3(s.y * c.z * s.x - c.y * s.z, c.z * c.x, s.y * s.z + c.y * c.z * s.x);
    float3 z = float3(s.y * c.x, -s.x, c.y * c.x);
    i.axisX = DecalAxis(x * invSize.x, center);
    i.axisY = DecalAxis(y * invSize.y, center);
    i.axisZ = DecalAxis(z * invSize.z, center);
    return i;
}

float4 DecalFragment(DecalData i) : SV_Target
{
    float2 screen = i.screen.xy / i.screen.w;
    float3 normal = SampleSceneNormals(screen);
    clip(SafeNormalize(normal).y - _MaxClampAngleCos);
    float depth = SampleSceneDepth(screen);
    float depth01 = unity_OrthoParams.w ? depth : rcp(_ZBufferParams.x * depth + _ZBufferParams.y);
    float4 camera = float4(depth01 * (i.ray * (_ProjectionParams.z / i.ray.z)), 1);
    float3 local = float3(dot(camera, i.axisX), dot(camera, i.axisY), dot(camera, i.axisZ));
    float3 bounds = 0.5 - abs(local);
    clip(bounds);
    float2 uv = float2(-local.x, local.z);
    if (_TurnOnAnnularUV)
    {
        // The decal and pixelate programs carry different angular coefficients.
        const float angleScale = 0.1591549515724182;
        uv = float2(atan2(uv.x, uv.y) * angleScale + 0.5, length(uv) * 2.02);
        clip(1 - uv.y);
    }
    else uv += 0.5;
    float fade = min(1, pow(max(0.01, (2 * bounds.y) / _VerticalFadeStart), _VerticalFadeExp));
#if defined(DECAL_DETAIL)
    float2 baseUV = LAYER_UV(_BaseTex, uv, frac(LAYER_SCROLL(_BaseTex)));
#elif defined(DECAL_MASK)
    float2 baseUV = LAYER_UV(_BaseTex, uv, i.scroll.xy);
#else
    float2 baseUV = uv * _BaseTex_ST.xy + _BaseTex_ST.zw;
#endif
    float4 texel = LAYER_SAMPLE(_BaseTex, baseUV);
    float value = Channel(texel, max(0, _BaseTexColorChannelSwitch - 1), 0);
    float3 color = _BaseTexColorChannelSwitch == 0 ? texel.rgb : value;
    float opacity = Channel(texel, _BaseTexAlphaChannelSwitch, 0);
#if defined(DECAL_DETAIL)
    float4 coords = uv.xyxy * float4(_MaskTex_ST.xy, _DetailTex_ST.xy) + float4(_MaskTex_ST.zw, _DetailTex_ST.zw);
    coords += i.scroll * float4(_MaskTex_MirrorAdapt.xy, _DetailTex_MirrorAdapt.xy);
    float2 detailUV = coords.zw;
    if (_NoiseTexToggleOnDetail)
    {
        float4 noise = LAYER_SAMPLE(_NoiseTex, LAYER_UV(_NoiseTex, uv, i.noise));
        float shift = Channel(noise, _NoiseTexChannelSwitch, 0) * _Noise_Brightness + _Noise_Brightness * _Noise_Offset;
        detailUV += shift * _DetailTex_MirrorAdapt.xy;
    }
    float4 detail = LAYER_SAMPLE(_DetailTex, detailUV);
    color = color * _BaseColor.rgb + Channel(detail, _DetailTexColorChannelSwitch, 0) * _DetailColor.rgb;
    opacity *= Channel(detail, _DetailTexAlphaChannelSwitch, 0);
    float4 mask = LAYER_SAMPLE(_MaskTex, coords.xy);
    opacity *= Channel(mask, _MaskTexChannelSwitch, 0);
#elif defined(DECAL_MASK)
    if (_2ColorLerpToggle)
        color = lerp(_LerpColorDark.rgb, _LerpColorLight.rgb, saturate(value * _LerpAlphaScaler));
    float2 maskUV = FinishParticleUV(uv * _MaskTex_ST.xy + _MaskTex_ST.zw,
        float2(_MaskTex_FlipU, _MaskTex_FlipV), _MaskTex_SwapUV,
        float2(_MaskTex_ClampU, _MaskTex_ClampV), _MaskTex_TexelSize.xy);
    float4 mask = SAMPLE_TEXTURE2D_LOD(_MaskTex, sampler_MaskTex, maskUV, max(0, _HalfResParticleSamplingMipBias));
    opacity *= Channel(mask, _MaskTexChannelSwitch, 0);
#endif
    return float4(color * ParticleExposure() * i.color.rgb, fade * saturate(opacity * i.color.a));
}
