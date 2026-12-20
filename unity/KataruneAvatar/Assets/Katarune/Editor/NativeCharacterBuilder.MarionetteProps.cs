using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Editor
{
    public static partial class NativeCharacterBuilder
    {
        private const string MarionetteObject = "SkillObj_MarionetteNew_";
        private const string MarionetteEffect = "Eff_Ani_Avatar_Girl_Claymore_MarionetteNew_";

        internal static void BuildMarionetteProps(GameObject root, string source, string scratch)
        {
            var directory = source + "/MarionetteProps/";
            var body = AssetDatabase.LoadAssetAtPath<Material>(scratch + "/Body.mat");
            var shader = Shader.Find("miHoYo/Character/Character_Base_Uber");
            if (!body || !shader || ShaderUtil.ShaderHasError(shader))
                throw new InvalidDataException("缺少道具使用的原生着色器或共享材质。");
            AnimationClip Clip(string stem)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(directory + "Motions/" + stem + ".anim");
                if (!clip || clip.events.Length != 0 || AnimationUtility.GetObjectReferenceCurveBindings(clip).Length != 0)
                    throw new InvalidDataException("缺少有效的原生道具动画 " + stem);
                return clip;
            }

            AnimationClip BodyClip(string suffix)
            {
                var path = source + "/MarionetteActions/Ani_Avatar_Girl_Claymore_MarionetteNew_" + suffix + ".anim";
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                if (!clip) throw new InvalidDataException("缺少道具挂点源动画 " + suffix);
                return clip;
            }
            var showBody = BodyClip("Show_02");
            var items = new List<PrefabProps.Item>();
            // The Show_01 screen is a separate particle effect. The teacup belongs to ElementalBurst.
            foreach (var name in new[] { "Chair", "Invitation", "Robot" })
            {
                var folder = directory + name + "/";
                var modelName = MarionetteObject + name + "_Model";
                var file = folder + modelName + ".fbx";
                var importer = AssetImporter.GetAtPath(file) as ModelImporter;
                if (!importer) throw new FileNotFoundException("缺少道具模型 " + modelName);
                if (importer.globalScale != 100f || importer.importAnimation)
                {
                    importer.globalScale = 100f;
                    importer.importAnimation = false;
                    importer.SaveAndReimport();
                }
                var mount = new GameObject("Prop_" + name);
                mount.transform.SetParent(root.transform, false);
                mount.SetActive(false);
                var prop = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(file), mount.transform, false);
                foreach (var animator in prop.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(animator);
                // Outer FBX transforms still contain placements from unrelated scenes.
                var model = prop.transform.Find(modelName);
                if (!model || !model.Find("Bone_Root")) throw new InvalidDataException("缺少道具骨架 " + modelName);
                prop.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                model.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                var item = new PrefabProps.Item
                {
                    model = mount, motionRoot = model,
                    textures = BindMarionetteMaterials(model, folder, scratch, name, shader, body)
                };
                var show = Clip("Ani_" + MarionetteObject + name + "_Show_02");
                if (name == "Chair")
                {
                    var chair = Clip(MarionetteEffect + "Show_02_Chair");
                    var gear = PropCurve(chair, MarionetteObject + "Chair_Gear_Model", "material.2250894003");
                    var seat = PropCurve(chair, modelName, "material.2250894003");
                    // Retain the actual deploy/retract scale tracks. The opaque shader
                    // uses the dissolve envelope only to gate the visible interval.
                    var entrance = Clip("Ani_" + MarionetteObject + "Chair_TeamConfig_01");
                    var hide = PropCurve(Clip(MarionetteEffect + "TeamConfig_Chair_Loop"), modelName, "m_IsActive");
                    item.segments = new[]
                    {
                        BakeMarionetteProp(model, "show-02", show, gear.keys[1].time, seat.keys.Last().time,
                            showBody, "Root/CatalystL"),
                        BakeMarionetteProp(model, "entrance", entrance, 0, hide.keys.First(k => k.value == 0).time,
                            BodyClip("TeamConfig_01_BS"), "Root/CatalystL")
                    };
                }
                else if (name == "Invitation")
                {
                    var mail = Clip(MarionetteEffect + "Show_02_Mail");
                    var gate = PropCurve(mail, MarionetteObject + "Invitation01_Model", "m_IsActive");
                    var start = gate.keys.First(k => k.value == 1).time;
                    var end = gate.keys.Last(k => k.value == 0).time;
                    item.segments = new[] { BakeMarionetteProp(model, "show-02", show, start, end, showBody, "Root/CatalystL") };
                }
                else
                {
                    var path = "path_" + unchecked((uint)Animator.StringToHash(modelName));
                    var gate = PropCurve(Clip(MarionetteEffect + "Show_02_Robot"), path, "m_IsActive");
                    var exit = PropCurve(Clip(MarionetteEffect + "Show_02_Robot_AS"), path, "m_IsActive");
                    // The exit clip is local to the robot. Continue sampling the full
                    // Show_02 pose while applying the gate from the adjoining effect.
                    var start = gate.keys.First(k => k.value == 1).time;
                    var end = gate.keys.Last().time + exit.keys.First(k => k.value == 0).time;
                    item.segments = new[] { BakeMarionetteProp(model, "show-02", show, start, end, showBody, "Root/CatalystR") };
                }
                items.Add(item);
            }
            root.AddComponent<PrefabProps>().items = items.ToArray();
        }

        private static PrefabProps.Segment BakeMarionetteProp(Transform model, string action, AnimationClip clip,
            float start, float end, AnimationClip body, string anchor)
        {
            var rate = clip.frameRate;
            if (!(rate > 0 && rate <= 240 && start >= 0 && start < end && end <= clip.length))
                throw new InvalidDataException("道具动画时段无效 " + clip.name);
            var count = Mathf.RoundToInt((end - start) * rate) + 1;
            var nodes = model.GetComponentsInChildren<Transform>(true).Where(t => t != model)
                .ToDictionary(t => unchecked((uint)Animator.StringToHash(AnimationUtility.CalculateTransformPath(t, model))));
            var bones = new List<PrefabProps.BoneTrack>();
            foreach (var group in AnimationUtility.GetCurveBindings(clip).Where(b => b.type == typeof(Transform))
                         .GroupBy(b => b.path))
            {
                // AnimeStudio emits path_<CRC32> when its path dictionary lacks a
                // name. Resolve it against this FBX only, never against the body.
                var path = group.Key;
                var hash = path.StartsWith("path_", StringComparison.Ordinal)
                    ? uint.Parse(path.Substring(5)) : unchecked((uint)Animator.StringToHash(path));
                if (!nodes.TryGetValue(hash, out var node))
                    throw new InvalidDataException($"道具骨骼无法匹配 {clip.name}/{path}");
                Bake(node, clip, group);
            }
            if (bones.Count == 0 || !bones.Any(b => b.target == model.Find("Bone_Root")))
                throw new InvalidDataException("道具缺少骨骼曲线 " + clip.name);
            // MonoEffectPluginFollow specifies CatalystL for mail and chair, CatalystR for robot.
            // In Show_02 these are identities. In TeamConfig, CatalystL places the entire chair.
            Bake(model, body, AnimationUtility.GetCurveBindings(body)
                .Where(b => b.type == typeof(Transform) && b.path == anchor));
            void Bake(Transform node, AnimationClip motion, IEnumerable<EditorCurveBinding> bindings)
            {
                var curves = bindings.ToDictionary(b => b.propertyName, b => AnimationUtility.GetEditorCurve(motion, b));
                AnimationCurve[] Axes(string property, string axes) =>
                    axes.Select(axis => curves[property + "." + axis]).ToArray();
                T[] Samples<T>(Func<float, T> sample, Func<T, T, bool> equal)
                {
                    var values = new T[count];
                    var constant = true;
                    for (var i = 0; i < count; i++)
                    {
                        values[i] = sample(start + i / rate);
                        if (!equal(values[i], values[0])) constant = false;
                    }
                    return constant ? new[] { values[0] } : values;
                }
                Vector3[] Vectors(string property)
                {
                    var c = Axes(property, "xyz");
                    return Samples(t => new Vector3(c[0].Evaluate(t), c[1].Evaluate(t), c[2].Evaluate(t)),
                        (a, b) => (a - b).sqrMagnitude < 1e-12f);
                }
                var q = Axes("m_LocalRotation", "xyzw");
                bones.Add(new PrefabProps.BoneTrack
                {
                    target = node, positions = Vectors("m_LocalPosition"), scales = Vectors("m_LocalScale"),
                    rotations = Samples(t => new Quaternion(q[0].Evaluate(t), q[1].Evaluate(t),
                        q[2].Evaluate(t), q[3].Evaluate(t)).normalized, (a, b) => a.Equals(b))
                });
            }
            Debug.Log($"MARIONETTE_PROP {clip.name} {action} {start:F3}–{end:F3}s bones={bones.Count - 1} anchor={anchor}");
            return new PrefabProps.Segment
            {
                action = action, start = start, duration = end - start, sampleRate = rate, bones = bones.ToArray()
            };
        }

        private static Texture2D[] BindMarionetteMaterials(Transform model, string folder, string scratch,
            string name, Shader shader, Material body)
        {
            var textures = new List<Texture2D>();
            Texture2D Read(string suffix, bool color = false)
            {
                var path = folder + MarionetteObject + name + "_Tex_" + suffix + ".png";
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (!importer) throw new FileNotFoundException($"缺少道具贴图 {name}/{suffix}");
                // NativeToon reads normal RG directly instead of Unity's normal-map encoding.
                if (importer.sRGBTexture != color || importer.textureType != TextureImporterType.Default)
                {
                    importer.textureType = TextureImporterType.Default;
                    importer.sRGBTexture = color;
                    importer.SaveAndReimport();
                }
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                textures.Add(texture);
                return texture;
            }

            var materials = new Dictionary<string, Material>();
            Material Make(string variant)
            {
                if (materials.TryGetValue(variant, out var found)) return found;
                var mat = new Material(shader) { name = "Prop_" + name + variant };
                mat.SetTexture("_MainTex", Read("Diffuse" + variant, true));
                foreach (var slot in new[] { "_PackedShadowRampTex", "_MTMap", "_MTSpecularRamp" })
                    mat.SetTexture(slot, body.GetTexture(slot));
                if (name == "Invitation")
                {
                    mat.SetFloat("_MetalMaterial", 0);
                    mat.SetFloat("_UseLightMapColorAO", 0);
                    mat.SetFloat("_BumpScale", 0);
                    mat.SetFloat("_CullMode", 0);
                }
                else
                {
                    mat.SetTexture("_LightMapTex", Read("Lightmap"));
                    mat.SetTexture("_BumpMap", Read("Normalmap"));
                    var data = JObject.Parse(File.ReadAllText(folder + "material.json"));
                    var floats = data["floats"].ToDictionary(i => (string)i["Key"], i => (float)i["Value"]);
                    foreach (var slot in new[] { "_CullMode", "_BumpScale", "_LightArea", "_ShadowRampWidth",
                                 "_UseMaterial2", "_MainTexAlphaUse", "_EmissionScaler", "_MTMapBrightness",
                                 "_MTShininess", "_MTSpecularScale" })
                    {
                        if (!floats.TryGetValue(slot, out var value) || !float.IsFinite(value))
                            throw new InvalidDataException($"道具材质参数无效 {name}/{slot}");
                        mat.SetFloat(slot, value);
                    }
                    var tint = data["colors"].Single(t => (string)t["Key"] == "_EmissionColor_MHY")["Value"];
                    mat.SetColor("_EmissionColor_MHY", new Color((float)tint["R"], (float)tint["G"], (float)tint["B"]));
                }
                AssetDatabase.CreateAsset(mat, scratch + "/" + mat.name + ".mat");
                materials.Add(variant, mat);
                return mat;
            }
            foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                // Three separate envelopes retain their respective FBX material slots.
                var variant = name != "Invitation" ? "" : renderer.name switch
                {
                    MarionetteObject + "Invitation01_Model" => "_Arlecchino",
                    MarionetteObject + "Invitation02_Model" => "_Columbina",
                    MarionetteObject + "Invitation03_Model" => "_Player",
                    _ => throw new InvalidDataException("未知邀请函模型 " + renderer.name)
                };
                renderer.sharedMaterials = renderer.sharedMaterials.Select(_ => Make(variant)).ToArray();
                renderer.updateWhenOffscreen = true;
            }
            if (materials.Count != (name == "Invitation" ? 3 : 1))
                throw new InvalidDataException("缺少道具蒙皮或材质 " + name);
            return textures.ToArray();
        }
    }
}
