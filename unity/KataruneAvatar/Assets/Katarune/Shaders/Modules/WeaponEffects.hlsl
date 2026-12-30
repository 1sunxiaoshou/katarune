#ifndef KATARUNE_WEAPON_EFFECTS_INCLUDED
#define KATARUNE_WEAPON_EFFECTS_INCLUDED

TEXTURE2D(_WeaponPatternTex); SAMPLER(sampler_WeaponPatternTex);
TEXTURE2D(_WeaponDissolveTex); SAMPLER(sampler_WeaponDissolveTex);

// The weapon programs scroll the second UV across a clamped strip. Red gives
// coverage and green gives the luminous edge. Only the transparent pass applies ST.
float2 WeaponStrip(float2 uv)
{
#if defined(WEAPON_TRANSPARENT)
    uv = uv * _WeaponDissolveTex_ST.xy + _WeaponDissolveTex_ST.zw;
#endif
    if (_DissolveDirection_Toggle == 1) uv.y = 1 - uv.y;
    uv.y = _WeaponDissolveValue * 2.1 + uv.y - 1;
    return SAMPLE_TEXTURE2D(_WeaponDissolveTex, sampler_WeaponDissolveTex, uv).rg;
}

float WeaponPattern(float2 uv, float edge, float ndv)
{
    float2 coord = uv * _WeaponPatternTex_ST.xy + _WeaponPatternTex_ST.zw;
    float phase = _Time.y * _Pattern_Speed;
#if defined(ENABLE_CHARACTER_WEAPON_EFFECTS_ON)
    phase = frac(phase);
#endif
    float pattern = SAMPLE_TEXTURE2D(_WeaponPatternTex, sampler_WeaponPatternTex, coord + phase).r;
#if !defined(WEAPON_TRANSPARENT)
    float rim = max(1 - ndv, 0.0001);
    pattern += rim * rim * rim * 1.1;
#endif
    float pulse = 0.5 * (1 + sin((_WeaponDissolveValue - 0.25) * 6.28));
    return pattern * pulse + edge * 3;
}

float3 WeaponSkill(float ndv)
{
    float fresnel = pow(max(1 - saturate(ndv), 0.0001), _SkillEmisssionPower);
    return fresnel * _SkillEmisssionColor.rgb * _SkillEmissionScaler;
}

#if defined(WEAPONS_DISSOLVE)
TEXTURE2D(_ScanPatternTex); SAMPLER(sampler_ScanPatternTex);

float3 WeaponScan(float2 uv)
{
    float2 p = uv * _ScanPatternTex_ST.xy + _ScanPatternTex_ST.zw;
    if (_ScanDirection_Switch == 1) p.y = 1 - p.y;
    p.y = p.y * 0.5 + _Time.y * _ScanSpeed;
    float scan = SAMPLE_TEXTURE2D(_ScanPatternTex, sampler_ScanPatternTex, p).r;
    return scan * _ScanColorScaler * _ScanColor.rgb;
}
#else
float3 WeaponGlow(float2 uv, float edge, float ndv, bool secondRegion)
{
    float3 skill = WeaponSkill(ndv);
#if !defined(WEAPON_TRANSPARENT)
    if (_EmissionMaskID2 != 0 && !secondRegion) skill = 0;
#endif
    return WeaponPattern(uv, edge, ndv) * _WeaponPatternColor.rgb + skill;
}
#endif

#endif
