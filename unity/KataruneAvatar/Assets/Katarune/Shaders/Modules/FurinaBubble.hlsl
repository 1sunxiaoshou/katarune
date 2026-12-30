// The texture transforms are shader globals in Furina_Bubble, not
// serialized material switches. Vertex displacement samples raw UVs.
#define BUBBLE_UV_PARAMS(T) float T##_FlipU, T##_FlipV, T##_SwapUV, T##_ClampU, T##_ClampV
BUBBLE_UV_PARAMS(_BaseTex);
BUBBLE_UV_PARAMS(_NoiseTex);
BUBBLE_UV_PARAMS(_Screentex);
BUBBLE_UV_PARAMS(_MatcapTex);
BUBBLE_UV_PARAMS(_ColorMatcapTex);
BUBBLE_UV_PARAMS(_VerTex);
BUBBLE_UV_PARAMS(_Vertex_Mask);
BUBBLE_UV_PARAMS(_DissloveTex);
BUBBLE_UV_PARAMS(_DissloveGrandient);

#define BUBBLE_UV(T, uv) FinishParticleUV(uv, float2(T##_FlipU, T##_FlipV), T##_SwapUV, \
    float2(T##_ClampU, T##_ClampV), T##_TexelSize.xy)
#ifdef PARTICLE_MOTION
    #define BUBBLE_SAMPLE(T, uv) SAMPLE_TEXTURE2D(T, sampler##T, uv)
#else
    #define BUBBLE_SAMPLE(T, uv) SAMPLE_TEXTURE2D_BIAS(T, sampler##T, BUBBLE_UV(T, uv), _HalfResParticleSamplingMipBias)
#endif
#define BUBBLE_SCROLL(T) frac(float2(T##_Uspeed, T##_Vspeed) * _Time.y)

struct BubbleInput
{
    float3 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 color : COLOR;
    float2 uv : TEXCOORD0;
};

struct BubbleSurface
{
    float4 positionCS : SV_POSITION;
    float4 color : COLOR;
    float2 uv : TEXCOORD0;
    float4 screen : TEXCOORD1;
    float3 positionWS : TEXCOORD2;
    float3 normalWS : TEXCOORD3;
    float3 normalOS : TEXCOORD4;
    float fog : TEXCOORD5;
#ifdef PARTICLE_MOTION
    float4 currentCS : TEXCOORD6;
    float4 previousCS : TEXCOORD7;
#endif
};

float3 BubbleOffset(float3 direction, float4 height, float4 mask)
{
    float value = _Vertex_ChannelSwitch < 3 ? Channel(height, _Vertex_ChannelSwitch, 0) : 0;
    return (value * _VertexBrightness * direction) * Channel(mask, _VertexMask_ChannelSwitch, 0);
}

BubbleSurface BubbleVertex(BubbleInput v)
{
    BubbleSurface i = (BubbleSurface)0;
    float2 uv = TRANSFORM_TEX(v.uv, _VerTex) + BUBBLE_SCROLL(_Vertex);
    float4 height = SAMPLE_TEXTURE2D_LOD(_VerTex, sampler_VerTex, uv, 0);
    float4 mask = SAMPLE_TEXTURE2D_LOD(_Vertex_Mask, sampler_Vertex_Mask, TRANSFORM_TEX(v.uv, _Vertex_Mask), 0);
    float3 position = v.positionOS + BubbleOffset(v.normalOS, height, mask);
    i.positionWS = TransformObjectToWorld(PerspectivePosition(position));
    i.positionCS = TransformWorldToHClip(i.positionWS);
    i.screen = ComputeScreenPos(i.positionCS);
    i.positionCS.z -= _MHYZBias * i.positionCS.w;
    i.normalWS = TransformObjectToWorldNormal(v.normalOS);
    i.normalOS = v.normalOS;
    i.uv = v.uv;
    i.color = v.color;
    i.fog = ComputeFogFactor(i.positionCS.z);
#ifdef PARTICLE_MOTION
    i.currentCS = mul(_NonJitteredViewProjMatrix, float4(i.positionWS, 1));
    i.previousCS = mul(_PrevViewProjMatrix, mul(UNITY_PREV_MATRIX_M, float4(position, 1)));
#endif
    return i;
}

float3 BubbleColor(float4 texel, float channel)
{
    return channel == 0 ? texel.rgb : Channel(texel, channel - 1, 0);
}

float4 BubbleFragment(BubbleSurface i) : SV_Target
{
    ApplyDitherAlpha(i.positionCS.xy, _DitherAlpha);
    float4 vertex = lerp(1, i.color, _VetexAlpha_Enum);
    float4 texel = BUBBLE_SAMPLE(_BaseTex, TRANSFORM_TEX(i.uv, _BaseTex));
    float2 screen = i.screen.xy / i.screen.w;
    float2 noiseUV = screen * float2(_NoiseTex_Utile, _NoiseTex_Vtile) + BUBBLE_SCROLL(_Noisetex) + _Noise_Offset;
    float noise = Channel(BUBBLE_SAMPLE(_NoiseTex, noiseUV), _NoiseTex_ChannelSwich, 0);
    float4 gradientTexel = BUBBLE_SAMPLE(_DissloveGrandient, TRANSFORM_TEX(i.uv, _DissloveGrandient));
    float gradient = _DissloveGrandient_ChannelSwitch < 3 ?
        saturate(Channel(gradientTexel, _DissloveGrandient_ChannelSwitch, 0) * _DissloveGrandient_AlphaEdge) : 0;
    float2 dissolveUV = TRANSFORM_TEX(i.uv, _DissloveTex) + BUBBLE_SCROLL(_DissloveTex) +
        noise * _NoiseOnDissloveTex_Brightness;
    float dissolve = Channel(BUBBLE_SAMPLE(_DissloveTex, dissolveUV), _DissloveTex_ChannelSwitch, 0);
    float edge = gradient - (3 - 4 * vertex.a * _Color.a);
    float opacity = Channel(texel, _BaseTex_AlphaChannelSwitch, 0) * (_Color.a * _Alphaness);
    opacity *= saturate((dissolve + gradient + edge) * _AlphaEdge) * vertex.a;
    if (_SOFTPARTICLES)
        opacity *= ParticleDepthFade(ParticleDepthGap(i.positionCS, i.screen.w), _DepthFade, _DepthThresh);
    opacity = saturate(opacity * _DayColor.a);
#ifdef PARTICLE_MOTION
    clip(opacity - _MotionVectorsAlphaCutoff);
    return float4(CalcNdcMotionVectorFromCsPositions(i.currentCS, i.previousCS), 0, 1);
#else
    float2 screenUV = screen * float2(_Screentex_UTile, _Screentex_VTile) + BUBBLE_SCROLL(_Screentex) +
        noise * _NoiseOnScreentex_Brightness;
    float3 screenColor = BUBBLE_SAMPLE(_Screentex, screenUV).rgb;
    float3 view = SafeNormalize(_WorldSpaceCameraPos - i.positionWS);
    float rim = max(0.0001, 1 - saturate(dot(view, SafeNormalize(i.normalWS))));
    float weight = saturate(pow(rim, _ScreenColorLerp_FresenelPower) * _ScreenColorLerp_FresenelScale);
    float3 color = lerp(screenColor * _ScreenColor_Dark.rgb, screenColor * _ScreenColor_Light.rgb, weight);
    color += _Color.rgb * _Brightness * BubbleColor(texel, _BaseTex_ColorChannelSwitch);

    // The source deliberately combines an interpolated world normal
    // with an object-space offset sampled again at fragment resolution.
    float4 height = BUBBLE_SAMPLE(_VerTex, TRANSFORM_TEX(i.uv, _VerTex) + BUBBLE_SCROLL(_Vertex));
    float4 mask = BUBBLE_SAMPLE(_Vertex_Mask, TRANSFORM_TEX(i.uv, _Vertex_Mask));
    float3 normal = SafeNormalize(i.normalWS + BubbleOffset(i.normalOS, height, mask));
    float2 capUV = (TransformWorldToViewDir(normal, false).xy * _Matcap_Size + 1) * 0.5 +
        noise * _NoiseOnMatcap_Brightness;
    float3 cap = BubbleColor(BUBBLE_SAMPLE(_MatcapTex, capUV), _Matcap_ChannelSwitch);
    float2 colorUV = TRANSFORM_TEX(i.uv, _ColorMatcapTex) + BUBBLE_SCROLL(_ColorTex) + noise * _NoiseOnColorTex_Brightness;
    color += BUBBLE_SAMPLE(_ColorMatcapTex, colorUV).rgb * cap * _Matcap_Color.rgb;
    color += _MeshEmissionColor.rgb * texel.a;
    color *= vertex.rgb * _DayColor.rgb;
    color *= ParticleExposure();
    if (_EffectedByFog) color = MixFog(color, i.fog);
    return float4(color, opacity);
#endif
}
