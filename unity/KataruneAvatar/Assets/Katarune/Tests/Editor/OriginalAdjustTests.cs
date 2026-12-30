using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UniHumanoid;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Tests
{
    public sealed class OriginalAdjustTests
    {
        private static (GameObject root, Humanoid human, OriginalAvatarBinding binding, Transform auxBone) BuildMinimalRig()
        {
            var root = new GameObject("AdjustRig");
            var skeleton = new GameObject("Skeleton").transform;
            skeleton.SetParent(root.transform, false);

            var bones = new List<(HumanBodyBones id, Transform t)>();
            Transform Bone(HumanBodyBones id, string name, Transform parent, Vector3 localPos)
            {
                var t = new GameObject(name).transform;
                t.SetParent(parent, false);
                t.localPosition = localPos;
                bones.Add((id, t));
                return t;
            }

            var hips = Bone(HumanBodyBones.Hips, "Hips", skeleton, new Vector3(0, 0.9f, 0));
            var spine = Bone(HumanBodyBones.Spine, "Spine", hips, new Vector3(0, 0.12f, 0));
            var chest = Bone(HumanBodyBones.Chest, "Chest", spine, new Vector3(0, 0.14f, 0));
            var neck = Bone(HumanBodyBones.Neck, "Neck", chest, new Vector3(0, 0.16f, 0));
            Bone(HumanBodyBones.Head, "Head", neck, new Vector3(0, 0.10f, 0));

            var lUpLeg = Bone(HumanBodyBones.LeftUpperLeg, "LeftUpperLeg", hips, new Vector3(-0.09f, -0.05f, 0));
            var lLoLeg = Bone(HumanBodyBones.LeftLowerLeg, "LeftLowerLeg", lUpLeg, new Vector3(0, -0.42f, 0));
            Bone(HumanBodyBones.LeftFoot, "LeftFoot", lLoLeg, new Vector3(0, -0.43f, 0));

            var rUpLeg = Bone(HumanBodyBones.RightUpperLeg, "RightUpperLeg", hips, new Vector3(0.09f, -0.05f, 0));
            var rLoLeg = Bone(HumanBodyBones.RightLowerLeg, "RightLowerLeg", rUpLeg, new Vector3(0, -0.42f, 0));
            Bone(HumanBodyBones.RightFoot, "RightFoot", rLoLeg, new Vector3(0, -0.43f, 0));

            var lArm = Bone(HumanBodyBones.LeftUpperArm, "LeftUpperArm", chest, new Vector3(-0.15f, 0.12f, 0));
            var lFore = Bone(HumanBodyBones.LeftLowerArm, "LeftLowerArm", lArm, new Vector3(-0.25f, 0, 0));
            var lHand = Bone(HumanBodyBones.LeftHand, "LeftHand", lFore, new Vector3(-0.22f, 0, 0));

            var rArm = Bone(HumanBodyBones.RightUpperArm, "RightUpperArm", chest, new Vector3(0.15f, 0.12f, 0));
            var rFore = Bone(HumanBodyBones.RightLowerArm, "RightLowerArm", rArm, new Vector3(0.25f, 0, 0));
            Bone(HumanBodyBones.RightHand, "RightHand", rFore, new Vector3(0.22f, 0, 0));

            // Non-humanoid auxiliary bone (like thumb / twist bone in Genshin)
            var auxBone = new GameObject("AuxTwist").transform;
            auxBone.SetParent(lHand, false);
            auxBone.localPosition = new Vector3(-0.05f, 0, 0);

            var avatar = HumanoidLoader.BuildHumanAvatarFromMap(skeleton, bones.Select(b => (b.t, b.id)));
            Assert.That(avatar.isValid && avatar.isHuman, Is.True);

            var human = root.AddComponent<Humanoid>();
            human.AssignBones(bones);
            var binding = root.AddComponent<OriginalAvatarBinding>();
            binding.avatar = avatar;
            binding.skeleton = skeleton;
            binding.bodyType = "girl";
            binding.paths = new[] { "Hips/Spine/Chest/LeftUpperArm/LeftLowerArm/LeftHand/AuxTwist" };
            binding.adjustPaths = new[] { "Hips/Spine/Chest/LeftUpperArm/LeftLowerArm/LeftHand/AuxTwist" };
            return (root, human, binding, auxBone);
        }

        private static AnimationClip MakeHumanoidClip(string name, float rootY, float leftArmDownUp)
        {
            var pose = new HumanPose
            {
                bodyPosition = new Vector3(0, rootY, 0),
                bodyRotation = Quaternion.identity,
                muscles = new float[HumanTrait.MuscleCount]
            };
            var armIdx = Array.IndexOf(HumanTrait.MuscleName, "Left Arm Down-Up");
            Assert.That(armIdx, Is.GreaterThanOrEqualTo(0));
            pose.muscles[armIdx] = leftArmDownUp;
            var clip = AnimationClipUtility.CreateAnimationClipFromHumanPose(pose);
            clip.name = name;
            // Extend to 1.0s constant clip so normalized FrameTime sampling works cleanly
            foreach (var b in AnimationUtility.GetCurveBindings(clip))
            {
                var v = AnimationUtility.GetEditorCurve(clip, b).Evaluate(0f);
                AnimationUtility.SetEditorCurve(clip, b, AnimationCurve.Constant(0f, 1f, v));
            }
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.startTime = 0f;
            settings.stopTime = 1f;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }

        private static AnimationClip MakeTransformClip(string name, string path, Vector3 pos, Quaternion rot)
        {
            var clip = new AnimationClip { name = name, frameRate = 60f };
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalPosition.x"), AnimationCurve.Constant(0, 1, pos.x));
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalPosition.y"), AnimationCurve.Constant(0, 1, pos.y));
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalPosition.z"), AnimationCurve.Constant(0, 1, pos.z));
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalRotation.x"), AnimationCurve.Constant(0, 1, rot.x));
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalRotation.y"), AnimationCurve.Constant(0, 1, rot.y));
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalRotation.z"), AnimationCurve.Constant(0, 1, rot.z));
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalRotation.w"), AnimationCurve.Constant(0, 1, rot.w));
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.startTime = 0f;
            settings.stopTime = 1f;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }

        [Test]
        public void OriginalPoseSelectsNearestKeyAcrossOppositeQuaternionSigns()
        {
            var (root, _, binding, bone) = BuildMinimalRig();
            var path = binding.paths[0];
            var body = MakeHumanoidClip("Body", .9f, .2f);
            body.frameRate = 60f;
            var aux = MakeTransformClip("Hem", path, Vector3.zero, Quaternion.identity);
            try
            {
                var a = Quaternion.AngleAxis(179f, Vector3.forward);
                var b = Quaternion.AngleAxis(-179f, Vector3.forward);
                for (var i = 0; i < 4; i++)
                    AnimationUtility.SetEditorCurve(aux, EditorCurveBinding.FloatCurve(path, typeof(Transform),
                        "m_LocalRotation." + "xyzw"[i]), AnimationCurve.Linear(17f / 60f, a[i], 18f / 60f, b[i]));
                binding.pairs = new[] { new OriginalAvatarBinding.Pair { action = "think", auxiliary = aux, period = 1f } };
                using var sampler = new NativePackageMotionSampler(null, binding);
                using var source = sampler.Create(body, "think");
                foreach (var t in new[] { 0f, .25f, .5f, .75f, 1f, 0f })
                {
                    source.Sample((17f + t) / 60f, null);
                    Assert.That(Quaternion.Angle(bone.localRotation, t < .5f ? a : b), Is.LessThan(.05f));
                }
            }
            finally
            {
                Object.DestroyImmediate(body);
                Object.DestroyImmediate(aux);
                Object.DestroyImmediate(binding.avatar);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void AdjustLayerAddsBodyAndAuxiliaryDeltasAndFadesDuringMix()
        {
            var (root, human, binding, auxBone) = BuildMinimalRig();
            var auxPath = binding.paths[0];
            var baseClip = MakeHumanoidClip("Base", 0.9f, 0.2f);
            var expectedCombinedClip = MakeHumanoidClip("Combined", 0.9f, 0.45f);
            var adjustBody = MakeHumanoidClip("AdjustBody", 0f, 0.25f);
            var baseAux = MakeTransformClip("BaseAux", auxPath, new Vector3(-0.05f, 0, 0), Quaternion.Euler(0, 0, 10f));
            var adjustAux = MakeTransformClip("AdjustAux", auxPath, new Vector3(0, 0.02f, 0), Quaternion.Euler(0, 0, 15f));
            var otherBase = MakeHumanoidClip("OtherBase", 0.9f, 0.2f);
            var otherAux = MakeTransformClip("OtherAux", auxPath, new Vector3(-0.05f, 0, 0), Quaternion.Euler(0, 0, 10f));
            void Scale(AnimationClip clip, float x, float y, float z)
            {
                var scale = new Vector3(x, y, z);
                for (int i = 0; i < 3; ++i)
                    AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(auxPath, typeof(Transform),
                        "m_LocalScale." + "xyz"[i]), AnimationCurve.Constant(0f, 1f, scale[i]));
            }
            Scale(baseAux, .6f, 1f, 1.1f);
            Scale(adjustAux, .1f, 0f, -.05f);
            Scale(otherAux, 1f, 1f, 1f);

            try
            {
                binding.pairs = new[]
                {
                    new OriginalAvatarBinding.Pair
                    {
                        action = "walk",
                        auxiliary = baseAux,
                        adjust = adjustBody,
                        adjustAuxiliary = adjustAux,
                        period = 1f
                    },
                    new OriginalAvatarBinding.Pair
                    {
                        action = "run",
                        auxiliary = otherAux,
                        period = 1f
                    },
                    new OriginalAvatarBinding.Pair
                    {
                        action = "ref",
                        auxiliary = baseAux,
                        period = 1f
                    }
                };
                binding.Validate(human);

                using var sampler = new NativePackageMotionSampler(null, binding);
                var walkSrc = sampler.Create(baseClip, "walk");
                var runSrc = sampler.Create(otherBase, "run");
                var refSrc = sampler.Create(expectedCombinedClip, "ref");
                var bodyOnly = sampler.Create(otherBase);
                try
                {
                    // Reference pose: direct 0.45 arm muscle, 0.9 rootY
                    refSrc.Sample(0.5f, null);
                    Assert.That(Vector3.Distance(auxBone.localScale, new Vector3(.6f, 1f, 1.1f)), Is.LessThan(.0001f));
                    var refHipsY = human.Hips.position.y;
                    var refArmRot = human.LeftUpperArm.localRotation;

                    // Full Adjust: base (0.2) + adjust (+0.25) = 0.45, rootY stays ~0.9 (does NOT sink!)
                    walkSrc.Sample(0.5f, null);
                    Assert.That(human.Hips.position.y, Is.EqualTo(refHipsY).Within(0.02f),
                        "Adjust RootT=(0,0,0) must not sink Hips height");
                    Assert.That(Quaternion.Angle(human.LeftUpperArm.localRotation, refArmRot), Is.LessThan(2f),
                        "Additive Adjust layer must match base + adjust muscle pose");
                    Assert.That(Quaternion.Angle(auxBone.localRotation, Quaternion.Euler(0, 0, 25f)), Is.LessThan(0.5f),
                        "Auxiliary Adjust must compose 10deg + 15deg = 25deg");
                    Assert.That(auxBone.localPosition.y, Is.EqualTo(0.02f).Within(0.001f));
                    Assert.That(Vector3.Distance(auxBone.localScale, new Vector3(.7f, 1f, 1.05f)), Is.LessThan(.0001f));

                    // 50/50 Mix between Adjust clip ("walk") and non-Adjust clip ("run"): half Adjust delta!
                    sampler.BeginMix();
                    sampler.AddInput(walkSrc, 0.5f, 0.5f);
                    sampler.AddInput(runSrc, 0.5f, 0.5f);
                    Assert.That(sampler.EvaluateMix(null, null, 0f, 0f), Is.True);
                    Assert.That(human.Hips.position.y, Is.EqualTo(refHipsY).Within(0.02f));
                    Assert.That(Quaternion.Angle(auxBone.localRotation, Quaternion.Euler(0, 0, 17.5f)), Is.LessThan(0.5f),
                        "50/50 mix must fade auxiliary Adjust delta to 10deg + 7.5deg = 17.5deg");
                    Assert.That(auxBone.localPosition.y, Is.EqualTo(0.01f).Within(0.001f));
                    Assert.That(Vector3.Distance(auxBone.localScale, new Vector3(.85f, 1f, 1.025f)), Is.LessThan(.0001f));

                    // Non-Adjust clip ("run") alone must have zero Adjust residual
                    runSrc.Sample(0.5f, null);
                    Assert.That(Quaternion.Angle(auxBone.localRotation, Quaternion.Euler(0, 0, 10f)), Is.LessThan(0.5f));
                    Assert.That(auxBone.localPosition.y, Is.EqualTo(0f).Within(0.001f));
                    Assert.That(Vector3.Distance(auxBone.localScale, Vector3.one), Is.LessThan(.0001f));

                    // A motion with no auxiliary clip must release the previous scale too.
                    walkSrc.Sample(0.5f, null);
                    bodyOnly.Sample(0.5f, null);
                    Assert.That(Vector3.Distance(auxBone.localScale, Vector3.one), Is.LessThan(.0001f));
                }
                finally
                {
                    walkSrc.Dispose();
                    runSrc.Dispose();
                    refSrc.Dispose();
                    bodyOnly.Dispose();
                }
            }
            finally
            {
                Object.DestroyImmediate(baseClip);
                Object.DestroyImmediate(expectedCombinedClip);
                Object.DestroyImmediate(adjustBody);
                Object.DestroyImmediate(baseAux);
                Object.DestroyImmediate(adjustAux);
                Object.DestroyImmediate(otherBase);
                Object.DestroyImmediate(otherAux);
                Object.DestroyImmediate(binding.avatar);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ValidateRejectsHumanoidBoneInAdjustPaths()
        {
            var (root, human, binding, _) = BuildMinimalRig();
            try
            {
                binding.pairs = Array.Empty<OriginalAvatarBinding.Pair>();
                binding.adjustPaths = new[] { "Hips/Spine/Chest/LeftUpperArm" };
                Assert.Throws<InvalidDataException>(() => binding.Validate(human));
            }
            finally
            {
                Object.DestroyImmediate(binding.avatar);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ThreePhaseInteractiveActionBindsDistinctEnterMainExitAuxiliaryAndAdjust()
        {
            var (root, human, binding, auxBone) = BuildMinimalRig();
            var auxPath = binding.paths[0];
            var enterBody = MakeHumanoidClip("EnterBody", 0.9f, 0.1f);
            var mainBody = MakeHumanoidClip("MainBody", 0.9f, 0.2f);
            var exitBody = MakeHumanoidClip("ExitBody", 0.9f, 0.05f);
            var enterAux = MakeTransformClip("EnterAux", auxPath, new Vector3(-0.05f, 0, 0), Quaternion.Euler(0, 0, 12f));
            var mainAux = MakeTransformClip("MainAux", auxPath, new Vector3(-0.05f, 0, 0), Quaternion.Euler(0, 0, 30f));
            var exitAux = MakeTransformClip("ExitAux", auxPath, new Vector3(-0.05f, 0, 0), Quaternion.Euler(0, 0, 6f));
            var mainAdjustAux = MakeTransformClip("MainAdjustAux", auxPath, new Vector3(0, 0.03f, 0), Quaternion.Euler(0, 0, 10f));

            try
            {
                binding.pairs = new[]
                {
                    new OriginalAvatarBinding.Pair { action = "akimbo-enter", auxiliary = enterAux, period = 1f },
                    new OriginalAvatarBinding.Pair { action = "akimbo", auxiliary = mainAux, adjustAuxiliary = mainAdjustAux, period = 1f },
                    new OriginalAvatarBinding.Pair { action = "akimbo-exit", auxiliary = exitAux, period = 1f },
                };
                binding.Validate(human);

                using var sampler = new NativePackageMotionSampler(null, binding);
                var enterSrc = sampler.Create(enterBody, "akimbo-enter");
                var mainSrc = sampler.Create(mainBody, "akimbo");
                var exitSrc = sampler.Create(exitBody, "akimbo-exit");
                try
                {
                    Assert.That(NativePackageMotionSampler.IsNative(enterSrc), Is.True);
                    Assert.That(NativePackageMotionSampler.HasAuxiliary(enterSrc), Is.True);
                    Assert.That(NativePackageMotionSampler.HasAuxiliary(mainSrc), Is.True);
                    Assert.That(NativePackageMotionSampler.HasAuxiliary(exitSrc), Is.True);

                    enterSrc.Sample(0.5f, null);
                    Assert.That(Quaternion.Angle(auxBone.localRotation, Quaternion.Euler(0, 0, 12f)), Is.LessThan(0.5f));
                    Assert.That(auxBone.localPosition.y, Is.EqualTo(0f).Within(0.001f));

                    mainSrc.Sample(0.5f, null);
                    Assert.That(Quaternion.Angle(auxBone.localRotation, Quaternion.Euler(0, 0, 40f)), Is.LessThan(0.5f));
                    Assert.That(auxBone.localPosition.y, Is.EqualTo(0.03f).Within(0.001f));

                    // Live dual-clip mix from main (40deg, y=0.03) -> exit (6deg, y=0) at 50/50
                    sampler.BeginMix();
                    sampler.AddInput(mainSrc, 0.5f, 0.5f);
                    sampler.AddInput(exitSrc, 0.5f, 0.5f);
                    Assert.That(sampler.EvaluateMix(null, null, 0f, 0f, 0.016f, "akimbo"), Is.True);
                    Assert.That(Quaternion.Angle(auxBone.localRotation, Quaternion.Euler(0, 0, 23f)), Is.LessThan(1.5f));
                    Assert.That(auxBone.localPosition.y, Is.EqualTo(0.015f).Within(0.002f));

                    exitSrc.Sample(0.5f, null);
                    Assert.That(Quaternion.Angle(auxBone.localRotation, Quaternion.Euler(0, 0, 6f)), Is.LessThan(0.5f));
                    Assert.That(auxBone.localPosition.y, Is.EqualTo(0f).Within(0.001f));
                }
                finally
                {
                    enterSrc.Dispose();
                    mainSrc.Dispose();
                    exitSrc.Dispose();
                }
            }
            finally
            {
                Object.DestroyImmediate(enterBody);
                Object.DestroyImmediate(mainBody);
                Object.DestroyImmediate(exitBody);
                Object.DestroyImmediate(enterAux);
                Object.DestroyImmediate(mainAux);
                Object.DestroyImmediate(exitAux);
                Object.DestroyImmediate(mainAdjustAux);
                Object.DestroyImmediate(binding.avatar);
                Object.DestroyImmediate(root);
            }
        }
    }
}
