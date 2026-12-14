#ifndef KATARUNE_ROOM_LIGHTING_INCLUDED
#define KATARUNE_ROOM_LIGHTING_INCLUDED
#include "RoomSurface.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

// The artist's swatches control hue, not the light direction. When a light
// is disabled its direct contribution and the associated rim both vanish.
half3 RoomBand(Light source, half3 normalWS, half3 eyeWS, half feather, bool punctual)
{
#if defined(_LIGHT_LAYERS)
    if (!IsMatchingLightLayer(source.layerMask, GetMeshRenderingLayer())) return 0;
#endif
    half facing = dot(normalWS, source.direction);
    half softness = feather;
    half lightBand = smoothstep(_RampThreshold - softness, _RampThreshold + softness, facing);
    half highBand = smoothstep(.72h - softness, .72h + softness, facing);
    half rimWidth = max(.045h, softness);
    half rim = smoothstep(.825h - rimWidth, .825h + rimWidth, 1 - abs(dot(normalWS, eyeWS))) * lightBand;
    half3 flux = source.color * source.distanceAttenuation;
    if (punctual)
    {
        // Local lamps use physical URP range, cone and inverse-square falloff.
        // Compress bright centres and group the remaining light into two bands.
        flux *= _LocalLightGain;
        half energy = max(max(flux.r, flux.g), flux.b);
        half levels = .491h * smoothstep(.089h, .178h, energy) + .246h * smoothstep(.50h, .68h, energy);
        flux *= levels / max(.001h, energy);
    }
    half value = .486h * lightBand + .106h * highBand + (.122h + _Fabric) * rim;
    return flux * source.shadowAttenuation * value;
}

half3 ShadeRoom(RoomVaryings i, half3 albedo)
{
    half3 n = NormalizeNormalPerPixel(i.normalWS);
    half3 eye = GetWorldSpaceNormalizeViewDir(i.positionWS);
    // A small screen-space normal footprint filters the ramp, not the
    // painted colour. Take derivatives before the divergent cluster loop.
    half footprint = .52h * length(fwidth(n));
    half feather = max(_RampSoftness, min(.24h, footprint));
    float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
    const half4 whiteMask = half4(1, 1, 1, 1);
    Light mainLight = GetMainLight(shadowCoord, i.positionWS, whiteMask);
    half3 direct = RoomBand(mainLight, n, eye, feather, false);
    half3 local = 0;
#if defined(_ADDITIONAL_LIGHTS)
    // URP 17's clustered path needs both the non-main directional loop and
    // the per-pixel cluster iterator. Classic Forward shares the latter loop.
    InputData inputData = (InputData)0;
    inputData.positionWS = i.positionWS;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
#if USE_CLUSTER_LIGHT_LOOP
    UNITY_LOOP for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++lightIndex)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
        Light light = GetAdditionalLight(lightIndex, i.positionWS, whiteMask);
        direct += RoomBand(light, n, eye, feather, false);
    }
#endif
    uint lightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(lightCount)
        Light light = GetAdditionalLight(lightIndex, i.positionWS, whiteMask);
        local += RoomBand(light, n, eye, feather, true);
    LIGHT_LOOP_END
#endif
    // Probe/scene ambience, direct light and practicals stay separate until
    // shading. No contact shadow, cast pane, lamp pool or grain in the atlas.
    half3 indirect = min(.655h, SampleSH(n) * _Indirect) * _ShadowColor.rgb;
    half3 reflected = albedo * (indirect + direct + local * (1 - .35h * saturate(direct))) * _Intensity;
    // Gently roll overlapping warm lights into paper white on the non-HDR
    // desktop surface, without lifting shadows or clipping cotton seams.
    half3 peak = max(0, reflected - .776h);
    return reflected - peak * peak / (.224h + peak);
}
#endif
