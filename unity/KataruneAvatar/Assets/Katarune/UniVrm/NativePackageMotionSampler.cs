using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UniHumanoid;
using UniVRM10;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Katarune.Avatar
{
    internal interface IPackageMotionSource : IDisposable
    {
        float Duration { get; }
        void Sample(float time, Vrm10RuntimeControlRig target, AvatarVrmAnimationTracks tracks = null);
    }

    // A single manually evaluated graph per package. Only the normalized humanoid
    // bones are copied out; clips cannot animate components on the visible model.
    internal sealed class NativePackageMotionSampler : IDisposable
    {
        private readonly GameObject _root;
        private readonly UnityEngine.Avatar _avatar;
        private readonly Dictionary<HumanBodyBones, Transform> _bones;
        private readonly Dictionary<HumanBodyBones, Transform> _opposite = new();
        private readonly PlayableGraph _graph;
        private readonly AnimationPlayableOutput _output;
        private readonly AnimationMixerPlayable _mixer;

        internal NativePackageMotionSampler(Vrm10RuntimeControlRig target)
        {
            _root = new GameObject("Package Humanoid Sampler") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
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
                animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                _graph = PlayableGraph.Create("Package native motions"); _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                _output = AnimationPlayableOutput.Create(_graph, "Humanoid", animator);
                _mixer = AnimationMixerPlayable.Create(_graph, _inputs.Length);
                _graph.Play();
            }
            catch { Dispose(); throw; }
        }

        internal IPackageMotionSource Create(NativeMotionClipLease lease) => new Source(this, lease);
        internal IPackageMotionSource Create(AnimationClip clip) => new Source(this, clip);

        internal bool SampleMirrored(IPackageMotionSource clip, float time, Vrm10RuntimeControlRig target)
        {
            if (clip is not Source source) return false;
            source.SamplePose(time, target, true);
            return true;
        }

        // Two slope samples per gait, plus an authored start/stop/turn.
        private readonly (Source clip, float time, float weight)[] _inputs = new (Source, float, float)[5];
        private int _count;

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

        internal bool EvaluateMix(Vrm10RuntimeControlRig target, IPackageMotionSource mirror, float time, float weight)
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
                for (int i = 0; i < _inputs.Length; i++)
                    if (_mixer.GetInput(i).IsValid() && (i >= _count || !_inputs[i].clip.Connected(i)))
                        _graph.Disconnect(_mixer, i);
                for (int i = 0; i < _count; i++)
                {
                    var input = _inputs[i];
                    input.clip.Connect(i, input.time, input.weight / total);
                }
                _output.SetSourcePlayable(_mixer);
                _inputs[0].clip.Evaluate(target);
            }
            // Reflect only the incoming pose, never the already planted outgoing leg.
            if (mirror is Source reflected) reflected.SamplePose(time, target, true, weight);
            return _count > 0 || mirror != null;
        }

        private sealed class Source : IPackageMotionSource
        {
            private readonly NativePackageMotionSampler _owner;
            private NativeMotionClipLease _lease;
            private AnimationClipPlayable _playable;
            public float Duration { get; }
            internal Source(NativePackageMotionSampler owner, AnimationClip clip)
            {
                _owner = owner;
                Duration = clip.length;
                _playable = AnimationClipPlayable.Create(owner._graph, clip);
                _playable.SetSpeed(0);
                _playable.SetApplyFootIK(false);
            }
            internal Source(NativePackageMotionSampler owner, NativeMotionClipLease lease)
            {
                _owner = owner; _lease = lease;
                Duration = lease.Clip.length;
                _playable = AnimationClipPlayable.Create(owner._graph, lease.Clip);
                _playable.SetSpeed(0); _playable.SetApplyFootIK(lease.FootIK);
            }
            public void Sample(float time, Vrm10RuntimeControlRig target, AvatarVrmAnimationTracks tracks = null)
                => SamplePose(time, target, false);

            internal void SamplePose(float time, Vrm10RuntimeControlRig target, bool mirror, float weight = 1f)
            {
                _owner._output.SetSourcePlayable(_playable);
                _playable.SetTime(Mathf.Clamp(time, 0, Duration));
                Evaluate(target, mirror, weight);
            }
            internal bool Connected(int port) =>
                _owner._mixer.GetInput(port).GetHandle().Equals(_playable.GetHandle());

            internal void Connect(int port, float time, float weight)
            {
                var mixer = _owner._mixer;
                if (!Connected(port)) _owner._graph.Connect(_playable, 0, mixer, port);
                _playable.SetTime(Mathf.Clamp(time, 0f, Duration));
                mixer.SetInputWeight(port, weight);
            }
            internal void Evaluate(Vrm10RuntimeControlRig target, bool mirror = false, float weight = 1f)
            {
                _owner._graph.Evaluate(0);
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
            public void Dispose()
            {
                if (_playable.IsValid()) _owner._graph.DestroyPlayable(_playable);
                _lease?.Dispose(); _lease = null;
            }
        }
        public void Dispose()
        {
            if (_graph.IsValid()) _graph.Destroy();
            if (_avatar != null) UnityEngine.Object.Destroy(_avatar);
            if (_root != null) UnityEngine.Object.Destroy(_root);
        }
    }
}
