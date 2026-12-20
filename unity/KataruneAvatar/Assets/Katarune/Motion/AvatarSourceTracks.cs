using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Katarune.Avatar
{
    // Player bundles do not expose the same editor curves through SampleAnimation.
    // Keep the bindings and keys independently of the Humanoid projection.
    [PreferBinarySerialization]
    public sealed class AvatarSourceTracks : ScriptableObject
    {
        internal const string Address = "source-tracks";
        [Serializable]
        public sealed class Curve
        {
            public string path, component, property;
            public AnimationCurve keys;
            public float[] samples;

            internal float Evaluate(Frame frame)
            {
                if (samples.Length == 0) return keys.Evaluate(frame.seconds);
                if (samples.Length == 1) return samples[0];
                return Mathf.LerpUnclamped(samples[frame.left], samples[frame.right], frame.weight);
            }
        }

        // Unweighted, zero-slope Hermite curves on a shared timeline have the
        // same smoothstep weight. Look up the enclosing keys once per clip.
        internal readonly struct Frame
        {
            internal readonly float seconds, weight;
            internal readonly int left, right;

            internal Frame(float[] times, float t)
            {
                seconds = t;
                int index = Array.BinarySearch(times, t);
                right = index >= 0 ? index : Mathf.Min(~index, times.Length - 1);
                left = index >= 0 ? index : Mathf.Max(0, right - 1);
                weight = left == right ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(times[left], times[right], t));
            }
        }

        internal sealed class BoneCurves
        {
            internal readonly Curve[] axes = new Curve[10];
            internal bool HasRotation => axes[0] != null && axes[1] != null && axes[2] != null && axes[3] != null;
            private float Value(int axis, int index)
            {
                var samples = axes[axis].samples;
                return samples[samples.Length == 1 ? 0 : index];
            }

            private Quaternion Key(int i) => new(Value(0, i), Value(1, i), Value(2, i), Value(3, i));

            internal Quaternion Rotation(Frame t)
            {
                // Dense exporters can flip all four signs when w crosses zero.
                // Interpolating the components independently then crosses the
                // zero quaternion and can drop a whole chain for a frame.
                if (axes[0].samples.Length != 0 && axes[1].samples.Length != 0 &&
                    axes[2].samples.Length != 0 && axes[3].samples.Length != 0)
                {
                    var a = Key(t.left);
                    var b = Key(t.right);
                    if (Quaternion.Dot(a, b) < 0f) b = new Quaternion(-b.x, -b.y, -b.z, -b.w);
                    return new Quaternion(Mathf.LerpUnclamped(a.x, b.x, t.weight), Mathf.LerpUnclamped(a.y, b.y, t.weight),
                        Mathf.LerpUnclamped(a.z, b.z, t.weight), Mathf.LerpUnclamped(a.w, b.w, t.weight));
                }
                return new Quaternion(axes[0].Evaluate(t), axes[1].Evaluate(t), axes[2].Evaluate(t), axes[3].Evaluate(t));
            }

            internal float At(int axis, Frame time, float fallback) => axes[axis]?.Evaluate(time) ?? fallback;
        }

        [Serializable]
        public sealed class Part
        {
            public string name;
            public float seconds, bodySeconds;
            public Curve[] curves;
            public float[] times;
            private Dictionary<string, BoneCurves> _bones;

            // Some dense exports append a duplicate sample one frame beyond
            // the closing key. Only skip an actual hold at a closed loop.
            internal float StandbyPeriod()
            {
                if (times.Length < 4 || times[0] != 0f) return seconds;
                var step = times[^1] - times[^2];
                if (Mathf.Abs(step - (times[^2] - times[^3])) > .0001f ||
                    Mathf.Abs(times[^1] - seconds) > step + .0001f) return seconds;
                bool moving = false;
                foreach (var curve in curves)
                {
                    var values = curve.samples;
                    // Some static channels extend one key past the dense
                    // timeline. A sparse moving curve must keep its own tail.
                    if (values.Length == 0)
                    {
                        var keys = curve.keys;
                        for (int i = 0; i < keys.length; ++i)
                            if (keys[i].value != keys[0].value || keys[i].inTangent != 0f ||
                                keys[i].outTangent != 0f) return seconds;
                        continue;
                    }
                    if (values.Length == 1) continue;
                    if (values[^1] != values[^2] || Mathf.Abs(values[^2] - values[0]) > .002f) return seconds;
                    moving |= values[^3] != values[^2];
                }
                return moving ? times[^2] : seconds;
            }

            internal BoneCurves Find(string path, string alias)
            {
                if (_bones == null)
                {
                    _bones = new Dictionary<string, BoneCurves>(StringComparer.Ordinal);
                    foreach (var c in curves)
                    {
                        if (c.component != typeof(Transform).FullName) continue;
                        int axis = c.property switch {
                            "m_LocalRotation.x" => 0, "m_LocalRotation.y" => 1,
                            "m_LocalRotation.z" => 2, "m_LocalRotation.w" => 3,
                            "m_LocalPosition.x" => 4, "m_LocalPosition.y" => 5, "m_LocalPosition.z" => 6,
                            "m_LocalScale.x" => 7, "m_LocalScale.y" => 8, "m_LocalScale.z" => 9,
                            _ => -1
                        };
                        if (axis < 0) continue;
                        if (!_bones.TryGetValue(c.path, out var bone)) _bones.Add(c.path, bone = new BoneCurves());
                        bone.axes[axis] = c;
                    }
                }
                if (_bones.TryGetValue(path, out var direct)) return direct;
                return _bones.TryGetValue(alias, out var hashed) ? hashed : null;
            }
        }

        public Part[] parts;
        public float cycleOffset;

        internal void Validate(float bodyLength)
        {
            if (parts == null || parts.Length is not (1 or 3) || !float.IsFinite(cycleOffset))
                throw new InvalidDataException("原始动画分段无效。");
            float length = 0;
            foreach (var p in parts)
            {
                if (p == null || !(p.seconds > 0 && p.seconds <= 3600) || p.curves == null || p.curves.Length is 0 or > 65536)
                    throw new InvalidDataException("原始动画片段无效。");
                if (p.times == null || p.times.Length == 0) throw new InvalidDataException("原始曲线缺少时间表。");
                for (int i = 0; i < p.times.Length; i++)
                    if (!float.IsFinite(p.times[i]) || (i > 0 && p.times[i] <= p.times[i-1]))
                        throw new InvalidDataException("原始曲线时间无效。");
                foreach (var c in p.curves)
                    if (c == null || c.path == null || string.IsNullOrEmpty(c.component) || string.IsNullOrEmpty(c.property) ||
                        c.samples == null || (c.samples.Length == 0 ? c.keys == null :
                            c.samples.Length != 1 && c.samples.Length != p.times.Length))
                        throw new InvalidDataException("原始曲线绑定无效。");
                if (!(p.bodySeconds > 0 && p.bodySeconds <= 3600)) throw new InvalidDataException("原始轨道时间边界无效。");
                length += p.bodySeconds;
            }
            if (bodyLength > 0 && Mathf.Abs(bodyLength - length) > .002f)
                throw new InvalidDataException("原始动画与身体时长不匹配。");
        }

        internal int Locate(ref float seconds)
        {
            if (cycleOffset != 0f)
                seconds = Mathf.Repeat(seconds + parts[0].bodySeconds * cycleOffset, parts[0].bodySeconds);
            for (int i = 0; i < parts.Length - 1; i++)
            {
                if (seconds < parts[i].bodySeconds) return i;
                seconds -= parts[i].bodySeconds;
            }
            return parts.Length - 1;
        }
    }
}
