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
        public IEnumerator CompiledDefaultRetainsFaceAndSpringsAndReleasesItsBundle()
        {
            var path = Path.GetFullPath(Path.Combine(Application.dataPath,
                "../../../.test-dist/character-prefabs/default.prefab.bundle"));
            if (!File.Exists(path)) Assert.Ignore("Run npm run build:characters -- --prefabs default first.");
            var package = new AvatarCharacterPackage { descriptorVersion = 1,
                id = "compiled-default", model = path, body = new AvatarPackageBody { height = 1.4f, radius = .21f },
                expressions = new[] { new AvatarExpressionDeclaration { key = "happy", name = "开心", description = "微笑", source = "happy" } },
                grants = new() { expressions = new[] { "happy" } },
                actions = Array.Empty<AvatarPackageAction>()
            };
            var host = new GameObject("Prefab test");
            try
            {
                var visuals = host.AddComponent<AvatarVisualController>();
                visuals.Configure();
                var motions = host.AddComponent<AvatarMotionController>();
                motions.Configure();
                var loader = new AvatarModelLoader(visuals, motions);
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
                Assert.That(model.Capabilities.SupportsExpression("happy", true), Is.True);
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
