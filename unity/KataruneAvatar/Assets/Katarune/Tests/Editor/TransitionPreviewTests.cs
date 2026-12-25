using System;
using System.IO;
using System.Linq;
using Katarune.Avatar.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Katarune.Avatar.Tests
{
    public class TransitionPreviewTests
    {
        [Test]
        public void DelayAndBlendHaveExplicitFrameBoundaries()
        {
            var lane = new TransitionLane();
            Assert.AreEqual(0, lane.Weight(-1));
            Assert.AreEqual(1, lane.Weight(0));
            lane.delay = -2;
            lane.blend = 4;
            Assert.AreEqual(0, lane.Weight(-3));
            Assert.AreEqual(.25f, lane.Weight(-2));
            Assert.AreEqual(1, lane.Weight(1));
            lane.smooth = true;
            Assert.AreEqual(.15625f, lane.Weight(-2));
        }

        [Test]
        public void IndependentAuxiliarySamplingPreservesBodyAndScrubsDeterministically()
        {
            var file = Environment.GetEnvironmentVariable("KATARUNE_REVIEW_PACKAGE");
            if (!File.Exists(file)) Assert.Ignore("需要本地原始角色运行清单。");
            using var p = new TransitionPreview(file);
            int Key(string name) => p.clips.FindIndex(c => c.key == name);
            p.Select(Key("run-start"), Key("run"));
            Assert.AreEqual(p.B.Last, p.B.At(-1));
            Assert.AreEqual(0, p.B.At(p.B.Period));
            var main = new TransitionLane { exit = p.A.Last, entry = 28 };
            var other = new TransitionLane { exit = 23, entry = 5, delay = 2, blend = 8 };
            var extras = p.bones.Where((_, i) => p.boneNames[i].StartsWith("辅骨")).ToArray();
            p.Sample(main, main, 0, true);
            var hips = p.bones[0].position;
            var initial = extras.Select(t => t.localRotation).ToArray();
            p.Sample(other, other, 0, true);
            var expected = extras.Select(t => t.localRotation).ToArray();
            Assert.Greater(expected.Select((q,i) => Quaternion.Angle(initial[i], q)).Max(), 1f);
            p.Sample(main, other, 0, false);
            Assert.Less(Vector3.Distance(hips, p.bones[0].position), .0001f);
            Assert.Less(expected.Select((q,i) => Quaternion.Angle(extras[i].localRotation, q)).Max(), .1f);
            p.Sample(main, other, 5, false);
            p.Sample(main, other, 0, false);
            Assert.Less(Vector3.Distance(hips, p.bones[0].position), .0001f);
            foreach (var stop in new[] { "run-stop-left", "run-stop-left+Mirror" })
            {
                p.Select(Key("run"), Key(stop));
                p.Sample(main, other, -1, false);
                p.Sample(main, other, 0, false);
            }
        }
    }
}
