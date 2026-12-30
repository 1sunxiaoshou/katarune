TEXTURE2D(_StockingsDetailTex); SAMPLER(sampler_StockingsDetailTex);
TEXTURE2D(_StockingsShadowRamp); SAMPLER(sampler_StockingsShadowRamp);

// This gate is the original light map band, independent of the region tint switch.
bool StockingRegion(float code)
{
    return _UseCharacterStockings > 0 && code >= 0.2 && code < 0.4;
}

float3 StockingNormal(ToonBasis frame, float3 normal, float3 mapped, float2 uv, float blue)
{
    float2 xy = SAMPLE_TEXTURE2D(_StockingsDetailTex, sampler_StockingsDetailTex, uv * _StockingsDetailTilingNear).rg;
    xy = (xy * 2 - 1) * _StockingsDetailScale;
    float3 local = float3(xy, sqrt(saturate(1 - dot(xy, xy))));
    float3 thread = MapToWorld(frame, normal, local);
    return blue <= 0.95 ? mapped + thread : mapped;
}

float3 StockingGradient(float2 uv)
{
    float2 p = saturate((uv.yx - 0.5) * _StockingsGradientLength + 0.5);
    float mode = _StockingsGradientTypeChoose;
    float g = mode == 0 ? p.x : mode == 1 ? 1 - p.x : mode == 2 ? 1 - p.x * (1 - p.x)
        : mode == 3 ? 1 - p.y * (1 - p.y) : mode == 4 ? 1 - p.y : 1;
    float3 color = lerp(_StockingsGradientLightColor.rgb, _StockingsGradientDarkColor.rgb, g);
    float3 ramp = SAMPLE_TEXTURE2D(_StockingsShadowRamp, sampler_StockingsShadowRamp, uv).rgb;
    return lerp(color, ramp, _UseGradientStockingRampColor);
}

ToonLight Fabric(ToonLight surface, float2 uv, float3 N, float3 L, float3 V, float3 mask, float distanceToCamera)
{
    float3 halfVector = SafeNormalize(L + SafeNormalize(V + float3(0, _StockingsSpecularShift, 0)));
    float h = max(0.0001, dot(N, halfVector));
    float band = smoothstep(0.5, _StockingsSpecularSharpe, saturate(pow(h, _StockingsSpecularRange)));
    float sheen = smoothstep(0.5, _StockingsSpecularDetailSharpe, saturate(pow(h, _StockingsSpecularDetailRange)));
    float3 spec = band * _StockingsSpecularColor.rgb * _StockingsSpecularScale
        + sheen * _StockingsSpecularDetailColor.rgb * _StockingsSpecularDetailScale;
    float fade = lerp(1, _StockingsSpecularFade, saturate(2 * (distanceToCamera - _StockingsSpecularDistance)));

    float nv = max(0.001, dot(N, V));
    float edge = 1 - saturate(pow(nv, _StockingsShadowRange));
    float3 shadow = _StockingsShadowColor.rgb;
    if (_UseSecondFresnel > 0)
    {
        float second = 1 - saturate(pow(nv, _StockingsSecondShadowRange));
        float soft = _StockingsSecondShadowSoft;
        second = lerp(second, step(0.5, second) * soft, soft);
        shadow = lerp(shadow, _StockingsSecondShadowColor.rgb, second);
        edge = saturate(edge + second);
    }
    float opacity = SAMPLE_TEXTURE2D(_StockingsDetailTex, sampler_StockingsDetailTex, uv).a;
    float pattern = SAMPLE_TEXTURE2D(_StockingsDetailTex, sampler_StockingsDetailTex,
        uv * _StockingsDetailPattenTiling).b;
    float weight = saturate(1 + (pattern - 1) * _StockingsDetailPattenScale + (1 - opacity));
    float3 thread = lerp(_StockingsDetailPattenColor.rgb, 1, weight);
    float3 tint = saturate(surface.diffuse * _StockingsLightColor.rgb * _StockingsLightScale);
    float3 fabric = lerp(surface.diffuse, tint, (1 - mask.b) * saturate(pow(nv, _StockingsLightRange))) * thread;
    if (_UseStockingWhite > 0.5)
        fabric = lerp(fabric, thread, saturate(opacity * (1 - weight)) * min(thread.r, min(thread.g, thread.b)));
    if (_UseGradientStocking > 0)
        fabric = lerp(fabric, StockingGradient(uv), _StockingsGradientStrength);
    surface.diffuse = saturate(lerp(fabric, fabric * shadow, edge));
    surface.specular += spec * mask.r * fade * thread;
    return surface;
}
