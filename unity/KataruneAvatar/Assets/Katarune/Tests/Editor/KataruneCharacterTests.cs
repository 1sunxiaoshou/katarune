using System;
using System.IO;
using System.Linq;
using Katarune.Avatar.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UniHumanoid;
using Object = UnityEngine.Object;
using Channel = Katarune.Avatar.KataruneCharacter.Channel;
using Binding = Katarune.Avatar.KataruneCharacter.Binding;

namespace Katarune.Avatar.Tests
{
    public sealed class KataruneCharacterTests
    {
        private KataruneCharacter _config;
        private SkinnedMeshRenderer _skin;
        private Mesh _mesh;

        [SetUp]
        public void Create()
        {
            _config = new GameObject("Character").AddComponent<KataruneCharacter>();
            _skin = new GameObject("Face").AddComponent<SkinnedMeshRenderer>();
            _skin.transform.SetParent(_config.transform);
            _mesh = new Mesh { vertices = new[] { Vector3.zero } };
            foreach (var name in new[] { "Smile", "blink", "Aa", "LookLeft" })
                _mesh.AddBlendShapeFrame(name, 100, new[] { Vector3.up }, null, null);
            _skin.sharedMesh = _mesh;
            _skin.SetBlendShapeWeight(0, 20);
        }

        [TearDown]
        public void Destroy()
        {
            Object.DestroyImmediate(_skin.gameObject);
            Object.DestroyImmediate(_config.gameObject);
            Object.DestroyImmediate(_mesh);
        }

        private Binding Bind(Channel channel, string shape, float weight = 100) =>
            new() { channel = channel, renderer = _skin, shape = shape, weight = weight };

        [Test]
        public void RejectsBrokenConflictingOrIneffectiveBindings()
        {
            void Reject(params Binding[] bindings)
            {
                _config.bindings = bindings;
                Assert.Throws<InvalidDataException>(() => _config.ValidateBindings(false));
            }
            var smile = Bind(Channel.Happy, "Smile");
            Reject(smile, smile);
            Reject(Bind(Channel.Happy, "Renamed"));
            Reject(Bind(Channel.Happy, "Smile", float.NaN));
            Reject(Bind(Channel.Happy, "Smile", 20));
            Reject(Bind((Channel)99, "Smile"));
            Reject(default(Binding));
            _config.bindings = new[] { smile };
            Assert.Throws<InvalidDataException>(() => _config.ValidateBindings(true));
            _skin.transform.SetParent(null);
            Reject(smile);
        }

        [Test]
        public void NativeFaceCombinesTargetsRestoresBaselineAndHonoursDanceOwnership()
        {
            _config.bindings = new[] { Bind(Channel.Happy, "Smile", 80), Bind(Channel.Relaxed, "Smile", 50),
                Bind(Channel.Blink, "blink"), Bind(Channel.Aa, "Aa"), Bind(Channel.LookLeft, "LookLeft") };
            _config.ValidateBindings(false);
            var driver = new PrefabFace(_config);
            Assert.That(driver.SupportsAffect(AvatarAffectPreset.Relaxed), Is.True);
            Assert.That(driver.SupportsAffect(AvatarAffectPreset.Sad), Is.False);
            var frame = new AvatarPoseFrame { Happy = .75f, Relaxed = 1, Blink = .5f, Aa = 1.5f, GazeYaw = 9 };
            var tracks = new AvatarVrmAnimationTracks();
            float[] Weights() => Enumerable.Range(0, 4).Select(_skin.GetBlendShapeWeight).ToArray();
            driver.Apply(frame, tracks, false);
            Assert.That(Weights(), Is.EqualTo(new[] { 65f, 50f, 100f, 50f }));
            tracks.Expressions[PrefabFace.Key(Channel.Aa)] = .25f;
            driver.Apply(frame, tracks, true);
            Assert.That(Weights(), Is.EqualTo(new[] { 20f, 0f, 25f, 0f }));
            driver.Reset();
            Assert.That(Weights(), Is.EqualTo(new[] { 20f, 0f, 0f, 0f }));
        }

        [Test]
        public void SingleShapeExpressionHonoursBaselineAndManualOnlyGrants()
        {
            _config.bindings = new[] { Bind(Channel.Happy, "blink") };
            var declaration = new AvatarCapabilityDeclaration {
                expressions = new[] { new AvatarExpressionDeclaration {
                    key = "smile", name = "微笑", description = "受到表扬", source = "Smile"
                } }
            };
            _config.ValidateBindings(false);
            var caps = new AvatarCapabilitySet(AvatarAffectCapabilities.None, declaration: declaration);
            Assert.That(caps.SupportsExpression("smile", true), Is.False);
            Assert.That(caps.SupportsExpression("smile", false), Is.True);
            Assert.Throws<ArgumentException>(() => caps.SelectExpression(AvatarBehaviorSettings.Default, "smile", true));
            var selected = caps.SelectExpression(AvatarBehaviorSettings.Default, "smile", false);
            var frame = new AvatarPoseFrame { Happy = 1, Expression = selected.Expression };
            var driver = new PrefabFace(_config, declaration);
            driver.Apply(frame, null, false);
            Assert.That(_skin.GetBlendShapeWeight(0), Is.EqualTo(100));
            Assert.That(_skin.GetBlendShapeWeight(1), Is.Zero, "No legacy affect mixing");
            driver.Apply(frame, null, true);
            Assert.That(_skin.GetBlendShapeWeight(0), Is.EqualTo(20));
            driver.Apply(frame, null, false);
            driver.Reset();
            Assert.That(_skin.GetBlendShapeWeight(0), Is.EqualTo(20));
            declaration.expressions[0].source = "gone";
            Assert.Throws<InvalidDataException>(() => new PrefabFace(_config, declaration));
            declaration.expressions[0].source = "blink";
            _config.bindings = new[] { Bind(Channel.Blink, "blink") };
            Assert.Throws<InvalidDataException>(() => new PrefabFace(_config, declaration));
        }

        [Test]
        public void PreparingAgainPreservesVariantAndDoesNotChangeBase()
        {
            var folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "CharacterTest" + Guid.NewGuid().ToString("N")));
            var root = new GameObject("Base");
            try
            {
                string source = folder + "/Source.prefab", dest = folder + "/Editable.prefab";
                var original = PrefabUtility.SaveAsPrefabAsset(root, source);
                CharacterPrefabBuilder.PrepareVariant(source, dest, c => c.eyeRange = new Vector2(12, 8));
                var again = CharacterPrefabBuilder.PrepareVariant(source, dest, _ => Assert.Fail("Reinitialized existing variant"));
                Assert.That(again.GetComponent<KataruneCharacter>().eyeRange, Is.EqualTo(new Vector2(12, 8)));
                Assert.That(again.activeSelf, Is.False);
                Assert.That(original.activeSelf, Is.True);
                Assert.That(original.GetComponent<KataruneCharacter>(), Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(root);
                if (!string.IsNullOrEmpty(folder)) AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void WhitelistUsesSeparateKeysAndDeniesUnlistedCommands()
        {
            var package = JsonUtility.FromJson<AvatarCharacterPackage>(
                "{\"expressions\":[{\"key\":\"wave\",\"name\":\"微笑\",\"description\":\"问候\",\"source\":\"Smile\"}]," +
                "\"aiWhitelist\":{\"actions\":[\"wave\"],\"expressions\":[]}}");
            var wave = new AvatarActionInfo("id", "挥手", key: "wave");
            package.Validate();
            package.ValidateActions(new[] { wave });
            var caps = new AvatarCapabilitySet(AvatarAffectCapabilities.None, declaration: package);
            Assert.That(caps.AllowsAction(wave), Is.True);
            Assert.That(caps.SupportsExpression("wave", true), Is.False);
            Assert.That(caps.SupportsExpression("neutral", true), Is.False);
            Assert.That(caps.SupportsExpression("wave", false), Is.True);
            package.aiWhitelist.expressions = new[] { "wave" };
            Assert.That(caps.SupportsExpression("wave", true), Is.True);
            Assert.That(caps.SupportsExpression("neutral", true), Is.True);
            package.aiWhitelist.expressions = new[] { "missing" };
            Assert.Throws<InvalidDataException>(() => package.Validate());
            Assert.Throws<InvalidDataException>(() => package.ValidateActions(Array.Empty<AvatarActionInfo>()));
        }

        [Test]
        public void MagicaClothBodyCollidersPassPrefabValidation()
        {
            if (!PrefabClothBridge.Available) Assert.Ignore("Magica Cloth 2 is not installed.");
            var root = new GameObject("NativeRig");
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }, triangles = new[] { 0, 1, 2 } };
            try
            {
                Transform Bone(string name, Transform parent, Vector3 pos)
                {
                    var node = new GameObject(name).transform;
                    node.SetParent(parent, false);
                    node.position = pos;
                    return node;
                }
                var hips = Bone("Hips", root.transform, new Vector3(0, .9f, 0));
                var spine = Bone("Spine", hips, new Vector3(0, 1.05f, 0));
                var chest = Bone("Chest", spine, new Vector3(0, 1.25f, 0));
                var neck = Bone("Neck", chest, new Vector3(0, 1.42f, 0));
                var head = Bone("Head", neck, new Vector3(0, 1.52f, 0));
                var lUpLeg = Bone("LeftUpperLeg", hips, new Vector3(-.1f, .85f, 0));
                var lLoLeg = Bone("LeftLowerLeg", lUpLeg, new Vector3(-.1f, .45f, 0));
                var lFoot = Bone("LeftFoot", lLoLeg, new Vector3(-.1f, .05f, 0));
                var rUpLeg = Bone("RightUpperLeg", hips, new Vector3(.1f, .85f, 0));
                var rLoLeg = Bone("RightLowerLeg", rUpLeg, new Vector3(.1f, .45f, 0));
                var rFoot = Bone("RightFoot", rLoLeg, new Vector3(.1f, .05f, 0));
                var lUpArm = Bone("LeftUpperArm", chest, new Vector3(-.18f, 1.35f, 0));
                var lLoArm = Bone("LeftLowerArm", lUpArm, new Vector3(-.42f, 1.35f, 0));
                var lHand = Bone("LeftHand", lLoArm, new Vector3(-.65f, 1.35f, 0));
                var rUpArm = Bone("RightUpperArm", chest, new Vector3(.18f, 1.35f, 0));
                var rLoArm = Bone("RightLowerArm", rUpArm, new Vector3(.42f, 1.35f, 0));
                var rHand = Bone("RightHand", rLoArm, new Vector3(.65f, 1.35f, 0));

                var human = root.AddComponent<Humanoid>();
                human.AssignBones(new[] {
                    (HumanBodyBones.Hips, hips), (HumanBodyBones.Spine, spine), (HumanBodyBones.Chest, chest),
                    (HumanBodyBones.Neck, neck), (HumanBodyBones.Head, head),
                    (HumanBodyBones.LeftUpperLeg, lUpLeg), (HumanBodyBones.LeftLowerLeg, lLoLeg), (HumanBodyBones.LeftFoot, lFoot),
                    (HumanBodyBones.RightUpperLeg, rUpLeg), (HumanBodyBones.RightLowerLeg, rLoLeg), (HumanBodyBones.RightFoot, rFoot),
                    (HumanBodyBones.LeftUpperArm, lUpArm), (HumanBodyBones.LeftLowerArm, lLoArm), (HumanBodyBones.LeftHand, lHand),
                    (HumanBodyBones.RightUpperArm, rUpArm), (HumanBodyBones.RightLowerArm, rLoArm), (HumanBodyBones.RightHand, rHand),
                });
                var skin = new GameObject("Body").AddComponent<SkinnedMeshRenderer>();
                skin.transform.SetParent(root.transform, false);
                skin.sharedMesh = mesh;
                skin.sharedMaterial = material;

                PrefabClothBridge.AttachBodyColliders(human, 1.6f);
                var attached = root.GetComponentsInChildren<Transform>(true).Count(t => t.name.StartsWith("MC2_"));
                Assert.That(attached, Is.EqualTo(11));

                root.SetActive(false);
                Assert.DoesNotThrow(() => CharacterPrefab.Validate(root));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(material);
            }
        }
    }
}
