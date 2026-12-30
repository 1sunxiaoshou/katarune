Shader "Hidden/Katarune/SceneUI"
{
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
    #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

    TEXTURE2D_X(_BloomTextureA);
    TEXTURE2D_X(_BloomTextureB);
    TEXTURE2D_X(_BloomTextureC);
    TEXTURE2D_X(_BloomTextureD);
    TEXTURE2D_X(_DistortionVectorsTexture);
    float2 _Scaler;
    float _DesktopOutput;

    // SceneUICamera -> UISceneCamera(Clone) Profile -> MHYBloom_Z.
    // Both the scene and character overrides are 0.72 (material IDs 4, 20..22).
    // No material-ID attachment is needed while those thresholds are identical.
    static const float _MHYBloomThreshold = 0.72;
    static const float _MHYBloomScaler = 2.5;
    static const float _MHYBloomIntensity = 0.75;
    static const float4 _MHYBloomBlurComposeWeights = float4(0.3, 0.3, 0.26, 0.15);
    static const float _MHYBloomExpossure = 1.0;

    float4 ReadScene(float2 uv)
    {
        return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
    }

    // Hidden/PostProcessing/miHoYo/Bloom, passes 1 and 2.
    float4 Downsample(Varyings input) : SV_Target
    {
        float2 uv = input.texcoord;
        float2 a = _BlitTexture_TexelSize.xy * float2(0.96, 0.25);
        float2 b = _BlitTexture_TexelSize.xy * float2(0.25, -0.96);
        return (ReadScene(uv + a) + ReadScene(uv + b) + ReadScene(uv - a) + ReadScene(uv - b)) * 0.25;
    }

    float4 Prefilter(Varyings input) : SV_Target
    {
        float4 src = Downsample(input);
        return float4(max(src.rgb - _MHYBloomThreshold, 0) * _MHYBloomScaler, src.a);
    }

    // MultipleGaussPassFilterHQ, ordered bilinear UV offsets and coefficients.
    static const float2 Kernel0[5] = {
        float2(-0.002318, 0.297577),
        float2(-0.005921, 0.004956),
        float2(0.000742, 0.636881),
        float2(0.004061, 0.060430),
        float2(0.007813, 0.000155)
    };
    static const float2 Kernel1[8] = {
        float2(-0.016373, 0.021580),
        float2(-0.023871, 0.000800),
        float2(-0.009024, 0.172469),
        float2(-0.001797, 0.417991),
        float2(0.005399, 0.311311),
        float2(0.012680, 0.070916),
        float2(0.020105, 0.004845),
        float2(0.027344, 0.000089)
    };
    static const float2 Kernel2[13] = {
        float2(-0.072138, 0.001165),
        float2(-0.087437, 0.000091),
        float2(-0.056886, 0.009180),
        float2(-0.041676, 0.044432),
        float2(-0.026503, 0.132256),
        float2(-0.011354, 0.242352),
        float2(0.003784, 0.273552),
        float2(0.018926, 0.190216),
        float2(0.034086, 0.081454),
        float2(0.049276, 0.021463),
        float2(0.064507, 0.003476),
        float2(0.079782, 0.000346),
        float2(0.093750, 0.000017)
    };
    static const float2 Kernel3[20] = {
        float2(-0.255038, 0.000394),
        float2(-0.285986, 0.000083),
        float2(-0.224100, 0.001564),
        float2(-0.193171, 0.005203),
        float2(-0.162250, 0.014481),
        float2(-0.131336, 0.033730),
        float2(-0.100428, 0.065750),
        float2(-0.069524, 0.107267),
        float2(-0.038624, 0.146464),
        float2(-0.007725, 0.167380),
        float2(0.023174, 0.160096),
        float2(0.054074, 0.128163),
        float2(0.084976, 0.085870),
        float2(0.115882, 0.048152),
        float2(0.146793, 0.022598),
        float2(0.177710, 0.008876),
        float2(0.208635, 0.002917),
        float2(0.239568, 0.000802),
        float2(0.270511, 0.000185),
        float2(0.296875, 0.000025)
    };

    float4 Blur0(Varyings input) : SV_Target
    {
        float4 sum = 0;
        UNITY_UNROLL
        for (int i = 0; i < 5; ++i)
            sum += ReadScene(input.texcoord + _Scaler * Kernel0[i].x) * Kernel0[i].y;
        return sum;
    }

    float4 Blur1(Varyings input) : SV_Target
    {
        float4 sum = 0;
        UNITY_UNROLL
        for (int i = 0; i < 8; ++i)
            sum += ReadScene(input.texcoord + _Scaler * Kernel1[i].x) * Kernel1[i].y;
        return sum;
    }

    float4 Blur2(Varyings input) : SV_Target
    {
        float4 sum = 0;
        UNITY_UNROLL
        for (int i = 0; i < 13; ++i)
            sum += ReadScene(input.texcoord + _Scaler * Kernel2[i].x) * Kernel2[i].y;
        return sum;
    }

    float4 Blur3(Varyings input) : SV_Target
    {
        float4 sum = 0;
        UNITY_UNROLL
        for (int i = 0; i < 20; ++i)
            sum += ReadScene(input.texcoord + _Scaler * Kernel3[i].x) * Kernel3[i].y;
        return sum;
    }

    float4 Compose(Varyings input) : SV_Target
    {
        float2 uv = input.texcoord;
        float4 w = _MHYBloomBlurComposeWeights;
        float4 sum = SAMPLE_TEXTURE2D_X(_BloomTextureB, sampler_LinearClamp, uv) * w.y;
        sum += SAMPLE_TEXTURE2D_X(_BloomTextureA, sampler_LinearClamp, uv) * w.x;
        sum += SAMPLE_TEXTURE2D_X(_BloomTextureC, sampler_LinearClamp, uv) * w.z;
        sum += SAMPLE_TEXTURE2D_X(_BloomTextureD, sampler_LinearClamp, uv) * w.w;
        return sum;
    }

    // Uber: MHY_BLOOM / FILMIC_HDR, SDR output. No exposure texture in the UI profile.
    float3 SceneUIDisplay(float3 base, float3 bloom, float2 position)
    {
        float3 c = (base + bloom * _MHYBloomIntensity) * _MHYBloomExpossure;
        float3 mapped = saturate(c * (1.36 * c + 0.047) / (c * (0.93 * c + 0.56) + 0.14));
        float3 display = max(0, 1.055 * pow(mapped, 1.0 / 2.4) - 0.055);
        float dither = frac(52.982918 * frac(dot(position, float2(0.06711056, 0.00583715))));
        return display + (2.0 * dither - 0.5) / 255.0;
    }

    float4 ResolveAt(float2 uv, float2 position)
    {
        float4 src = ReadScene(uv);
        // HDR effects may output alpha above one. Bound only window coverage before
        // unpremultiplication so bright opaque pixels keep their original radiance.
        src.a = saturate(src.a);
        if (src.a <= 0) return 0;
        float3 bloom = SAMPLE_TEXTURE2D_X(_BloomTextureA, sampler_LinearClamp, uv).rgb;
        float3 display = SceneUIDisplay(src.rgb / src.a, bloom, position);
        // The Windows compositor adds the submitted sRGB values to the attenuated desktop.
        // Premultiply here, before converting back to the linear target consumed by URP.
        float3 encoded = saturate(display);
        if (_DesktopOutput > 0) encoded *= src.a;
        return float4(SRGBToLinear(encoded), src.a);
    }

    float4 Resolve(Varyings input) : SV_Target
    {
        return ResolveAt(input.texcoord, input.positionCS.xy);
    }

    // Hidden/PostProcessing/Uber, DISTORTION_VECTORS_ON + MHY_BLOOM.
    // Bloom and the camera image use the same displaced sample coordinates.
    float2 SceneDistortionUV(float2 uv)
    {
        float3 encoded = SAMPLE_TEXTURE2D_X(_DistortionVectorsTexture, sampler_LinearClamp, uv).rgb;
        float2 shift = encoded.rg - 0.498;
        shift.x *= _BlitTexture_TexelSize.x * _BlitTexture_TexelSize.w;
        return uv + shift * 0.2 * (encoded.b <= 0.003);
    }

    float4 ResolveDistorted(Varyings input) : SV_Target
    {
        return ResolveAt(SceneDistortionUV(input.texcoord), input.positionCS.xy);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Blend Off Cull Off
        Pass
        {
            Name "Downsample"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Downsample
            ENDHLSL
        }
        Pass
        {
            Name "Prefilter"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Prefilter
            ENDHLSL
        }
        Pass
        {
            Name "Blur0"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Blur0
            ENDHLSL
        }
        Pass
        {
            Name "Blur1"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Blur1
            ENDHLSL
        }
        Pass
        {
            Name "Blur2"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Blur2
            ENDHLSL
        }
        Pass
        {
            Name "Blur3"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Blur3
            ENDHLSL
        }
        Pass
        {
            Name "Compose"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Compose
            ENDHLSL
        }
        Pass
        {
            Name "Resolve"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Resolve
            ENDHLSL
        }
        Pass
        {
            Name "ResolveDistorted"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ResolveDistorted
            ENDHLSL
        }
    }
}
