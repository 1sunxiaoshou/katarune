TEXTURE2D(_StockingsDetailTex); SAMPLER(sampler_StockingsDetailTex);

bool StockingDetail(Surface input, int id, float opacity, out float2 weave, out float pattern)
{
    bool fabric = _UseCharacterStockings > 0.5 && id == 4 && any(input.fabricUV != 0);
    weave = SAMPLE_TEXTURE2D(_StockingsDetailTex, sampler_StockingsDetailTex,
        input.fabricUV * _StockingsDetailTilingNear).rg * 2 - 1;
    pattern = SAMPLE_TEXTURE2D(_StockingsDetailTex, sampler_StockingsDetailTex,
        input.fabricUV * _StockingsDetailPattenTiling).b;
    weave *= (fabric && opacity < 0.95) ? _StockingsDetailScale * 0.5 : 0;
    return fabric;
}

// Region four uses a separate untransformed UV set. Its pattern has much higher frequency
// than the albedo, so preserve the original mip chain and avoid hard thresholds on the weave.
float3 Fabric(float3 color, float3 N, float3 L, float3 V, float3 mask, float depth, float pattern)
{
    float3 halfVector = SafeNormalize(L + SafeNormalize(V + float3(0, _StockingsSpecularShift, 0)));
    float h = saturate(dot(N, halfVector));
    float band = smoothstep(0.5, _StockingsSpecularSharpe, pow(h, _StockingsSpecularRange));
    float sheen = smoothstep(0.5, _StockingsSpecularDetailSharpe, pow(h, _StockingsSpecularDetailRange));
    float3 spec = band * _StockingsSpecularColor.rgb * _StockingsSpecularScale
        + sheen * _StockingsSpecularDetailColor.rgb * _StockingsSpecularDetailScale;
    float3 tint = lerp(saturate(_StockingsLightColor.rgb * _StockingsLightScale),
        saturate(_StockingsLightDarkColor.rgb * _StockingsLightScaleInShadow) * _StockingsShadowColor.rgb, depth);
    // Blue preserves the base colour on opaque fabric. Red gates the sheen.
    tint = lerp(1, tint, 1 - mask.b);
    float3 thread = lerp(1, _StockingsDetailPattenColor.rgb, (1 - pattern) * _StockingsDetailPattenScale);
    return (color * tint + spec * mask.r) * thread;
}
