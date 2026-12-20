using System.Collections.Generic;
using System.IO;
using System.Linq;
using UniHumanoid;
using UnityEditor;
using UnityEngine;

namespace Katarune.Avatar.Editor
{
    internal static class OriginalVrmaCalibration
    {
        // The restored Avatar has an empty HumanDescription. Read its actual
        // skeleton T-pose (not m_DefaultPose) once in the editor. Unity stores
        // the path hashes alongside the pose, independently of prefab order.
        internal static void Populate(OriginalAvatarBinding original, Humanoid human)
        {
            using var serialized = new SerializedObject(original.avatar);
            using var ids = serialized.FindProperty("m_Avatar.m_AvatarSkeleton.data.m_ID");
            using var transforms = serialized.FindProperty("m_Avatar.m_AvatarSkeletonPose.data.m_X");
            if (ids == null || transforms == null || ids.arraySize != transforms.arraySize)
                throw new InvalidDataException("无法读取原始 Avatar 的标准骨架姿势。");
            var indices = new Dictionary<int, int>();
            for (var i = 0; i < ids.arraySize; i++)
            {
                using var id = ids.GetArrayElementAtIndex(i);
                indices.Add(unchecked((int)id.longValue), i);
            }

            var root = original.transform;
            var skeleton = original.skeleton;
            var reference = new Dictionary<Transform, (Matrix4x4 matrix, Quaternion rotation, Quaternion local)>
            {
                [skeleton] = (root.worldToLocalMatrix * skeleton.localToWorldMatrix,
                    Quaternion.Inverse(root.rotation) * skeleton.rotation, skeleton.localRotation)
            };
            // Avatar xforms use native float structs rather than the managed
            // Quaternion/Vector3 serialized property types in this Unity version.
            static float Read(SerializedProperty value, string axis)
            {
                using var component = value.FindPropertyRelative(axis);
                return component.floatValue;
            }
            static Vector3 Vector(SerializedProperty value) =>
                new Vector3(Read(value, "x"), Read(value, "y"), Read(value, "z"));
            (Matrix4x4 matrix, Quaternion rotation, Quaternion local) Resolve(Transform bone)
            {
                if (reference.TryGetValue(bone, out var cached)) return cached;
                var path = AnimationUtility.CalculateTransformPath(bone, skeleton);
                if (!bone.IsChildOf(skeleton) || !indices.TryGetValue(Animator.StringToHash(path), out var index))
                    throw new InvalidDataException("原始 Avatar 标准骨架缺少路径 " + path);
                var parent = Resolve(bone.parent);
                using var sample = transforms.GetArrayElementAtIndex(index);
                using var t = sample.FindPropertyRelative("t");
                using var q = sample.FindPropertyRelative("q");
                using var s = sample.FindPropertyRelative("s");
                var local = new Quaternion(Read(q, "x"), Read(q, "y"), Read(q, "z"), Read(q, "w"));
                var matrix = Matrix4x4.TRS(Vector(t), local, Vector(s));
                return reference[bone] = (parent.matrix * matrix, parent.rotation * local, local);
            }

            original.vrmaPose = OriginalAvatarBinding.VrmaBones(human).Select(entry =>
            {
                var (bone, id) = entry;
                var pose = Resolve(bone);
                return new OriginalAvatarBinding.VrmaBone {
                    id = id, rootPosition = pose.matrix.MultiplyPoint3x4(Vector3.zero),
                    rootRotation = pose.rotation, localRotation = pose.local,
                };
            }).ToArray();
            Debug.Log($"ORIGINAL_VRMA_TPOSE bones={original.vrmaPose.Length}");
        }
    }
}
