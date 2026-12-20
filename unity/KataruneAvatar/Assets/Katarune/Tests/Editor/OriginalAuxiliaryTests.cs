using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Katarune.Avatar.Tests
{
    public sealed class OriginalAuxiliaryTests
    {
        [Test]
        public void SkirtHasTrailingSampleBeyondStopTime()
        {
            const string path = "Assets/KataruneLocal/OriginalSample/Ani_Avatar_Girl_Claymore_MarionetteNew_Standby.anim";
            var raw = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (!raw) Assert.Ignore("本地未导入原始待机。");
            var stop = AnimationUtility.GetAnimationClipSettings(raw).stopTime;
            Assert.That((raw.length - stop) * raw.frameRate, Is.EqualTo(1f).Within(.001f));
            var rotation = AnimationUtility.GetCurveBindings(raw).Single(b =>
                b.path.EndsWith("/Bone_SkirtA01_M", StringComparison.Ordinal) &&
                b.propertyName == "m_LocalRotation.w");
            var curve = AnimationUtility.GetEditorCurve(raw, rotation);
            Assert.That(curve.keys[^1].time, Is.EqualTo(raw.length).Within(.0001f));
        }
    }
}
