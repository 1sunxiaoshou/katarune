#ifndef KATARUNE_MOON_FAIRY_INCLUDED
#define KATARUNE_MOON_FAIRY_INCLUDED

// Character_Uber_NPC_MoonFairy, HYBRIDDEFERRED. The two Fresnel nodes
// both consume the original lit surface, not each other's output.
float3 MoonFairyEdge(float3 lit, float edge, float power, float scale, float invert,
                     float additive, float3 tint)
{
    float weight = saturate(pow(edge, power) * scale);
    return lerp(lit, additive ? lit + tint : lit * tint, invert ? 1 - weight : weight);
}

float3 MoonFairyBlend(float3 source, float3 layer, float weight, float mode, float enabled)
{
    float3 inverse = (1 - source) * (1 - layer);
    float3 product = source * layer;
    if (mode == 1) layer = product;
    else if (mode == 2) layer = lerp(1 - 2 * inverse, 2 * product, step(source, 0.5));
    else if (mode != 0) layer = 1 - inverse;
    return enabled ? lerp(source, layer, weight) : 0;
}

float4 MoonFairyBase(Surface i)
{
    float2 uv = _BaseOneUVSwitch == 0 ? i.rawUV.xy : _BaseOneUVSwitch == 1 ? i.rawUV.zw :
                _BaseOneUVSwitch == 2 ? i.fabricUV : _BaseOneUVSwitch == 3 ? i.uv3 : 0;
    float2 pan = frac(float2(_BaseOneUSpeed, _BaseOneVSpeed) * _Time.y);
    float4 channels = _BaseOneSwitchTex == 0
        ? SAMPLE_TEXTURE2D(_BaseOneTexture, sampler_BaseOneTexture, uv * _BaseOneTextureST.xy + _BaseOneTextureST.zw + pan)
        : SAMPLE_TEXTURE2D(_BaseOneRamp, sampler_BaseOneRamp, float2(uv.x + pan.x, _RampID));
    return _EnableBaseOne ? channels : 0;
}

float3 MoonFairyStars(Surface i, float3 lightDir)
{
    float2 screen = (i.screen.xy / i.screen.w) * 2 - 1;
    screen.x *= _ScreenParams.x / _ScreenParams.y;
    float range = distance(_WorldSpaceCameraPos, GetObjectToWorldMatrix()._m03_m13_m23);
    float2 uv = screen * range * _StarTexST.xy + _StarTexST.zw;
    float star = MaskChannel(SAMPLE_TEXTURE2D_LOD(_StarTex, sampler_StarTex,
                             uv + frac(_StarTexSpeed.xy * _Time.y), 0), _StarTexChannelSwitch);
    float flick = MaskChannel(SAMPLE_TEXTURE2D_LOD(_StarTex, sampler_StarTex, uv * 0.95 + 0.05, 0), _StarTexChannelSwitch);
    float flash = step(_StarFlickRange, star) * (_StarFlickToggle ? step(_StarFlickRange, flick) : 1);
    float mask = SAMPLE_TEXTURE2D(_StarMask, sampler_StarMask, i.rawUV.xy).r;
    float3 stars = (star * _StarColor.rgb + flash * _StarFlickColor.rgb) * (1 - mask);

    float4 phase = frac((lightDir.z + i.viewWS.z) * _BlockHighlightViewWeight + float4(0, 0.2, 0.5, 0.8));
    float4 band = 1 - abs(2 * phase - 1) - _BlockHighlightRange;
    float4 high = _BlockHighlightSoftness == 0 ? step(0, band) * (1 - step(band, 0)) :
                  saturate((band + _BlockHighlightSoftness) / _BlockHighlightSoftness);
    float4 block = SAMPLE_TEXTURE2D(_BlockHighlightMask, sampler_BlockHighlightMask, i.rawUV.xy);
    stars += saturate(dot(block, high)) * _BlockHighlightColor.rgb;
    float brightLine = MaskChannel(SAMPLE_TEXTURE2D(_BrightLineTex, sampler_BrightLineTex, i.rawUV.xy), _BrightLineTexChannelSwitch);
    float lineMask = MaskChannel(SAMPLE_TEXTURE2D(_BrightLineMask, sampler_BrightLineMask,
                                 i.rawUV.xy + frac(_BrightLineMaskSpeed.xy * _Time.y)), _BrightLineMaskChannelSwitch);
    return stars + brightLine * pow(max(lineMask, 0.0001), _BrightLineMaskContrast) * _BrightLineColor.rgb;
}

float3 MoonFairySurface(Surface i, float3 lightDir, float3 base, float3 lit, inout float emissionWeight)
{
    float4 mask = MoonFairyBase(i);
    float edge = max(0.0001, 1 - saturate(abs(dot(i.viewWS, i.normalWS))));
    float3 a = MoonFairyEdge(lit, edge, _FresnelPower, _FresnelScale, _FresnelInvert,
                            _FresnelColorAdditive, _FresnelColor.rgb);
    float3 b = MoonFairyEdge(lit, edge, _FresnelPower_CopyID_1, _FresnelScale_CopyID_1, _FresnelInvert_CopyID_1,
                            _FresnelColorAdditive_CopyID_1, _FresnelColor_CopyID_1.rgb);
    // Four successive Color Blend nodes read G, A, R, B in this order.
    float3 result = MoonFairyBlend(lit, b, _UseInput ? mask.g : _Alpha, _BlendMode, _EnableColorBlend);
    result = MoonFairyBlend(result, a, _UseInput_CopyID_1 ? mask.a : _Alpha_CopyID_1,
                            _BlendMode_CopyID_1, _EnableColorBlend_CopyID_1);
    result = MoonFairyBlend(result, lit, _UseInput_CopyID_2 ? mask.r : _Alpha_CopyID_2,
                            _BlendMode_CopyID_2, _EnableColorBlend_CopyID_2);
    result = MoonFairyBlend(result, base + MoonFairyStars(i, lightDir), _UseInput_CopyID_3 ? mask.b : _Alpha_CopyID_3,
                            _BlendMode_CopyID_3, _EnableColorBlend_CopyID_3);

    float2 uv = _CharacterEmissionTwoColorTexUVSwitch ? i.rawUV.zw : i.rawUV.xy;
    uv = uv * _CharacterEmissionTwoColorTexST.xy + _CharacterEmissionTwoColorTexST.zw;
    float gradient = MaskChannel(SAMPLE_TEXTURE2D_BIAS(_CharacterEmissionTwoColorTex, sampler_CharacterEmissionTwoColorTex,
                                 uv, _CharacterEmissionTwoColorTexBias), _CharacterEmissionTwoColorTexChannelSwitch);
    gradient = saturate((gradient + _CharacterEmissionTwoColorTexGradientOffset) / _CharacterEmissionTwoColorTexGradientSoftness);
    float3 glow = lerp(_CharacterEmissionColorDark.rgb, _CharacterEmissionColorLight.rgb, gradient);
    uv = _CharacterEmissionTwoColorMaskUVSwitch ? i.rawUV.zw : i.rawUV.xy;
    uv = uv * _CharacterEmissionTwoColorMaskST.xy + _CharacterEmissionTwoColorMaskST.zw;
    float strength = MaskChannel(SAMPLE_TEXTURE2D_BIAS(_CharacterEmissionTwoColorMask, sampler_CharacterEmissionTwoColorMask,
                                 uv, _CharacterEmissionTwoColorMaskBias), _CharacterEmissionTwoColorMaskChannelSwitch);
    strength = saturate(strength * _CharacterEmissionTwoColorMaskBrightne);
    emissionWeight = lerp(lerp(_StarEmissionStrength, 1, emissionWeight), _CharacterEmissionTwoColorEmissionStrength, strength);
    return lerp(result, glow, strength);
}

#endif
