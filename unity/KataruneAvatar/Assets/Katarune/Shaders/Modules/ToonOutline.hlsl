// The character programs expand the authored tangent, not a reconstructed surface normal.
// unity_CameraProjection is the unflipped camera projection for both render targets.
float4 OutlinePosition(Attributes input)
{
    float3 world = TransformObjectToWorld(input.positionOS);
    float3 position = TransformWorldToView(world);
    float3 tangent = TransformObjectToWorldDir(input.tangentOS.xyz, false);
    float2 lateral = TransformWorldToViewDir(tangent, false).xy;
    float2 direction = SafeNormalize(float3(lateral, 0.01)).xy;
    float distanceZ = -position.z * (2.414 / unity_CameraProjection._m11);
    bool nearRange = distanceZ < _OutlineWidthAdjustZs.y;
    float2 zs = nearRange ? _OutlineWidthAdjustZs.xy : _OutlineWidthAdjustZs.yz;
    float2 scale = nearRange ? _OutlineWidthAdjustScales.xy : _OutlineWidthAdjustScales.yz;
    float t = saturate((distanceZ - zs.x) / max(0.001, zs.y - zs.x));
    float width = _OutlineWidth * lerp(scale.x, scale.y, t) * input.color.a;
#if defined(NICOLE_SHADOW)
    position += SafeNormalize(position) * (_MaxOutlineZOffset * 0.01 * (input.color.b - 0.5));
#elif !defined(NEFER_SHADOW)
    if (_OutlineCorrectionWidth > 0) width *= _OutlineCorrectionWidth;
#if defined(ENABLE_FACE_SDF_ON)
    float2 region = (input.uv - float2(0.5, 0.551811)) * float2(14.441738, 36.452209);
    width *= lerp(0.9, 1, smoothstep(0.9, 1, dot(region, region)));
#elif defined(FACE_MAP_NEW_ON)
    width *= SAMPLE_TEXTURE2D_LOD(_FaceMapTex, sampler_FaceMapTex, input.uv, 0).b;
#endif
    float offset = _OutlineOffsetBlockBChannel < 0.5 ? input.color.b - 0.5 : 1;
    position += SafeNormalize(position) * (_MaxOutlineZOffset * 0.01 * offset);
#endif
    position.xy += direction * (width * 0.41425);
    float4 clip = TransformWViewToHClip(position);
#if !defined(NICOLE_SHADOW)
    if (dot(_WorldSpaceCameraPos - world, TransformObjectToWorldNormal(input.normalOS)) < 0)
        clip.z -= _OutLineZOffset;
#endif
    return clip;
}
