using System;
using System.IO;
using System.Linq;
using Katarune.Avatar.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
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
        public void AutoMatchSkipsAmbiguousAndManuallyConfiguredChannels()
        {
            _config.bindings = new[] { Bind(Channel.Aa, "Smile", 60) };
            var other = new GameObject("Other").AddComponent<SkinnedMeshRenderer>();
            other.transform.SetParent(_config.transform);
            other.sharedMesh = _mesh;
            using var data = new SerializedObject(_config);
            var rows = data.FindProperty("bindings");
            KataruneCharacterEditor.MatchNames(rows, new[] { _skin, other });
            Assert.That(rows.arraySize, Is.EqualTo(1));
            KataruneCharacterEditor.MatchNames(rows, new[] { _skin });
            KataruneCharacterEditor.MatchNames(rows, new[] { _skin });
            data.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(_config.bindings.Select(b => b.shape), Is.EqualTo(new[] { "Smile", "blink", "LookLeft" }));
            Assert.That(_config.bindings[0].weight, Is.EqualTo(60));
            _config.ValidateBindings(false);
        }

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

        [TestCase("Assets/KataruneLocal/CharacterPrefabs/default.vrm", false)]
        [TestCase("Assets/KataruneLocal/PrefabCharacters/klee/character.prefab", true)]
        public void CreateEditableCharacterFromLocalAsset(string path, bool native)
        {
            if (!File.Exists(path)) Assert.Ignore("Prepare the local character assets first.");
            var dest = AssetDatabase.GenerateUniqueAssetPath("Assets/CharacterVariantTest.prefab");
            try
            {
                var variant = CharacterPrefabBuilder.PrepareVariant(path, dest, config =>
                {
                    if (native) NativeCharacterBuilder.BindSampleFace(config);
                });
                CharacterPrefab.Validate(variant);
                Assert.That(variant.GetComponent<KataruneCharacter>().bindings.Length > 0, Is.EqualTo(native));
            }
            finally { AssetDatabase.DeleteAsset(dest); }
        }
    }
}
