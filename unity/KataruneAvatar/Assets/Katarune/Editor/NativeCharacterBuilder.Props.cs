using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UniHumanoid;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Editor
{
    public static partial class NativeCharacterBuilder
    {
        private static string[] PropNames(string id) => Models.Single(m => m.id == id).props;

        private static string PropDirectory(string id, string name) => Root + id + "/Props/" + name + "/";

        private const string PropMotionDir = Root + "columbina/Props/Motions/";
        private const string EffectPrefix = "Eff_Ani_Avatar_Girl_Catalyst_Columbina_";

        private static void StageColumbinaMotions(string source)
        {
            var files = Directory.GetFiles(source, "*.anim", SearchOption.AllDirectories)
                .ToLookup(Path.GetFileNameWithoutExtension);
            void Take(string name)
            {
                var file = files[name].SingleOrDefault() ?? throw new FileNotFoundException("缺少道具动画 " + name);
                Stage(file, PropMotionDir + name + ".anim");
            }
            foreach (var part in Sections)
            {
                Take("Ani_SkillObj_Columbina_Dependent_" + part);
                Take("Ani_SkillObj_Columbina_MoonBed_Show_01_" + part);
                Take(EffectPrefix + "Show_01_" + part);
                Take(EffectPrefix + "Show_01_Extra_" + part);
            }
            Take("Ani_SkillObj_Columbina_Dove");
            Take("Ani_SkillObj_Columbina_MoonBed_TeamConfig_01_BS");
            Take(EffectPrefix + "Show_02");
            Take(EffectPrefix + "Show_01_Extra_None");
            Take(EffectPrefix + "Show_01_Extra_Blend");
            foreach (var part in Sections.Append("Empty"))
            {
                Take(EffectPrefix + "TeamConfig_" + part);
                Take(EffectPrefix + "TeamConfig_Flower_" + part);
            }
        }

        private static void StageProps(string id, string source)
        {
            if (id == "columbina") StageColumbinaMotions(source);
            foreach (var name in PropNames(id))
            {
                var fbx = Directory.GetFiles(source, "SkillObj_*_" + name + "_Model.fbx", SearchOption.AllDirectories).Single();
                var dir = PropDirectory(id, name);
                Stage(fbx, dir + "model.fbx");
                var textures = Directory.GetFiles(Path.GetDirectoryName(fbx), "*.png", SearchOption.AllDirectories);
                if (textures.Length == 0 || textures.Select(Path.GetFileName).Distinct().Count() != textures.Length)
                    throw new InvalidDataException("请检查道具贴图 " + name);
                foreach (var file in textures) Stage(file, dir + Path.GetFileName(file));
            }
        }

        private static Material PropMaterial(string dir, string name, string slot, Texture2D[] textures)
        {
            var diffuse = textures.Where(t => t.name.Contains("_Diffuse")).ToArray();
            var main = name switch
            {
                "Wing" => textures.Single(t => t.name.EndsWith("_Symbol_22")),
                "Invitation" => diffuse.Single(t => t.name.EndsWith("_" + slot.Split('_').Last())),
                "Pulonia" => diffuse.Single(t => t.name == slot.Replace("_Mat", "_Diffuse")),
                _ => diffuse.Single()
            };
            var path = dir + main.name + ".mat";
            var mat = new Material(Shader.Find("URPGenshinToon")) { name = main.name };
            mat.SetTexture("_BaseMap", main);
            mat.SetFloat("_Cull", 0f);
            mat.SetFloat("_OutlineWidth", .18f);
            mat.SetVector("_LightDirectionMultiplier", new Vector4(1f, .5f, 1f, 0f));
            mat.SetFloat("_ShadowSmoothness", .4f);
            var light = textures.FirstOrDefault(t => t.name == main.name.Replace("_Diffuse", "_Lightmap"));
            if (light && light != main) mat.SetTexture("_LightMap", light);
            Save(mat, path);
            return AssetDatabase.LoadAssetAtPath<Material>(path);
        }

        private static Bounds GeometryBounds(Vector3[] points)
        {
            var bounds = new Bounds(points[0], Vector3.zero);
            foreach (var point in points) bounds.Encapsulate(point);
            return bounds;
        }

        private static AnimationCurve PropCurve(AnimationClip clip, string path, string property)
        {
            var bindings = AnimationUtility.GetCurveBindings(clip);
            foreach (var binding in bindings)
                if (binding.path == path && binding.propertyName == property)
                    return AnimationUtility.GetEditorCurve(clip, binding);
            throw new InvalidDataException($"道具曲线缺失 {clip.name}/{path}/{property} " +
                string.Join(", ", bindings.Where(b => b.path == path).Select(b => b.propertyName)));
        }

        private static void BindColumbinaMotion(PrefabProps.Item item, GameObject prop, string name)
        {
            var modelName = "SkillObj_Columbina_" + name + "_Model";
            var model = prop.transform.Find(modelName);
            var bone = name == "Dove" ? "Bip001" : "Bone_Root";
            if (!model || !model.Find(bone) || (name == "MoonBed" && !model.Find(bone + "/Bone_MoonBed01_L")))
                throw new InvalidDataException("缺少道具动画骨骼 " + modelName);
            // The FBX may carry a posed placement from another effect prefab.
            // These clips are already expressed in the actor's local coordinates.
            prop.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            model.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            item.motionRoot = model.Find(bone);
            if (name == "MoonBed") item.scaleBone = item.motionRoot.Find("Bone_MoonBed01_L");
            var segments = new List<PrefabProps.Segment>();
            AnimationClip Clip(string stem)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(PropMotionDir + stem + ".anim");
                if (!clip || clip.events.Length != 0 || AnimationUtility.GetObjectReferenceCurveBindings(clip).Length != 0)
                    throw new InvalidDataException("道具动画无效 " + stem);
                return clip;
            }
            void Add(string action, float start, float duration, string body, string effect, string path,
                string property, float min = 0, float max = 1)
            {
                var clip = Clip("Ani_SkillObj_Columbina_" + body);
                var fx = Clip(EffectPrefix + effect);
                AnimationCurve[] Axes(string prefix, string axes) => axes
                    .Select(axis => PropCurve(clip, "", prefix + "." + axis)).ToArray();
                // Adapt the source material envelope to the local opaque toon
                // renderer. Do not copy arbitrary material or particle bindings.
                var visibility = PropCurve(fx, path, property);
                var keys = visibility.keys;
                for (var i = 0; i < keys.Length; i++)
                {
                    keys[i].value = Mathf.InverseLerp(min, max, keys[i].value);
                    keys[i].inTangent /= max - min;
                    keys[i].outTangent /= max - min;
                }
                visibility.keys = keys;
                var segment = new PrefabProps.Segment {
                    action = action, start = start, duration = duration,
                    translation = Axes("RootT", "xyz"), rotation = Axes("RootQ", "xyzw"),
                    visibility = visibility
                };
                if (item.scaleBone)
                {
                    float Scale(char axis) => PropCurve(clip, "Bone_Root/Bone_MoonBed01_L", "m_LocalScale." + axis).Evaluate(0);
                    segment.scale = new Vector3(Scale('x'), Scale('y'), Scale('z'));
                }
                segments.Add(segment);
            }
            float BodyLength(string key) => AssetDatabase.LoadAssetAtPath<AnimationClip>(
                Root + "columbina/" + key + ".anim").length;
            if (name == "Dove")
                Add("show-02", 0, BodyLength("show-02"), "Dove", "Show_02", modelName + "/Body", "material._DitherAlpha");
            else
            {
                float time = 0;
                foreach (var part in Sections)
                {
                    // Follow JoinSignatureClips, not the different padding keys
                    // present at the end of each exported prop clip.
                    var duration = BodyLength("show-01-" + part);
                    if (name == "MoonBed")
                        Add("show-01", time, duration, "MoonBed_Show_01_" + part, "Show_01_Extra_" + part,
                            modelName, "material.2406598741", .05f, .7f);
                    else
                        Add("show-01", time, duration, "Dependent_" + part, "Show_01_" + part,
                            "Body", "material.2290041321");
                    time += duration;
                }
                if (name == "MoonBed")
                {
                    Add("entrance", 0, BodyLength("entrance-BS"), "MoonBed_TeamConfig_01_BS", "TeamConfig_BS",
                        modelName + "/" + modelName, "material.2406598741", 0f, .7f);
                    // The entrance model is off in every state following BS.
                    // Check the authored gates before omitting the static clips.
                    foreach (var state in new[] { "Loop", "AS", "Empty" })
                    {
                        var clip = Clip(EffectPrefix + "TeamConfig_" + state);
                        if (PropCurve(clip, modelName, "m_IsActive").keys.Any(k => k.value != 0))
                            throw new InvalidDataException("入场月榻需要额外片段 " + state);
                    }
                }
            }
            item.segments = segments.ToArray();
        }

        private static void BindProps(string id, GameObject root, Humanoid human)
        {
            var items = new List<PrefabProps.Item>();
            foreach (var name in PropNames(id))
            {
                var dir = PropDirectory(id, name);
                var importer = (ModelImporter)AssetImporter.GetAtPath(dir + "model.fbx");
                if (importer.globalScale != 100f || importer.importAnimation)
                {
                    importer.globalScale = 100f;
                    importer.importAnimation = false;
                    importer.SaveAndReimport();
                }
                var textures = Directory.GetFiles(dir, "*.png").OrderBy(p => p, StringComparer.Ordinal)
                    .Select(p => AssetDatabase.LoadAssetAtPath<Texture2D>(p.Replace('\\','/'))).ToArray();
                var mount = new GameObject("Prop_" + name);
                mount.transform.SetParent(root.transform, false);
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "model.fbx");
                var prop = Object.Instantiate(source, mount.transform, false);
                foreach (var animator in prop.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(animator);
                var bounds = new Bounds();
                var materials = new Dictionary<string,Material>();
                foreach (var renderer in prop.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(m =>
                    {
                        var slot = m ? m.name : renderer.name;
                        if (!materials.TryGetValue(slot, out var material))
                            materials[slot] = material = PropMaterial(dir, name, slot, textures);
                        return material;
                    }).ToArray();
                    // Keep alternative and effect meshes with the prop without
                    // drawing lower LODs or unshaded particle planes on top.
                    renderer.enabled = !renderer.name.Contains("_Gear_") && !renderer.name.Contains("_LOD") && !renderer.name.StartsWith("Eff_Model_") &&
                        !renderer.name.EndsWith("_Eff") && (name != "Invitation" || renderer.name.Contains("03_Model"));
                    if (!renderer.enabled) continue;
                    var geometry = renderer.bounds;
                    if (renderer is SkinnedMeshRenderer skin)
                    {
                        skin.updateWhenOffscreen = true;
                        var mesh = new Mesh();
                        skin.BakeMesh(mesh);
                        var points = mesh.vertices.Select(skin.transform.TransformPoint).ToArray();
                        Object.DestroyImmediate(mesh);
                        geometry = GeometryBounds(points);
                        if (name == "Invitation")
                        {
                            // The exported card is tilted edge-on. Present the
                            // largest triangle to the front in the reading pose.
                            var indices = skin.sharedMesh.triangles;
                            var normal = Vector3.zero;
                            for (var t = 0; t < indices.Length; t += 3)
                            {
                                var a = points[indices[t]];
                                var area = Vector3.Cross(points[indices[t + 1]] - a, points[indices[t + 2]] - a);
                                if (area.sqrMagnitude > normal.sqrMagnitude) normal = area;
                            }
                            var alignment = Quaternion.FromToRotation(normal, Vector3.forward);
                            alignment.ToAngleAxis(out var degrees, out var axis);
                            prop.transform.RotateAround(geometry.center, axis, degrees);
                            geometry = GeometryBounds(points.Select(p => geometry.center + alignment * (p - geometry.center)).ToArray());
                        }
                    }
                    Debug.Log($"NATIVE mesh {name}/{renderer.name} {geometry}");
                    if (bounds.size == Vector3.zero) bounds = geometry;
                    else bounds.Encapsulate(geometry);
                }
                if (!(bounds.size.magnitude > 0f)) throw new InvalidDataException("道具网格无效 " + name);
                Debug.Log($"NATIVE prop {name} {bounds} textures={textures.Length}");
                prop.transform.position -= bounds.center;
                mount.SetActive(false);
                var item = new PrefabProps.Item { model = mount, textures = textures };
                items.Add(item);
                void Cue(string key, float start, float end, Transform anchor, Vector3 offset,
                    float size, float yaw, Transform other = null)
                {
                    item.action = key;
                    item.anchor = anchor;
                    item.other = other;
                    item.offset = offset;
                    item.start = start;
                    item.end = end;
                    mount.transform.localEulerAngles = new Vector3(0f, yaw, 0f);
                    var factor = size / Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                    prop.transform.localPosition *= factor;
                    prop.transform.localScale *= factor;
                }
                switch (name)
                {
                    case "Invitation":
                        Cue("show-02", 4.35f, 12.9f, human.RightMiddleProximal, new Vector3(0f, .01f, .055f),
                            .19f, 0f, human.LeftMiddleProximal);
                        break;
                    case "Chair":
                        Cue("show-02", 1.2f, 17.2f, human.Hips, new Vector3(.01f, -.362f, -.10f), .62f, 0f);
                        break;
                    case "Dependent":
                    case "MoonBed":
                    case "Dove":
                        BindColumbinaMotion(item, prop, name);
                        break;
                }
            }
            if (items.Count != 0) root.AddComponent<PrefabProps>().items = items.ToArray();
        }
    }
}
