// Character_Uber_FacialUVExpression. The two atlas layers share the same grid.
// Index splitting is evaluated before mirroring, unlike the per-eye transforms.
TEXTURE2D(_FacialExpAtlasTex); SAMPLER(sampler_FacialExpAtlasTex);

float4 ExpressionSample(float2 uv, float mirror, float splitIndex, float index, float leftIndex,
    float2 leftScale, float2 leftOffset, float leftAngle, float leftFlip,
    float2 rightScale, float2 rightOffset, float rightAngle, float rightFlip)
{
    uint rows = max(1u, (uint)_FacialExpAtlasRows);
    uint cell = (uint)(uv.x < 0.5 && splitIndex > 0 ? leftIndex : index);
    float2 tile = float2(cell % rows, rows - 1u - cell / rows);
    bool left = uv.x < 0.5 && mirror <= 0;
    float2 local = uv - 0.5;
    if (mirror > 0) local.x = abs(local.x);
    local += left ? leftOffset : rightOffset;
    float s, c;
    sincos(left ? leftAngle : rightAngle, s, c);
    float2 pos = float2(c * local.x - s * local.y, s * local.x + c * local.y);
    pos *= left ? leftScale : rightScale;
    if ((left ? leftFlip : rightFlip) != 0) pos.x = -pos.x;
    float2 atlasUV = (saturate(pos + 0.5) + tile) / rows;
    return SAMPLE_TEXTURE2D(_FacialExpAtlasTex, sampler_FacialExpAtlasTex, atlasUV);
}

float3 FaceExpression(float3 base, float2 uv, float3 shadow, float nl)
{
    float4 layer = ExpressionSample(uv, _FacialExpMirror, _FacialExpSplitIndex,
        _FacialExpIndex, _FacialExpLeftIndex,
        float2(_FacialExpLeftScaleX, _FacialExpLeftScaleY) * _FacialExpLeftScale,
        float2(-_FacialExpLeftOffsetX, _FacialExpLeftOffsetY),
        _FacialExpLeftRotateAngle + _Time.y * _FacialExpLeftRotateSpeed, _FacialExpLeftHoriFlip,
        float2(_FacialExpRightScaleX, _FacialExpRightScaleY) * _FacialExpRightScale,
        float2(_FacialExpRightOffsetX, _FacialExpRightOffsetY),
        _FacialExpRightRotateAngle + _Time.y * _FacialExpRightRotateSpeed, _FacialExpRightHoriFlip);
    if (_FacialExpAdditionEnable != 0)
    {
        float4 addition = ExpressionSample(uv, _FacialExpAdditionMirror, _FacialExpAdditionSplitIndex,
            _FacialExpAdditionIndex, _FacialExpAdditionLeftIndex,
            float2(_FacialExpAdditionLeftScaleX, _FacialExpAdditionLeftScaleY) * _FacialExpAdditionLeftScale,
            float2(-_FacialExpAdditionLeftOffsetX, _FacialExpAdditionLeftOffsetY),
            _FacialExpAdditionLeftRotateAngle + _Time.y * _FacialExpAdditionLeftRotateSpeed, _FacialExpAdditionLeftHoriFlip,
            float2(_FacialExpAdditionRightScaleX, _FacialExpAdditionRightScaleY) * _FacialExpAdditionRightScale,
            float2(_FacialExpAdditionRightOffsetX, _FacialExpAdditionRightOffsetY),
            _FacialExpAdditionRightRotateAngle + _Time.y * _FacialExpAdditionRightRotateSpeed, _FacialExpAdditionRightHoriFlip);
        layer.rgb = lerp(layer.rgb, addition.rgb, addition.a);
    }
    float light = nl - _FacialExpShadowThreshold;
    float k = _FacialExpShadowSoftness == 0 ? step(0, light) : saturate(light / _FacialExpShadowSoftness);
    float3 shaded = lerp(layer.rgb, layer.rgb * shadow, _FacialExpShadowStrength);
    return lerp(base, lerp(shaded, layer.rgb, k), layer.a * step(0.01, abs(uv.x - 0.5)));
}
