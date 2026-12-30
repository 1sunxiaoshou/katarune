#ifndef KATARUNE_CHARACTER_DISSOLVE_INCLUDED
#define KATARUNE_CHARACTER_DISSOLVE_INCLUDED

TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
#include "CharacterEdges.hlsl"
float4 LOCAL_AVATAR_POS_PROP_ID_FOR_SHADER;

float CharacterDissolveNoise(float4 uv, float2 screen, float3 world, float3 origin)
{
    if (_EnableNoiseTex == 0) return 0;
    float2 source = _NoiseTexUVSwitch == 4 ? uv.zw : _NoiseTexUVSwitch == 2 ? screen : uv.xy;
    float2 speed = frac(float2(_NoiseTex_Uspeed, _NoiseTex_Vspeed) * _Time.y);
    float2 coord = source * _NoiseTexST.xy + _NoiseTexST.zw + speed;
    coord += (uv.zw * _NoiseTexUVRandomST.xy + _NoiseTexUVRandomST.zw) * _NoiseTexUVRandomToggle;
    if (_NoiseRandomNoiseToggle != 0)
    {
        float2 seed = origin.zx + origin.yz;
        float phase = length(seed * 0.618034);
        float2 random = frac(tan(phase * float2(_NoiseRandomNoiseSeed, _NoiseRandomNoiseSeed + PI)) * seed.x);
        coord += max(random, 0.0001) * saturate(_NoiseRandomNoiseUVMask.xy) * _NoiseRandomNoiseIntensity;
    }
    float4 field = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, coord);
    if (_NoiseTexUVSwitch == 3)
    {
        float2 delta = distance(world, LOCAL_AVATAR_POS_PROP_ID_FOR_SHADER.xyz) * _TurbulentDistanceScale;
        field = min(SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, 2 * speed - coord - delta),
                    SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, delta - coord));
    }
    float noise = _Noise_Brightness * (_Noise_Offset + MaskChannel(field, _NoiseTexChannelSwitch));
    if (_NoiseMaskToggle != 0)
    {
        float2 maskUV = source * _NoiseTexMaskST.xy + _NoiseTexMaskST.zw;
        float4 mask = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, maskUV);
        noise *= MaskChannel(mask, _NoiseTexMaskChannelSwitch) * _NoiseMask_Brightness + _NoiseMask_Offset;
    }
    return noise;
}

// The two programs use different progress domains. Keep the authored curve in
// that domain, including its endpoints. The outline calls this same clip test.
float4 CharacterDissolve(float4 uv, float2 uv2, float3 world, float4 screenPos)
{
    float3 origin = GetObjectToWorldMatrix()._m03_m13_m23;
    float2 screen = GetNormalizedScreenSpaceUV(screenPos);
    float noise = CharacterDissolveNoise(uv, screen, world, origin);
#if defined(CHARACTER_DISSOLVE_V2)
    float2 projected = (screen * 2 - 1) * float2(_ScreenParams.x / _ScreenParams.y, 1);
    projected *= distance(_WorldSpaceCameraPos, origin) * 0.1;
    return CharacterDissolveV2Edge(uv, projected, noise * _NoiseIntensityOnCharacterDissolveV2);
#else
    return CharacterDirectionEdge(uv, uv2, world, origin, noise * _NoiseIntensityOnCharacterDirectionDissolve);
#endif
}
#endif
