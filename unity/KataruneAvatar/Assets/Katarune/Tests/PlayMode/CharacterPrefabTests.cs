#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using UniVRM10;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Tests
{
    public sealed class CharacterPrefabTests
    {
        [UnityTest]
        public IEnumerator CompiledNativeBindsFaceToInstanceAndRestoresAuthoredDefaults()
        {
            var path = Path.GetFullPath(Path.Combine(Application.dataPath,
                "../../../.test-dist/character-prefabs/klee.prefab.bundle"));
            if (!File.Exists(path)) Assert.Ignore("Run npm run build:characters -- --prefabs klee first.");
            var package = new AvatarCharacterPackage {
                id = "compiled-native", model = path, body = new AvatarPackageBody { height = 1.3f, radius = .21f },
                actions = Array.Empty<AvatarPackageAction>()
            };
            var host = new GameObject("Native test");
            try
            {
                var visuals = host.AddComponent<AvatarVisualController>();
                visuals.Configure();
                var motions = host.AddComponent<AvatarMotionController>();
                motions.Configure();
                var loader = new UniVrmAvatarLoader(visuals, motions);
                var loading = loader.LoadPackageAsync(package, new AvatarPresentationSettings(false), CancellationToken.None);
                while (!loading.IsCompleted) yield return null;
                using var candidate = loading.GetAwaiter().GetResult();
                var model = candidate.Model;
                var config = model.RootTransform.GetComponent<KataruneCharacter>();
                Assert.That(config.bindings.All(b => b.renderer.transform.IsChildOf(model.RootTransform)), Is.True);
                Assert.That(model.Capabilities.SupportsAffect(AvatarAffectPreset.Happy), Is.True);
                Assert.That(model.Capabilities.SupportsAffect(AvatarAffectPreset.Relaxed), Is.False);
                model.Show();
                float Weight(string name)
                {
                    var mesh = config.bindings.First(b => b.shape == name).renderer;
                    return mesh.GetBlendShapeWeight(mesh.sharedMesh.GetBlendShapeIndex(name));
                }
                model.Driver.Apply(new AvatarPoseFrame { Happy = .5f, Blink = .75f });
                yield return null;
                Assert.That(Weight("Brow_Smily_L"), Is.EqualTo(50));
                Assert.That(Weight("Mouth_Smile01"), Is.EqualTo(50));
                Assert.That(Weight("Eye_Default"), Is.EqualTo(25));
                Assert.That(Weight("Eye_WinkA_L"), Is.EqualTo(75));
                Assert.That(Weight("Eye_WinkA_R"), Is.EqualTo(75));
                model.Driver.Apply(new AvatarPoseFrame { Aa = .75f });
                yield return null;
                Assert.That(Weight("Mouth_A01"), Is.EqualTo(75));
                Assert.That(Weight("Mouth_Default"), Is.EqualTo(25));
                Assert.That(Weight("Mouth_Smile01"), Is.Zero);
                model.Driver.ResetPose();
                Assert.That(Weight("Mouth_Default"), Is.EqualTo(100));
                Assert.That(Weight("Mouth_A01"), Is.Zero);
                Assert.That(Weight("Eye_Default"), Is.EqualTo(100));
            }
            finally { Object.Destroy(host); }
        }

        [UnityTest]
        public IEnumerator CompiledDefaultRetainsFaceAndSpringsAndReleasesItsBundle()
        {
            var path = Path.GetFullPath(Path.Combine(Application.dataPath,
                "../../../.test-dist/character-prefabs/default.prefab.bundle"));
            if (!File.Exists(path)) Assert.Ignore("Run npm run build:characters -- --prefabs default first.");
            var package = new AvatarCharacterPackage {
                id = "compiled-default", model = path, body = new AvatarPackageBody { height = 1.4f, radius = .21f },
                actions = Array.Empty<AvatarPackageAction>()
            };
            var host = new GameObject("Prefab test");
            try
            {
                var visuals = host.AddComponent<AvatarVisualController>();
                visuals.Configure();
                var motions = host.AddComponent<AvatarMotionController>();
                motions.Configure();
                var loader = new UniVrmAvatarLoader(visuals, motions);
                var loading = loader.LoadPackageAsync(package, new AvatarPresentationSettings(false), CancellationToken.None);
                while (!loading.IsCompleted) yield return null;
                using var candidate = loading.GetAwaiter().GetResult();
                var model = candidate.Model;
                var root = model.RootTransform.gameObject;
                Assert.That(root.GetComponent<KataruneCharacter>().bindings, Is.Empty);
                Assert.That(root.activeSelf, Is.False);
                var vrm = root.GetComponent<Vrm10Instance>();
                Assert.That(vrm, Is.Not.Null);
                Assert.That(root.GetComponents<Animator>(), Has.Length.EqualTo(1));
                Assert.That(root.GetComponent<PrefabPoseDriver>().SupportsKaze, Is.False);
                Assert.That(root.GetComponent<PrefabSpringProfile>(), Is.Null);
                Assert.That(model.Driver.SupportsAffect(AvatarAffectPreset.Happy), Is.True);
                Assert.That(((IAvatarGazeGeometryProvider)model.Driver).TryGetGazeGeometry(out _), Is.True);
                model.Show();
                var renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>();
                float Weight(string name) => renderers.Select(mesh =>
                {
                    var index = mesh.sharedMesh.GetBlendShapeIndex(name);
                    return index < 0 ? 0f : mesh.GetBlendShapeWeight(index);
                }).Max();
                model.Driver.Apply(new AvatarPoseFrame { Aa = .8f, Blink = .7f });
                yield return null;
                Assert.That(Weight("あ"), Is.GreaterThan(50f));
                Assert.That(Weight("まばたき"), Is.GreaterThan(50f));
                model.Driver.ResetPose();
                yield return null;
                Assert.That(Weight("あ"), Is.LessThan(.01f));
                Assert.That(Weight("まばたき"), Is.LessThan(.01f));

                var joints = vrm.SpringBone.Springs.SelectMany(s => s.Joints).ToArray();
                Assert.That(joints, Is.Not.Empty);
                var rest = joints.Select(j => j.transform.localRotation).ToArray();
                root.transform.rotation = Quaternion.Euler(0, 35, 0);
                for (var i = 0; i < 5; i++) yield return null;
                Assert.That(joints.Select((j, i) => Quaternion.Angle(rest[i], j.transform.localRotation)).Max(),
                    Is.GreaterThan(.1f));
                Assert.That(renderers.All(r => !r.HasPropertyBlock()), Is.True,
                    "Sample shader overrides must not be written to MToon renderers");
            }
            finally { Object.Destroy(host); }
            yield return null;
            Assert.That(AssetBundle.GetAllLoadedAssetBundles().Any(b => b.name == Path.GetFileName(path)), Is.False);
        }
    }
}
#endif
