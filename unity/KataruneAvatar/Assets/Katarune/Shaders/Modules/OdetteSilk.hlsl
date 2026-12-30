// Character_Uber_StockingsShining_Odette_Body_Flattened, silk layer.
// The thread mask and roughness use the original UV1. Only the tangent
// normal uses the noise-displaced coordinates.

float ThreadHash(float2 grid)
{
    float2 v = frac(grid * float2(123.34, 456.21));
    v += dot(v, v + 45.32);
    return frac(v.x * v.y);
}

float ThreadNoise(float2 uv)
{
    float2 cell = floor(uv);
    float2 t = smoothstep(0, 1, frac(uv));
    float lower = lerp(ThreadHash(cell), ThreadHash(cell + float2(1, 0)), t.x);
    float upper = lerp(ThreadHash(cell + float2(0, 1)), ThreadHash(cell + 1), t.x);
    return lerp(lower, upper, t.y);
}

float ThreadLobe(float3 h, float3 v, float3 l, float roughness, float2 stretch, float scale)
{
    float2 axes = roughness * stretch;
    float3 projected = float3(h.xy / axes, h.z);
    float d = dot(projected, projected);
    float distribution = rcp(roughness * axes.y * (d * d) * scale);
    float visibility = l.z * length(float3(axes * v.xy, v.z)) + v.z * length(float3(axes * l.xy, l.z));
    return distribution * (0.5 / max(0.00001, visibility));
}

float3 ThreadNormal(float3 dir, float3 fallback)
{
    float len2 = dot(dir, dir);
    return len2 > 0.000001 ? dir * rsqrt(len2) : fallback;
}

float3 OdetteSilk(Surface input, float3 N, float3 L, float3 color, float3 mask)
{
    float2 uv = input.uv.zw;
    float4 thread = SAMPLE_TEXTURE2D(_AnisoSilkThreadMap, sampler_AnisoSilkThreadMap, uv);
    if (mask.r <= 0 || thread.a <= 0) return 0;

    float2 noise = float2(ThreadNoise(uv * 9), ThreadNoise((uv + float2(17.13, 41.57)) * 12.33));
    float2 st = uv + (noise - 0.5) * 0.0075000003;
    float2 slope = SAMPLE_TEXTURE2D(_AnisoSilkThreadMap, sampler_AnisoSilkThreadMap, st).rg * 2 - 1;
    float3 detail = float3(slope, sqrt(saturate(1 - dot(slope, slope))));
    float3 local = SafeNormalize(lerp(float3(0, 0, 1), detail, 0.28));
    float3 du = cross(ddy(input.positionWS), N);
    float3 dv = cross(N, ddx(input.positionWS));
    float3 t0 = du * ddx(uv.x) + dv * ddy(uv.x);
    float3 b0 = du * ddx(uv.y) + dv * ddy(uv.y);
    float scale = rsqrt(max(dot(t0, t0), dot(b0, b0)) + 1e-8);
    t0 = SafeNormalize(t0 * scale);
    b0 = SafeNormalize(b0 * scale);
    float3 n = SafeNormalize(t0 * local.x + b0 * local.y + N * local.z);

    float3 view = SafeNormalize(input.viewWS);
    float3 key = SafeNormalize(L);
    float3 reflection = ThreadNormal(reflect(-view, n), key);
    float3 light = ThreadNormal(lerp(key, reflection, 0.96), key);
    float nl = max(dot(n, light), 0);
    float3 tint = lerp(float3(0.25, 0.686, 1), saturate(color), 0.8);
    float luminance = dot(tint, float3(0.299, 0.587, 0.114));
    float3 specular = 0;
    if (nl > 0)
    {
        float3 t = SafeNormalize(t0 - dot(n, t0) * n);
        float3 b = SafeNormalize(cross(n, t));
        float smoothness = saturate(mask.b * 0.69000006 + 0.16 + (thread.b * 2 - 1) * 0.62);
        float roughness = max(0.01, (1 - smoothness) * (1 - smoothness));

        float3 halfDir = SafeNormalize(view + light);
        float3 h = float3(dot(t, halfDir), dot(b, halfDir), saturate(dot(n, halfDir)));
        float3 v = float3(dot(t, view), dot(b, view), max(dot(n, view), 0.00001));
        float3 l = float3(dot(t, light), dot(b, light), nl);
        float primary = ThreadLobe(h, v, l, roughness, float2(0.8438009, 1.1851137), 2.650879);
        float secondary = ThreadLobe(h, v, l, roughness, float2(0.92520267, 1.0808443), 2.90661);
        float3 hue = tint / luminance;
        specular = (primary * hue + (secondary * hue) * 0.35) * nl;
    }

    float peak = max(specular.r, max(specular.g, specular.b));
    float width = max(fwidth(peak), 0.0001);
    float3 silk = smoothstep(-width, 1 + width, peak) * specular * luminance;
    silk *= (3.5 * mask.r) * saturate(thread.a);
    if (thread.a >= 0.2 && thread.a < 0.4)
        silk = dot(silk, float3(0.2126, 0.7152, 0.0722)) * float3(0.856, 0.813, 0.707);
    silk = lerp(dot(silk, float3(0.2126, 0.7152, 0.0722)), silk, 1.4);
    return clamp(silk * 0.01, 0, 64);
}
