// Character_Eye_Columbina. The mesh's TEXCOORD0 and TEXCOORD2 remain independent.
float2 ColumbinaDepthCenter(EyeBasis f)
{
    if (_EnableDepthOffset < 0.5) return 0;
    float2 shift = _DepthCenterOffset.xy;
    if (_EnableViewAngleDepthOffset <= 0.5) return shift;
    float3 eye = SafeNormalize(_WorldSpaceCameraPos - _CharacterHeadCenterWorldPosition.xyz);
    float3 front = SafeNormalize(_CharacterFaceWorldDirection.xyz);
    float3 up = SafeNormalize(-_CharacterHeadCenterXDirWS.xyz);
    float s, c;
    sincos(radians(-5.0 * f.side), s, c);
    front = c * front + s * cross(up, front) + up * (dot(up, front) * (1 - c));
    float span = saturate(_DepthCenterOffset.w);
    float falloff = saturate(1 - acos(saturate(dot(eye, front))) * (2 / PI) / max(1e-5, span));
    return shift * (_ViewAngleDepthOffsetStrength * falloff);
}

float2 ColumbinaLayerUV(float2 uv)
{
    return (uv - _UV2Center.xy) * _UV1IrisScale.xy + _UV1IrisCenter.xy;
}

float2 IrisSiteOffset(float2 cell)
{
    float4 s = frac(cell.xyxy * float4(0.1031, 0.103, 0.0973, 0.0973));
    s += dot(s, s.wzxy + 33.33);
    return frac(s.x * s.y + s.zy * asfloat(0x3f1e498fu)) * 2 - 1;
}

float3 IrisShining(float2 uv, float2 view, float cameraDistance, float tiling, float size,
    float nearScale, float farScale, float maxDistance, float distanceBlend, float depthScale,
    float density, float frequency, float intensity, float3 tint, float colorBlend, bool clampCenter)
{
    if (density <= 0 || intensity == 0) return 0;
    float t = saturate(saturate(cameraDistance / max(1e-5, maxDistance)) / max(1e-5, distanceBlend));
    float scale = lerp((2 - nearScale) * tiling, (2 - farScale) * tiling, t);
    float radius = lerp(nearScale * size, farScale * size, t);
    float phase = length(_WorldSpaceCameraPos * float3(2.5, 2.5, 1));
    float3 sum = 0;
    [unroll] for (int index = 0; index < 3; index++)
    {
        float depth = lerp(_DepthMin, _DepthMax, index * 0.5) * _ParallaxScale * depthScale;
        float2 grid = ColumbinaLayerUV(uv - view * depth) * scale;
        float2 cell = floor(grid);
        float2 local = frac(grid);
        float2 seed = index * float2(17.3, 23.7);
        float2 a = 0.5 + 0.3 * IrisSiteOffset(cell + seed);
        float2 b = IrisSiteOffset(cell + (seed + float2(31.1, 37.4)));
        sum += ShiningSite(cell, local, a, radius, density, phase, frequency, clampCenter)
             + ShiningSite(cell, local, b, radius, density, phase, frequency, clampCenter);
    }
    float3 color = sum * (tint * intensity);
    return lerp(color, dot(color, float3(0.2125, 0.7154, 0.0721)) * tint, colorBlend);
}

float3 ShadeColumbinaIris(float2 uv, float2 uv2, float3 position, float3 N, float3 V, float3 L)
{
    EyeBasis f = EyeFrame(position, N);
    float2 view = float2(f.side * dot(f.right, V), dot(f.up, V));
    float nv = dot(N, V);
    float2 delta = uv2 - _UV2Center.xy;
    float radius2 = _UV2Radius * _UV2Radius;
    float distance2 = dot(delta, delta);
    float disc = 1 - smoothstep(0.98 * radius2, radius2, distance2);
    float2 shift = ColumbinaDepthCenter(f);
    float2 refracted = RefractedUV(uv2, view * disc, nv, shift);
    float2 projected = refracted;
    if (length(shift) > 1e-5 && _DepthCenterOffset.z > 1e-5)
        projected = IrisDiskOffset(refracted - _UV2Center.xy, shift * _DepthCenterOffset.z) + _UV2Center.xy;
    float2 coord = ColumbinaLayerUV(projected);
    float4 pupil = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, coord);
    float2 parallax = view * (disc / max(nv, 1e-5));
    if (_Layer1Enable > 0.5)
    {
        float2 layerUV = ColumbinaLayerUV(uv - parallax * _Layer1ParallaxScale) + _Layer1UVScroll.xy * _Time.y;
        float mask = SAMPLE_TEXTURE2D(_LayersTex, sampler_LayersTex, layerUV).r;
        float3 overlay = mask > 0.001 ? 1 : 0;
        pupil.rgb = lerp(pupil.rgb, OverlayEye(pupil.rgb, overlay), mask * _Layer1Intensity * disc);
    }
    pupil.rgb += IrisCaustic(f, N, V, L, refracted, pupil.a);
    float2 masks = SAMPLE_TEXTURE2D(_LayersTex, sampler_LayersTex, coord).gb;
    float feather = 1 - smoothstep(radius2 * (1 - _UV2Feather), radius2, distance2);
    float cameraDistance = length(_WorldSpaceCameraPos - position);
    float3 shine = IrisShining(uv, parallax, cameraDistance, _ShiningTiling, _ShiningSize,
        _ShiningSizeNear, _ShiningSizeFar, _ShiningMaxDistance, _ShiningFarNearBlend, _ShiningDepthScale,
        _ShiningDensity, _ShiningFrequencncy, _ShiningIntensity, _ShiningColor.rgb, _ShiningColorBlend,
        _UseShiningPhaseCenterClamp > 0);
    float3 shine2 = IrisShining(uv, parallax, cameraDistance, _ShiningTiling2, _ShiningSize2,
        _ShiningSizeNear2, _ShiningSizeFar2, _ShiningMaxDistance2, _ShiningFarNearBlend2, _ShiningDepthScale2,
        _ShiningDensity2, _ShiningFrequencncy2, _ShiningIntensity2, _ShiningColor2.rgb, _ShiningColorBlend2,
        _UseShiningPhaseCenterClamp2 > 0);
    pupil.rgb += shine * (feather * (_ShiningNotUseMask < 0.5 ? masks.x : 1));
    pupil.rgb += shine2 * (feather * (_ShiningNotUseMask2 < 0.5 ? masks.y : 1));
    float3 original = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb;
    return lerp(original, pupil.rgb, feather);
}
