using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Katarune.Avatar
{
    [DisallowMultipleComponent, AddComponentMenu("Katarune/Katarune Character")]
    public sealed class KataruneCharacter : MonoBehaviour
    {
        public enum Channel
        {
            Happy, Relaxed, Sad, Angry, Surprised, Blink,
            Aa, Ih, Ou, Ee, Oh, LookLeft, LookRight, LookUp, LookDown
        }

        [Serializable]
        public struct Binding
        {
            public Channel channel;
            public SkinnedMeshRenderer renderer;
            public string shape;
            [Range(0, 100)] public float weight;
        }

        public Binding[] bindings = Array.Empty<Binding>();
        public Vector2 eyeRange = new(18f, 10f);
        public Transform leftEyePivot, rightEyePivot;

        // Optional mesh choice only for shapes whose names occur on multiple renderers.
        [Serializable]
        public struct ShapeTarget
        {
            public SkinnedMeshRenderer renderer;
            public string shape;
        }

        public ShapeTarget[] shapeTargets = Array.Empty<ShapeTarget>();
        // Absolute poses on a mesh replace its neutral pose. Opt in per mesh,
        // leaving ordinary additive blend shapes on other characters untouched.
        public ShapeTarget[] absolutePoseDefaults = Array.Empty<ShapeTarget>();

        internal Dictionary<string, SkinnedMeshRenderer> ExpressionSources()
        {
            var sources = new Dictionary<string, SkinnedMeshRenderer>(StringComparer.Ordinal);
            foreach (var mesh in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!mesh.sharedMesh) continue;
                for (int i = 0; i < mesh.sharedMesh.blendShapeCount; i++)
                {
                    var name = mesh.sharedMesh.GetBlendShapeName(i);
                    if (!sources.TryAdd(name, mesh)) sources[name] = null;
                }
            }
            var selected = new HashSet<string>();
            foreach (var target in shapeTargets)
            {
                var mesh = target.renderer;
                if (!mesh || !mesh.transform.IsChildOf(transform) || !mesh.sharedMesh ||
                    string.IsNullOrWhiteSpace(target.shape) || mesh.sharedMesh.GetBlendShapeIndex(target.shape) < 0 ||
                    !selected.Add(target.shape))
                    throw new InvalidDataException("形态键的网格引用无效或重复。");
                sources[target.shape] = mesh;
            }
            foreach (var (name, mesh) in sources.ToArray())
            {
                if (!mesh || Mathf.Approximately(mesh.GetBlendShapeWeight(mesh.sharedMesh.GetBlendShapeIndex(name)), 100f) ||
                    bindings.Any(b => b.channel >= Channel.Blink && b.renderer == mesh && b.shape == name))
                    sources.Remove(name);
            }
            return sources;
        }

        internal void ValidateBindings(bool usesVrm)
        {
            if (!enabled || bindings == null || shapeTargets == null || absolutePoseDefaults == null)
                throw new InvalidDataException("请启用人物配置并检查绑定列表。");
            if (usesVrm && (bindings.Length != 0 || shapeTargets.Length != 0 || absolutePoseDefaults.Length != 0 ||
                            leftEyePivot || rightEyePivot))
                throw new InvalidDataException("UniVRM 已接管表情和视线，请移除额外的形态键绑定。");
            if (usesVrm) return;
            if (shapeTargets.Length > 0) ExpressionSources();
            if (!(eyeRange.x > 0 && eyeRange.x <= 90 && eyeRange.y > 0 && eyeRange.y <= 90))
                throw new InvalidDataException("眼部满幅角度必须大于 0 且不超过 90 度。");
            if (leftEyePivot || rightEyePivot)
            {
                var original = GetComponent<OriginalAvatarBinding>();
                var head = original ? original.GetBone(HumanBodyBones.Head) : null;
                if (!head || !leftEyePivot || !rightEyePivot || leftEyePivot.parent != head ||
                    rightEyePivot.parent != head || leftEyePivot == rightEyePivot)
                    throw new InvalidDataException("原生眼球旋转中心需要分别绑定在原始 Avatar 头骨下的两个独立节点。");
            }
            var defaults = new HashSet<SkinnedMeshRenderer>();
            foreach (var pose in absolutePoseDefaults)
            {
                var mesh = pose.renderer;
                if (!mesh || !mesh.transform.IsChildOf(transform) || !mesh.sharedMesh || string.IsNullOrWhiteSpace(pose.shape) ||
                    !defaults.Add(mesh) || mesh.sharedMesh.GetBlendShapeIndex(pose.shape) < 0 ||
                    !Mathf.Approximately(mesh.GetBlendShapeWeight(mesh.sharedMesh.GetBlendShapeIndex(pose.shape)), 100f))
                    throw new InvalidDataException("互斥面部姿势需要每个网格唯一且初始权重为 100% 的默认形态键。");
            }

            var seen = new HashSet<(Channel, SkinnedMeshRenderer, int)>();
            for (int i = 0; i < bindings.Length; i++)
            {
                var b = bindings[i];
                var label = $"面部绑定 {i + 1} ({b.channel})";
                if (!Enum.IsDefined(typeof(Channel), b.channel) || !(b.weight >= 0 && b.weight <= 100))
                    throw new InvalidDataException($"{label} 的语义或目标权重无效。");
                if (!b.renderer || !b.renderer.transform.IsChildOf(transform) || !b.renderer.sharedMesh)
                    throw new InvalidDataException($"{label} 需要当前人物内的蒙皮网格。");
                var index = string.IsNullOrWhiteSpace(b.shape) ? -1 : b.renderer.sharedMesh.GetBlendShapeIndex(b.shape);
                if (index < 0)
                    throw new InvalidDataException($"{label} 在 {b.renderer.name} 找不到形态键「{b.shape}」。");
                if (!seen.Add((b.channel, b.renderer, index)))
                    throw new InvalidDataException($"{label} 重复绑定了 {b.renderer.name} 的「{b.shape}」。");
                if (defaults.Contains(b.renderer) && !Mathf.Approximately(b.renderer.GetBlendShapeWeight(index), 0f))
                    throw new InvalidDataException($"{label} 的互斥目标形态键初始权重必须为 0%。");
                if (Mathf.Approximately(b.renderer.GetBlendShapeWeight(index), b.weight))
                    throw new InvalidDataException($"{label} 的目标权重与「{b.shape}」初始值相同。");
            }
        }
    }
}
