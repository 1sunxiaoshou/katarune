#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "ToonDissolve.hlsl"

#if !defined(CHARACTER_VEIL_SHADOW)
#include "ToonSurface.hlsl"
#include "CharacterShining.hlsl"
#endif

#if !defined(CHARACTER_TRANSPARENT)
#include "CharacterEdges.hlsl"
TEXTURE2D(_CameraMaterialIDTexture);
float4 _CharacterHeadCenterWorldPosition, _CharacterHeadCenterXDirWS, _CharacterFaceWorldDirection;

// Both programs evaluate the camera angle in the animated head's frame.
// The face and the pixels behind the eye opening use different distance ramps.
float2 VeilOpacity(float3 eye, float3 up, float3 forward, float3 side)
{
    float dist = length(eye) * saturate(1 + (rcp(abs(UNITY_MATRIX_P._m11)) - 0.41421356) * _CameraFOVSlopeScale);
    float angle = 1;
    if (_EnableCameraDirFade > 0)
    {
        float3 dir = SafeNormalize(float3(dot(forward, eye), dot(up, eye), dot(side, eye)));
        float facing = smoothstep(_CameraDirFadeHorizontalMin, _CameraDirFadeHorizontalMax, dir.x);
        angle = lerp(lerp(_CameraDirFadeAlphaMin, _CameraDirFadeAlphaMax, facing), 1,
            smoothstep(0, 0.3, abs(dir.y)));
    }

    float opacity = _TransparentAlpha;
    if (_EnableTransAlphaDistFade > 0.5)
    {
        float t = saturate((dist - _TransparentAlphaDistanceMin) /
            (_TransparentAlphaDistanceMax - _TransparentAlphaDistanceMin));
        opacity = lerp(_TransparentAlphaDistanceAlphaMin, _TransparentAlphaDistanceAlphaMax, t);
    }
    #if defined(CHARACTER_VEIL_SHADOW)
    return angle * opacity;
    #else
    float eyeAlpha = _EyeTransAlpha;
    if (_EnableEyeTransDistFade > 0.5)
    {
        float t = saturate((dist - _EyeTransDistanceMin) / (_EyeTransDistanceMax - _EyeTransDistanceMin));
        eyeAlpha = lerp(_EyeTransDistanceAlphaMin, _EyeTransDistanceAlphaMax, t);
    }
    return angle * float2(opacity, eyeAlpha);
    #endif
}

#if defined(CHARACTER_VEIL_SHADOW)
float4 VeilProjection(float3 world, float3 eye, float3 up, float3 forward, float3 side, float3 light)
{
    float3 p = world - _CharacterHeadCenterWorldPosition.xyz;
    float3 local = forward * dot(forward, p) + up * dot(up, p) + side * (dot(side, p) * _HairShadowExtrusion);
    float3 view = TransformWorldToView(_CharacterHeadCenterWorldPosition.xyz + local);
    float vertical = saturate(dot(up, SafeNormalize(eye)) * _HairShadowVerticalRemap.z - _HairShadowVerticalRemap.w);
    view.x -= 0.0045 * (_HairShadowStencilShift.x + TransformWorldToViewDir(light, true).x * _HairShadowLightShift);
    view.y -= 0.0075 * (1 + _HairShadowStencilShift.y) * (1 - vertical);
    return mul(UNITY_MATRIX_P, float4(view, 1));
}
#endif

uint VisibleMaterialID(float2 pixel)
{
    return (uint)(LOAD_TEXTURE2D(_CameraMaterialIDTexture, int2(pixel)).r * 255 + 0.5);
}
#endif

struct TransparentAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv0 : TEXCOORD0;
    float2 uv1 : TEXCOORD1;
    float2 uv2 : TEXCOORD2;
    float4 color : COLOR;
};

struct TransparentSurface
{
    float4 positionCS : SV_POSITION;
    float4 uv : TEXCOORD0;
    float4 normalLight : TEXCOORD1;
    float3 positionWS : TEXCOORD2;
    float3 view : TEXCOORD3;
    float4 rawUV : TEXCOORD4;
    float2 uv2 : TEXCOORD5;
    float2 opacity : TEXCOORD6;
};

TransparentSurface TransparentVertex(TransparentAttributes v)
{
    TransparentSurface o;
    o.rawUV = float4(v.uv0, v.uv1);
    o.uv2 = v.uv2;
    o.uv = o.rawUV * _MainTex_ST.xyxy + _MainTex_ST.zwzw;
    o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    o.view = SafeNormalize(_WorldSpaceCameraPos - o.positionWS);
    float3 light = GetMainLight().direction;
    float3 normal = TransformObjectToWorldNormal(v.normalOS);
    o.normalLight = float4(normal, 0.4975 * dot(normal, light) + 0.5);
    #if defined(CHARACTER_TRANSPARENT)
    o.opacity = float2(v.color.r, _TransparentAlpha);
    #else
    float3 eye = _WorldSpaceCameraPos - _CharacterHeadCenterWorldPosition.xyz;
    float3 up = -_CharacterHeadCenterXDirWS.xyz;
    float3 forward = _CharacterFaceWorldDirection.xyz;
    float3 side = cross(up, forward);
    o.opacity = VeilOpacity(eye, up, forward, side);
    #if defined(CHARACTER_VEIL_SHADOW)
    o.positionCS = VeilProjection(o.positionWS, eye, up, forward, side, light);
    #endif
    #endif
    return o;
}

void TransparentDither(float2 pixel)
{
    if (_UsingDitherAlpha != 0 && _DitherAlpha < 0.95)
        ApplyDitherAlpha(pixel, _DitherAlpha);
}

float3 TransparentShadowTint()
{
    return _UseCoolShadowColorOrTex != 0
        ? lerp(_CoolShadowMultColor.rgb, _FirstShadowMultColor.rgb, _ES_CharacterColorTone)
        : _FirstShadowMultColor.rgb;
}

#if !defined(CHARACTER_VEIL_SHADOW)
float4 TransparentDepth(TransparentSurface i) : SV_Target
{
    TransparentDither(i.positionCS.xy);
    float a = SAMPLE_TEXTURE2D_BIAS(_MainTex, sampler_MainTex, i.uv.xy, _TextureBiasWhenDithering - 1).a;
    clip(a - 0.001);
    return float4(i.positionCS.z, 0, 0, 0);
}

float4 ShadeTransparent(TransparentSurface i, bool front, float3 light, out float peak)
{
    float2 uv = i.uv.xy;
    float3 N = i.normalLight.xyz;
    float3 V = SafeNormalize(_WorldSpaceCameraPos - i.positionWS);
    float halfLight = i.normalLight.w;
    float bias = _TextureBiasWhenDithering - 1;
    float4 packed = 0;
    bool fixedNormal = false;
    #if defined(CHARACTER_TRANSPARENT)
    if (!front)
    {
        N = -N;
        if (_UseBackFaceUV2 != 0) uv = i.uv.zw;
    }
    fixedNormal = _DummyFixedForNormal != 0;
    #endif
    #if defined(BUMP_TEXTURELINE_MAP)
    packed = SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv);
    float3 local = DecodeNormal(packed.xy, fixedNormal);
    ToonBasis basis = ToonFrame(N, i.positionWS, uv);
    if (local.z <= 0.99) N = MapToWorld(basis, N, local);
    halfLight = 0.4975 * dot(N, light) + 0.5;
    #endif

    float4 main = SAMPLE_TEXTURE2D_BIAS(_MainTex, sampler_MainTex, uv, bias);
    if (_MainTexAlphaUse == 1)
    {
        float a = main.a;
        #if defined(CHARACTER_TRANSPARENT)
        if (!front && _UseBackFaceUV2 != 0 && _BackFaceAlphaClipWithUV1 != 0)
            a = SAMPLE_TEXTURE2D_BIAS(_MainTex, sampler_MainTex, i.uv.xy, bias).a;
        #endif
        clip(a - _MainTexAlphaCutoff);
    }
    clip(main.a - 0.001);
    // All three active materials leave the light map unbound. Its serialized
    // gray fallback still supplies AO, specular strength and threshold.
    float3 mask = SAMPLE_TEXTURE2D_BIAS(_LightMapTex, sampler_LightMapTex, uv, bias).rgb;
    float3 albedo = main.rgb * _Color.rgb;
    float level = ToonLightLevel(halfLight, mask.g, i.opacity.x, 1);
    float depth = ToonShadowDepth(level, float2(_ShadowTransitionRange, _ShadowTransitionSoftness));
    bool shaded = level < _LightArea;
    #if defined(CHARACTER_TRANSPARENT)
    shaded = shaded || (!front && _BackFaceLighting <= 0);
    #endif
    float3 tint = TransparentShadowTint();
    if (_UseShadowTransition != 0) tint = lerp(1, tint, depth);
    float3 color = albedo * (shaded ? tint : _ES_CharacterMainLightBrightness.xxx);

    float3 H = SafeNormalize(V + light);
    float spec = pow(max(0.0001, dot(N, H)), _Shininess);
    if (spec > 1 - mask.b)
        color += _SpecularColor.rgb * _SpecMulti * mask.r * lerp(1, albedo, _SpecOpacity) * _ES_CharacterMainLightBrightness;

    float3 shine = 0;
    #if defined(ENABLE_CHARACTER_SHINING_ON)
    #if defined(CHARACTER_TRANSPARENT_VEIL)
    packed.b = main.a > 0.9 ? 1 : 0;
    #endif
    shine = CharacterShining(uv, packed, i.positionWS);
    color += shine;
    #endif
    if (_MainTexAlphaUse == 2 && main.a > 0.01)
    {
        float3 emission = albedo * _EmissionColor_MHY.rgb * _EmissionScaler * _EmissionColor_MHY1.rgb * _EmissionScaler1;
        color = lerp(color, emission, main.a);
    }
    #if defined(CHARACTER_TRANSPARENT) && defined(ENABLE_FRESNEL_ON)
    float fresnel = saturate(pow(max(0.0001, 1 - abs(dot(i.view, N))), _FresnelPower) * _FresnelScale);
    if (_FresnelInvert != 0) fresnel = 1 - fresnel;
    color = lerp(color, _FresnelColorAdditive != 0 ? color + _FresnelColor.rgb : color * _FresnelColor.rgb, fresnel);
    #endif
    float rim = pow(max(0.0001, 1 - saturate(dot(V, N))), _HitColorFresnelPower);
    color += rim * max(_ElementRimColor.rgb, _HitColor.rgb) * _HitColorScaler;
    peak = max(1, max(color.r, max(color.g, color.b)));
    color /= peak;
    if (_EnableEmissionBloom > 0)
    {
        color *= _EmissionBloomColor.rgb;
        peak = _EmissionBloomScale;
    }
    else peak += max(shine.r, max(shine.g, shine.b));
    color = lerp(color, dot(color, float3(0.039682, 0.458022, 0.006097)), _DesaturateScale);

    float alpha = i.opacity.y;
    #if defined(CHARACTER_TRANSPARENT_VEIL)
    uint id = VisibleMaterialID(i.positionCS.xy);
    // Only the eye-mask pass writes 21. The pupil's ordinary material ID is 4.
    if (id != 21) alpha = i.opacity.x;
    #endif
    return float4(color, main.a * alpha);
}
#endif

float4 TransparentFragment(TransparentSurface i, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
{
    TransparentDither(i.positionCS.xy);
    #if defined(CHARACTER_VEIL_SHADOW)
    if (_MainTexAlphaUse > 0)
    {
        float a = SAMPLE_TEXTURE2D_BIAS(_MainTex, sampler_MainTex, i.uv.xy, _TextureBiasWhenDithering - 1).a;
        clip(a - _MainTexAlphaCutoff);
    }
    if (VisibleMaterialID(i.positionCS.xy) != 22) discard;
    float4 result = float4(lerp(1, TransparentShadowTint(), i.opacity.x), 1);
    #else
    bool front = true;
    #if defined(CHARACTER_TRANSPARENT)
    front = _DrawBackFace == 0 || IS_FRONT_VFACE(facing, true, false);
    #endif
    float peak;
    float4 result = ShadeTransparent(i, front, GetMainLight().direction, peak);
    #endif

    #if !defined(CHARACTER_TRANSPARENT)
    float4 edge = CharacterDirectionEdge(i.rawUV, i.uv2, i.positionWS, GetObjectToWorldMatrix()._m03_m13_m23, 0);
    result.rgb = lerp(result.rgb, edge.rgb, edge.a);
    edge = CharacterDissolveV2Edge(i.rawUV, i.rawUV.zw, 0);
    result.rgb = lerp(result.rgb, edge.rgb, edge.a);
    #endif
    #if !defined(CHARACTER_VEIL_SHADOW)
    result.rgb *= peak;
    #endif
    return result;
}
