float4 ShiningSeed(float2 cell)
{
    float4 s = frac(cell.xyxy * float4(0.0973, 0.103, 0.1031, 0.0973));
    s += dot(s.zyxw, s.wxzy + 33.33);
    // A one-ULP change here moves the second cell seed in Stockings_New.
    const float phaseScale = asfloat(0x3f1e498fu);
    return frac(s.zzxx * s.yyww + s * float4(phaseScale, phaseScale, phaseScale, 0.525));
}

float3 ShiningSite(float2 cell, float2 local, float2 offset, float size, float density,
    float phase, float frequency, bool clampCenter)
{
    float4 seed = ShiningSeed(cell + offset);
    float2 center = seed.xy + offset;
    if (clampCenter) center = clamp(center, 0.25, 0.75);
    float2 delta = local - center;
    float extent = size * (seed.z + 0.5);
    float coverage = saturate((extent - dot(delta, delta)) / (extent + 0.00001));
    float angle = (phase + (1 - seed.w) / density) * (2 * PI) + frequency * _Time.y;
    return seed.rgb * max(0, coverage * sin(angle)) * step(1 - density, seed.w);
}
