// Character_Uber_OdettePartner. UV1 and UV2.x store bind-pose position.
// UV2.y and UV3 store the bind-pose normal, independently of skinning.
TEXTURE2D(_FrostNormalTex); SAMPLER(sampler_FrostNormalTex);
TEXTURE2D(_FrostPatternTex); SAMPLER(sampler_FrostPatternTex);
TEXTURECUBE(_FrostEnvCube); SAMPLER(sampler_FrostEnvCube);

float3 PartnerTint(float3 base, float4 tint)
{
    return lerp(base * tint.rgb, tint.rgb, tint.a);
}

float3 FrostOverlay(Surface input, float3 color, float3 N, float3 V, float3 bindPos)
{
    float3 p = _FrostUseBindPose > 0.5 ? bindPos : input.positionWS;
    float3 axis = _FrostUseBindPose > 0.5 ? SafeNormalize(input.bindNormal) : N;
    float3 w = max(abs(axis) - 0.2, 0);
    w = w * w * w;
    w /= dot(w, float3(1, 1, 1));

    float3 q = p * _FrostNormalTiling;
    float3 detail = w.z * (SAMPLE_TEXTURE2D(_FrostNormalTex, sampler_FrostNormalTex, q.xy).xyz * 2 - 1);
    detail += w.y * (SAMPLE_TEXTURE2D(_FrostNormalTex, sampler_FrostNormalTex, q.xz).xyz * 2 - 1);
    detail += w.x * (SAMPLE_TEXTURE2D(_FrostNormalTex, sampler_FrostNormalTex, q.zy).xyz * 2 - 1);
    float3 normal = SafeNormalize(N + float3(SafeNormalize(detail).xy * _FrostNormalScale, 0));
    float3 ray = refract(-V, normal, 1 / _FrostIOR);
    if (dot(ray, ray) < 0.001) ray = reflect(-V, normal);
    float3 env = SAMPLE_TEXTURECUBE_LOD(_FrostEnvCube, sampler_FrostEnvCube, ray, _FrostRefractRoughness).rgb;
    float lum = dot(color, float3(0.299, 0.587, 0.114));
    float amount = (1 - smoothstep(_RefLumSmoothRange.x, _RefLumSmoothRange.y, lum)) * _RefIntensity;
    float3 ice = lerp(color, env * _FrostIceTint.rgb, amount);

    q = p * _FrostPatternTiling;
    float pattern = w.z * SAMPLE_TEXTURE2D(_FrostPatternTex, sampler_FrostPatternTex, q.xy).r;
    pattern += w.y * SAMPLE_TEXTURE2D(_FrostPatternTex, sampler_FrostPatternTex, q.xz).r;
    pattern += w.x * SAMPLE_TEXTURE2D(_FrostPatternTex, sampler_FrostPatternTex, q.zy).r;
    float mask = pow(1 - saturate(dot(normal, V)), _FrostPatternFresnelPower);
    float rim = pow(1 - saturate(dot(N, V)), _FrostFresnelPower) * _FrostFresnelIntensity;
    if (_FrostPatternUseVtxMask > 0.5)
    {
        float v = smoothstep(_FrostVtxMaskSmoothRange.x, _FrostVtxMaskSmoothRange.y, input.vertexColor.g);
        mask = lerp(mask, v, input.vertexColor.r);
        rim = lerp(rim, rim * v, input.vertexColor.r);
    }
    ice = lerp(ice, PartnerTint(color, _FrostPatternColor), mask * (pattern * _FrostPatternIntensity));
    return lerp(ice, PartnerTint(color, _FrostFresnelColor), rim);
}

float3 PartnerShining(float3 bindPos, float3 color, float3 N, float3 V)
{
    float3 grid = bindPos * _ShiningPatternScale;
    float3 cell = floor(grid) / _ShiningPatternScale;
    float3 seed = frac((sign(cell) * frac(abs(cell)) * _ShiningPatternScale) * float3(0.11368, 0.13788, 0.1032));
    seed += dot(seed, seed.yxz + 19.96);
    float3 site = seed.yzz * seed.xxy;
    float3 delta = frac(site.zzy + site.yxx) - frac(grid);
    float spot = pow(1 - min(dot(delta, delta), 1), _ShiningPatternPow);
    float rim = pow(1 - saturate(dot(N, V)), _ShiningFresnelPow);
    float3 f = sin((reflect(-V, N) * _ShiningEnvFrequency) * float3(1, 1.25, 0.75));
    float env = smoothstep(_ShiningEnvThreshold, 1, f.x * f.y * f.z);
    float strength = spot * env * lerp(1, rim, _ShiningFresnelIntensity) * _ShiningPatternIntensity;
    return PartnerTint(color, _ShiningPatternColor) * strength;
}
