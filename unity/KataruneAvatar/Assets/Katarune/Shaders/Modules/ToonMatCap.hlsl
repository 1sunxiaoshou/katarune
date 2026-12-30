TEXTURE2D(_MatCap); SAMPLER(sampler_MatCap);
TEXTURE2D(_AnisoSilkThreadMap); SAMPLER(sampler_AnisoSilkThreadMap);
TEXTURECUBE(_CubeMap); SAMPLER(sampler_CubeMap);

#if defined(CHARACTER_UBER_CRYSTAL)
    #include "CharacterCrystal.hlsl"
#endif

float3 Reflections(float3 base, float3 N, float3 V)
{
    float3 color = 0;
    if (_EnableMatCap > 0.5)
    {
        float2 capUV = saturate(0.5 + 0.5 * TransformWorldToViewNormal(N).xy / max(0.01, _MatCapSize));
        color += base * SAMPLE_TEXTURE2D(_MatCap, sampler_MatCap, capUV).rgb * _MatCapIntensity;
    }
    if (_EnableCubeMap > 0.5)
        color += base * SAMPLE_TEXTURECUBE(_CubeMap, sampler_CubeMap, reflect(-V, N)).rgb * _CubeMapBrightness;
    return color;
}

float3 SilkHighlight(Surface input, float2 uv, float3 N, float3 H)
{
    float2 st = DetailUV(input, uv, _AnisoSilkThreadUVSelect);
    st = st * _AnisoSilkThreadMapST.xy + _AnisoSilkThreadMapST.zw;
    float4 thread = SAMPLE_TEXTURE2D(_AnisoSilkThreadMap, sampler_AnisoSilkThreadMap, st);
    float3 T = SafeNormalize(cross(ddy(input.positionWS), N) * ddx(st.x)
        + cross(N, ddx(input.positionWS)) * ddy(st.x));
    float3 B = cross(N, T);
    float smoothness = lerp(_AnisoSilkSmoothnessMin, _AnisoSilkSmoothnessMax, thread.b);
    float a = clamp(_AnisoSilkAnisotropy, -0.95, 0.95);
    float2 slope = float2(dot(T, H), dot(B, H)) / float2(1 + a, 1 - a);
    float gloss = exp2(2 + 8 * saturate(smoothness));
    float spec = exp2(-gloss * dot(slope, slope)) * saturate(dot(N, H));
    return spec * MaskChannel(thread, _AnisoSilkMaskChannel) * _AnisoSilkSpecularColor.rgb
        * _AnisoSilkSpecularIntensity * _AnisoSilkSpecularFinalIntensity * saturate(dot(T, T));
}
