// Original tangent frame is derived from the *negative* world position.
// Both supported vertex programs subtract world position from a constant
// (camera or object origin) before the fragment derivatives.
struct ToonBasis
{
    float3 tangent, bitangent;
};

ToonBasis ToonFrame(float3 normal, float3 position, float2 uv)
{
    float3 du = cross(ddy(-position), normal);
    float3 dv = cross(normal, ddx(-position));
    float3 t = du * ddx(uv.x) + dv * ddy(uv.x);
    float3 b = du * ddx(uv.y) + dv * ddy(uv.y);
    float scale = rsqrt(max(1e-18, max(dot(t, t), dot(b, b))));
    t *= scale;
    b *= scale;
    ToonBasis frame;
    frame.tangent = t * rsqrt(max(0.001, dot(t, t)));
    frame.bitangent = b * rsqrt(max(0.001, dot(b, b)));
    return frame;
}

float3 MapToWorld(ToonBasis basis, float3 n, float3 local)
{
    return SafeNormalize(basis.tangent * local.x + basis.bitangent * local.y + n * local.z);
}

float3 DecodeNormal(float2 packed, bool fixedNormal)
{
    float2 xy = packed * 2 - 1;
    return fixedNormal
        ? float3(xy * _BumpScale, sqrt(saturate(1 - dot(packed, packed))))
        : SafeNormalize(float3(xy, max(0.001, 1 - _BumpScale)));
}

float ToonLightLevel(float halfLight, float occlusion, float vertexAO, float warpScale)
{
    float g = _UseLightMapColorAO > 0.001 ? occlusion - 0.5 : 0;
    float ao = 0.5 + 2 * g * abs(g);
    if (_UseVertexColorAO != 0) ao *= vertexAO;
    float warp = warpScale == 1 ? ao : (ao - 0.5) * warpScale + 0.5;
    float light = 0.5 * (halfLight + warp);
    return ao < 0.05 ? 0 : ao > 0.95 ? 1 : light;
}

float ToonShadowDepth(float light, float2 transition)
{
    float delta = max(0, _LightArea - light) / max(0.00001, transition.x);
    return light >= _LightArea ? 0 : delta >= 1 || _UseShadowTransition == 0
        ? 1 : saturate(pow(delta + 0.01, transition.y));
}
