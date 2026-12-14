#ifndef KATARUNE_ROOM_INK_INCLUDED
#define KATARUNE_ROOM_INK_INCLUDED
#include "RoomSurface.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"

// Expand the back faces in clip space. Thin contours at a distance disappear
// into the shadow family; the frame, paper, floor and rug never get an outline.
RoomVaryings inkVert(RoomVertex v)
{
    RoomVaryings o = vert(v);
    if (_LineWeight <= 0 || _Finish == 1 || _Finish == 3 || _Finish == 4)
    {
        o.positionCS = float4(0, 0, 0, 1);
        return o;
    }
    float3 n = TransformWorldToViewDir(o.normalWS);
    float w = max(.01, o.positionCS.w);
    float taper = clamp(_KataruneStage.w * 4.05 / w, .79, 1.21);
    // RenderTexture cameras can invert the projection. Work in the same
    // orientation as the original clip coordinates, including the lens shift.
    float2 slope = float2(UNITY_MATRIX_P._m00, UNITY_MATRIX_P._m11);
    float2 normal = n.xy + o.positionCS.xy * n.z / (slope * w);
    normal.y *= _ProjectionParams.x;
    // Hold a consistent stroke at 720p, 1080p, portrait and high-DPI
    // output. Keep coverage above one pixel on fine hardware and tassels.
    float scale = clamp(min(_ScreenParams.x, _ScreenParams.y) / 1080, .75, 2.4);
    float pixels = max(1.02, _LineWeight * taper * scale);
    float2 stroke = 2 * pixels * normal / _ScreenParams.xy;
    o.positionCS.xy += stroke * w;
    return o;
}

half4 inkFrag(RoomVaryings i) : SV_Target
{
    CutRoomProps(i.positionWS);
    float3 n = normalize(i.normalWS);
    Light key = GetMainLight();
    float bright = saturate(dot(n, key.direction) * max(key.color.r, max(key.color.g, key.color.b)));
    float3 ink = lerp(float3(.434, .254, .284), float3(.798, .489, .383), bright);
    // A tapered, lighter keyline at tiny bends keeps petal tips and pleats
    // legible without tracing every subpixel fold in dark brown.
    float bend = smoothstep(.07, .41, length(fwidth(n)));
    float3 paint = LinearToSRGB(saturate(SampleRoomAtlas(i.uv).rgb * _BaseColor.rgb));
    ink = lerp(ink, paint * float3(.83, .70, .76), .61 * bend);
    return half4(SRGBToLinear(ink), 1);
}
#endif
