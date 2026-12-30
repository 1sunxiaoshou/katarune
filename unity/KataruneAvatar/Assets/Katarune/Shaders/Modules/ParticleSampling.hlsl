float Channel(float4 texel, float channel, float invert)
{
    float v = channel == 4 ? 1 : texel[clamp((int)channel, 0, 3)];
    return invert ? 1 - v : v;
}

float2 FinishParticleUV(float2 uv, float2 flip, float swapUV, float2 clampUV, float2 texel)
{
    uv = float2(flip.x ? 1 - uv.x : uv.x, flip.y ? 1 - uv.y : uv.y);
    if (swapUV) uv = uv.yx;
    float2 bounded = clamp(uv, texel * 0.5, 1 - texel * 0.5);
    return float2(clampUV.x ? bounded.x : uv.x, clampUV.y ? bounded.y : uv.y);
}

float2 TransformUV(float2 uv, float4 st, float2 speed, float2 mirror, float2 offset,
                   float2 flip, float swapUV, float2 clampUV, float2 texel,
                   float2 randomUV = 0, float2 noise = 0)
{
    // The source offsets ST before scrolling. Reordering these additions can
    // change the sampled texel at sharp transitions in a particle mask.
    uv = uv * st.xy + (st.zw + offset);
    uv += frac(_Time.y * speed) * mirror;
    uv += randomUV;
    uv += noise;
    return FinishParticleUV(uv, flip, swapUV, clampUV, texel);
}

#define LAYER_UV(T, uv, speed) ((uv) * T##_ST.xy + T##_ST.zw + (speed) * T##_MirrorAdapt.xy)
#define LAYER_SCROLL(T) (float2(T##_Uspeed, T##_Vspeed) * _Time.y)
#define LAYER_COORD(T, uv) FinishParticleUV(uv, float2(T##_FlipU, T##_FlipV), T##_SwapUV, \
    float2(T##_ClampU, T##_ClampV), T##_TexelSize.xy)
#define LAYER_SAMPLE(T, uv) SAMPLE_TEXTURE2D_BIAS(T, sampler##T, LAYER_COORD(T, uv), _HalfResParticleSamplingMipBias)
#define LAYER_LOD(T, uv, level) SAMPLE_TEXTURE2D_LOD(T, sampler##T, LAYER_COORD(T, uv), level)

float ParticleDepthGap(float4 positionCS, float eyeDepth)
{
    float raw = SampleSceneDepth(GetNormalizedScreenSpaceUV(positionCS));
    float depth = unity_OrthoParams.w ? LinearDepthToEyeDepth(raw) : LinearEyeDepth(raw, _ZBufferParams);
    return depth - eyeDepth;
}

float ParticleDepthFade(float gap, float fade, float threshold)
{
    float nearFade = saturate(gap * fade);
    return lerp(nearFade, 1, saturate(gap / max(threshold, 1e-6)));
}

#if defined(PARTICLE_PERSPECTIVE)
float3 PerspectivePosition(float3 pos)
{
    if (_ToonPerspectiveEnable <= 0 || _ToonPerspectiveRootPosIndex <= 0) return pos;
    // The game supplies a root array. Use the effect's pivot for standalone prefabs.
    float3 root = TransformObjectToWorld(float3(0,0,0));
    float scale = _ToonPerspectiveScale;
    if (_ToonPerspectiveUseCamDistScale)
    {
        float3 delta = _WorldSpaceCameraPos - root;
        float t = smoothstep(_ToonPerspectiveCamBeginDistance, _ToonPerspectiveCamEndDistance, length(delta));
        scale = lerp(_ToonPerspectiveBeginScale, _ToonPerspectiveEndScale, t);
        scale = lerp(scale, 1, smoothstep(0, 0.9, abs(SafeNormalize(delta).y)));
        float4 clipRoot = TransformWorldToHClip(root);
        scale = lerp(scale, 1, smoothstep(1, 3, abs(clipRoot.y / clipRoot.w)));
    }
    if (scale <= 0.001 || scale == 1) return pos;
    float3 world = TransformObjectToWorld(pos);
    float3 view = TransformWorldToView(world);
    float t = smoothstep(_ToonPerspectiveRadius - _ToonPerspectiveSmooth,
                         _ToonPerspectiveRadius + _ToonPerspectiveSmooth, distance(world, root));
    view.z = lerp(TransformWorldToView(root).z, view.z, lerp(scale, 1, t));
    float3 ray = SafeNormalize(mul((float3x3)UNITY_MATRIX_I_V, view));
    return TransformWorldToObject(_WorldSpaceCameraPos + ray * dot(world - _WorldSpaceCameraPos, ray));
}
#endif
