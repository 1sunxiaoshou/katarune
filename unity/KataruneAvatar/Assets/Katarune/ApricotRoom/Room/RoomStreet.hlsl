#ifndef KATARUNE_ROOM_STREET_INCLUDED
#define KATARUNE_ROOM_STREET_INCLUDED
#include "RoomLighting.hlsl"

half4 frag(RoomVaryings i) : SV_Target
{
    RoomCutaway(i.positionWS);
    half3 albedo = SampleRoomAtlas(i.uv).rgb * _BaseColor.rgb;
    float3 p = i.room;
    half3 c = ShadeRoom(i, albedo);
    // Sky itself is the backdrop, not a lit roof; clouds and buildings
    // remain dimensional and take their light from the active scene.
    float altitude = smoothstep(.1, 6.6, p.y);
    float3 horizon = lerp(float3(.850, .931, .982), float3(.171, .504, .928), altitude);
    if (_Finish == 7 && p.z > 15.70)
        c = horizon;
    else
        c = lerp(c, horizon, .115 + .130 * smoothstep(3.8, 12.7, p.z));
    return half4(c, 1);
}
#endif
