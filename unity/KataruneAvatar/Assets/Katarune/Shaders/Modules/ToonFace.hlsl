TEXTURE2D(_FaceSdfMap); SAMPLER(sampler_FaceSdfMap);

float3 ShadeFace(float4 texel, float2 uv, float3 L, float regionMask)
{
    float2 local = float2(dot(_HeadRight.xyz, L), dot(_FaceDirection.xyz, L));
    local *= rsqrt(max(1e-6, dot(local, local)));
    float2 coord = float2(local.x > 0 ? 1 - uv.x : uv.x, uv.y);
#if defined(_FACE_LEGACY_MAP)
    float distance = SAMPLE_TEXTURE2D(_FaceSdfMap, sampler_FaceSdfMap, coord).a;
#else
    // Red spans the first half of the shadow field. Alpha encodes the upper half.
    float2 field = SAMPLE_TEXTURE2D(_FaceSdfMap, sampler_FaceSdfMap, coord).ra;
    float distance = 0.5 * (field.y > 0.0001 ? 1 + field.y : field.x);
#endif
    float split = clamp(0.5 - 0.5 * local.y + _NewFaceShadowOffset, _SdfThresholdClamp.x, _SdfThresholdClamp.y);
    float edge = max(0.5 * fwidth(distance), rcp(max(1, _FaceSdfShadowSharpness)));
    float shade = 1 - smoothstep(split - edge, split + edge, distance);
    float blush = _MainTexAlphaUse == 3 ? texel.a * _FaceBlushStrength : 0;
    int id = Region(regionMask);
    float3 skin = lerp(texel.rgb * SelectFinish(id).tint, _FaceBlushColor.rgb, blush);
    float3 shadow = id == 2 ? _FirstShadowMultColor2.rgb : (id == 3 ? _FirstShadowMultColor3.rgb : _FirstShadowMultColor.rgb);
    float3 cool = id == 2 ? _CoolShadowMultColor2.rgb : (id == 3 ? _CoolShadowMultColor3.rgb : _CoolShadowMultColor.rgb);
    shadow = lerp(cool, shadow, saturate(_ES_CharacterColorTone));
    return skin * lerp(1, shadow, shade);
}
