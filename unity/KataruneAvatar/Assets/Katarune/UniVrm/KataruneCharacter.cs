using System;
using System.Collections.Generic;
using System.IO;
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

        internal void ValidateBindings(bool usesVrm)
        {
            if (!enabled || bindings == null) throw new InvalidDataException("请启用人物配置并检查绑定列表。");
            if (usesVrm && bindings.Length != 0)
                throw new InvalidDataException("UniVRM 已接管表情和视线，请移除额外的形态键绑定。");
            if (usesVrm) return;
            if (!(eyeRange.x > 0 && eyeRange.x <= 90 && eyeRange.y > 0 && eyeRange.y <= 90))
                throw new InvalidDataException("眼部满幅角度必须大于 0 且不超过 90 度。");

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
                if (Mathf.Approximately(b.renderer.GetBlendShapeWeight(index), b.weight))
                    throw new InvalidDataException($"{label} 的目标权重与「{b.shape}」初始值相同。");
            }
        }
    }
}
