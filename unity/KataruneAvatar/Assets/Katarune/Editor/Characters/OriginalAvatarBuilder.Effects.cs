using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UniHumanoid;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Editor
{
    public static partial class OriginalAvatarBuilder
    {
        private static void BuildEffects(GameObject root, OriginalAvatarBinding original, Humanoid human,
            JArray specs, string scratch, List<PrefabMaterialTracks.Segment> materialSegments, JArray sourceGaps)
        {
            if (specs == null || specs.Count == 0) return;
            var entries = new List<PrefabEffects.Entry>();
            int effectIndex = 0;

            foreach (var token in specs)
            {
                if (token is not JObject spec) throw new InvalidDataException("特效配置项无效。");
                effectIndex++;
                var effectScratch = $"{scratch}/Effect_{effectIndex}";
                AssetDatabase.CreateFolder(scratch, "Effect_" + effectIndex);

                JObject doc;
                string baseDir = null;
                var jsonPath = (string)spec["effectJson"];
                if (!string.IsNullOrWhiteSpace(jsonPath))
                {
                    var fullPath = jsonPath.StartsWith("Assets/", StringComparison.Ordinal)
                        ? Path.GetFullPath(jsonPath)
                        : jsonPath;
                    if (!File.Exists(fullPath))
                        throw new FileNotFoundException("找不到特效描述文件：" + fullPath);
                    baseDir = Path.GetDirectoryName(fullPath);
                    doc = JObject.Parse(File.ReadAllText(fullPath));
                }
                else
                {
                    doc = spec;
                }

                var effectName = (string)spec["name"] ?? (string)doc["name"] ?? ("Effect_" + effectIndex);
                var toonSource = (string)spec["toonSource"];
                if (string.IsNullOrWhiteSpace(toonSource) && !string.IsNullOrWhiteSpace(baseDir))
                {
                    var rel = (string)doc["toonSource"] ?? "ToonSource";
                    var candidate = Path.IsPathRooted(rel) ? rel : Path.Combine(baseDir, rel);
                    if (Directory.Exists(candidate)) toonSource = candidate;
                }

                var nodes = doc["nodes"] as JArray;
                if (nodes == null || nodes.Count == 0)
                    throw new InvalidDataException("特效不包含任何节点：" + effectName);

                var materialNames = new HashSet<string>(StringComparer.Ordinal);
                CollectEffectMaterialNames(nodes, materialNames);
                GameObject model = null;
                string importedPath = null;
                Renderer[] modelRenderers = null;
                Dictionary<Renderer, string[]> layers = null;
                if ((string)spec["model"] is string modelPath)
                {
                    var path = ImportPropAsset(modelPath, effectScratch, "Effect.fbx", isModel: true);
                    importedPath = path;
                    var imported = AssetDatabase.LoadAssetAtPath<GameObject>(path)
                        ?? throw new InvalidDataException($"特效模型导入失败：{effectName}");
                    // Submesh restoration must not change the imported FBX. Parent the
                    // temporary copy to this build's private root for exception cleanup.
                    model = Object.Instantiate(imported, root.transform, false);
                    var skinned = spec["motionRoot"] != null || (bool?)spec["includeSkins"] == true;
                    modelRenderers = model.GetComponentsInChildren<Renderer>(true)
                        .Where(r => r is MeshRenderer || skinned && r is SkinnedMeshRenderer).ToArray();
                    if (spec["excludeRenderers"] is JArray excluded)
                    {
                        foreach (var name in excluded.Values<string>())
                            if (modelRenderers.Count(r => r.name == name) != 1)
                                throw new InvalidDataException($"特效排除项无法唯一匹配：{effectName}/{name}");
                        modelRenderers = modelRenderers.Where(r => !excluded.Values<string>().Contains(r.name)).ToArray();
                    }
                    layers = ReadMaterialLayers(modelRenderers, toonSource, effectScratch);
                    materialNames.UnionWith(layers.Values.SelectMany(names => names));
                    foreach (var renderer in modelRenderers)
                        foreach (var mat in renderer.sharedMaterials)
                            if (mat) materialNames.Add(mat.name);
                }
                var materials = new Dictionary<string, Material>(StringComparer.Ordinal);
                if (!string.IsNullOrWhiteSpace(toonSource) && Directory.Exists(toonSource) && materialNames.Count > 0)
                {
                    materials = NativeToonStudy.CreateMaterials(effectScratch, toonSource, materialNames,
                        expressionOverlays: null, allowEffectMaterials: true);
                }

                Material fallbackEffectMat = null;
                Material ResolveMaterial(string matName)
                {
                    if (!string.IsNullOrEmpty(matName) && materials.TryGetValue(matName, out var found))
                        return found;
                    if (!fallbackEffectMat)
                    {
                        var shader = Shader.Find(NativeToonStudy.EffectShader)
                            ?? throw new InvalidOperationException("缺少特效着色器：" + NativeToonStudy.EffectShader);
                        fallbackEffectMat = new Material(shader) { name = effectName + "_Fallback" };
                        AssetDatabase.CreateAsset(fallbackEffectMat, $"{effectScratch}/Fallback.mat");
                    }
                    return fallbackEffectMat;
                }

                var meshCache = new Dictionary<string, Mesh>(StringComparer.OrdinalIgnoreCase);
                Mesh ResolveMesh(string meshRef)
                {
                    if (string.IsNullOrWhiteSpace(meshRef)) return null;
                    if (meshCache.TryGetValue(meshRef, out var cached)) return cached;
                    var path = meshRef;
                    if (!path.StartsWith("Assets/", StringComparison.Ordinal) && !Path.IsPathRooted(path) && !string.IsNullOrWhiteSpace(baseDir))
                        path = Path.Combine(baseDir, path);
                    if (!path.StartsWith("Assets/", StringComparison.Ordinal) && !File.Exists(path))
                        return null;
                    var ext = Path.GetExtension(path);
                    if (string.IsNullOrEmpty(ext)) ext = ".fbx";
                    var meshData = Path.ChangeExtension(path, ".mesh.json");
                    if (ext == ".obj" && File.Exists(meshData))
                    {
                        var sourceMesh = ReadParticleMesh(meshData);
                        AssetDatabase.CreateAsset(sourceMesh, $"{effectScratch}/Mesh_{meshCache.Count + 1}.asset");
                        return meshCache[meshRef] = sourceMesh;
                    }
                    var imported = ImportPropAsset(path, effectScratch, $"Mesh_{meshCache.Count + 1}{ext}", isModel: true);
                    var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(imported)
                        ?? AssetDatabase.LoadAllAssetsAtPath(imported).OfType<Mesh>().FirstOrDefault();
                    if (mesh) meshCache[meshRef] = mesh;
                    return mesh;
                }

                var embeddedPath = (string)spec["embedded"];
                GameObject container;
                if (embeddedPath != null)
                {
                    int slash = embeddedPath.LastIndexOf('/');
                    var parent = slash < 0 ? original.skeleton : original.skeleton.Find(embeddedPath[..slash]);
                    if (!parent || nodes.Count != 1 || (string)nodes[0]["name"] != embeddedPath[(slash + 1)..])
                        throw new InvalidDataException("内嵌特效层级不匹配：" + embeddedPath);
                    // FBX keeps mesh geometry at its authored path but omits particle
                    // components. Restore only the missing nodes and components.
                    BuildEffectNodes(parent, nodes, ResolveMaterial, ResolveMesh, true);
                    container = original.skeleton.Find(embeddedPath).gameObject;
                }
                else
                {
                    container = new GameObject(effectName);
                    container.transform.SetParent(root.transform, false);
                    BuildEffectNodes(container.transform, nodes, ResolveMaterial, ResolveMesh);
                }

                // Scene exports carry a world placement above the animated hierarchy.
                if ((bool?)spec["resetRootPosition"] == true)
                    container.transform.GetChild(0).localPosition = Vector3.zero;
                if ((string)spec["meshPivotSpace"] == "XZ")
                    foreach (var renderer in container.GetComponentsInChildren<ParticleSystemRenderer>(true))
                        if (renderer.renderMode == ParticleSystemRenderMode.Mesh && renderer.pivot != Vector3.zero)
                            renderer.pivot = ProjectMeshPivot(renderer.pivot, renderer.mesh.bounds.size);
                if (model)
                {
                    // Rebind imported geometry to the original effect hierarchy. A particle
                    // attached to an animated bone must see the same pose as its skin.
                    var mapped = new List<Renderer>();
                    Transform Map(Transform source)
                    {
                        var path = AnimationUtility.CalculateTransformPath(source, model.transform);
                        return path.Length == 0 ? container.transform : container.transform.Find(path)
                            ?? throw new InvalidDataException($"特效模型节点缺失：{effectName}/{path}");
                    }
                    foreach (var renderer in modelRenderers)
                    {
                        var target = Map(renderer.transform).gameObject;
                        Renderer copy;
                        if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh)
                        {
                            var bound = target.AddComponent<SkinnedMeshRenderer>();
                            bound.sharedMesh = skin.sharedMesh;
                            bound.bones = skin.bones.Select(Map).ToArray();
                            bound.rootBone = skin.rootBone ? Map(skin.rootBone) : null;
                            bound.localBounds = skin.localBounds;
                            bound.updateWhenOffscreen = true;
                            copy = bound;
                        }
                        else if (renderer.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh)
                        {
                            target.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                            copy = target.AddComponent<MeshRenderer>();
                        }
                        else throw new InvalidDataException($"特效网格缺失：{effectName}/{renderer.name}");
                        if (spec["disabledRenderers"] is JArray disabled && disabled.Values<string>().Contains(renderer.name))
                            copy.enabled = false;
                        copy.sharedMaterials = renderer.sharedMaterials
                            .Select(m => m && materials.TryGetValue(m.name, out var mat) ? mat :
                                throw new InvalidDataException($"特效网格材质缺失：{effectName}/{renderer.name}"))
                            .Concat(MaterialLayers(renderer, layers, materials)).ToArray();
                        mapped.Add(copy);
                    }
                    RestoreFbxAttributes(mapped, importedPath, effectScratch);
                    Object.DestroyImmediate(model);
                    foreach (var skin in mapped.OfType<SkinnedMeshRenderer>())
                        if (File.Exists(Path.Combine(toonSource, skin.sharedMesh.name + ".uvmap.bin")))
                            RestoreDetailUV(skin, toonSource, effectScratch, skin.sharedMesh.name);
                }

                var attachBone = (string)spec["attachBone"] ?? (string)doc["attachBone"];
                Transform attachTarget = null;
                if (!string.IsNullOrWhiteSpace(attachBone))
                {
                    attachTarget = original.skeleton.Find(attachBone)
                        ?? throw new InvalidDataException($"特效 {effectName} 找不到挂点骨骼：{attachBone}");
                }

                var followStr = (string)spec["followMode"] ?? (string)doc["followMode"] ?? "FollowAll";
                if (!Enum.TryParse<PrefabEffects.FollowMode>(followStr, true, out var followMode))
                    throw new InvalidDataException($"特效 {effectName} 不支持的跟随模式：{followStr}");

                var segments = new List<PrefabEffects.Segment>();
                AnimationClip previousClip = null;
                Transform previousRoot = null;
                AnimationClip previousMotion = null;
                Transform motionRoot = null;
                if ((string)spec["motionRoot"] is string motionPathInEffect)
                {
                    if (importedPath == null || nodes.Count != 1)
                        throw new InvalidDataException($"特效骨骼动画需要模型和唯一根节点：{effectName}");
                    motionRoot = container.transform.GetChild(0).Find(motionPathInEffect)
                        ?? throw new InvalidDataException($"特效骨骼根节点缺失：{effectName}/{motionPathInEffect}");
                }
                if (spec["segments"] is JArray segArray)
                {
                    var layerArray = spec["layers"] as JArray ?? new JArray();
                    foreach (var segToken in segArray.Concat(layerArray))
                    {
                        if (segToken is not JObject seg) throw new InvalidDataException("特效片段配置无效：" + effectName);
                        var action = (string)seg["action"] ?? throw new InvalidDataException("特效片段缺少 action：" + effectName);
                        var start = (float?)seg["start"] ?? 0f;
                        var emitDuration = (float?)seg["emitDuration"] ?? (float?)seg["duration"] ?? 1f;
                        var fadeOutMax = (float?)seg["fadeOutMaxSeconds"] ?? 3f;
                        var replayOnLoop = (bool?)seg["replayOnLoop"] ?? true;
                        var segment = new PrefabEffects.Segment
                        {
                            action = action,
                            start = start,
                            emitDuration = emitDuration,
                            fadeOutMaxSeconds = fadeOutMax,
                            continueParticles = (bool?)seg["continueParticles"] ?? false,
                            onExit = (bool?)seg["onExit"] ?? false,
                            period = (float?)seg["period"] ?? 0f,
                            choiceGroup = (int?)seg["choiceGroup"] ?? 0,
                            choiceStart = (float?)seg["choiceStart"] ?? 0,
                            choiceEnd = (float?)seg["choiceEnd"] ?? 0,
                            optionKey = (string)seg["optionKey"],
                            optionValue = (string)seg["optionValue"],
                            replayOnLoop = replayOnLoop
                        };
                        var blend = (float?)seg["transformBlendInSeconds"] ?? 0f;
                        if (blend != 0f && (!(blend > 0 && blend <= emitDuration) || !previousClip ||
                            !segment.continueParticles || segments[^1].action != action ||
                            Mathf.Abs(segments[^1].start + segments[^1].emitDuration - start) > .0001f ||
                            seg["clip"] == null))
                            throw new InvalidDataException($"特效变换过渡需要连续的同动作片段：{effectName}");
                        if ((string)seg["clip"] is string clipPath)
                        {
                            var asset = ImportPropAsset(clipPath, effectScratch, $"FX_{segments.Count}.anim", isModel: false);
                            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(asset)
                                ?? throw new InvalidDataException($"无法加载特效动画：{clipPath}");
                            if (nodes.Count != 1) throw new InvalidDataException($"特效动画需要唯一根节点：{effectName}");
                            var clipRoot = container.transform.GetChild(0);
                            if ((string)seg["clipRoot"] is string relative)
                            {
                                clipRoot = clipRoot.Find(relative);
                                if (!clipRoot) throw new InvalidDataException($"特效动画挂点缺失：{effectName}/{relative}");
                            }
                            if (blend > 0f && previousRoot != clipRoot)
                                throw new InvalidDataException($"特效变换过渡的动画根节点不一致：{effectName}");
                            bool exactOwner = segToken.Parent == layerArray;
                            var gaps = new JArray();
                            bool verified = sourceGaps != null && exactOwner && baseDir != null && !model && embeddedPath == null &&
                                VerifiedParticleTree(doc, container.transform.GetChild(0), clipRoot, clip);
                            BakeEffectTracks(clipRoot, clip, segment, blend > 0f ? previousClip : null,
                                blend > 0f ? segments[^1].emitDuration : 0f, blend, exactOwner,
                                verified ? (path, channel) => gaps.Add(new JObject {
                                    ["path"] = path, ["channel"] = channel }) : null);
                            if (gaps.Count != 0)
                                sourceGaps.Add(new JObject {
                                    ["effect"] = effectName, ["owner"] = (string)seg["clipRoot"] ?? "",
                                    ["clip"] = clip.name, ["source"] = doc["source"]["pathID"],
                                    ["unbound"] = gaps, ["boundSwitches"] = new JArray(segment.activations
                                        .Select(a => AnimationUtility.CalculateTransformPath(a.target.transform, clipRoot)))
                                });
                            if (!string.IsNullOrEmpty(segment.optionKey) && (segToken.Parent != layerArray ||
                                segment.activations.Length == 0 || segment.transforms.Length + segment.emissions.Length +
                                segment.scalars.Length != 0))
                                throw new InvalidDataException("选项动画需要完整的显隐层：" + clip.name);
                            previousClip = clip;
                            previousRoot = clipRoot;
                            if (materialSegments != null)
                            {
                                var tracks = ExtractClipMaterialTracks(clipRoot.gameObject, clip);
                                if (tracks.Count > 0 && !string.IsNullOrEmpty(segment.optionKey))
                                    throw new InvalidDataException("选项显隐层含有额外材质动画：" + clip.name);
                                if (tracks.Count > 0)
                                    materialSegments.Add(new PrefabMaterialTracks.Segment
                                    {
                                        action = action, start = start, duration = emitDuration, period = segment.period, tracks = tracks.ToArray()
                                    });
                            }
                        }
                        else previousClip = null;
                        // A second Animator on a child can drive the skinned mesh while
                        // the effect clip keys its materials and surrounding particles.
                        if ((string)seg["motionClip"] is string motionPath)
                        {
                            if (!motionRoot)
                                throw new InvalidDataException($"特效骨骼动画缺少 motionRoot：{effectName}");
                            var asset = ImportPropAsset(motionPath, effectScratch, $"Motion_{segments.Count}.anim", isModel: false);
                            var motion = AssetDatabase.LoadAssetAtPath<AnimationClip>(asset)
                                ?? throw new InvalidDataException($"特效骨骼动画加载失败：{motionPath}");
                            var transition = (float?)seg["motionBlendInSeconds"] ?? 0f;
                            if (transition != 0f && (!(transition > 0 && transition <= emitDuration) || !previousMotion ||
                                !segment.continueParticles || segments[^1].action != action ||
                                Mathf.Abs(segments[^1].start + segments[^1].emitDuration - start) > .0001f))
                                throw new InvalidDataException($"特效骨骼过渡需要连续的同动作片段：{effectName}");
                            if (segment.transforms.Length == 0) segment.sampleRate = 60f;
                            var bones = BakePropBoneTracks(motionRoot.gameObject, motionRoot, motion, emitDuration,
                                segment.sampleRate, transitionFrom: transition > 0 ? previousMotion : null,
                                exitTime: transition > 0 ? segments[^1].emitDuration : 0f, blendSeconds: transition);
                            segment.transforms = segment.transforms.Concat(bones).ToArray();
                            previousMotion = motion;
                            Debug.Log($"ORIGINAL_EFFECT_MOTION effect={effectName} clip={motion.name} bones={bones.Length}");
                        }
                        else previousMotion = null;
                        segments.Add(segment);

                        if (materialSegments != null && seg["materialTracks"] is JArray mtArray)
                        {
                            var tracks = ParseMaterialTrackSpecs(container.transform, mtArray);
                            if (tracks.Count > 0)
                            {
                                materialSegments.Add(new PrefabMaterialTracks.Segment
                                {
                                    action = action,
                                    start = start,
                                    duration = emitDuration + fadeOutMax,
                                    tracks = tracks.ToArray()
                                });
                            }
                        }
                    }
                }

                container.SetActive(false);
                int lifecycleCount = (spec["segments"] as JArray)?.Count ?? 0;
                entries.Add(new PrefabEffects.Entry
                {
                    name = effectName,
                    root = container,
                    embedded = embeddedPath != null,
                    attachTarget = attachTarget,
                    followMode = followMode,
                    localPosition = ReadVec3(spec["localPosition"], Vector3.zero),
                    localRotation = ReadQuat(spec["localRotation"], Quaternion.identity),
                    localScale = ReadVec3(spec["localScale"], Vector3.one),
                    segments = segments.Take(lifecycleCount).ToArray(),
                    layers = segments.Skip(lifecycleCount).ToArray()
                });
                Debug.Log($"ORIGINAL_EFFECT name={effectName} particles={container.GetComponentsInChildren<ParticleSystem>(true).Length} trails={container.GetComponentsInChildren<TrailRenderer>(true).Length} segments={segments.Count} follow={followMode}");
            }

            var effects = root.AddComponent<PrefabEffects>();
            effects.entries = entries.ToArray();
            effects.Validate(human.Hips);
        }

        // Some planar effects store an unscaled XZ-plane offset. Unity scales a
        // mesh pivot by its bounds in the rendered XY plane, before rotation.
        internal static Vector3 ProjectMeshPivot(Vector3 offset, Vector3 size)
        {
            if (offset.y != 0 || !(size.x > 0 && size.y > 0))
                throw new InvalidDataException("平面网格轴心与网格范围不匹配。");
            return new Vector3(offset.x / size.x, -offset.z / size.y, 0f);
        }

        // Only classify unresolved paths when the unique source and the built particle hierarchy
        // agree. A missing imported node, a hash still resolvable here or an active missing switch
        // must remain a build warning.
        private static bool VerifiedParticleTree(JObject doc, Transform tree, Transform owner, AnimationClip clip)
        {
            if (doc["source"] is not JObject source || source["candidates"] is not JArray variants ||
                variants.Count != 1 || variants[0] is not JObject candidate ||
                (string)candidate["cab"] != (string)source["cab"] ||
                (string)candidate["pathID"] != (string)source["pathID"] ||
                (int?)candidate["meshRenderers"] != 0 || (int?)candidate["particleSystems"] is not int particles ||
                particles <= 0 || (int?)doc["summary"]?["particleSystemsExact"] != particles ||
                (int?)doc["summary"]?["particleRenderersExact"] != particles) return false;

            int count = 0, systems = 0;
            bool Matches(JToken node, Transform actual)
            {
                var children = node["children"] as JArray;
                if ((string)node["name"] != actual.name || (children?.Count ?? 0) != actual.childCount) return false;
                count++;
                bool particle = node["particleSystem"] is JObject;
                if (particle != actual.TryGetComponent<ParticleSystem>(out _) ||
                    particle != actual.TryGetComponent<ParticleSystemRenderer>(out _)) return false;
                if (particle) systems++;
                for (int i = 0; i < actual.childCount; i++)
                    if (!Matches(children[i], actual.GetChild(i))) return false;
                return true;
            }
            if (!Matches(doc["nodes"][0], tree) || count != (int?)source["nodeCount"] ||
                count != (int?)candidate["nodeCount"] || systems != particles) return false;

            var hashes = owner.GetComponentsInChildren<Transform>(true).Select(t =>
                unchecked((uint)Animator.StringToHash(AnimationUtility.CalculateTransformPath(t, owner)))).ToHashSet();
            bool bound = false, inactive = false;
            foreach (var b in AnimationUtility.GetCurveBindings(clip))
            {
                if (b.path.StartsWith("path_", StringComparison.Ordinal) &&
                    uint.TryParse(b.path.Substring(5), out var id) && hashes.Contains(id)) return false;
                if (b.type != typeof(GameObject) || b.propertyName != "m_IsActive") continue;
                if (b.path.Length == 0 || owner.Find(b.path)) { bound = true; continue; }
                var curve = AnimationUtility.GetEditorCurve(clip, b);
                if (curve.length == 0 || curve.keys.Any(k => k.value != 0)) return false;
                inactive = true;
            }
            return bound && inactive;
        }

        internal static void BakeEffectTracks(Transform root, AnimationClip clip, PrefabEffects.Segment segment,
            AnimationClip previousClip = null, float exitTime = 0f, float blendSeconds = 0f, bool exactOwner = false,
            Action<string, string> recordGap = null)
        {
            void Missing(EditorCurveBinding binding, string channel, string warning)
            {
                if (recordGap != null && binding.path.StartsWith("path_", StringComparison.Ordinal) &&
                    uint.TryParse(binding.path.Substring(5), out _) && !root.Find(binding.path))
                    recordGap(binding.path, channel);
                else Debug.LogWarning(warning);
            }
            // Sample only transform curves. In particular, sampling m_IsActive while
            // baking would leave whole branches in their last-frame state.
            var motion = new AnimationClip { name = clip.name, frameRate = clip.frameRate };
            var outgoing = previousClip ? new AnimationClip { name = previousClip.name, frameRate = previousClip.frameRate } : null;
            var switches = new List<PrefabEffects.Activation>();
            var emissions = new List<PrefabEffects.EmissionTrack>();
            var scalars = new List<PrefabEffects.ScalarTrack>();
            int unicodeSlopes = 0;
            var unbound = new HashSet<string>(StringComparer.Ordinal);
            string hashedEnabled = $"typetree_{unchecked((uint)Animator.StringToHash("m_Enabled"))}";
            const string rate = "EmissionModule.rateOverTime.scalar";
            string hashedRate = $"ParticleSystem_{unchecked((uint)Animator.StringToHash(rate))}";
            try
            {
                foreach (var binding in AnimationUtility.GetCurveBindings(clip))
                {
                    if (binding.type == typeof(Transform))
                    {
                        // The source-token check covers the full clip, including DCC control
                        // bones omitted by the shipped prefab. Filter only after counting.
                        var curve = AnimationUtility.GetEditorCurve(clip, binding);
                        unicodeSlopes += DecodeSteppedTangents(curve);
                        // A controller shared between prefab variants can include transforms
                        // from another variant. Imported controllers have an exact owner.
                        // Never search a sibling tree or discard tracks that do resolve.
                        if (exactOwner && binding.path.Length > 0 && !root.Find(binding.path))
                        {
                            if (unbound.Add(binding.path))
                                Missing(binding, "transform", $"特效变换轨道没有对应节点：{clip.name}/{binding.path}");
                            continue;
                        }
                        AnimationUtility.SetEditorCurve(motion, binding, curve);
                        if (outgoing)
                        {
                            var from = AnimationUtility.GetEditorCurve(previousClip, binding);
                            if (from == null) throw new InvalidDataException($"特效过渡缺少起始变换：{previousClip.name}/{binding.path}/{binding.propertyName}");
                            DecodeSteppedTangents(from);
                            AnimationUtility.SetEditorCurve(outgoing, binding, from);
                        }
                    }
                    else if (binding.type == typeof(GameObject) && binding.propertyName == "m_IsActive" ||
                             typeof(Renderer).IsAssignableFrom(binding.type) &&
                             (binding.propertyName == "m_Enabled" || binding.propertyName == hashedEnabled))
                    {
                        var target = binding.path.Length == 0 ? root : root.Find(binding.path);
                        if (!target)
                        {
                            // Shared clips retain keys for objects removed from some variants.
                            // Never search another animator or attach a same-named sibling.
                            Missing(binding, "activation", $"特效显隐轨道没有对应节点：{clip.name}/{binding.path}");
                            continue;
                        }
                        Renderer renderer = null;
                        if (binding.type != typeof(GameObject))
                        {
                            // A shared clip may also address excluded lower-detail meshes.
                            renderer = target.GetComponent(binding.type) as Renderer;
                            if (!renderer) continue;
                        }
                        var curve = AnimationUtility.GetEditorCurve(clip, binding);
                        for (int i = 0; i < curve.length; i++)
                            AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Constant);
                        switches.Add(new PrefabEffects.Activation { target = target.gameObject, renderer = renderer, active = curve });
                    }
                    else if ((binding.type == typeof(ParticleSystemRenderer) &&
                              binding.propertyName is "m_Pivot.x" or "m_Pivot.y" or "m_Pivot.z") ||
                             (binding.type == typeof(Light) && binding.propertyName == "m_Intensity"))
                    {
                        var target = binding.path.Length == 0 ? root : root.Find(binding.path);
                        var component = target ? target.GetComponent(binding.type) : null;
                        if (!component)
                        {
                            Debug.LogWarning($"特效属性轨道没有对应组件：{clip.name}/{binding.path}/{binding.propertyName}");
                            continue;
                        }
                        var channel = binding.propertyName switch
                        {
                            "m_Pivot.x" => PrefabEffects.ScalarChannel.PivotX,
                            "m_Pivot.y" => PrefabEffects.ScalarChannel.PivotY,
                            "m_Pivot.z" => PrefabEffects.ScalarChannel.PivotZ,
                            _ => PrefabEffects.ScalarChannel.LightIntensity
                        };
                        scalars.Add(new PrefabEffects.ScalarTrack
                        {
                            target = component, channel = channel, curve = AnimationUtility.GetEditorCurve(clip, binding)
                        });
                    }
                    else if (binding.type == typeof(ParticleSystem) &&
                        (binding.propertyName == rate || binding.propertyName == hashedRate))
                    {
                        var target = binding.path.Length == 0 ? root : root.Find(binding.path);
                        // Shared clips can address an optional emitter missing from this variant.
                        if (!target || !target.TryGetComponent<ParticleSystem>(out var system))
                        {
                            Missing(binding, "emission", $"特效发射轨道没有对应粒子：{clip.name}/{binding.path}");
                            continue;
                        }
                        emissions.Add(new PrefabEffects.EmissionTrack
                        {
                            target = system, rate = AnimationUtility.GetEditorCurve(clip, binding)
                        });
                    }
                }
                if (unicodeSlopes > 0)
                {
                    // Unity reads a Unicode infinity in text .anim files as NaN. Only
                    // recover verified positive infinity tokens in the sampling copy.
                    var path = AssetDatabase.GetAssetPath(clip);
                    if (!File.Exists(path) || File.ReadLines(path)
                        .Where(line => line.TrimStart().StartsWith("inSlope:", StringComparison.Ordinal) &&
                                       !line.Contains("-∞"))
                        .Sum(line => line.Count(c => c == '∞')) != unicodeSlopes)
                        throw new InvalidDataException($"特效动画有未识别的无效切线：{clip.name}");
                    Debug.Log($"ORIGINAL_STEPPED_TANGENTS clip={clip.name} count={unicodeSlopes}");
                }
                // Material-only or activation-only layers have no pose to interpolate.
                if (!motion.empty)
                {
                    // Align the blend endpoint with a sample even if it lasts less than one 60 Hz frame.
                    segment.sampleRate = outgoing ? Mathf.Ceil(blendSeconds * 60f) / blendSeconds : 60f;
                    segment.transforms = BakePropBoneTracks(root.gameObject, root, motion, segment.emitDuration,
                        segment.sampleRate, transitionFrom: outgoing, exitTime: exitTime, blendSeconds: blendSeconds);
                    foreach (var track in segment.transforms)
                    {
                        if (track.positions.Any(p => !float.IsFinite(p.sqrMagnitude)) ||
                            track.scales.Any(v => !float.IsFinite(v.sqrMagnitude)))
                            throw new InvalidDataException($"特效变换采样溢出：{clip.name}/{track.target.name}");
                    }
                }
                segment.activations = switches.ToArray();
                segment.emissions = emissions.ToArray();
                segment.scalars = scalars.ToArray();
                Debug.Log($"ORIGINAL_EFFECT_TRACKS clip={clip.name} transforms={segment.transforms.Length} switches={switches.Count} emissions={emissions.Count} scalars={scalars.Count}");
            }
            finally
            {
                Object.DestroyImmediate(motion);
                if (outgoing) Object.DestroyImmediate(outgoing);
            }
        }

        internal static int DecodeSteppedTangents(AnimationCurve curve)
        {
            var keys = curve.keys;
            int count = 0;
            for (int i = 0; i < keys.Length; i++)
            {
                if (!float.IsNaN(keys[i].inTangent)) continue;
                keys[i].inTangent = float.PositiveInfinity;
                count++;
            }
            if (count > 0) curve.keys = keys;
            return count;
        }

        internal static GameObject BuildEffectTreeFromJson(Transform parent, string effectJson,
            Func<string, Material> resolveMaterial, Func<string, Mesh> resolveMesh = null)
        {
            var doc = JObject.Parse(effectJson);
            var container = new GameObject((string)doc["name"] ?? "Effect");
            container.transform.SetParent(parent, false);
            if (doc["nodes"] is JArray nodes)
                BuildEffectNodes(container.transform, nodes, resolveMaterial, resolveMesh ?? (_ => null));
            return container;
        }

        private static void CollectEffectMaterialNames(JArray nodes, HashSet<string> names)
        {
            foreach (var token in nodes)
            {
                if (token is not JObject node) continue;
                void AddArray(JToken arr)
                {
                    if (arr is not JArray a) return;
                    foreach (var m in a)
                        if (m.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)m))
                            names.Add((string)m);
                }
                if (node["particleRenderer"] is JObject pr)
                {
                    AddArray(pr["materials"]);
                    var trail = (string)pr["trailMaterial"];
                    if (!string.IsNullOrWhiteSpace(trail)) names.Add(trail);
                }
                if (node["trailRenderer"] is JObject tr) AddArray(tr["materials"]);
                if (node["lineRenderer"] is JObject lr) AddArray(lr["materials"]);
                if (node["children"] is JArray children) CollectEffectMaterialNames(children, names);
            }
        }

        private static void BuildEffectNodes(Transform parent, JArray nodes,
            Func<string, Material> resolveMaterial, Func<string, Mesh> resolveMesh, bool reuse = false)
        {
            // Component references can point forward and siblings can have identical names.
            // Keep the lookup local to this instance, including when a prop recurs in another action.
            var components = new Dictionary<string, Component>(StringComparer.Ordinal);
            var links = new List<(ParticleSystem System, JObject Data)>();
            foreach (var node in nodes.OfType<JObject>())
                BuildEffectNode(parent, node, resolveMaterial, resolveMesh, components, links, reuse);

            T Resolve<T>(JObject reference) where T : Component
            {
                string id = (string)reference["target"];
                if (id != null && components.TryGetValue(id, out var target) && target is T result)
                    return result;
                throw new InvalidDataException($"特效 {parent.name} 找不到 {typeof(T).Name} 组件 {id}。");
            }

            foreach (var (ps, data) in links)
            {
                if (data["subEmitters"] is JObject sub && (bool?)sub["enabled"] == true)
                {
                    if (sub["systems"] is not JArray systems || systems.Count == 0)
                        throw new InvalidDataException($"子发射器列表为空：{ps.name}");
                    var module = ps.subEmitters;
                    module.enabled = true;
                    foreach (JObject item in systems)
                    {
                        var child = Resolve<ParticleSystem>(item);
                        if (child == ps || !child.transform.IsChildOf(ps.transform))
                            throw new InvalidDataException($"子发射器不是下级节点：{ps.name}/{child.name}");
                        module.AddSubEmitter(child, (ParticleSystemSubEmitterType)(int)item["type"],
                            (ParticleSystemSubEmitterProperties)(int)item["properties"]);
                    }
                }
                if (data["lights"] is JObject light && (bool?)light["enabled"] == true)
                {
                    var module = ps.lights;
                    module.light = Resolve<Light>(light);
                    module.ratio = (float)light["ratio"];
                    module.useRandomDistribution = (bool)light["randomDistribution"];
                    module.useParticleColor = (bool)light["useParticleColor"];
                    module.sizeAffectsRange = (bool)light["sizeAffectsRange"];
                    module.alphaAffectsIntensity = (bool)light["alphaAffectsIntensity"];
                    module.range = ReadMinMaxCurve(light["range"], 1f);
                    module.intensity = ReadMinMaxCurve(light["intensity"], 1f);
                    module.maxLights = (int)light["maxLights"];
                    module.enabled = true;
                }
            }
        }

        private static void BuildEffectNode(Transform parent, JObject node,
            Func<string, Material> resolveMaterial, Func<string, Mesh> resolveMesh,
            Dictionary<string, Component> components, List<(ParticleSystem System, JObject Data)> links, bool reuse)
        {
            var name = (string)node["name"] ?? "Node";
            var existing = reuse ? parent.Cast<Transform>().SingleOrDefault(t => t.name == name) : null;
            var go = existing ? existing.gameObject : new GameObject(name);
            if (!existing) go.transform.SetParent(parent, false);
            go.transform.localPosition = ReadVec3(node["position"], Vector3.zero);
            go.transform.localRotation = ReadQuat(node["rotation"], Quaternion.identity);
            go.transform.localScale = ReadVec3(node["scale"], Vector3.one);

            if (node["particleSystem"] is JObject psObj)
            {
                var ps = go.AddComponent<ParticleSystem>();
                ConfigureParticleSystem(ps, psObj, resolveMesh);
                if ((string)psObj["componentId"] is string id) components.Add(id, ps);
                if (psObj["subEmitters"] is JObject || psObj["lights"] is JObject) links.Add((ps, psObj));
                var psr = go.GetComponent<ParticleSystemRenderer>();
                ConfigureParticleRenderer(psr, node["particleRenderer"] as JObject, ps.trails.enabled, resolveMaterial, resolveMesh);
            }

            if (node["trailRenderer"] is JObject trObj)
            {
                var tr = go.AddComponent<TrailRenderer>();
                tr.enabled = (bool?)trObj["enabled"] ?? true;
                tr.time = Mathf.Max(0.01f, (float?)trObj["time"] ?? 0.5f);
                tr.minVertexDistance = Mathf.Max(0.001f, (float?)trObj["minVertexDistance"] ?? 0.1f);
                tr.autodestruct = (bool?)trObj["autodestruct"] ?? false;
                tr.emitting = false;
                if (trObj["parameters"] is JObject lp)
                {
                    ApplyTrailLineParameters(lp, out var wm, out var wc, out var cg, out var corner, out var cap, out var align, out var texMode, out var genLight);
                    tr.widthMultiplier = wm;
                    if (wc != null) tr.widthCurve = wc;
                    if (cg != null) tr.colorGradient = cg;
                    tr.numCornerVertices = corner;
                    tr.numCapVertices = cap;
                    tr.alignment = (LineAlignment)align;
                    tr.textureMode = (LineTextureMode)texMode;
                    tr.generateLightingData = genLight;
                }
                else
                {
                    tr.startWidth = Mathf.Max(0f, (float?)trObj["startWidth"] ?? 0.2f);
                    tr.endWidth = Mathf.Max(0f, (float?)trObj["endWidth"] ?? 0f);
                    if (trObj["colorGradient"] is JObject gradObj)
                        tr.colorGradient = ReadGradient(gradObj);
                }
                var mats = ReadMaterialList(trObj["materials"], resolveMaterial);
                tr.sharedMaterials = mats.Length > 0 ? mats : new[] { resolveMaterial(null) };
            }

            if (node["lineRenderer"] is JObject lrObj)
            {
                var lr = go.AddComponent<LineRenderer>();
                lr.enabled = (bool?)lrObj["enabled"] ?? true;
                lr.useWorldSpace = (bool?)lrObj["useWorldSpace"] ?? false;
                lr.loop = (bool?)lrObj["loop"] ?? false;
                if (lrObj["parameters"] is JObject lp)
                {
                    ApplyTrailLineParameters(lp, out var wm, out var wc, out var cg, out var corner, out var cap, out var align, out var texMode, out var genLight);
                    lr.widthMultiplier = wm;
                    if (wc != null) lr.widthCurve = wc;
                    if (cg != null) lr.colorGradient = cg;
                    lr.numCornerVertices = corner;
                    lr.numCapVertices = cap;
                    lr.alignment = (LineAlignment)align;
                    lr.textureMode = (LineTextureMode)texMode;
                    lr.generateLightingData = genLight;
                }
                else
                {
                    lr.startWidth = Mathf.Max(0f, (float?)lrObj["startWidth"] ?? 0.1f);
                    lr.endWidth = Mathf.Max(0f, (float?)lrObj["endWidth"] ?? 0.1f);
                    if (lrObj["colorGradient"] is JObject gradObj)
                        lr.colorGradient = ReadGradient(gradObj);
                }
                if (lrObj["positions"] is JArray posArr)
                {
                    lr.positionCount = posArr.Count;
                    for (int i = 0; i < posArr.Count; i++)
                        lr.SetPosition(i, ReadVec3(posArr[i], Vector3.zero));
                }
                var mats = ReadMaterialList(lrObj["materials"], resolveMaterial);
                lr.sharedMaterials = mats.Length > 0 ? mats : new[] { resolveMaterial(null) };
            }

            if (node["light"] is JObject lightObj)
            {
                var light = go.AddComponent<Light>();
                if ((string)lightObj["componentId"] is string id) components.Add(id, light);
                light.type = (LightType)((int?)lightObj["type"] ?? (int)LightType.Point);
                light.color = ReadColor(lightObj["color"], Color.white);
                light.intensity = Mathf.Max(0f, (float?)lightObj["intensity"] ?? 1f);
                light.range = Mathf.Max(0.01f, (float?)lightObj["range"] ?? 5f);
                if (lightObj["spotAngle"] != null) light.spotAngle = Mathf.Clamp((float)lightObj["spotAngle"], 1f, 179f);
                light.enabled = false;
            }

            if (node["children"] is JArray children)
            {
                foreach (var childToken in children)
                    if (childToken is JObject childObj)
                        BuildEffectNode(go.transform, childObj, resolveMaterial, resolveMesh, components, links, reuse);
            }

            if ((bool?)node["active"] == false)
                go.SetActive(false);
        }

        private static void ApplyTrailLineParameters(JObject lp, out float widthMultiplier, out AnimationCurve widthCurve,
            out Gradient colorGradient, out int corner, out int cap, out int align, out int texMode, out bool genLight)
        {
            widthMultiplier = Mathf.Max(0f, (float?)lp["widthMultiplier"] ?? 1f);
            widthCurve = lp["widthCurve"] is JArray wc && wc.Count > 0 ? ReadCurve(wc) : null;
            colorGradient = lp["colorGradient"] is JObject cg ? ReadGradient(cg) : null;
            corner = Math.Max(0, (int?)lp["numCornerVertices"] ?? 0);
            cap = Math.Max(0, (int?)lp["numCapVertices"] ?? 0);
            align = (int?)lp["alignment"] ?? 0;
            texMode = (int?)lp["textureMode"] ?? 0;
            genLight = (bool?)lp["generateLightingData"] ?? false;
        }

        private static void ConfigureParticleMeshShape(ParticleSystem.ShapeModule sh, JObject shObj, string name)
        {
            if ((int?)shObj["placementMode"] is int placement)
            {
                if (Enum.IsDefined(typeof(ParticleSystemMeshShapeType), placement))
                    sh.meshShapeType = (ParticleSystemMeshShapeType)placement;
                else
                    Debug.LogWarning($"未识别的网格发射位置模式 {placement}，保留 Unity 默认值。{name}");
            }
            if (shObj["useMeshColors"] != null) sh.useMeshColors = (bool)shObj["useMeshColors"];
            if (shObj["useMeshMaterialIndex"] != null) sh.useMeshMaterialIndex = (bool)shObj["useMeshMaterialIndex"];
            if (shObj["meshMaterialIndex"] != null) sh.meshMaterialIndex = (int)shObj["meshMaterialIndex"];
            if (shObj["meshNormalOffset"] != null) sh.normalOffset = (float)shObj["meshNormalOffset"];
            if (shObj["meshSpawn"] is JObject spawn)
            {
                sh.meshSpawnMode = (ParticleSystemShapeMultiModeValue)(int)spawn["mode"];
                sh.meshSpawnSpread = (float)spawn["spread"];
                sh.meshSpawnSpeed = ReadMinMaxCurve(spawn["speed"], 1f);
            }
        }

        private static void ConfigureParticleSystem(ParticleSystem ps, JObject data, Func<string, Mesh> resolveMesh)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            if ((bool?)data["useRigidbodyForVelocity"] is bool useRigidbody)
                main.emitterVelocityMode = useRigidbody
                    ? ParticleSystemEmitterVelocityMode.Rigidbody : ParticleSystemEmitterVelocityMode.Transform;
            main.duration = Mathf.Max(0.01f, (float?)data["duration"] ?? 5f);
            main.loop = (bool?)data["loop"] ?? true;
            main.prewarm = (bool?)data["prewarm"] ?? false;
            if (data["stopAction"] != null) main.stopAction = (ParticleSystemStopAction)(int)data["stopAction"];
            if (data["useUnscaledTime"] != null) main.useUnscaledTime = (bool)data["useUnscaledTime"];
            if (data["autoRandomSeed"] != null) ps.useAutoRandomSeed = (bool)data["autoRandomSeed"];
            if (!ps.useAutoRandomSeed && data["randomSeed"] != null) ps.randomSeed = unchecked((uint)(int)data["randomSeed"]);
            if (data["startDelay"] != null) main.startDelay = ReadMinMaxCurve(data["startDelay"], 0f);
            main.startLifetime = ReadMinMaxCurve(data["startLifetime"], 2f);
            main.startSpeed = ReadMinMaxCurve(data["startSpeed"], 1f);

            var size3D = (bool?)data["startSize3D"] ?? false;
            main.startSize3D = size3D;
            if (size3D)
            {
                main.startSizeX = ReadMinMaxCurve(data["startSize"], 1f);
                main.startSizeY = ReadMinMaxCurve(data["startSizeY"], 1f);
                main.startSizeZ = ReadMinMaxCurve(data["startSizeZ"], 1f);
            }
            else
            {
                main.startSize = ReadMinMaxCurve(data["startSize"], 1f);
            }

            var rot3D = (bool?)data["startRotation3D"] ?? false;
            main.startRotation3D = rot3D;
            if (rot3D)
            {
                main.startRotationX = ReadMinMaxCurve(data["startRotationX"], 0f);
                main.startRotationY = ReadMinMaxCurve(data["startRotationY"], 0f);
                main.startRotationZ = ReadMinMaxCurve(data["startRotation"], 0f);
            }
            else if (data["startRotation"] != null)
            {
                main.startRotation = ReadMinMaxCurve(data["startRotation"], 0f);
            }
            if (data["randomizeRotationDirection"] != null)
                main.flipRotation = Mathf.Clamp01((float)data["randomizeRotationDirection"]);
            if (data["startColor"] != null) main.startColor = ReadMinMaxGradient(data["startColor"]);
            if (data["gravityModifier"] != null) main.gravityModifier = ReadMinMaxCurve(data["gravityModifier"], 0f);
            main.simulationSpace = (ParticleSystemSimulationSpace)((int?)data["simulationSpace"] ?? 0);
            main.simulationSpeed = Mathf.Max(0f, (float?)data["simulationSpeed"] ?? 1f);
            main.scalingMode = (ParticleSystemScalingMode)((int?)data["scalingMode"] ?? (int)ParticleSystemScalingMode.Hierarchy);
            if (data["maxParticles"] != null) main.maxParticles = Math.Max(0, (int)data["maxParticles"]);

            if (data["emission"] is JObject emObj)
            {
                var em = ps.emission;
                em.enabled = (bool?)emObj["enabled"] ?? true;
                if (emObj["rateOverTime"] != null) em.rateOverTime = ReadMinMaxCurve(emObj["rateOverTime"], 0f);
                if (emObj["rateOverDistance"] != null) em.rateOverDistance = ReadMinMaxCurve(emObj["rateOverDistance"], 0f);
                if (emObj["bursts"] is JArray bursts && bursts.Count > 0)
                {
                    var list = new ParticleSystem.Burst[bursts.Count];
                    for (int i = 0; i < bursts.Count; i++)
                    {
                        var b = bursts[i] as JObject;
                        var t = Mathf.Max(0f, (float?)b?["time"] ?? 0f);
                        var cycles = (int?)b?["cycleCount"] ?? 1;
                        var interval = Mathf.Max(0.01f, (float?)b?["repeatInterval"] ?? 0.01f);
                        if (b?["count"] != null)
                        {
                            var countCurve = ReadMinMaxCurve(b["count"], 1f);
                            list[i] = new ParticleSystem.Burst(t, countCurve, cycles, interval);
                        }
                        else
                        {
                            var minC = (short)((int?)b?["minCount"] ?? 1);
                            var maxC = (short)((int?)b?["maxCount"] ?? minC);
                            list[i] = new ParticleSystem.Burst(t, minC, maxC, cycles, interval);
                        }
                    }
                    em.SetBursts(list);
                }
            }

            if (data["shape"] is JObject shObj)
            {
                var sh = ps.shape;
                sh.enabled = (bool?)shObj["enabled"] ?? true;
                sh.shapeType = (ParticleSystemShapeType)((int?)shObj["shapeType"] ?? (int)ParticleSystemShapeType.Cone);
                if (shObj["angle"] != null) sh.angle = Mathf.Clamp((float)shObj["angle"], 0f, 90f);
                if (shObj["length"] != null) sh.length = Mathf.Max(0f, (float)shObj["length"]);
                if (shObj["boxThickness"] != null) sh.boxThickness = ReadVec3(shObj["boxThickness"], Vector3.zero);
                if (shObj["radiusThickness"] != null) sh.radiusThickness = Mathf.Clamp01((float)shObj["radiusThickness"]);
                if (shObj["donutRadius"] != null) sh.donutRadius = Mathf.Max(0f, (float)shObj["donutRadius"]);
                if (shObj["position"] != null) sh.position = ReadVec3(shObj["position"], Vector3.zero);
                if (shObj["rotation"] != null) sh.rotation = ReadVec3(shObj["rotation"], Vector3.zero);
                if (shObj["scale"] != null) sh.scale = ReadVec3(shObj["scale"], Vector3.one);
                if (shObj["alignToDirection"] != null) sh.alignToDirection = (bool)shObj["alignToDirection"];
                if (shObj["randomDirectionAmount"] != null) sh.randomDirectionAmount = Mathf.Clamp01((float)shObj["randomDirectionAmount"]);
                if (shObj["sphericalDirectionAmount"] != null) sh.sphericalDirectionAmount = Mathf.Clamp01((float)shObj["sphericalDirectionAmount"]);
                if (shObj["randomPositionAmount"] != null) sh.randomPositionAmount = Mathf.Max(0f, (float)shObj["randomPositionAmount"]);

                if (shObj["radius"] is JObject radObj)
                {
                    sh.radius = Mathf.Max(0f, (float?)radObj["value"] ?? 1f);
                    sh.radiusMode = (ParticleSystemShapeMultiModeValue)((int?)radObj["mode"] ?? 0);
                    sh.radiusSpread = Mathf.Clamp01((float?)radObj["spread"] ?? 0f);
                    if (radObj["speed"] != null) sh.radiusSpeed = ReadMinMaxCurve(radObj["speed"], 1f);
                }
                else if (shObj["radius"] != null)
                {
                    sh.radius = Mathf.Max(0f, (float)shObj["radius"]);
                }

                if (shObj["arc"] is JObject arcObj)
                {
                    sh.arc = Mathf.Clamp((float?)arcObj["value"] ?? 360f, 0f, 360f);
                    sh.arcMode = (ParticleSystemShapeMultiModeValue)((int?)arcObj["mode"] ?? 0);
                    sh.arcSpread = Mathf.Clamp01((float?)arcObj["spread"] ?? 0f);
                    if (arcObj["speed"] != null) sh.arcSpeed = ReadMinMaxCurve(arcObj["speed"], 1f);
                }
                else if (shObj["arc"] != null)
                {
                    sh.arc = Mathf.Clamp((float)shObj["arc"], 0f, 360f);
                }

                var shapeMeshName = (string)shObj["mesh"];
                if (!string.IsNullOrWhiteSpace(shapeMeshName))
                {
                    var shapeMesh = resolveMesh(shapeMeshName);
                    if (shapeMesh)
                    {
                        sh.mesh = shapeMesh;
                        if (sh.enabled && sh.shapeType == ParticleSystemShapeType.Mesh)
                            ConfigureParticleMeshShape(sh, shObj, ps.name);
                    }
                }
            }

            if (data["colorOverLifetime"] is JObject colObj && (bool?)colObj["enabled"] == true)
            {
                var col = ps.colorOverLifetime;
                col.enabled = true;
                if (colObj["gradient"] != null) col.color = ReadMinMaxGradient(colObj["gradient"]);
            }

            if (data["sizeOverLifetime"] is JObject sizeObj && (bool?)sizeObj["enabled"] == true)
            {
                var sol = ps.sizeOverLifetime;
                sol.enabled = true;
                var sep = (bool?)sizeObj["separateAxes"] ?? false;
                sol.separateAxes = sep;
                if (sep)
                {
                    if (sizeObj["curve"] != null) sol.x = ReadMinMaxCurve(sizeObj["curve"], 1f);
                    if (sizeObj["y"] != null) sol.y = ReadMinMaxCurve(sizeObj["y"], 1f);
                    if (sizeObj["z"] != null) sol.z = ReadMinMaxCurve(sizeObj["z"], 1f);
                }
                else if (sizeObj["curve"] != null)
                {
                    sol.size = ReadMinMaxCurve(sizeObj["curve"], 1f);
                }
            }

            if (data["velocityOverLifetime"] is JObject velObj && (bool?)velObj["enabled"] == true)
            {
                var vel = ps.velocityOverLifetime;
                vel.enabled = true;
                vel.space = (ParticleSystemSimulationSpace)((int?)velObj["space"] ?? 0);
                if (velObj["x"] != null) vel.x = ReadMinMaxCurve(velObj["x"], 0f);
                if (velObj["y"] != null) vel.y = ReadMinMaxCurve(velObj["y"], 0f);
                if (velObj["z"] != null) vel.z = ReadMinMaxCurve(velObj["z"], 0f);
                if (velObj["orbitalX"] != null) vel.orbitalX = ReadMinMaxCurve(velObj["orbitalX"], 0f);
                if (velObj["orbitalY"] != null) vel.orbitalY = ReadMinMaxCurve(velObj["orbitalY"], 0f);
                if (velObj["orbitalZ"] != null) vel.orbitalZ = ReadMinMaxCurve(velObj["orbitalZ"], 0f);
                if (velObj["orbitalOffsetX"] != null) vel.orbitalOffsetX = ReadMinMaxCurve(velObj["orbitalOffsetX"], 0f);
                if (velObj["orbitalOffsetY"] != null) vel.orbitalOffsetY = ReadMinMaxCurve(velObj["orbitalOffsetY"], 0f);
                if (velObj["orbitalOffsetZ"] != null) vel.orbitalOffsetZ = ReadMinMaxCurve(velObj["orbitalOffsetZ"], 0f);
                if (velObj["radial"] != null) vel.radial = ReadMinMaxCurve(velObj["radial"], 0f);
                if (velObj["speedModifier"] != null) vel.speedModifier = ReadMinMaxCurve(velObj["speedModifier"], 1f);
            }

            if (data["inheritVelocity"] is JObject inhObj && (bool?)inhObj["enabled"] == true)
            {
                var inh = ps.inheritVelocity;
                inh.enabled = true;
                inh.mode = (ParticleSystemInheritVelocityMode)((int?)inhObj["mode"] ?? 0);
                if (inhObj["curve"] != null) inh.curve = ReadMinMaxCurve(inhObj["curve"], 0f);
            }

            if (data["forceOverLifetime"] is JObject forceObj && (bool?)forceObj["enabled"] == true)
            {
                var f = ps.forceOverLifetime;
                f.enabled = true;
                f.space = (ParticleSystemSimulationSpace)((int?)forceObj["space"] ?? 0);
                f.randomized = (bool?)forceObj["randomizePerFrame"] ?? false;
                if (forceObj["x"] != null) f.x = ReadMinMaxCurve(forceObj["x"], 0f);
                if (forceObj["y"] != null) f.y = ReadMinMaxCurve(forceObj["y"], 0f);
                if (forceObj["z"] != null) f.z = ReadMinMaxCurve(forceObj["z"], 0f);
            }

            if (data["limitVelocityOverLifetime"] is JObject limObj && (bool?)limObj["enabled"] == true)
            {
                var lim = ps.limitVelocityOverLifetime;
                lim.enabled = true;
                var sep = (bool?)limObj["separateAxes"] ?? false;
                lim.separateAxes = sep;
                lim.space = (ParticleSystemSimulationSpace)((int?)limObj["space"] ?? 0);
                lim.dampen = Mathf.Clamp01((float?)limObj["dampen"] ?? 0f);
                if (limObj["drag"] != null) lim.drag = ReadMinMaxCurve(limObj["drag"], 0f);
                if (sep)
                {
                    if (limObj["x"] != null) lim.limitX = ReadMinMaxCurve(limObj["x"], 1f);
                    if (limObj["y"] != null) lim.limitY = ReadMinMaxCurve(limObj["y"], 1f);
                    if (limObj["z"] != null) lim.limitZ = ReadMinMaxCurve(limObj["z"], 1f);
                }
                else if (limObj["limit"] != null)
                {
                    lim.limit = ReadMinMaxCurve(limObj["limit"], 1f);
                }
            }

            if (data["rotationOverLifetime"] is JObject rotObj && (bool?)rotObj["enabled"] == true)
            {
                var rot = ps.rotationOverLifetime;
                rot.enabled = true;
                var sep = (bool?)rotObj["separateAxes"] ?? false;
                rot.separateAxes = sep;
                if (sep)
                {
                    if (rotObj["x"] != null) rot.x = ReadMinMaxCurve(rotObj["x"], 0f);
                    if (rotObj["y"] != null) rot.y = ReadMinMaxCurve(rotObj["y"], 0f);
                    if (rotObj["z"] != null) rot.z = ReadMinMaxCurve(rotObj["z"], 0f);
                }
                else if (rotObj["z"] != null)
                {
                    rot.z = ReadMinMaxCurve(rotObj["z"], 0f);
                }
            }

            if (data["textureSheet"] is JObject uvObj && (bool?)uvObj["enabled"] == true)
            {
                var tsa = ps.textureSheetAnimation;
                tsa.enabled = true;
                if (uvObj["mode"] != null) tsa.mode = (ParticleSystemAnimationMode)(int)uvObj["mode"];
                tsa.numTilesX = Math.Max(1, (int?)uvObj["numTilesX"] ?? 1);
                tsa.numTilesY = Math.Max(1, (int?)uvObj["numTilesY"] ?? 1);
                if (uvObj["animationType"] != null) tsa.animation = (ParticleSystemAnimationType)(int)uvObj["animationType"];
                if (uvObj["rowIndex"] != null) tsa.rowIndex = Math.Max(0, (int)uvObj["rowIndex"]);
                tsa.cycleCount = Math.Max(1, Mathf.RoundToInt((float?)uvObj["cycles"] ?? 1f));
                if (uvObj["uvChannelMask"] != null) tsa.uvChannelMask = (UVChannelFlags)(int)uvObj["uvChannelMask"];
                if (uvObj["randomRow"] != null)
                    tsa.rowMode = (bool)uvObj["randomRow"] ? ParticleSystemAnimationRowMode.Random : ParticleSystemAnimationRowMode.Custom;
                if (uvObj["frameOverTime"] != null) tsa.frameOverTime = ReadMinMaxCurve(uvObj["frameOverTime"], 0f);
                if (uvObj["startFrame"] != null) tsa.startFrame = ReadMinMaxCurve(uvObj["startFrame"], 0f);
            }

            if (data["noise"] is JObject noiseObj && (bool?)noiseObj["enabled"] == true)
            {
                var noise = ps.noise;
                noise.enabled = true;
                var sep = (bool?)noiseObj["separateAxes"] ?? false;
                noise.separateAxes = sep;
                if (sep)
                {
                    if (noiseObj["strength"] != null) noise.strengthX = ReadMinMaxCurve(noiseObj["strength"], 1f);
                    if (noiseObj["strengthY"] != null) noise.strengthY = ReadMinMaxCurve(noiseObj["strengthY"], 1f);
                    if (noiseObj["strengthZ"] != null) noise.strengthZ = ReadMinMaxCurve(noiseObj["strengthZ"], 1f);
                }
                else if (noiseObj["strength"] != null)
                {
                    noise.strength = ReadMinMaxCurve(noiseObj["strength"], 1f);
                }
                noise.frequency = Mathf.Max(0f, (float?)noiseObj["frequency"] ?? 0.5f);
                if (noiseObj["damping"] != null) noise.damping = (bool)noiseObj["damping"];
                if (noiseObj["octaves"] != null) noise.octaveCount = Math.Clamp((int)noiseObj["octaves"], 1, 4);
                if (noiseObj["octaveMultiplier"] != null) noise.octaveMultiplier = (float)noiseObj["octaveMultiplier"];
                if (noiseObj["octaveScale"] != null) noise.octaveScale = (float)noiseObj["octaveScale"];
                if (noiseObj["quality"] != null) noise.quality = (ParticleSystemNoiseQuality)(int)noiseObj["quality"];
                if (noiseObj["scrollSpeed"] != null) noise.scrollSpeed = ReadMinMaxCurve(noiseObj["scrollSpeed"], 0f);
                if (noiseObj["positionAmount"] != null) noise.positionAmount = ReadMinMaxCurve(noiseObj["positionAmount"], 1f);
                if (noiseObj["rotationAmount"] != null) noise.rotationAmount = ReadMinMaxCurve(noiseObj["rotationAmount"], 0f);
                if (noiseObj["sizeAmount"] != null) noise.sizeAmount = ReadMinMaxCurve(noiseObj["sizeAmount"], 0f);
            }

            if (data["sizeBySpeed"] is JObject sbsObj && (bool?)sbsObj["enabled"] == true)
            {
                var sbs = ps.sizeBySpeed;
                sbs.enabled = true;
                var sep = (bool?)sbsObj["separateAxes"] ?? false;
                sbs.separateAxes = sep;
                if (sbsObj["range"] != null) sbs.range = ReadVec2(sbsObj["range"], new Vector2(0f, 1f));
                if (sep)
                {
                    if (sbsObj["curve"] != null) sbs.x = ReadMinMaxCurve(sbsObj["curve"], 1f);
                    if (sbsObj["y"] != null) sbs.y = ReadMinMaxCurve(sbsObj["y"], 1f);
                    if (sbsObj["z"] != null) sbs.z = ReadMinMaxCurve(sbsObj["z"], 1f);
                }
                else if (sbsObj["curve"] != null)
                {
                    sbs.size = ReadMinMaxCurve(sbsObj["curve"], 1f);
                }
            }

            if (data["rotationBySpeed"] is JObject rbsObj && (bool?)rbsObj["enabled"] == true)
            {
                var rbs = ps.rotationBySpeed;
                rbs.enabled = true;
                var sep = (bool?)rbsObj["separateAxes"] ?? false;
                rbs.separateAxes = sep;
                if (rbsObj["range"] != null) rbs.range = ReadVec2(rbsObj["range"], new Vector2(0f, 1f));
                if (sep)
                {
                    if (rbsObj["x"] != null) rbs.x = ReadMinMaxCurve(rbsObj["x"], 0f);
                    if (rbsObj["y"] != null) rbs.y = ReadMinMaxCurve(rbsObj["y"], 0f);
                    if (rbsObj["z"] != null) rbs.z = ReadMinMaxCurve(rbsObj["z"], 0f);
                }
                else if (rbsObj["z"] != null)
                {
                    rbs.z = ReadMinMaxCurve(rbsObj["z"], 0f);
                }
            }

            if (data["colorBySpeed"] is JObject cbsObj && (bool?)cbsObj["enabled"] == true)
            {
                var cbs = ps.colorBySpeed;
                cbs.enabled = true;
                if (cbsObj["range"] != null) cbs.range = ReadVec2(cbsObj["range"], new Vector2(0f, 1f));
                if (cbsObj["gradient"] != null) cbs.color = ReadMinMaxGradient(cbsObj["gradient"]);
            }

            if (data["trails"] is JObject trailsObj && (bool?)trailsObj["enabled"] == true)
            {
                var tr = ps.trails;
                tr.enabled = true;
                if (trailsObj["mode"] != null) tr.mode = (ParticleSystemTrailMode)(int)trailsObj["mode"];
                tr.ratio = Mathf.Clamp01((float?)trailsObj["ratio"] ?? 1f);
                tr.lifetime = ReadMinMaxCurve(trailsObj["lifetime"], 0.5f);
                tr.minVertexDistance = Mathf.Max(0.001f, (float?)trailsObj["minVertexDistance"] ?? 0.2f);
                if (trailsObj["textureMode"] != null) tr.textureMode = (ParticleSystemTrailTextureMode)(int)trailsObj["textureMode"];
                if (trailsObj["ribbonCount"] != null) tr.ribbonCount = Math.Max(1, (int)trailsObj["ribbonCount"]);
                tr.worldSpace = (bool?)trailsObj["worldSpace"] ?? true;
                if (trailsObj["generateLightingData"] != null) tr.generateLightingData = (bool)trailsObj["generateLightingData"];
                if (trailsObj["splitSubEmitterRibbons"] != null) tr.splitSubEmitterRibbons = (bool)trailsObj["splitSubEmitterRibbons"];
                if (trailsObj["dieWithParticles"] != null) tr.dieWithParticles = (bool)trailsObj["dieWithParticles"];
                if (trailsObj["sizeAffectsWidth"] != null) tr.sizeAffectsWidth = (bool)trailsObj["sizeAffectsWidth"];
                if (trailsObj["sizeAffectsLifetime"] != null) tr.sizeAffectsLifetime = (bool)trailsObj["sizeAffectsLifetime"];
                if (trailsObj["inheritParticleColor"] != null) tr.inheritParticleColor = (bool)trailsObj["inheritParticleColor"];
                if (trailsObj["colorOverLifetime"] != null) tr.colorOverLifetime = ReadMinMaxGradient(trailsObj["colorOverLifetime"]);
                if (trailsObj["widthOverTrail"] != null) tr.widthOverTrail = ReadMinMaxCurve(trailsObj["widthOverTrail"], 1f);
                if (trailsObj["colorOverTrail"] != null) tr.colorOverTrail = ReadMinMaxGradient(trailsObj["colorOverTrail"]);
            }

            if (data["customData"] is JObject cdObj && (bool?)cdObj["enabled"] == true)
            {
                var cd = ps.customData;
                cd.enabled = true;
                ConfigureCustomDataStream(cd, ParticleSystemCustomData.Custom1, cdObj["stream0"] as JObject);
                ConfigureCustomDataStream(cd, ParticleSystemCustomData.Custom2, cdObj["stream1"] as JObject);
            }
        }

        private static void ConfigureCustomDataStream(ParticleSystem.CustomDataModule cd, ParticleSystemCustomData stream, JObject spec)
        {
            if (spec == null) return;
            var mode = (ParticleSystemCustomDataMode)((int?)spec["mode"] ?? 0);
            cd.SetMode(stream, mode);
            if (mode == ParticleSystemCustomDataMode.Vector)
            {
                var count = Math.Clamp((int?)spec["vectorComponentCount"] ?? 4, 1, 4);
                cd.SetVectorComponentCount(stream, count);
                if (spec["vectors"] is JArray vecs)
                {
                    for (int i = 0; i < Math.Min(count, vecs.Count); i++)
                        cd.SetVector(stream, i, ReadMinMaxCurve(vecs[i], 0f));
                }
            }
            else if (mode == ParticleSystemCustomDataMode.Color && spec["color"] != null)
            {
                cd.SetColor(stream, ReadMinMaxGradient(spec["color"]));
            }
        }

        private static void ConfigureParticleRenderer(ParticleSystemRenderer psr, JObject data, bool trailsEnabled,
            Func<string, Material> resolveMaterial, Func<string, Mesh> resolveMesh)
        {
            if (!psr) return;
            psr.enabled = (bool?)data?["enabled"] ?? true;
            var mode = (ParticleSystemRenderMode)((int?)data?["renderMode"] ?? (int)ParticleSystemRenderMode.Billboard);
            psr.renderMode = mode;
            if (data != null)
            {
                psr.sortMode = (ParticleSystemSortMode)((int?)data["sortMode"] ?? 0);
                if (data["minParticleSize"] != null) psr.minParticleSize = Mathf.Max(0f, (float)data["minParticleSize"]);
                if (data["maxParticleSize"] != null) psr.maxParticleSize = Mathf.Max(0f, (float)data["maxParticleSize"]);
                if (data["cameraVelocityScale"] != null) psr.cameraVelocityScale = (float)data["cameraVelocityScale"];
                psr.velocityScale = (float?)data["velocityScale"] ?? 0f;
                psr.lengthScale = (float?)data["lengthScale"] ?? 2f;
                psr.sortingFudge = (float?)data["sortingFudge"] ?? 0f;
                psr.normalDirection = Mathf.Clamp01((float?)data["normalDirection"] ?? 1f);
                if (data["renderAlignment"] != null) psr.alignment = (ParticleSystemRenderSpace)(int)data["renderAlignment"];
                if (data["pivot"] != null) psr.pivot = ReadVec3(data["pivot"], Vector3.zero);
                if (data["maskInteraction"] != null) psr.maskInteraction = (SpriteMaskInteraction)(int)data["maskInteraction"];

                if (mode == ParticleSystemRenderMode.Mesh)
                {
                    if (data["meshes"] is JArray meshArr && meshArr.Count > 0)
                    {
                        var resolved = meshArr.Select(m => resolveMesh((string)m)).Where(m => m).ToArray();
                        if (resolved.Length > 0) psr.SetMeshes(resolved);
                    }
                    else
                    {
                        var mesh = resolveMesh((string)data["mesh"]);
                        if (mesh) psr.mesh = mesh;
                    }
                }
            }

            var mats = ReadMaterialList(data?["materials"], resolveMaterial);
            if (mode != ParticleSystemRenderMode.None)
                psr.sharedMaterial = mats.Length > 0 ? mats[0] : resolveMaterial(null);
            if (trailsEnabled)
            {
                var trailName = (string)data?["trailMaterial"];
                psr.trailMaterial = resolveMaterial(trailName);
            }

            if (data?["vertexStreams"] is JArray streamIds && streamIds.Count > 0)
            {
                var streams = new List<ParticleSystemVertexStream>(streamIds.Count);
                foreach (var s in streamIds)
                {
                    int id = (int)s;
                    if (Enum.IsDefined(typeof(ParticleSystemVertexStream), id))
                        streams.Add((ParticleSystemVertexStream)id);
                }
                PrefabEffects.NormalizeVertexStreams(streams);
                // Setting even the default list turns on custom packing and drops the
                // mesh's tangents and secondary UVs. Keep explicit non-default layouts.
                if (mode == ParticleSystemRenderMode.Mesh && (bool?)data["customVertexStreams"] != true)
                {
                    var defaults = new List<ParticleSystemVertexStream>();
                    psr.GetActiveVertexStreams(defaults);
                    if (streams.SequenceEqual(defaults)) return;
                }
                if (streams.Count > 0)
                    psr.SetActiveVertexStreams(streams);
            }
            else if ((bool?)data?["customVertexStreams"] ?? false)
            {
                psr.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
                {
                    ParticleSystemVertexStream.Position,
                    ParticleSystemVertexStream.Normal,
                    ParticleSystemVertexStream.Color,
                    ParticleSystemVertexStream.UV,
                    ParticleSystemVertexStream.Custom1XYZW
                });
            }
        }

        internal static Mesh ReadParticleMesh(string path)
        {
            var data = JObject.Parse(File.ReadAllText(path));
            var indices = data["indices"].ToObject<int[]>();
            var positions = data["positions"].ToObject<float[]>();
            int count = positions.Length / 3;
            if (count == 0 || positions.Length != count * 3 || indices.Length % 3 != 0 ||
                indices.Any(index => index < 0 || index >= count))
                throw new InvalidDataException("Invalid particle mesh topology: " + Path.GetFileName(path));

            float[] Channel(string name, int width)
            {
                if (data[name] is not JArray values || values.Count == 0) return null;
                if (values.Count != count * width)
                    throw new InvalidDataException($"Invalid {name} on {Path.GetFileName(path)}");
                return values.ToObject<float[]>();
            }
            var vertices = Enumerable.Range(0, count);
            Vector3[] Vectors(float[] raw) => vertices.Select(i =>
                new Vector3(raw[i * 3], raw[i * 3 + 1], raw[i * 3 + 2])).ToArray();
            Vector2[] UV(float[] raw) => vertices.Select(i => new Vector2(raw[i * 2], raw[i * 2 + 1])).ToArray();
            var normals = Channel("normals", 3);
            var tangents = Channel("tangents", 4);
            var uv0 = Channel("uv0", 2);
            var uv1 = Channel("uv1", 2);
            var colors = Channel("colors", 4);
            // Stored in Unity coordinates. No OBJ axis conversion or winding reversal.
            var mesh = new Mesh
            {
                name = Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(path)),
                indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
                vertices = Vectors(positions)
            };
            // m_Indices contains decoded triangles in submesh order, not the original byte buffer.
            if (data["subMeshes"] is JArray parts && parts.Count > 1)
            {
                int offset = 0;
                mesh.subMeshCount = parts.Count;
                for (int i = 0; i < parts.Count; i++)
                {
                    int length = (int)parts[i]["indexCount"];
                    if ((int)parts[i]["topology"] != 0 || length < 0 || length % 3 != 0 || length > indices.Length - offset)
                        throw new InvalidDataException($"Invalid particle submesh {i}: {mesh.name}");
                    mesh.SetTriangles(indices, offset, length, i);
                    offset += length;
                }
                if (offset != indices.Length) throw new InvalidDataException($"Incomplete particle submeshes: {mesh.name}");
            }
            else mesh.triangles = indices;
            if (normals != null) mesh.normals = Vectors(normals);
            else mesh.RecalculateNormals();
            if (tangents != null) mesh.tangents = vertices.Select(i =>
                new Vector4(tangents[i * 4], tangents[i * 4 + 1], tangents[i * 4 + 2], tangents[i * 4 + 3])).ToArray();
            if (uv0 != null) mesh.uv = UV(uv0);
            if (uv1 != null) mesh.uv2 = UV(uv1);
            if (colors != null) mesh.colors = vertices.Select(i =>
                new Color(colors[i * 4], colors[i * 4 + 1], colors[i * 4 + 2], colors[i * 4 + 3])).ToArray();
            return mesh;
        }

        private static Material[] ReadMaterialList(JToken token, Func<string, Material> resolveMaterial)
        {
            if (token is not JArray arr || arr.Count == 0) return Array.Empty<Material>();
            return arr.Select(m => resolveMaterial((string)m)).ToArray();
        }

        private static ParticleSystem.MinMaxCurve ReadMinMaxCurve(JToken token, float fallback)
        {
            if (token == null) return new ParticleSystem.MinMaxCurve(fallback);
            if (token.Type is JTokenType.Float or JTokenType.Integer)
                return new ParticleSystem.MinMaxCurve((float)token);
            if (token is not JObject obj) return new ParticleSystem.MinMaxCurve(fallback);
            var mode = (int?)obj["mode"] ?? 0;
            return mode switch
            {
                3 => new ParticleSystem.MinMaxCurve((float?)obj["constantMin"] ?? fallback, (float?)obj["constantMax"] ?? fallback),
                1 when obj["curve"] is JArray pts && pts.Count > 0 =>
                    new ParticleSystem.MinMaxCurve((float?)obj["multiplier"] ?? 1f, ReadCurve(pts)),
                2 when obj["curveMin"] is JArray minPts && obj["curveMax"] is JArray maxPts && minPts.Count > 0 && maxPts.Count > 0 =>
                    new ParticleSystem.MinMaxCurve((float?)obj["multiplier"] ?? 1f, ReadCurve(minPts), ReadCurve(maxPts)),
                _ => new ParticleSystem.MinMaxCurve((float?)obj["constant"] ?? fallback)
            };
        }

        private static AnimationCurve ReadCurve(JArray points)
        {
            var keys = new Keyframe[points.Count];
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i] as JArray;
                if (p != null && p.Count >= 4)
                    keys[i] = new Keyframe((float)p[0], (float)p[1], (float)p[2], (float)p[3]);
                else if (p != null && p.Count >= 2)
                    keys[i] = new Keyframe((float)p[0], (float)p[1]);
                else
                    keys[i] = new Keyframe(0f, 1f);
            }
            return new AnimationCurve(keys);
        }

        private static ParticleSystem.MinMaxGradient ReadMinMaxGradient(JToken token)
        {
            if (token is JArray arr && arr.Count >= 3)
                return new ParticleSystem.MinMaxGradient(ReadColor(arr, Color.white));
            if (token is not JObject obj) return new ParticleSystem.MinMaxGradient(Color.white);
            if (obj["colorKeys"] != null || obj["alphaKeys"] != null)
                return new ParticleSystem.MinMaxGradient(ReadGradient(obj));
            var mode = (int?)obj["mode"] ?? 0;
            return mode switch
            {
                2 when obj["colorMin"] != null && obj["colorMax"] != null =>
                    new ParticleSystem.MinMaxGradient(ReadColor(obj["colorMin"], Color.white), ReadColor(obj["colorMax"], Color.white)),
                1 when obj["gradient"] is JObject g => new ParticleSystem.MinMaxGradient(ReadGradient(g)),
                3 when obj["gradientMin"] is JObject gmin && obj["gradientMax"] is JObject gmax =>
                    new ParticleSystem.MinMaxGradient(ReadGradient(gmin), ReadGradient(gmax)),
                4 when obj["gradient"] is JObject rg => new ParticleSystem.MinMaxGradient(ReadGradient(rg)) { mode = ParticleSystemGradientMode.RandomColor },
                _ => new ParticleSystem.MinMaxGradient(ReadColor(obj["color"], Color.white))
            };
        }

        private static Gradient ReadGradient(JObject obj)
        {
            var g = new Gradient();
            if (obj["mode"] != null) g.mode = (GradientMode)(int)obj["mode"];
            var cKeys = new List<GradientColorKey>();
            if (obj["colorKeys"] is JArray ca)
            {
                foreach (var k in ca)
                    if (k is JArray row && row.Count >= 4)
                        cKeys.Add(new GradientColorKey(new Color((float)row[1], (float)row[2], (float)row[3]), Mathf.Clamp01((float)row[0])));
            }
            if (cKeys.Count == 0)
            {
                cKeys.Add(new GradientColorKey(Color.white, 0f));
                cKeys.Add(new GradientColorKey(Color.white, 1f));
            }
            var aKeys = new List<GradientAlphaKey>();
            if (obj["alphaKeys"] is JArray aa)
            {
                foreach (var k in aa)
                    if (k is JArray row && row.Count >= 2)
                        aKeys.Add(new GradientAlphaKey(Mathf.Clamp01((float)row[1]), Mathf.Clamp01((float)row[0])));
            }
            if (aKeys.Count == 0)
            {
                aKeys.Add(new GradientAlphaKey(1f, 0f));
                aKeys.Add(new GradientAlphaKey(1f, 1f));
            }
            g.SetKeys(cKeys.ToArray(), aKeys.ToArray());
            return g;
        }

        private static Vector2 ReadVec2(JToken token, Vector2 fallback)
        {
            if (token is JArray a && a.Count >= 2)
                return new Vector2((float)a[0], (float)a[1]);
            return fallback;
        }

        private static Vector3 ReadVec3(JToken token, Vector3 fallback)
        {
            if (token is JArray a && a.Count >= 3)
                return new Vector3((float)a[0], (float)a[1], (float)a[2]);
            return fallback;
        }

        private static Quaternion ReadQuat(JToken token, Quaternion fallback)
        {
            if (token is JArray a && a.Count >= 4)
            {
                var q = new Quaternion((float)a[0], (float)a[1], (float)a[2], (float)a[3]);
                var sq = Quaternion.Dot(q, q);
                return sq > 1e-6f ? q.normalized : fallback;
            }
            if (token is JArray e && e.Count == 3)
                return Quaternion.Euler((float)e[0], (float)e[1], (float)e[2]);
            return fallback;
        }

        private static Color ReadColor(JToken token, Color fallback)
        {
            if (token is JArray a && a.Count >= 3)
                return new Color((float)a[0], (float)a[1], (float)a[2], a.Count >= 4 ? (float)a[3] : 1f);
            return fallback;
        }
    }
}
