using System;
using System.IO;
using System.Linq;
using Katarune.Avatar.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Tests
{
    public sealed class OriginalPropsAndEffectTests
    {
        [Test]
        public void AvatarColorPassesSpecifyIndependentWindowCoverage()
        {
            // ShaderLab exposes no shared blend block. Check new shaders as well as the current materials.
            var shaders = Directory.EnumerateFiles("Assets/Katarune/Shaders", "*.shader", SearchOption.AllDirectories)
                .Append("Assets/Katarune/Resources/Live/Composite.shader");
            foreach (string file in shaders)
            {
                bool vectors = false;
                foreach (string source in File.ReadLines(file))
                {
                    string line = source.Trim();
                    if (line == "Pass" || line.StartsWith("Pass ", StringComparison.Ordinal)) vectors = false;
                    if (line.StartsWith("Tags ", StringComparison.Ordinal))
                        vectors = line.Contains("\"DistortionVectors\"") || line.Contains("\"MotionVectors\"");
                    if (vectors || line == "Blend Off") continue;
                    if (line.StartsWith("Blend ", StringComparison.Ordinal))
                    {
                        if (line.EndsWith(", One Zero", StringComparison.Ordinal))
                            Assert.That(File.ReadAllText(file), Does.Contain("\"RenderType\"=\"Opaque\""), file);
                        else
                            Assert.That(line, Does.EndWith(", One OneMinusSrcAlpha").Or.EndWith(", Zero One"), file + " " + line);
                    }
                    if (line.StartsWith("BlendOp ", StringComparison.Ordinal))
                        Assert.That(line, Does.EndWith(", Add"), file + " " + line);
                }
            }
        }

        [Test]
        public void ShadersCompileWithoutErrors()
        {
            foreach (var name in new[] { NativeToonStudy.ToonShader, NativeToonStudy.IrisShader, NativeToonStudy.EffectShader })
            {
                var shader = Shader.Find(name);
                Assert.That(shader, Is.Not.Null, "Missing shader: " + name);
                Assert.That(ShaderUtil.ShaderHasError(shader), Is.False, "Shader compile error: " + name);
            }
        }

        [Test]
        public void ConvertsPropSimpleAndEffectMaterialsWhenOptedIn()
        {
            var name = "PropMatTest_" + Guid.NewGuid().ToString("N");
            var source = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), name)).FullName;
            var guid = AssetDatabase.CreateFolder("Assets", name);
            var scratch = AssetDatabase.GUIDToAssetPath(guid);
            try
            {
                File.WriteAllText(Path.Combine(source, "1.json"), @"{'Name':'Tex1','format':'RGBA32','m_Width':2,'m_Height':2,
                    'm_MipCount':1,'m_ColorSpace':1,'m_ImageCount':1,
                    'm_TextureSettings':{'m_FilterMode':1,'m_WrapMode':0,'m_MipBias':0,'m_Aniso':1}}");
                File.WriteAllBytes(Path.Combine(source, "1.tex"), new byte[2 * 2 * 4]);

                // Family B: solid simple prop (only _MainTex, no _LightMapTex)
                File.WriteAllText(Path.Combine(source, "Invitation.json"), @"{
                    'Name':'Invitation',
                    'tex':[{'slot':'_MainTex','ptr':{'id':1},'scale':{'X':1,'Y':1},'offset':{'X':0.5,'Y':0}}],
                    'floats':[{'Key':'_EmissionScaler','Value':1.2}],
                    'colors':[]
                }");

                // Family C: VFX energy/dissolve prop (_BaseTex + _MaskTex + _NoiseTex + _DissolveTex + _MatcapTex + Fresnel)
                File.WriteAllText(Path.Combine(source, "WingEff.json"), @"{
                    'Name':'WingEff',
                    'queue':3010,
                    'tex':[
                        {'slot':'_BaseTex','ptr':{'id':1},'scale':{'X':2,'Y':2},'offset':{'X':0.1,'Y':0}},
                        {'slot':'_MaskTex','ptr':{'id':1},'scale':{'X':1,'Y':1},'offset':{'X':0,'Y':0}},
                        {'slot':'_NoiseTex','ptr':{'id':1},'scale':{'X':1,'Y':1},'offset':{'X':0,'Y':0}},
                        {'slot':'_DissolveTex','ptr':{'id':1},'scale':{'X':1,'Y':1},'offset':{'X':0,'Y':0}},
                        {'slot':'_MatcapTex','ptr':{'id':1},'scale':{'X':1,'Y':1},'offset':{'X':0,'Y':0}}
                    ],
                    'floats':[
                        {'Key':'_SrcBlendMode','Value':5},
                        {'Key':'_DstBlendMode','Value':1},
                        {'Key':'_BaseTexColorChannelSwitch','Value':2},
                        {'Key':'_BaseTexAlphaChannelSwitch','Value':0},
                        {'Key':'_Alpha','Value':0.5},
                        {'Key':'_AlphaBrightness','Value':0.4},
                        {'Key':'_DirectionDissolveToggle','Value':1},
                        {'Key':'_DirectionDissolveValue','Value':0.35},
                        {'Key':'_DissolveEdgeWidth','Value':0.08},
                        {'Key':'_FresnelPower','Value':2.5},
                        {'Key':'_EmissionScaler','Value':2.0}
                    ],
                    'colors':[
                        {'Key':'_FresnelColor','Value':{'R':0.4,'G':0.8,'B':1.0,'A':0.9}},
                        {'Key':'_DissolveEdgeColor','Value':{'R':1.0,'G':0.9,'B':0.5,'A':1.0}}
                    ]
                }");

                // Default character mode (allowEffectMaterials: false) must still skip WingEff
                var charMode = NativeToonStudy.CreateMaterials(scratch, source, new[] { "WingEff" });
                Assert.That(charMode.ContainsKey("WingEff"), Is.False);

                // Prop mode converts both Family B and Family C cleanly
                var propMode = NativeToonStudy.CreateMaterials(scratch, source, new[] { "Invitation", "WingEff" }, allowEffectMaterials: true);
                Assert.That(propMode.ContainsKey("Invitation"), Is.True);
                Assert.That(propMode.ContainsKey("WingEff"), Is.True);

                var inv = propMode["Invitation"];
                Assert.That(inv.shader.name, Is.EqualTo(NativeToonStudy.ToonShader));
                Assert.That(inv.IsKeywordEnabled("_PROP_SIMPLE"), Is.True);
                Assert.That(inv.GetTextureOffset("_MainTex"), Is.EqualTo(new Vector2(0.5f, 0)));

                var eff = propMode["WingEff"];
                Assert.That(eff.shader.name, Is.EqualTo(NativeToonStudy.EffectShader));
                Assert.That(eff.IsKeywordEnabled("_EFFECT_MASK"), Is.True);
                Assert.That(eff.IsKeywordEnabled("_EFFECT_NOISE"), Is.True);
                Assert.That(eff.IsKeywordEnabled("_EFFECT_DISSOLVE"), Is.True);
                Assert.That(eff.IsKeywordEnabled("_EFFECT_MATCAP"), Is.True);
                Assert.That(eff.IsKeywordEnabled("_EFFECT_FRESNEL"), Is.True);
                Assert.That(eff.GetVector("_BaseChannels"), Is.EqualTo(new Vector4(2, 0, 0, 0)));
                Assert.That(eff.GetFloat("_AlphaScale"), Is.EqualTo(.2f).Within(.001f));
                Assert.That(eff.GetFloat("_SrcBlend"), Is.EqualTo((float)BlendMode.SrcAlpha));
                Assert.That(eff.GetFloat("_DstBlend"), Is.EqualTo((float)BlendMode.One));
                Assert.That(eff.GetFloat("_DissolveProgress"), Is.EqualTo(0.35f).Within(0.001f));
                Assert.That(eff.renderQueue, Is.EqualTo(3010));
            }
            finally
            {
                if (!string.IsNullOrEmpty(guid) && AssetDatabase.AssetPathToGUID(scratch) == guid)
                    AssetDatabase.DeleteAsset(scratch);
                Directory.Delete(source, true);
            }
        }

        [Test]
        public void PropClipUsesNestedAnimationRootAndRequiresUniqueBindings()
        {
            var model = new GameObject("Model");
            var clip = new AnimationClip { frameRate = 30f };
            try
            {
                var wrapper = new GameObject("Effect").transform;
                wrapper.SetParent(model.transform, false);
                var bone = new GameObject("Seat").transform;
                bone.SetParent(wrapper, false);
                var binding = EditorCurveBinding.FloatCurve("Seat", typeof(Transform), "m_LocalPosition.y");
                AnimationUtility.SetEditorCurve(clip, binding, AnimationCurve.Linear(0, 0, 1, 1));
                PrefabProps.BoneTrack[] Bake() => OriginalAvatarBuilder.BakePropBoneTracks(
                    model, model.transform, clip, .5f, 30, .25f);
                var track = Bake().Single();
                Assert.That(track.target, Is.SameAs(bone));
                Assert.That(track.positions[0].y, Is.EqualTo(.25f).Within(.001f));
                Assert.That(track.positions[^1].y, Is.EqualTo(.75f).Within(.001f));
                Assert.That(bone.localPosition, Is.EqualTo(Vector3.zero));
                var duplicate = Object.Instantiate(wrapper.gameObject, model.transform);
                Assert.Throws<InvalidDataException>(() => Bake());
                Object.DestroyImmediate(duplicate);
                bone.name = "Unrelated";
                Assert.Throws<InvalidDataException>(() => Bake());
            }
            finally
            {
                Object.DestroyImmediate(clip);
                Object.DestroyImmediate(model);
            }
        }

        [Test]
        public void BakePropBoneTracksCompressesConstantsAndSyncsAttachTarget()
        {
            var root = new GameObject("CharRoot");
            var hips = new GameObject("Hips").transform;
            hips.SetParent(root.transform, false);
            var attach = new GameObject("CatalystL").transform;
            attach.SetParent(hips, false);
            attach.SetPositionAndRotation(new Vector3(0.3f, 1.1f, 0.2f), Quaternion.Euler(0, 45f, 0));

            var propModel = new GameObject("Chair");
            propModel.transform.SetParent(root.transform, false);
            var mr = propModel.AddComponent<MeshRenderer>();
            var mf = propModel.AddComponent<MeshFilter>();
            var boneA = new GameObject("Seat").transform;
            boneA.SetParent(propModel.transform, false);
            var boneB = new GameObject("Gear").transform;
            boneB.SetParent(propModel.transform, false);
            boneB.localPosition = new Vector3(0, 0.5f, 0);

            var clip = new AnimationClip { name = "ChairShow", frameRate = 60f };
            // Seat moves along Y from 0 to 1; Gear stays constant
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Seat", typeof(Transform), "m_LocalPosition.x"), AnimationCurve.Constant(0, 1, 0));
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Seat", typeof(Transform), "m_LocalPosition.y"), AnimationCurve.Linear(0, 0, 1, 1));
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Seat", typeof(Transform), "m_LocalPosition.z"), AnimationCurve.Constant(0, 1, 0));
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Gear", typeof(Transform), "m_LocalPosition.y"), AnimationCurve.Constant(0, 1, 0.5f));

            try
            {
                var tracks = OriginalAvatarBuilder.BakePropBoneTracks(propModel, propModel.transform, clip, 1f, 30f);
                Assert.That(tracks.Length, Is.EqualTo(2));
                var seatTrack = tracks.Single(t => t.target == boneA);
                var gearTrack = tracks.Single(t => t.target == boneB);
                Assert.That(seatTrack.positions.Length, Is.EqualTo(31));
                Assert.That(seatTrack.rotations.Length, Is.EqualTo(1));
                Assert.That(gearTrack.positions.Length, Is.EqualTo(1));

                propModel.SetActive(false);
                var props = root.AddComponent<PrefabProps>();
                props.items = new[]
                {
                    new PrefabProps.Item
                    {
                        model = propModel,
                        textures = new[] { Texture2D.whiteTexture },
                        attachTarget = attach,
                        motionRoot = propModel.transform,
                        segments = new[]
                        {
                            new PrefabProps.Segment
                            {
                                action = "show-02",
                                start = 1f,
                                duration = 1f,
                                sampleRate = 30f,
                                bones = tracks
                            }
                        }
                    }
                };
                props.Validate(hips);

                // Before segment window -> inactive
                props.Sample("show-02", 0.5f);
                Assert.That(propModel.activeSelf, Is.False);

                // Inside segment window (local = 0.5s) -> active, synced to CatalystL, Seat y == 0.5
                props.Sample("show-02", 1.5f);
                Assert.That(propModel.activeSelf, Is.True);
                Assert.That(Vector3.Distance(propModel.transform.position, attach.position), Is.LessThan(0.001f));
                Assert.That(Quaternion.Angle(propModel.transform.rotation, attach.rotation), Is.LessThan(0.1f));
                Assert.That(boneA.localPosition.y, Is.EqualTo(0.5f).Within(0.01f));

                // Different action -> deactivated
                props.Sample("idle", 0f);
                Assert.That(propModel.activeSelf, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(clip);
                Object.DestroyImmediate(root);
            }
        }
    }
}
