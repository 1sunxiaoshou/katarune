// Character_Uber_Crystal. The reflection branch blends with the already
// shaded material. Its two region selectors read different BumpMap channels.
TEXTURE2D(_NormalTex); SAMPLER(sampler_NormalTex);

float3 CrystalTint(float3 color)
{
#if defined(ODETTE_CRYSTAL)
    // The two flattened programs bake these three tints to 0.001 in linear space.
    return round(color * 1000) / 1000;
#else
    return color;
#endif
}

float3 CrystalInternalLight(Surface input, float3 N)
{
    float3 view = SafeNormalize(input.viewWS);
    float3 ray = _EnableRefraction != 0 ? refract(-view, N, rcp(_RefractionIOR)) : N;
    ray = SafeNormalize(ray);
    float3 a = abs(ray);
    float2 proj = 0;
    if (a.x >= max(a.y, a.z)) proj += ray.zy / max(a.x, 1e-8);
    if (a.y >= max(a.x, a.z)) proj += ray.xz / max(a.y, 1e-8);
    if (a.z >= max(a.x, a.y)) proj += ray.xy / max(a.z, 1e-8);
    float2 uv = (proj * 0.5 + 0.5) * floor(_TexScale);
    float2 xy = SAMPLE_TEXTURE2D_LOD(_NormalTex, sampler_NormalTex, uv, 0).rg * 2 - 1;
    float3 facet = SafeNormalize(float3(xy, sqrt(saturate(1 - dot(xy, xy)))));
    ToonBasis frame = ToonFrame(N, input.positionWS, input.uv.xy);
    float3 local = float3(dot(SafeNormalize(frame.tangent), facet),
        dot(SafeNormalize(frame.bitangent), facet), dot(N, facet));
    return CrystalTint(_InternalLightColor.rgb) * pow(abs(dot(view, local)), _PowerExponent);
}

float3 CrystalSpecular(float3 N, float3 L, float3 V)
{
    float3 H = SafeNormalize(L + V);
    float nh = saturate(dot(N, H));
    float lh = saturate(dot(L, H));
    float a = _Roughness * _Roughness;
    float a2 = a * a;
    float q = 1 + nh * (nh * a2 - nh);
    float d = q * q == a2 ? 0.318310 : min(12, 0.318310 * a2 / (q * q));
    float f0 = _F0 - _Metallic * _F0;
    float f = f0 + 2 * (1 - a2) * (1 - f0) * pow(1 - lh, 5);
    return d * f * max(0, dot(N, L)) * CrystalTint(_SpecCol.rgb);
}

float3 CrystalDirection(Surface input, float3 N, float3 V)
{
    if (_ExactSphereMappingToggle == 0)
        return reflect(_CubeMapDirInverseToggle == 1 ? -input.viewWS : input.viewWS, N);
    float3 position = TransformWorldToObject(input.positionWS) * 0.5 + 0.5;
    float3 ray = TransformWorldToObjectDir(-V, true);
    float3 delta = _ExactSpherePos.xyz - position;
    float b = dot(delta, ray);
    float disc = b * b - (dot(delta, delta) - _ExactSphereScale * _ExactSphereScale);
    return disc < 0 ? float3(0, 1, 0) : SafeNormalize(ray * (b + sqrt(max(disc, 0))) - delta);
}

float3 CrystalMatCap(float3 N)
{
    float2 uv = TransformWorldToViewDir(N, false).xy;
    if (_FaceToCamToggle != 0)
    {
        float3 camera = SafeNormalize(_WorldSpaceCameraPos - GetObjectToWorldMatrix()._m03_m13_m23);
        float3 right = SafeNormalize(cross(camera, float3(0, 1, 0)));
        float3 up = SafeNormalize(cross(right, camera));
        uv = float2(dot(right, N), dot(up, N));
    }
    float4 cap = SAMPLE_TEXTURE2D(_MatCap, sampler_MatCap, uv * _MatCapSize * 0.5 + 0.5);
    float s, c;
    sincos(_MatCapHueShift, s, c);
    float3 axis = 0.577350;
    float3 rgb = cap.rgb * c + cross(axis, cap.rgb) * s + axis * dot(axis, cap.rgb) * (1 - c);
    return rgb * saturate(cap.a * _MatCapIntensity);
}

float3 CrystalLight(Surface input, float3 N, float3 L, float3 V)
{
    float3 color = 0;
    if (_EnableFakeDiamondInternalLight != 0) color += CrystalInternalLight(input, N);
    if (_EnablePBRLighting != 0)
        color += CrystalSpecular(SafeNormalize(N), SafeNormalize(L), SafeNormalize(input.viewWS));
    if (_EnableCubeMap != 0)
    {
        float3 ray = CrystalDirection(input, N, V);
        color += SAMPLE_TEXTURECUBE(_CubeMap, sampler_CubeMap, ray).rgb * _CubeMapBrightness;
    }
    if (_EnableMatCap != 0) color += CrystalMatCap(N);
    if (_EnableFresnel != 0)
    {
        float nv = saturate(abs(dot(input.viewWS, N)));
        float edge = saturate(_FresnelScale * pow(max(0.0001, 1 - nv), _FresnelPower));
        if (_FresnelInvert != 0) edge = 1 - edge;
        float3 tint = _FresnelColorAdditive != 0 ? color + CrystalTint(_FresnelColor.rgb) : color * CrystalTint(_FresnelColor.rgb);
        color = lerp(color, tint, edge);
    }
    return color;
}

float3 CrystalBlend(float3 base, float3 layer, int mode)
{
    if (mode == 0) return layer;
    if (mode == 1) return layer * base;
    float3 both = base * layer;
    float3 inverse = (1 - base) * (1 - layer);
    if (mode == 2) return lerp(1 - 2 * inverse, 2 * both, step(base, 0.5));
    if (mode == 3) return 1 - inverse;
    if (mode == 4)
    {
        float3 low = base - inverse / (2 * max(0.0001, layer));
        float3 high = base + layer * (1 - base) / (2 * max(0.0001, 1 - layer));
        return lerp(low, high, step(layer, 0.5));
    }
    if (mode == 5) return lerp(2 * both, 1 - 2 * inverse, step(layer, 0.5));
    if (mode == 6) return min(1, base / max(0.001, 1 - layer));
    if (mode == 7) return max(0, 1 - (1 - base) / max(0.001, layer));
    return base + layer;
}

float3 ApplyCrystal(Surface input, float3 N, float3 L, float3 V, int id, float4 packed, float3 color)
{
    float mask = 0;
    if (_EnableBaseOne != 0)
    {
        mask = _CrystalMaskCH == 0 ? packed.b : _CrystalMaskCH == 1 ? packed.a : 1;
        float cut = _AlphaCutCH == 0 ? packed.a : _AlphaCutCH == 1 ? packed.b : 0;
        clip(0.499 - cut);
    }
    float weight = _UseInput == 0 ? 1 : _UseInput == 1 ? mask : (id == _UseInput - 1 ? 1 : 0);
    float3 light = CrystalLight(input, N, L, V);
    float3 base = color;
    int mode = (int)(_BlendMode + 0.5);
    float peak = 1;
    if (_ColorBlendHDRProtect > 0.5 && mode != 0 && mode != 1 && mode != 8)
    {
        light = max(0, light);
        base = max(0, base);
        float top = max(1, max(light.r, max(light.g, light.b)));
        float bottom = max(1, max(base.r, max(base.g, base.b)));
        light /= top;
        base /= bottom;
        peak = max(top, bottom);
    }
    return lerp(color, peak * CrystalBlend(base, light, mode), weight * _Alpha);
}
