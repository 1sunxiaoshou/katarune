using UnityEngine.Animations.Rigging;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Katarune.Avatar.Tests
{
    public sealed class AvatarGroundingTests
    {
        private static AvatarCharacterPackage ReadBody()
        {
            // Use runtime IDs that differ from author keys, as in a mounted package.
            return JsonUtility.FromJson<AvatarCharacterPackage>(@"{
                ""body"": { ""height"":1.6, ""radius"":0.2,
                    ""walk"": { ""action"":""move"", ""metersPerSecond"":1.25 },
                    ""gaits"": [{ ""action"":""fast"", ""metersPerSecond"":4,
                        ""stride"": { ""cycleMeters"":2, ""left"":[0.2,0.5], ""right"":[0.7,0.1] } }],
                    ""grounding"": { ""ankleHeight"":0.1, ""heel"":0.04, ""toe"":0.15, ""halfWidth"":0.04,
                        ""toeLift"":0.01, ""maxPelvisOffset"":0.08,
                        ""poses"": [{ ""action"":""stand"", ""left"":1, ""right"":0 }] }
                },
                ""actions"":[
                    { ""id"":""a"", ""key"":""move"", ""playback"":{ ""kind"":""loop"" } },
                    { ""id"":""b"", ""key"":""fast"", ""playback"":{ ""kind"":""loop"" } },
                    { ""id"":""c"", ""key"":""stand"", ""playback"":{ ""kind"":""oneShot"" } }
                ]
            }");
        }

        [Test]
        public void ResolveKeysOnceAndOptInPerFullBodyAction()
        {
            var package = ReadBody();
            var profile = new AvatarBodyProfile(package);
            Assert.That(profile.Gait("a"), Is.SameAs(package.body.walk));
            Assert.That(profile.Gait("b"), Is.SameAs(package.body.gaits[0]));
            Assert.That(profile.WalkActionId, Is.EqualTo("a"));
            Assert.That(profile.RunActionId, Is.EqualTo("b"));
            Assert.That(profile.SprintActionId, Is.EqualTo("b"));
            Assert.That(profile.Gait("fast"), Is.Null);
            Assert.That(profile.Stance(null).left, Is.EqualTo(1f));
            Assert.That(profile.Stance("c").right, Is.Zero);
            Assert.That(profile.Stance("b"), Is.Null);
            Assert.That(profile.Stance("unconfigured"), Is.Null);
            package.body.grounding = null;
            package.body.gaits = null;
            var old = new AvatarBodyProfile(package);
            Assert.That(old.CanMove, Is.True);
            Assert.That(old.WalkActionId, Is.EqualTo("a"));
            Assert.That(old.RunActionId, Is.EqualTo("a"));
            Assert.That(old.SprintActionId, Is.EqualTo("a"));
            Assert.That(old.Grounding, Is.Null);
            Assert.That(new AvatarBodyProfile(JsonUtility.FromJson<AvatarCharacterPackage>("{}")).Body, Is.Null);
        }

        [Test]
        public void RejectInvalidStridePoseOrShoeBeforeActivatingAvatar()
        {
            var package = ReadBody();
            var stride = package.body.gaits[0].stride;
            stride.right = new[] { 0f, 1f };
            Assert.Throws<InvalidDataException>(() => new AvatarBodyProfile(package));
            stride.right = new[] { float.NaN, .5f };
            Assert.Throws<InvalidDataException>(() => new AvatarBodyProfile(package));
            stride.right = new[] { .7f, .1f };
            package.body.grounding.poses[0].action = "fast";
            Assert.Throws<InvalidDataException>(() => new AvatarBodyProfile(package));
            package.body.grounding.poses[0].action = "stand";
            package.actions[2].playback.layer = "head";
            Assert.Throws<InvalidDataException>(() => new AvatarBodyProfile(package));
            package.actions[2].playback.layer = "body";
            package.body.grounding.toeLift = package.body.grounding.ankleHeight;
            Assert.Throws<InvalidDataException>(() => new AvatarBodyProfile(package));
        }

        [Test]
        public void SupportFadesAtBothEndsAndWrapsAcrossLoopSeam()
        {
            var interval = new[] { .85f, .25f };
            Assert.That(AvatarFootPlacement.Contact(.8f, interval), Is.Zero);
            Assert.That(AvatarFootPlacement.Contact(.87f, interval), Is.EqualTo(.5f).Within(.001f));
            Assert.That(AvatarFootPlacement.Contact(1f, interval), Is.EqualTo(1f));
            Assert.That(AvatarFootPlacement.Contact(0f, interval), Is.EqualTo(1f));
            Assert.That(AvatarFootPlacement.Contact(.23f, interval), Is.EqualTo(.5f).Within(.001f));
            Assert.That(AvatarFootPlacement.Contact(.3f, interval), Is.Zero);
        }

        [Test]
        public void PausedStrideDoesNotFreezeHeadOrGestures()
        {
            var controller = new PackageActionController();
            controller.Add(new PackageActionDefinition("move", true, 1f));
            controller.Add(new PackageActionDefinition("wave", false, 1f, layer: PackageActionLayer.UpperBody));
            controller.Add(new PackageActionDefinition("nod", false, 1f, layer: PackageActionLayer.Head));
            controller.Request("move");
            controller.Request("wave");
            controller.Request("nod");
            controller.Tick(.1f, 0f);
            controller.Tick(.2f, .5f);
            Assert.That(controller.Time, Is.EqualTo(.5f));
            Assert.That(controller.Lane(PackageActionLayer.Head).Time, Is.EqualTo(.3f).Within(1e-5f));
            Assert.That(controller.Lane(PackageActionLayer.UpperBody).Time, Is.EqualTo(.3f).Within(1e-5f));
        }

        [Test]
        public void StraightKneeUsesForwardPoleAndUnreachableTargetsNeverStretchLeg()
        {
            var root = new GameObject("Control rig");
            var hip = new GameObject("hip").transform;
            hip.SetParent(root.transform, false);
            try
            {
                var knee = new GameObject("knee").transform;
                var ankle = new GameObject("ankle").transform;
                knee.SetParent(hip, false);
                ankle.SetParent(knee, false);
                knee.localPosition = Vector3.down * .4f;
                ankle.localPosition = Vector3.down * .35f;
                var target = new Vector3(.1f, -.6f, .1f);
                var rig = new GameObject("Feet").AddComponent<Rig>();
                rig.transform.SetParent(root.transform, false);
                var leg = AvatarFootPlacement.BindLeg(rig, hip, knee, ankle);
                var builder = AvatarFootPlacement.Build(rig);
                AvatarFootPlacement.SetTarget(leg, target, Quaternion.identity, Vector3.forward);
                builder.Evaluate(0f);
                Assert.That(knee.position.z, Is.GreaterThan(.1f));
                Assert.That((ankle.position - target).magnitude, Is.LessThan(.0001f));
                AvatarFootPlacement.SetTarget(leg, Vector3.down * 2f, Quaternion.identity, Vector3.forward);
                builder.Evaluate(0f);
                Assert.That((ankle.position - hip.position).magnitude, Is.EqualTo(.75f).Within(.0001f));
                Assert.That(knee.localPosition, Is.EqualTo(Vector3.down * .4f));
                Assert.That(ankle.localPosition, Is.EqualTo(Vector3.down * .35f));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ResolvesNamedActionGameGaitsAndGaitSpecificJumpFallbacks()
        {
            var package = JsonUtility.FromJson<AvatarCharacterPackage>(@"{
                ""body"": { ""height"":1.4, ""radius"":0.21,
                    ""walk"": { ""action"":""walk"", ""metersPerSecond"":1.1 },
                    ""gaits"": [
                        { ""action"":""run"", ""metersPerSecond"":4.1 },
                        { ""action"":""sprint"", ""metersPerSecond"":5.8 },
                        { ""action"":""crouch-walk"", ""metersPerSecond"":0.8 }
                    ]
                },
                ""actions"":[
                    { ""id"":""w"", ""key"":""walk"", ""playback"":{ ""kind"":""loop"" } },
                    { ""id"":""r"", ""key"":""run"", ""playback"":{ ""kind"":""loop"" } },
                    { ""id"":""s"", ""key"":""sprint"", ""playback"":{ ""kind"":""loop"" } },
                    { ""id"":""cw"", ""key"":""crouch-walk"", ""playback"":{ ""kind"":""loop"" } },
                    { ""id"":""j"", ""key"":""jump"", ""playback"":{ ""kind"":""oneShot"" } },
                    { ""id"":""jr"", ""key"":""jump-run"", ""playback"":{ ""kind"":""oneShot"" } },
                    { ""id"":""js"", ""key"":""jump-sprint"", ""playback"":{ ""kind"":""oneShot"" } }
                ]
            }");
            var profile = new AvatarBodyProfile(package);
            Assert.That(profile.WalkActionId, Is.EqualTo("w"));
            Assert.That(profile.RunActionId, Is.EqualTo("r"));
            Assert.That(profile.SprintActionId, Is.EqualTo("s"));
            Assert.That(profile.JumpActionId("s"), Is.EqualTo("js"));
            Assert.That(profile.JumpActionId("r"), Is.EqualTo("jr"));
            Assert.That(profile.JumpActionId("w"), Is.EqualTo("j"), "Missing jump-walk falls back to base jump");
            Assert.That(profile.JumpActionId(null), Is.EqualTo("j"));
        }
    }
}
