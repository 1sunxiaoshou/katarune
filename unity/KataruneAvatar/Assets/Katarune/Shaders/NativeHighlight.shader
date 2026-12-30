Shader "Hidden/Katarune/Study/NativeHighlight"
{
    Properties
    {
        _MainTex ("Source", 2D) = "black" {}
        _BloomTex ("Bloom", 2D) = "black" {}
        _Threshold ("Linear threshold", Float) = 1.0
        _Strength ("Strength", Float) = 0.12
        _Knee ("Highlight shoulder", Float) = 0.76
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex, _BloomTex;
        float4 _MainTex_TexelSize;
        float2 _Axis;
        float _Threshold, _Strength, _Knee;

        #if defined(KATARUNE_RENDER_GRAPH)
        v2f_img fullscreen(uint id : SV_VertexID)
        {
            v2f_img o;
            float2 uv = float2((id << 1) & 2, id & 2);
            o.pos = float4(uv * 2 - 1, 0, 1);
            #if UNITY_UV_STARTS_AT_TOP
            uv.y = 1 - uv.y;
            #endif
            o.uv = uv;
            return o;
        }
        #else
        v2f_img fullscreen(appdata_img input) { return vert_img(input); }
        #endif

        float peak(float3 c) { return max(c.r, max(c.g, c.b)); }

        float4 extractLight(v2f_img i) : SV_Target
        {
            float4 s = tex2D(_MainTex, i.uv);
            s.a = saturate(s.a);
            float p = peak(s.rgb);
            float excess = clamp(p - _Threshold * s.a, 0, 3 * s.a);
            return float4(s.rgb * (excess / max(p, 0.00001)), 0);
        }

        float4 blur(v2f_img i) : SV_Target
        {
            float2 d = _Axis * _MainTex_TexelSize.xy;
            float3 c = tex2D(_MainTex, i.uv).rgb * 0.227027;
            c += (tex2D(_MainTex, i.uv + d * 1.384615).rgb +
                  tex2D(_MainTex, i.uv - d * 1.384615).rgb) * 0.316216;
            c += (tex2D(_MainTex, i.uv + d * 3.230769).rgb +
                  tex2D(_MainTex, i.uv - d * 3.230769).rgb) * 0.070270;
            return float4(c, 0);
        }

        float4 resolveCharacter(v2f_img i) : SV_Target
        {
            // MSAA over transparent black gives premultiplied linear RGB.
            // Return straight RGB for PNG export and preserve silhouette coverage.
            float4 s = tex2D(_MainTex, i.uv);
            s.a = saturate(s.a);
            if (s.a < 0.00001) return 0;
            float3 c = max(0, s.rgb / s.a) + _Strength * tex2D(_BloomTex, i.uv).rgb;
            if (_Knee >= 1) return float4(c, s.a);
            float3 excess = max(c - _Knee, 0);
            return float4(min(c, _Knee) + excess / (1 + excess / (1 - _Knee)), s.a);
        }

        float4 resolveBaseline(v2f_img i) : SV_Target
        {
            float4 s = tex2D(_MainTex, i.uv);
            s.a = saturate(s.a);
            return s.a > 0.00001 ? float4(s.rgb / s.a, s.a) : 0;
        }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma multi_compile_local _ KATARUNE_RENDER_GRAPH
            #pragma vertex fullscreen
            #pragma fragment extractLight
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma multi_compile_local _ KATARUNE_RENDER_GRAPH
            #pragma vertex fullscreen
            #pragma fragment blur
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma multi_compile_local _ KATARUNE_RENDER_GRAPH
            #pragma vertex fullscreen
            #pragma fragment resolveCharacter
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma multi_compile_local _ KATARUNE_RENDER_GRAPH
            #pragma vertex fullscreen
            #pragma fragment resolveBaseline
            ENDCG
        }
    }
}
