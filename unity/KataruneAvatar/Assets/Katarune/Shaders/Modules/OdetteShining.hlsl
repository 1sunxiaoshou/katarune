// Character_Uber_StockingsShining_Odette_Body_Flattened and
// Character_Uber_StockingShining_Odette_{Body01,Dress01}_Flattened.
// The authored CopyID values are baked into each program. _BumpMap.b selects
// the responding layers, while the vertex channels gate density and brightness.
TEXTURE2D(_ShiningCustomIDMask_V2);

struct OdetteShine
{
    float3 light;
    float emission;
};

void AddOdetteShine(inout OdetteShine result, float3 layer)
{
    result.light += layer;
    result.emission += max(layer.r, max(layer.g, layer.b));
}

float4 OdetteSeed(float2 cell)
{
    // Exact single precision is important here. Changing either multiplier
    // by one ULP can swap a selected cell for an empty one in the next hash.
    float4 s = frac(cell.xyxy * float4(0.0973, 0.103, 0.1031, 0.0973));
    s += dot(s.zyxw, s.wxzy + 33.33);
    return frac(s.zzxx * s.yyww + s * float4(asfloat(0x3f1e498fu), asfloat(0x3ebc5ab0u), 0.525, 0.525));
}

float OdetteMask(float2 coord, int channel, float2 scale)
{
    if (any(coord < 0) || any(coord > 1)) return 0;
    return SAMPLE_TEXTURE2D(_ShiningCustomIDMask_V2, sampler_LinearClamp, saturate(coord) * scale)[channel];
}

float OdettePhase(float3 camera, float offset)
{
    return length(camera * float3(offset, offset, 1));
}

#if defined(ODETTE_BODY)
float3 OdetteSite(float2 cell, float2 local, float2 offset, float phase)
{
    float4 seed = OdetteSeed(cell + offset);
    float2 center = clamp(offset + seed.xy, 0.25, 0.75);
    float2 delta = local - center;
    float extent = 0.015 * (seed.z + 0.5);
    float coverage = saturate((extent - dot(delta, delta)) / (extent + 0.00001));
    float angle = (phase + (1 - seed.w) * 1.8181818) * 6.283185 + 2 * _Time.y;
    return seed.rgb * max(0, coverage * sin(angle)) * step(0.45, seed.w);
}

float3 OdetteShapedSite(float2 uv, float scale, int channel, float phase, float period, float threshold, float frequency)
{
    float4 seed = OdetteSeed(floor(uv));
    float shape = OdetteMask((frac(uv) - 0.5) * scale + 0.5, channel, 1);
    float angle = (phase + (1 - seed.w) * period) * 6.283185 + _Time.y * frequency;
    return shape * (0.5 * seed.rgb + 0.5) * (sin(angle) * 0.5 + 0.5) * step(threshold, seed.w);
}

OdetteShine OdetteBodyShining(Surface input, float id, float lightMapB)
{
    OdetteShine result = (OdetteShine)0;
    float3 camera = _WorldSpaceCameraPos - GetObjectToWorldMatrix()._m03_m13_m23;
    if (id >= 0.8)
    {
        float2 grid = input.uv.xy * 160;
        float2 cell = floor(grid);
        float2 local = frac(grid);
        float4 s = frac(cell.xyxy * float4(0.1031, 0.103, 0.0973, 0.0973));
        s += dot(s, s.wzxy + 33.33);
        float2 offset = frac(s.x * s.y + s.zy * float2(asfloat(0x3f1e498fu), asfloat(0x3ebc5ab0u))) * 2 - 1;
        float phase = OdettePhase(camera, 2.5);
        float3 pair = OdetteSite(cell, local, 0.5, phase) + OdetteSite(cell, local, offset, phase);
        AddOdetteShine(result, 0.8 * lerp(pair, dot(pair, float3(0.2125, 0.7154, 0.0721)), 0.65));
        AddOdetteShine(result, 0.8 * OdetteShapedSite(input.fabricUV * 130, 1.25, 2, phase, 20, 0.95, 2.75));
    }
    if (id >= 0.4 && id < 0.6 && lightMapB <= 0)
    {
        float3 site = OdetteShapedSite(input.fabricUV * 200, 2, 2, OdettePhase(camera, 0.01), 2.5, 0.6, 0);
        AddOdetteShine(result, site * float3(2.36592, 3.15032, 4.24));
    }
    return result;
}
#else
struct OdetteCell
{
    float4 seed;
    float2 local;
    float visible;
};

OdetteCell OdetteGrid(float2 st, float tiling, float amplitude, float vertex)
{
    float2 grid = st * tiling;
    float2 cell = floor(grid);
    OdetteCell site;
    site.seed = OdetteSeed(cell);
    site.local = frac(grid) - 0.5;

    // Recover the interpolated density at the cell centre in screen space.
    float2 dx = ddx(grid), dy = ddy(grid);
    float det = dx.x * dy.y - dx.y * dy.x;
    float2 delta = float2(ddx(vertex) * dy.y - ddy(vertex) * dx.y,
                          ddy(vertex) * dx.x - ddx(vertex) * dy.x);
    float density = abs(det) > 0.000001 ? vertex + dot(delta, -site.local * rcp(det)) : vertex;
    float2 jittered = cell + (site.seed.xy - 0.5) * amplitude + 300;
    float4 s = frac(jittered.xyxy * float4(0.1031, 0.103, 0.0973, 0.0973));
    s += dot(s, s.wzxy + 33.33);
    site.visible = step(frac(s.x * s.y + s.z * asfloat(0x3f1e498fu)), saturate(density));
    return site;
}

float2 OdetteTurn(float2 local, float cs, float sn)
{
    return float2(local.x * cs - local.y * sn, local.y * cs + local.x * sn);
}

float2 OdetteAxis(float2 dir)
{
    float size = length(dir);
    return size > 0.001 ? dir / size : float2(0, 1);
}

float OdetteBand(float2 view, float2 axis, float start, float gain, float dark)
{
    float spec = saturate(dot(view, normalize(view + axis)));
    float t = smoothstep(start, start + 0.2, spec);
    return t * (t * gain + (1 - dark)) + dark;
}

float3 OdetteGlint(OdetteCell site, float shape, float phase, float density, float frequency)
{
    float angle = (phase + (1 - site.seed.w) * rcp(density)) * 6.283185 + _Time.y * frequency;
    float intensity = (sin(angle) * 0.5 + 0.5) * step(1 - density, site.seed.w);
    return shape * site.visible * (site.seed.rgb * 0.5 + 0.5) * intensity;
}

float3 OdetteTint(float3 light, float3 tint, float intensity, float colorBlend, float saturation)
{
    const float3 gray = float3(0.2125, 0.7154, 0.0721);
    float3 rgb = light * (tint * intensity);
    rgb = lerp(rgb, dot(rgb, gray) * tint, colorBlend);
    return max(0, lerp(dot(rgb, gray), rgb, saturation));
}

OdetteShine OdetteShining(Surface input, float id, float3 N, float3 V, float3 L)
{
    OdetteShine result = (OdetteShine)0;
    float2 uv = input.fabricUV;
    float2 vertex = saturate(input.vertexColor.rg);
    float3 camera = _WorldSpaceCameraPos - GetObjectToWorldMatrix()._m03_m13_m23;
    float spec = smoothstep(0.4, 0.6, saturate(dot(N, V)));
    float2 view = OdetteAxis(V.xz);
    float side = uv.x >= 0.14 ? 1 : -1;

    if (id < 0.2)
    {
#if defined(ODETTE_DRESS01)
        OdetteCell a = OdetteGrid(uv, 48.12, 1.02, vertex.y);
        float2 aSize = (a.seed.z * 0.51000005 + 0.34) * 0.95;
        float2 aDir = OdetteTurn(a.local, 0.90630776, side * 0.42261827);
        float fade = smoothstep(_ShiningColor_V2_DistanceMin, _ShiningColor_V2_DistanceMax,
            distance(_WorldSpaceCameraPos, input.positionWS));
        float3 tint = lerp(_ShiningColor_V2.rgb, _ShiningColor_V2_Far.rgb, fade);
        float3 light = OdetteGlint(a, OdetteMask(aDir * rcp(aSize) + 0.5, 0, 1), OdettePhase(camera, 1.5), 1, 2);
        light *= spec * OdetteBand(view, OdetteAxis(L.xz), 0.32, 1.1, 0.8);
        AddOdetteShine(result, OdetteTint(light, tint, 1, 1, 2) * vertex.x);
#else
        OdetteCell a = OdetteGrid(uv, 62.4, 1.02, vertex.y);
        float2 aSize = ((a.seed.z * 0.51000005 - 0.41) * 1.2 + 1) * float2(0.8, 0.9);
        float2 aDir = OdetteTurn(a.local, 0.95105654, side * 0.309017);
        float3 light = OdetteGlint(a, OdetteMask(aDir * rcp(aSize) + 0.5, 0, 1), OdettePhase(camera, 3.5), 1, 0);
        light *= spec * OdetteBand(view, OdetteAxis(L.xz), 0.6, 1, 0.3);
        AddOdetteShine(result, OdetteTint(light, float3(0.376, 0.525, 1), 2.5, 1, 2) * vertex.x);
#endif
        OdetteCell d = OdetteGrid(uv, 73.6, 1.101, vertex.y);
#if defined(ODETTE_DRESS01)
        float2 dDir = OdetteTurn(d.local, 0.90630776, side * 0.42261827);
        float2 dSize = (d.seed.z * 0.4 + 0.6) * float2(0.7, 0.8);
        float dBand = OdetteBand(view, float2(0, 1), 0.32, 0.5, 0.3);
        float3 dTint = float3(1, 0.796, 0.924);
        float dGain = 0.5;
#else
        float2 dDir = OdetteTurn(d.local, 0.97814763, side * 0.2079117);
        float2 dSize = (d.seed.z * 0.6 + 0.6) * float2(0.7, 0.8);
        float dBand = OdetteBand(view, float2(0, 1), 0.6, 1, 0.3);
        float3 dTint = float3(1.233, 0.988, 1.142);
        float dGain = 1;
#endif
        float shape = OdetteMask(dDir * rcp(dSize) + 0.5, 0, float2(1, 0.9));
        light = OdetteGlint(d, shape, OdettePhase(camera, 4.08), 0.45, 1.5);
        AddOdetteShine(result, OdetteTint(light * spec * dBand, dTint, dGain, 0.35, 1) * vertex.y);
    }
    if (id >= 0.4 && id < 0.6)
    {
        float phase = OdettePhase(camera, 2.5);
        float sn, cs;
        OdetteCell b = OdetteGrid(uv, 41.4, 0.755, vertex.x);
        sincos((b.seed.x - 0.5) * 5.2841587 + 3.2637656, sn, cs);
        float2 bDir = OdetteTurn(b.local, cs, sn);
        float bSize = (b.seed.z * 0.1 + 0.8) * 0.8;
        float shape = OdetteMask(bDir * rcp(bSize) + 0.5, 3, 1);
        float3 light = OdetteGlint(b, shape, phase, 0.731, 0.24);
        AddOdetteShine(result, OdetteTint(light * spec, float3(0.478, 0.802, 1), 1.2, 1, 2) * vertex.y);

        OdetteCell c = OdetteGrid(uv, 50.3, 0.755, vertex.x);
        sincos((c.seed.x - 0.5) * 4.08407, sn, cs);
        float2 cDir = OdetteTurn(c.local, cs, sn);
#if defined(ODETTE_DRESS01)
        float cSize = ((c.seed.z * 0.25 - 0.5) * 0.3 + 1) * 0.8;
        float cBand = OdetteBand(view, float2(0, 1), 0.4, 1, 0.65);
#else
        float cSize = ((c.seed.z * 1.4 - 0.5) * 0.3 + 1) * 0.8;
        float cBand = OdetteBand(view, float2(0, 1), 0.6, 1, 0.3);
#endif
        shape = OdetteMask(cDir * rcp(cSize) + 0.5, 1, 1);
        light = OdetteGlint(c, shape, phase, 0.65, 0.5);
        AddOdetteShine(result, light * spec * cBand * float3(0.087, 0.074, 1) * vertex.y);
    }
    return result;
}
#endif
