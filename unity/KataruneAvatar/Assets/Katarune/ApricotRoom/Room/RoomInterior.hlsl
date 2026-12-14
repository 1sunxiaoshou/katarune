#ifndef KATARUNE_ROOM_INTERIOR_INCLUDED
#define KATARUNE_ROOM_INTERIOR_INCLUDED
#include "RoomLighting.hlsl"
#include "RoomInlays.hlsl"

half4 frag(RoomVaryings i) : SV_Target
{
    CutRoomProps(i.positionWS);
    half4 atlas = SampleRoomAtlas(i.uv);
    half3 paint = atlas.rgb * _BaseColor.rgb;
    // Printed details are colours on the surface, not post-light overlays.
    // The local motif follows the furniture when it moves.
    if (_Finish > 0 && _Finish != 6)
    {
        float3 c = LinearToSRGB(saturate(paint));
        if (_Finish == 1) c = PrintedPaper(c, i.room);
#ifdef APRICOT_ENTRY
        else if (_Finish == 5) c = MirrorGlass(c, i.local, GetWorldSpaceNormalizeViewDir(i.positionWS));
        else if (_Finish == 8) c = Wardrobe(c, i.local);
#else
        else if (_Finish == 2) c = QuiltedCotton(c, i.local);
        else if (_Finish == 3) c = Maple(c, i.local);
        else if (_Finish == 4) c = RugBinding(c, i.local);
#endif
        paint = SRGBToLinear(saturate(c));
    }
    half3 reflection = ShadeRoom(i, paint);
    half3 emission = atlas.a * _Glow * _RoomLamp.rgb;
    return half4(reflection + emission, 1);
}
#endif
