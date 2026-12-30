// Character_Eye_Uber and Character_Eye_Uber_Crystal use two surfaces in one
// submesh. Vertex red distinguishes the SDF highlight from the refractive disc.
struct EyeBasis
{
    float3 up, right, horizontal;
    float side;
};

float3 EyeUnit(float3 v)
{
    return v * rsqrt(max(0.00001, dot(v, v)));
}

EyeBasis EyeFrame(float3 position, float3 N)
{
    EyeBasis f;
    float3 up = -_CharacterHeadCenterXDirWS.xyz;
    f.horizontal = cross(up, _CharacterFaceWorldDirection.xyz);
    f.side = dot(position - _CharacterHeadCenterWorldPosition.xyz, f.horizontal) > 0 ? -1 : 1;
    f.up = EyeUnit(up - N * dot(up, N));
    f.right = EyeUnit(cross(f.up, N));
    if (f.side > 0 && _isUVMirror < 0.5) f.right = -f.right;
    return f;
}

#if defined(EYE_COLUMBINA)
float2 IrisDiskOffset(float2 delta, float2 shift)
{
    float radius = length(shift);
    if (radius < 1e-5) return delta;
    shift *= min(1, 0.99 / radius);
    float2 p = delta / _UV2Radius;
    float a = 1 + dot(p, shift);
    float b = shift.y * p.x - shift.x * p.y;
    p += shift;
    return (p * a + float2(p.y, -p.x) * b) / max(1e-6, a * a + b * b) * _UV2Radius;
}
#endif

float IrisDepth(float2 uv, float2 shift)
{
#if defined(EYE_COLUMBINA)
    float2 d = IrisDiskOffset(uv - _UV2Center.xy, shift);
    float t = pow(saturate(dot(d, d) / (_UV2Radius * _UV2Radius)), 0.5 * _DepthPower);
    return 1 - lerp(_DepthMax, _DepthMin, t);
#else
    float2 d = uv - _EyeDiscCenter.xy;
    float radius2 = _EyeDiscRadius * _EyeDiscRadius;
    return pow(min(1, dot(d, d) / max(radius2, 1e-10)), 0.5 * _DepthPower);
#endif
}

float2 RefractedUV(float2 uv, float2 view, float normalView, float2 shift = 0)
{
#if defined(EYE_COLUMBINA)
    const int refinements = 5;
#else
    const int refinements = 3;
    if (_RefractionSettings <= 0) return uv;
#endif
    if (abs(normalView) < 0.00001) return uv;
    int count = (int)ceil(16 - 12 * abs(normalView));
    float dz = rcp((float)count);
    float2 slope = view * _ParallaxScale / normalView;
    float2 offset = 0;
    float z = 1;
    float depth = IrisDepth(uv, shift);
    float last = depth;
    [loop] for (int i = 0; i < count && z >= depth; i++)
    {
        z -= dz;
        offset -= slope * dz;
        last = depth;
        depth = IrisDepth(uv + offset, shift);
    }
    // Secant refinements retain the stepped sample if none converges.
    float2 bounds = float2(z + dz, z);
    float2 error = bounds - float2(last, depth);
    [unroll] for (int iteration = 0; iteration < refinements; iteration++)
    {
        float span = error.y - error.x;
        if (span == 0) break;
        float t = (bounds.x * error.y - bounds.y * error.x) / span;
        float2 candidate = (t - 1) * slope;
        float delta = t - IrisDepth(uv + candidate, shift);
        if (abs(delta) <= 0.01) return uv + candidate;
        if (delta < 0) { bounds.y = t; error.y = delta; }
        else { bounds.x = t; error.x = delta; }
    }
    return uv + offset;
}

float2 RotateEyeUV(float2 uv, float radians)
{
    float s, c;
    sincos(radians, s, c);
    return float2(c * uv.x - s * uv.y, s * uv.x + c * uv.y);
}

float EyeClock(float angle, float enable)
{
    if (enable <= 0.5) return angle;
    float ticks = angle * (6 / PI);
    return (floor(ticks) + smoothstep(0.85, 1, frac(ticks))) * (PI / 6);
}

float2 LayerUV(float2 uv, float2 view, float scale, float4 move, float4 rotation,
    float4 offset, float4 motion, float clockTick)
{
    float2 p = uv + move.xy - view * scale;
    float angle = EyeClock(_Time.y * rotation.z * rotation.w, clockTick) - radians(offset.w);
    p = RotateEyeUV(p - rotation.xy, angle) + rotation.xy;
    p = (p - 0.5) / max(0.00001, move.zw) + 0.5;
    float axis = length(motion.xy);
    if (axis > 0.00001)
        p += (motion.xy / axis) * sin(EyeClock(_Time.y * motion.z, clockTick)) * motion.w;
    return p;
}

float3 OverlayEye(float3 base, float3 over)
{
    float3 a = max(0, 1.055 * pow(saturate(base), 1 / 2.4) - 0.055);
    float3 b = max(0, 1.055 * pow(saturate(over), 1 / 2.4) - 0.055);
    float3 c = lerp(2 * a * b, 1 - 2 * (1 - a) * (1 - b), step(0.5, a));
    return c * (0.012522878 + c * (0.682171111 + 0.305306011 * c));
}

float3 BlendEyeLayer(float3 base, float2 uv, float disc, float4 texel, float3 tint, float intensity,
    float mode, float useRamp, float2 axis, float row, float rampMode, float strength)
{
    float3 rgb = texel.rgb * tint;
    if (useRamp > 0.5)
    {
        float magnitude = length(axis);
        float2 dir = magnitude > 0.00001 ? axis / magnitude : float2(1, 0);
        float2 lookup = float2(saturate(0.5 + dot(uv - 0.5, dir)), row);
        float3 ramp = SAMPLE_TEXTURE2D(_PackedParallaxLayerRampTex, sampler_MainTex, lookup).rgb;
        float3 mapped = rampMode < 0.5 ? rgb + ramp : rampMode < 1.5 ? rgb * ramp : ramp;
        rgb = lerp(rgb, mapped, saturate(strength));
    }
    float weight = max(0, saturate(texel.a * intensity) * disc);
    rgb *= intensity;
    if (mode < 0.5) return lerp(base, rgb, weight);
    if (mode < 1.5) return base + rgb * weight;
    if (mode < 2.5) return base + base * rgb * weight;
    if (mode < 3.5) return lerp(base, OverlayEye(base, rgb), weight);
    return lerp(base, base * rgb, weight);
}

// Keep the original numbered property names so animation tracks bind to each layer.
#define EYE_LAYER(N, ROW) \
    if (_ParallaxLayer##N > 0) \
    { \
        float2 layerUV = LayerUV(uv, view, _ParallaxLayer##N##ParallaxScale, \
            _ParallaxLayer##N##UVScrollAndScale, _ParallaxLayer##N##UVRotation, \
            _ParallaxLayer##N##RotationOffset, _ParallaxLayer##N##UVSineMotion, _ParallaxLayer##N##UseClockTick); \
        float4 layer = SAMPLE_TEXTURE2D(_ParallaxLayer##N##Tex, sampler_MainTex, layerUV); \
        color = BlendEyeLayer(color, uv, disc, layer, _ParallaxLayer##N##Tint.rgb, _ParallaxLayer##N##Intensity, \
            _ParallaxLayer##N##BlendMode, _ParallaxLayer##N##UseRamp, _ParallaxLayer##N##RampParams.xy, \
            ROW, _ParallaxLayer##N##RampBlendMode, _ParallaxLayer##N##RampStrength); \
    }

float3 IrisCaustic(EyeBasis f, float3 N, float3 V, float3 L, float2 uv, float alpha)
{
    if (_CausticsSettings <= 0) return 0;
    L = SafeNormalize(L + _CausticLightDirectionOffset.xyz);
    float nl = dot(SafeNormalize(N), L);
    float transition = _CausticFrontBackTransition;
    float front = transition > 0 ? smoothstep(-transition, transition, nl) : step(0, nl);
    float2 p = uv - _CausticCenter.xy;
    float2 projected = float2(dot(f.right, L), dot(f.up, L));
    float2 radial = p * float2(f.side, 1);
    float directional = dot(radial, -projected) * rsqrt(max(1e-20, dot(radial, radial) * dot(projected, projected)));
    float response = pow(saturate(1 - abs(nl)), _CausticAngleResponse);
    response *= front * pow(saturate(directional), _CausticDirectionSharpness);
#if defined(EYE_COLUMBINA)
    float value = max(lerp(1, response, _CausticLightInfluence) * _CausticIntensity, (1 - front) * _CausticBackLightMin);
    return _CausticTint.rgb * (alpha * value);
#else
    float value = max(lerp(1, response, _CausticLightInfluence), (1 - front) * _CausticBackLightMin);
    if (_UseNoiseRadialCaustic > 0.5)
    {
        float angle = atan2(p.y, p.x);
        if (_UseViewRotation > 0.5)
            angle += f.side * dot(f.right - f.up, V) * _ViewRotationSensitivity;
        float2 noiseUV = float2((angle + PI) / (2 * PI), length(p) - _Time.y * _NoiseRadialSpeed * 0.1);
        noiseUV *= _NoiseRadialTiling.xy;
        noiseUV = lerp(noiseUV, 1 - noiseUV, float2(_NoiseRadialFlipU, _NoiseRadialFlipV));
        value *= SAMPLE_TEXTURE2D(_NoiseRadialCausticMap, sampler_LinearClamp, noiseUV).r * _NoiseRadialIntensity * alpha;
    }
    return _CausticColor.rgb * alpha * lerp(value, step(_CausticThreshold, value), _CausticBinary);
#endif
}

float3 IrisMatcap(EyeBasis f, float3 N, float2 discUV, float3 color)
{
    if (_MatcapSettings <= 0) return color;
    float2 p = discUV * (1 - 2 * step(0.5, _EyeMatcapInvertUV.xy));
    float radius2 = dot(p, p);
    if (radius2 <= 1)
    {
        float3 up = -_CharacterHeadCenterXDirWS.xyz;
        float3 sphere = p.x * f.horizontal + p.y * up + sqrt(1 - radius2) * cross(f.horizontal, up);
        N = EyeUnit(lerp(N, EyeUnit(sphere), _EyeMatcapSphericalNormalLerp));
    }
    float2 coord = TransformWorldToViewDir(N, false).xy * 0.5 + 0.5;
    float3 mapped = SAMPLE_TEXTURE2D(_EyeMaskWithMatcap, sampler_LinearClamp, coord).rgb * _EyeMatcapTint.rgb;
    float y = dot(mapped, float3(0.039682, 0.458022, 0.006097));
    float w = 0.5 * _EyeMatcapBinarySmoothness;
    float binary = w > 0 ? smoothstep(_EyeMatcapBinaryThreshold - w, _EyeMatcapBinaryThreshold + w, y)
        : step(_EyeMatcapBinaryThreshold, y);
    mapped = lerp(mapped, binary, _EyeMatcapUseBinary) * _EyeMatcapIntensity;
    return color + lerp(mapped, mapped * color, _EyeMatcapBlendMode);
}

// Character_Eye_Uber_Crystal reads RG as a normal and samples B a second time
// in the resulting view space. Its base matcap precedes disc masking.
float3 CrystalBase(EyeBasis f, float3 N, float2 coord, float3 base)
{
    if (_BaseMatcapSettings <= 0) return base;
    float2 xy = SAMPLE_TEXTURE2D(_BaseMatcapPackedTex, sampler_BaseMatcapPackedTex, coord).rg * 2 - 1;
    if (f.side > 0 && _isUVMirror < 0.5) xy.x = -xy.x;
    float3 normal = SafeNormalize(f.right * xy.x + f.up * xy.y + N * sqrt(saturate(1 - dot(xy, xy))));
    float2 uv = TransformWorldToViewDir(normal, false).xy;
    if (_BaseMatcapFaceToCam > 0.5)
    {
        float3 v = SafeNormalize(_WorldSpaceCameraPos - GetObjectToWorldMatrix()._m03_m13_m23);
        float3 axis = SafeNormalize(cross(v, float3(0, 1, 0)));
        uv = float2(dot(axis, normal), dot(cross(axis, v), normal));
    }
    uv = uv * _BaseMatcapSize * 0.5 + 0.5;
    float3 reflection = SAMPLE_TEXTURE2D(_BaseMatcapPackedTex, sampler_BaseMatcapPackedTex, uv).b
        * _BaseMatcapTint.rgb * _BaseMatcapIntensity;
    if (_BaseMatcapBlendMode < 0.5) return base + reflection;
    return lerp(base, _BaseMatcapBlendMode < 1.5 ? reflection : base * reflection, _BaseMatcapIntensity);
}

float3 IrisHighlight(EyeBasis f, float3 N, float3 L, float2 uv)
{
    if (_HighlightSettings <= 0) discard;
    float time = _Time.y;
    if (_EnableSteppedTime > 0 && _FrameDurationMs > 0)
        time = lerp(time, floor(time * 1000 / _FrameDurationMs) * _FrameDurationMs * 0.001, _EnableSteppedTime);
    if (_EnablePositionJitter >= 0.5)
        uv += _PositionJitterStrength * sin(time * _PositionJitterSpeed + float2(2.34, 3.45));
    float3 light = L + _LightDirectionOffset.xyz;
    float2 plane = float2(dot(f.up, light), dot(EyeUnit(cross(f.up, N)), light));
    float angle = _RotationAngle;
    if (length(plane) > 0.001) angle -= atan2(plane.x, plane.y) * _LightInfluence;
    if (_EnableRotationJitter >= 0.5)
        angle += _RotationJitterStrength * sin(time * _RotationJitterSpeed + 1.23);
    angle = frac((angle + PI) * (0.5 / PI)) * (2 * PI) - PI;
    float sn, cs;
    sincos(angle, sn, cs);
    float2 offset = uv - _EyeCenterUV.xy;
    uv = mad(offset.yx, float2(sn, -sn), offset * cs) + _EyeCenterUV.xy;
    float sdf = SAMPLE_TEXTURE2D(_SDFGradientMap, sampler_LinearClamp, uv).r;
    if (_InvertSDFMap > 0.5) sdf = 1 - sdf;
    float center = _SDFCenterValue;
    if (_EnableScaleJitter >= 0.5) center += _ScaleJitterStrength * sin(time * _ScaleJitterSpeed + 7.89);
    float delta = sdf - saturate(center);
    float2 coord = float2(saturate(delta / max(0.01, _HighlightRampWidth)), 0.875);
    float3 ramp = _UseHighlightRamp >= 0.5
        ? SAMPLE_TEXTURE2D(_PackedHighlightRampTex, sampler_PackedHighlightRampTex, coord).rgb : 1;
    if (delta <= 0) discard;
    return ramp * _HighlightColor.rgb * _HighlightIntensity;
}

float3 IrisSurface(EyeBasis f, float3 N, float3 V, float3 L, float2 uv)
{
    float2 eyeView = float2(f.side * dot(f.right, V), dot(f.up, V));
    float nv = dot(N, V);
    float2 refracted = RefractedUV(uv, eyeView, nv);
    float2 coord = (refracted - _EyeDiscCenter.xy) * _UV1IrisScale.xy + _UV1IrisCenter.xy;
    float4 texel = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, coord);
    float4 original = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
    // Both matcap samples use implicit derivatives, including at the edge of the disc.
    float3 color = CrystalBase(f, N, coord, texel.rgb);
    float2 delta = uv - _EyeDiscCenter.xy;
    float radius2 = _EyeDiscRadius * _EyeDiscRadius;
    float disc = 1 - smoothstep(radius2 * (1 - _EyeDiscFeather), radius2, dot(delta, delta));
    float mask = SAMPLE_TEXTURE2D(_EyeMaskWithMatcap, sampler_MainTex, uv).a;
    disc *= saturate(lerp(_EyeMaskRemap.x, _EyeMaskRemap.y, mask));
    if (disc <= 0.01) return original.rgb;

    float3 caustic = IrisCaustic(f, N, V, L, lerp(uv, refracted, _CausticUseRefractedUV),
        lerp(original.a, texel.a, _CausticUseRefractedUV));
    if (_CausticUseRefractedUV > 0.5) color += caustic;
    float2 view = eyeView * (disc / max(nv, 0.00001));
    EYE_LAYER(1, 0.875)
    EYE_LAYER(2, 0.625)
    EYE_LAYER(3, 0.375)
    color = IrisMatcap(f, N, delta / _EyeDiscRadius, lerp(original.rgb, color, disc));
    if (_CausticUseRefractedUV < 0.5) color += caustic * disc;
    return color;
}
#undef EYE_LAYER

float3 ShadeIris(float2 uv, float red, float3 position, float3 N, float3 V, float3 L)
{
    EyeBasis f = EyeFrame(position, N);
    float3 color;
    if (red > 0.5) color = IrisHighlight(f, N, L, uv);
    else color = IrisSurface(f, N, V, L, uv);

    float fresnel = pow(max(0.0001, 1 - saturate(dot(V, SafeNormalize(N)))), _HitColorFresnelPower);
    color += fresnel * max(_ElementRimColor.rgb, _HitColor.rgb) * _HitColorScaler;

    float forward = dot(_CharacterFaceWorldDirection.xyz, L);
    float side = saturate(1.5 * f.side * dot(f.horizontal, L));
    float transition = min(saturate((0.75 - forward) * 1.5), saturate(1 + forward));
    float shadow = saturate(saturate(-forward) + (0.4 + 0.6 * side) * transition) * _EyeInShadowTintLightDirIntensity;
    // Zero is midnight. Only the material controls whether night tint is active.
    if (_EyeInShadowTintNightIntensity > 0)
    {
        float t = saturate(_CurTimeOfDay24 * 0.041666);
        float2 transitionTime = saturate((t - float2(0.75, 0.2083333)) * float2(16, 15.999996));
        float2 blend = transitionTime * transitionTime * (3 - 2 * transitionTime);
        float night = saturate(1 + blend.x - blend.y);
        shadow = max(shadow, _EyeInShadowTintNightIntensity * night);
    }
    return color * lerp(1, _EyeInShadowTintColor.rgb, saturate(shadow))
        * lerp(1, _EyeInShadowTintColor.rgb, saturate(shadow - 1));
}
