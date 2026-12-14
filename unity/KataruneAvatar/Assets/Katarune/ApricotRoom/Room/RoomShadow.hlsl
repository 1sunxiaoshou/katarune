#ifndef KATARUNE_ROOM_CAST_INCLUDED
#define KATARUNE_ROOM_CAST_INCLUDED
#include "RoomSurface.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

float3 _LightDirection;
float3 _LightPosition;

float4 shadowVert(RoomVertex v) : SV_POSITION
{
    // Reuse the curtain's displacement. Do not apply the camera cutaway:
    // walls outside the composition must still occlude lights at the window.
    RoomVaryings i = vert(v);
#if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
    float3 lightWS = normalize(_LightPosition - i.positionWS);
#else
    float3 lightWS = _LightDirection;
#endif
    float3 positionWS = ApplyShadowBias(i.positionWS, i.normalWS, lightWS);
    return ApplyShadowClamping(TransformWorldToHClip(positionWS));
}

half4 shadowFrag() : SV_Target
{
    return 0;
}
#endif
