Shader "miHoYo/Uber/EffectStages/Effect_Uber_Deferred_Monitor"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1, 1, 1, 1)
        _Alpha ("Alpha", Float) = 1
        _VertexColorRGBToggle ("VertexColorRGBToggle", Float) = 1
        _VertexColorAToggle ("VertexColorAToggle", Float) = 1
        _EnableAlphaCameraFade ("EnableAlphaCameraFade", Float) = 0
        _DayColor ("DayColor", 2D) = "white" {}
        _ApplyAlphaCurve ("ApplyAlphaCurve", Float) = 1
        _AlphaCurve ("AlphaCurve", 2D) = "white" {}
        _EnableGlitchTrans ("EnableGlitchTrans", Float) = 0
        _ManualTrans ("ManualTrans", Float) = 0
        _OutRange ("OutRange", Float) = 1
        _TransStep ("TransStep", Float) = 3
        _IdleGlitchSpeed ("IdleGlitchSpeed", Float) = 2
        _IdleGlitchStre ("IdleGlitchStre", Float) = 0.050000001
        _HorizontalGlitchDense ("HorizontalGlitchDense", Float) = 15
        _HorizontalGlitchOffset ("HorizontalGlitchOffset", Float) = 12
        _HorizontalGlitchFaceStre ("HorizontalGlitchFaceStre", Float) = 2
        _GridCellSize ("GridCellSize", Float) = 30
        _GridForRandom ("GridForRandom", Float) = 6
        _DivideGrid ("DivideGrid", Float) = 4
        _SweepLineStre ("SweepLineStre", Float) = 0
        _SweepLineSpeed ("SweepLineSpeed", Float) = 0
        _SweepLineInterval ("SweepLineInterval", Float) = 0
        _SweepLineWidth ("SweepLineWidth", Float) = 0
        _Index ("Index", Float) = 0
        _AtlasRows ("AtlasRows", Float) = 1
        _AtlasColumns ("AtlasColumns", Float) = 1
        _AtlasScale ("AtlasScale", Float) = 1
        _TileClamp ("TileClamp", Float) = 0
        _BaseTex ("BaseTex", 2D) = "white" {}
        _BaseTexST ("BaseTexST", Vector) = (1, 1, 0, 0)
        _ScaleTilingToggle ("ScaleTilingToggle", Float) = 0
        _BaseTexColorChannelSwitch ("BaseTexColorChannelSwitch", Float) = 0
        _BaseTexAlphaChannelSwitch ("BaseTexAlphaChannelSwitch", Float) = 0
        _BaseTexAlphaBrightness ("BaseTexAlphaBrightness", Float) = 1
        _BaseTexURandomToggle ("BaseTexURandomToggle", Float) = 0
        _BaseTexVRandomToggle ("BaseTexVRandomToggle", Float) = 0
        _BaseTexRandomST ("BaseTexRandomST", Vector) = (1, 1, 0, 0)
        _BaseTex_Uspeed ("BaseTex_Uspeed", Float) = 1
        _BaseTex_Vspeed ("BaseTex_Vspeed", Float) = 1
        _BaseTex_Uoffset ("BaseTex_Uoffset", Float) = 0
        _BaseTex_Voffset ("BaseTex_Voffset", Float) = 0
        [HDR] _BaseColor ("BaseColor", Color) = (1, 1, 1, 1)
        [HDR] _BaseTexTintColor1 ("BaseTexTintColor1", Color) = (1, 1, 1, 1)
        [HDR] _BaseTexTintColor2 ("BaseTexTintColor2", Color) = (0, 0, 0, 0)
        _BaseTexTintScaler ("BaseTexTintScaler", Float) = 1
        _BaseTexUVSwitch ("BaseTexUVSwitch", Float) = 0
        _BaseTurbulentDistanceScale ("BaseTurbulentDistanceScale", Float) = 0
        _BaseRandomNoiseToggle ("BaseRandomNoiseToggle", Float) = 0
        _BaseRandomNoiseUVMask ("BaseRandomNoiseUVMask", Vector) = (1, 1, 0, 0)
        _BaseRandomNoiseSeed ("BaseRandomNoiseSeed", Float) = 1024
        _BaseRandomNoiseIntensity ("BaseRandomNoiseIntensity", Float) = 1
        _EmissRampColorTex ("EmissRampColorTex", 2D) = "black" {}
        _EmissRampTexID ("EmissRampTexID", Float) = 0
        _EmissRampScaler ("EmissRampScaler", Float) = 1
        _EmissRampBeginThreshold ("EmissRampBeginThreshold", Float) = 0.079999998
        _LineWidth ("LineWidth", Float) = 0.5
        _LineSpeed ("LineSpeed", Float) = 0.2
        _LineTile ("LineTile", Float) = 16
        _LineMinimum ("LineMinimum", Float) = 0.80000001
        _DitherAlpha ("DitherAlpha", Float) = 1
        _Cull ("Cull", Float) = 2
        _MHYZBias ("MHYZBias", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Cull [_Cull]
        ZWrite On

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_DayColor); SAMPLER(sampler_DayColor);
        TEXTURE2D(_AlphaCurve);
        TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
        TEXTURE2D(_EmissRampColorTex); SAMPLER(sampler_EmissRampColorTex);
        CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float _Alpha;
            float _VertexColorRGBToggle;
            float _VertexColorAToggle;
            float _EnableAlphaCameraFade;
            float4 _DayColor_ST, _DayColor_TexelSize;
            float _ApplyAlphaCurve;
            float4 _AlphaCurve_ST, _AlphaCurve_TexelSize;
            float _EnableGlitchTrans;
            float _ManualTrans;
            float _OutRange;
            float _TransStep;
            float _IdleGlitchSpeed;
            float _IdleGlitchStre;
            float _HorizontalGlitchDense;
            float _HorizontalGlitchOffset;
            float _HorizontalGlitchFaceStre;
            float _GridCellSize;
            float _GridForRandom;
            float _DivideGrid;
            float _SweepLineStre;
            float _SweepLineSpeed;
            float _SweepLineInterval;
            float _SweepLineWidth;
            float _Index;
            float _AtlasRows;
            float _AtlasColumns;
            float _AtlasScale;
            float _TileClamp;
            float4 _BaseTex_ST, _BaseTex_TexelSize;
            float4 _BaseTexST;
            float _ScaleTilingToggle;
            float _BaseTexColorChannelSwitch;
            float _BaseTexAlphaChannelSwitch;
            float _BaseTexAlphaBrightness;
            float _BaseTexURandomToggle;
            float _BaseTexVRandomToggle;
            float4 _BaseTexRandomST;
            float _BaseTex_Uspeed;
            float _BaseTex_Vspeed;
            float _BaseTex_Uoffset;
            float _BaseTex_Voffset;
            float4 _BaseColor;
            float4 _BaseTexTintColor1;
            float4 _BaseTexTintColor2;
            float _BaseTexTintScaler;
            float _BaseTexUVSwitch;
            float _BaseTurbulentDistanceScale;
            float _BaseRandomNoiseToggle;
            float4 _BaseRandomNoiseUVMask;
            float _BaseRandomNoiseSeed;
            float _BaseRandomNoiseIntensity;
            float4 _EmissRampColorTex_ST, _EmissRampColorTex_TexelSize;
            float _EmissRampTexID;
            float _EmissRampScaler;
            float _EmissRampBeginThreshold;
            float _LineWidth;
            float _LineSpeed;
            float _LineTile;
            float _LineMinimum;
            float _DitherAlpha;
            float _Cull;
            float _MHYZBias;
        CBUFFER_END
        float _CurTimeOfDay24;
        float3 LOCAL_AVATAR_POS_PROP_ID_FOR_SHADER;
        float4x4 _DITHERMATRIX;

        struct MonitorInput
        {
            float3 positionOS : POSITION;
            float4 color : COLOR;
            float2 uv : TEXCOORD0;
            float2 uv1 : TEXCOORD1;
        };

        struct MonitorData
        {
            float4 positionCS : SV_POSITION;
            float4 color : COLOR;
            float4 uv : TEXCOORD0;
            float4 viewAndDepth : TEXCOORD1;
            float4 screen : TEXCOORD5;
            float3 positionWS : TEXCOORD8;
        };

        MonitorData MonitorVertex(MonitorInput v)
        {
            MonitorData i;
            i.positionWS = TransformObjectToWorld(v.positionOS);
            i.positionCS = TransformWorldToHClip(i.positionWS);
            i.screen = ComputeScreenPos(i.positionCS);
            i.positionCS.z -= _MHYZBias * i.positionCS.w;
            i.viewAndDepth = float4(_WorldSpaceCameraPos - i.positionWS, -TransformWorldToView(i.positionWS).z);
            i.color = v.color;
            i.uv = float4(v.uv, v.uv1);
            return i;
        }

        float MonitorRandom(float2 cell)
        {
            return frac(sin(dot(cell, float2(12.9898, 78.233))) * 43758.546875);
        }

        float2 MonitorAtlas(float2 uv)
        {
            float sweep = frac(uv.y * _SweepLineInterval + _SweepLineSpeed * _Time.y) >= _SweepLineWidth;
            float phase = floor(max(_ManualTrans, 0) * _OutRange * _TransStep) / _TransStep + sweep * _SweepLineStre;
            float amplitude = (phase * _HorizontalGlitchFaceStre + _IdleGlitchStre) * frac(_IdleGlitchSpeed * _Time.y);
            float2 grid = floor((uv - 0.5) * _GridForRandom) / _GridForRandom + 0.5;
            float count = _GridCellSize / exp2(floor(phase * MonitorRandom(grid) * _DivideGrid));
            float2 snapped = floor((uv - 0.5) * count) / count + 0.5;
            float scanLine = floor(uv.y * _HorizontalGlitchDense + _HorizontalGlitchOffset);
            float2 shifted = lerp(uv, snapped, phase) + float2(0, amplitude * MonitorRandom(scanLine.xx));
            if (!_EnableGlitchTrans) shifted = 0;

            // The expression clips animate _Index separately from the transition clips.
            int columnCount = (int)_AtlasColumns;
            int index = (int)_Index;
            float2 tile = float2(index % columnCount, index / columnCount);
            float2 size = 1 / trunc(float2(_AtlasColumns, _AtlasRows));
            float2 start = size * tile;
            float2 sampleUV = shifted * (size * _AtlasScale) + start + (size - size * _AtlasScale) * 0.5;
            return (int)_TileClamp > 0 ? clamp(sampleUV, start, tile * size + size) : sampleUV;
        }

        float4 MonitorBase(MonitorData i)
        {
            float2 uv = i.uv.xy;
            if (_BaseTexUVSwitch == 1)
            {
                float3 view = normalize(i.viewAndDepth.xyz);
                float longitude = view.x * rcp(abs(view.z) + abs(view.x)) * 0.25 + 0.25;
                uv = float2(view.z > 0 ? -longitude : longitude, view.y * 0.5) + 0.5;
            }
            if (_BaseTexUVSwitch == 2) uv = i.screen.xy * rcp(i.screen.w);
            if (_BaseTexUVSwitch == 3) uv = MonitorAtlas(i.uv.xy);
            if (_BaseTexUVSwitch == 5) uv = i.uv.zw;
            if (_ScaleTilingToggle)
            {
                float3x3 world = (float3x3)unity_ObjectToWorld;
                uv *= (length(world[0]) + length(world[1]) + length(world[2])) * 0.33;
            }
            uv = uv * _BaseTexST.xy + _BaseTexST.zw;
            float2 scroll = frac(_Time.y * float2(_BaseTex_Uspeed, _BaseTex_Vspeed) + float2(_BaseTex_Uoffset, _BaseTex_Voffset));
            uv += scroll;
            uv += (i.uv.zw * _BaseTexRandomST.xy + _BaseTexRandomST.zw) * float2(_BaseTexURandomToggle, _BaseTexVRandomToggle);
            if (_BaseRandomNoiseToggle)
            {
                float3 origin = unity_ObjectToWorld._m03_m13_m23;
                float2 seed = origin.zx + origin.yz;
                float2 noise = frac(seed.x * tan(length(seed * 0.618034) * float2(_BaseRandomNoiseSeed, _BaseRandomNoiseSeed + PI)));
                uv += saturate(_BaseRandomNoiseUVMask.xy) * max(noise, 0.0001) * _BaseRandomNoiseIntensity;
            }
            if (_BaseTexUVSwitch == 4)
            {
                float shift = distance(i.positionWS, LOCAL_AVATAR_POS_PROP_ID_FOR_SHADER) * _BaseTurbulentDistanceScale;
                float4 first = SAMPLE_TEXTURE2D(_BaseTex, sampler_BaseTex, 2 * scroll - uv - shift);
                return min(first, SAMPLE_TEXTURE2D(_BaseTex, sampler_BaseTex, shift - uv));
            }
            return SAMPLE_TEXTURE2D(_BaseTex, sampler_BaseTex, uv);
        }

        float4 MonitorFragment(MonitorData i) : SV_Target
        {
            float4 texel = MonitorBase(i);
            float3 color = texel.rgb;
            if (_BaseTexColorChannelSwitch)
            {
                float value = texel[clamp((int)_BaseTexColorChannelSwitch - 1, 0, 3)];
                color = lerp(_BaseTexTintColor2.rgb, _BaseTexTintColor1.rgb, saturate(value * _BaseTexTintScaler));
            }
            color *= _BaseColor.rgb;
            float opacity = _BaseTexAlphaChannelSwitch == 0 ? texel.a : texel[clamp((int)_BaseTexAlphaChannelSwitch - 1, 0, 2)];
            float strength = opacity * (_BaseTexAlphaBrightness * _BaseColor.a);
            float3 ramp = SAMPLE_TEXTURE2D(_EmissRampColorTex, sampler_EmissRampColorTex, float2(strength, _EmissRampTexID)).rgb;
            color = lerp(color, color * ramp * _EmissRampScaler, step(_EmissRampBeginThreshold, strength));
            float stripe = frac(i.uv.y * _LineTile + frac(_LineSpeed * _Time.y)) <= _LineWidth;
            color *= saturate(stripe + _LineMinimum);
            if (_VertexColorRGBToggle) color *= i.color.rgb;
            color *= _Color.rgb;
            float t = _CurTimeOfDay24 * 0.041666;
            color *= SAMPLE_TEXTURE2D(_DayColor, sampler_DayColor, float2(t, 0.5)).rgb;

            float fade = _EnableAlphaCameraFade ? saturate(i.viewAndDepth.w * 0.3 - 0.7) : 1;
            float alpha = saturate(fade * _DitherAlpha * (_VertexColorAToggle ? i.color.a : 1) * _Alpha);
            float curve = SAMPLE_TEXTURE2D(_AlphaCurve, sampler_DayColor, float2(t, _AlphaCurve_ST.x / 128)).r;
            alpha *= lerp(1, curve * _AlphaCurve_ST.y + _AlphaCurve_ST.z, _ApplyAlphaCurve);
            if (alpha - 0.04 < 0.95)
            {
                uint2 p = (uint2)(frac((i.screen.xy / i.screen.w) * _ScreenParams.xy * 0.25) * 4);
                clip((alpha - 0.04) * 17 - _DITHERMATRIX[p.x][p.y] - 0.01);
            }
            return float4(color, alpha);
        }
        ENDHLSL

        Pass
        {
            Name "FORWARD"
            // Dithering still discards the original samples. Keep covered pixels behind the monitor opaque.
            Blend One Zero, One OneMinusSrcAlpha
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex MonitorVertex
            #pragma fragment MonitorFragment
            ENDHLSL
        }
    }
}
