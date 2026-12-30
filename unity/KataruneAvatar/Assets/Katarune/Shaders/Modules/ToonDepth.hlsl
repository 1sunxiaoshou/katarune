// URP can build _CameraDepthTexture through its normals prepass or its depth-only prepass.
// Both must see the same opaque geometry as the forward and soft-particle passes.
float4 ToonDepthNormal(float3 normalWS)
{
    float3 n = NormalizeNormalPerPixel(normalWS);
#if defined(_GBUFFER_NORMALS_OCT)
    float2 oct = PackNormalOctQuadEncode(n);
    n = PackFloat2To888(saturate(oct * 0.5 + 0.5));
#endif
    return float4(n, 0);
}
