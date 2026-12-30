#if defined(MARIONETTE_NEW_SHINING) || defined(STOCKINGS_NEW_SHINING)
    #include "CharacterShining.hlsl"
#endif

TEXTURE2D(_ShiningCustomIDMask_V2); SAMPLER(sampler_ShiningCustomIDMask_V2);

float3 SparkleRandom(float2 cell)
{
    float3 seed = frac(cell.xyx * float3(0.1031, 0.1030, 0.0973));
    seed += dot(seed, seed.yzx + 33.33);
    return frac((seed.xxy + seed.yzz) * seed.zyx);
}

// Anchor flakes in UV space. Fade unresolved cells before they alias during motion.
float Sparkles(float2 uv, float tiling, float density, float radius, float nh)
{
    float2 grid = uv * tiling;
    float footprint = max(length(ddx(grid)), length(ddy(grid)));
    float2 random = SparkleRandom(floor(grid)).xy;
    float distanceToCenter = length(frac(grid) - 0.5);
    float width = max(0.001, footprint * 0.5);
    float coverage = 1 - smoothstep(radius - width, radius + width, distanceToCenter);
    float visibility = saturate(radius / width) * (1 - smoothstep(0.4, 1.0, footprint));
    float glint = smoothstep(0.75, 1, nh + 0.2 * (random.y - 0.5));
    return coverage * visibility * glint * step(random.x, density);
}

float3 PackedSparkles(Surface input, float2 uv, float3 N, float3 H)
{
    float b = SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv).b;
    // Nearest B level in the packed BC7 normals (peaks at 0, 77, 128, 254/255).
    // The correspondence to A, G, B, R is inferred from the mesh UV regions.
    int id = b > (0.5 + 1.0) / 2 ? 0 : b > (0.3 + 0.5) / 2 ? 2 : b > 0.3 / 2 ? 1 : 3;
    // Grid = tiling, density, size, angle. Tint alpha carries the intensity.
    // Control = UV set, shape channel, vertex channel, minimum response.
    float4 grid = id == 0 ? _SparkGrid0 : id == 1 ? _SparkGrid1 : id == 2 ? _SparkGrid2 : _SparkGrid3;
    float4 tint = id == 0 ? _SparkTint0 : id == 1 ? _SparkTint1 : id == 2 ? _SparkTint2 : _SparkTint3;
    float4 control = id == 0 ? _SparkMask0 : id == 1 ? _SparkMask1 : id == 2 ? _SparkMask2 : _SparkMask3;
    float sn, cs;
    sincos(grid.w, sn, cs);
    float2x2 rotate = float2x2(cs, sn, -sn, cs);
    float2 st = mul(rotate, DetailUV(input, uv, control.x)) * grid.x;
    float2 dx = ddx(st), dy = ddy(st);
    float footprint = max(length(dx), length(dy));
    if (footprint <= 0 || footprint >= 1 || tint.w <= 0) return 0;
    float3 random = SparkleRandom(floor(st));
    float radius = grid.z * lerp(_SparkMinSize[id], _SparkMaxSize[id], random.y);
    if (radius <= 0) return 0;
    float2 local = frac(st) - 0.5;
    float mask = control.z < 0 ? 1 : MaskChannel(input.vertexColor, control.z);
    float nh = saturate(dot(N,H));
    float threshold = _SparkThreshold[id], width = _SparkSoftness[id];
    float spec = width > 0 ? smoothstep(threshold - width, threshold + width, nh) : step(threshold, nh);
    float gain = lerp(control.w, _SparkStrength[id], spec);
    float coverage = 0;
    if (control.y < 0)
    {
        float halfPixel = footprint * 0.5;
        local -= (random.xy - 0.5) * saturate(1 - 2 * radius);
        coverage = 1 - smoothstep(radius - halfPixel, radius + halfPixel, length(local));
        coverage *= saturate(radius * radius / (halfPixel * halfPixel));
    }
    else
    {
        float size = saturate(2 * radius);
        sincos((2 * random.x - 1) * _SparkRotation[id], sn, cs);
        float2x2 transform = float2x2(cs, sn, -sn, cs) / size;
        float2 shapeUV = mul(transform, local + (random.yz - 0.5) * (1 - size)) + 0.5;
        float4 shape = SAMPLE_TEXTURE2D_GRAD(_ShiningCustomIDMask_V2, sampler_ShiningCustomIDMask_V2,
            saturate(shapeUV), mul(transform, dx), mul(transform, dy));
        float edge = 0.5 - max(abs(shapeUV.x - 0.5), abs(shapeUV.y - 0.5));
        coverage = MaskChannel(shape, control.y) * smoothstep(0, footprint / size, edge);
    }
    float luminance = Luminance(tint.rgb);
    tint.rgb = max(0, lerp(luminance.xxx, tint.rgb, _SparkSaturation[id]));
    // Nyquist limit at two pixels per cell. Suppress cells smaller than a pixel.
    float weight = coverage * mask * gain * step(random.x, grid.y) * (1 - smoothstep(0.5, 1, footprint));
    return tint.rgb * tint.w * weight;
}

float3 Shining(Surface input, float2 uv, float3 mask, float4 packed, float3 N, float3 H)
{
    float3 color = 0;
    if (_PackedSparkles > 0.5)
        color = PackedSparkles(input, uv, N, H);
    else if (_UseCharacterShining_V2 > 0.5)
    {
        float4 ids = SAMPLE_TEXTURE2D(_ShiningCustomIDMask_V2, sampler_ShiningCustomIDMask_V2, uv);
        float amount = MaskChannel(ids, _ShiningCustomIDMaskChannel_V2);
        if (_UseShiningVColorMask_V2 > 0.5)
            amount *= MaskChannel(input.vertexColor, _ShiningVColorMaskChannel_V2);
        color += amount * _ShiningColor_V2.rgb * _ShiningIntensity_V2 * Sparkles(
            DetailUV(input, uv, _ShiningUVSwitch_V2), _ShiningTiling_V2, _ShiningDensity_V2, _ShiningSize_V2, dot(N, H));
    }
    else if (_UseCharacterShining > 0.5)
    {
#if defined(MARIONETTE_NEW_SHINING) || defined(STOCKINGS_NEW_SHINING)
        color += CharacterShining(uv, packed, input.positionWS);
#else
        color += mask.b * _ShiningColor.rgb * _ShiningIntensity
            * Sparkles(uv, _ShiningTiling, _ShiningDensity, _ShiningSize, dot(N, H));
#endif
    }
    return color;
}
