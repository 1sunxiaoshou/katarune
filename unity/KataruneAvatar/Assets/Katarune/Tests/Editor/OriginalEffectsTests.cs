using System.Collections.Generic;
using System.IO;
using Katarune.Avatar.Editor;
using NUnit.Framework;
using UniHumanoid;
using UnityEditor;
using UnityEngine;

namespace Katarune.Avatar.Tests
{
    public sealed class OriginalEffectsTests
    {
        [TestCase(2406598741u, "_AlphaBrightness", -1)]
        [TestCase(2212132777u, "_MainAlpha", -1)]
        [TestCase(2149499227u, "_WeaponDissolveValue", -1)]
        [TestCase(2346623285u, "_DissolveValue", -1)]
        [TestCase(2211933714u, "_BaseTex_Vspeed", -1)]
        [TestCase(2237411476u, "_EmissionScaler1", -1)]
        [TestCase(2337427896u, "_EmissionScaler3", -1)]
        [TestCase(611087316u, "_DirectionDissolveDir", 2)]
        [TestCase(955377437u, "_BaseTex_ST", 3)]
        [TestCase(1150861667u, "_CharacterDissolveV2EdgeColor", 0)]
        [TestCase(1956168035u, "_CharacterDissolveV2EdgeColor", 3)]
        [TestCase(2412011281u, "_EnableCharacterDissolveV2", -1)]
        [TestCase(1039386154u, "_CharacterDissolveV2TexST", 3)]
        public void PackedMaterialBindingsResolveOnlyAllowedChannels(uint id, string property, int component)
        {
            Assert.IsTrue(OriginalAvatarBuilder.ResolveMaterialBinding(id, out var name, out var channel));
            Assert.AreEqual(property, name);
            Assert.AreEqual(component, channel);
            Assert.IsFalse(OriginalAvatarBuilder.ResolveMaterialBinding(id ^ 0x80000000u, out _, out _));
        }

        [Test]
        public void DisplayLayersDoNotResetMotionOrShareTheirPlaybackClocks()
        {
            var root = new GameObject("root");
            try
            {
                var child = new GameObject("effect");
                child.transform.SetParent(root.transform, false);
                var marker = new GameObject("marker");
                marker.transform.SetParent(child.transform, false);
                child.SetActive(false);
                var fx = root.AddComponent<PrefabEffects>();
                fx.entries = new[] { new PrefabEffects.Entry
                {
                    root = child,
                    segments = new[] { new PrefabEffects.Segment { action = "show", emitDuration = 3f } },
                    layers = new[]
                    {
                        new PrefabEffects.Segment { action = "show", emitDuration = 3f, period = 1,
                            activations = new[] { new PrefabEffects.Activation { target = marker, active = AnimationCurve.Linear(0, 0, 1, 1) } } },
                        new PrefabEffects.Segment { action = "show", emitDuration = 3f, sampleRate = 1f,
                            transforms = new[] { new PrefabProps.BoneTrack { target = marker.transform,
                                positions = new[] { Vector3.zero, Vector3.one, 2 * Vector3.one, 3 * Vector3.one },
                                scales = new[] { Vector3.one }, rotations = new[] { Quaternion.identity } } } }
                    }
                } };
                fx.Validate(root.transform);
                fx.Sample("show", .75f, 1, .016f);
                Assert.IsTrue(marker.activeSelf);
                fx.Sample("show", 1.25f, 1, .016f);
                Assert.IsFalse(marker.activeSelf);
                Assert.AreEqual(1.25f, marker.transform.localPosition.x, .0001f);
                fx.AbortAll();
                Assert.IsFalse(child.activeSelf);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void WeightedSelectionIsStableAndMutuallyExclusive()
        {
            var a = new PrefabEffects.Segment { choiceGroup = 1, choiceEnd = .5f };
            var b = new PrefabEffects.Segment { choiceGroup = 1, choiceStart = .5f, choiceEnd = 1f };
            int count = 0;
            for (ulong i = 1; i <= 64; i++)
            {
                var first = a.Selected(i);
                Assert.AreNotEqual(first, b.Selected(i));
                Assert.AreEqual(first, a.Selected(i));
                if (first) count++;
            }
            Assert.That(count, Is.InRange(30, 34));
        }

        [Test]
        public void ExitOnlyParticlesPlayOnceAndCannotLeakAfterAbort()
        {
            var root = new GameObject("root");
            try
            {
                var tail = new GameObject("tail");
                tail.transform.SetParent(root.transform, false);
                tail.SetActive(false);
                var fx = root.AddComponent<PrefabEffects>();
                fx.entries = new[] { new PrefabEffects.Entry { root = tail, segments = new[] {
                    new PrefabEffects.Segment { action = "show", onExit = true, start = 1f, emitDuration = .3f }
                } } };
                fx.Sample("show", .9f, 1, .1f);
                Assert.IsFalse(tail.activeSelf);
                fx.Sample(null, 0, 1, .1f);
                Assert.IsTrue(tail.activeSelf);
                fx.Sample(null, 0, 1, .4f);
                Assert.IsFalse(tail.activeSelf);
                fx.Sample("show", .5f, 2, .1f);
                fx.AbortAll();
                fx.Sample(null, 0, 2, .1f);
                Assert.IsFalse(tail.activeSelf);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void SpeedLayerKeepsTurningAcrossBodyLoopAndPhaseBoundaries()
        {
            var layer = new OriginalAvatarBinding.SpeedLayer
            {
                speed = .3f, defaultValue = 1f, duration = 100f / 60f, sampleRate = 60,
                tracks = System.Array.Empty<PrefabProps.BoneTrack>(),
                changes = new[] { new OriginalAvatarBinding.SpeedChange { action = "show", time = .5f, value = 4f } }
            };
            for (var frame = 0; frame < 500; frame++)
            {
                var phase = layer.Sample("think", frame % 100 / 60f, 1, 1f / 60f);
                Assert.AreEqual(((frame + 1) * .3 / 60) % layer.duration, phase, .00001f);
            }
            var before = layer.Sample("think", 0, 2, 0f);
            Assert.AreEqual(before + .005f, layer.Sample("idle", 0, 3, 1f / 60f), .00001f);
        }

        [Test]
        public void SpeedLayerIntegratesChangesAcrossSeeksAndReplays()
        {
            var layer = new OriginalAvatarBinding.SpeedLayer
            {
                speed = .5f, defaultValue = 1f, duration = 10f, sampleRate = 60,
                tracks = System.Array.Empty<PrefabProps.BoneTrack>(),
                changes = new[] {
                    new OriginalAvatarBinding.SpeedChange { action = "show", time = .5f, value = 4f },
                    new OriginalAvatarBinding.SpeedChange { action = "show", time = 1f, value = 2f }
                }
            };
            Assert.AreEqual(2.25f, layer.Sample("show", 2, 1, .016f), .0001f);
            Assert.AreEqual(.75f, layer.Sample("show", .75f, 1, .016f), .0001f);
            Assert.AreEqual(1.25f, layer.Sample(null, 0, 1, 1f), .0001f);
            Assert.AreEqual(1.5f, layer.Sample("show", .5f, 2, .016f), .0001f);
        }

        [Test]
        public void ActionCrossfadeUsesTheActualExitAndKeepsOriginalKeys()
        {
            var a = new AnimationClip { frameRate = 60 };
            var b = new AnimationClip { frameRate = 60 };
            var binding = EditorCurveBinding.FloatCurve("child", typeof(Transform), "m_LocalPosition.x");
            try
            {
                AnimationUtility.SetEditorCurve(a, binding, AnimationCurve.Linear(0, 0, 2, 4));
                AnimationUtility.SetEditorCurve(b, binding, AnimationCurve.Constant(0, 1, 5));
                var curve = OriginalAvatarBuilder.Curve(new[] { a, b }, new[] { 1f, 1f }, binding, new[] { 0f, .5f });
                Assert.AreEqual(2, curve.Evaluate(1), .0001f);
                Assert.AreEqual(3.75f, curve.Evaluate(1.25f), .0001f);
                Assert.AreEqual(5, curve.Evaluate(1.5f), .0001f);
                Assert.AreEqual(4, AnimationUtility.GetEditorCurve(a, binding).Evaluate(2), .0001f);
            }
            finally { Object.DestroyImmediate(a); Object.DestroyImmediate(b); }
        }

        [Test]
        public void AdditionalMaterialsDrawTheLastSubmeshWithoutDuplicatingItsTriangles()
        {
            var dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            var source = Directory.CreateDirectory(Path.Combine(dir, "ToonSource")).FullName;
            var go = new GameObject("Veil");
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }, triangles = new[] { 0, 1, 2 } };
            var shadow = new Material(Shader.Find(NativeToonStudy.EffectShader)) { name = "Shadow" };
            var veil = new Material(shadow) { name = "Veil" };
            try
            {
                var renderer = go.AddComponent<SkinnedMeshRenderer>();
                renderer.sharedMesh = mesh;
                renderer.sharedMaterial = shadow;
                File.WriteAllText(Path.Combine(dir, "model.meta.json"),
                    @"{'renderers':[{'name':'Veil','skinned':true,'triangles':[1],'materials':['Shadow','Veil']}]}");
                var layers = OriginalAvatarBuilder.ReadMaterialLayers(new[] { renderer }, source, null, avatar: true);
                var materials = new Dictionary<string, Material> { ["Veil"] = veil };
                CollectionAssert.AreEqual(new[] { veil }, OriginalAvatarBuilder.MaterialLayers(renderer, layers, materials));
                Assert.AreEqual(1, mesh.subMeshCount);
                CollectionAssert.AreEqual(new[] { 0, 1, 2 }, mesh.triangles);
                renderer.sharedMaterial = veil;
                Assert.Throws<InvalidDataException>(() =>
                    OriginalAvatarBuilder.ReadMaterialLayers(new[] { renderer }, source, null, avatar: true));
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(shadow);
                Object.DestroyImmediate(veil);
                File.Delete(Path.Combine(dir, "model.meta.json"));
                Directory.Delete(source);
                Directory.Delete(dir);
            }
        }

        [Test]
        public void MeshPivotPreservesSourceSpaceOffsetAcrossDifferentBounds()
        {
            var source = new Vector3(.371f, 0, -.217f);
            foreach (var size in new[] { new Vector3(.73f, .438f, .006f), new Vector3(.71f, .426f, 0) })
            {
                var pivot = OriginalAvatarBuilder.ProjectMeshPivot(source, size);
                var delta = Vector3.Scale(pivot, size) - new Vector3(source.x, -source.z, 0);
                Assert.Less(delta.magnitude, 1e-6f);
            }
        }

        [Test]
        public void UnicodeInfinityIsDecodedAsAStepWithoutChangingKeyTimesOrValues()
        {
            var curve = new AnimationCurve(new Keyframe(0, 1, 0, 0), new Keyframe(1, 5, float.NaN, -3));
            Assert.AreEqual(1, OriginalAvatarBuilder.DecodeSteppedTangents(curve));
            Assert.AreEqual(1f, curve.Evaluate(.999f));
            Assert.AreEqual(5f, curve.Evaluate(1));
            Assert.AreEqual(1f, curve[1].time);
            Assert.AreEqual(-3f, curve[1].outTangent);
            Assert.AreEqual(0, OriginalAvatarBuilder.DecodeSteppedTangents(curve));
        }

        [Test]
        public void AdjacentClipsKeepLiveParticlesButReplayStillClearsThem()
        {
            var host = new GameObject("Host");
            var root = new GameObject("FX");
            root.transform.SetParent(host.transform, false);
            var ps = root.AddComponent<ParticleSystem>();
            root.SetActive(false);
            try
            {
                var effects = host.AddComponent<PrefabEffects>();
                var states = new[]
                {
                    new PrefabEffects.Segment { action = "Show", emitDuration = 1f },
                    new PrefabEffects.Segment { action = "Show", start = 1f, emitDuration = 1f, continueParticles = true }
                };
                effects.entries = new[] { new PrefabEffects.Entry { root = root, segments = states } };
                effects.Sample("Show", .9f, 1, .1f);
                ps.Emit(1);
                effects.Sample("Show", 1.1f, 1, .2f);
                Assert.AreEqual(1, ps.particleCount);
                effects.Sample("Show", 0, 2, .1f);
                Assert.AreEqual(0, ps.particleCount);
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void EffectTracksBindOnlyOnRecordedOwnerWhenVariantsShareAClip()
        {
            var root = new GameObject("Effect");
            var nested = new GameObject("Nested");
            var hit = new GameObject("Hit");
            var other = new GameObject("Other");
            nested.transform.SetParent(root.transform, false);
            hit.transform.SetParent(root.transform, false);
            other.transform.SetParent(nested.transform, false);
            var clip = new AnimationClip { name = "Variants" };
            try
            {
                foreach (var name in new[] { "Hit", "Other" })
                    AnimationUtility.SetEditorCurve(clip,
                        EditorCurveBinding.FloatCurve(name, typeof(Transform), "m_LocalPosition.x"),
                        AnimationCurve.Linear(0, 0, 1, 4));
                var segment = new PrefabEffects.Segment { action = "Show", emitDuration = 1 };
                OriginalAvatarBuilder.BakeEffectTracks(root.transform, clip, segment, exactOwner: true);
                Assert.AreEqual(1, segment.transforms.Length);
                Assert.AreSame(hit.transform, segment.transforms[0].target);
                segment.Apply(.5f, true);
                Assert.AreEqual(2, hit.transform.localPosition.x, .01f);
                Assert.AreEqual(0, other.transform.localPosition.x);
                Assert.GreaterOrEqual(AnimationUtility.GetCurveBindings(clip).Length, 2);
            }
            finally { Object.DestroyImmediate(clip); Object.DestroyImmediate(root); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DisplayVisibilityRestoresAuthoredDefaultOnExitAndInterruption(bool initial)
        {
            var root = new GameObject("Avatar");
            try
            {
                root.SetActive(false);
                var renderer = root.AddComponent<SkinnedMeshRenderer>();
                renderer.enabled = !initial;
                var effects = root.AddComponent<PrefabEffects>();
                effects.visibility = new[] { new PrefabEffects.Visibility
                {
                    target = renderer, initial = initial,
                    changes = new[]
                    {
                        new PrefabEffects.VisibilityKey { action = "show", time = .25f, visible = !initial },
                        new PrefabEffects.VisibilityKey { action = "show", time = 2f, visible = initial },
                    }
                } };
                effects.ApplyVisibility();
                Assert.AreEqual(initial, renderer.enabled);
                root.SetActive(true);
                void Check(string action, float t, bool expected)
                {
                    effects.SampleDisplay(action, t, t);
                    Assert.AreEqual(expected, renderer.enabled);
                }
                Check("show", .24f, initial);
                Check("show", .25f, !initial);
                Check("show", 2f, initial);
                Check("show", 1f, !initial);
                Check("other", 1f, initial);
                Check("show", 1f, !initial);
                effects.AbortAll();
                Assert.AreEqual(initial, renderer.enabled);
                Check(null, 0, initial);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void PackageOptionsAreAtomicAndSurviveDisplayAndEffectSampling()
        {
            var root = new GameObject("Avatar");
            var original = new Material(Shader.Find("Unlit/Color"));
            var alternate = new Material(original);
            try
            {
                var effects = root.AddComponent<PrefabEffects>();
                var skin = root.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMaterials = new[] { original, original };
                var patch = new GameObject("Patch");
                patch.transform.SetParent(root.transform);
                var value = new AvatarOptionValue { key = "form", value = "default" };
                effects.options = new[] { new PrefabEffects.Option
                {
                    key = value.key, values = new[] { "default", "alternate" },
                    slots = new[] { new PrefabEffects.MaterialSlot { target = skin, index = 1, variants = new[] { original, alternate } } }
                } };
                effects.visibility = new[] { new PrefabEffects.Visibility
                {
                    target = skin, optionKey = value.key, visibleValue = "alternate",
                    changes = new[] { new PrefabEffects.VisibilityKey { action = "entrance", visible = false } }
                } };
                PrefabEffects.Segment Layer(string code, float active) => new()
                {
                    action = "entrance", emitDuration = 10, optionKey = value.key, optionValue = code,
                    activations = new[] { new PrefabEffects.Activation { target = patch, active = AnimationCurve.Constant(0, 1, active) } }
                };
                var entry = new PrefabEffects.Entry { layers = new[] { Layer("default", 0), Layer("alternate", 1) } };
                effects.entries = new[] { entry };
                effects.ValidateOptions();
                var motion = new PrefabEffects.Segment { action = "entrance", emitDuration = 10 };
                foreach (var code in new[] { "default", "alternate", "default" })
                {
                    value.value = code;
                    effects.ApplyOptions(new[] { value });
                    effects.SampleDisplay("entrance", 3f, 3f);
                    entry.Apply(motion, 3f, false, null);
                    Assert.AreEqual(code == "alternate", patch.activeSelf);
                    Assert.AreEqual(code == "alternate", skin.enabled);
                    Assert.AreEqual(original, skin.sharedMaterials[0]);
                    Assert.AreEqual(code == "alternate" ? alternate : original, skin.sharedMaterials[1]);
                    value.value = "unknown";
                    Assert.Throws<InvalidDataException>(() => effects.ApplyOptions(new[] { value }));
                    Assert.AreEqual(code == "alternate", skin.enabled);
                }
                Assert.Throws<InvalidDataException>(() => effects.ApplyOptions(null));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(original);
                Object.DestroyImmediate(alternate);
            }
        }

        [TestCase("typetree_3305885265")]
        [TestCase("m_Enabled")]
        public void EffectRendererVisibilityLeavesAnimatedChildrenActive(string property)
        {
            var root = new GameObject("FX");
            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            var skin = body.AddComponent<SkinnedMeshRenderer>();
            var clip = new AnimationClip();
            try
            {
                AnimationUtility.SetEditorCurve(clip,
                    EditorCurveBinding.FloatCurve("Body", typeof(SkinnedMeshRenderer), property),
                    AnimationCurve.Linear(0, 1, 1, 0));
                var segment = new PrefabEffects.Segment { action = "Show", emitDuration = 2f };
                OriginalAvatarBuilder.BakeEffectTracks(root.transform, clip, segment);
                segment.Validate(root.transform);
                segment.Apply(.99f, true);
                Assert.IsTrue(skin.enabled);
                segment.Apply(1, false);
                Assert.IsFalse(skin.enabled);
                Assert.IsTrue(body.activeInHierarchy);
                segment.Apply(0, true);
                Assert.IsTrue(skin.enabled);
                segment.activations[0].renderer = root.AddComponent<MeshRenderer>();
                Assert.Throws<InvalidDataException>(() => segment.Validate(root.transform));
            }
            finally
            {
                Object.DestroyImmediate(clip);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void SharedClipSkipsAbsentSwitchInsteadOfChangingAnotherAnimatorsChild()
        {
            var parent = new GameObject("Effect");
            var clip = new AnimationClip { name = "Shared" };
            try
            {
                var root = new GameObject("Ani");
                root.transform.SetParent(parent.transform, false);
                var sibling = new GameObject("All");
                sibling.transform.SetParent(parent.transform, false);
                var child = new GameObject("BS");
                child.transform.SetParent(root.transform, false);
                clip.SetCurve("All", typeof(GameObject), "m_IsActive", AnimationCurve.Constant(0, 1, 0));
                clip.SetCurve("BS", typeof(GameObject), "m_IsActive", AnimationCurve.Constant(0, 1, 0));
                UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, "特效显隐轨道没有对应节点：Shared/All");
                var segment = new PrefabEffects.Segment { action = "Show", emitDuration = 1 };
                OriginalAvatarBuilder.BakeEffectTracks(root.transform, clip, segment);
                segment.Validate(root.transform);
                Assert.AreEqual(1, segment.activations.Length);
                segment.Apply(0, true);
                Assert.IsTrue(sibling.activeSelf);
                Assert.IsFalse(child.activeSelf);
                Assert.AreEqual(2, AnimationUtility.GetCurveBindings(clip).Length);
            }
            finally
            {
                Object.DestroyImmediate(clip);
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void ParticlePivotAndLightCurvesPreserveUnkeyedAxesOnReplay()
        {
            var root = new GameObject("FX");
            var clip = new AnimationClip();
            try
            {
                var node = new GameObject("Symbol", typeof(ParticleSystem));
                node.transform.SetParent(root.transform, false);
                var renderer = node.GetComponent<ParticleSystemRenderer>();
                renderer.pivot = new Vector3(0, 0, .2f);
                var light = root.AddComponent<Light>();
                clip.SetCurve("Symbol", typeof(ParticleSystemRenderer), "m_Pivot.x", AnimationCurve.Linear(0, 0, 1, -.05f));
                clip.SetCurve("Symbol", typeof(ParticleSystemRenderer), "m_Pivot.y", AnimationCurve.Linear(0, 0, 1, -.01f));
                clip.SetCurve("", typeof(Light), "m_Intensity", AnimationCurve.Linear(0, 0, 1, 1.5f));

                var segment = new PrefabEffects.Segment { action = "Show", emitDuration = 1 };
                OriginalAvatarBuilder.BakeEffectTracks(root.transform, clip, segment);
                Assert.AreEqual(3, segment.scalars.Length);
                segment.Validate(root.transform);
                segment.Apply(.5f, false);
                Assert.AreEqual(-.025f, renderer.pivot.x, 1e-6f);
                Assert.AreEqual(-.005f, renderer.pivot.y, 1e-6f);
                Assert.AreEqual(.75f, light.intensity, 1e-6f);
                segment.Apply(0, true);
                Assert.AreEqual(new Vector3(0, 0, .2f), renderer.pivot);
                Assert.AreEqual(0, light.intensity);
                segment.scalars[0].target = root.transform;
                Assert.Throws<InvalidDataException>(() => segment.Validate(root.transform));
            }
            finally
            {
                Object.DestroyImmediate(clip);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void EffectClipSamplesMotionAndSwitchesPagesAtKeysOnReplay()
        {
            var host = new GameObject("Host");
            var root = new GameObject("FX");
            root.transform.SetParent(host.transform, false);
            var page = new GameObject("Page");
            page.transform.SetParent(root.transform, false);
            var emitter = page.AddComponent<ParticleSystem>();
            var clip = new AnimationClip();
            try
            {
                AnimationUtility.SetEditorCurve(clip,
                    EditorCurveBinding.FloatCurve("Page", typeof(Transform), "m_LocalPosition.x"),
                    AnimationCurve.Linear(0, 0, 2, 4));
                AnimationUtility.SetEditorCurve(clip,
                    EditorCurveBinding.FloatCurve("Page", typeof(GameObject), "m_IsActive"),
                    AnimationCurve.Linear(0, 0, 1, 1));
                AnimationUtility.SetEditorCurve(clip,
                    EditorCurveBinding.FloatCurve("Page", typeof(ParticleSystem), "ParticleSystem_2883525743"),
                    AnimationCurve.Linear(0, -1, 1, 30));
                var segment = new PrefabEffects.Segment { action = "Show", emitDuration = 2f };
                OriginalAvatarBuilder.BakeEffectTracks(root.transform, clip, segment);
                Assert.IsTrue(page.activeSelf);
                root.SetActive(false);
                var effects = host.AddComponent<PrefabEffects>();
                effects.entries = new[] { new PrefabEffects.Entry { root = root, segments = new[] { segment } } };
                effects.Validate(host.transform);
                effects.Sample("Show", .99f, 1, .01f);
                Assert.IsFalse(page.activeSelf);
                effects.Sample("Show", 1f, 1, .01f);
                Assert.IsTrue(page.activeSelf);
                Assert.AreEqual(2f, page.transform.localPosition.x, .001f);
                Assert.AreEqual(30f, emitter.emission.rateOverTime.constant, .001f);
                effects.Sample("Show", 0, 2, .01f);
                Assert.IsFalse(page.activeSelf);
                Assert.AreEqual(0f, emitter.emission.rateOverTime.constant, .001f);
                Assert.AreEqual(0f, page.transform.localPosition.x, .001f);
                segment.activations[0].target = host;
                Assert.Throws<InvalidDataException>(() => effects.Validate(host.transform));
            }
            finally
            {
                Object.DestroyImmediate(clip);
                Object.DestroyImmediate(host);
            }
        }

        [TestCase(.01f)]
        [TestCase(.1f)]
        public void EffectTransitionSamplesBothClipsAtTheControllerExit(float seconds)
        {
            var root = new GameObject("FX");
            var page = new GameObject("Page");
            page.transform.SetParent(root.transform, false);
            var from = new AnimationClip();
            var to = new AnimationClip();
            try
            {
                var binding = EditorCurveBinding.FloatCurve("Page", typeof(Transform), "m_LocalPosition.x");
                AnimationUtility.SetEditorCurve(from, binding, AnimationCurve.Linear(0, 0, 4, 8));
                AnimationUtility.SetEditorCurve(to, binding, AnimationCurve.Linear(0, 10, 2, 10));
                AnimationUtility.SetEditorCurve(from,
                    EditorCurveBinding.FloatCurve("Page", typeof(GameObject), "m_IsActive"), AnimationCurve.Constant(0, 4, 0));
                const float exit = 2.994f;
                var previous = new PrefabEffects.Segment { action = "Show", emitDuration = exit };
                OriginalAvatarBuilder.BakeEffectTracks(root.transform, from, previous);
                PrefabProps.BoneTrack.SampleAll(previous.transforms, exit, exit, previous.sampleRate);
                Assert.AreEqual(2 * exit, page.transform.localPosition.x, .0001f);
                page.transform.localPosition = Vector3.zero;
                var segment = new PrefabEffects.Segment { action = "Show", emitDuration = 2f };
                OriginalAvatarBuilder.BakeEffectTracks(root.transform, to, segment, from, 3f, seconds);
                segment.Validate(root.transform);
                Assert.IsTrue(page.activeSelf);
                Assert.AreEqual(0f, page.transform.localPosition.x, .0001f);
                segment.Apply(0f, true);
                Assert.AreEqual(6f, page.transform.localPosition.x, .0001f);
                segment.Apply(seconds * .5f, false);
                Assert.AreEqual(seconds < 1f / 60f ? 8f : 8f + seconds * .5f, page.transform.localPosition.x, .0001f);
                segment.Apply(seconds, false);
                Assert.AreEqual(10f, page.transform.localPosition.x, .0001f);
            }
            finally
            {
                Object.DestroyImmediate(from);
                Object.DestroyImmediate(to);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void CharacterPrefabAllowsUnrestrictedNativeEffectsAndValidatesShaders()
        {
            var root = new GameObject("Character");
            var hips = new GameObject("Hips").transform;
            var head = new GameObject("Head").transform;
            var lFoot = new GameObject("LeftFoot").transform;
            var rFoot = new GameObject("RightFoot").transform;
            hips.SetParent(root.transform, false);
            head.SetParent(hips, false);
            lFoot.SetParent(hips, false);
            rFoot.SetParent(hips, false);

            var human = root.AddComponent<Humanoid>();
            human.AssignBones(new[]
            {
                (HumanBodyBones.Hips, hips),
                (HumanBodyBones.Head, head),
                (HumanBodyBones.LeftFoot, lFoot),
                (HumanBodyBones.RightFoot, rFoot)
            });

            var bodyGo = new GameObject("Body");
            bodyGo.transform.SetParent(root.transform, false);
            var smr = bodyGo.AddComponent<SkinnedMeshRenderer>();
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }, triangles = new[] { 0, 1, 2 } };
            var toonMat = new Material(Shader.Find(NativeToonStudy.ToonShader));
            var effectMat = new Material(Shader.Find(NativeToonStudy.EffectShader));
            smr.sharedMesh = mesh;
            smr.sharedMaterial = toonMat;

            var fxRoot = new GameObject("Fx_Screen");
            fxRoot.transform.SetParent(root.transform, false);
            var ps = fxRoot.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.maxParticles = 5000; // Deliberately high to verify no artificial cap.
            var collision = ps.collision;
            collision.enabled = true;
            var lights = ps.lights;
            lights.enabled = true;
            var trails = ps.trails;
            trails.enabled = true;

            var psr = fxRoot.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = effectMat;
            psr.trailMaterial = effectMat;

            var trailGo = new GameObject("Ribbon");
            trailGo.transform.SetParent(fxRoot.transform, false);
            var tr = trailGo.AddComponent<TrailRenderer>();
            tr.sharedMaterial = effectMat;

            var lineGo = new GameObject("Beam");
            lineGo.transform.SetParent(fxRoot.transform, false);
            var lr = lineGo.AddComponent<LineRenderer>();
            lr.sharedMaterial = effectMat;

            var lightGo = new GameObject("FlashLight");
            lightGo.transform.SetParent(fxRoot.transform, false);
            var light = lightGo.AddComponent<Light>();
            light.enabled = false;

            fxRoot.SetActive(false);

            var effects = root.AddComponent<PrefabEffects>();
            effects.entries = new[]
            {
                new PrefabEffects.Entry
                {
                    name = "Fx_Screen",
                    root = fxRoot,
                    attachTarget = hips,
                    followMode = PrefabEffects.FollowMode.FollowAll,
                    segments = new[]
                    {
                        new PrefabEffects.Segment { action = "Show_01", start = 0f, emitDuration = 3f, fadeOutMaxSeconds = 2f }
                    }
                }
            };

            root.SetActive(false);
            var badMat = new Material(Shader.Find("Hidden/InternalErrorShader"));
            try
            {
                Assert.DoesNotThrow(() => CharacterPrefab.Validate(root));

                // Error shader on particle renderer must still be rejected.
                psr.sharedMaterial = badMat;
                Assert.Throws<InvalidDataException>(() => CharacterPrefab.Validate(root));
            }
            finally
            {
                Object.DestroyImmediate(badMat);
                Object.DestroyImmediate(effectMat);
                Object.DestroyImmediate(toonMat);
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void PrefabEffectsLifecycleTransitionsReplayAndAbort()
        {
            var root = new GameObject("Character");
            var fxRoot = new GameObject("Fx_Burst");
            fxRoot.transform.SetParent(root.transform, false);
            var ps = fxRoot.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 2f;
            main.startLifetime = 1.5f;
            var light = fxRoot.AddComponent<Light>();
            light.enabled = false;
            var trail = fxRoot.AddComponent<TrailRenderer>();
            trail.emitting = false;
            fxRoot.SetActive(false);

            var effects = root.AddComponent<PrefabEffects>();
            effects.entries = new[]
            {
                new PrefabEffects.Entry
                {
                    name = "Fx_Burst",
                    root = fxRoot,
                    segments = new[]
                    {
                        new PrefabEffects.Segment
                        {
                            action = "Show_01",
                            start = 0.5f,
                            emitDuration = 2f,
                            fadeOutMaxSeconds = 1.5f,
                            replayOnLoop = true
                        }
                    }
                }
            };

            try
            {
                Assert.That(effects.GetState(0), Is.EqualTo(PrefabEffects.EffectState.Idle));

                // Before start window: remains Idle.
                effects.Sample("Show_01", 0.2f, 1UL, 0.016f);
                Assert.That(effects.GetState(0), Is.EqualTo(PrefabEffects.EffectState.Idle));
                Assert.That(fxRoot.activeSelf, Is.False);

                // Enter window: Active, light and trail enabled.
                effects.Sample("Show_01", 0.6f, 1UL, 0.016f);
                Assert.That(effects.GetState(0), Is.EqualTo(PrefabEffects.EffectState.Active));
                Assert.That(fxRoot.activeSelf, Is.True);
                Assert.That(light.enabled, Is.True);
                Assert.That(trail.emitting, Is.True);

                // Emit particles so IsAlive stays true during Releasing.
                ps.Emit(5);
                Assert.That(ps.particleCount, Is.GreaterThan(0));

                // Same action replayed with a new ActionSequence: cleanly restarts (particleCount cleared before play).
                effects.Sample("Show_01", 0.7f, 2UL, 0.016f);
                Assert.That(effects.GetState(0), Is.EqualTo(PrefabEffects.EffectState.Active));
                Assert.That(ps.particleCount, Is.EqualTo(0));

                // Emit particles again and exit emit window -> Releasing.
                ps.Emit(3);
                effects.Sample("Show_01", 3.0f, 2UL, 0.016f);
                Assert.That(effects.GetState(0), Is.EqualTo(PrefabEffects.EffectState.Releasing));
                Assert.That(fxRoot.activeSelf, Is.True);
                Assert.That(light.enabled, Is.False);
                Assert.That(trail.emitting, Is.False);

                // Exceed fadeOutMaxSeconds -> finishes cleanly back to Idle.
                effects.Sample("Show_01", 5.0f, 2UL, 2.0f);
                Assert.That(effects.GetState(0), Is.EqualTo(PrefabEffects.EffectState.Idle));
                Assert.That(fxRoot.activeSelf, Is.False);
                Assert.That(ps.particleCount, Is.EqualTo(0));

                // Hard abort while Active -> Aborted immediately with zero residual particles.
                effects.Sample("Show_01", 1.0f, 3UL, 0.016f);
                ps.Emit(4);
                effects.AbortAll();
                Assert.That(effects.GetState(0), Is.EqualTo(PrefabEffects.EffectState.Aborted));
                Assert.That(fxRoot.activeSelf, Is.False);
                Assert.That(ps.particleCount, Is.EqualTo(0));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void PrefabEffectsFollowModesPinAndTrackAnchor()
        {
            var root = new GameObject("Character");
            var anchor = new GameObject("HandR").transform;
            anchor.SetParent(root.transform, false);
            anchor.SetPositionAndRotation(new Vector3(1f, 2f, 3f), Quaternion.Euler(0f, 90f, 0f));

            var fxAll = new GameObject("FxAll");
            var fxPos = new GameObject("FxPos");
            var fxSpawn = new GameObject("FxSpawn");
            fxAll.transform.SetParent(root.transform, false);
            fxPos.transform.SetParent(root.transform, false);
            fxSpawn.transform.SetParent(root.transform, false);
            fxAll.SetActive(false);
            fxPos.SetActive(false);
            fxSpawn.SetActive(false);

            PrefabEffects.Segment[] Seg() => new[]
            {
                new PrefabEffects.Segment { action = "Cast", start = 0f, emitDuration = 5f, fadeOutMaxSeconds = 1f }
            };

            var effects = root.AddComponent<PrefabEffects>();
            effects.entries = new[]
            {
                new PrefabEffects.Entry { name = "All", root = fxAll, attachTarget = anchor, followMode = PrefabEffects.FollowMode.FollowAll, segments = Seg() },
                new PrefabEffects.Entry { name = "Pos", root = fxPos, attachTarget = anchor, followMode = PrefabEffects.FollowMode.FollowPositionOnly, segments = Seg() },
                new PrefabEffects.Entry { name = "Spawn", root = fxSpawn, attachTarget = anchor, followMode = PrefabEffects.FollowMode.AttachOnSpawn, segments = Seg() }
            };

            try
            {
                effects.Sample("Cast", 0.1f, 1UL, 0.016f);
                Assert.That(fxAll.transform.position, Is.EqualTo(new Vector3(1f, 2f, 3f)));
                Assert.That(Quaternion.Angle(fxAll.transform.rotation, Quaternion.Euler(0f, 90f, 0f)), Is.LessThan(0.01f));
                Assert.That(Quaternion.Angle(fxPos.transform.rotation, Quaternion.identity), Is.LessThan(0.01f));
                Assert.That(fxSpawn.transform.position, Is.EqualTo(new Vector3(1f, 2f, 3f)));

                // Move & rotate anchor; Verify each mode behaves strictly as specified.
                anchor.SetPositionAndRotation(new Vector3(4f, 5f, 6f), Quaternion.Euler(0f, 180f, 0f));
                effects.Sample("Cast", 0.5f, 1UL, 0.016f);

                Assert.That(fxAll.transform.position, Is.EqualTo(new Vector3(4f, 5f, 6f)));
                Assert.That(Quaternion.Angle(fxAll.transform.rotation, Quaternion.Euler(0f, 180f, 0f)), Is.LessThan(0.01f));

                Assert.That(fxPos.transform.position, Is.EqualTo(new Vector3(4f, 5f, 6f)));
                Assert.That(Quaternion.Angle(fxPos.transform.rotation, Quaternion.identity), Is.LessThan(0.01f));

                Assert.That(fxSpawn.transform.position, Is.EqualTo(new Vector3(1f, 2f, 3f)));
                Assert.That(Quaternion.Angle(fxSpawn.transform.rotation, Quaternion.Euler(0f, 90f, 0f)), Is.LessThan(0.01f));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void BuildEffectTreeFromJsonReconstructsNativeModulesAndStreams()
        {
            var root = new GameObject("Root");
            var effectMat = new Material(Shader.Find(NativeToonStudy.EffectShader));
            const string json = @"{
                'version': 1,
                'name': 'SkillObj_Test_Vfx',
                'nodes': [
                    {
                        'name': 'EmitterRoot',
                        'position': [0, 1.2, 0],
                        'rotation': [0, 0, 0, 1],
                        'scale': [1, 1, 1],
                        'particleSystem': {
                            'duration': 4.5,
                            'loop': false,
                            'startLifetime': { 'mode': 3, 'constantMin': 0.5, 'constantMax': 1.5 },
                            'startSpeed': { 'mode': 0, 'constant': 2.0 },
                            'startSize': { 'mode': 0, 'constant': 0.8 },
                            'maxParticles': 2048,
                            'emission': {
                                'enabled': true,
                                'rateOverTime': { 'mode': 0, 'constant': 25 },
                                'bursts': [{ 'time': 0.1, 'minCount': 10, 'maxCount': 15, 'cycleCount': 1, 'repeatInterval': 0.01 }]
                            },
                            'shape': { 'enabled': true, 'shapeType': 0, 'radius': 2.5 },
                            'colorOverLifetime': {
                                'enabled': true,
                                'gradient': { 'colorKeys': [[0, 1, 1, 1], [1, 0.2, 0.8, 1]], 'alphaKeys': [[0, 1], [1, 0]] }
                            },
                            'trails': { 'enabled': true, 'ratio': 0.5, 'lifetime': 0.4 }
                        },
                        'particleRenderer': {
                            'renderMode': 0,
                            'materials': ['Eff_Mat_01'],
                            'trailMaterial': 'Eff_Trail_01',
                            'customVertexStreams': true
                        },
                        'children': [
                            {
                                'name': 'BeamLine',
                                'lineRenderer': {
                                    'startWidth': 0.2,
                                    'endWidth': 0.05,
                                    'positions': [[0, 0, 0], [0, 2, 0]],
                                    'materials': ['Eff_Beam']
                                }
                            },
                            {
                                'name': 'GlowLight',
                                'light': { 'type': 2, 'color': [0.5, 1, 0.5, 1], 'intensity': 2.5, 'range': 8 }
                            }
                        ]
                    }
                ]
            }";

            try
            {
                var tree = OriginalAvatarBuilder.BuildEffectTreeFromJson(root.transform, json, _ => effectMat);
                var ps = tree.GetComponentInChildren<ParticleSystem>(true);
                Assert.That(ps, Is.Not.Null);
                Assert.That(ps.main.playOnAwake, Is.False);
                Assert.That(ps.main.duration, Is.EqualTo(4.5f).Within(0.001f));
                Assert.That(ps.main.maxParticles, Is.EqualTo(2048));
                Assert.That(ps.emission.burstCount, Is.EqualTo(1));
                Assert.That(ps.shape.radius, Is.EqualTo(2.5f).Within(0.001f));
                Assert.That(ps.colorOverLifetime.enabled, Is.True);
                Assert.That(ps.trails.enabled, Is.True);

                var psr = ps.GetComponent<ParticleSystemRenderer>();
                Assert.That(psr.sharedMaterial, Is.SameAs(effectMat));
                Assert.That(psr.trailMaterial, Is.SameAs(effectMat));
                var streams = new List<ParticleSystemVertexStream>();
                psr.GetActiveVertexStreams(streams);
                Assert.That(streams, Contains.Item(ParticleSystemVertexStream.Custom1XYZW));

                var lr = tree.GetComponentInChildren<LineRenderer>(true);
                Assert.That(lr, Is.Not.Null);
                Assert.That(lr.positionCount, Is.EqualTo(2));

                var light = tree.GetComponentInChildren<Light>(true);
                Assert.That(light, Is.Not.Null);
                Assert.That(light.enabled, Is.False);
                Assert.That(light.intensity, Is.EqualTo(2.5f).Within(0.001f));
            }
            finally
            {
                Object.DestroyImmediate(effectMat);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ParticleLinksUseComponentIdentityAndOnlyStartFromTheParent()
        {
            const string json = @"{'name':'Spark','nodes':[{'name':'Source','particleSystem':{
                'componentId':'cab:1','subEmitters':{'enabled':true,'systems':[
                    {'target':'cab:9007199254740993','type':0,'properties':-1}]},
                'lights':{'enabled':true,'target':'cab:4','ratio':1,'randomDistribution':false,
                    'useParticleColor':true,'sizeAffectsRange':false,'alphaAffectsIntensity':false,
                    'range':{'mode':0,'constant':1},'intensity':{'mode':0,'constant':0.8},'maxLights':4}},
                'children':[
                    {'name':'Trail','particleSystem':{'componentId':'cab:9007199254740992'}},
                    {'name':'Trail','particleSystem':{'componentId':'cab:9007199254740993','loop':false,
                        'trails':{'enabled':true,'mode':1,'splitSubEmitterRibbons':true}}},
                    {'name':'Lamp','light':{'componentId':'cab:4','type':2}}]}]}";
            var root = new GameObject("Root");
            try
            {
                var tree = OriginalAvatarBuilder.BuildEffectTreeFromJson(root.transform, json, _ => null);
                var source = tree.transform.GetChild(0).GetComponent<ParticleSystem>();
                var ordinary = source.transform.GetChild(0).GetComponent<ParticleSystem>();
                var child = source.transform.GetChild(1).GetComponent<ParticleSystem>();
                Assert.That(source.subEmitters.GetSubEmitterSystem(0), Is.EqualTo(child));
                Assert.That(source.subEmitters.GetSubEmitterType(0), Is.EqualTo(ParticleSystemSubEmitterType.Birth));
                Assert.That((int)source.subEmitters.GetSubEmitterProperties(0), Is.EqualTo(-1));
                Assert.That(child.trails.splitSubEmitterRibbons, Is.True);
                Assert.That(source.lights.light, Is.EqualTo(source.transform.GetChild(2).GetComponent<Light>()));
                Assert.That(source.lights.enabled, Is.True);
                Assert.That(source.lights.maxLights, Is.EqualTo(4));
                Assert.That(source.lights.intensity.constant, Is.EqualTo(.8f));

                var segment = new PrefabEffects.Segment
                {
                    action = "Show", emitDuration = 2f,
                    activations = new[] { new PrefabEffects.Activation
                    {
                        target = source.gameObject, active = AnimationCurve.Linear(0, 0, 1, 1)
                    } }
                };
                var effects = root.AddComponent<PrefabEffects>();
                effects.entries = new[] { new PrefabEffects.Entry { root = tree, segments = new[] { segment } } };
                effects.Sample("Show", 0f, 1UL, .01f);
                effects.Sample("Show", 1f, 1UL, .01f);
                Assert.That(source.isPlaying && ordinary.isPlaying, Is.True);
                Assert.That(child.isPlaying, Is.False);
                Assert.Throws<InvalidDataException>(() => OriginalAvatarBuilder.BuildEffectTreeFromJson(
                    root.transform, json.Replace("'target':'cab:9007199254740993'", "'target':'cab:missing'"), _ => null));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void DisplayExpressionRetainsNativeKeysAndHoldsOnlyUntilTheNextEvent()
        {
            var phases = new[]
            {
                new OriginalAvatarBinding.ExpressionPhase { start = 0, shapes = new[] {
                    new OriginalAvatarBinding.Shape { name = "Mouth_A", weight = AnimationCurve.Constant(0, 1.2f, 80f) }
                }},
                new OriginalAvatarBinding.ExpressionPhase { start = 1f, shapes = new[] {
                    new OriginalAvatarBinding.Shape { name = "Mouth_A", weight = new AnimationCurve(
                        new Keyframe(-.1f, 0f, 0f, float.PositiveInfinity), new Keyframe(.25f, 50f)) }
                }},
                new OriginalAvatarBinding.ExpressionPhase { start = 2f, shapes = System.Array.Empty<OriginalAvatarBinding.Shape>() }
            };
            float Sample(float time)
            {
                var phase = phases[OriginalAvatarBinding.ExpressionPhase.ActiveIndex(phases, time)];
                return phase.shapes.Length == 0 ? 0 : phase.shapes[0].weight.Evaluate(time - phase.start);
            }
            Assert.That(Sample(.99f), Is.EqualTo(80f));
            Assert.That(Sample(1f), Is.EqualTo(0f));
            Assert.That(Sample(1.25f), Is.EqualTo(50f));
            Assert.That(Sample(1.9f), Is.EqualTo(50f));
            Assert.That(Sample(2f), Is.EqualTo(0f));
            Assert.That(Sample(.95f), Is.EqualTo(80f));
            Assert.That(OriginalAvatarBinding.ExpressionPhase.ActiveIndex(null, 0f), Is.EqualTo(-1));
        }

        [Test]
        public void BuildEffectTreeFromV2JsonRestoresExactVertexStreamsAndCustomData()
        {
            var root = new GameObject("RootV2");
            var effectMat = new Material(Shader.Find(NativeToonStudy.EffectShader));
            const string v2Json = @"{
                'version': 2,
                'name': 'Chair_V2_Test',
                'nodes': [
                    {
                        'name': '00_Shine',
                        'active': false,
                        'position': [0, 0, 0],
                        'rotation': [0, 0, 0, 1],
                        'scale': [1, 1, 1],
                        'particleSystem': {
                            'duration': 0.2,
                            'loop': false,
                            'startLifetime': { 'mode': 0, 'constant': 0.2 },
                            'startSpeed': { 'mode': 0, 'constant': 0.0 },
                            'startSize': { 'mode': 0, 'constant': 0.12 },
                            'maxParticles': 1,
                            'emission': {
                                'enabled': true,
                                'rateOverTime': { 'mode': 0, 'constant': 0.0 },
                                'bursts': [
                                    { 'time': 0.0, 'count': { 'mode': 0, 'constant': 1.0 }, 'cycleCount': 1, 'repeatInterval': 0.01 }
                                ]
                            },
                            'shape': {
                                'enabled': false,
                                'shapeType': 4,
                                'radius': { 'value': 0.25, 'mode': 0, 'spread': 0.0, 'speed': { 'mode': 0, 'constant': 1.0 } },
                                'arc': { 'value': 180.0, 'mode': 0, 'spread': 0.0, 'speed': { 'mode': 0, 'constant': 1.0 } }
                            },
                            'velocityOverLifetime': {
                                'enabled': true,
                                'space': 0,
                                'orbitalZ': { 'mode': 0, 'constant': 3.5 }
                            },
                            'customData': {
                                'enabled': true,
                                'stream0': { 'mode': 2, 'vectorComponentCount': 4, 'color': { 'mode': 0, 'color': [1.2, 1.0, 0.7, 1.0] } },
                                'stream1': { 'mode': 1, 'vectorComponentCount': 2, 'vectors': [{ 'mode': 0, 'constant': 0.5 }, { 'mode': 0, 'constant': 1.5 }] }
                            }
                        },
                        'particleRenderer': {
                            'renderMode': 0,
                            'minParticleSize': 0.0,
                            'maxParticleSize': 2.0,
                            'enabled': false,
                            'renderAlignment': 2,
                            'pivot': [0, -0.4, 0],
                            'materials': ['Eff_Shine'],
                            'customVertexStreams': true,
                            'vertexStreams': [0, 1, 3, 4, 24, 5, 28, 34, 38]
                        }
                    }
                ]
            }";

            try
            {
                var tree = OriginalAvatarBuilder.BuildEffectTreeFromJson(root.transform, v2Json, _ => effectMat);
                var ps = tree.GetComponentInChildren<ParticleSystem>(true);
                Assert.That(ps.main.maxParticles, Is.EqualTo(1));
                Assert.That(ps.main.startSize.constant, Is.EqualTo(0.12f).Within(0.001f));
                Assert.That(ps.emission.rateOverTime.constant, Is.EqualTo(0f).Within(0.001f));
                Assert.That(ps.emission.burstCount, Is.EqualTo(1));
                Assert.That(ps.shape.enabled, Is.False);
                Assert.That(ps.shape.radius, Is.EqualTo(0.25f).Within(0.001f));
                Assert.That(ps.velocityOverLifetime.orbitalZ.constant, Is.EqualTo(3.5f).Within(0.001f));
                Assert.That(ps.customData.enabled, Is.True);
                Assert.That(ps.customData.GetMode(ParticleSystemCustomData.Custom1), Is.EqualTo(ParticleSystemCustomDataMode.Color));
                Assert.That(ps.customData.GetMode(ParticleSystemCustomData.Custom2), Is.EqualTo(ParticleSystemCustomDataMode.Vector));
                Assert.That(ps.customData.GetVectorComponentCount(ParticleSystemCustomData.Custom2), Is.EqualTo(2));

                var psr = ps.GetComponent<ParticleSystemRenderer>();
                Assert.IsFalse(ps.gameObject.activeSelf);
                Assert.IsFalse(psr.enabled);
                Assert.That(psr.alignment, Is.EqualTo(ParticleSystemRenderSpace.Local));
                Assert.That(psr.pivot.y, Is.EqualTo(-0.4f).Within(0.001f));
                var streams = new List<ParticleSystemVertexStream>();
                psr.GetActiveVertexStreams(streams);
                Assert.That(streams.Count, Is.EqualTo(9));
                Assert.That(streams[0], Is.EqualTo(ParticleSystemVertexStream.Position));
                Assert.That(streams[7], Is.EqualTo(ParticleSystemVertexStream.Custom1XYZW));
                Assert.That(streams[8], Is.EqualTo(ParticleSystemVertexStream.Custom2XYZW));
            }
            finally
            {
                Object.DestroyImmediate(effectMat);
                Object.DestroyImmediate(root);
            }
        }
    }
}
