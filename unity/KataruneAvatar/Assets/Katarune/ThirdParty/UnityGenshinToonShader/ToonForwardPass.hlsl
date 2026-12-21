#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

struct Attributes
{
    float4 positionOS   : POSITION;
    float3 normalOS     : NORMAL;
    float4 tangentOS    : TANGENT;
    float4 color        : COLOR;
    float2 uv           : TEXCOORD0;
    float2 backUV       : TEXCOORD1;
};

struct Varyings
{
    float2 uv           : TEXCOORD0;
    float2 backUV       : TEXCOORD1;
    float3 positionWS   : TEXCOORD2;
    half3 tangentWS     : TEXCOORD3;
    half3 bitangentWS   : TEXCOORD4;
    half3 normalWS      : TEXCOORD5;
    float4 positionNDC  : TEXCOORD6;
    half4 color         : COLOR;
    float4 positionCS   : SV_POSITION;
};

half GetShadow(Varyings input, half3 lightDirection, half aoFactor)
{
    half NDotL = dot(input.normalWS, lightDirection);
    half halfLambert = 0.5 * NDotL + 0.5;
    half shadow = saturate(2.0 * halfLambert * aoFactor);
    return lerp(shadow, 1.0, step(0.9, aoFactor));
}

half GetFaceShadow(Varyings input, half3 lightDirection)
{
    half3 F = SafeNormalize(half3(_FaceDirection.x, 0.0, _FaceDirection.z));
    half3 L = SafeNormalize(half3(lightDirection.x, 0.0, lightDirection.z));
    half FDotL = dot(F, L);
    half FCrossL = cross(F, L).y;

    half2 shadowUV = input.uv;
    shadowUV.x = lerp(shadowUV.x, 1.0 - shadowUV.x, step(0.0, FCrossL));
    half faceShadowMap = SAMPLE_TEXTURE2D(_FaceLightMap, sampler_FaceLightMap, shadowUV).r;
    half faceShadow = step(-0.5 * FDotL + 0.5 + _FaceShadowOffset, faceShadowMap);

    half faceMask = SAMPLE_TEXTURE2D(_FaceShadow, sampler_FaceShadow, input.uv).a;
    half maskedFaceShadow = lerp(faceShadow, 1.0, faceMask);

    return maskedFaceShadow;
}

half3 GetShadowColor(half shadow, half material, half day)
{
    int index = 4;
    index = lerp(index, 1, step(0.2, material));
    index = lerp(index, 2, step(0.4, material));
    index = lerp(index, 0, step(0.6, material));
    index = lerp(index, 3, step(0.8, material));

    half rangeMin = 0.5 + _ShadowOffset - _ShadowSmoothness;
    half rangeMax = 0.5 + _ShadowOffset;
    half2 rampUV = half2(smoothstep(rangeMin, rangeMax, shadow), index / 10.0 + 0.5 * day + 0.05);
    half3 shadowRamp = SAMPLE_TEXTURE2D_LOD(_ShadowRamp, sampler_ShadowRamp, rampUV, 0).rgb;

    half3 shadowColor = shadowRamp * lerp(_ShadowColor.rgb, 1.0, smoothstep(0.9, 1.0, rampUV.x));
    shadowColor = lerp(shadowColor, 1.0, step(rangeMax, shadow));

    return shadowColor;
}

half3 GetSpecular(Varyings input, half3 lightDirection, half3 albedo, half3 lightMap)
{
    half3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
    half3 H = SafeNormalize(lightDirection + V);
    half NDotH = dot(input.normalWS, H);
    half blinnPhong = pow(saturate(NDotH), _SpecularSmoothness);

    half3 normalVS = TransformWorldToViewNormal(input.normalWS, true);
    half2 matcapUV = 0.5 * normalVS.xy + 0.5;
    half3 metalMap = SAMPLE_TEXTURE2D(_MetalMap, sampler_MetalMap, matcapUV).rgb;

    half3 nonMetallic = step(1.1, lightMap.b + blinnPhong) * lightMap.r * _NonmetallicIntensity;
    // A missing ramp samples white, keeping the existing Blinn-Phong lobe.
    half ramp = SAMPLE_TEXTURE2D_LOD(_SpecularRamp, sampler_SpecularRamp, float2(blinnPhong, .5), 0).r;
    if (_KazeBaseline)
    {
        // The sample imports MetalMap as sRGB. The shared atlas is linear
        // for scene lighting, so decode it here only for the reference path.
        metalMap = SRGBToLinear(metalMap);
        ramp = 1.0;
    }
    half3 metallic = blinnPhong * ramp * lightMap.b * albedo * metalMap * _MetallicIntensity;
    half3 specular = lerp(nonMetallic, metallic, step(0.9, lightMap.r));

    return specular;
}

half GetRim(Varyings input)
{
    half3 normalVS = TransformWorldToViewNormal(input.normalWS, true);
    float2 uv = input.positionNDC.xy / input.positionNDC.w;
    float2 offset = float2(_RimOffset * normalVS.x / _ScreenParams.x, 0.0);

    float depth = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
    float offsetDepth = LinearEyeDepth(SampleSceneDepth(uv + offset), _ZBufferParams);
    half rim = smoothstep(0.0, _RimThreshold, offsetDepth - depth) * _RimIntensity;

    half3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
    half NDotV = dot(input.normalWS, V);
    half fresnel = pow(saturate(1.0 - NDotV), 5.0);

    return rim * fresnel;
}

Varyings ForwardPassVertex(Attributes input)
{
    VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
    VertexNormalInputs normalInput = GetVertexNormalInputs(input.normalOS, input.tangentOS);

    Varyings output = (Varyings)0;
    output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
    output.backUV = TRANSFORM_TEX(input.backUV, _BaseMap);
    output.positionWS = vertexInput.positionWS;
    output.tangentWS = normalInput.tangentWS;
    output.bitangentWS = normalInput.bitangentWS;
    output.normalWS = normalInput.normalWS;
    output.color = input.color;
    output.positionNDC = vertexInput.positionNDC;
    output.positionCS = vertexInput.positionCS;

    output.positionCS.xy += _ScreenOffset.xy * output.positionCS.w;

    return output;
}

#if _LAYERED_PUPIL
TEXTURE2D(_PupilGear);
TEXTURE2D(_PupilCore);
TEXTURE2D(_PupilReflection);
TEXTURE2D(_PupilRamp);
TEXTURE2D(_EyeHighlight);
TEXTURE2D(_PupilMatcap);
TEXTURE2D(_PupilPackedRamp);

// The two bands of the iris ramp run in opposite directions. Their colors
// modulate the pattern and the reflection before the layers are composited.
half3 IrisOverlay(half3 band, half3 layer)
{
    return lerp(2 * band * layer, 1 - 2 * (1 - band) * (1 - layer), step(0.5h, band));
}

half3 LayeredPupil(float2 uv, half3 iris, half3 normalWS)
{
    half4 pattern = SAMPLE_TEXTURE2D(_PupilGear, sampler_BaseMap, uv);
    half4 core = SAMPLE_TEXTURE2D(_PupilCore, sampler_BaseMap, uv);
    half4 reflection = SAMPLE_TEXTURE2D(_PupilReflection, sampler_BaseMap, uv);
    half3 gearRamp = SAMPLE_TEXTURE2D_LOD(_PupilRamp, sampler_BaseMap, float2(1 - uv.y, 0.875), 0).rgb;
    half3 reflectionRamp = SAMPLE_TEXTURE2D_LOD(_PupilRamp, sampler_BaseMap, float2(uv.y, 0.625), 0).rgb;
    iris = lerp(iris, IrisOverlay(reflectionRamp, reflection.rgb), reflection.a);
    iris = lerp(iris, IrisOverlay(gearRamp, pattern.rgb), pattern.a);
    iris = lerp(iris, core.rgb, core.a);

    // The supplied FBX has no separate highlight material. Project its red
    // mask in pupil space so the glints move with the iris and respect eyelids.
    float2 maskUV = (uv - 0.5) * float2(1.25, 1.08) + float2(0.54, 0.51);
    half mask = SAMPLE_TEXTURE2D(_EyeHighlight, sampler_BaseMap, maskUV).r;
    // The eye mesh is nearly flat. Offset its curved reflection mask with
    // view-space tilt, using the only populated row pair of the packed ramp.
    half2 tilt = TransformWorldToViewNormal(normalWS, true).xy;
    half4 lens = SAMPLE_TEXTURE2D(_PupilMatcap, sampler_BaseMap, saturate(uv + .5h * tilt));
    half intensity = max(mask, lens.r * lens.a);
    half3 tint = SAMPLE_TEXTURE2D_LOD(_PupilPackedRamp, sampler_BaseMap, float2(intensity, .875), 0).rgb;
    return lerp(iris, 1.0h, intensity * tint);
}
#endif

half3 CharacterLight(Light source)
{
#if defined(_LIGHT_LAYERS)
    if (!IsMatchingLightLayer(source.layerMask, GetMeshRenderingLayer())) return 0;
#endif
    return source.color * (source.distanceAttenuation * source.shadowAttenuation);
}

// Local lights tint the existing material band. Keep a single shadow edge on
// the face instead of projecting separate nose shadows for every room lamp.
half3 CharacterFill(Light source, half3 normalWS)
{
    half facing = saturate(dot(normalWS, source.direction) * .5h + .5h);
    return CharacterLight(source) * facing;
}

half3 RoomFill(Varyings input, half3 normalWS)
{
    half3 fill = 0;
#if defined(_ADDITIONAL_LIGHTS)
    const half4 whiteMask = 1;
    InputData inputData = (InputData)0;
    inputData.positionWS = input.positionWS;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
#if USE_CLUSTER_LIGHT_LOOP
    UNITY_LOOP for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++lightIndex)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
        fill += CharacterFill(GetAdditionalLight(lightIndex, input.positionWS, whiteMask), normalWS);
    }
#endif
    uint count = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(count)
        fill += CharacterFill(GetAdditionalLight(lightIndex, input.positionWS, whiteMask), normalWS);
    LIGHT_LOOP_END
#endif
    // Compress bright spot centres without changing the lamp hue.
    return fill / (1.0h + max(fill.r, max(fill.g, fill.b)));
}

half4 ForwardPassFragment(Varyings input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_TARGET
{
#if _DOUBLE_SIDED
    input.uv = lerp(input.uv, input.backUV, IS_FRONT_VFACE(facing, 0.0, 1.0));
#endif

    half4 baseMap = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
#if _LAYERED_PUPIL
    return half4(LayeredPupil(input.uv, baseMap.rgb, input.normalWS), 1.0);
#else
    half3 albedo = baseMap.rgb * _BaseColor.rgb;
    half alpha = baseMap.a;
#if _ALPHATEST_ON
    clip(alpha - _Cutoff);
#endif

#if _IS_FACE
    albedo = lerp(albedo, _FaceBlushColor.rgb, _FaceBlushStrength * alpha);
#endif

#if _NORMAL_MAP
    half3x3 tangentToWorld = half3x3(input.tangentWS, input.bitangentWS, input.normalWS);
    half4 normalMap = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv);
    // These masks store tangent X/Y in RG. B and A contain other data.
    half2 xy = normalMap.rg * 2.0h - 1.0h;
    half3 normalTS = half3(xy, sqrt(saturate(1.0h - dot(xy, xy))));
    half3 normalWS = TransformTangentToWorld(normalTS, tangentToWorld, true);
    input.normalWS = normalWS;
#endif

    Light mainLight = GetMainLight();
    input.normalWS = NormalizeNormalPerPixel(input.normalWS);
    half3 lightDirection = SafeNormalize(mainLight.direction * _LightDirectionMultiplier.xyz);

    half4 lightMap = SAMPLE_TEXTURE2D(_LightMap, sampler_LightMap, input.uv);
    half material = lerp(lightMap.a, _CustomMaterialType, _UseCustomMaterialType);
#if _IS_FACE
        half shadow = GetFaceShadow(input, lightDirection);
#else
        half aoFactor = lightMap.g * input.color.r;
        half shadow = GetShadow(input, lightDirection, aoFactor);
#endif
    half3 shadowColor = GetShadowColor(shadow, material, _IsDay);

    half3 specular = 0.0;
#if _SPECULAR
    specular = GetSpecular(input, lightDirection, albedo, lightMap.rgb);
#endif

    half3 emission = 0.0;
#if _EMISSION
    emission = albedo * _EmissionIntensity * alpha;
#endif

    half3 rim = 0.0;
#if _RIM
    rim = albedo * GetRim(input);
#endif

    // In the sample only the direction drives shading. Let the camera
    // process the linear highlights together with the rest of the image.
    if (_KazeBaseline)
        return half4(albedo * shadowColor + specular + rim + albedo * alpha * _KazeEmission, 1.0);

    float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
    half3 key = CharacterLight(GetMainLight(shadowCoord, input.positionWS, half4(1, 1, 1, 1)));
#if _IS_FACE
    half3 fillNormal = SafeNormalize(_FaceDirection.xyz);
#else
    half3 fillNormal = input.normalWS;
#endif
    half3 ambient = SampleSH(fillNormal);
    half3 local = RoomFill(input, fillNormal);
    half3 finalColor = albedo * shadowColor * (ambient + key + local)
        + specular * key + rim * (key + local) + emission;
    // The world camera applies exposure and tonemapping to the complete frame.
    if (_KataruneStudyHDR) return half4(finalColor, 1.0);
    // kaze-mio/UnityGenshinPostProcessing, MIT (see LICENSE.txt). Apply
    // only the exposure and tone curve here, before writing the SDR target.
    // This leaves desktop alpha, background pixels and VRM untouched.
    // Reference key intensity 1.0, runtime sun 0.7. Compensate at the
    // character pass so real light attenuation and color differences remain.
    half3 hdr = max(0, finalColor) * (1.05h / .7h);
    half3 mapped = hdr * (1.36h * hdr + .047h) / (hdr * (.93h * hdr + .56h) + .14h);
    return half4(saturate(mapped), 1.0);
#endif
}
