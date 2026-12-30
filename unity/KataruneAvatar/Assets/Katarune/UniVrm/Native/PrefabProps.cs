using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Katarune.Avatar
{
    // Play only tracks baked into the character prefab.
    [DisallowMultipleComponent]
    public sealed class PrefabProps : MonoBehaviour
    {
        [Serializable]
        public sealed class Item
        {
            public GameObject model;
            public Texture2D[] textures;
            public Transform attachTarget;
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

            internal static void SampleAll(BoneTrack[] tracks, float time, float duration, float sampleRate)
            {
                var end = duration * sampleRate;
                var last = Mathf.RoundToInt(end);
                var frame = Mathf.Clamp(time * sampleRate, 0f, last);
                var a = Mathf.FloorToInt(frame);
                var b = Mathf.Min(a + 1, last);
                // BakePropBoneTracks clamps a rounded-up last sample to the actual exit time.
                var fraction = frame - a;
                if (a == last - 1 && end < last) fraction /= end - a;
                foreach (var track in tracks) track.Sample(a, b, fraction);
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
        public sealed class RendererSwitch
        {
            public Renderer target;
            public AnimationCurve visible;
        }

        [Serializable]
        public sealed class Segment
        {
            public string action;
            public float start, duration;
            public float sampleRate;
            public BoneTrack[] bones = Array.Empty<BoneTrack>();
            public RendererSwitch[] switches = Array.Empty<RendererSwitch>();
            public AnimationCurve[] translation, rotation;
            public Vector3 scale = Vector3.one;
            public AnimationCurve visibility;

            internal void Validate(Transform root)
            {
                if (string.IsNullOrEmpty(action) || !float.IsFinite(start + duration) || start < 0 || duration <= 0)
                    throw new InvalidDataException("道具动画时间无效。");
                if (switches != null)
                    foreach (var gate in switches)
                        if (gate == null || !gate.target || !gate.target.transform.IsChildOf(root) ||
                            gate.visible == null || gate.visible.length == 0 ||
                            gate.visible.keys.Any(k => !float.IsFinite(k.time) || !float.IsFinite(k.value)))
                            throw new InvalidDataException("道具渲染器显隐轨道无效。");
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
                if (switches != null)
                    foreach (var gate in switches)
                    {
                        bool visible = gate.visible.Evaluate(time) >= .5f;
                        if (gate.target.enabled != visible) gate.target.enabled = visible;
                    }
                if (bones is { Length: > 0 })
                {
                    BoneTrack.SampleAll(bones, time, duration, sampleRate);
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
                if (item == null || !item.model || item.model.activeSelf ||
                    item.model.transform == transform || !item.model.transform.IsChildOf(transform) ||
                    hips.IsChildOf(item.model.transform) || !seen.Add(item.model) ||
                    (item.attachTarget && (!item.attachTarget.IsChildOf(transform) || item.attachTarget.IsChildOf(item.model.transform))) ||
                    !item.model.GetComponentInChildren<Renderer>(true) ||
                    item.textures == null || item.textures.Length is 0 or > 64 || item.textures.Any(t => !t))
                    throw new InvalidDataException("请检查人物专属道具的模型与贴图。");
                if (item.segments == null || item.segments.Length > 16)
                    throw new InvalidDataException("道具动画片段无效。");
                if (item.segments.Length == 0) continue;
                if (!item.motionRoot || !item.motionRoot.IsChildOf(item.model.transform) ||
                    (item.scaleBone && !item.scaleBone.IsChildOf(item.motionRoot)))
                    throw new InvalidDataException("道具动画节点无效。");
                foreach (var segment in item.segments)
                {
                    if (segment == null) throw new InvalidDataException("缺少道具动画片段。");
                    segment.Validate(item.motionRoot);
                }
            }
        }

        internal void Sample(string action, float seconds)
        {
            if (!float.IsFinite(seconds)) action = null;
            foreach (var item in items)
            {
                var active = false;
                foreach (var segment in item.segments)
                {
                    var local = seconds - segment.start;
                    if (segment.action != action || local < 0 || local >= segment.duration) continue;
                    active = segment.Apply(item, local);
                    break;
                }
                if (active && item.attachTarget)
                    item.model.transform.SetPositionAndRotation(item.attachTarget.position, item.attachTarget.rotation);
                if (item.model.activeSelf != active) item.model.SetActive(active);
            }
        }
    }
}
