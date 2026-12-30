// The UV grid and the scroll grid are independent. The source uses truncation
// toward zero, including for negative scroll speeds, before wrapping the offset.
float2 PixelGrid(float2 value, float2 scale)
{
    return trunc(value * scale) / (scale - 1);
}

float2 PixelUV(float2 coord, float4 st, float grid, float2 scale, float polar,
               float2 speed, float stepSpeed, float2 speedScale)
{
    if (grid) coord = PixelGrid(coord, scale);
    if (polar)
    {
        float2 centered = coord - 0.5;
        const float angleScale = 0.15915507078170776;
        coord = float2(atan2(centered.x, centered.y) * angleScale + 0.5, length(centered) * 2);
    }
    float2 scroll = speed * _GlobalUVSpeedScale;
    if (stepSpeed) scroll = PixelGrid(scroll, speedScale);
    return coord * st.xy + st.zw + frac(scroll);
}

#define PIXEL_UV(T, i, stepSpeed, speedScale) PixelUV(T##UVSwitch ? i.uv1.xy : i.uv.xy, \
    T##_ST, T##UVPixelToggle, T##UVPixelScale.xy, T##PolarUVToggle, LAYER_SCROLL(T), stepSpeed, speedScale)
#define PIXEL_SCROLL_UV(T, i) PIXEL_UV(T, i, T##SpeedPixelToggle, T##SpeedPixelScale.xy)

float4 ParticleLayer(ParticleData i)
{
    float2 baseUV = PIXEL_SCROLL_UV(_BaseTex, i);
    float2 dissolveUV = PIXEL_SCROLL_UV(_DissolveTex, i);
    if (_BaseTexUVRandomToggle == 1) baseUV += i.uv.zw;
    if (_DissolveTexUVRandomToggle == 1) dissolveUV += i.uv.zw;
#ifdef PARTICLE_MOTION
    float4 texel = SAMPLE_TEXTURE2D(_BaseTex, sampler_BaseTex, baseUV);
    float4 mask = SAMPLE_TEXTURE2D(_DissolveTex, sampler_DissolveTex, dissolveUV);
    float opacity = Channel(texel, _BaseTexAlphaChannelSwitch, 0);
    float dissolve = Channel(mask, _DissolveTexChannelSwitch, 0);
    float coverage = saturate((dissolve + 2 * (i.color.a * _MainColor.a) * _DissolveValue - 1) * _AlphaEdgeFade);
    return float4(0, 0, 0, saturate(coverage * (opacity * _AlphaBrightness)) * _DayColor.a);
#else
    float4 texel = LAYER_SAMPLE(_BaseTex, baseUV);
    float opacity = Channel(texel, _BaseTexAlphaChannelSwitch, 0);
    float weight = saturate(Channel(texel, _BaseTexColorChannelSwitch, 0) * _LerpAlphaScaler);
    float3 color = _UseCustom2ColorToggle == 1 ? lerp(i.uv1.rgb, i.uv2.rgb, weight)
        : lerp(_LerpColorDark.rgb, _LerpColorLight.rgb, weight);
    if (_UseRamp) color = SAMPLE_TEXTURE2D(_RampTex, sampler_RampTex, weight.xx).rgb * _RampTintColor.rgb;
    if (_BaseTexColorChannelSwitch == 4) color = texel.rgb;
    if (_DetailTexToggle)
    {
        float4 detail = LAYER_SAMPLE(_DetailTex, PIXEL_SCROLL_UV(_DetailTex, i));
        float tint = saturate(Channel(detail, _DetailTexColorChannelSwitch, 0) * _DetailTexLerpScaler);
        float3 rgb = _UseDetailCustom2ColorToggle == 1 ? lerp(i.uv1.rgb, i.uv2.rgb, tint)
            : lerp(_DetailTexLerpColorDark.rgb, _DetailTexLerpColorLight.rgb, tint);
        if (_DetailTexColorChannelSwitch == 4) rgb = detail.rgb;
        if (_DetailTexColorBlendMode == 0) color += rgb;
        else if (_DetailTexColorBlendMode == 1) color *= rgb;
        else if (_DetailTexColorBlendMode == 2)
        {
            float alpha = Channel(detail, _DetailTexAlphaChannelSwitch, 0);
            color = lerp(color, rgb, alpha);
            opacity = lerp(opacity, 1, alpha);
        }
    }
    color = color * _ColorBrightness * i.color.rgb * _MainColor.rgb;
    float dissolve = Channel(LAYER_SAMPLE(_DissolveTex, dissolveUV), _DissolveTexChannelSwitch, 0);
    ApplyRemappedDissolve(color, opacity, i.color.a, dissolve);
    if (_MaskTexToggle)
    {
        float4 mask = LAYER_SAMPLE(_MaskTex, PIXEL_UV(_MaskTex, i, 0, 0));
        opacity *= Channel(mask, _MaskTexChannelSwitch, 0);
    }
    if (_LightToggle)
    {
        float light = saturate(dot(i.normalWS, GetMainLight().direction));
        color *= lerp(_DiffuseDrakColor.rgb, _DiffuseLightColor.rgb, light);
    }
    opacity *= _DayColor.a * _Alpha;
    if (_AlphaEdgeFadeToggle)
    {
        float angle = max(dot(normalize(i.viewAndDepth.xyz), normalize(i.normalWS)), 0.0001);
        opacity *= 1 - saturate(pow(max(0, _AlphaEdgeFadeInvertToggle ? angle : 1 - angle), _AlphaEdgeFadePower) * _AlphaEdgeFadeScale);
    }
    return float4(color * _DayColor.rgb * ParticleExposure(), opacity);
#endif
}
