using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UniHumanoid;
using Object = UnityEngine.Object;
using UniVRM10;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Katarune.Avatar
{
    // One manually evaluated graph per package. Only transforms are copied to the visible model.
    internal sealed class NativePackageMotionSampler : IDisposable
    {
        private readonly GameObject _root;
        private readonly UnityEngine.Avatar _avatar;
        private readonly Dictionary<HumanBodyBones, Transform> _bones;
        private readonly Dictionary<HumanBodyBones, Transform> _opposite = new();
        private readonly PlayableGraph _graph;
        private readonly AnimationPlayableOutput _output;
        private readonly AnimationMixerPlayable _mixer;

        private readonly OriginalAvatarBinding _original;
        private readonly AnimationLayerMixerPlayable _bodyLayerMixer;
        private readonly AnimationMixerPlayable _adjustMixer;
        private readonly AnimationMixerPlayable _auxMixer;
        private readonly AnimationPlayableOutput _auxOutput;
        private readonly AnimationMixerPlayable _adjustAuxMixer;
        private readonly AnimationPlayableOutput _adjustAuxOutput;
        private readonly List<(Transform src, Transform dst)> _body = new(), _aux = new(), _adjustAux = new();
        private Vector3[] _auxPrevPos, _auxOffsetPos;
        private Quaternion[] _auxPrevRot, _auxOffsetRot;
        private float[] _auxRemaining, _auxDuration;
        private bool _auxPrimed;
        private string _auxLastKey;

        private static Quaternion NormalizeShortest(Quaternion q)
        {
            var mag = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            if (mag < 1e-6f) return Quaternion.identity;
            var inv = (q.w < 0f ? -1f : 1f) / mag;
            return new Quaternion(q.x * inv, q.y * inv, q.z * inv, q.w * inv);
        }

        private void SmoothAuxiliary(string key, float dt)
        {
            if (!_original || _aux.Count == 0) return;
            var smoothing = MotionDefaults.Current.SmoothingSeconds;
            if (smoothing <= 0f)
            {
                _auxPrimed = false;
                return;
            }
            var count = _aux.Count;
            if (_auxPrevPos == null || _auxPrevPos.Length != count)
            {
                _auxPrevPos = new Vector3[count];
                _auxOffsetPos = new Vector3[count];
                _auxPrevRot = new Quaternion[count];
                _auxOffsetRot = new Quaternion[count];
                _auxRemaining = new float[count];
                _auxDuration = new float[count];
                _auxPrimed = false;
            }
            if (dt <= 0f || dt > .25f || !_auxPrimed)
            {
                for (var i = 0; i < count; i++)
                {
                    var dst = _aux[i].dst;
                    _auxPrevPos[i] = dst.localPosition;
                    _auxPrevRot[i] = dst.localRotation;
                    _auxRemaining[i] = 0f;
                }
                _auxLastKey = key;
                _auxPrimed = true;
                return;
            }
            var keyChanged = !string.Equals(_auxLastKey, key, StringComparison.Ordinal);
            _auxLastKey = key;
            for (var i = 0; i < count; i++)
            {
                var dst = _aux[i].dst;
                var targetPos = dst.localPosition;
                var targetRot = dst.localRotation;
                var prevPos = _auxPrevPos[i];
                var prevRot = _auxPrevRot[i];
                var angle = Quaternion.Angle(prevRot, targetRot);
                var distSq = (prevPos - targetPos).sqrMagnitude;
                if (keyChanged && (angle > 2f || distSq > 4e-6f))
                {
                    _auxOffsetRot[i] = NormalizeShortest(prevRot * Quaternion.Inverse(targetRot));
                    _auxOffsetPos[i] = prevPos - targetPos;
                    _auxDuration[i] = _auxRemaining[i] = smoothing;
                }
                if (_auxRemaining[i] > 0f)
                {
                    _auxRemaining[i] = Mathf.Max(0f, _auxRemaining[i] - dt);
                    var u = _auxDuration[i] > 0f ? _auxRemaining[i] / _auxDuration[i] : 0f;
                    var alpha = u * u * (3f - 2f * u);
                    var renderedRot = Quaternion.Slerp(Quaternion.identity, _auxOffsetRot[i], alpha) * targetRot;
                    var renderedPos = targetPos + _auxOffsetPos[i] * alpha;
                    dst.SetLocalPositionAndRotation(renderedPos, renderedRot);
                    _auxPrevPos[i] = renderedPos;
                    _auxPrevRot[i] = renderedRot;
                }
                else
                {
                    _auxPrevPos[i] = targetPos;
                    _auxPrevRot[i] = targetRot;
                }
            }
        }

        // Copy transforms only. Neither animator can invoke behaviors on the
        // displayed model, and the body uses the authored Avatar unchanged.
        private Animator CopyRig(Transform source, bool body, List<(Transform, Transform)> ground = null)
        {
            Transform Copy(Transform node, Transform parent)
            {
                var t = new GameObject(node.name).transform;
                t.SetParent(parent, false);
                t.SetLocalPositionAndRotation(node.localPosition, node.localRotation);
                t.localScale = node.localScale;
                if (body && node != source) (ground ?? _body).Add((t, node));
                foreach (Transform child in node) Copy(child, t);
                return t;
            }
            var copy = Copy(source, _root.transform);
            var animator = copy.gameObject.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (body) animator.avatar = _original.avatar;
            else foreach (var path in _original.paths)
                _aux.Add((copy.Find(path), source.Find(path)));
            return animator;
        }

        // Zero-rest shadow rig so pure delta auxiliary Adjust curves evaluate directly as offsets.
        private Animator CopyZeroRig(Transform source, string[] paths)
        {
            Transform Copy(Transform node, Transform parent)
            {
                var t = new GameObject(node.name).transform;
                t.SetParent(parent, false);
                t.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                t.localScale = Vector3.zero;
                foreach (Transform child in node) Copy(child, t);
                return t;
            }
            var copy = Copy(source, _root.transform);
            var animator = copy.gameObject.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var path in paths)
                _adjustAux.Add((copy.Find(path), source.Find(path)));
            return animator;
        }

        // The two sides of the original skeleton can have different local axes.
        // Reflect the change from bind pose in skeleton space, not the raw local rotation.
        internal readonly struct ReflectedBone
        {
            private readonly Transform _source, _target;
            private readonly Quaternion _basis, _rest;
            private readonly Vector3 _origin, _offset;

            internal ReflectedBone(Transform sourceRoot, Transform targetRoot, Transform source, Transform target, Transform reference = null)
            {
                _source = source;
                _target = target;
                if (!reference) reference = target;
                var src = Quaternion.Inverse(sourceRoot.rotation) * source.parent.rotation;
                var dst = Quaternion.Inverse(targetRoot.rotation) * reference.parent.rotation;
                _basis = Quaternion.Inverse(dst) * Reflect(src);
                _rest = Quaternion.Inverse(Reflect(source.localRotation)) *
                    Quaternion.Inverse(_basis) * reference.localRotation;
                _origin = source.localPosition;
                _offset = reference.localPosition;
            }

            private static Quaternion Reflect(Quaternion q) => new(q.x, -q.y, -q.z, q.w);

            internal void Apply(float weight, bool scale = false)
            {
                var delta = _source.localPosition - _origin;
                delta.x = -delta.x;
                var p = _offset + _basis * delta;
                var q = _basis * Reflect(_source.localRotation) * _rest;
                if (!float.IsFinite(p.sqrMagnitude) || !float.IsFinite(Quaternion.Dot(q, q)))
                    throw new InvalidDataException("原始镜像动作产生无效姿态。");
                _target.SetLocalPositionAndRotation(Vector3.Lerp(_target.localPosition, p, weight),
                    Quaternion.Slerp(_target.localRotation, q, weight));
                if (scale) TransferScale(_source, _target, weight);
            }
        }

        private readonly List<ReflectedBone> _reflectedBody = new(), _reflectedAux = new();

        private void BindReflection(List<(Transform src, Transform dst)> tracks, List<ReflectedBone> result)
        {
            var map = tracks.ToDictionary(item => item.dst, item => item.src);
            var root = _original.skeleton;
            var auxiliary = tracks == _body ? _aux.Select(pair => pair.dst).ToHashSet() : null;
            foreach (var (src, dst) in tracks)
            {
                if (auxiliary?.Contains(dst) == true) continue;
                var path = AnimationPath(dst, root);
                var other = root.Find(path);
                var sample = other && map.TryGetValue(other, out var paired) ? paired : src;
                result.Add(new ReflectedBone(_root.transform, _root.transform, sample, dst, src));
            }

            static string AnimationPath(Transform bone, Transform root)
            {
                var name = bone.name;
                if (name.Contains(" L ")) name = name.Replace(" L ", " R ");
                else if (name.Contains(" R ")) name = name.Replace(" R ", " L ");
                else if (name.EndsWith("_L", StringComparison.Ordinal)) name = name[..^1] + "R";
                else if (name.EndsWith("_R", StringComparison.Ordinal)) name = name[..^1] + "L";
                return bone.parent == root ? name : AnimationPath(bone.parent, root) + "/" + name;
            }
        }

        // The auxiliary rig carries the original local scale keys (including zero
        // for hidden attachments). Only the separate Adjust rig is zero-relative.
        private static void TransferScale(Transform src, Transform dst, float weight, bool additive = false)
        {
            var scale = src.localScale;
            if (!float.IsFinite(scale.sqrMagnitude))
                throw new InvalidDataException($"辅骨动画产生无效缩放：{src.name}");
            var value = additive ? dst.localScale + scale * weight : Vector3.Lerp(dst.localScale, scale, weight);
            if (!dst.localScale.Equals(value)) dst.localScale = value;
        }

        private static void TransferAdditive(List<(Transform src, Transform dst)> transforms, float weight, string tag = "")
        {
            if (weight <= 0f) return;
            foreach (var (src, dst) in transforms)
            {
                var dp = src.localPosition;
                var dq = NormalizeShortest(src.localRotation);
                if (!float.IsFinite(dp.sqrMagnitude) || !float.IsFinite(Quaternion.Dot(dq, dq)))
                    throw new InvalidDataException($"姿态修正辅骨产生无效增量({tag})：{src.name} pos={dp} rot={dq}");
                dst.SetLocalPositionAndRotation(
                    dst.localPosition + dp * weight,
                    NormalizeShortest(dst.localRotation * Quaternion.Slerp(Quaternion.identity, dq, weight)));
                TransferScale(src, dst, weight, additive: true);
            }
        }

        private static void Transfer(List<(Transform src, Transform dst)> transforms, float weight, string tag = "", bool scale = false)
        {
            foreach (var (src, dst) in transforms)
            {
                var p = src.localPosition;
                var q = src.localRotation;
                if (!float.IsFinite(p.sqrMagnitude) || !float.IsFinite(Quaternion.Dot(q,q)))
                    throw new InvalidDataException($"原始动画产生无效姿态({tag})：{src.name} pos={p} rot={q}");
                dst.SetLocalPositionAndRotation(Vector3.Lerp(dst.localPosition, p, weight),
                    Quaternion.Slerp(dst.localRotation, q, weight));
                if (scale) TransferScale(src, dst, weight);
            }
        }

        internal NativePackageMotionSampler(Vrm10RuntimeControlRig target, OriginalAvatarBinding binding = null)
        {
            _root = new GameObject("Package Humanoid Sampler") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                if (binding)
                {
                    _original = binding;
                    _graph = PlayableGraph.Create("Original Avatar and auxiliary");
                    _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                    var body = CopyRig(binding.skeleton, true);
                    var auxiliary = CopyRig(binding.skeleton, false);
                    _output = AnimationPlayableOutput.Create(_graph, "Body", body);
                    _auxOutput = AnimationPlayableOutput.Create(_graph, "Auxiliary", auxiliary);
                    // The prefab may be saved mid-stride. Derive symmetric axes on the
                    // hidden rigs only, then restore their authored defaults before playback.
                    foreach (var rig in new[] { body.transform, auxiliary.transform })
                    {
                        var saved = rig.GetComponentsInChildren<Transform>(true)
                            .Select(t => (t, t.localPosition, t.localRotation)).ToArray();
                        using var handler = new HumanPoseHandler(binding.avatar, rig);
                        var neutral = new HumanPose { bodyRotation = Quaternion.identity,
                            muscles = new float[HumanTrait.MuscleCount] };
                        handler.SetHumanPose(ref neutral);
                        var main = rig == body.transform;
                        BindReflection(main ? _body : _aux, main ? _reflectedBody : _reflectedAux);
                        foreach (var (bone, position, rotation) in saved)
                            bone.SetLocalPositionAndRotation(position, rotation);
                    }
                    _mixer = AnimationMixerPlayable.Create(_graph, _inputs.Length);
                    _adjustMixer = AnimationMixerPlayable.Create(_graph, _inputs.Length);
                    _bodyLayerMixer = AnimationLayerMixerPlayable.Create(_graph, 2);
                    _bodyLayerMixer.SetLayerAdditive(1, true);
                    _graph.Connect(_mixer, 0, _bodyLayerMixer, 0);
                    _graph.Connect(_adjustMixer, 0, _bodyLayerMixer, 1);
                    _bodyLayerMixer.SetInputWeight(0, 1f);
                    _bodyLayerMixer.SetInputWeight(1, 0f);
                    _output.SetSourcePlayable(_bodyLayerMixer);
                    _auxMixer = AnimationMixerPlayable.Create(_graph, _inputs.Length);
                    _auxOutput.SetSourcePlayable(_auxMixer);
                    if (binding.adjustPaths is { Length: > 0 })
                    {
                        var adjustAux = CopyZeroRig(binding.skeleton, binding.adjustPaths);
                        _adjustAuxOutput = AnimationPlayableOutput.Create(_graph, "AdjustAuxiliary", adjustAux);
                        _adjustAuxMixer = AnimationMixerPlayable.Create(_graph, _inputs.Length);
                        _adjustAuxOutput.SetSourcePlayable(_adjustAuxMixer);
                    }
                    _graph.Play();
                    return;
                }
                var original = target.GetBoneTransform(HumanBodyBones.Hips).parent;
                var copy = UnityEngine.Object.Instantiate(original.gameObject, _root.transform, false).transform;
                copy.localPosition = Vector3.zero; copy.localRotation = Quaternion.identity; copy.localScale = Vector3.one;
                var originals = original.GetComponentsInChildren<Transform>();
                var copies = copy.GetComponentsInChildren<Transform>();
                _bones = target.Bones.ToDictionary(pair => pair.Key, pair => copies[Array.IndexOf(originals, pair.Value.ControlBone)]);
                foreach (var pair in _bones)
                {
                    var name = pair.Key.ToString();
                    var other = name.StartsWith("Left", StringComparison.Ordinal) ? "Right" + name.Substring(4) :
                        name.StartsWith("Right", StringComparison.Ordinal) ? "Left" + name.Substring(5) : name;
                    if (Enum.TryParse<HumanBodyBones>(other, out var key) && _bones.TryGetValue(key, out var bone))
                        _opposite[pair.Key] = bone;
                }
                var rest = target.Bones.ToDictionary(pair => _bones[pair.Key], pair => pair.Value.InitialTargetGlobalPosition);
                foreach (var bone in copies)
                {
                    bone.localScale = Vector3.one; bone.rotation = Quaternion.identity;
                    if (rest.TryGetValue(bone, out var position)) bone.position = position;
                }
                _avatar = HumanoidLoader.BuildHumanAvatarFromMap(_root.transform, _bones.Select(pair => (pair.Value, pair.Key)));
                if (_avatar == null || !_avatar.isValid || !_avatar.isHuman) throw new InvalidDataException("无法创建原生动画采样骨架。");
                var animator = _root.AddComponent<Animator>(); animator.avatar = _avatar;
                _root.AddComponent<SourceHandGoals>().animator = animator;
                animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                _graph = PlayableGraph.Create("Package native motions"); _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                _output = AnimationPlayableOutput.Create(_graph, "Humanoid", animator);
                _mixer = AnimationMixerPlayable.Create(_graph, _inputs.Length);
                _graph.Play();
            }
            catch { Dispose(); throw; }
        }

        internal IPackageMotionSource Create(NativeMotionClipLease lease, string key = null) => new Source(this, lease.Clip, key, lease);
        internal IPackageMotionSource Create(AnimationClip clip, string key = null) => new Source(this, clip, key, null);

        private readonly List<(Transform, Transform)> _ground = new();
        internal Animator CreateGroundRig() => CopyRig(_original.skeleton, true, _ground);

        internal void ApplyGround(float dt, string key)
        {
            Transfer(_ground, 1f, key);
            SmoothAuxiliary(key, dt);
        }

        internal static AnimationClip BodyClip(IPackageMotionSource source) =>
            (source as Source)?.BodyClip;

        internal static bool IsNative(IPackageMotionSource source) => source is Source;
        internal static bool HasAuxiliary(IPackageMotionSource source) => source is Source { HasAuxiliaryTracks: true };
        internal void PrimeAuxiliary(string key) => SmoothAuxiliary(key, 0f);

        internal static bool IsMirror(IPackageMotionSource clip) => clip is Source { IsMirror: true };
        internal static IPackageMotionSource AuthoredMirror(IPackageMotionSource clip) =>
            (clip as Source)?.Mirror;

        internal bool SampleMirrored(IPackageMotionSource clip, float time, Vrm10RuntimeControlRig target)
        {
            if (clip is not Source source) return false;
            source.SamplePose(time, target, true);
            return true;
        }

        // Three outgoing clips and one target, each with up to three slope samples, plus pivot.
        private readonly (Source clip, float time, float weight)[] _inputs = new (Source, float, float)[13];
        private int _count;

        internal (float body, float auxiliary) PortWeights(int port) =>
            (_mixer.GetInputWeight(port), _auxMixer.GetInput(port).IsValid() ? _auxMixer.GetInputWeight(port) : 0f);

        internal void BeginMix() => _count = 0;

        internal void AddInput(IPackageMotionSource clip, float time, float weight)
        {
            if (weight <= 0f) return;
            for (var i = 0; i < _count; i++)
                if (_inputs[i].clip == clip)
                {
                    _inputs[i].weight += weight;
                    return;
                }
            _inputs[_count++] = (clip as Source, time, weight);
        }

        private void DisconnectMixers(int keepCount = 0)
        {
            for (int i = 0; i < _inputs.Length; i++)
            {
                if (_mixer.GetInput(i).IsValid() && (i >= keepCount || !_inputs[i].clip.Connected(i)))
                {
                    _graph.Disconnect(_mixer, i);
                    if (_original && _adjustMixer.GetInput(i).IsValid()) _graph.Disconnect(_adjustMixer, i);
                    if (_original && _auxMixer.GetInput(i).IsValid()) _graph.Disconnect(_auxMixer, i);
                    if (_original && _adjustAuxMixer.IsValid() && _adjustAuxMixer.GetInput(i).IsValid())
                        _graph.Disconnect(_adjustAuxMixer, i);
                }
            }
        }

        internal bool EvaluateMix(Vrm10RuntimeControlRig target, IPackageMotionSource mirror, float time, float weight,
            float dt = 0f, string auxKey = null)
        {
            if (mirror != null && mirror is not Source) return false;
            var total = 0f;
            for (int i = 0; i < _count; i++)
            {
                if (_inputs[i].clip == null) return false;
                total += _inputs[i].weight;
            }
            if (_count > 0)
            {
                // Disconnect stale ports before a shared clip changes slots.
                DisconnectMixers(_count);
                float adjustTotal = 0f, adjustAuxTotal = 0f;
                for (int i = 0; i < _count; i++)
                {
                    var input = _inputs[i];
                    var w = input.weight / total;
                    if (input.clip.HasAdjust) adjustTotal += w;
                    if (input.clip.HasAdjustAuxiliary) adjustAuxTotal += w;
                }
                for (int i = 0; i < _count; i++)
                {
                    var input = _inputs[i];
                    var w = input.weight / total;
                    input.clip.Connect(i, input.time, w,
                        adjustTotal > 0f ? w / adjustTotal : 0f,
                        adjustAuxTotal > 0f ? w / adjustAuxTotal : 0f);
                }
                if (_original)
                    _bodyLayerMixer.SetInputWeight(1, Mathf.Clamp01(adjustTotal));
                else
                    _output.SetSourcePlayable(_mixer);
                _inputs[0].clip.Evaluate(target, adjustAuxWeight: adjustAuxTotal);
            }
            // Reflect just the designated input, which may be an outgoing mirrored jump.
            if (mirror is Source reflected) reflected.SamplePose(time, target, true, weight);
            var ok = _count > 0 || mirror != null;
            if (ok) SmoothAuxiliary(auxKey, dt);
            return ok;
        }

        internal static AvatarSourceTracks TracksFor(IPackageMotionSource source) =>
            (source as Source)?.Tracks;

        internal static void SampleFace(IPackageMotionSource source, AvatarVrmAnimationTracks tracks, float time, float weight)
        {
            if (source is Source native) native.SampleFace(tracks, time, weight);
        }

        private sealed class Source : IPackageMotionSource
        {
            private readonly NativePackageMotionSampler _owner;
            private NativeMotionClipLease _lease;
            internal Source Mirror { get; }
            internal bool IsMirror { get; }
            internal AvatarSourceTracks Tracks => _lease?.Tracks;
            public float Duration { get; }
            internal AnimationClip BodyClip { get; }
            internal bool HasAdjust => _adjustClip != null;
            internal bool HasAdjustAuxiliary => _adjustAuxClip != null;
            internal bool HasAuxiliaryTracks => _companion != null || _adjustAuxClip != null;
            private Playable _playable, _auxiliary, _adjust, _adjustAux;
            private AnimatorOverrideController _bodyOverride, _auxOverride, _adjustOverride, _adjustAuxOverride;
            private readonly AnimationClip _companion, _adjustClip, _adjustAuxClip;
            private readonly OriginalAvatarBinding.Shape[] _shapes;
            private readonly OriginalAvatarBinding.ExpressionPhase[] _expressions;
            private readonly bool _authoredGaze;

            private float PoseTime(float time)
            {
                var seconds = Mathf.Clamp(time, 0f, Duration);
                return _owner._original ? AnimatorFrame.Seconds(seconds, BodyClip.frameRate) : seconds;
            }

            // Only instantiate the Animator for clips actually used outside the ground graph.
            private Playable CreateState(AnimationClip clip, out AnimatorOverrideController controller)
            {
                var template = Resources.Load<RuntimeAnimatorController>(AnimatorFrame.Resource);
                if (!template) throw new InvalidDataException("Missing Animator " + AnimatorFrame.Resource);
                controller = new AnimatorOverrideController(template);
                controller[AnimatorFrame.Resource] = clip;
                return AnimatorControllerPlayable.Create(_owner._graph, controller);
            }

            private void SetFrame(float time)
            {
                var seconds = PoseTime(time);
                if (!_owner._original)
                {
                    _playable.SetTime(seconds);
                    return;
                }
                if (!_playable.IsValid()) _playable = CreateState(BodyClip, out _bodyOverride);
                ((AnimatorControllerPlayable)_playable).SetFloat(AnimatorFrame.Id, Mathf.Clamp01(seconds / BodyClip.length));
                if (_companion)
                {
                    if (!_auxiliary.IsValid()) _auxiliary = CreateState(_companion, out _auxOverride);
                    ((AnimatorControllerPlayable)_auxiliary).SetFloat(AnimatorFrame.Id, Mathf.Clamp01(seconds / _companion.length));
                }
                if (_adjustClip)
                {
                    if (!_adjust.IsValid()) _adjust = CreateState(_adjustClip, out _adjustOverride);
                    ((AnimatorControllerPlayable)_adjust).SetFloat(AnimatorFrame.Id, Mathf.Clamp01(seconds / _adjustClip.length));
                }
                if (_adjustAuxClip)
                {
                    if (!_adjustAux.IsValid()) _adjustAux = CreateState(_adjustAuxClip, out _adjustAuxOverride);
                    ((AnimatorControllerPlayable)_adjustAux).SetFloat(AnimatorFrame.Id, Mathf.Clamp01(seconds / _adjustAuxClip.length));
                }
            }

            internal Source(NativePackageMotionSampler owner, AnimationClip clip, string key, NativeMotionClipLease lease)
            {
                _owner = owner; _lease = lease;
                IsMirror = key?.EndsWith("+Mirror", StringComparison.Ordinal) == true;
                Duration = clip.length;
                if (owner._original && key != null)
                {
                    var pair = Array.Find(owner._original.pairs, p => p.action == key);
                    if (pair.auxiliary || pair.adjust || pair.adjustAuxiliary)
                    {
                        if (pair.replacement) clip = pair.replacement;
                        _companion = pair.auxiliary;
                        _adjustClip = pair.adjust;
                        _adjustAuxClip = pair.adjustAuxiliary;
                        _shapes = pair.shapes;
                        _expressions = pair.expressions;
                        _authoredGaze = pair.authoredGaze;
                        if (pair.period > 0)
                        {
                            if (!OriginalAvatarBinding.CoversPeriod(clip, pair.period))
                                throw new InvalidDataException("身体与辅助骨周期不匹配 " + key);
                            Duration = pair.period;
                        }
                    }
                }
                BodyClip = clip;
                if (!owner._original)
                {
                    var playable = AnimationClipPlayable.Create(owner._graph, clip);
                    playable.SetSpeed(0);
                    playable.SetApplyFootIK(lease?.FootIK ?? false);
                    playable.SetApplyPlayableIK(lease?.Tracks != null);
                    _playable = playable;
                }
                // The companion borrows the body bundle from this source. Do not
                // mix a mirrored body with the ordinary accessory clip.
                if (key != null && lease?.Mirror && (!owner._original ||
                    Array.Exists(owner._original.pairs, p => p.action == key + "+Mirror" && (p.auxiliary || p.adjust || p.adjustAuxiliary))))
                {
                    Mirror = new Source(owner, lease.Mirror, key + "+Mirror", null);
                }
            }
            public void Sample(float time, Vrm10RuntimeControlRig target, AvatarVrmAnimationTracks tracks = null)
            {
                SamplePose(time, target, false);
                SampleFace(tracks, time, 1f);
            }

            internal void SampleFace(AvatarVrmAnimationTracks tracks, float time, float weight)
            {
                if (tracks == null || weight <= 0f) return;
                tracks.AuthoredGaze |= _authoredGaze;
                var seconds = PoseTime(time);
                ApplyShapes(_shapes, tracks, seconds, weight);
                int index = OriginalAvatarBinding.ExpressionPhase.ActiveIndex(_expressions, seconds);
                if (index < 0) return;
                var phase = _expressions[index];
                ApplyShapes(phase.shapes, tracks, seconds - phase.start, weight);
            }

            private static void ApplyShapes(OriginalAvatarBinding.Shape[] shapes, AvatarVrmAnimationTracks tracks, float seconds, float weight)
            {
                if (shapes == null) return;
                foreach (var shape in shapes)
                {
                    float neutral = shape.name.EndsWith("_Default", StringComparison.Ordinal) ? 1f : 0f;
                    var value = Mathf.Clamp01(shape.weight.Evaluate(seconds) * .01f);
                    if (!tracks.Shapes.TryGetValue(shape.name, out var current)) current = neutral;
                    tracks.Shapes[shape.name] = Mathf.Clamp01(current + (value - neutral) * weight);
                }
            }

            internal void SamplePose(float time, Vrm10RuntimeControlRig target, bool mirror, float weight = 1f)
            {
                if (_owner._original)
                {
                    _owner.DisconnectMixers();
                    Connect(0, time, 1f, HasAdjust ? 1f : 0f, HasAdjustAuxiliary ? 1f : 0f);
                    _owner._bodyLayerMixer.SetInputWeight(1, HasAdjust ? 1f : 0f);
                }
                else
                {
                    SetFrame(time);
                    _owner._output.SetSourcePlayable(_playable);
                }
                Evaluate(target, mirror, weight, HasAdjustAuxiliary ? 1f : 0f);
            }
            internal bool Connected(int port) =>
                _owner._mixer.GetInput(port).GetHandle().Equals(_playable.GetHandle());

            internal void Connect(int port, float time, float weight, float adjustWeight = 0f, float adjustAuxWeight = 0f)
            {
                SetFrame(time);
                var mixer = _owner._mixer;
                if (!Connected(port)) _owner._graph.Connect(_playable, 0, mixer, port);
                mixer.SetInputWeight(port, weight);
                if (_adjust.IsValid())
                {
                    var adjust = _owner._adjustMixer;
                    if (!adjust.GetInput(port).IsValid()) _owner._graph.Connect(_adjust, 0, adjust, port);
                    adjust.SetInputWeight(port, adjustWeight);
                }
                if (_auxiliary.IsValid())
                {
                    var aux = _owner._auxMixer;
                    if (!aux.GetInput(port).IsValid()) _owner._graph.Connect(_auxiliary, 0, aux, port);
                    aux.SetInputWeight(port, weight);
                }
                if (_adjustAux.IsValid() && _owner._adjustAuxMixer.IsValid())
                {
                    var adjustAux = _owner._adjustAuxMixer;
                    if (!adjustAux.GetInput(port).IsValid()) _owner._graph.Connect(_adjustAux, 0, adjustAux, port);
                    adjustAux.SetInputWeight(port, adjustAuxWeight);
                }
            }
            internal void Evaluate(Vrm10RuntimeControlRig target, bool mirror = false, float weight = 1f, float adjustAuxWeight = 0f)
            {
                if (adjustAuxWeight > 0f && _owner._adjustAux.Count > 0)
                    foreach (var (src, _) in _owner._adjustAux)
                    {
                        src.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                        src.localScale = Vector3.zero;
                    }
                _owner._graph.Evaluate(0);
                if (_owner._original)
                {
                    if (mirror)
                    {
                        foreach (var bone in _owner._reflectedBody) bone.Apply(weight);
                        if (_auxiliary.IsValid())
                            foreach (var bone in _owner._reflectedAux) bone.Apply(weight, scale: true);
                        return;
                    }
                    Transfer(_owner._body, weight, BodyClip.name);
                    if (_auxiliary.IsValid() || _owner._auxOutput.GetSourcePlayable().Equals((Playable)_owner._auxMixer))
                        Transfer(_owner._aux, weight, _companion ? _companion.name : "mixer", scale: true);
                    if (adjustAuxWeight > 0f && _owner._adjustAux.Count > 0)
                        TransferAdditive(_owner._adjustAux, adjustAuxWeight * weight, _adjustAuxClip ? _adjustAuxClip.name : "adjust-mixer");
                    return;
                }
                _owner._root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                foreach (var (id, source) in _owner._bones)
                {
                    var destination = target.GetBoneTransform(id);
                    var p = source.localPosition; var q = source.localRotation;
                    // This hierarchy has identity rest rotations. Mirror rotations in
                    // its sagittal plane, retaining each limb's own rest lengths.
                    if (mirror && _owner._opposite.TryGetValue(id, out var opposite))
                    {
                        q = opposite.localRotation;
                        q.y = -q.y;
                        q.z = -q.z;
                        if (id == HumanBodyBones.Hips) p.x = -p.x;
                    }
                    if (!float.IsFinite(p.x) || !float.IsFinite(p.y) || !float.IsFinite(p.z)
                        || !float.IsFinite(q.x) || !float.IsFinite(q.y) || !float.IsFinite(q.z) || !float.IsFinite(q.w))
                        throw new InvalidDataException("原生动画采样产生无效姿态。");
                    if (weight < 1f)
                    {
                        p = Vector3.Lerp(destination.localPosition, p, weight);
                        q = Quaternion.Slerp(destination.localRotation, q, weight);
                    }
                    destination.SetLocalPositionAndRotation(p, q);
                }
            }
            private static void DestroyAsset(Object asset)
            {
                if (!asset) return;
                if (Application.isPlaying) Object.Destroy(asset);
                else Object.DestroyImmediate(asset);
            }

            public void Dispose()
            {
                Mirror?.Dispose();
                if (_playable.IsValid()) _owner._graph.DestroyPlayable(_playable);
                if (_auxiliary.IsValid()) _owner._graph.DestroyPlayable(_auxiliary);
                if (_adjust.IsValid()) _owner._graph.DestroyPlayable(_adjust);
                if (_adjustAux.IsValid()) _owner._graph.DestroyPlayable(_adjustAux);
                DestroyAsset(_bodyOverride);
                DestroyAsset(_auxOverride);
                DestroyAsset(_adjustOverride);
                DestroyAsset(_adjustAuxOverride);
                _lease?.Dispose(); _lease = null;
            }
        }
        public void Dispose()
        {
            if (_graph.IsValid()) _graph.Destroy();
            if (_avatar != null) UnityEngine.Object.Destroy(_avatar);
            if (_root != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_root);
                else UnityEngine.Object.DestroyImmediate(_root);
            }
        }
    }
}
