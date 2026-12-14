Shader "Apricot/Voile"
{
    Properties {
        _Opacity ("Opacity",Range(0,1))=.42
        _Breeze ("Breeze (m)",Range(0,.04))=.019
    }
    SubShader {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass {
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "RoomSpace.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Opacity, _Breeze;
            CBUFFER_END
            struct Vary {float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; float phase:TEXCOORD1; float3 world:TEXCOORD2;};
            Vary vert(float3 p:POSITION,float2 uv:TEXCOORD0){
                Vary o;
                float3 w=TransformObjectToWorld(p);
                float a=_Time.y*1.14+w.x*2.6+uv.y*3;
                float wave=sin(a)+.36*sin(a*1.78+.4);
                float free=pow(saturate(1-uv.y),1.6)*smoothstep(0,.65,uv.x);
                w.x+=free*wave*_Breeze;
                w.y+=free*(.5+.5*cos(a))*_Breeze*.51;
                w.z-=free*(1+wave*.7)*_Breeze;
                o.world=w; o.positionCS=TransformWorldToHClip(w);
                o.uv=uv;
                o.phase=6.283185*(uv.x*6+.08*sin(uv.y*4+uv.x*9)+.05*sign(RoomPoint(w).x+.97));
                return o;
            }
            half4 frag(Vary i):SV_Target {
                RoomCutaway(i.world);
                float fold=smoothstep(-.22,-.09,cos(i.phase));
                float sheen=smoothstep(.87,.98,cos(i.phase));
                float seam=1-smoothstep(.985,.995,i.uv.x);
                float border=1-seam*(smoothstep(.025,.029,i.uv.y));
                float stitch=1-smoothstep(.001,.003,abs(abs(i.uv.y-.042)-.005));
                float3 color=lerp(float3(.755,.756,.894),float3(1,.982,.940),fold);
                Light key=GetMainLight();
                // The sheer transmits a little of its own dye even when
                // a standalone composite pass has no scene lights or probes.
                color*=clamp(SampleSH(float3(0,1,0))*5 + .69*key.color, .12, 1);
                return half4(color,saturate(_Opacity*(.64+.37*fold+.245*sheen+.84*border+.54*stitch)));
            }
            ENDHLSL
        }
    }
}
