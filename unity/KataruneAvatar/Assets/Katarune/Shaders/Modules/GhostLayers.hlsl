// Ghost shares the Common dissolve, fresnel and visibility stages, but uses
// independent U/V noise scales, an extra UV set and two detail textures.
float2 NoiseValue(Varyings i)
{
    if (!_NoiseTexToggle) return 0;
    float2 uv = MAP_UV(_NoiseTex, SelectUV(i, _NoiseTexUVSwitch), SCROLL(_NoiseTex, 8),
        0, i.uv.zw * _NoiseTexUVRandomToggle, 0);
    float4 texel = SAMPLE_TEXTURE2D_BIAS(_NoiseTex, sampler_NoiseTex, uv, _HalfResParticleSamplingMipBias);
    float sampleValue = Channel(texel, _NoiseTexChannelSwitch, _NoiseTexChannelInvert);
    return (sampleValue + _Noise_Offset) * float2(_Noise_U_Scale, _Noise_V_Scale);
}

float4 GhostColor(float4 texel, float rgbChannel, float invert, float alphaChannel, float alphaInvert,
                  float offset, float softness, float3 dark, float3 light, float brightness)
{
    float3 rgb = texel.rgb;
    if (rgbChannel != 4)
    {
        float value = Channel(texel, rgbChannel < 4 ? rgbChannel : 0, invert);
        rgb = lerp(dark, light, saturate((value + offset) / softness));
    }
    return float4(rgb, Channel(texel, alphaChannel, alphaInvert) * brightness);
}

#define GHOST_COLOR(T, texel) GhostColor(texel, T##ColorChannelSwitch, T##ColorChannelInvert, \
    T##AlphaChannelSwitch, T##AlphaChannelInvert, T##GradientOffset, T##GradientSoftness, \
    T##LerpColorDark.rgb, T##LerpColorLight.rgb, T##AlphaBrightness)

void BlendDetail(inout float4 layer, float4 detail, float3 tint, float rgbMode, float alphaMode)
{
    if (rgbMode == 0) layer.rgb += detail.rgb * tint;
    if (rgbMode == 1) layer.rgb *= detail.rgb * tint;
    if (alphaMode == 0) layer.a += detail.a;
    if (alphaMode == 1) layer.a *= detail.a;
}

float4 BaseLayer(Varyings i, float2 noise)
{
    float2 uv = MAP_UV(_MainTex, SelectUV(i, _BaseTexUVSwitch), SCROLL(_BaseTex, 4),
        0, i.uv.zw * _BaseTexUVRandomToggle, noise * float2(_NoiseIntensityOnBaseTex_U, _NoiseIntensityOnBaseTex_V));
    float4 texel = SAMPLE_TEXTURE2D_BIAS(_MainTex, sampler_MainTex, uv, _BaseTexMipBias + _HalfResParticleSamplingMipBias);
    float4 layer = GHOST_COLOR(_BaseTex, texel);
    float luma = dot(layer.rgb, float3(0.2126, 0.7152, 0.0722));
    layer.rgb = lerp(luma, layer.rgb, _BaseTexSaturation);
    layer.rgb = ((layer.rgb - 0.5) * _BaseTexContrast + 0.5) * _BaseColor.rgb;
    if (_DetailToggle)
    {
        uv = MAP_UV(_DetailTex, SelectUV(i, _DetailTexUVSwitch), float2(_DetailTex_Uspeed, _DetailTex_Vspeed),
            0, i.uv.zw * _DetailTexUVRandomToggle, 0);
        texel = SAMPLE_TEXTURE2D_BIAS(_DetailTex, sampler_DetailTex, uv, _DetailTexMipBias + _HalfResParticleSamplingMipBias);
        BlendDetail(layer, GHOST_COLOR(_DetailTex, texel), _DetailColor.rgb, _DetailColorBlendMode, _DetailAlphaBlendMode);
        uv = MAP_UV(_Detail2Tex, SelectUV(i, _Detail2TexUVSwitch), float2(_Detail2Tex_Uspeed, _Detail2Tex_Vspeed),
            0, i.uv.zw * _Detail2TexUVRandomToggle, 0);
        texel = SAMPLE_TEXTURE2D_BIAS(_Detail2Tex, sampler_Detail2Tex, uv, _Detail2TexMipBias + _HalfResParticleSamplingMipBias);
        BlendDetail(layer, GHOST_COLOR(_Detail2Tex, texel), _Detail2Color.rgb, _Detail2ColorBlendMode, _Detail2AlphaBlendMode);
    }
    if (_DirectionGradientToggle > 0.5)
    {
        float3 direction = normalize(_DirectionGradientDir.xyz);
        float3 relative = i.positionWS - GetObjectToWorldMatrix()._m03_m13_m23;
        float d = _DirectionGradientMode == 3 ? dot(i.positionOS, direction) : dot(relative, direction);
        if (_DirectionGradientMode <= 2)
            d = dot(SelectUV(i, _DirectionGradientMode), normalize(_DirectionGradientDir.xy));
        uv = float2(d * _DirectionGradientScale + _DirectionGradientOffset, 0.5);
        layer *= SAMPLE_TEXTURE2D(_DirectionGradientTex, sampler_DirectionGradientTex, uv) * _DirectionGradientTint;
    }
    return layer;
}
