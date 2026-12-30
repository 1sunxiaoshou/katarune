using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Katarune.Avatar.Editor
{
    public static partial class OriginalAvatarBuilder
    {
        private static void BuildDisplayLayers(GameObject root, OriginalAvatarBinding original, UniHumanoid.Humanoid human,
            JObject config, string scratch, List<PrefabMaterialTracks.Segment> materials)
        {
            if (config["appearance"] is not JArray appearance || config["visibility"] is not JArray visibility ||
                (appearance.Count == 0 && visibility.Count == 0)) return;
            var effects = root.GetComponent<PrefabEffects>();
            if (!effects) effects = root.AddComponent<PrefabEffects>();
            var segments = new List<PrefabEffects.Segment>();
            var clips = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);
            foreach (var row in appearance)
            {
                var file = (string)row["clip"];
                if (!clips.TryGetValue(file, out var clip))
                {
                    var asset = ImportPropAsset(file, scratch, $"Display_{clips.Count}.anim", isModel: false);
                    clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(asset)
                        ?? throw new InvalidDataException("无法加载展示层动画：" + Path.GetFileName(file));
                    clips.Add(file, clip);
                }
                var segment = new PrefabEffects.Segment
                {
                    action = (string)row["action"], start = (float)row["start"], emitDuration = (float)row["length"],
                    hold = (bool)row["hold"], period = (float)row["period"], displayLayer = (int)row["layer"]
                };
                BakeEffectTracks(original.skeleton, clip, segment);
                var tracks = ExtractClipMaterialTracks(original.skeleton.gameObject, clip);
                if (tracks.Count > 0)
                    materials.Add(new PrefabMaterialTracks.Segment
                    {
                        action = segment.action, start = segment.start, duration = segment.emitDuration, period = segment.period,
                        displayLayer = segment.displayLayer, hold = segment.hold, tracks = tracks.ToArray()
                    });
                if (tracks.Count + segment.transforms.Length + segment.activations.Length + segment.emissions.Length +
                    segment.scalars.Length == 0) throw new InvalidDataException("展示附加层没有匹配到任何轨道：" + clip.name);
                segments.Add(segment);
            }
            effects.display = segments.ToArray();
            effects.visibility = visibility.Select(item =>
            {
                string path = (string)item["path"];
                var node = original.skeleton.Find(path);
                if (!node || !node.TryGetComponent<SkinnedMeshRenderer>(out var target))
                    throw new InvalidDataException("展示显隐目标不存在：" + path);
                if (item["initial"]?.Type != JTokenType.Boolean)
                    throw new InvalidDataException("展示显隐目标缺少默认状态：" + path);
                return new PrefabEffects.Visibility { target = target, initial = (bool)item["initial"],
                    optionKey = (string)item["optionKey"], visibleValue = (string)item["visibleValue"],
                    changes = item["changes"].ToObject<PrefabEffects.VisibilityKey[]>() };
            }).ToArray();
            effects.Validate(human.Hips);
        }

        private static void WriteBuildReceipt(GameObject root, string output, string id, JArray sourceGaps)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            var effects = root.GetComponent<PrefabEffects>();
            var binding = root.GetComponent<OriginalAvatarBinding>();
            var dynamicMaterials = root.GetComponent<PrefabMaterialTracks>();
            static Mesh RendererMesh(Renderer r) => r is SkinnedMeshRenderer skin ? skin.sharedMesh :
                r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
            static long[] Triangles(Mesh mesh) => !mesh ? Array.Empty<long>() :
                Enumerable.Range(0, mesh.subMeshCount).Select(i => mesh.GetTopology(i) == MeshTopology.Triangles ?
                    (long)mesh.GetIndexCount(i) / 3 : -1L).ToArray();
            var receipt = new
            {
                id,
                sourceGaps,
                options = effects ? effects.options.Select(o => new { o.key, o.values }) : null,
                optionSlots = effects ? effects.options.SelectMany(o => o.slots.Select(s => new
                {
                    o.key, path = AnimationUtility.CalculateTransformPath(s.target.transform, binding.skeleton),
                    s.index, materials = s.variants.Select(v => v.name)
                })) : null,
                optionLayers = effects ? effects.entries.SelectMany(entry => entry.layers
                    .Where(layer => !string.IsNullOrEmpty(layer.optionKey)).Select(layer => new
                    {
                        layer.optionKey, layer.optionValue, layer.action,
                        targets = layer.activations.Select(t => new { t.target.name, renderer = !!t.renderer,
                            start = t.active.Evaluate(0), end = t.active.Evaluate(layer.emitDuration) })
                    })) : null,
                displayMaterials = dynamicMaterials ? dynamicMaterials.segments.Where(s => s.displayLayer != 0)
                    .Select(s => new { s.action, s.start, s.duration, channels = s.tracks.Sum(t => t.curves.Length),
                        properties = s.tracks.Select(t => t.property) }) : null,
                appearance = effects ? effects.display.Length : 0, visibility = effects ? effects.visibility.Length : 0,
                visibilityTracks = effects ? effects.visibility.Select(g => new
                {
                    path = AnimationUtility.CalculateTransformPath(g.target.transform, binding.skeleton),
                    g.initial, g.changes
                }) : null,
                expressions = binding.pairs.Where(p => p.expressions is { Length: > 0 })
                    .ToDictionary(p => p.action, p => p.expressions.Select(e => new
                    {
                        e.start, shapes = e.shapes.Select(s => s.name).ToArray(), keys = e.shapes.Sum(s => s.weight.length)
                    }).ToArray()),
                renderers = renderers.Select(r => new
                {
                    path = AnimationUtility.CalculateTransformPath(r.transform, root.transform),
                    type = r.GetType().Name, enabled = r.enabled, active = r.gameObject.activeSelf,
                    subMeshes = RendererMesh(r)?.subMeshCount ?? 0, triangles = Triangles(RendererMesh(r)),
                    materials = r.sharedMaterials.Select(m => m ? m.name : null)
                }),
                materials = renderers.SelectMany(r => r.sharedMaterials).Where(m => m).Distinct()
                    .Select(m => new { name = m.name, shader = m.shader.name, originalShader = m.GetTag("OriginalShader", false, ""), queue = m.renderQueue,
                        keywords = m.shaderKeywords, passes = Enumerable.Range(0, m.passCount)
                            .Select(m.GetPassName).Where(p => p.Length > 0 && m.GetShaderPassEnabled(p)) }),
                layers = binding.speedLayers.Select(l => new { l.parameter, l.speed, l.defaultValue, tracks = l.tracks.Length, changes = l.changes.Length }),
                effects = effects ? effects.entries.Select(entry => new
                {
                    entry.name, attachBone = entry.attachTarget ? AnimationUtility.CalculateTransformPath(entry.attachTarget, binding.skeleton) : null,
                    particles = entry.root.GetComponentsInChildren<ParticleSystem>(true).Length,
                    trails = entry.root.GetComponentsInChildren<TrailRenderer>(true).Length,
                    lines = entry.root.GetComponentsInChildren<LineRenderer>(true).Length,
                    segments = entry.segments.Length, layers = entry.layers.Length
                }) : null
            };
            File.WriteAllText(Path.Combine(output, id + ".build.json"), Newtonsoft.Json.JsonConvert.SerializeObject(receipt, Newtonsoft.Json.Formatting.Indented));
        }

        private static void BuildSpeedLayers(OriginalAvatarBinding original, string prefix, JArray layers)
        {
            if (layers == null) return;
            var result = new List<OriginalAvatarBinding.SpeedLayer>();
            foreach (var token in layers)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(prefix + (string)token["section"] + ".anim");
                if (!clip || !clip.isLooping || clip.events.Length != 0 ||
                    AnimationUtility.GetObjectReferenceCurveBindings(clip).Length != 0)
                    throw new InvalidDataException("附加循环层缺少可用动画：" + token["name"]);
                var duration = AnimationUtility.GetAnimationClipSettings(clip).stopTime;
                if (Mathf.Abs((float)token["duration"] - duration) > .0001f)
                    throw new InvalidDataException("附加动画时长不匹配：" + clip.name);
                var paths = new HashSet<uint>(token["paths"].Values<uint>());
                var filtered = new AnimationClip { name = clip.name, frameRate = clip.frameRate };
                try
                {
                    foreach (var binding in AnimationUtility.GetCurveBindings(clip))
                    {
                        if (binding.type != typeof(Transform) || string.IsNullOrEmpty(binding.path) ||
                            !paths.Contains(unchecked((uint)Animator.StringToHash(binding.path)))) continue;
                        if (!original.skeleton.Find(binding.path))
                            throw new InvalidDataException("附加动画缺失骨骼：" + binding.path);
                        AnimationUtility.SetEditorCurve(filtered, binding, AnimationUtility.GetEditorCurve(clip, binding));
                    }
                    var baked = BakePropBoneTracks(original.skeleton.gameObject, original.skeleton, filtered, duration, clip.frameRate);
                    result.Add(new OriginalAvatarBinding.SpeedLayer
                    {
                        parameter = (string)token["parameter"], speed = (float)token["speed"],
                        defaultValue = (float)token["defaultValue"], duration = duration, sampleRate = clip.frameRate,
                        changes = token["changes"].ToObject<OriginalAvatarBinding.SpeedChange[]>(), tracks = baked
                    });
                    Debug.Log($"ORIGINAL_SPEED_LAYER clip={clip.name} tracks={baked.Length} changes={result[^1].changes.Length}");
                }
                finally { UnityEngine.Object.DestroyImmediate(filtered); }
            }
            original.speedLayers = result.ToArray();
        }

        // A production recipe targets an immutable extraction. Only the selected motion
        // dependencies are ever imported, and the generated prefab is private to this build.
        private static void BuildExtracted(JObject config)
        {
            var input = (string)config["extractedSource"];
            if (!Path.IsPathFullyQualified(input) || !File.Exists(Path.Combine(input, "OriginalAvatar.json")))
                throw new InvalidDataException("缺少完整角色提取目录");
            var model = (string)config["modelName"];
            var identity = JObject.Parse(File.ReadAllText(Path.Combine(input, "integrity.json")));
            if ((bool?)identity["ok"] != true || model != (string)identity["modelName"] ||
                (string)identity["id"] != (string)config["id"])
                throw new InvalidDataException("角色提取结果未通过校验或角色标识不匹配");
            var folderId = AssetDatabase.CreateFolder("Assets", "CharacterImport_" + Guid.NewGuid().ToString("N"));
            var folder = AssetDatabase.GUIDToAssetPath(folderId);
            if (string.IsNullOrEmpty(folder)) throw new IOException("无法创建临时导入目录");
            try
            {
                var rig = folder + "/Rig";
                OriginalRigImport.Import(input, false, rig);
                var wanted = new HashSet<string>(StringComparer.Ordinal);
                foreach (var slot in NativeCharacterBuilder.BodyMotionSlots())
                {
                    wanted.Add(slot.suffix);
                    wanted.Add("Replace_" + NativeCharacterBuilder.Replacement(slot.suffix));
                }
                foreach (var slot in NativeCharacterBuilder.InteractiveMotionSlots())
                    wanted.Add(slot.suffix);
                foreach (var section in config["actions"].SelectMany(a => a["sections"].Values<string>()))
                    wanted.Add(section);
                if (config["layers"] is JArray layers)
                    foreach (var layer in layers) wanted.Add((string)layer["section"]);
                var anim = folder + "/Animations";
                var shared = folder + "/SharedBody";
                Directory.CreateDirectory(anim);
                Directory.CreateDirectory(shared);
                var modelPrefix = $"Ani_{model}_";
                var npcPrefix = $"Ani_Avatar_NPC_{(model.StartsWith("Avatar_", StringComparison.Ordinal) ? model["Avatar_".Length..] : model)}_";
                foreach (var file in Directory.EnumerateFiles(Path.Combine(input, "Animations"), "*.anim"))
                {
                    var name = Path.GetFileNameWithoutExtension(file);
                    string prefix = name.StartsWith(modelPrefix, StringComparison.Ordinal) ? modelPrefix
                        : name.StartsWith(npcPrefix, StringComparison.Ordinal) ? npcPrefix : null;
                    if (prefix == null) continue;
                    var suffix = name.Substring(prefix.Length).Replace("_Adjust", "").Replace("+Mirror", "");
                    if (wanted.Contains(suffix) || (suffix.EndsWith("R", StringComparison.Ordinal) &&
                        wanted.Contains(suffix.Substring(0, suffix.Length - 1) + "L")))
                        File.Copy(file, anim + "/" + Path.GetFileName(file));
                }
                foreach (var file in Directory.EnumerateFiles(Path.Combine(input, "SharedBody"), "*.anim"))
                    File.Copy(file, shared + "/" + Path.GetFileName(file));
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                var recipe = (JObject)config.DeepClone();
                recipe["source"] = rig;
                recipe["animationsDir"] = anim;
                recipe["sharedBodyDir"] = shared;
                recipe["toonSource"] = Path.Combine(input, "ToonSource");
                var alerts = new List<string>();
                void Record(string message, string stack, LogType type)
                {
                    if (type != LogType.Warning || message.Length > 2048 || message.Contains(":\\") || message.Contains(":/")) return;
                    if (message.StartsWith("特效") || message.StartsWith("未匹配") || message.StartsWith("道具") ||
                        message.StartsWith("材质") || message.StartsWith("动画")) alerts.Add(message);
                }
                Application.logMessageReceived += Record;
                try { BuildConfig(recipe); }
                finally { Application.logMessageReceived -= Record; }
                File.WriteAllText(Path.Combine((string)config["output"], (string)config["id"] + ".warnings.json"),
                    Newtonsoft.Json.JsonConvert.SerializeObject(alerts.Distinct(), Newtonsoft.Json.Formatting.Indented));
            }
            finally
            {
                if (AssetDatabase.AssetPathToGUID(folder) == folderId) AssetDatabase.DeleteAsset(folder);
                EditorUtility.UnloadUnusedAssetsImmediate();
            }
        }
    }
}
