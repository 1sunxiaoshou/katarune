// Character_Base_Uber and Character_Uber_FacialUVExpression share these paths.
// _EnableEyeMaskDraw is a render-pass input, not a switch on the face material.
TEXTURE2D(_EyeMask); SAMPLER(sampler_EyeMask);
TEXTURE2D(_FaceMapTex); SAMPLER(sampler_FaceMapTex);
TEXTURE2D(_FaceSdfMap); SAMPLER(sampler_FaceSdfMap);
float _EnableEyeMaskDraw, _DrawAlphaClipEye, _IsRenderingTransparentHairStencil;

void ClipFaceMask(float2 uv)
{
    if (_UseEyeMask != 0 && _EnableEyeMaskDraw > 0)
    {
        float mask = SAMPLE_TEXTURE2D(_EyeMask, sampler_EyeMask, uv).r;
        bool eyes = _DrawAlphaClipEye > 0 || _IsRenderingTransparentHairStencil > 0;
        clip((eyes ? mask : 1 - mask) - 0.5);
    }
}

bool FlipFace(bool flip)
{
    return _FaceFlipFactor > 0.5 || (_FaceFlipFactor >= -0.5 && flip);
}

#if defined(ENABLE_FACE_SDF_ON)
// The two SDF thresholds and the shadow use the same stable sigmoid in the original program.
float FaceStep(float d)
{
    float e = exp2(-abs(d) * 49.828922);
    return (d >= 0 ? 1 : e) / (1 + e);
}

float FaceSpecA(float2 uv, float4 light)
{
    if (_EnableSdfSpecA <= 0.5) return 0;
    float2 dir = _SdfSpecA_Vertical > 0.5 ? light.zw : light.xy;
    if (_SdfSpecA_FlipUv > 0.5 && FlipFace(dir.y <= 0)) uv.x = 1 - uv.x;
    bool upper = uv.y >= _SdfSpecA_UvSplitY;
    float2 region = upper ? _SdfSpecA_RegionParams.yw : _SdfSpecA_RegionParams.xz;
    float strength = region.x * _SdfSpecA_Strength;
    float sharpness = max(region.y, 0.001) * _SdfSpecA_Sharpness;
    float2 off = upper ? _SdfSpecA_UvOffsetRegions.zw : _SdfSpecA_UvOffsetRegions.xy;
    uv += _SdfSpecA_UvBaseOffset.xy;
    uv.x += upper && frac(uv.x) < 0.5 ? -off.x : off.x;
    uv.y = frac(uv.y);
    float start = uv.y >= _SdfSpecA_UvSplitY ? _SdfSpecA_UvSplitY : 0;
    float width = max(0.001, uv.y >= _SdfSpecA_UvSplitY ? 1 - _SdfSpecA_UvSplitY : _SdfSpecA_UvSplitY);
    uv.y = start + width * frac((uv.y - start + off.y) / width);

    float2 limits = SAMPLE_TEXTURE2D(_FaceSdfMap, sampler_FaceSdfMap, uv).gb;
    float axis = 1 - abs(dir.y);
    float band = FaceStep((axis - (1 - limits.y)) * sharpness) * (1 - FaceStep((axis - limits.x) * sharpness));
    float weight = max(0, 0.5 + (_SdfSpecA_InvertStrength > 0.5 ? -0.5 : 0.5) * dir.x);
    if (dir.x <= 0) weight += (1.1 - max(0, -light.z)) * _SdfSpecA_BacklightIntensity;
    return band * strength * weight;
}
#endif

// The mesh is skinned about Bip001 Head. Its original YZ plane is forward / left,
// and its XY plane is down / forward. Preserve the two independent projections.
float FaceLight(float2 uv, float3 L, out float specular)
{
    float forward = dot(_FaceDirection.xyz, L);
    float right = dot(_HeadRight.xyz, L);
    specular = 0;
#if defined(ENABLE_FACE_SDF_ON)
    float up = dot(cross(_FaceDirection.xyz, _HeadRight.xyz), L);
    float4 light = float4(forward, right, up, -forward);
    light.xy /= max(0.0001, length(light.xy));
    light.zw /= max(0.0001, length(light.zw));
    if (dot(light, light) <= 0) return 1;
    specular = FaceSpecA(uv, light);
    if (FlipFace(light.y >= 0)) uv.x = 1 - uv.x;
    float2 field = SAMPLE_TEXTURE2D(_FaceSdfMap, sampler_FaceSdfMap, uv).ra;
    float distance = 0.5 * (field.y > 0.0001 ? 1 + field.y : field.x);
    float split = clamp(0.5 - 0.5 * light.x + _NewFaceShadowOffset,
        _SdfThresholdClamp.x, max(_SdfThresholdClamp.x + 0.001, _SdfThresholdClamp.y));
    return lerp(_NewShadowRampMin, _NewShadowRampMax, FaceStep((distance - split) * _FaceSdfShadowSharpness));
#else
    float angle = atan2(-right, forward);
    if (FlipFace(angle < 0)) uv.x = 1 - uv.x;
    float threshold = smoothstep(max(0, _FaceMapRotateOffset), min(1, 1 + _FaceMapRotateOffset), abs(angle) / PI);
    threshold = clamp(threshold, 0.0001, 0.9999);
    float softness = max(_FaceMapSoftness, 0.000001);
    float field = SAMPLE_TEXTURE2D(_FaceMapTex, sampler_FaceMapTex, uv).a;
    return smoothstep(clamp(threshold - softness, 0.0001, 0.9989), min(threshold + softness, 0.9999), field);
#endif
}

#include "FacialExpression.hlsl"

float3 ShadeFace(float4 texel, Surface input, float3 L, float3 N, float4 mask, out float extraPeak)
{
    ClipFaceMask(input.uv.xy);
    float specular;
    float field = FaceLight(input.uv.xy, L, specular);
    int id = Region(mask.a);
    Finish material = SelectFinish(id);
    float blush = _MainTexAlphaUse == 3 ? texel.a * _FaceBlushStrength : 0;
    float3 skin = lerp(texel.rgb, _FaceBlushColor.rgb, blush) * material.tint;
    float3 shadow = RegionShadowColor(id);

    // Character_Base_Uber with TOON_LIGHTMAP_ON. Green is the AO input, red
    // gates the face field, blue encodes the inverted specular threshold.
    float g = (_UseLightMapColorAO > 0.001 ? mask.g : 1) - 0.5;
    float ao = 2 * g * abs(g) + 0.5;
    if (_UseVertexColorAO != 0) ao *= input.vertexColor.r;
    float diffuse = ao < 0.05 ? 0 : ao > 0.95 ? 1 : (ao + input.halfLight) * 0.5;
    float lit = diffuse < _LightArea ? 0 : 1;
    if (mask.r > 0.5) lit = min(field, lit);
#if defined(FACE_MAP_NEW_ON)
    lit = lit == 1 ? 1 : 0;
#endif
    float brightness = _ES_CharacterMainLightBrightness;
    float3 tint = lerp(shadow, 1, field);
    if (_CharacterForceInShadow > 0.5) { lit = 0; tint = shadow; }
    float3 color = skin * lerp(tint, brightness, lit);
    float3 H = SafeNormalize(L + GetWorldSpaceNormalizeViewDir(input.positionWS));
    float lobe = pow(max(0.0001, dot(N, H)), material.gloss);
    if (lobe > 1 - mask.b)
        color += material.highlight * mask.r * lerp(1, skin, material.albedoMix) * brightness;
    color += specular;
    extraPeak = specular;
    if (_FacialUVExpressionEnable > 0 && _FacialExpEnable > 0)
        color = FaceExpression(color, input.uv.zw, shadow, dot(N, L));
    return color;
}
