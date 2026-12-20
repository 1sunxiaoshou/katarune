TEXTURE2D(_ShiningCustomIDMask_V2); SAMPLER(sampler_ShiningCustomIDMask_V2);

// Anchor flakes in UV space. Fade unresolved cells before they alias during motion.
float Sparkles(float2 uv, float tiling, float density, float radius, float nh)
{
    float2 grid = uv * tiling;
    float footprint = max(length(ddx(grid)), length(ddy(grid)));
    float3 seed = frac(floor(grid).xyx * float3(0.1031, 0.1030, 0.0973));
    seed += dot(seed, seed.yzx + 33.33);
    float2 random = frac((seed.xx + seed.yz) * seed.zy);
    float distanceToCenter = length(frac(grid) - 0.5);
    float width = max(0.001, footprint * 0.5);
    float coverage = 1 - smoothstep(radius - width, radius + width, distanceToCenter);
    float visibility = saturate(radius / width) * (1 - smoothstep(0.4, 1.0, footprint));
    float glint = smoothstep(0.75, 1, nh + 0.2 * (random.y - 0.5));
    return coverage * visibility * glint * step(random.x, density);
}

float3 Shining(Surface input, float2 uv, float3 mask, float3 N, float3 H)
{
    float3 color = 0;
    if (_UseCharacterShining_V2 > 0.5)
    {
        float4 ids = SAMPLE_TEXTURE2D(_ShiningCustomIDMask_V2, sampler_ShiningCustomIDMask_V2, uv);
        float amount = MaskChannel(ids, _ShiningCustomIDMaskChannel_V2);
        if (_UseShiningVColorMask_V2 > 0.5)
            amount *= MaskChannel(input.vertexColor, _ShiningVColorMaskChannel_V2);
        color += amount * _ShiningColor_V2.rgb * _ShiningIntensity_V2 * Sparkles(
            DetailUV(input, uv, _ShiningUVSwitch_V2), _ShiningTiling_V2, _ShiningDensity_V2, _ShiningSize_V2, dot(N, H));
    }
    else if (_UseCharacterShining > 0.5)
        color += mask.b * _ShiningColor.rgb * _ShiningIntensity
            * Sparkles(uv, _ShiningTiling, _ShiningDensity, _ShiningSize, dot(N, H));
    return color;
}
