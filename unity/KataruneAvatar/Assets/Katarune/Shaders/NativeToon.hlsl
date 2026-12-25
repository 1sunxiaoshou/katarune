#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
TEXTURE2D(_LightMapTex); SAMPLER(sampler_LightMapTex);
TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
TEXTURE2D(_PackedShadowRampTex); SAMPLER(sampler_PackedShadowRampTex);
TEXTURE2D(_MTMap); SAMPLER(sampler_MTMap);
TEXTURE2D(_MTSpecularRamp); SAMPLER(sampler_MTSpecularRamp);

float _KataruneStudyHDR;
CBUFFER_START(UnityPerMaterial)
    float _EnableCubeMap, _CubeMapBrightness;
    float _MainTexAlphaCutoff, _OutLineZOffset, _DrawBackFace, _EnableMatCap;
    float _MatCapIntensity, _MatCapSize, _UseCharacterShining, _UseCharacterShining_V2;
    float4 _ShiningColor, _ShiningColor_V2;
    float _PackedSparkles;
    float4 _SparkRotation, _SparkSaturation;
    float4 _SparkMinSize, _SparkMaxSize, _SparkThreshold, _SparkSoftness, _SparkStrength;
    float4 _SparkGrid0, _SparkGrid1, _SparkGrid2, _SparkGrid3;
    float4 _SparkTint0, _SparkTint1, _SparkTint2, _SparkTint3;
    float4 _SparkMask0, _SparkMask1, _SparkMask2, _SparkMask3;
    float _ShiningIntensity, _ShiningDensity, _ShiningSize, _ShiningTiling;
    float _ShiningIntensity_V2, _ShiningDensity_V2, _ShiningSize_V2, _ShiningTiling_V2;
    float _ShiningCustomIDMaskChannel_V2, _ShiningUVSwitch_V2, _UseShiningVColorMask_V2, _ShiningVColorMaskChannel_V2;
    float4 _AnisoSilkThreadMapST, _AnisoSilkSpecularColor;
    float _AnisoSilkUseThreadMapMask, _AnisoSilkMaskChannel, _AnisoSilkThreadUVSelect, _AnisoSilkAnisotropy;
    float _AnisoSilkSmoothnessMin, _AnisoSilkSmoothnessMax, _AnisoSilkSpecularIntensity, _AnisoSilkSpecularFinalIntensity;
    float4 _EmissionColor_MHY;
    float4 _Color;
    float4 _OutlineColor;
    float4 _SpecularColor;
    float4 _Color2;
    float4 _OutlineColor2;
    float4 _SpecularColor2;
    float4 _Color3;
    float4 _OutlineColor3;
    float4 _SpecularColor3;
    float4 _Color4;
    float4 _OutlineColor4;
    float4 _SpecularColor4;
    float4 _Color5;
    float4 _OutlineColor5;
    float4 _SpecularColor5;
    float4 _MTSharpLayerColor;
    float4 _MTMapLightColor;
    float4 _MTMapDarkColor;
    float4 _MTShadowMultiColor;
    float4 _FirstShadowMultColor;
    float4 _CoolShadowMultColor;
    float4 _CoolShadowMultColor2;
    float4 _CoolShadowMultColor3;
    float _ES_CharacterColorTone;
    float _ES_CharacterMainLightBrightness;
    float4 _FaceBlushColor;
    float4 _FaceDirection;
    float4 _HeadRight;
    float4 _FirstShadowMultColor2;
    float4 _FirstShadowMultColor3;
    float4 _SdfThresholdClamp;
    float4 _StockingsSpecularColor;
    float4 _StockingsSpecularDetailColor;
    float4 _StockingsLightColor;
    float4 _StockingsLightDarkColor;
    float4 _StockingsShadowColor;
    float4 _StockingsDetailPattenColor;
    float _CullMode, _UseBackFaceUV2, _BumpScale, _UseLightMapColorAO;
    float _UseVertexColorAO, _LightArea, _ShadowRampWidth, _BackFaceLighting;
    float _MainTexAlphaUse, _EmissionScaler, _OutlineWidth, _OutLineIntensity;
    float _SpecMulti, _Shininess, _SpecOpacity, _UseMaterial2;
    float _SpecMulti2, _Shininess2, _SpecOpacity2, _UseMaterial3;
    float _SpecMulti3, _Shininess3, _SpecOpacity3, _UseMaterial4;
    float _SpecMulti4, _Shininess4, _SpecOpacity4, _UseMaterial5;
    float _SpecMulti5, _Shininess5, _SpecOpacity5, _SpecualrInShaow;
    float _MetalMaterial, _MTMapBrightness, _MTMapTileScale, _MTShininess;
    float _MTSpecularScale, _MTSpecularAttenInShadow, _MTSharpLayerOffset, _FaceBlushStrength;
    float _FaceSdfShadowSharpness, _OutLineIntensity2, _OutLineIntensity3, _OutLineIntensity4;
    float _OutLineIntensity5, _NewFaceShadowOffset, _UseCharacterStockings, _StockingsDetailScale;
    float _StockingsDetailTilingNear, _StockingsDetailPattenTiling, _StockingsDetailPattenScale, _StockingsSpecularShift;
    float _StockingsSpecularRange, _StockingsSpecularSharpe, _StockingsSpecularScale, _StockingsSpecularDetailRange;
    float _StockingsSpecularDetailSharpe, _StockingsSpecularDetailScale, _StockingsLightScale, _StockingsLightScaleInShadow;
CBUFFER_END

struct Attributes
{
    float3 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float4 color : COLOR;
    float2 uv : TEXCOORD0;
    float2 backUV : TEXCOORD1;
    float2 fabricUV : TEXCOORD2;
    float3 weldedNormal : TEXCOORD7;
};

struct Surface
{
    float4 positionCS : SV_POSITION;
    float4 uv : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    float3 normalWS : TEXCOORD2;
    float4 vertexColor : TEXCOORD3;
    float2 fabricUV : TEXCOORD4;
};

Surface SurfaceVertex(Attributes input)
{
    Surface o;
    o.positionWS = TransformObjectToWorld(input.positionOS);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    o.normalWS = TransformObjectToWorldNormal(input.normalOS);
    o.uv = float4(input.uv, input.backUV);
    o.vertexColor = input.color;
    o.fabricUV = input.fabricUV;
    return o;
}

// The mask codes are permuted. An enabled region selects the same row for tint, gloss and ink.
int Region(float mask)
{
    if (mask >= 0.8) return _UseMaterial2 > 0.5 ? 2 : 1;
    if (mask >= 0.6) return _UseMaterial5 > 0.5 ? 5 : 1;
    if (mask >= 0.4) return _UseMaterial3 > 0.5 ? 3 : 1;
    if (mask >= 0.2) return _UseMaterial4 > 0.5 ? 4 : 1;
    return 1;
}

struct Finish
{
    float3 tint;
    float3 ink;
    float inkMix;
    float3 highlight;
    float gloss;
    float albedoMix;
};

Finish SelectFinish(int id)
{
    Finish material;
    if (id == 2)
    {
        material.tint = _Color2.rgb;
        material.ink = _OutlineColor2.rgb;
        material.inkMix = _OutLineIntensity2;
        material.highlight = _SpecularColor2.rgb * _SpecMulti2;
        material.gloss = _Shininess2;
        material.albedoMix = _SpecOpacity2;
    }
    else if (id == 3)
    {
        material.tint = _Color3.rgb;
        material.ink = _OutlineColor3.rgb;
        material.inkMix = _OutLineIntensity3;
        material.highlight = _SpecularColor3.rgb * _SpecMulti3;
        material.gloss = _Shininess3;
        material.albedoMix = _SpecOpacity3;
    }
    else if (id == 4)
    {
        material.tint = _Color4.rgb;
        material.ink = _OutlineColor4.rgb;
        material.inkMix = _OutLineIntensity4;
        material.highlight = _SpecularColor4.rgb * _SpecMulti4;
        material.gloss = _Shininess4;
        material.albedoMix = _SpecOpacity4;
    }
    else if (id == 5)
    {
        material.tint = _Color5.rgb;
        material.ink = _OutlineColor5.rgb;
        material.inkMix = _OutLineIntensity5;
        material.highlight = _SpecularColor5.rgb * _SpecMulti5;
        material.gloss = _Shininess5;
        material.albedoMix = _SpecOpacity5;
    }
    else
    {
        material.tint = _Color.rgb;
        material.ink = _OutlineColor.rgb;
        material.inkMix = _OutLineIntensity;
        material.highlight = _SpecularColor.rgb * _SpecMulti;
        material.gloss = _Shininess;
        material.albedoMix = _SpecOpacity;
    }
    return material;
}

// Build a cotangent frame from the actual UV set, including the reverse side of cloth.
float3 DetailNormal(float3 N, float3 position, float2 uv, float2 weave)
{
    float3 perU = cross(ddy(position), N);
    float3 perV = cross(N, ddx(position));
    float3 T = perU * ddx(uv.x) + perV * ddy(uv.x);
    float3 B = perU * ddx(uv.y) + perV * ddy(uv.y);
    float norm = rsqrt(max(1e-18, max(dot(T, T), dot(B, B))));
    float2 xy = (SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv).rg * 2 - 1) * _BumpScale;
    xy += weave;
    return SafeNormalize(N * sqrt(max(0.001, 1 - dot(xy, xy))) + (T * xy.x + B * xy.y) * norm);
}

float ShadowDepth(float nl, float mask, float vertexAO, bool front)
{
    float ao = (mask - 0.5) * _UseLightMapColorAO;
    ao = (0.5 + 2 * ao * abs(ao)) * lerp(1, vertexAO, _UseVertexColorAO);
    float light = (0.5 + 0.4975 * nl + ao) * 0.5;
    light = ao < 0.05 ? 0 : (ao > 0.95 ? 1 : light);
    if (!front && _BackFaceLighting == 0) return 1;
    return saturate((_LightArea - light) / max(0.001, _LightArea * _ShadowRampWidth));
}

float3 ShadeCloth(float3 base, float3 N, float3 H, float3 mask, int id, Finish finish, float depth)
{
    float2 uv = float2(1 - depth, 0.95 - 0.1 * (id - 1));
    float3 ramp = SAMPLE_TEXTURE2D_LOD(_PackedShadowRampTex, sampler_PackedShadowRampTex, uv, 0).rgb;
    // The two halves each contain five material rows, ordered from top to bottom.
    float3 cool = SAMPLE_TEXTURE2D_LOD(_PackedShadowRampTex, sampler_PackedShadowRampTex, uv - float2(0, 0.5), 0).rgb;
    ramp = lerp(cool, ramp, saturate(_ES_CharacterColorTone));
    float3 shade = lerp(1, ramp, smoothstep(0, 0.08, depth));
    float ndh = saturate(dot(N, H));
    float highlight = pow(ndh, max(0.1, finish.gloss)) + mask.b - 1;
    float edge = max(0.002, 0.55 * fwidth(highlight));
    float spec = smoothstep(-edge, edge, highlight) * mask.r;
    spec *= lerp(1, _SpecualrInShaow, smoothstep(0, 0.12, depth));
    return base * shade + spec * finish.highlight * lerp(1, base, finish.albedoMix);
}

float3 ShadeMetal(float3 base, float3 N, float3 H, float mask, float depth)
{
    float2 uv = TransformWorldToViewNormal(N).xy * float2(_MTMapTileScale, 1) * 0.5 + 0.5;
    float reflected = saturate(SAMPLE_TEXTURE2D(_MTMap, sampler_MTMap, uv).r * _MTMapBrightness);
    float3 tint = lerp(_MTMapDarkColor.rgb, _MTMapLightColor.rgb, reflected);
    float spec = saturate(pow(saturate(dot(N, H)), max(0.1, _MTShininess)) * _MTSpecularScale);
    float3 band = SAMPLE_TEXTURE2D_LOD(_MTSpecularRamp, sampler_MTSpecularRamp, float2(spec, 0.5), 0).rgb;
    float aa = max(fwidth(spec), 0.005);
    float glint = smoothstep(_MTSharpLayerOffset - aa, _MTSharpLayerOffset + aa, spec);
    float3 shine = lerp(band * mask, _MTSharpLayerColor.rgb, glint);
    return base * tint * lerp(1, _MTShadowMultiColor.rgb, depth) + shine * lerp(1, _MTSpecularAttenInShadow, depth);
}

void ClipAlbedo(float alpha)
{
    if (_MainTexAlphaUse == 1) clip(alpha - _MainTexAlphaCutoff);
}

float MaskChannel(float4 value, float channel)
{
    return value[clamp((int)channel, 0, 3)];
}

float2 DetailUV(Surface input, float2 uv, float index)
{
    if (index == 1) return input.uv.zw;
    if (index == 2) return input.fabricUV;
    return uv;
}

#if defined(_FACE_SDF) || defined(_FACE_LEGACY_MAP)
    #include "Modules/ToonFace.hlsl"
#else
    #if defined(_TOON_STOCKINGS)
        #include "Modules/ToonStockings.hlsl"
    #endif
    #if defined(_TOON_SHINING)
        #include "Modules/ToonShining.hlsl"
    #endif
    #if defined(_TOON_REFLECTION) || defined(_TOON_SILK)
        #include "Modules/ToonMatCap.hlsl"
    #endif
#endif

float4 SurfaceFragment(Surface input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
{
    bool front = IS_FRONT_VFACE(facing, true, false);
    float2 uv = !front && _UseBackFaceUV2 > 0.5 ? input.uv.zw : input.uv.xy;
    float4 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
    ClipAlbedo(albedo.a);
    float4 mask = SAMPLE_TEXTURE2D(_LightMapTex, sampler_LightMapTex, uv);
    Light key = GetMainLight();
    float3 L = SafeNormalize(key.direction);
    float3 N = SafeNormalize(front ? input.normalWS : -input.normalWS);
    float3 color;
    float3 emission = 0;
#if defined(_FACE_SDF) || defined(_FACE_LEGACY_MAP)
    color = ShadeFace(albedo, uv, L, mask.a);
    N = _FaceDirection.xyz;
#else
    int id = Region(mask.a);
    Finish finish = SelectFinish(id);
    float3 base = albedo.rgb * finish.tint;
    float2 weave = 0;
#if defined(_TOON_STOCKINGS)
    float pattern;
    bool fabric = StockingDetail(input, id, mask.b, weave, pattern);
#endif
    N = DetailNormal(N, input.positionWS, uv, weave);
    float depth = ShadowDepth(dot(N, L), mask.g, input.vertexColor.r, front);
    float3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
    float3 H = SafeNormalize(V + L);
    float3 cloth = ShadeCloth(base, N, H, mask.rgb, id, finish, depth);
    float3 metal = ShadeMetal(base, N, H, mask.b, depth);
    color = _MetalMaterial > 0.5 && mask.r > 0.9 ? metal : cloth;
#if defined(_TOON_STOCKINGS)
    if (fabric) color = Fabric(cloth, N, L, V, mask.rgb, depth, pattern);
#endif
#if defined(_TOON_REFLECTION)
    color += Reflections(base, N, V);
#endif
#if defined(_TOON_SILK)
    color += SilkHighlight(input, uv, N, H) * (1 - depth);
#endif
#if defined(_TOON_SHINING)
    color += Shining(input, uv, mask.rgb, N, H);
#endif
    if (_MainTexAlphaUse == 2)
    {
        float weight = albedo.a > 0.01 ? albedo.a : 0;
        emission = weight * base * _EmissionColor_MHY.rgb * _EmissionScaler;
        color *= 1 - weight;
    }
#endif
    float3 lit = color * (key.color * max(0, _ES_CharacterMainLightBrightness) + max(0, SampleSH(N))) + emission;
    if (_KataruneStudyHDR > 0.5) return float4(lit, 1);
    // Keep the original SDR comparison when the HDR resolve is absent.
    float3 excess = max(lit - 0.8, 0);
    return float4(min(lit, 0.8) + excess / (1 + 5 * excess), 1);
}

struct Contour
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
};

Contour ContourVertex(Attributes input)
{
    VertexNormalInputs basis = GetVertexNormalInputs(input.normalOS, input.tangentOS);
    float3 normal = basis.normalWS;
#if !defined(_FACE_SDF) && !defined(_FACE_LEGACY_MAP)
    // The existing character pack stores welded normals in tangent space on TEXCOORD7.
    float3 welded = input.weldedNormal * 2 - 1;
    if (abs(dot(welded, welded) - 1) < 0.08)
        normal = mul(welded, float3x3(basis.tangentWS, basis.bitangentWS, basis.normalWS));
#endif
    float2 direction = TransformWorldToViewNormal(normal, true).xy;
    direction *= rsqrt(max(0.04, dot(direction, direction)));
    float3 pos = TransformWorldToView(TransformObjectToWorld(input.positionOS));
    pos.z -= (_DrawBackFace > 0.5 ? 0.003 : 0.002) + _OutLineZOffset;
    Contour o;
    o.positionCS = TransformWViewToHClip(pos);
    float2 aspect = float2(_ScaledScreenParams.y / _ScaledScreenParams.x, sign(UNITY_MATRIX_P._m11));
    float zoom = sqrt(abs(UNITY_MATRIX_P._m11) / max(0.1, o.positionCS.w));
    float stroke = _OutlineWidth * input.color.a * 0.105 * clamp(zoom, 0.6, 1.8);
    o.positionCS.xy += direction * aspect * stroke * o.positionCS.w;
    o.uv = _UseBackFaceUV2 > 0.5 ? input.backUV : input.uv;
    return o;
}

float4 ContourFragment(Contour input) : SV_Target
{
    float mask = SAMPLE_TEXTURE2D(_LightMapTex, sampler_LightMapTex, input.uv).a;
    float4 texel = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
    ClipAlbedo(texel.a);
    float3 diffuse = texel.rgb;
    Finish material = SelectFinish(Region(mask));
    float3 ink = lerp(material.ink * material.tint, 0.2 * diffuse, material.inkMix);
    return float4(ink, 1);
}
