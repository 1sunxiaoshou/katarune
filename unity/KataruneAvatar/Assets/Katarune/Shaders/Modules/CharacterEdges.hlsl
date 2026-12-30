TEXTURE2D(_CharacterDissolveV2Tex); SAMPLER(sampler_CharacterDissolveV2Tex);
TEXTURE2D(_CharacterDissolveV2EdgeColorRampTex); SAMPLER(sampler_CharacterDissolveV2EdgeColorRampTex);
TEXTURE2D(_CharacterDirectionDissolveTex); SAMPLER(sampler_CharacterDirectionDissolveTex);
TEXTURE2D(_CharacterDirectionDissolveEdgeRamp); SAMPLER(sampler_CharacterDirectionDissolveEdgeRamp);

// The authored progress domains differ. Veil materials can enable either
// field at runtime, while the opaque programs select one through a keyword.
#if !defined(ENABLE_CHARACTER_DIRECTION_DISSOLVE_ON)
float4 CharacterDissolveV2Edge(float4 uv, float2 projected, float noise)
{
    if (_EnableCharacterDissolveV2 == 0) return 0;
    float2 coord = _CharacterDissolveV2TexUVSwitch == 0 ? uv.xy :
                   _CharacterDissolveV2TexUVSwitch == 1 ? uv.zw : projected;
    coord = coord * _CharacterDissolveV2TexST.xy + _CharacterDissolveV2TexST.zw;
    coord += frac(float2(_CharacterDissolveV2Tex_Uspeed, _CharacterDissolveV2Tex_Vspeed) * _Time.y);
    coord += noise;
    float4 sampleValue = SAMPLE_TEXTURE2D(_CharacterDissolveV2Tex, sampler_CharacterDissolveV2Tex, coord);
    float value = sampleValue[clamp((int)_CharacterDissolveV2TexChannelSwitch, 0, 3)];
    if (_CharacterDissolveV2TexChannelInvert != 0) value = 1 - value;
    float width = _CharacterDissolveV2EdgeColorWidth;
    float scale = 1 + 2 * width;
    clip(value - (_CharacterDissolveV2Val * scale - width) - 0.001);
    float interior = saturate((value - _CharacterDissolveV2Val * scale + _CharacterDissolveV2EdgeColorFade)
        / _CharacterDissolveV2EdgeColorFade);
    float3 ramp = SAMPLE_TEXTURE2D(_CharacterDissolveV2EdgeColorRampTex,
        sampler_CharacterDissolveV2EdgeColorRampTex, interior.xx).rgb;
    return float4(_CharacterDissolveV2EdgeColor.rgb * ramp, 1 - interior);
}
#endif

#if !defined(CHARACTER_DISSOLVE_V2)
float4 CharacterDirectionEdge(float4 uv, float2 uv2, float3 world, float3 origin, float noise)
{
    if (_EnableCharacterDirectionDissolve == 0) return 0;
    float2 coord = _CharacterDirectionDissolveUVSwitch == 0 ? uv.xy :
                   _CharacterDirectionDissolveUVSwitch == 1 ? uv.zw : uv2;
    coord = coord * _CharacterDirectionDissolveTexST.xy + _CharacterDirectionDissolveTexST.zw;
    coord += frac(float2(_CharacterDirectionDissolveTex_Uspeed, _CharacterDirectionDissolveTex_Vspeed) * _Time.y);
    coord += noise;
    float4 sampleValue = SAMPLE_TEXTURE2D(_CharacterDirectionDissolveTex, sampler_CharacterDirectionDissolveTex, coord);
    float value = sampleValue[clamp((int)_CharacterDirectionDissolveTexChannelSwitch, 0, 3)];
    float3 axis = SafeNormalize(_CharacterDirectionDissolveDir.xyz);
    float mode = _CharacterDirectionDissolveMode;
    float projection = mode == 0 ? dot(uv.xy, axis.xy) :
                       mode == 1 ? dot(uv.zw, axis.xy) :
                       mode == 2 ? dot(TransformWorldToObject(world), axis) :
                       mode == 3 ? dot(world - origin, axis) : dot(uv2, axis.xy);
    float margin = lerp(projection, value, _CharacterDirectionDissolveTexWeight) - _CharacterDirectionDissolveVal;
    clip(margin - 0.001);
    float width = _CharacterDirectionDissolveEdgeColorWidth;
    float fade = _CharacterDirectionDissolveEdgeColorFade;
    float4 edge = _CharacterDirectionDissolveEdgeColor;
    if (_CharacterDirectionDissolveEdgeRampToggle != 0)
    {
        float ramp = 1 - saturate(margin / width);
        edge.rgb *= SAMPLE_TEXTURE2D(_CharacterDirectionDissolveEdgeRamp, sampler_CharacterDirectionDissolveEdgeRamp, ramp.xx).rgb;
        edge.a *= saturate(ramp / fade);
    }
    else edge.a = 1 - saturate((margin - width + fade) / fade);
    return edge;
}
#endif
