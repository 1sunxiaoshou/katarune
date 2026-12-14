Shader "Apricot/AnimeTree"
{
 Properties {
  [MainTexture] _Mask("Leaf clusters",2D)="white"{}
  _Leaves("Leaves",Float)=1
 }
 SubShader {
  Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest"}
  Pass {
   Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   TEXTURE2D(_Mask); SAMPLER(sampler_Mask);
   #include "../Room/RoomSpace.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   CBUFFER_START(UnityPerMaterial)
    float _Leaves;
   CBUFFER_END
   struct Data {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float3 normal:TEXCOORD1;float3 world:TEXCOORD2;float h:TEXCOORD3;};
   Data vert(float3 pos:POSITION,float3 normal:NORMAL,float2 uv:TEXCOORD0){
    Data o;
    o.world=TransformObjectToWorld(pos);
    o.pos=TransformWorldToHClip(o.world);
    o.uv=uv;o.normal=TransformObjectToWorldNormal(normal);o.h=pos.y;
    return o;
   }
   half4 frag(Data i):SV_Target{
    RoomCutaway(i.world);
    float3 n=normalize(i.normal);
    Light key=GetMainLight();
    float l=dot(n,key.direction);
    float3 c=lerp(float3(.15,.085,.072),float3(.40,.225,.119),smoothstep(.12,.23,l));
    if(_Leaves>.5){
      float m=SAMPLE_TEXTURE2D(_Mask,sampler_Mask,i.uv).r;
      clip(m-.41);
      float t=l*.50+i.h*.108-.045;
      c=lerp(float3(.070,.206,.214),float3(.104,.345,.251),smoothstep(.15,.195,t));
      c=lerp(c,float3(.242,.533,.239),smoothstep(.47,.515,t));
      c=lerp(c,float3(.555,.76,.308),smoothstep(.79,.835,t));
    }
    c*=saturate(SampleSH(n)*5)+key.color*(.50+.28*saturate(l));
    return half4(lerp(c,float3(.72,.88,1),.072+.132*smoothstep(3,8,RoomPoint(i.world).z)),1);
   }
   ENDHLSL
  }
 }
}
