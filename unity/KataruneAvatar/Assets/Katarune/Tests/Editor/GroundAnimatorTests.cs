using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Katarune.Avatar.Tests
{
    public sealed class GroundAnimatorTests
    {
        [Test]
        public void MotionTimeSelectsNearestFrameWithoutAdvancingTheTransitionClock()
        {
            var host = new GameObject("Frame test");
            var graph = PlayableGraph.Create();
            var clip = new AnimationClip { frameRate = 60 };
            var runtime = new AnimatorOverrideController(Resources.Load<RuntimeAnimatorController>(AnimatorFrame.Resource));
            try
            {
                var child = new GameObject("Joint").transform;
                child.SetParent(host.transform);
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Joint", typeof(Transform),
                    "m_LocalPosition.y"), AnimationCurve.Linear(0, 0, 1, 60));
                runtime[AnimatorFrame.Resource] = clip;
                var state = AnimatorControllerPlayable.Create(graph, runtime);
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                AnimationPlayableOutput.Create(graph, "Test", host.AddComponent<Animator>()).SetSourcePlayable(state);
                graph.Play();
                graph.Evaluate(10.2f / 60f);
                var clock = state.GetCurrentAnimatorStateInfo(0).normalizedTime;
                foreach (var (frame, expected) in new[] { (10.2f, 10), (10.49f, 10), (10.5f, 11),
                    (10.9f, 11), (11f, 11), (11.5f, 12), (60f, 60), (0f, 0) })
                {
                    state.SetFloat(AnimatorFrame.Id, AnimatorFrame.Seconds(frame / clip.frameRate, clip.frameRate));
                    graph.Evaluate(0f);
                    Assert.AreEqual(expected, child.localPosition.y, .001f, frame.ToString());
                    Assert.AreEqual(clock, state.GetCurrentAnimatorStateInfo(0).normalizedTime, .0001f);
                }
            }
            finally
            {
                graph.Destroy();
                Object.DestroyImmediate(runtime);
                Object.DestroyImmediate(clip);
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void ReplacementInheritsGirlGraphAndAppliesPhaseOverrides()
        {
            var graph = Resources.Load<AnimatorController>("Ground/GirlReplacement");
            var master = Resources.Load<AnimatorController>("Ground/Girl");
            var states = master.layers[0].stateMachine.states.ToDictionary(s => s.state.tag, s => s.state);
            foreach (var item in graph.layers[0].stateMachine.states)
            {
                var state = item.state;
                var source = states[state.tag];
                Assert.AreNotSame(source, state);
                Assert.AreEqual(source.transitions.Length, state.transitions.Length);
                for (int i = 0; i < source.transitions.Length; i++)
                {
                    var original = source.transitions[i];
                    var edge = state.transitions[i];
                    Assert.AreEqual(original.destinationState.tag, edge.destinationState.tag);
                    CollectionAssert.AreEqual(original.conditions, edge.conditions);
                    Assert.AreEqual(original.duration, edge.duration);
                }
                if (state.tag == "sprint")
                {
                    // The paired source tables have distinct timings even after swapping feet.
                    foreach (var edge in state.transitions)
                    {
                        if (edge.destinationState.tag == "sprint-to-run")
                            Assert.AreEqual(15.083798f, edge.offset * 211f, .0001f);
                        if (edge.destinationState.tag == "sprint-to-run+Mirror")
                            Assert.AreEqual(15.206106f, edge.offset * 211f, .0001f);
                    }
                }
                if (state.tag != "run") continue;
                Assert.AreEqual(140f, state.motion.averageDuration * 60f, .001f);
                // Run and RunToWalk meet at type 8. The mirrored exit uses type 9.
                var toWalk = state.transitions.Single(t => t.destinationState.tag == "run-to-walk");
                var mirror = state.transitions.Single(t => t.destinationState.tag == "run-to-walk+Mirror");
                Assert.AreEqual(.14f, toWalk.exitTime * 140f, .0001f);
                Assert.AreEqual(68.655739f, mirror.exitTime * 140f, .0001f);
                Assert.AreEqual(.189f, toWalk.offset * 201f, .0001f);
                Assert.AreEqual(toWalk.offset, mirror.offset);
            }
        }

        [TestCase("Girl")]
        [TestCase("Loli")]
        [TestCase("Lady")]
        [TestCase("GirlReplacement")]
        public void GroundGraphHasPairedSlots(string profile)
        {
            var controller = Resources.Load<AnimatorController>("Ground/" + profile);
            Assert.NotNull(controller);
            var layers = controller.layers;
            Assert.AreEqual(0, layers[1].syncedLayerIndex);
            Assert.AreEqual(1f, layers[1].defaultWeight);
            var machine = layers[0].stateMachine;
            Assert.AreEqual("idle", machine.defaultState.tag);
            var states = machine.states.Select(s => s.state).ToArray();
            Assert.AreEqual(18, states.Length);
            Assert.AreEqual(states.Length, states.Select(s => s.tag).Distinct().Count());
            foreach (var state in states)
            {
                Assert.AreEqual(state.motion.name + (state.mirror ? "+Mirror" : ""), state.tag);
                Assert.IsFalse(state.timeParameterActive);
                var aux = layers[1].GetOverrideMotion(state);
                Assert.AreEqual("aux/" + state.tag, aux.name);
                Assert.AreEqual(state.motion.averageDuration, aux.averageDuration, .0001f);
                Assert.IsNotEmpty(state.transitions, state.tag);
                foreach (var edge in state.transitions)
                {
                    Assert.Contains(edge.destinationState, states);
                    Assert.That(edge.offset, Is.InRange(0f, 1f), edge.name);
                    if (edge.hasExitTime) Assert.That(edge.exitTime, Is.InRange(0f, 1f), edge.name);
                }
            }
            foreach (var slot in controller.animationClips)
                Assert.AreEqual(AssetDatabase.GetAssetPath(controller), AssetDatabase.GetAssetPath(slot));
        }
    }
}
