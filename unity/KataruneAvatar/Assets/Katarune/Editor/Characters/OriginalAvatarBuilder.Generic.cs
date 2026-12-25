using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UniHumanoid;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Editor
{
    public static partial class OriginalAvatarBuilder
    {
        private static OriginalAvatarBinding.StartMotion ReadStartMotion(AnimationClip start, AnimationClip cycle)
        {
            AnimationCurve Forward(AnimationClip clip)
            {
                var binding = EditorCurveBinding.FloatCurve("", typeof(Animator), "MotionT.z");
                return AnimationUtility.GetEditorCurve(clip, binding)
                    ?? throw new InvalidDataException("缺少 MotionT.z " + clip.name);
            }
            var settings = AnimationUtility.GetAnimationClipSettings(cycle);
            var curve = Forward(cycle);
            var speed = (curve.Evaluate(settings.stopTime) - curve.Evaluate(settings.startTime)) /
                (settings.stopTime - settings.startTime);
            if (!float.IsFinite(speed) || speed <= 0f) throw new InvalidDataException("无效的循环速度 " + cycle.name);
            return new OriginalAvatarBinding.StartMotion { forward = Forward(start), cycleSpeed = speed };
        }

        public static void BuildBatch()
        {
            var configs = Environment.GetEnvironmentVariable("KATARUNE_ORIGINAL_CONFIGS");
            if (string.IsNullOrWhiteSpace(configs)) throw new ArgumentException("Missing original configs");
            var failures = new List<Exception>();
            foreach (var path in configs.Split(Path.PathSeparator))
            {
                try { BuildConfig(path); }
                catch (Exception error)
                {
                    Debug.LogError($"ORIGINAL_FAILED {Path.GetFileName(path)} {error.Message}");
                    failures.Add(error);
                }
            }
            if (failures.Count > 0) throw new AggregateException(failures);
        }

        public static void BuildFromConfig() =>
            BuildConfig(Environment.GetEnvironmentVariable("KATARUNE_ORIGINAL_CONFIG"));

        private static void BuildConfig(string configPath)
        {
            if (string.IsNullOrWhiteSpace(configPath) || !Path.IsPathFullyQualified(configPath) || !File.Exists(configPath))
                throw new ArgumentException("Set KATARUNE_ORIGINAL_CONFIG to an existing absolute JSON file.");

            var cfg = JObject.Parse(File.ReadAllText(configPath));
            var id = (string)cfg["id"] ?? throw new InvalidDataException("Missing id");
            if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"\A[a-z][a-z0-9-]{0,39}\z"))
                throw new InvalidDataException("角色标识无效。");
            var modelName = (string)cfg["modelName"] ?? throw new InvalidDataException("Missing modelName");
            var bodyType = ((string)cfg["bodyType"] ?? throw new InvalidDataException("Missing bodyType")).ToLowerInvariant();
            var bodyFolder = char.ToUpperInvariant(bodyType[0]) + bodyType[1..];
            var source = (string)cfg["source"] ?? throw new InvalidDataException("Missing source");
            var animationsDir = (string)cfg["animationsDir"] ?? (source + "/Animations");
            var sharedBodyDir = (string)cfg["sharedBodyDir"] ?? (source + "/SharedBody");
            var toonSource = (string)cfg["toonSource"] ?? throw new InvalidDataException("Missing toonSource");
            var output = (string)cfg["output"] ?? throw new InvalidDataException("Missing output");

            if (!source.StartsWith("Assets/", StringComparison.Ordinal) || !AssetDatabase.IsValidFolder(source) ||
                !Path.IsPathFullyQualified(output) || !Path.IsPathFullyQualified(toonSource))
                throw new ArgumentException("Invalid source, toonSource, or output path in config.");

            AvatarBuilder.PreserveRuntimeShaders();
            Directory.CreateDirectory(output);
            var guid = AssetDatabase.CreateFolder("Assets", "AvatarBuild_" + Guid.NewGuid().ToString("N"));
            var scratch = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(scratch)) throw new IOException("Cannot create avatar staging directory.");

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(source + "/Character.prefab");
            if (!prefab) throw new FileNotFoundException("Missing Character.prefab in " + source);
            var root = Object.Instantiate(prefab);
            try
            {
                root.name = id;

                // Collect active material names and build URP NativeToon / NativeIris materials
                var allRenderers = root.GetComponentsInChildren<Renderer>(true);
                var renderers = allRenderers.OfType<SkinnedMeshRenderer>().ToArray();
                var overrides = (cfg["materials"] as JObject)?.ToObject<Dictionary<string, string>>()
                    ?? new Dictionary<string, string>();
                foreach (var value in overrides.Values)
                    if (string.IsNullOrWhiteSpace(value) || value.Contains("..") ||
                        !(value.StartsWith("Assets/", StringComparison.Ordinal) && value.EndsWith(".mat")) &&
                        !System.Text.RegularExpressions.Regex.IsMatch(value, @"\A[a-zA-Z0-9_-]+\z"))
                        throw new InvalidDataException("请指定材质资源名或工程内的 .mat 文件。");
                var matNames = allRenderers
                    .SelectMany(r => r.sharedMaterials)
                    .Where(m => m)
                    .Select(m => m.name)
                    .Concat(renderers.Where(r => r.name == "Pupil").Select(_ => "Pupil"))
                    .Except(overrides.Keys, StringComparer.Ordinal)
                    .Concat(overrides.Values.Where(v => !v.EndsWith(".mat")))
                    .ToArray();
                var expressionOverlays = new HashSet<string>(StringComparer.Ordinal);
                var materials = NativeToonStudy.CreateMaterials(scratch, toonSource, matNames, expressionOverlays);
                foreach (var pair in overrides)
                {
                    var replacement = pair.Value.EndsWith(".mat")
                        ? AssetDatabase.LoadAssetAtPath<Material>(pair.Value)
                        : materials.TryGetValue(pair.Value, out var mapped) ? mapped : null;
                    if (!replacement) throw new InvalidDataException("缺少指定材质 " + pair.Key);
                    materials[pair.Key] = replacement;
                }

                foreach (var renderer in allRenderers)
                {
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(m =>
                        m && materials.TryGetValue(m.name, out var replacement) ? replacement
                        : renderer.name == "Pupil" && materials.TryGetValue("Pupil", out var pupilMat) ? pupilMat : m).ToArray();
                    // Raw FBX helper meshes may only have placeholder materials. Preserve their geometry
                    // but never draw an unconverted surface over the authored character.
                    if (renderer.sharedMaterials.Any(m => m &&
                        AssetDatabase.GetAssetPath(m).EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)))
                    {
                        renderer.enabled = false;
                        Debug.LogWarning($"未转换的 FBX 材质，已保留并停用 {renderer.name}，请提供 URP 材质。");
                    }
                }
                foreach (var skin in renderers)
                {
                    skin.updateWhenOffscreen = true;
                    if (skin.name == "Face_Eye" && skin.sharedMesh && skin.sharedMaterial &&
                        expressionOverlays.Contains(skin.sharedMaterial.name) && renderers.Any(r => r.name == "Pupil"))
                    {
                        skin.sharedMesh = NativeCharacterBuilder.OpenEyeSockets(skin.sharedMesh, scratch + "/");
                    }
                    if (skin.sharedMesh && skin.sharedMesh.GetBlendShapeIndex("Brow_Default") >= 0 &&
                        skin.sharedMesh.GetBlendShapeIndex("Brow_Smily") < 0)
                    {
                        skin.sharedMesh = NativeCharacterBuilder.ExpressionBrowMesh(skin.sharedMesh, scratch + "/");
                    }
                    if (skin.name == "Body" &&
                        (File.Exists(Path.Combine(toonSource, skin.name + ".uvmap.bin")) ||
                         File.Exists(Path.Combine(toonSource, skin.name + ".uv3"))))
                    {
                        RestoreDetailUV(skin, toonSource, scratch);
                    }
                }

                var animator = root.GetComponentsInChildren<Animator>(true).Single();
                // Keep the FBX rest positions before Rebind can apply Avatar translations.
                var rest = animator.GetComponentsInChildren<Transform>(true)
                    .ToDictionary(t => t, t => root.transform.InverseTransformPoint(t.position));
                animator.Rebind();
                var human = root.AddComponent<Humanoid>();
                var bones = new List<(HumanBodyBones, Transform)>();
                for (var i = 0; i < (int)HumanBodyBones.LastBone; i++)
                {
                    var bone = animator.GetBoneTransform((HumanBodyBones)i);
                    if (bone) bones.Add(((HumanBodyBones)i, bone));
                }
                human.AssignBones(bones);

                var original = root.AddComponent<OriginalAvatarBinding>();
                original.skeleton = animator.transform;
                original.avatar = animator.avatar;
                Object.DestroyImmediate(animator);
                // Apply neutral *_Default weights after animator.Rebind() so Rebind cannot reset them to 0.
                foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (!skin.sharedMesh) continue;
                    for (var i = 0; i < skin.sharedMesh.blendShapeCount; i++)
                        if (skin.sharedMesh.GetBlendShapeName(i).EndsWith("_Default", StringComparison.Ordinal))
                            skin.SetBlendShapeWeight(i, 100f);
                }
                OriginalVrmaCalibration.Populate(original, human);
                // Existing prefabs can have valid paths but centimetre-scaled meshes.
                // Compare a rigid segment so differences in standing pose do not matter.
                Vector3 Reference(HumanBodyBones id) => original.vrmaPose.Single(b => b.id == id).rootPosition;
                const HumanBodyBones thigh = HumanBodyBones.LeftUpperLeg, knee = HumanBodyBones.LeftLowerLeg;
                var importedLength = Vector3.Distance(rest[human.GetBoneTransform(thigh)], rest[human.GetBoneTransform(knee)]);
                var referenceLength = Vector3.Distance(Reference(thigh), Reference(knee));
                Debug.Log($"ORIGINAL_SCALE thigh={importedLength:F5} reference={referenceLength:F5}");
                if (!(referenceLength > 0 && Mathf.Abs(importedLength / referenceLength - 1) < 0.1f))
                    throw new InvalidDataException("FBX 与原始 Avatar 的大腿长度不匹配，请检查单位并重新运行 OriginalRigImport。");
                NativeCharacterBuilder.BindOriginalFace(root.AddComponent<KataruneCharacter>(), requirePupilMesh: false);

                var paths = new SortedSet<string>(StringComparer.Ordinal);
                var pairs = new List<OriginalAvatarBinding.Pair>();
                var bundles = new List<AssetBundleBuild>();

                AnimationClip LoadClip(string path, string label)
                {
                    var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                    if (!clip || clip.events.Length != 0 || AnimationUtility.GetObjectReferenceCurveBindings(clip).Length != 0)
                        throw new InvalidDataException("缺少或不支持动画 " + label + " (" + path + ")");
                    return clip;
                }

                var auxPrefix = $"{animationsDir}/Ani_{modelName}_";
                var bodyPrefix = $"{sharedBodyDir}/Ani_Avatar_{bodyFolder}_";
                var useInstalledBody = (bool?)cfg["useInstalledBody"] ?? true;
                original.bodyType = bodyType;
                AnimationClip Motion(string key)
                {
                    var suffix = NativeCharacterBuilder.BodyMotionSlots().Single(item => item.key == key).suffix;
                    var path = auxPrefix + "Replace_" + NativeCharacterBuilder.Replacement(suffix) + ".anim";
                    if (!File.Exists(path)) path = bodyPrefix + suffix + ".anim";
                    var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                    return clip ? clip : throw new InvalidDataException("Missing movement clip " + key);
                }
                original.runStart = ReadStartMotion(Motion("run-start"), Motion("run"));
                original.sprintStart = ReadStartMotion(Motion("sprint-start"), Motion("sprint"));

                foreach (var (key, suffix, _) in NativeCharacterBuilder.BodyMotionSlots())
                {
                    var seed = key is "idle" or "walk" or "run" or "sprint-start" or "sprint";
                    var mirrored = key is "walk" or "run" or "jump" or "land-run" or "land-sprint" or "jump-walk" or "jump-run" or "jump-sprint"
                        or "walk-rise" or "walk-descent" or "walk-uphill" or "walk-downhill"
                        or "run-rise" or "run-descent" or "run-uphill" or "run-downhill"
                        or "run-start" or "run-to-walk" or "walk-stop-left" or "run-stop-left"
                        or "sprint-start" or "sprint" or "sprint-to-run" or "sprint-stop-left";

                    // Replacement clips contain both body and auxiliary curves. Split by
                    // binding, keeping the original times and quaternion signs on both.
                    var replacement = auxPrefix + "Replace_" + NativeCharacterBuilder.Replacement(suffix);
                    if (File.Exists(replacement + ".anim"))
                    {
                        void AddReplacement(string action, string path)
                        {
                            var clip = LoadClip(path, action);
                            var body = AvatarHumanoidClipValidator.ExtractHumanoidBody(clip);
                            var bindings = AnimationUtility.GetCurveBindings(clip)
                                .Where(b => b.type == typeof(Transform) && original.skeleton.Find(b.path)).ToArray();
                            if (bindings.Length == 0) throw new InvalidDataException("Missing replacement tracks " + action);
                            paths.UnionWith(bindings.Select(b => b.path));
                            var duration = AnimationUtility.GetAnimationClipSettings(clip).stopTime;
                            var aux = Join(clip.name, new[] { clip }, new[] { duration }, bindings);
                            AssetDatabase.CreateAsset(body, $"{scratch}/{action}-replacement.anim");
                            AssetDatabase.CreateAsset(aux, $"{scratch}/{action}-secondary.anim");
                            pairs.Add(new OriginalAvatarBinding.Pair {
                                action = action, auxiliary = aux, replacement = body, period = duration
                            });
                        }
                        AddReplacement(key, replacement + ".anim");
                        var opposite = key is "walk-stop-left" or "run-stop-left" or "sprint-stop-left"
                            ? replacement[..^1] + "R.anim" : replacement + "+Mirror.anim";
                        if (mirrored && File.Exists(opposite)) AddReplacement(key + "+Mirror", opposite);
                    }
                    var auxPath = auxPrefix + suffix + ".anim";
                    var hasAux = !File.Exists(replacement + ".anim") && File.Exists(auxPath);
                    if (hasAux)
                    {
                        var aux = LoadClip(auxPath, suffix);
                        var rotations = AnimationUtility.GetCurveBindings(aux)
                            .Where(c => c.type == typeof(Transform) && c.propertyName == "m_LocalRotation.x")
                            .Select(c => c.path).ToArray();
                        if (rotations.Length > 0)
                        {
                            paths.UnionWith(rotations);
                            var period = AnimationUtility.GetAnimationClipSettings(aux).stopTime;
                            pairs.Add(new OriginalAvatarBinding.Pair { action = key, auxiliary = aux, period = period });
                        }
                    }

                    if (mirrored && hasAux)
                    {
                        var mirrorAuxPath = auxPrefix + suffix + "+Mirror.anim";
                        if (File.Exists(mirrorAuxPath))
                        {
                            var auxMirror = LoadClip(mirrorAuxPath, suffix + "+Mirror");
                            var mirrorPaths = AnimationUtility.GetCurveBindings(auxMirror)
                                .Where(c => c.type == typeof(Transform) && c.propertyName == "m_LocalRotation.x")
                                .Select(c => c.path).ToArray();
                            if (mirrorPaths.Length > 0)
                            {
                                paths.UnionWith(mirrorPaths);
                                var period = AnimationUtility.GetAnimationClipSettings(auxMirror).stopTime;
                                pairs.Add(new OriginalAvatarBinding.Pair { action = key + "+Mirror", auxiliary = auxMirror, period = period });
                            }
                        }
                    }
                    if (useInstalledBody) continue;
                    if (!seed && !mirrored && !(bodyType == "loli" && key == "fall-loop")) continue;

                    var bodyPath = bodyPrefix + suffix + ".anim";
                    var library = ScriptableObject.CreateInstance<AvatarMotionLibrary>();
                    library.Configure(null, new[] { new AvatarActionDefinition(key, key, LoadClip(bodyPath, bodyFolder + "/" + suffix)) }, true);
                    library.StampPack(key);
                    AvatarMotionPacks.ValidatePackageClip(library);
                    var file = $"{scratch}/{key}.asset";
                    AssetDatabase.CreateAsset(library, file);
                    var bundle = SourceTrackBuilder.Bundle(bodyType + "/" + key + ".bundle", file, null);

                    if (mirrored)
                    {
                        var mirrorBodyPath = bodyPrefix + suffix + "+Mirror.anim";
                        var bodyMirror = LoadClip(mirrorBodyPath, bodyFolder + "/" + suffix + "+Mirror");
                        AvatarMotionPacks.ValidateMirror(library.Definitions[0].Clip, bodyMirror);
                        bundle.assetNames = new[] { file, mirrorBodyPath };
                        bundle.addressableNames = new[] { AvatarMotionPacks.LibraryAssetName, AvatarMotionPacks.MirrorAssetName };
                    }
                    bundles.Add(bundle);
                }

                var copies = new List<(string source, string name)>();
                var actions = cfg["actions"] as JArray ?? new JArray();
                var keys = new HashSet<string>();
                foreach (var action in actions)
                {
                    var key = (string)action["key"];
                    if (!AvatarCapabilityDeclaration.ValidKey(key) || !keys.Add(key) ||
                        action["sections"] is not JArray sections || sections.Count == 0 ||
                        sections.Any(s => !System.Text.RegularExpressions.Regex.IsMatch((string)s ?? "", @"\A[a-zA-Z0-9_+-]+\z")))
                        throw new InvalidDataException("专属动作标识或分段无效。");
                }
                AddSignatures(original, auxPrefix, scratch, guid, paths, pairs, bundles, copies, actions.Select(item => (
                    key: (string)item["key"], sections: item["sections"].Values<string>().ToArray())));

                original.paths = paths.ToArray();
                original.pairs = pairs.ToArray();
                root.SetActive(false);
                CharacterPrefab.Validate(root);
                var path = scratch + "/Character.prefab";
                if (!PrefabUtility.SaveAsPrefabAsset(root, path)) throw new IOException("无法保存原始角色");

                var modelBundle = $"{id}-{guid}.prefab.bundle";
                bundles.Add(new AssetBundleBuild {
                    assetBundleName = modelBundle, assetNames = new[] { path },
                    addressableNames = new[] { CharacterPrefab.Address }
                });
                AssetDatabase.SaveAssets();
                if (!BuildPipeline.BuildAssetBundles(output, bundles.ToArray(),
                    BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode,
                    BuildTarget.StandaloneWindows64)) throw new IOException("无法构建原始资源包");

                var finalModel = id + ".prefab.bundle";
                copies.Add((modelBundle, finalModel));
                foreach (var (built, name) in copies)
                    File.Copy(Path.Combine(output, built), Path.Combine(output, name), true);
                CharacterPrefabBuilder.WriteModelInfo(output, finalModel, root);
                Debug.Log($"ORIGINAL_READY id={id} bones={bones.Count} paths={paths.Count} pairs={pairs.Count} actions={actions.Count}");
            }
            finally
            {
                Object.DestroyImmediate(root);
                if (AssetDatabase.AssetPathToGUID(scratch) == guid) AssetDatabase.DeleteAsset(scratch);
            }
        }
    }
}
