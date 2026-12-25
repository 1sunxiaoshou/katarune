using System;
using System.IO;
using System.Linq;
using Katarune.Avatar.Editor;
using NUnit.Framework;
using UniHumanoid;
using UniVRM10;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Tests
{
    public sealed class OriginalVrmaTargetTests
    {
        [Test]
        public void CalibrationDoesNotUseTheDisplayedPoseAndKeepsLegacyPackagesReadable()
        {
            var root = new GameObject("root");
            try
            {
                root.transform.SetPositionAndRotation(Vector3.right, Quaternion.Euler(12, 65, 3));
                root.transform.localScale = Vector3.one * 2f;
                var hips = new GameObject("hips").transform;
                hips.SetParent(root.transform, false);
                var saved = Quaternion.Euler(10, 15, -70);
                hips.localRotation = saved;
                var human = root.AddComponent<Humanoid>();
                human.AssignBones(new[] { (HumanBodyBones.Hips, hips) });
                var original = root.AddComponent<OriginalAvatarBinding>();
                var legacy = new OriginalVrmaTarget(original);
                hips.localRotation = Quaternion.identity;
                legacy.SetNormalizedLocalRotation(HumanBodyBones.Hips, Quaternion.identity);
                Assert.That(Quaternion.Angle(hips.localRotation, saved), Is.LessThan(.1f));

                var rest = Quaternion.Euler(15, 90, -25);
                original.vrmaPose = new[] { new OriginalAvatarBinding.VrmaBone {
                    id = HumanBodyBones.Hips, rootPosition = Vector3.up, rootRotation = rest, localRotation = rest,
                } };
                var calibrated = new OriginalVrmaTarget(original);
                Assert.That(Quaternion.Angle(hips.localRotation, saved), Is.LessThan(.1f));
                var motion = Quaternion.Euler(-27, 0, 45);
                calibrated.SetNormalizedLocalRotation(HumanBodyBones.Hips, motion);
                Assert.That(Quaternion.Angle(hips.localRotation, motion * rest), Is.LessThan(.1f));
                calibrated.SetRawHipsPosition(Vector3.up);
                Assert.That(Vector3.Distance(hips.localPosition, Vector3.up), Is.LessThan(.00001f));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void OriginalSampleReturnsToHorizontalArmsAndRotatesInRootSpace()
        {
            var source = Environment.GetEnvironmentVariable("KATARUNE_ORIGINAL_SOURCE") ?? "Assets/KataruneLocal/OriginalSample";
            if (!File.Exists(source + "/Character.prefab")) Assert.Ignore("Requires the local original character sample.");
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(source + "/Character.prefab"));
            try
            {
                var animator = root.GetComponentInChildren<Animator>(true);
                animator.Rebind();
                var human = root.AddComponent<Humanoid>();
                human.AssignBones(Enumerable.Range(0, (int)HumanBodyBones.LastBone)
                    .Select(i => ((HumanBodyBones)i, animator.GetBoneTransform((HumanBodyBones)i))).Where(b => b.Item2));
                var original = root.AddComponent<OriginalAvatarBinding>();
                original.skeleton = animator.transform;
                original.avatar = animator.avatar;
                original.pairs = Array.Empty<OriginalAvatarBinding.Pair>();
                original.paths = Array.Empty<string>();
                Object.DestroyImmediate(animator);
                var saved = human.LeftUpperArm.localRotation;
                OriginalVrmaCalibration.Populate(original, human);
                original.Validate(human);
                Assert.That(human.LeftThumbDistal, Is.Null);
                Assert.That(human.RightThumbDistal, Is.Null);
                var mapping = OriginalAvatarBinding.VrmaBones(human).ToDictionary(b => b.id, b => b.bone);
                Assert.That(mapping[HumanBodyBones.LeftThumbDistal].parent, Is.EqualTo(mapping[HumanBodyBones.LeftThumbIntermediate]));
                Assert.That(mapping[HumanBodyBones.RightThumbDistal].parent, Is.EqualTo(mapping[HumanBodyBones.RightThumbIntermediate]));
                var target = new OriginalVrmaTarget(original);
                Assert.That(Quaternion.Angle(human.LeftUpperArm.localRotation, saved), Is.LessThan(.1f));
                Vrm10Retarget.EnforceTPose((target, target));
                foreach (var (upper, lower, hand, direction) in new[] {
                    (human.LeftUpperArm, human.LeftLowerArm, human.LeftHand, Vector3.left),
                    (human.RightUpperArm, human.RightLowerArm, human.RightHand, Vector3.right),
                })
                {
                    Assert.That(Vector3.Angle(lower.position - upper.position, direction), Is.LessThan(1f));
                    Assert.That(Vector3.Angle(hand.position - lower.position, direction), Is.LessThan(1f));
                }
                var delta = Quaternion.AngleAxis(40f, Vector3.forward);
                target.SetNormalizedLocalRotation(HumanBodyBones.LeftUpperArm, delta);
                Assert.That(Vector3.Angle(human.LeftHand.position - human.LeftUpperArm.position, delta * Vector3.left),
                    Is.LessThan(1f));
                original.vrmaPose[0].localRotation = default;
                Assert.Throws<InvalidDataException>(() => original.Validate(human));
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
