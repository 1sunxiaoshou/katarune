#include "ShiningSite.hlsl"

// Stockings_New and Marionette_NewShining use different phase origins.
float3 ShiningPair(float2 uv, float tiling, float size, float density, float frequency,
    float gain, float3 tint, float blend, float phase, bool movingCenter)
{
    if (density <= 0 || gain == 0) return 0;
    float2 grid = uv * tiling;
    float2 cell = floor(grid);
    float2 local = frac(grid);
    float2 offset = 0;
    if (movingCenter) offset = 2 * ShiningSeed(cell + 0.1).xy - 1;
    bool limit = movingCenter && _UseShiningPhaseCenterClamp > 0;
    float3 a = ShiningSite(cell, local, 0.5, size, density, phase, frequency, limit);
    float3 b = ShiningSite(cell, local, offset, size, density, phase, frequency, limit);
    float3 color = (a + b) * (gain * tint);
    return lerp(color, dot(color, float3(0.2125, 0.7154, 0.0721)) * tint, blend);
}

#if defined(MARIONETTE_NEW_SHINING)
// The original flattened Hair program selects an additional layer from
// normal alpha. Its compiled linear ID colors have three decimal places.
#define SHINING_REGION(ID) \
    if (_UseID##ID##Shining > 0) \
        layer = ShiningPair(uv, _ShiningTiling_ID##ID, _ShiningSize_ID##ID, _ShiningDensity_ID##ID, \
            _ShiningFrequencncy_ID##ID, _ShiningIntensity_ID##ID, round(_ShiningColor_ID##ID.rgb * 1000) / 1000, \
            _ShiningColorBlend_ID##ID, phase, false);

float3 MarionetteShining(float2 uv, float code, float phase)
{
    float3 layer = 0;
    if (code >= 0.8) { SHINING_REGION(2) }
    else if (code >= 0.6) { SHINING_REGION(5) }
    else if (code >= 0.4) { SHINING_REGION(3) }
    else if (code >= 0.2) { SHINING_REGION(4) }
    return layer;
}
#undef SHINING_REGION
#endif

float3 CharacterShining(float2 uv, float4 packed, float3 positionWS)
{
#if defined(MARIONETTE_NEW_SHINING)
    float phase = length(_WorldSpaceCameraPos * float3(_ShiningCameraOffset, _ShiningCameraOffset, 1));
    float3 color = ShiningPair(uv, _ShiningTiling, _ShiningSize, _ShiningDensity, _ShiningFrequencncy,
        _ShiningIntensity, _ShiningColor.rgb, _ShiningColorBlend, phase, false);
    if (_UseMultipleShining > 0)
        color += MarionetteShining(uv, packed.a, phase);
#else
    #if defined(CHARACTER_TRANSPARENT_VEIL)
    float3 view = _WorldSpaceCameraPos;
    #else
    float3 view = _WorldSpaceCameraPos - GetObjectToWorldMatrix()._m03_m13_m23;
    #endif
    float phase = length(view * float3(2.5, 2.5, 1));
    float distanceRatio = saturate(distance(_WorldSpaceCameraPos, positionWS) / max(0.00001, _ShiningMaxDistance));
    float t = saturate(distanceRatio / max(0.00001, _ShiningFarNearBlend));
    float tiling = lerp((2 - _ShiningSizeNear) * _ShiningTiling, (2 - _ShiningSizeFar) * _ShiningTiling, t);
    float size = lerp(_ShiningSize * _ShiningSizeNear, _ShiningSize * _ShiningSizeFar, t);
    float3 color = ShiningPair(uv, tiling, size, _ShiningDensity, _ShiningFrequencncy, _ShiningIntensity,
        _ShiningColor.rgb, _ShiningColorBlend, phase, true);
#endif
    return _ShiningNotUseMask < 1 ? packed.b * color : color;
}
