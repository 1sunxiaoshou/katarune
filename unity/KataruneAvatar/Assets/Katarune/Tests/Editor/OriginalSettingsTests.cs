using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor.Animations;
using UnityEngine;

namespace Katarune.Avatar.Tests
{
    public sealed class OriginalSettingsTests
    {
        private static string Settings => File.ReadAllText(
            Path.Combine(Application.dataPath, "Katarune/Resources/OriginalMotion.json"));

        [Test]
        public void BundledControllerMatchesRuntimeStateAndMirrorBindings()
        {
            var controller = Resources.Load<AnimatorController>(LocomotionController.Resource);
            Assert.That(controller, Is.Not.Null);
            var machine = controller.layers.Single().stateMachine;
            var states = LocomotionController.States;
            Assert.That(machine.states.Length, Is.EqualTo(states.Length));
            Assert.That(machine.anyStateTransitions.Length, Is.EqualTo(states.Length));
            for (var i = 0; i < states.Length; ++i)
            {
                var (key, name) = states[i];
                var state = machine.states.Single(child => child.state.name == name).state;
                var edge = machine.anyStateTransitions.Single(t => t.destinationState == state);
                Assert.That(edge.hasExitTime || edge.canTransitionToSelf, Is.False, key);
                Assert.That(edge.hasFixedDuration, Is.True, key);
                Assert.That(edge.duration, Is.EqualTo(LocomotionController.DefaultBlendSeconds), key);
                Assert.That(edge.interruptionSource, Is.EqualTo(TransitionInterruptionSource.SourceThenDestination), key);
                Assert.That(edge.orderedInterruption, Is.False, key);
                var condition = edge.conditions.Single();
                Assert.That(condition.parameter, Is.EqualTo(LocomotionController.Request));
                Assert.That(condition.mode, Is.EqualTo(AnimatorConditionMode.Equals));
                Assert.That(condition.threshold, Is.EqualTo(i + 1));
                if (PackageMotionInstance.Selector(key) is not { } parameter)
                {
                    Assert.That(state.motion.name, Is.EqualTo(key));
                    continue;
                }
                var tree = (BlendTree)state.motion;
                Assert.That(tree.blendParameter, Is.EqualTo("@" + parameter));
                Assert.That(tree.children.Select(child => child.threshold), Is.EqualTo(new[] { 0f, 1f }));
                Assert.That(tree.children.Select(child => child.motion.name), Is.EqualTo(new[] { key, key + "+Mirror" }));
            }
        }

        [Test]
        public void AuthoredTransitionsOverridePerActionDurations()
        {
            var settings = MotionDefaults.Current;
            foreach (var from in LocomotionController.States)
            foreach (var to in LocomotionController.States)
                Assert.That(settings.BlendSeconds(from.key, to.key), Is.EqualTo(8f / 60f), $"{from.key} -> {to.key}");
            Assert.That(settings.BlendSeconds("run", "run-stop-right"), Is.EqualTo(8f / 60f));
            Assert.That(settings.BlendSeconds("idle", "show-01"), Is.EqualTo(12f / 60f));
            Assert.That(settings.BlendSeconds("sit-down", "sit-idle"), Is.EqualTo(15f / 60f));
            Assert.That(settings.ExitFraction("show-01"), Is.EqualTo(.99f));
            Assert.That(settings.ExitFraction("other"), Is.EqualTo(1f));
        }

        [Test]
        public void LiveBlendConfigAppliesWithoutReloadingTheCharacter()
        {
            var builtin = Resources.Load<TextAsset>(MotionDefaults.Resource).text;
            var path = Path.GetTempFileName();
            try
            {
                var loader = new MotionDefaults.Loader(path, builtin);
                Assert.That(new MotionDefaults(builtin).SmoothingSeconds, Is.Zero);
                var disabled = builtin.Replace("\"enableMovementBlend\": true", "\"enableMovementBlend\": false");
                File.WriteAllText(path, disabled);
                var off = loader.Read(0);
                Assert.That(off.TryBlend("walk", "jump-walk", out var seconds), Is.True);
                Assert.That(seconds, Is.Zero);
                Assert.That(off.SmoothingSeconds, Is.Zero);
                off.TryBlend("idle", "show-01", out seconds);
                Assert.That(seconds, Is.EqualTo(12f / 60f));

                File.WriteAllText(path, builtin.Replace("\"movementBlendFrames\": 8", "\"movementBlendFrames\": 16")
                    .Replace("\"enableAuxiliarySmoothing\": false", "\"enableAuxiliarySmoothing\": true")
                    .Replace("\"auxiliarySmoothingMs\": 120", "\"auxiliarySmoothingMs\": 80"));
                var tuned = loader.Read(1);
                Assert.That(tuned.TryBlend("walk", "jump-walk", out seconds), Is.True);
                Assert.That(seconds, Is.EqualTo(16f / 60f));
                Assert.That(tuned.SmoothingSeconds, Is.EqualTo(.08f));
                File.WriteAllText(path, "{");
                Assert.That(loader.Read(2), Is.SameAs(tuned));
                File.WriteAllText(path, builtin);
                Assert.That(loader.Read(3).MovementSeconds, Is.EqualTo(8f / 60f));
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void RejectIncompleteOrInconsistentScheduling()
        {
            var json = Settings;
            foreach (var invalid in new[] {
                json.Replace("\"air\"", "\"legacyAir\""),
                json.Replace("\"walkAfter\": 0.4", "\"walkAfter\": 1"),
                json.Replace("\"release\": 41", "\"release\": 55"),
                json.Replace("\"events\"", "\"blends\"") })
            {
                Assert.That(invalid, Is.Not.EqualTo(json));
                Assert.Throws<InvalidDataException>(() => OriginalMotionSettings.Parse(invalid));
            }
        }

        [Test]
        public void OriginalGaitsUseSourcePhaseAcrossWindowsAndLoopSeams()
        {
            var config = OriginalMotionSettings.Parse(File.ReadAllText(
                Path.Combine(Application.dataPath, "Katarune/Resources/OriginalMotion.json")));
            var jump = config.air.leftJump;
            Assert.That(jump.Mirror("walk", .49f), Is.True);
            Assert.That(jump.Mirror("walk", .5f), Is.False);
            Assert.That(jump.Mirror("run", .6f), Is.True);
            Assert.That(jump.Mirror("run", .625f), Is.False);
            Assert.That(jump.Mirror("run", 1f), Is.False);
            Assert.That(jump.Mirror("run", float.NaN), Is.Null);
            Assert.That(jump.Mirror("sprint", .5f), Is.Null);
        }

        [Test]
        public void OriginalContactWindowsAlternateAndRelease()
        {
            Assert.That(GroundPhysicsProfile.Load("Girl").ContactWeight("walk", 12f / 60f, false), Is.EqualTo(1));
            Assert.That(GroundPhysicsProfile.Load("Girl").ContactWeight("walk", 12f / 60f, true), Is.Zero);
            Assert.That(GroundPhysicsProfile.Load("Girl").ContactWeight("run", 34f / 60f, true), Is.EqualTo(1));
            Assert.That(GroundPhysicsProfile.Load("Girl").ContactWeight("run", 38f / 60f, true), Is.Zero);
            Assert.That(GroundPhysicsProfile.Load("Girl").ContactWeight("land-high", 80f / 60f, false), Is.Zero);
            Assert.That(GroundPhysicsProfile.Load("Girl").ContactWeight("land-high", 80f / 60f, true), Is.EqualTo(1));
        }

        [Test]
        public void JumpWindowsRejectOverlappingRanges()
        {
            var jump = OriginalMotionSettings.Parse(Settings).air.leftJump;
            jump.run[1].first = 0f;
            Assert.Throws<InvalidDataException>(jump.Validate);
        }

        [Test]
        public void ReflectionPreservesBindAxesAndMirrorsOnlyTheSampleDelta()
        {
            var a = new GameObject("sample");
            var b = new GameObject("display");
            try
            {
                b.transform.rotation = Quaternion.Euler(0, 75, 0);
                var src = new GameObject("left").transform;
                var dst = new GameObject("right").transform;
                src.SetParent(a.transform, false);
                dst.SetParent(b.transform, false);
                src.localRotation = Quaternion.Euler(35, 15, 10);
                var rest = dst.localRotation = Quaternion.Euler(-25, 40, 5);
                dst.localPosition = Vector3.right;
                var bone = new NativePackageMotionSampler.ReflectedBone(a.transform, b.transform, src, dst);
                bone.Apply(1);
                Assert.That(Quaternion.Angle(dst.localRotation, rest), Is.LessThan(.1f));
                src.localRotation = Quaternion.Euler(0, 30, 0) * src.localRotation;
                src.localPosition = new Vector3(.2f, .1f, .4f);
                bone.Apply(.5f);
                Assert.That(Quaternion.Angle(dst.localRotation, Quaternion.Euler(0, -15, 0) * rest), Is.LessThan(.1f));
                Assert.That(Vector3.Distance(dst.localPosition, new Vector3(.9f, .05f, .2f)), Is.LessThan(.0001f));
            }
            finally
            {
                Object.DestroyImmediate(a);
                Object.DestroyImmediate(b);
            }
        }

        [Test]
        public void InvalidVideoValuesAreRejectedBeforeApplying()
        {
            var defaults = JsonUtility.ToJson(new AvatarVideoSettings());
            Assert.That(AvatarVideoSettings.Parse(defaults).postProcessing, Is.True);
            Assert.That(AvatarVideoSettings.Parse("{\"postProcessing\":false}").postProcessing, Is.False);
            foreach (var json in new[] { "{}", "{\"postProcessing\":1}", "{\"postProcessing\":\"false\"}",
                         "{\"postProcessing\":true,\"strength\":1}" })
                Assert.Throws<InvalidDataException>(() => AvatarVideoSettings.Parse(json));
        }
    }
}
