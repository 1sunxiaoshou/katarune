float3 ShadowBlend(float3 base, float4 layer, float weight, float mode)
{
    if (mode == 0) return base + layer.rgb * weight;
    if (mode == 1) return base * lerp(1, layer.rgb, weight);
    if (mode == 2) return lerp(base, layer.rgb, weight * layer.a);
    return base;
}

float4 ShadowBase(float2 baseUV)
{
    float2 uv = TransformUV(baseUV, _BaseTex_ST, float2(_BaseTex_Uspeed, _BaseTex_Vspeed),
        _BaseTex_MirrorAdapt.xy, 0, float2(_BaseTex_FlipU, _BaseTex_FlipV), _BaseTex_SwapUV,
        float2(_BaseTex_ClampU, _BaseTex_ClampV), _BaseTex_TexelSize.xy);
    float4 texel = SAMPLE_TEXTURE2D_BIAS(_BaseTex, sampler_BaseTex, uv, _BaseTexMipBias + _HalfResParticleSamplingMipBias);
    float v = Channel(texel, _BaseTexColorChannelSwitch, _BaseTexColorChannelInvert);
    float weight = saturate((v + _BaseTexGradientOffset) / max(_BaseTexGradientSoftness, 1e-6));
    float3 color = _BaseTexColorChannelSwitch == 4 ? texel.rgb :
        lerp(_BaseTexLerpColorDark.rgb, _BaseTexLerpColorLight.rgb, weight);
    float opacity = Channel(texel, _BaseTexAlphaChannelSwitch, _BaseTexAlphaChannelInvert) * _BaseTexAlphaBrightness;
    return float4(color * _BaseColor.rgb, opacity);
}

float ShadowOpacity(float alpha)
{
    return saturate(alpha * (_MainColor.a * _AlphaBrightness) * _DayColor.a * _Alpha);
}

void ShadowDetail(inout float4 layer, float2 coord, float2 maskUV, float3 viewWS, float3 normalWS)
{
    if (_DetailTexToggle)
    {
        float2 uv = coord * _DetailTex_ST.xy + _DetailTex_ST.zw + frac(float2(_DetailTex_Uspeed, _DetailTex_Vspeed) * _Time.y);
        float4 texel = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, uv);
        float3 detail = lerp(_DetailTexLerpColorDark.rgb, _DetailTexLerpColorLight.rgb,
            Channel(texel, _DetailTexColorChannelSwitch, 0));
        float4 mask = SAMPLE_TEXTURE2D(_DetailMask, sampler_DetailMask, maskUV * _DetailMask_ST.xy + _DetailMask_ST.zw);
        float weight = saturate(Channel(texel, _DetailTexAlphaChannelSwitch, 0) *
            Channel(mask, _DetailMaskChannelSwitch, 0) * _DetailMaskAlphaBrightness);
        layer.rgb = ShadowBlend(layer.rgb, float4(detail, 1), weight, _DetailTexColorBlendMode);
    }
    if (_EnableFresnel)
    {
        // The source interpolates unit vectors from the vertex stage.
        float edge = saturate((abs(dot(viewWS, normalWS)) - _FresnelColorRange) / max(_FresnelColorEdgeFade, 1e-6));
        edge = smoothstep(0, 1, edge);
        layer.rgb = ShadowBlend(layer.rgb, _FresnelColor, _FresnelColorInvert ? edge : 1 - edge, _FresnelColorBlendMode);
    }
}
