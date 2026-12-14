Shader "Apricot/JuneAir"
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
        [HideInInspector] _RoomLamp ("Lamp output", Color) = (0,0,0,0)
        [Enum(Street,0,Sky,7)] _Finish ("Finish", Float) = 0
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
            #include "RoomStreet.hlsl"
            ENDHLSL
        }
    }
}
