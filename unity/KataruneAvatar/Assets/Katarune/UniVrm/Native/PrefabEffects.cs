using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Katarune.Avatar
{
    // Deterministic lifecycle state machine for native Unity ParticleSystem / TrailRenderer / LineRenderer / Light effects.
    // Driven by PrefabPoseDriver using (action, seconds, actionSequence) so replays, natural StopEmitting tails,
    // and hard OnDisable aborts leave zero leaked particles or trails.
    [DisallowMultipleComponent]
    public sealed partial class PrefabEffects : MonoBehaviour
    {
        public enum FollowMode
        {
            FollowAll = 0,
            FollowPositionOnly = 1,
            AttachOnSpawn = 2
        }

        public enum EffectState
        {
            Idle = 0,
            Active = 1,
            Releasing = 2,
            Aborted = 3
        }

        [Serializable]
        public sealed class Activation
        {
            public GameObject target;
            public Renderer renderer;
            public AnimationCurve active;
        }

        [Serializable]
        public sealed class EmissionTrack
        {
            public ParticleSystem target;
            public AnimationCurve rate;
        }

        public enum ScalarChannel { PivotX, PivotY, PivotZ, LightIntensity }

        [Serializable]
        public sealed class ScalarTrack
        {
            public Component target;
            public ScalarChannel channel;
            public AnimationCurve curve;

            internal void Validate(Transform root)
            {
                bool supported = channel switch
                {
                    ScalarChannel.PivotX or ScalarChannel.PivotY or ScalarChannel.PivotZ => target is ParticleSystemRenderer,
                    ScalarChannel.LightIntensity => target is Light,
                    _ => false
                };
                if (!supported || !target || !target.transform.IsChildOf(root) || curve == null || curve.length == 0 ||
                    curve.keys.Any(k => !float.IsFinite(k.time) || !float.IsFinite(k.value) ||
                        float.IsNaN(k.inTangent) || float.IsNaN(k.outTangent)))
                    throw new InvalidDataException("特效组件属性轨道无效。");
            }

            internal void Apply(float time)
            {
                var value = curve.Evaluate(time);
                if (!float.IsFinite(value)) return;
                if (channel == ScalarChannel.LightIntensity)
                {
                    ((Light)target).intensity = value;
                    return;
                }
                var renderer = (ParticleSystemRenderer)target;
                var pivot = renderer.pivot;
                pivot[(int)channel] = value;
                renderer.pivot = pivot;
            }
        }

        [Serializable]
        public sealed class Segment
        {
            public string action;
            public float start;
            public float emitDuration;
            public float fadeOutMaxSeconds = 3f;
            public bool replayOnLoop = true;
            public bool continueParticles;
            public bool onExit;
            public float period;
            public int displayLayer;
            public string optionKey, optionValue;
            [NonSerialized] internal bool muted;
            public bool hold;
            public int choiceGroup;
            public float choiceStart;
            public float choiceEnd;

            // Alternatives of one event share the same draw for this entire playback,
            // including seeks. Never consume Unity's random stream for particle systems.
            internal bool Selected(ulong sequence)
            {
                if (choiceGroup == 0) return true;
                uint seed = unchecked((uint)sequence * 2654435769u + (uint)choiceGroup * 2246822519u);
                var draw = (seed >> 8) / 16777216f;
                return draw >= choiceStart && draw < choiceEnd;
            }

            public PrefabProps.BoneTrack[] transforms = Array.Empty<PrefabProps.BoneTrack>();
            public float sampleRate;
            public Activation[] activations = Array.Empty<Activation>();
            public EmissionTrack[] emissions = Array.Empty<EmissionTrack>();
            public ScalarTrack[] scalars = Array.Empty<ScalarTrack>();

            internal void Validate(Transform root)
            {
                if (choiceGroup < 0 || (choiceGroup != 0 && !(choiceStart >= 0 && choiceStart < choiceEnd && choiceEnd <= 1)))
                    throw new InvalidDataException("无效的特效候选权重。");
                if (string.IsNullOrEmpty(action) || !float.IsFinite(start + emitDuration + fadeOutMaxSeconds) ||
                    start < 0f || emitDuration < 0f || (emitDuration == 0f && !hold) || fadeOutMaxSeconds < 0f || !(period >= 0 && period <= emitDuration))
                    throw new InvalidDataException("特效片段时间配置无效。");
                foreach (var track in scalars ?? Array.Empty<ScalarTrack>())
                {
                    if (track == null) throw new InvalidDataException("缺少特效组件属性轨道。");
                    track.Validate(root);
                }
                if (transforms is { Length: > 0 })
                {
                    if (!(sampleRate > 0 && sampleRate <= 240) || emitDuration * sampleRate > 65535 ||
                        transforms.Length > 256 || transforms.Any(t => t == null) ||
                        transforms.Select(t => t.target).Distinct().Count() != transforms.Length)
                        throw new InvalidDataException("特效变换采样配置无效。");
                    var count = Mathf.RoundToInt(emitDuration * sampleRate) + 1;
                    foreach (var track in transforms) track.Validate(root, count);
                }
                foreach (var track in emissions ?? Array.Empty<EmissionTrack>())
                    if (track == null || !track.target || !track.target.transform.IsChildOf(root) ||
                        track.rate == null || track.rate.length == 0 ||
                        track.rate.keys.Any(k => !float.IsFinite(k.time) || !float.IsFinite(k.value)))
                        throw new InvalidDataException("粒子发射率轨道无效。");
                if (activations == null) return;
                foreach (var track in activations)
                    if (track == null || !track.target || track.target.transform == root ||
                        !track.target.transform.IsChildOf(root) || (track.renderer && track.renderer.gameObject != track.target) ||
                        track.active == null || track.active.length == 0 ||
                        track.active.keys.Any(k => !float.IsFinite(k.time) || !float.IsFinite(k.value)))
                        throw new InvalidDataException("特效显隐轨道无效。");
            }

            internal void Apply(float time, bool entering, HashSet<ParticleSystem> subEmitters = null)
            {
                foreach (var track in scalars ?? Array.Empty<ScalarTrack>()) track.Apply(time);
                if (transforms is { Length: > 0 })
                    PrefabProps.BoneTrack.SampleAll(transforms, time, emitDuration, sampleRate);
                foreach (var track in emissions ?? Array.Empty<EmissionTrack>())
                {
                    var emission = track.target.emission;
                    var rate = track.rate.Evaluate(time);
                    emission.rateOverTimeMultiplier = float.IsFinite(rate) ? Mathf.Max(0, rate) : 0;
                }
                if (activations == null) return;
                foreach (var track in activations)
                {
                    bool visible = track.active.Evaluate(time) >= .5f;
                    if (track.renderer)
                    {
                        if (track.renderer.enabled != visible) track.renderer.enabled = visible;
                        continue;
                    }
                    if (track.target.activeSelf == visible) continue;
                    track.target.SetActive(visible);
                    if (!visible || entering) continue;
                    // Particle systems have playOnAwake disabled. Restart a page when it appears.
                    foreach (var ps in track.target.GetComponentsInChildren<ParticleSystem>())
                    {
                        // Birth/death emitters are started by their parent, including after a visibility switch.
                        if (subEmitters?.Contains(ps) == true) continue;
                        ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                        ps.Play(false);
                    }
                }
            }
        }

        [Serializable]
        public sealed class Entry
        {
            public string name;
            public GameObject root;
            public bool embedded;
            public Transform attachTarget;
            public FollowMode followMode = FollowMode.FollowAll;
            public Vector3 localPosition;
            public Quaternion localRotation = Quaternion.identity;
            public Vector3 localScale = Vector3.one;
            public Segment[] segments = Array.Empty<Segment>();
            // Animator layers run independently of particle lifetimes. Changing an
            // appearance clip must not restart the body clip or trigger a second burst.
            public Segment[] layers = Array.Empty<Segment>();

            internal void Apply(Segment segment, float local, bool entering, HashSet<ParticleSystem> subEmitters)
            {
                segment.Apply(local, entering, subEmitters);
                if (layers == null) return;
                var clock = segment.start + local;
                foreach (var layer in layers)
                {
                    if (layer.muted || layer.action != segment.action || clock < layer.start || clock >= layer.start + layer.emitDuration)
                        continue;
                    var time = clock - layer.start;
                    layer.Apply(layer.period > 0f ? time % layer.period : time, entering, subEmitters);
                }
            }
        }

        private sealed class RuntimeEntry
        {
            public EffectState State = EffectState.Idle;
            public ParticleSystem[] RootParticles = Array.Empty<ParticleSystem>();
            public ParticleSystem[] AllParticles = Array.Empty<ParticleSystem>();
            public readonly HashSet<ParticleSystem> SubEmitters = new();
            public TrailRenderer[] Trails = Array.Empty<TrailRenderer>();
            public Light[] Lights = Array.Empty<Light>();
            public int ActiveSegmentIndex = -1;
            public ulong ActiveSequence;
            public float LastLocalTime;
            public float ReleaseElapsed;
            public float ReleaseMaxSeconds;
            public Vector3 SpawnWorldPosition;
            public Quaternion SpawnWorldRotation = Quaternion.identity;
        }

        [Serializable]
        public struct VisibilityKey
        {
            public string action;
            public float time;
            public bool visible;
        }

        [Serializable]
        public sealed class Visibility
        {
            public SkinnedMeshRenderer target;
            public bool initial;
            public VisibilityKey[] changes;
            public string optionKey, visibleValue;
            [NonSerialized] internal bool? selected;

            internal void Apply(string action, float seconds)
            {
                var enabled = initial;
                foreach (var key in changes)
                    if (key.action == action && key.time <= seconds) enabled = key.visible;
                enabled = selected ?? enabled;
                if (target.enabled != enabled) target.enabled = enabled;
            }
        }

        public Entry[] entries = Array.Empty<Entry>();
        public Segment[] display = Array.Empty<Segment>();
        public Visibility[] visibility = Array.Empty<Visibility>();
        private RuntimeEntry[] _runtime;
        private string _previousAction;
        private ulong _previousSequence;

        internal void Validate(Transform hips)
        {
            var seen = new HashSet<GameObject>();
            if (visibility is { Length: > 256 } || display is { Length: > 256 })
                throw new InvalidDataException("展示附加层数量无效。");
            foreach (var gate in visibility ?? Array.Empty<Visibility>())
                if (gate == null || !gate.target || !gate.target.transform.IsChildOf(transform) ||
                    gate.changes == null || gate.changes.Length > 1024 || gate.changes.Any(c =>
                        string.IsNullOrEmpty(c.action) || !float.IsFinite(c.time) || c.time < 0))
                    throw new InvalidDataException("展示层显隐配置无效。");
            foreach (var layer in display ?? Array.Empty<Segment>())
            {
                if (layer == null || layer.displayLayer < 1 || layer.displayLayer > 31)
                    throw new InvalidDataException("展示附加层索引无效。");
                layer.Validate(transform);
                if (layer.activations.Any(t => hips.IsChildOf(t.target.transform)) ||
                    layer.transforms.Any(t => hips.IsChildOf(t.target) ||
                        !entries.Any(entry => entry != null && entry.embedded && entry.root && t.target.IsChildOf(entry.root.transform))))
                    throw new InvalidDataException("展示附加层目标越界。");
            }
            if (entries == null || entries.Length == 0 && !(display?.Length > 0) && !(visibility?.Length > 0))
                throw new InvalidDataException("特效列表不能为空。");
            foreach (var entry in entries)
            {
                if (entry == null || !entry.root || entry.root.activeSelf ||
                    entry.root.transform == transform || !entry.root.transform.IsChildOf(transform) ||
                    hips.IsChildOf(entry.root.transform) || !seen.Add(entry.root))
                    throw new InvalidDataException($"特效容器节点无效：{entry?.name ?? "(null)"}");
                if (entry.attachTarget && (!entry.attachTarget.IsChildOf(transform) || entry.attachTarget.IsChildOf(entry.root.transform)))
                    throw new InvalidDataException($"特效挂点无效：{entry.name}");
                if (!float.IsFinite(entry.localPosition.sqrMagnitude) || !float.IsFinite(entry.localScale.sqrMagnitude) ||
                    !(Mathf.Abs(Quaternion.Dot(entry.localRotation, entry.localRotation) - 1f) < 0.01f))
                    throw new InvalidDataException($"特效偏移变换无效：{entry.name}");
                if (entry.segments == null || entry.embedded && (entry.segments.Length != 0 || entry.attachTarget))
                    throw new InvalidDataException($"特效片段列表无效：{entry.name}");
                foreach (var segment in entry.segments.Concat(entry.layers ?? Array.Empty<Segment>()))
                {
                    if (segment == null) throw new InvalidDataException($"特效片段为空：{entry.name}");
                    segment.Validate(entry.root.transform);
                }
            }
        }

        internal EffectState GetState(int index)
        {
            EnsureRuntime();
            return index >= 0 && index < _runtime.Length ? _runtime[index].State : EffectState.Idle;
        }

        // Unity writes a repeated Position twice but allocates the attribute once.
        // Keep each stream's first occurrence. A duplicate Position shifts the
        // vertex stride by 12 bytes and can make one small mesh cover the screen.
        internal static bool NormalizeVertexStreams(List<ParticleSystemVertexStream> streams)
        {
            var before = streams.Count;
            for (int i = before - 1; i > 0; i--)
                if (streams.IndexOf(streams[i]) != i) streams.RemoveAt(i);
            return streams.Count != before;
        }

        private void EnsureRuntime()
        {
            if (_runtime != null && _runtime.Length == (entries?.Length ?? 0)) return;
            var count = entries?.Length ?? 0;
            _runtime = new RuntimeEntry[count];
            var streams = new List<ParticleSystemVertexStream>();
            for (int i = 0; i < count; i++)
            {
                var rt = new RuntimeEntry();
                var root = entries[i]?.root;
                if (root)
                {
                    var allPs = root.GetComponentsInChildren<ParticleSystem>(true);
                    // Older packages can still contain duplicate entries. Only
                    // touch the instantiated renderer, never its source bundle.
                    foreach (var ps in allPs)
                    {
                        if (!ps.TryGetComponent<ParticleSystemRenderer>(out var renderer)) continue;
                        streams.Clear();
                        renderer.GetActiveVertexStreams(streams);
                        if (NormalizeVertexStreams(streams)) renderer.SetActiveVertexStreams(streams);
                    }
                    rt.AllParticles = allPs;
                    // Only start/stop root-most particle systems with withChildren=true so sub-emitters remain controlled by parents.
                    var psSet = new HashSet<ParticleSystem>(allPs);
                    var subEmitters = rt.SubEmitters;
                    foreach (var ps in allPs)
                    {
                        var sub = ps.subEmitters;
                        if (!sub.enabled) continue;
                        for (int s = 0; s < sub.subEmittersCount; s++)
                        {
                            var child = sub.GetSubEmitterSystem(s);
                            if (child) subEmitters.Add(child);
                        }
                    }
                    rt.RootParticles = allPs.Where(ps =>
                    {
                        if (subEmitters.Contains(ps)) return false;
                        var parent = ps.transform.parent;
                        while (parent && parent != root.transform.parent)
                        {
                            var parentPs = parent.GetComponent<ParticleSystem>();
                            if (parentPs && psSet.Contains(parentPs)) return false;
                            parent = parent.parent;
                        }
                        return true;
                    }).ToArray();
                    rt.Trails = root.GetComponentsInChildren<TrailRenderer>(true);
                    rt.Lights = root.GetComponentsInChildren<Light>(true);
                }
                _runtime[i] = rt;
            }
        }

        internal void SampleDisplay(string action, float seconds, float elapsed)
        {
            if (display is { Length: > 0 })
            {
                uint overridden = 0;
                foreach (var layer in display)
                    if (layer.action != "*" && layer.action == action) overridden |= 1u << layer.displayLayer;
                foreach (var layer in display)
                {
                    bool startup = layer.action == "*";
                    if (startup ? (overridden & (1u << layer.displayLayer)) != 0 : layer.action != action) continue;
                    float local = (startup ? elapsed : seconds) - layer.start;
                    if (!(local >= 0f) || !layer.hold && local >= layer.emitDuration) continue;
                    float sample = layer.period > 0 ? local % layer.period : Mathf.Min(local, layer.emitDuration);
                    layer.Apply(sample, entering: false);
                }
            }
            ApplyVisibility(action, seconds);
        }

        internal void ApplyVisibility(string action = null, float seconds = 0f)
        {
            if (visibility == null) return;
            foreach (var gate in visibility) gate.Apply(action, seconds);
        }

        internal void Sample(string action, float seconds, ulong actionSequence, float deltaTime)
        {
            if (entries == null || entries.Length == 0) return;
            EnsureRuntime();
            var hasAction = !string.IsNullOrEmpty(action) && float.IsFinite(seconds);
            bool exited = !string.IsNullOrEmpty(_previousAction) &&
                (!hasAction || action != _previousAction || actionSequence != _previousSequence);

            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                var rt = _runtime[i];
                if (entry == null || !entry.root) continue;

                if (entry.embedded)
                {
                    if (rt.State != EffectState.Active) StartEntry(entry, rt, -1, 0, 0f);
                    continue;
                }

                int matchedIndex = -1;
                float matchedLocal = 0f;
                if (hasAction && entry.segments != null)
                {
                    for (int s = 0; s < entry.segments.Length; s++)
                    {
                        var seg = entry.segments[s];
                        if (seg == null || seg.onExit || seg.action != action || !seg.Selected(actionSequence)) continue;
                        var local = seconds - seg.start;
                        if (local >= 0f && local < seg.emitDuration)
                        {
                            matchedIndex = s;
                            matchedLocal = local;
                            break;
                        }
                    }
                }

                if (matchedIndex < 0 && exited)
                {
                    for (int s = 0; s < entry.segments.Length; s++)
                    {
                        var candidate = entry.segments[s];
                        if (candidate.onExit && candidate.action == _previousAction && candidate.Selected(_previousSequence))
                        {
                            StartEntry(entry, rt, s, _previousSequence, 0f);
                            break;
                        }
                    }
                }
                if (matchedIndex < 0 && rt.State == EffectState.Active && entry.segments[rt.ActiveSegmentIndex].onExit)
                {
                    SyncPose(entry, rt, entering: false);
                    rt.LastLocalTime += Mathf.Max(0f, deltaTime);
                    if (rt.LastLocalTime < entry.segments[rt.ActiveSegmentIndex].emitDuration) continue;
                }
                if (matchedIndex >= 0)
                {
                    var seg = entry.segments[matchedIndex];
                    var changed = rt.ActiveSegmentIndex != matchedIndex;
                    var previous = rt.ActiveSegmentIndex >= 0 ? entry.segments[rt.ActiveSegmentIndex] : null;
                    // Controller state changes can keep the same effect GameObject alive.
                    // Never restart a delayed burst when switching to the next clip in place.
                    var contiguous = seg.continueParticles && previous != null && previous.action == action &&
                        Mathf.Abs(previous.start + previous.emitDuration - seg.start) < .0001f;
                    var restart = rt.State != EffectState.Active ||
                        rt.ActiveSequence != actionSequence ||
                        (changed ? !contiguous : seg.replayOnLoop && matchedLocal < rt.LastLocalTime - 0.05f);
                    if (restart)
                        StartEntry(entry, rt, matchedIndex, actionSequence, matchedLocal);
                    else
                    {
                        SyncPose(entry, rt, entering: false);
                        entry.Apply(seg, matchedLocal, false, rt.SubEmitters);
                        rt.ActiveSegmentIndex = matchedIndex;
                        rt.ReleaseMaxSeconds = seg.fadeOutMaxSeconds;
                        rt.LastLocalTime = matchedLocal;
                    }
                }
                else if (rt.State == EffectState.Active)
                {
                    BeginRelease(entry, rt);
                }

                if (rt.State == EffectState.Releasing)
                {
                    SyncPose(entry, rt, entering: false);
                    rt.ReleaseElapsed += Mathf.Max(0f, deltaTime);
                    bool alive = rt.ReleaseElapsed < rt.ReleaseMaxSeconds && HasLiveVisuals(rt);
                    if (!alive)
                        FinishToIdle(entry, rt, aborted: false);
                }
            }
            _previousAction = hasAction ? action : null;
            _previousSequence = actionSequence;
        }

        internal void AbortAll()
        {
            _previousAction = null;
            ApplyVisibility();
            if (entries == null || entries.Length == 0) return;
            EnsureRuntime();
            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                if (entry == null || !entry.root) continue;
                FinishToIdle(entry, _runtime[i], aborted: true);
            }
        }

        private void StartEntry(Entry entry, RuntimeEntry rt, int segIndex, ulong actionSequence, float localTime)
        {
            if (!entry.embedded) entry.Apply(entry.segments[segIndex], localTime, true, rt.SubEmitters);
            if (!entry.root.activeSelf) entry.root.SetActive(true);
            if (!entry.embedded) SyncPose(entry, rt, entering: true);
            foreach (var trail in rt.Trails)
            {
                if (!trail) continue;
                trail.Clear();
                trail.emitting = true;
            }
            foreach (var light in rt.Lights)
                if (light) light.enabled = true;
            foreach (var ps in rt.RootParticles)
            {
                if (!ps || !ps.gameObject.activeInHierarchy) continue;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.Play(true);
            }
            rt.State = EffectState.Active;
            rt.ActiveSegmentIndex = segIndex;
            rt.ActiveSequence = actionSequence;
            rt.LastLocalTime = localTime;
            rt.ReleaseElapsed = 0f;
            rt.ReleaseMaxSeconds = entry.embedded ? 0 : entry.segments[segIndex].fadeOutMaxSeconds;
        }

        private static void BeginRelease(Entry entry, RuntimeEntry rt)
        {
            foreach (var ps in rt.RootParticles)
                if (ps) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            foreach (var trail in rt.Trails)
                if (trail) trail.emitting = false;
            foreach (var light in rt.Lights)
                if (light) light.enabled = false;
            rt.State = EffectState.Releasing;
            rt.ReleaseElapsed = 0f;
            if (rt.ReleaseMaxSeconds <= 0f || !HasLiveVisuals(rt))
                FinishToIdle(entry, rt, aborted: false);
        }

        private static void FinishToIdle(Entry entry, RuntimeEntry rt, bool aborted)
        {
            foreach (var ps in rt.RootParticles)
                if (ps) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            foreach (var trail in rt.Trails)
            {
                if (!trail) continue;
                trail.emitting = false;
                trail.Clear();
            }
            foreach (var light in rt.Lights)
                if (light) light.enabled = false;
            if (entry.root.activeSelf) entry.root.SetActive(false);
            rt.State = aborted ? EffectState.Aborted : EffectState.Idle;
            rt.ActiveSegmentIndex = -1;
            rt.ReleaseElapsed = 0f;
        }

        private static bool HasLiveVisuals(RuntimeEntry rt)
        {
            foreach (var ps in rt.AllParticles)
                if (ps && ps.IsAlive(false)) return true;
            foreach (var trail in rt.Trails)
                if (trail && trail.positionCount > 0) return true;
            return false;
        }

        private void SyncPose(Entry entry, RuntimeEntry rt, bool entering)
        {
            var anchor = entry.attachTarget ? entry.attachTarget : transform;
            var target = entry.root.transform;
            target.localScale = entry.localScale;
            switch (entry.followMode)
            {
                case FollowMode.FollowAll:
                    target.SetPositionAndRotation(
                        anchor.TransformPoint(entry.localPosition),
                        anchor.rotation * entry.localRotation);
                    break;
                case FollowMode.FollowPositionOnly:
                    target.SetPositionAndRotation(
                        anchor.position + entry.localPosition,
                        entry.localRotation);
                    break;
                case FollowMode.AttachOnSpawn:
                    if (entering)
                    {
                        rt.SpawnWorldPosition = anchor.TransformPoint(entry.localPosition);
                        rt.SpawnWorldRotation = anchor.rotation * entry.localRotation;
                    }
                    target.SetPositionAndRotation(rt.SpawnWorldPosition, rt.SpawnWorldRotation);
                    break;
            }
        }
    }
}
