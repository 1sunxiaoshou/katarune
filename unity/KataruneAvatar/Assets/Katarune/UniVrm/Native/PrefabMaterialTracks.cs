using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Katarune.Avatar
{
    // Evaluates whitelisted dynamic material curves (dissolve, dither, flash, tint, UV)
    // and composes per-renderer / per-slot MaterialPropertyBlocks without overwriting
    // character-level lighting uniforms managed by PrefabPoseDriver.
    [DisallowMultipleComponent]
    public sealed class PrefabMaterialTracks : MonoBehaviour
    {
        public enum ValueKind
        {
            Float = 0,
            Color = 1,
            Vector = 2
        }

        [Serializable]
        public sealed class Track
        {
            public Renderer target;
            public int materialIndex = -1;
            public string property;
            public ValueKind kind;
            public AnimationCurve[] curves = Array.Empty<AnimationCurve>();

            [NonSerialized] private int _propertyId;
            internal int PropertyId => _propertyId != 0 ? _propertyId : (_propertyId = Shader.PropertyToID(property));

            internal void Validate(Transform root)
            {
                if (!target || !target.transform.IsChildOf(root))
                    throw new InvalidDataException("动态材质轨道目标渲染器无效。");
                var slots = target.sharedMaterials;
                if (materialIndex < -1 || (materialIndex >= 0 && (slots == null || materialIndex >= slots.Length)))
                    throw new InvalidDataException($"动态材质轨道材质槽越界：{target.name}[{materialIndex}]");
                if (!IsAllowedProperty(property, kind))
                    throw new InvalidDataException($"动态材质轨道属性不受支持：{property} ({kind})");
                var expected = kind == ValueKind.Float ? 1 : 4;
                if (curves == null || curves.Length != expected ||
                    curves.Any(c => c == null || c.length == 0 ||
                        c.keys.Any(k => !float.IsFinite(k.time) || !float.IsFinite(k.value))))
                    throw new InvalidDataException($"动态材质轨道曲线无效：{target.name}.{property}");
            }

            internal void Apply(MaterialPropertyBlock block, float time)
            {
                switch (kind)
                {
                    case ValueKind.Float:
                        block.SetFloat(PropertyId, SanitizeFloat(property, curves[0].Evaluate(time)));
                        break;
                    case ValueKind.Color:
                        block.SetColor(PropertyId, new Color(
                            curves[0].Evaluate(time),
                            curves[1].Evaluate(time),
                            curves[2].Evaluate(time),
                            curves[3].Evaluate(time)));
                        break;
                    case ValueKind.Vector:
                        block.SetVector(PropertyId, new Vector4(
                            curves[0].Evaluate(time),
                            curves[1].Evaluate(time),
                            curves[2].Evaluate(time),
                            curves[3].Evaluate(time)));
                        break;
                }
            }
        }

        [Serializable]
        public sealed class Segment
        {
            public string action;
            public float start;
            public float duration;
            public float period;
            public bool hold;
            public int displayLayer;
            public Track[] tracks = Array.Empty<Track>();

            internal void Validate(Transform root)
            {
                if (string.IsNullOrEmpty(action) || !float.IsFinite(start + duration) || start < 0f || duration < 0f || (duration == 0 && !hold) || !(period >= 0f && period <= duration) || displayLayer < 0 || displayLayer > 31)
                    throw new InvalidDataException("动态材质片段时间无效。");
                if (tracks == null || tracks.Length is 0 or > 128)
                    throw new InvalidDataException("动态材质片段轨道数量无效。");
                foreach (var track in tracks)
                {
                    if (track == null) throw new InvalidDataException("动态材质轨道为空。");
                    track.Validate(root);
                }
            }
        }

        private readonly struct ActiveEntry
        {
            internal readonly Track Track;
            internal readonly float LocalTime;
            internal ActiveEntry(Track track, float localTime)
            {
                Track = track;
                LocalTime = localTime;
            }
        }

        private static readonly Dictionary<string, ValueKind> Allowed = new(StringComparer.Ordinal)
        {
            ["_DissolveProgress"] = ValueKind.Float,
            ["_DissolveEdgeWidth"] = ValueKind.Float,
            ["_DissolveEdgeColor"] = ValueKind.Color,
            ["_DissolveDirection"] = ValueKind.Float,
            ["_OutlineWidth"] = ValueKind.Float,
            ["_OutlineColor"] = ValueKind.Color,
            ["_DissolveSpeed"] = ValueKind.Vector,
            ["_DitherAlpha"] = ValueKind.Float,
            ["_UsingDitherAlpha"] = ValueKind.Float,
            ["_DistortionOpacity"] = ValueKind.Float,
            ["_DynamicEmission"] = ValueKind.Float,
            ["_DynamicEmissionColor"] = ValueKind.Color,
            ["_EmissionScaler"] = ValueKind.Float,
            ["_EmissionColor"] = ValueKind.Color,
            ["_EmissionColor_MHY"] = ValueKind.Color,
            ["_Color"] = ValueKind.Color,
            ["_AlphaScale"] = ValueKind.Float,
            ["_AlphaBrightness"] = ValueKind.Float,
            ["_Alpha"] = ValueKind.Float,
            ["_AlphaEdgeFade"] = ValueKind.Float,
            ["_BaseTexAlphaBrightness"] = ValueKind.Float,
            ["_MainColor"] = ValueKind.Color,
            ["_BaseColor"] = ValueKind.Color,
            ["_WeaponDissolveValue"] = ValueKind.Float,
            ["_CharacterDissolveV2Val"] = ValueKind.Float,
            ["_EnableCharacterDissolveV2"] = ValueKind.Float,
            ["_CharacterDissolveV2TexST"] = ValueKind.Vector,
            ["_CharacterDissolveV2EdgeColorWidth"] = ValueKind.Float,
            ["_EnableCharacterDirectionDissolve"] = ValueKind.Float,
            ["_CharacterDissolveV2EdgeColor"] = ValueKind.Color,
            ["_CharacterDirectionDissolveVal"] = ValueKind.Float,
            ["_CharacterDirectionDissolveEdgeColor"] = ValueKind.Color,
            ["_MainAlpha"] = ValueKind.Float,
            ["_ColorBrightness"] = ValueKind.Float,
            ["_DirectionDissolveValue"] = ValueKind.Float,
            ["_DirectionDissolveDir"] = ValueKind.Vector,
            ["_DirectionDissolveTexWeight"] = ValueKind.Float,
            ["_DissolveVal"] = ValueKind.Float,
            ["_DissolveValue"] = ValueKind.Float,
            ["_BaseTex_Vspeed"] = ValueKind.Float,
            ["_Noise_Brightness"] = ValueKind.Float,
            ["_Noise_Offset"] = ValueKind.Float,
            ["_AlphaEdge"] = ValueKind.Float,
            ["_Alphaness"] = ValueKind.Float,
            ["_LerpAlphaScaler"] = ValueKind.Float,
            ["_Brightness"] = ValueKind.Float,
            ["_ScreenColorLerp_FresenelPower"] = ValueKind.Float,
            ["_ScreenColorLerp_FresenelScale"] = ValueKind.Float,
            ["_ScreenColor_Light"] = ValueKind.Color,
            ["_ElementRimColor"] = ValueKind.Color,
            ["_HitColorFresnelPower"] = ValueKind.Float,
            ["_HitColorScaler"] = ValueKind.Float,
            ["_EmissionStrengthLerp"] = ValueKind.Float,
            ["_EmissRampScaler"] = ValueKind.Float,
            ["_EmissionScaler1"] = ValueKind.Float,
            ["_EmissionScaler3"] = ValueKind.Float,
            ["_Color3"] = ValueKind.Color,
            ["_FrostFresnelColor"] = ValueKind.Color,
            ["_FrostPatternFresnelPower"] = ValueKind.Float,
            ["_HitColor"] = ValueKind.Color,
            ["_IdleGlitchStre"] = ValueKind.Float,
            ["_Index"] = ValueKind.Float,
            ["_ManualTrans"] = ValueKind.Float,
            ["_OutRange"] = ValueKind.Float,
            ["_DissolveEdgeColorWidth"] = ValueKind.Float,
            ["_DissolveEdgeFade"] = ValueKind.Float,
            ["_MaskTexGradientOffset"] = ValueKind.Float,
            ["_AlphaCutoff"] = ValueKind.Float,
            ["_FresnelColor"] = ValueKind.Color,
            ["_FresnelPower"] = ValueKind.Float,
            ["_MatcapIntensity"] = ValueKind.Float,
            ["_MatCapIntensity"] = ValueKind.Float,
            ["_MainTex_ST"] = ValueKind.Vector,
            ["_BaseTex_ST"] = ValueKind.Vector,
            ["_MaskTex_ST"] = ValueKind.Vector,
            ["_NoiseTex_ST"] = ValueKind.Vector,
            ["_DissolveTex_ST"] = ValueKind.Vector,
            ["_BaseSpeed"] = ValueKind.Vector,
            ["_NoiseParams"] = ValueKind.Vector
        };

        internal static IEnumerable<string> AllowedProperties => Allowed.Keys;

        public static bool IsAllowedProperty(string property, ValueKind kind)
        {
            if (string.IsNullOrEmpty(property) || !Allowed.TryGetValue(property, out var expected)) return false;
            if (expected == kind) return true;
            // Allow Color and Vector interchangeably for 4-channel properties.
            return expected != ValueKind.Float && kind != ValueKind.Float;
        }

        public static bool TryGetAllowedKind(string property, out ValueKind kind) =>
            Allowed.TryGetValue(property ?? "", out kind);

        private static float SanitizeFloat(string property, float value)
        {
            if (!float.IsFinite(value)) return 0f;
            return property switch
            {
                "_DissolveProgress" or "_DissolveDirection" or "_DitherAlpha" or "_AlphaCutoff" => Mathf.Clamp01(value),
                "_DissolveEdgeWidth" => Mathf.Clamp(value, 0f, 0.5f),
                "_OutlineWidth" => Mathf.Clamp(value, 0f, 1f),
                "_FresnelPower" => Mathf.Max(0.05f, value),
                "_DynamicEmission" or "_EmissionScaler" or "_AlphaScale" or "_MatcapIntensity" or "_MatCapIntensity" => Mathf.Max(0f, value),
                _ => value
            };
        }

        public Segment[] segments = Array.Empty<Segment>();

        private readonly Dictionary<Renderer, List<ActiveEntry>> _active = new();
        private readonly HashSet<Renderer> _activeHasSlots = new();
        private readonly HashSet<Renderer> _composedThisFrame = new();
        private readonly HashSet<Renderer> _dirtyWhole = new();
        private readonly Dictionary<Renderer, int> _dirtySlotCounts = new();
        private readonly List<Renderer> _staleBuffer = new();
        private MaterialPropertyBlock _standaloneBlock;

        internal void Validate()
        {
            if (segments == null || segments.Length > 64)
                throw new InvalidDataException("动态材质片段列表无效。");
            foreach (var segment in segments)
            {
                if (segment == null) throw new InvalidDataException("缺少动态材质片段。");
                segment.Validate(transform);
            }
        }

        // Prepare active tracks for this frame and clear any per-slot overrides that are no longer active.
        internal void BeginFrame(string action, float seconds, float elapsed = 0f)
        {
            foreach (var list in _active.Values) list.Clear();
            _activeHasSlots.Clear();
            _composedThisFrame.Clear();

            if (segments != null)
            {
                uint overridden = 0;
                foreach (var segment in segments)
                    if (segment != null && segment.displayLayer != 0 && segment.action == action)
                        overridden |= 1u << segment.displayLayer;
                foreach (var segment in segments)
                {
                    if (segment == null) continue;
                    var startup = segment.action == "*" && segment.displayLayer != 0;
                    if (startup ? (overridden & (1u << segment.displayLayer)) != 0 : segment.action != action) continue;
                    var local = (startup ? elapsed : seconds) - segment.start;
                    if (!float.IsFinite(local) || local < 0f || !segment.hold && local >= segment.duration) continue;
                    if (segment.period > 0f) local %= segment.period;
                    else if (segment.hold) local = Mathf.Min(local, segment.duration);
                    foreach (var track in segment.tracks)
                    {
                        if (track == null || !track.target) continue;
                        if (!_active.TryGetValue(track.target, out var list))
                        {
                            list = new List<ActiveEntry>(4);
                            _active.Add(track.target, list);
                        }
                        list.Add(new ActiveEntry(track, local));
                        if (track.materialIndex >= 0) _activeHasSlots.Add(track.target);
                    }
                }
            }

            // Clear stale property blocks BEFORE PrefabPoseDriver writes renderer-wide blocks,
            // so inactive renderers reset cleanly and toon renderers immediately receive clean base uniforms.
            if (_dirtySlotCounts.Count > 0)
            {
                _staleBuffer.Clear();
                foreach (var kv in _dirtySlotCounts)
                {
                    if (!kv.Key || !_activeHasSlots.Contains(kv.Key))
                        _staleBuffer.Add(kv.Key);
                }
                foreach (var r in _staleBuffer)
                {
                    var count = _dirtySlotCounts[r];
                    _dirtySlotCounts.Remove(r);
                    if (!r) continue;
                    for (int s = 0; s < count; s++) r.SetPropertyBlock(null, s);
                }
            }
            if (_dirtyWhole.Count > 0)
            {
                _staleBuffer.Clear();
                foreach (var r in _dirtyWhole)
                {
                    if (!r || !_active.TryGetValue(r, out var list) || list.Count == 0 || _activeHasSlots.Contains(r))
                        _staleBuffer.Add(r);
                }
                foreach (var r in _staleBuffer)
                {
                    _dirtyWhole.Remove(r);
                    if (r) r.SetPropertyBlock(null);
                }
            }
        }

        // Compose base uniforms (from PrefabPoseDriver) with active dynamic tracks for this renderer.
        // Returns true if this renderer had active dynamic tracks and was written.
        internal bool TryApplyComposed(Renderer renderer, Action<MaterialPropertyBlock> writeBase, MaterialPropertyBlock block)
        {
            if (!renderer || !_active.TryGetValue(renderer, out var list) || list.Count == 0)
                return false;

            _composedThisFrame.Add(renderer);
            if (_activeHasSlots.Contains(renderer))
            {
                var slotCount = renderer.sharedMaterials.Length;
                for (int slot = 0; slot < slotCount; slot++)
                {
                    block.Clear();
                    writeBase?.Invoke(block);
                    foreach (var entry in list)
                    {
                        if (entry.Track.materialIndex < 0 || entry.Track.materialIndex == slot)
                            entry.Track.Apply(block, entry.LocalTime);
                    }
                    renderer.SetPropertyBlock(block, slot);
                }
                _dirtySlotCounts[renderer] = slotCount;
                _dirtyWhole.Remove(renderer);
            }
            else
            {
                block.Clear();
                writeBase?.Invoke(block);
                foreach (var entry in list) entry.Track.Apply(block, entry.LocalTime);
                renderer.SetPropertyBlock(block);
                _dirtyWhole.Add(renderer);
            }
            return true;
        }

        // Apply tracks for any active renderers not handled by PrefabPoseDriver.
        internal void FinishFrame()
        {
            _standaloneBlock ??= new MaterialPropertyBlock();
            foreach (var kv in _active)
            {
                var renderer = kv.Key;
                var list = kv.Value;
                if (!renderer || list.Count == 0 || _composedThisFrame.Contains(renderer)) continue;
                TryApplyComposed(renderer, null, _standaloneBlock);
            }
        }

        // Standalone entry point (e.g. tests or renderers outside PrefabPoseDriver).
        internal void Sample(string action, float seconds)
        {
            BeginFrame(action, seconds);
            FinishFrame();
        }

        internal void ResetAll()
        {
            foreach (var list in _active.Values) list.Clear();
            _activeHasSlots.Clear();
            _composedThisFrame.Clear();
            foreach (var kv in _dirtySlotCounts)
            {
                if (!kv.Key) continue;
                for (int s = 0; s < kv.Value; s++) kv.Key.SetPropertyBlock(null, s);
            }
            _dirtySlotCounts.Clear();
            foreach (var r in _dirtyWhole)
                if (r) r.SetPropertyBlock(null);
            _dirtyWhole.Clear();
        }
    }
}
