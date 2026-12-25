using System.IO;
using System.Linq;
using Katarune.Avatar.Editor;
using NUnit.Framework;
using UniHumanoid;
using UnityEditor;
using UnityEngine;
using Channel = Katarune.Avatar.KataruneCharacter.Channel;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Tests
{
    public sealed class OriginalFaceTests
    {
        private GameObject _root;
        private Mesh _mesh;

        [TearDown]
        public void CleanUp()
        {
            if (_root) Object.DestroyImmediate(_root);
            if (_mesh) Object.DestroyImmediate(_mesh);
        }

        [Test]
        public void HeadAndEyesFollowInBindSpaceWithoutAccumulation()
        {
            _root = new GameObject("Avatar");
            var config = _root.AddComponent<KataruneCharacter>();
            var root = _root.transform;
            root.rotation = Quaternion.Euler(0, 55f, 0);
            Transform Joint(Transform parent, Vector3 rest)
            {
                var bone = new GameObject("Joint").transform;
                bone.SetParent(parent, false);
                bone.localRotation = Quaternion.Euler(rest);
                return bone;
            }
            var neck = Joint(root, new Vector3(21, 90, -80));
            var head = Joint(neck, new Vector3(12, -8, -15));
            var left = config.leftEyePivot = Joint(head, new Vector3(-90, 21, 45));
            var right = config.rightEyePivot = Joint(head, new Vector3(-90, -21, -45));
            var headBind = Quaternion.Inverse(root.rotation) * head.rotation;
            var eyeBind = Quaternion.Inverse(root.rotation) * left.rotation;
            var bind = new[] { neck, head, left, right }.Select(j => j.localRotation).ToArray();
            var gaze = new OriginalGaze(root, head, neck, config);
            root.rotation = Quaternion.Euler(0, -70f, 0);
            var frame = new AvatarPoseFrame {
                TrackingActive = true, GazeYaw = 10, GazePitch = 4, HeadGaze = new Vector2(6, 3),
                HasAuthoredBodyPose = true, ProceduralBodyWeight = 0
            };
            for (var i = 0; i < 60; i++) gaze.Apply(frame, null, false);
            Vector3 Forward(Transform bone, Quaternion rest) =>
                Quaternion.Inverse(root.rotation) * bone.rotation * Quaternion.Inverse(rest) * Vector3.forward;
            var direction = Forward(head, headBind);
            Assert.That(direction.x, Is.EqualTo(-.1045f).Within(.002f));
            Assert.That(direction.y, Is.EqualTo(.0523f).Within(.002f));
            var target = Quaternion.Euler(-7, -16, 0) * Vector3.forward;
            Assert.That(Vector3.Distance(Forward(left, eyeBind), target), Is.LessThan(.0001f));

            gaze.Apply(frame, null, true);
            var joints = new[] { neck, head, left, right };
            for (var i = 0; i < joints.Length; i++)
                Assert.That(Quaternion.Angle(joints[i].localRotation, bind[i]), Is.LessThan(.05f));
            var authored = bind[1] * Quaternion.Inverse(headBind) * Quaternion.Euler(0, 5f, 0) * headBind;
            head.localRotation = authored;
            gaze.Apply(frame, null, false);
            Assert.That(Vector3.Distance(Forward(left, eyeBind), target), Is.LessThan(.0001f));
            frame.TrackingActive = false;
            gaze.Apply(frame, null, false);
            Assert.That(Quaternion.Angle(head.localRotation, authored), Is.LessThan(.05f));
            Assert.That(Quaternion.Angle(left.localRotation, bind[2]), Is.LessThan(.05f));
            var tracks = new AvatarVrmAnimationTracks { LookAt = new Vector2(9, 2) };
            gaze.Apply(frame, tracks, true);
            Assert.That(Quaternion.Angle(left.localRotation, bind[2]), Is.EqualTo(9.22f).Within(.03f));
            frame.TrackingActive = true;
            tracks.Clear();
            tracks.AuthoredGaze = true;
            var authoredEye = bind[2] * Quaternion.Euler(3f, -6f, 7f);
            left.localRotation = authoredEye;
            gaze.Apply(frame, tracks, false);
            Assert.That(Quaternion.Angle(left.localRotation, authoredEye), Is.LessThan(.05f));
            Assert.That(Quaternion.Angle(head.localRotation, authored), Is.LessThan(.05f));
            tracks.Clear();
            Assert.That(tracks.AuthoredGaze, Is.False);
            left.localRotation = bind[2];
            gaze.Apply(frame, tracks, false);
            Assert.That(Vector3.Distance(Forward(left, eyeBind), target), Is.LessThan(.0001f));
            gaze.Restore();
            Assert.That(Quaternion.Angle(left.localRotation, bind[2]), Is.LessThan(.05f));
        }

        [Test]
        public void TrackingAtTheCenterIsDistinctFromDisabled()
        {
            var model = new AvatarBehaviorModel();
            model.ApplySettings(AvatarBehaviorSettings.Default.WithGazeTracking(AvatarGazeTrackingMode.Camera));
            Assert.That(model.Tick(.016f, Vector2.zero).TrackingActive, Is.True);
            model.ApplySettings(AvatarBehaviorSettings.Default.WithGazeTracking(AvatarGazeTrackingMode.None));
            Assert.That(model.Tick(.016f, Vector2.zero).TrackingActive, Is.False);
        }

        [Test]
        public void AbsoluteFacePosesShareOneWeightBudget()
        {
            _root = new GameObject("Avatar");
            var config = _root.AddComponent<KataruneCharacter>();
            var skin = _root.AddComponent<SkinnedMeshRenderer>();
            _mesh = new Mesh { vertices = new[] { Vector3.zero } };
            foreach (var name in new[] { "Default", "Wide", "Small", "Smile" })
                _mesh.AddBlendShapeFrame(name, 100, new[] { Vector3.up }, null, null);
            skin.sharedMesh = _mesh;
            skin.SetBlendShapeWeight(0, 100f);
            config.absolutePoseDefaults = new[] { new KataruneCharacter.ShapeTarget { renderer = skin, shape = "Default" } };
            KataruneCharacter.Binding Bind(Channel channel, string shape, float weight) =>
                new() { renderer = skin, channel = channel, shape = shape, weight = weight };
            config.bindings = new[] { Bind(Channel.Aa, "Wide", 100), Bind(Channel.Oh, "Wide", 70), Bind(Channel.Oh, "Small", 30) };
            config.ValidateBindings(false);
            var driver = new PrefabFace(config, new AvatarCapabilityDeclaration {
                expressions = new[] { new AvatarExpressionDeclaration {
                    key = "smile", name = "微笑", description = "微笑", source = "Smile"
                } }
            });
            float[] Weights() => Enumerable.Range(0, 4).Select(skin.GetBlendShapeWeight).ToArray();
            var frame = new AvatarPoseFrame { Aa = .25f, Oh = .5f, Expression = "smile" };
            driver.Apply(frame, null, false);
            Assert.That(Weights(), Is.EqualTo(new[] { 0f, 60f, 15f, 25f }).Within(.001f));
            frame.Oh = frame.Aa = 1f;
            driver.Apply(frame, null, false);
            Assert.That(Weights(), Is.EqualTo(new[] { 0f, 85f, 15f, 0f }).Within(.001f));
            var tracks = new AvatarVrmAnimationTracks();
            tracks.Expressions[PrefabFace.Key(Channel.Aa)] = .4f;
            driver.Apply(frame, tracks, true);
            Assert.That(Weights(), Is.EqualTo(new[] { 60f, 40f, 0f, 0f }).Within(.001f));
            tracks.Clear();
            frame.Aa = frame.Oh = 0f;
            tracks.Shapes["Default"] = 1f;
            tracks.Shapes["Wide"] = .000002f;
            driver.Apply(frame, tracks, false);
            Assert.That(Weights(), Is.EqualTo(new[] { 0f, 0f, 0f, 100f }));
            // Show clips contain additive poses on top of a full default; never
            // normalize the authored weights as if they were manual visemes.
            tracks.Shapes["Wide"] = .2f;
            tracks.Shapes["Small"] = .5f;
            driver.Apply(frame, tracks, false);
            Assert.That(Weights(), Is.EqualTo(new[] { 100f, 20f, 50f, 0f }).Within(.001f));
            frame.Aa = .5f;
            driver.Apply(frame, tracks, false);
            Assert.That(Weights(), Is.EqualTo(new[] { 50f, 60f, 25f, 0f }).Within(.001f));
            tracks.Clear();
            driver.Apply(frame, tracks, false);
            Assert.That(Weights(), Is.EqualTo(new[] { 0f, 50f, 0f, 50f }).Within(.001f));
            driver.Reset();
            Assert.That(Weights(), Is.EqualTo(new[] { 100f, 0f, 0f, 0f }));
            skin.SetBlendShapeWeight(0, 0f);
            Assert.Throws<InvalidDataException>(() => config.ValidateBindings(false));
        }

        [Test]
        public void OriginalSamplePupilsFollowBothAxes()
        {
            var path = (System.Environment.GetEnvironmentVariable("KATARUNE_ORIGINAL_SOURCE")
                ?? "Assets/KataruneLocal/OriginalSample") + "/Character.prefab";
            if (!File.Exists(path)) Assert.Ignore("Requires the local original sample.");
            _root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            var animator = _root.GetComponentInChildren<Animator>(true);
            animator.Rebind();
            var neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            _root.AddComponent<Humanoid>().AssignBones(new[] { (HumanBodyBones.Neck, neck), (HumanBodyBones.Head, head) });
            _root.AddComponent<OriginalAvatarBinding>().skeleton = animator.transform;
            Object.DestroyImmediate(animator);
            var config = _root.AddComponent<KataruneCharacter>();
            NativeCharacterBuilder.BindOriginalFace(config, requirePupilMesh: true);
            var gaze = new OriginalGaze(_root.transform, head, neck, config);
            var skins = _root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var pupil = skins.Single(s => s.name == "Pupil");
            _mesh = new Mesh();
            Vector3[] Pupils(float yaw, float pitch)
            {
                gaze.Apply(new AvatarPoseFrame { TrackingActive = true, GazeYaw = yaw, GazePitch = pitch }, null, false);
                pupil.BakeMesh(_mesh);
                var vertices = _mesh.vertices;
                Vector3 Center(bool left)
                {
                    var side = vertices.Where(v => (v.x < 0) == left).ToArray();
                    return side.Aggregate(Vector3.zero, (a, b) => a + b) / side.Length;
                }
                return new[] { Center(true), Center(false) };
            }
            var center = Pupils(0, 0);
            var right = Pupils(12, 0);
            var left = Pupils(-12, 0);
            var up = Pupils(0, 8);
            var down = Pupils(0, -8);
            for (var i = 0; i < 2; i++)
            {
                Assert.That(right[i].x - center[i].x, Is.LessThan(-.003f));
                Assert.That(left[i].x - center[i].x, Is.GreaterThan(.003f));
                Assert.That(up[i].y - center[i].y, Is.GreaterThan(.002f));
                Assert.That(down[i].y - center[i].y, Is.LessThan(-.002f));
            }
            gaze.Restore();
            var face = new PrefabFace(config, new AvatarCapabilityDeclaration());
            var lids = skins.Single(s => s.name == "Face_Eye");
            var mouth = skins.Single(s => s.name == "Face");
            var frame = new AvatarPoseFrame { Blink = .6f, Ee = 1f };
            face.Apply(frame, null, false);
            float Weight(SkinnedMeshRenderer mesh, string name) => mesh.GetBlendShapeWeight(mesh.sharedMesh.GetBlendShapeIndex(name));
            Assert.That(Weight(lids, "Eye_Default"), Is.EqualTo(40f).Within(.01f));
            Assert.That(Weight(lids, "Eye_WinkA_L"), Is.EqualTo(60f).Within(.01f));
            Assert.That(Weight(lids, "Eye_WinkA_R"), Is.EqualTo(60f).Within(.01f));
            Assert.That(Weight(mouth, "Mouth_Default"), Is.Zero);
            Assert.That(Weight(mouth, "Mouth_A01"), Is.EqualTo(40f));
            Assert.That(Weight(mouth, "Mouth_Open01"), Is.EqualTo(60f));
            var tracks = new AvatarVrmAnimationTracks();
            tracks.Shapes["Eye_Default"] = 1f;
            tracks.Shapes["Eye_WinkB_L"] = .9f;
            tracks.Shapes["Brow_Default"] = 1f;
            tracks.Shapes["Brow_Down_R"] = .75f;
            face.Apply(frame, tracks, false);
            var brows = skins.Single(s => s.name == "Brow");
            Assert.That(Weight(lids, "Eye_Default"), Is.EqualTo(100f));
            Assert.That(Weight(lids, "Eye_WinkA_L"), Is.Zero);
            Assert.That(Weight(lids, "Eye_WinkB_L"), Is.EqualTo(90f));
            Assert.That(Weight(brows, "Brow_Down_R"), Is.EqualTo(75f));
            face.Reset();
            Assert.That(Weight(lids, "Eye_WinkB_L"), Is.Zero);
            Assert.That(Weight(brows, "Brow_Down_R"), Is.Zero);
        }
    }
}
