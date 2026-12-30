using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Katarune.Avatar.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Katarune.Avatar.Tests
{
    public sealed class OriginalMaterialTracksTests
    {
        [Test]
        public void PropAppearanceUsesActionTimeAndCarriesSettledOutlineIntoExit()
        {
            var root = new GameObject("Root");
            var prop = new GameObject("Prop");
            prop.transform.SetParent(root.transform, false);
            var surface = new GameObject("Surface");
            surface.transform.SetParent(prop.transform, false);
            var renderer = surface.AddComponent<SkinnedMeshRenderer>();
            var mat = new Material(Shader.Find(NativeToonStudy.ToonShader));
            renderer.sharedMaterial = mat;
            var enter = new AnimationClip();
            var exit = new AnimationClip();
            try
            {
                enter.SetCurve("Surface", typeof(GameObject), "m_IsActive", AnimationCurve.Linear(0, 0, 1, 1));
                enter.SetCurve("Surface", typeof(SkinnedMeshRenderer), "material._OutlineWidth",
                    AnimationCurve.Linear(1, .08f, 1.5f, .03f));
                enter.SetCurve("Surface", typeof(SkinnedMeshRenderer), "material._OutlineColor.g",
                    AnimationCurve.Linear(1, 2.4f, 1.5f, .05f));
                exit.SetCurve("Surface", typeof(SkinnedMeshRenderer), "material._CharacterDirectionDissolveVal",
                    AnimationCurve.Linear(0, 0, 1, 1));
                exit.SetCurve("Surface", typeof(GameObject), "m_IsActive", AnimationCurve.Linear(0, 1, .8f, 0));
                var segment = new PrefabProps.Segment
                {
                    action = "show", start = .5f, duration = 3.5f, sampleRate = 30,
                    bones = new[] { new PrefabProps.BoneTrack
                    {
                        target = prop.transform, positions = new[] { Vector3.zero },
                        rotations = new[] { Quaternion.identity }, scales = new[] { Vector3.one }
                    } }
                };
                var materialSegments = new List<PrefabMaterialTracks.Segment>();
                OriginalAvatarBuilder.BakePropAppearance(prop, segment, new[] { (3f, exit), (0f, enter) }, materialSegments);
                var materials = root.AddComponent<PrefabMaterialTracks>();
                materials.segments = materialSegments.ToArray();
                materials.Validate();
                var props = root.AddComponent<PrefabProps>();
                props.items = new[] { new PrefabProps.Item
                {
                    model = prop, motionRoot = prop.transform, segments = new[] { segment },
                    textures = new[] { Texture2D.whiteTexture }
                } };
                prop.SetActive(false);
                props.Validate(root.transform);
                props.Sample("show", .99f);
                Assert.IsFalse(renderer.enabled);
                props.Sample("show", 1f);
                Assert.IsTrue(renderer.enabled);
                materials.Sample("show", 3.5f);
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                Assert.That(block.GetFloat("_OutlineWidth"), Is.EqualTo(.03f).Within(.001f));
                Assert.That(block.GetColor("_OutlineColor").g, Is.EqualTo(.05f).Within(.001f));
                Assert.That(block.GetFloat("_DissolveProgress"), Is.EqualTo(.5f).Within(.001f));
                props.Sample("show", 3.9f);
                Assert.IsFalse(renderer.enabled);
                props.Sample("show", 2f);
                Assert.IsTrue(renderer.enabled);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(enter);
                UnityEngine.Object.DestroyImmediate(exit);
                UnityEngine.Object.DestroyImmediate(mat);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ShadersCompileWithDissolveAndDynamicEmission()
        {
            var toon = Shader.Find(NativeToonStudy.ToonShader);
            var effect = Shader.Find(NativeToonStudy.EffectShader);
            Assert.That(toon, Is.Not.Null);
            Assert.That(effect, Is.Not.Null);
            Assert.That(ShaderUtil.ShaderHasError(toon), Is.False, "NativeToon shader should compile cleanly with ToonDissolve.hlsl.");
            Assert.That(ShaderUtil.ShaderHasError(effect), Is.False, "NativeEffect shader should compile cleanly with ToonDissolve.hlsl.");

            var required = new[]
            {
                "_DissolveTex", "_DissolveProgress", "_DissolveEdgeWidth", "_DissolveEdgeColor",
                "_DissolveDirection", "_DissolveSpeed", "_DitherAlpha", "_DynamicEmission", "_DynamicEmissionColor"
            };
            foreach (var prop in required)
            {
                Assert.That(toon.FindPropertyIndex(prop), Is.GreaterThanOrEqualTo(0), $"NativeToon missing {prop}");
                Assert.That(effect.FindPropertyIndex(prop), Is.GreaterThanOrEqualTo(0), $"NativeEffect missing {prop}");
            }
        }

        [Test]
        public void NativeToonStudyBindsDissolveTextureAndEnablesKeyword()
        {
            var name = "DissolveStudy_" + Guid.NewGuid().ToString("N");
            var source = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), name)).FullName;
            var guid = AssetDatabase.CreateFolder("Assets", name);
            var scratch = AssetDatabase.GUIDToAssetPath(guid);
            try
            {
                void Write(string file, string content) => File.WriteAllText(Path.Combine(source, file + ".json"), content);
                Write("1", @"{'Name':'Tex','format':'RGBA32','m_Width':1,'m_Height':1,'m_MipCount':1,'m_ColorSpace':1,'m_ImageCount':1,'m_TextureSettings':{'m_FilterMode':1,'m_WrapMode':0,'m_MipBias':0,'m_Aniso':1}}");
                File.WriteAllBytes(Path.Combine(source, "1.tex"), new byte[] { 255, 255, 255, 255 });

                Write("StaticToon", @"{'Name':'StaticToon','tex':[
                    {'slot':'_MainTex','ptr':{'id':1},'scale':{'X':1,'Y':1},'offset':{'X':0,'Y':0}},
                    {'slot':'_LightMapTex','ptr':{'id':1},'scale':{'X':1,'Y':1},'offset':{'X':0,'Y':0}}
                ],'floats':[],'colors':[]}");

                Write("WeaponDissolve", @"{'Name':'WeaponDissolve','tex':[
                    {'slot':'_MainTex','ptr':{'id':1},'scale':{'X':1,'Y':1},'offset':{'X':0,'Y':0}},
                    {'slot':'_WeaponDissolveTex','ptr':{'id':1},'scale':{'X':1,'Y':1},'offset':{'X':0,'Y':0}}
                ],'floats':[],'colors':[]}");

                var mats = NativeToonStudy.CreateMaterials(scratch, source, new[] { "StaticToon", "WeaponDissolve" }, allowEffectMaterials: true);
                Assert.That(mats["StaticToon"].IsKeywordEnabled("_TOON_DISSOLVE"), Is.False);
                Assert.That(mats["WeaponDissolve"].IsKeywordEnabled("_TOON_DISSOLVE"), Is.True);
                Assert.That(mats["WeaponDissolve"].IsKeywordEnabled("_PROP_SIMPLE"), Is.True);
                Assert.That(mats["WeaponDissolve"].GetTexture("_DissolveTex"), Is.Not.Null);
            }
            finally
            {
                if (!string.IsNullOrEmpty(guid) && AssetDatabase.AssetPathToGUID(scratch) == guid)
                    AssetDatabase.DeleteAsset(scratch);
                Directory.Delete(source, true);
            }
        }

        [Test]
        public void MaterialTracksComposesWithToonBaseAndResetsCleanly()
        {
            var root = new GameObject("Character");
            var bodyGo = new GameObject("Body");
            bodyGo.transform.SetParent(root.transform, false);
            var mr = bodyGo.AddComponent<MeshRenderer>();
            var mat0 = new Material(Shader.Find(NativeToonStudy.ToonShader));
            var mat1 = new Material(Shader.Find(NativeToonStudy.ToonShader));
            mr.sharedMaterials = new[] { mat0, mat1 };

            var tracks = root.AddComponent<PrefabMaterialTracks>();
            tracks.segments = new[]
            {
                new PrefabMaterialTracks.Segment
                {
                    action = "Show_02",
                    start = 1f,
                    duration = 2f,
                    tracks = new[]
                    {
                        new PrefabMaterialTracks.Track
                        {
                            target = mr,
                            materialIndex = -1,
                            property = "_DitherAlpha",
                            kind = PrefabMaterialTracks.ValueKind.Float,
                            curves = new[] { AnimationCurve.Linear(0f, 0.25f, 2f, 1f) }
                        },
                        new PrefabMaterialTracks.Track
                        {
                            target = mr,
                            materialIndex = 1,
                            property = "_DissolveProgress",
                            kind = PrefabMaterialTracks.ValueKind.Float,
                            curves = new[] { AnimationCurve.Linear(0f, 0f, 2f, 1f) }
                        },
                        new PrefabMaterialTracks.Track
                        {
                            target = mr,
                            materialIndex = 1,
                            property = "_DynamicEmission",
                            kind = PrefabMaterialTracks.ValueKind.Float,
                            curves = new[] { AnimationCurve.Constant(0f, 2f, 2.5f) }
                        }
                    }
                }
            };
            tracks.Validate();

            var compose = new MaterialPropertyBlock();
            var baseProps = new MaterialPropertyBlock();
            var read = new MaterialPropertyBlock();
            void WriteBase(MaterialPropertyBlock b)
            {
                b.SetVector("_FaceDirection", Vector3.forward);
                b.SetFloat("_KataruneStudyHDR", 1f);
            }

            try
            {
                // Active at t=2.0 (local=1.0 -> dither=0.625, dissolve=0.5, emission=2.5 on slot 1)
                tracks.BeginFrame("Show_02", 2f);
                Assert.That(tracks.TryApplyComposed(mr, WriteBase, compose), Is.True);
                tracks.FinishFrame();

                mr.GetPropertyBlock(read, 0);
                Assert.That(read.GetFloat("_KataruneStudyHDR"), Is.EqualTo(1f).Within(0.001f));
                Assert.That(read.GetFloat("_DitherAlpha"), Is.EqualTo(0.625f).Within(0.01f));
                Assert.That(read.GetFloat("_DissolveProgress"), Is.EqualTo(0f).Within(0.001f));

                mr.GetPropertyBlock(read, 1);
                Assert.That(read.GetFloat("_KataruneStudyHDR"), Is.EqualTo(1f).Within(0.001f));
                Assert.That(read.GetFloat("_DitherAlpha"), Is.EqualTo(0.625f).Within(0.01f));
                Assert.That(read.GetFloat("_DissolveProgress"), Is.EqualTo(0.5f).Within(0.01f));
                Assert.That(read.GetFloat("_DynamicEmission"), Is.EqualTo(2.5f).Within(0.01f));

                // Exit window: stale per-slot blocks must be cleared BEFORE base uniforms are re-applied.
                tracks.BeginFrame("Show_02", 5f);
                Assert.That(tracks.TryApplyComposed(mr, WriteBase, compose), Is.False);
                baseProps.Clear();
                WriteBase(baseProps);
                mr.SetPropertyBlock(baseProps);
                tracks.FinishFrame();

                mr.GetPropertyBlock(read, 1);
                Assert.That(read.isEmpty, Is.True, "Per-slot MPB must be cleared on action exit.");
                mr.GetPropertyBlock(read);
                Assert.That(read.GetFloat("_KataruneStudyHDR"), Is.EqualTo(1f).Within(0.001f));
                Assert.That(read.GetFloat("_DissolveProgress"), Is.EqualTo(0f).Within(0.001f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mat0);
                UnityEngine.Object.DestroyImmediate(mat1);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void RendererClipKeepsSecondSlotsOriginalEffectProperties()
        {
            var root = new GameObject("FairyStage");
            var clip = new AnimationClip();
            var model = new Material(Shader.Find(NativeToonStudy.ToonShader));
            var effect = new Material(Shader.Find("miHoYo/Particles/Dissolve_4Texs_Remap_New"));
            try
            {
                var renderer = root.AddComponent<SkinnedMeshRenderer>();
                renderer.sharedMaterials = new[] { model, effect };
                var fields = new[] { "_ColorBrightness", "_AlphaBrightness", "_LerpAlphaScaler" };
                foreach (var field in fields)
                {
                    Assert.IsTrue(effect.HasProperty(field));
                    clip.SetCurve("", typeof(SkinnedMeshRenderer), "material." + field,
                        AnimationCurve.Linear(0, 1, 1, 0));
                }
                var tracks = OriginalAvatarBuilder.ExtractClipMaterialTracks(root, clip);
                CollectionAssert.AreEquivalent(fields, tracks.Select(t => t.property));
                Assert.IsTrue(tracks.All(t => t.materialIndex == -1));
                var block = new MaterialPropertyBlock();
                foreach (var track in tracks) track.Apply(block, .25f);
                foreach (var field in fields) Assert.AreEqual(.75f, block.GetFloat(field), 1e-6f);
                Assert.IsFalse(block.HasFloat("_EmissionScaler"));
                Assert.IsFalse(block.HasFloat("_AlphaScale"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(model);
                UnityEngine.Object.DestroyImmediate(effect);
                UnityEngine.Object.DestroyImmediate(clip);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ExtractClipAndJsonMaterialTracksAndValidation()
        {
            var root = new GameObject("PropRoot");
            var meshGo = new GameObject("Chair");
            meshGo.transform.SetParent(root.transform, false);
            var mr = meshGo.AddComponent<MeshRenderer>();
            var mat = new Material(Shader.Find(NativeToonStudy.ToonShader));
            mat.SetColor("_Color", new Color(0.2f, 0.4f, 0.6f, 1f));
            mr.sharedMaterials = new[] { mat };

            var clip = new AnimationClip { name = "ChairFade" };
            clip.SetCurve("Chair", typeof(MeshRenderer), "material._DissolveVal", AnimationCurve.Linear(0f, 1f, 1f, 0f));
            clip.SetCurve("Chair", typeof(MeshRenderer), "material._Color.a", AnimationCurve.Linear(0f, 0f, 1f, 1f));

            var outside = new GameObject("Outside");
            var outsideMr = outside.AddComponent<MeshRenderer>();
            outsideMr.sharedMaterials = new[] { mat };

            try
            {
                var extracted = OriginalAvatarBuilder.ExtractClipMaterialTracks(root, clip);
                Assert.That(extracted.Count, Is.EqualTo(2));
                var dissolve = extracted.Single(t => t.property == "_DissolveProgress");
                Assert.That(dissolve.curves[0].Evaluate(0.5f), Is.EqualTo(0.5f).Within(0.01f));
                Assert.That(mat.IsKeywordEnabled("_TOON_DISSOLVE"), Is.True);

                var color = extracted.Single(t => t.property == "_Color");
                Assert.That(color.curves.Length, Is.EqualTo(4));
                Assert.That(color.curves[0].Evaluate(0.5f), Is.EqualTo(0.2f).Within(0.001f));
                Assert.That(color.curves[3].Evaluate(0.5f), Is.EqualTo(0.5f).Within(0.01f));

                var parsed = OriginalAvatarBuilder.ParseMaterialTrackSpecsJson(root.transform, @"[
                    { 'target': 'Chair', 'property': '_DynamicEmission', 'keys': [[0, 0], [0.5, 3.0], [1, 0]] },
                    { 'target': 'Chair', 'property': '_DissolveEdgeColor', 'keys': [[0, 1, 0.5, 0.1, 1], [1, 1, 0.8, 0.2, 1]] }
                ]");
                Assert.That(parsed.Count, Is.EqualTo(2));

                var comp = root.AddComponent<PrefabMaterialTracks>();
                comp.segments = new[]
                {
                    new PrefabMaterialTracks.Segment { action = "Show_02", start = 0f, duration = 1f, tracks = parsed.ToArray() }
                };
                Assert.DoesNotThrow(() => comp.Validate());

                // Reject non-whitelisted shader property.
                comp.segments[0].tracks[0].property = "_CullMode";
                Assert.Throws<InvalidDataException>(() => comp.Validate());

                // Reject renderer outside prefab subtree.
                comp.segments[0].tracks[0].property = "_DynamicEmission";
                comp.segments[0].tracks[0].target = outsideMr;
                Assert.Throws<InvalidDataException>(() => comp.Validate());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clip);
                UnityEngine.Object.DestroyImmediate(mat);
                UnityEngine.Object.DestroyImmediate(outside);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
