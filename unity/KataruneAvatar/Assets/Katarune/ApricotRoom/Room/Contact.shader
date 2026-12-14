Shader "Apricot/Contact"
{
    Properties
    {
        [MainColor] _BaseColor ("Tone", Color) = (0.32,0.14,0.14,0.35)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-50" }
        Pass
        {
            Cull Off ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
              float4 _BaseColor;
            CBUFFER_END
            struct V {float4 position : SV_POSITION;float2 uv : TEXCOORD0;};
            V vert(float4 p:POSITION, float2 uv:TEXCOORD0){
                V o;
                o.position=TransformObjectToHClip(p.xyz);
                o.uv=2*uv-1;
                return o;
            }
            half4 frag(V i):SV_Target{
                float t=saturate(1-dot(i.uv,i.uv));
                return half4(_BaseColor.rgb,_BaseColor.a*t*t*t);
            }
            ENDHLSL
        }
    }
}
