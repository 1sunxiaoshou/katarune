using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Katarune.Avatar
{
    // Only the local prefab owns the meshes, textures, anchors and timings.
    // Incoming actions never supply transform paths or object references.
    [DisallowMultipleComponent]
    public sealed class PrefabProps : MonoBehaviour
    {
        [Serializable]
        public sealed class Item
        {
            public GameObject model;
            public Texture2D[] textures;
            public string action;
            public float start, end;
            public Transform anchor, other;
            public Vector3 offset;
            public Transform motionRoot, scaleBone;
            public Segment[] segments = Array.Empty<Segment>();
        }

        // Resolve every bone in the Editor. Only local transforms inside this
        // prop can be sampled, never arbitrary clip bindings or events.
        [Serializable]
        public sealed class BoneTrack
        {
            public Transform target;
            public Vector3[] positions, scales;
            public Quaternion[] rotations;

            internal void Validate(Transform root, int count)
            {
                bool Length(Array values) => values != null && (values.Length == 1 || values.Length == count);
                if (!target || !target.IsChildOf(root) || !Length(positions) || !Length(rotations) || !Length(scales) ||
                    positions.Any(p => !float.IsFinite(p.sqrMagnitude)) || scales.Any(s => !float.IsFinite(s.sqrMagnitude)) ||
                    rotations.Any(q => !(Mathf.Abs(Quaternion.Dot(q, q) - 1f) < .001f)))
                    throw new InvalidDataException("道具骨骼或采样数据无效。");
            }

            internal void Sample(int a, int b, float t)
            {
                target.SetLocalPositionAndRotation(
                    positions.Length == 1 ? positions[0] : Vector3.Lerp(positions[a], positions[b], t),
                    rotations.Length == 1 ? rotations[0] : Quaternion.Slerp(rotations[a], rotations[b], t));
                target.localScale = scales.Length == 1 ? scales[0] : Vector3.Lerp(scales[a], scales[b], t);
            }
        }

        [Serializable]
        public sealed class Segment
        {
            public string action;
            public float start, duration;
            public float sampleRate;
            public BoneTrack[] bones = Array.Empty<BoneTrack>();
            public AnimationCurve[] translation, rotation;
            public Vector3 scale = Vector3.one;
            public AnimationCurve visibility;

            internal void Validate(Transform root)
            {
                if (string.IsNullOrEmpty(action) || !float.IsFinite(start + duration) || start < 0 || duration <= 0)
                    throw new InvalidDataException("道具动画时间无效。");
                if (bones is { Length: > 0 })
                {
                    if (bones.Length > 256 || !(sampleRate > 0 && sampleRate <= 240) || duration * sampleRate > 65535 ||
                        bones.Any(b => b == null) || bones.Select(b => b.target).Distinct().Count() != bones.Length)
                        throw new InvalidDataException("道具骨骼采样配置无效。");
                    var count = Mathf.RoundToInt(duration * sampleRate) + 1;
                    foreach (var bone in bones) bone.Validate(root, count);
                    return;
                }
                if (!float.IsFinite(scale.sqrMagnitude) || translation?.Length != 3 || rotation?.Length != 4 ||
                    translation.Concat(rotation).Append(visibility).Any(c => c == null || c.length == 0 ||
                        c.keys.Any(k => !float.IsFinite(k.time) || !float.IsFinite(k.value))))
                    throw new InvalidDataException("道具动画曲线无效。");
            }

            internal bool Apply(Item item, float time)
            {
                if (bones is { Length: > 0 })
                {
                    var last = Mathf.RoundToInt(duration * sampleRate);
                    var frame = Mathf.Clamp(time * sampleRate, 0, last);
                    var a = Mathf.FloorToInt(frame);
                    var b = Mathf.Min(a + 1, last);
                    foreach (var bone in bones) bone.Sample(a, b, frame - a);
                    return true;
                }
                var weight = Mathf.Clamp01(visibility.Evaluate(time));
                if (!(weight > .001f)) return false;
                var root = item.motionRoot;
                root.localPosition = new Vector3(translation[0].Evaluate(time), translation[1].Evaluate(time), translation[2].Evaluate(time));
                root.localRotation = new Quaternion(rotation[0].Evaluate(time), rotation[1].Evaluate(time),
                    rotation[2].Evaluate(time), rotation[3].Evaluate(time)).normalized;
                root.localScale = Vector3.one * weight;
                if (item.scaleBone) item.scaleBone.localScale = scale;
                return true;
            }
        }

        public Item[] items = Array.Empty<Item>();
        internal void Validate(Transform hips)
        {
            var seen = new HashSet<GameObject>();
            if (items == null || items.Length is 0 or > 32)
                throw new InvalidDataException("道具列表无效。");
            foreach (var item in items)
            {
                if (item == null || !item.model || item.model.activeSelf || item.model.transform.parent != transform ||
                    hips.IsChildOf(item.model.transform) || !seen.Add(item.model) ||
                    !item.model.GetComponentInChildren<Renderer>(true) ||
                    item.textures == null || item.textures.Length is 0 or > 64 || item.textures.Any(t => !t))
                    throw new InvalidDataException("请检查人物专属道具的模型与贴图。");
                if (item.segments is { Length: > 0 })
                {
                    if (item.segments.Length > 16 || !string.IsNullOrEmpty(item.action) ||
                        !item.motionRoot || !item.motionRoot.IsChildOf(item.model.transform) ||
                        (item.scaleBone && !item.scaleBone.IsChildOf(item.motionRoot)))
                        throw new InvalidDataException("道具动画节点无效。");
                    foreach (var segment in item.segments)
                    {
                        if (segment == null) throw new InvalidDataException("缺少道具动画片段。");
                        segment.Validate(item.motionRoot);
                    }
                    continue;
                }
                if (string.IsNullOrEmpty(item.action)) continue;
                if (!item.anchor || !item.anchor.IsChildOf(transform) || (item.other && !item.other.IsChildOf(transform)) ||
                    !float.IsFinite(item.offset.sqrMagnitude) || !float.IsFinite(item.start) || !float.IsFinite(item.end) ||
                    item.start < 0 || item.end <= item.start)
                    throw new InvalidDataException("请检查人物专属道具的挂点与时间。");
            }
        }

        internal void Sample(string action, float seconds)
        {
            if (!float.IsFinite(seconds)) action = null;
            foreach (var item in items)
            {
                if (item.segments is { Length: > 0 })
                {
                    var active = false;
                    foreach (var segment in item.segments)
                    {
                        var local = seconds - segment.start;
                        if (segment.action != action || local < 0 || local >= segment.duration) continue;
                        active = segment.Apply(item, local);
                        break;
                    }
                    if (item.model.activeSelf != active) item.model.SetActive(active);
                    continue;
                }
                var visible = !string.IsNullOrEmpty(action) && item.action == action &&
                    seconds >= item.start && seconds < item.end;
                if (visible)
                {
                    var origin = item.other ? (item.anchor.position + item.other.position) * .5f : item.anchor.position;
                    var prop = item.model.transform;
                    prop.position = origin + transform.TransformVector(item.offset);
                    var weight = Mathf.Min(seconds - item.start, item.end - seconds) / .18f;
                    prop.localScale = Vector3.one * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(weight));
                }
                if (item.model.activeSelf != visible) item.model.SetActive(visible);
            }
        }
    }
}
