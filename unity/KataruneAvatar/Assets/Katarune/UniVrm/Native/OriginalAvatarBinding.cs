using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UniHumanoid;
using UnityEngine;

namespace Katarune.Avatar
{
    // The prefab carries the original Avatar and its accessory clips. The body
    // clip stays in the common body library. No version or filename matching.
    [DisallowMultipleComponent]
    public sealed class OriginalAvatarBinding : MonoBehaviour
    {
        [Serializable]
        public struct Shape
        {
            public string name;
            public AnimationCurve weight;
        }

        [Serializable]
        public struct ExpressionPhase
        {
            public float start;
            public Shape[] shapes;

            internal static int ActiveIndex(ExpressionPhase[] phases, float seconds)
            {
                if (phases != null)
                    for (int i = phases.Length - 1; i >= 0; i--)
                        if (seconds >= phases[i].start) return i;
                return -1;
            }
        }

        [Serializable]
        public struct Pair
        {
            public string action;
            public AnimationClip auxiliary;
            public AnimationClip replacement;
            public AnimationClip adjust;
            public AnimationClip adjustAuxiliary;
            public float period;
            public Shape[] shapes;
            public bool authoredGaze;
            public ExpressionPhase[] expressions;
        }

        [Serializable]
        public struct SpeedChange
        {
            public string action;
            public float time, value;
        }

        [Serializable]
        public sealed class SpeedLayer
        {
            public string parameter;
            public float speed, defaultValue, duration, sampleRate;
            public SpeedChange[] changes;
            public PrefabProps.BoneTrack[] tracks;
            [NonSerialized] private string _action;
            [NonSerialized] private ulong _sequence;
            [NonSerialized] private double _origin, _phase;

            internal void Validate(Transform skeleton, Transform hips)
            {
                if (string.IsNullOrWhiteSpace(parameter) || !float.IsFinite(speed + defaultValue + duration) ||
                    !(speed > 0 && defaultValue >= 0 && duration > 0 && sampleRate > 0 && sampleRate <= 240) ||
                    duration * sampleRate > 65535 || tracks == null || tracks.Length == 0 || tracks.Length > 256 ||
                    changes == null || changes.Length > 2048)
                    throw new InvalidDataException("附加动画层时钟无效。");
                var last = new Dictionary<string, float>(StringComparer.Ordinal);
                foreach (var c in changes)
                {
                    if (string.IsNullOrEmpty(c.action) || !float.IsFinite(c.value + c.time) || c.value < 0 || c.time < 0 ||
                        last.TryGetValue(c.action, out var t) && c.time < t)
                        throw new InvalidDataException("附加动画层参数无效。");
                    last[c.action] = c.time;
                }
                foreach (var track in tracks)
                {
                    if (track == null || !track.target || hips.IsChildOf(track.target))
                        throw new InvalidDataException("附加动画层不能覆盖角色根节点。");
                    track.Validate(skeleton, Mathf.RoundToInt(duration * sampleRate) + 1);
                }
            }

            // Only authored speed changes follow action time. The base layer keeps
            // running when the body enters another phase or wraps its own loop.
            internal float Sample(string action, float seconds, ulong sequence, float delta)
            {
                var hasChanges = false;
                if (!string.IsNullOrEmpty(action) && float.IsFinite(seconds))
                    foreach (var change in changes)
                        if (change.action == action) { hasChanges = true; break; }
                if (!hasChanges)
                {
                    _action = null;
                    _phase += (double)speed * defaultValue * Math.Max(0f, delta);
                }
                else
                {
                    if (_action != action || _sequence != sequence)
                    {
                        _origin = _phase;
                        _action = action;
                        _sequence = sequence;
                    }
                    double integrated = 0;
                    float previous = 0, rate = defaultValue;
                    foreach (var change in changes)
                    {
                        if (change.action != action || change.time > seconds) continue;
                        integrated += (double)(change.time - previous) * rate;
                        previous = change.time;
                        rate = change.value;
                    }
                    _phase = _origin + speed * (integrated + (double)Math.Max(0, seconds - previous) * rate);
                }
                _phase %= duration;
                PrefabProps.BoneTrack.SampleAll(tracks, (float)_phase, duration, sampleRate);
                return (float)_phase;
            }
        }

        public SpeedLayer[] speedLayers = Array.Empty<SpeedLayer>();

        [Serializable]
        internal struct VrmaBone
        {
            public HumanBodyBones id;
            public Vector3 rootPosition;
            public Quaternion rootRotation;
            public Quaternion localRotation;
        }

        public UnityEngine.Avatar avatar;
        public Transform skeleton;
        public string[] paths;
        public string[] adjustPaths;
        public Pair[] pairs;
        public string bodyType;

        [Serializable]
        public sealed class StartMotion
        {
            public AnimationCurve forward;
            public float cycleSpeed;

            internal float Distance(float from, float to, float speed) =>
                (forward.Evaluate(to) - forward.Evaluate(from)) * (speed / cycleSpeed);

            internal void Validate()
            {
                if (forward == null || forward.length < 2 || !float.IsFinite(cycleSpeed) || cycleSpeed <= 0f)
                    throw new InvalidDataException("起步位移曲线或循环速度无效。");
                foreach (var key in forward.keys)
                    if (!float.IsFinite(key.value) || !float.IsFinite(key.time))
                        throw new InvalidDataException("起步位移曲线包含无效关键帧。");
            }
        }

        public StartMotion runStart, sprintStart;
        [SerializeField, HideInInspector] internal VrmaBone[] vrmaPose;

        public Transform GetBone(HumanBodyBones bone) => GetComponent<Humanoid>().GetBoneTransform(bone);

        // In the restored Avatar the two thumbs are auxiliary tracks. VRMA
        // animates them as humanoid bones, without changing native track ownership.
        internal static List<(Transform bone, HumanBodyBones id)> VrmaBones(Humanoid human)
        {
            var bones = human.BoneMap.ToList();
            void AddThumb(Transform hand, string name, HumanBodyBones first, HumanBodyBones middle, HumanBodyBones tip)
            {
                if (!hand || human.GetBoneTransform(first) || human.GetBoneTransform(middle) || human.GetBoneTransform(tip))
                    return;
                var a = hand.Find(name);
                var b = a ? a.Find(name + "1") : null;
                var c = b ? b.Find(name + "2") : null;
                if (!c) return;
                bones.Add((a, first));
                bones.Add((b, middle));
                bones.Add((c, tip));
            }
            AddThumb(human.LeftHand, "Bip001 L Finger0", HumanBodyBones.LeftThumbProximal,
                HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal);
            AddThumb(human.RightHand, "Bip001 R Finger0", HumanBodyBones.RightThumbProximal,
                HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal);
            return bones;
        }

        // Unity can retain the exported terminal sample in the body clip but omit
        // it from the bundled transform clip. Both must cover the same authored window.
        internal static bool CoversPeriod(AnimationClip clip, float period)
        {
            var tail = (clip.length - period) * clip.frameRate;
            return clip.frameRate > 0 && (Mathf.Abs(tail) < .01f || Mathf.Abs(tail - 1) < .01f);
        }

        internal void Validate(Humanoid human)
        {
            if (!avatar || !avatar.isValid || !avatar.isHuman || !skeleton ||
                !skeleton.IsChildOf(transform) || !human.Hips.IsChildOf(skeleton) ||
                paths == null || paths.Length > 1024 || paths.Distinct().Count() != paths.Length ||
                pairs == null || pairs.Length > 288 || pairs.Select(p => p.action).Distinct().Count() != pairs.Length)
                throw new InvalidDataException("原始 Avatar 绑定无效。");
            if (speedLayers is { Length: > 32 } || speedLayers?.Any(layer => layer == null) == true)
                throw new InvalidDataException("附加动画层配置无效。");
            if (speedLayers != null)
                foreach (var layer in speedLayers) layer.Validate(skeleton, human.Hips);
            // Older packages have no VRMA calibration. Never accept a partial one.
            if (vrmaPose is { Length: > 0 })
            {
                static bool Unit(Quaternion q) => Mathf.Abs(Quaternion.Dot(q, q) - 1f) < .001f;
                if (vrmaPose.Length > (int)HumanBodyBones.LastBone ||
                    !vrmaPose.Select(b => b.id).OrderBy(id => id).SequenceEqual(
                        VrmaBones(human).Select(b => b.id).OrderBy(id => id)) ||
                    vrmaPose.Any(b => !Unit(b.localRotation) || !Unit(b.rootRotation) ||
                        !float.IsFinite(b.rootPosition.sqrMagnitude) ||
                        b.id == HumanBodyBones.Hips && b.rootPosition.y <= 0f))
                    throw new InvalidDataException("原始 Avatar 的 VRMA 标准姿势无效。");
            }
            foreach (var path in paths)
            {
                var bone = string.IsNullOrWhiteSpace(path) ? null : skeleton.Find(path);
                if (!bone || bone == skeleton || !bone.IsChildOf(skeleton) || human.TryGetBoneForTransform(bone, out _))
                    throw new InvalidDataException("辅骨路径缺失或覆盖人体骨骼：" + path);
            }
            if (adjustPaths is { Length: > 0 })
            {
                if (adjustPaths.Length > 1024 || adjustPaths.Distinct().Count() != adjustPaths.Length)
                    throw new InvalidDataException("姿态修正辅骨路径无效。");
                foreach (var path in adjustPaths)
                {
                    var bone = string.IsNullOrWhiteSpace(path) ? null : skeleton.Find(path);
                    if (!bone || bone == skeleton || !bone.IsChildOf(skeleton) || human.TryGetBoneForTransform(bone, out _))
                        throw new InvalidDataException("姿态修正辅骨路径缺失或覆盖人体骨骼：" + path);
                }
            }
            static bool InvalidShapes(Shape[] shapes) => shapes is { Length: > 256 } || shapes != null &&
                (shapes.Select(s => s.name).Distinct().Count() != shapes.Length ||
                 shapes.Any(s => string.IsNullOrWhiteSpace(s.name) || s.name.Length > 128 ||
                     s.weight == null || s.weight.length is < 1 or > 36000 ||
                     s.weight.keys.Any(k => !float.IsFinite(k.time) || !float.IsFinite(k.value) ||
                         float.IsNaN(k.inTangent) || float.IsNaN(k.outTangent))));

            foreach (var pair in pairs)
            {
                var previous = -1f;
                if (pair.expressions is { Length: > 0 })
                {
                    if (pair.expressions.Length > 128) throw new InvalidDataException("表情分段过多：" + pair.action);
                    foreach (var phase in pair.expressions)
                    {
                        if (!float.IsFinite(phase.start) || phase.start < 0f || phase.start <= previous || phase.start >= pair.period ||
                            phase.shapes == null || InvalidShapes(phase.shapes) ||
                            pair.shapes != null && phase.shapes.Select(s => s.name).Intersect(pair.shapes.Select(s => s.name)).Any())
                            throw new InvalidDataException("表情分段无效：" + pair.action);
                        previous = phase.start;
                    }
                }
                if (string.IsNullOrWhiteSpace(pair.action) || (!pair.auxiliary && !pair.adjust && !pair.adjustAuxiliary) ||
                    InvalidShapes(pair.shapes) ||
                    pair.replacement && (pair.replacement.legacy || !pair.replacement.isHumanMotion ||
                        pair.replacement.events.Length != 0 ||
                        (pair.auxiliary && pair.replacement.frameRate != pair.auxiliary.frameRate) ||
                        !CoversPeriod(pair.replacement, pair.period) ||
                        (pair.auxiliary && !CoversPeriod(pair.auxiliary, pair.period))) ||
                    pair.auxiliary && (pair.auxiliary.legacy || pair.auxiliary.humanMotion || pair.auxiliary.events.Length != 0 ||
                        pair.period > pair.auxiliary.length + 0.001f) ||
                    pair.adjust && (pair.adjust.legacy || !pair.adjust.isHumanMotion || pair.adjust.events.Length != 0 ||
                        !CoversPeriod(pair.adjust, pair.period)) ||
                    pair.adjustAuxiliary && (pair.adjustAuxiliary.legacy || pair.adjustAuxiliary.humanMotion ||
                        pair.adjustAuxiliary.events.Length != 0 || !CoversPeriod(pair.adjustAuxiliary, pair.period)) ||
                    !float.IsFinite(pair.period) || pair.period < 0)
                    throw new InvalidDataException("辅骨动作无效：" + pair.action);
            }
        }
    }
}
