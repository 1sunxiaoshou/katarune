#ifndef KATARUNE_ROOM_SURFACE_INCLUDED
#define KATARUNE_ROOM_SURFACE_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
#include "RoomSpace.hlsl"

TEXTURE2D(_BaseMap);
SAMPLER(sampler_BaseMap);
CBUFFER_START(UnityPerMaterial)
    float4 _BaseColor;
    float _Intensity;
    float _Glow;
    float _Fabric;
    float _Finish;
    float _LineWeight;
    float4 _ShadowColor;
    float4 _RoomLamp;
    float _RampThreshold;
    float _RampSoftness;
    float _Indirect;
    float _LocalLightGain;
    float _Breeze;
CBUFFER_END

struct RoomVertex
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;
    float2 paintUV : TEXCOORD3;
};

struct RoomVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    float3 normalWS : TEXCOORD2;
    float3 room : TEXCOORD3;
    float3 local : TEXCOORD4;
};

RoomVaryings vert(RoomVertex v)
{
    RoomVaryings o;
    o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
    o.normalWS = TransformObjectToWorldNormal(v.normalOS);
    o.room = RoomPoint(o.positionWS);
    // Mesh.uv4 addresses a paint swatch at its texel centre. Keep the
    // artist's UV0 intact and leave both lightmap channels available.
    o.uv = all(v.paintUV > 0) ? v.paintUV : v.uv;
    o.local = v.positionOS.xyz;
#ifdef APRICOT_CURTAIN
    // Keep the valance fixed and the hem in phase with the sheer.
    float t = _Time.y * 1.14 - o.room.x * 2.6;
    float sway = _Breeze * smoothstep(0, .42, 1.35 - o.room.y) * _KataruneStage.w;
    o.positionWS.z -= .004 * sway * (1 + sin(t));
    o.positionWS.x += .003 * sway * sin(t + .7);
#endif
    o.positionCS = TransformWorldToHClip(o.positionWS);
    return o;
}

// Keep clipping identical for ink and paint. A section through the duvet
// would expose the dark underside, so that whole group leaves together when
// it is between the orbiting camera and the performer.
void CutRoomProps(float3 positionWS)
{
    if (_KataruneThirdPerson > .5) return;
#ifdef APRICOT_ENTRY
    clip(RoomPoint(_WorldSpaceCameraPos).z + 1.52);
#endif
    if (_Finish == 2 || _Finish == 6)
    {
        float2 toCamera = _KataruneStage.xz - _WorldSpaceCameraPos.xz;
        float2 dir = toCamera / max(.001, length(toCamera));
        clip(.76 - dot(dir, float2(.78, .626)));
    }
    else RoomCutaway(positionWS);
}

half4 SampleRoomAtlas(float2 uv)
{
    return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
}

#endif
