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
        public struct Pair
        {
            public string action;
            public AnimationClip auxiliary;
            public AnimationClip replacement;
            public float period;
            public Shape[] shapes;
            public bool authoredGaze;
        }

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
            foreach (var pair in pairs)
                if (string.IsNullOrWhiteSpace(pair.action) || !pair.auxiliary ||
                    pair.shapes is { Length: > 256 } || pair.shapes != null &&
                    (pair.shapes.Select(s => s.name).Distinct().Count() != pair.shapes.Length ||
                     pair.shapes.Any(s => string.IsNullOrWhiteSpace(s.name) || s.name.Length > 128 ||
                         s.weight == null || s.weight.length is < 1 or > 36000 ||
                         s.weight.keys.Any(k => !float.IsFinite(k.time) || !float.IsFinite(k.value)))) ||
                    pair.replacement && (pair.replacement.legacy || !pair.replacement.isHumanMotion ||
                        pair.replacement.events.Length != 0 || pair.replacement.frameRate != pair.auxiliary.frameRate ||
                        !CoversPeriod(pair.replacement, pair.period) || !CoversPeriod(pair.auxiliary, pair.period)) ||
                    pair.auxiliary.legacy || pair.auxiliary.humanMotion || pair.auxiliary.events.Length != 0 ||
                    !float.IsFinite(pair.period) || pair.period < 0 || pair.period > pair.auxiliary.length + 0.001f)
                    throw new InvalidDataException("辅骨动作无效：" + pair.action);
        }
    }
}
