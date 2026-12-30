#include "ToonSurface.hlsl"

TEXTURE2D(_NormalPackageMap); SAMPLER(sampler_NormalPackageMap);

float3 DecodeNormal(float2 packed)
{
    return DecodeNormal(packed, _DummyFixedForNormal != 0);
}

float3 PackageNormal(float2 uv)
{
    float3 packed = SAMPLE_TEXTURE2D(_NormalPackageMap, sampler_NormalPackageMap, uv).rgb;
    if (_isNativeMainNormal != 0) return DecodeNormal(packed.rb);

    // Height field stored in one of the three layers. The offset is in UV units.
    float3 dx = SAMPLE_TEXTURE2D(_NormalPackageMap, sampler_NormalPackageMap, uv + float2(_NormalMapOffset, 0)).rgb - packed;
    float3 dy = SAMPLE_TEXTURE2D(_NormalPackageMap, sampler_NormalPackageMap, uv + float2(0, _NormalMapOffset)).rgb - packed;
    float2 slope = _NormalMapLayerEnum == 2 ? float2(dx.z, dy.z)
        : _NormalMapLayerEnum == 1 ? float2(dx.y, dy.y) : float2(dx.x, dy.x);
    return SafeNormalize(float3(-slope * _NormalMapScale, 1));
}

float3 DetailNormal(ToonBasis basis, float3 normal, float2 uv, float2 packed)
{
    if (_UseBumpMap <= 0) return normal;
    float3 local = _PackageNormalMapToggle != 0 ? PackageNormal(uv) : DecodeNormal(packed);
    return local.z <= 0.99 ? MapToWorld(basis, normal, local) : normal;
}

struct ToonShadow
{
    float depth;
    float ramp;
    bool shaded;
};

float3 RegionShadowColor(int id)
{
    float3 warm = id == 2 ? _FirstShadowMultColor2.rgb : id == 3 ? _FirstShadowMultColor3.rgb :
        id == 4 ? _FirstShadowMultColor4.rgb : id == 5 ? _FirstShadowMultColor5.rgb : _FirstShadowMultColor.rgb;
    if (_UseCoolShadowColorOrTex == 0) return warm;
    float3 cool = id == 2 ? _CoolShadowMultColor2.rgb : id == 3 ? _CoolShadowMultColor3.rgb :
        id == 4 ? _CoolShadowMultColor4.rgb : id == 5 ? _CoolShadowMultColor5.rgb : _CoolShadowMultColor.rgb;
    return lerp(cool, warm, _ES_CharacterColorTone);
}

float2 ShadowTransition(int id)
{
    if (id == 2) return float2(_ShadowTransitionRange2, _ShadowTransitionSoftness2);
    if (id == 3) return float2(_ShadowTransitionRange3, _ShadowTransitionSoftness3);
    if (id == 4) return float2(_ShadowTransitionRange4, _ShadowTransitionSoftness4);
    if (id == 5) return float2(_ShadowTransitionRange5, _ShadowTransitionSoftness5);
    return float2(_ShadowTransitionRange, _ShadowTransitionSoftness);
}

ToonShadow ToonShadowAt(float halfLight, float occlusion, float2 vertex, bool front, bool strand, int id)
{
    float light = ToonLightLevel(halfLight, occlusion, vertex.x, strand ? _AOShadowWarpScale : 1);
#if defined(_PROP_SIMPLE)
    if (_UseVertexColorAO == 0) light = halfLight;
#endif
    float width = _ShadowRampWidth * (_UseVertexRampWidth != 0 ? max(0.01, 2 * vertex.y) : 1);
    ToonShadow shade;
    shade.depth = saturate((_LightArea - light) / max(0.00001, _LightArea));
    shade.ramp = 1 - saturate(shade.depth / max(0.00001, width));
    bool back = (!front && _BackFaceLighting <= 0) || _CharacterForceInShadow > 0.00001;
    shade.shaded = light < _LightArea || back;
    if (back) shade.ramp = 0;
    if (_UseShadowRamp == 0)
    {
        float2 transition = ShadowTransition(id);
        shade.depth = ToonShadowDepth(light, transition);
    }
    return shade;
}

struct ToonLight
{
    float3 diffuse;
    float3 specular;
};

float3 ToonRamp(int id, float depth)
{
    float2 lookup = float2(depth, 1 - (0.05 + 0.1 * (id - 1)));
    float3 ramp = SAMPLE_TEXTURE2D(_PackedShadowRampTex, sampler_PackedShadowRampTex, lookup).rgb;
    if (_UseCoolShadowColorOrTex != 0)
    {
        lookup.y -= 0.5;
        float3 cool = SAMPLE_TEXTURE2D(_PackedShadowRampTex, sampler_PackedShadowRampTex, lookup).rgb;
        ramp = lerp(cool, ramp, _ES_CharacterColorTone);
    }
    return ramp;
}

float2 SoftShadowSettings(int id)
{
    if (id == 2) return float2(_useShadowSoft2, _shadowSoftRange2);
    if (id == 3) return float2(_useShadowSoft3, _shadowSoftRange3);
    if (id == 4) return float2(_useShadowSoft4, _shadowSoftRange4);
    if (id == 5) return float2(_useShadowSoft5, _shadowSoftRange5);
    return float2(_useShadowSoft, _shadowSoftRange);
}

ToonLight ShadeCloth(float3 base, float3 N, float3 H, float3 mask, int id, Finish finish, ToonShadow shadow)
{
    ToonLight result;
    float3 multiplier = _ES_CharacterMainLightBrightness;
    if (_UseShadowRamp != 0)
    {
        float3 ramp = ToonRamp(id, shadow.ramp);
        if (shadow.shaded) multiplier = ramp;
        float2 soft = SoftShadowSettings(id);
        if (soft.x != 0)
        {
            float blend = saturate(2 * ramp.x * ramp.y * ramp.z - 1);
            multiplier = lerp(ramp, _ES_CharacterMainLightBrightness, min(1, blend / max(0.001, soft.y)));
        }
    }
    else if (shadow.shaded)
    {
        float3 shade = RegionShadowColor(id);
        multiplier = _UseShadowTransition != 0 && _CharacterForceInShadow == 0
            ? lerp(1, shade, shadow.depth) : shade;
    }
    result.diffuse = base * multiplier;
    float lobe = pow(max(0.0001, dot(N, H)), finish.gloss);
    result.specular = lobe > 1 - mask.b
        ? mask.r * finish.highlight * lerp(1, base, finish.albedoMix) * _ES_CharacterMainLightBrightness : 0;
    return result;
}

ToonLight ShadeMetal(float3 base, float3 N, float3 L, float3 V, float3 H, float mask, ToonShadow shadow)
{
    ToonLight result;
    float3 view = TransformWorldToViewDir(N, false);
    view.y += _MTSpecularOffset;
    float2 uv = SafeNormalize(view).xy * float2(_MTMapTileScale, 1) * 0.5 + 0.5;
    float reflected = saturate(SAMPLE_TEXTURE2D(_MTMap, sampler_MTMap, uv).r * _MTMapBrightness);
    float3 tint = lerp(_MTMapDarkColor.rgb, _MTMapLightColor.rgb, reflected);
    float3 shadowColor = _MTShadowMultiColor.rgb;
    if (_UseShadowTransition != 0) shadowColor = lerp(1, shadowColor, shadow.depth);
    result.diffuse = base * tint * (shadow.shaded ? shadowColor : _ES_CharacterMainLightBrightness);

    float spec = saturate(pow(max(0.001, dot(N, H)), _MTShininess) * _MTSpecularScale);
    float3 band = _MTUseSpecularRamp != 0
        ? SAMPLE_TEXTURE2D(_MTSpecularRamp, sampler_MTSpecularRamp, float2(spec, 0.5)).rgb
        : spec * _MTSpecularColor.rgb;
    result.specular = spec > _MTSharpLayerOffset ? _MTSharpLayerColor.rgb : band * mask;
    float3 reverse = SafeNormalize(V + L * float3(-1, 1, -1));
    float secondary = saturate(pow(max(0.001, dot(N, reverse)), 10 * _MTShininess));
    result.specular += secondary * _MTSpecularShadowScale * mask;
    result.specular *= lerp(1, _MTSpecularAttenInShadow, _CharacterForceInShadow);
    if (_MTSpecularAO > 0 && shadow.shaded) result.specular = 0;
    result.specular *= _ES_CharacterMainLightBrightness;
    return result;
}

#if defined(ENABLE_CHARACTER_NBRBASE_ON)
TEXTURE2D(_NbrRefTex); SAMPLER(sampler_NbrRefTex);

// Character_Uber_NbrBase uses the light-map alpha band directly, even
// when the corresponding tint region is disabled.
float3 NbrSpecular(float3 base, float3 mask, float3 N, float3 L, float3 H)
{
    float3 tint = lerp(base, _NbrBaseColor.rgb, length(_NbrBaseColor.rgb));
    float roughness = mask.b * _NbrRoughness;
    float a2 = roughness * roughness;
    float nh = saturate(dot(N, H));
    float d = (nh * a2 - nh) * nh + 1;
    float denominator = d * d;
    float distribution = a2 == denominator ? 1 : a2 / denominator;
    float3 specular = tint * (distribution * INV_PI) * _NbrScale * PI;

    float2 uv = TransformWorldToViewDir(N, false).xy * float2(_NbrRefTiling, 1) * 0.5 + 0.5;
    float mip = (1.7 - 0.7 * _NbrRefBlur) * _NbrRefBlur * 6;
    float reflection = SAMPLE_TEXTURE2D_LOD(_NbrRefTex, sampler_NbrRefTex, uv, mip).r * _NbrRefScale;
    float ao = _NbrBaseAOByLightmapG != 0 ? 2 * mask.g : 1;
    return (specular * saturate(dot(N, L)) + reflection) * ao;
}
#endif

float3 EmissionByRegion(float3 base, int id)
{
    float3 emission = base * _EmissionColor_MHY.rgb * _EmissionScaler;
    if (id == 2) return emission * _EmissionColor_MHY2.rgb * _EmissionScaler2;
    if (id == 3) return emission * _EmissionColor_MHY3.rgb * _EmissionScaler3;
    if (id == 4) return emission * _EmissionColor_MHY4.rgb * _EmissionScaler4;
    if (id == 5) return emission * _EmissionColor_MHY5.rgb * _EmissionScaler5;
    return emission * _EmissionColor_MHY1.rgb * _EmissionScaler1;
}
