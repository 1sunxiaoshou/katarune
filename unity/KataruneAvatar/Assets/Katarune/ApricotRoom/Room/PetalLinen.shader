Shader "Apricot/PetalLinen"
{
    Properties
    {
        [MainTexture] _BaseMap ("Albedo RGB / emission mask A", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1,1,1,1)
        _Intensity ("Exposure", Range(0,2)) = 1
        _ShadowColor ("Shade tint", Color) = (.815,.816,.914,1)
        _RampThreshold ("Ramp threshold", Range(-.2,.8)) = .19
        _RampSoftness ("Ramp feather", Range(.006,.2)) = .039
        _Indirect ("Probe exposure", Range(0,12)) = 8.00
        _LocalLightGain ("Local light response", Range(0,64)) = 24
        _Breeze ("Breeze", Range(0,2)) = 1
        [HideInInspector] _RoomLamp ("Lamp output", Color) = (0,0,0,0)
        _Glow ("Warm light", Range(0,3)) = 0
        _Fabric ("Textile sheen", Range(0,0.25)) = 0
        _LineWeight ("Key line", Range(0,3)) = 1.12
        [HideInInspector] _Finish ("Finish", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Daylight"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #define APRICOT_CURTAIN 1
            #include "RoomInterior.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            Cull Off
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex shadowVert
            #pragma fragment shadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #define APRICOT_CURTAIN 1
            #include "RoomShadow.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "Keyline"
            Tags { "LightMode"="UniversalForward" }
            Cull Front
            Offset 1, 1
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex inkVert
            #pragma fragment inkFrag
            #define APRICOT_CURTAIN 1
            #include "RoomInk.hlsl"
            ENDHLSL
        }
    }
}
