#ifndef KATARUNE_TOON_DISSOLVE_INCLUDED
#define KATARUNE_TOON_DISSOLVE_INCLUDED

float SampleDissolveChannel(float4 value, float channel)
{
    int idx = clamp((int)round(channel), 0, 3);
    return value[idx];
}

float4x4 _DITHERMATRIX;

void ApplyDitherAlpha(float2 pixelPos, float ditherAlpha)
{
    // Correspond to ComputeScreenPos(positionCS).xy / w in the source pass.
#if UNITY_UV_STARTS_AT_TOP
    if (_ProjectionParams.x > 0) pixelPos.y = _ScreenParams.y - pixelPos.y;
#endif
    uint2 p = (uint2)pixelPos & 3u;
    clip(ditherAlpha * 17 - _DITHERMATRIX[p.x][p.y] - 0.01);
}

float EvaluateDissolveEdge(
    TEXTURE2D_PARAM(dissolveTex, dissolveSampler),
    float2 uv,
    float4 texST,
    float2 scrollSpeed,
    float channel,
    float2 noiseOffset,
    float progress,
    float directionWeight)
{
    float2 dissUV = uv * texST.xy + texST.zw + scrollSpeed * _Time.y + noiseOffset;
    float dissNoise = SampleDissolveChannel(SAMPLE_TEXTURE2D(dissolveTex, dissolveSampler, dissUV), channel);
    float dissField = lerp(dissNoise, saturate(lerp(uv.y, dissNoise, 0.5)), saturate(directionWeight));
    float edge = dissField - progress;
    clip(edge);
    return edge;
}

float3 ComputeDissolveEdgeGlow(float edge, float edgeWidth, float4 edgeColor, float emissionScale, out float edgeBand)
{
    edgeBand = (1.0 - smoothstep(0.0, max(0.001, edgeWidth), edge)) * edgeColor.a;
    return edgeColor.rgb * max(1.0, emissionScale) * edgeBand;
}

#endif
