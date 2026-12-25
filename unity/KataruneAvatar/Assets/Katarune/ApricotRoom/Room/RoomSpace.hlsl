#ifndef KATARUNE_ROOM_INCLUDED
#define KATARUNE_ROOM_INCLUDED
// The cutaway follows the avatar. Paint coordinates stay in the fixed room.
float4 _KataruneStage;
float _KataruneThirdPerson;
float3 RoomPoint(float3 positionWS)
{
    float3 p = positionWS / 1.16;
    return p * float3(-1,1,-1) + float3(-.16,.036,-.525);
}

// Slice away scenery between the orbiting camera and the avatar. Keep the floor
// continuous even in the wide full-body view and preserve the walls behind it.
void RoomCutaway(float3 positionWS)
{
    if (_KataruneThirdPerson > .5) return;
    float2 front = _WorldSpaceCameraPos.xz - _KataruneStage.xz;
    float2 delta = positionWS.xz - _KataruneStage.xz;
    float depth = dot(delta,front) / max(.001,length(front));
    if (positionWS.y > _KataruneStage.y - .01 * _KataruneStage.w)
        clip(1.12 * _KataruneStage.w - depth);
}
#endif
