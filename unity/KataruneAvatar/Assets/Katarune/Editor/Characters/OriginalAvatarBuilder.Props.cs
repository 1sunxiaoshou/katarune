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
        private static void BuildProps(GameObject root, OriginalAvatarBinding original, Humanoid human,
            JArray specs, string scratch, List<PrefabMaterialTracks.Segment> materialSegments = null)
        {
            if (specs == null || specs.Count == 0) return;
            var items = new List<PrefabProps.Item>();
            var propIndex = 0;

            foreach (var token in specs)
            {
                if (token is not JObject spec) throw new InvalidDataException("道具配置项无效。");
                propIndex++;
                var propName = (string)spec["name"] ?? ("Prop_" + propIndex);
                var modelPath = (string)spec["model"] ?? throw new InvalidDataException("道具缺少 model 路径：" + propName);
                var toonSource = (string)spec["toonSource"];
                var attachBone = (string)spec["attachBone"];
                var propScratch = $"{scratch}/Prop_{propIndex}";
                AssetDatabase.CreateFolder(scratch, "Prop_" + propIndex);

                // Support both project-relative Assets/... paths and external absolute FBX paths.
                var assetModelPath = ImportPropAsset(modelPath, propScratch, "Model.fbx", isModel: true);
                var modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetModelPath)
                    ?? throw new FileNotFoundException("无法加载道具模型：" + assetModelPath);
                // Some exports include a scene placement above the actual prop prefab.
                // Keep only the requested subtree so that placement isn't applied twice.
                var modelRoot = (string)spec["modelRoot"];
                if (!string.IsNullOrWhiteSpace(modelRoot))
                {
                    var subtree = modelPrefab.transform.Find(modelRoot);
                    if (!subtree) throw new InvalidDataException($"道具 {propName} 找不到模型节点：{modelRoot}");
                    modelPrefab = subtree.gameObject;
                }
                var instance = Object.Instantiate(modelPrefab, root.transform, false);
                instance.name = modelPrefab.name;

                // Strip any Animator component on the prop prefab (CharacterPrefab forbids Animator on OriginalAvatar).
                foreach (var anim in instance.GetComponentsInChildren<Animator>(true))
                    Object.DestroyImmediate(anim);

                var propRenderers = instance.GetComponentsInChildren<Renderer>(true);
                if (propRenderers.Length == 0)
                    throw new InvalidDataException("道具不含任何渲染器：" + propName);
                // The FBX may include mutually exclusive LOD and dissolve variants.
                if (spec["excludeRenderers"] is JArray excluded)
                    foreach (var rendererName in excluded.Values<string>())
                    {
                        var renderer = propRenderers.SingleOrDefault(r => r.name == rendererName);
                        if (!renderer) throw new InvalidDataException($"道具 {propName} 缺少渲染器 {rendererName}");
                        renderer.enabled = false;
                    }

                var initiallyHidden = new HashSet<Renderer>();
                var texSet = new HashSet<Texture2D>();
                if (!string.IsNullOrWhiteSpace(toonSource) && Directory.Exists(toonSource))
                {
                    var layers = ReadMaterialLayers(propRenderers, toonSource, propScratch, initiallyHidden: initiallyHidden);
                    var matNames = propRenderers
                        .SelectMany(r => r.sharedMaterials)
                        .Where(m => m)
                        .Select(m => m.name)
                        .Concat(layers.Values.SelectMany(names => names))
                        .Distinct(StringComparer.Ordinal)
                        .ToArray();
                    var converted = NativeToonStudy.CreateMaterials(propScratch, toonSource, matNames,
                        expressionOverlays: null, allowEffectMaterials: true);
                    foreach (var renderer in propRenderers)
                    {
                        renderer.sharedMaterials = renderer.sharedMaterials.Select(m =>
                            m && converted.TryGetValue(m.name, out var replacement) ? replacement : m)
                            .Concat(MaterialLayers(renderer, layers, converted)).ToArray();
                        if (renderer is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
                        if (renderer.sharedMaterials.Any(m => m &&
                            AssetDatabase.GetAssetPath(m).EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)))
                        {
                            renderer.enabled = false;
                            Debug.LogWarning($"道具 {propName}/{renderer.name} 存在未转换的 FBX 材质，已停用。");
                        }
                    }
                    RestoreFbxAttributes(propRenderers, assetModelPath, propScratch);
                    foreach (var skin in propRenderers.OfType<SkinnedMeshRenderer>())
                    {
                        if (!skin.sharedMesh) continue;
                        var meshName = skin.sharedMesh.name;
                        if (File.Exists(Path.Combine(toonSource, meshName + ".uvmap.bin")))
                            RestoreDetailUV(skin, toonSource, propScratch, meshName);
                        if (skin.sharedMaterials.Any(m => m && m.IsKeywordEnabled("ODETTE_PARTNER") &&
                            m.GetFloat("_FrostUseBindPose") > 0.5f && m.GetFloat("_EnableFrostOverlay") > 0.5f) &&
                            !skin.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord3))
                            throw new InvalidDataException($"道具 {propName}/{meshName} 的绑定姿势法线缺少 ToonSource/{meshName}.uv4");
                    }
                    foreach (var mat in converted.Values)
                        CollectMaterialTextures(mat, texSet);
                }

                instance.name = propName;
                // Collect any textures already assigned on converted materials, or fallback to white texture if pure untextured effect.
                foreach (var renderer in propRenderers)
                    foreach (var mat in renderer.sharedMaterials)
                        if (mat) CollectMaterialTextures(mat, texSet);
                if (texSet.Count == 0)
                    texSet.Add(Texture2D.whiteTexture);

                Transform attachTarget = null;
                if (!string.IsNullOrWhiteSpace(attachBone))
                {
                    attachTarget = original.skeleton.Find(attachBone)
                        ?? throw new InvalidDataException($"道具 {propName} 找不到挂点骨骼：{attachBone}");
                }

                var motionRootPath = (string)spec["motionRoot"];
                var motionRoot = string.IsNullOrWhiteSpace(motionRootPath)
                    ? instance.transform
                    : instance.transform.Find(motionRootPath)
                        ?? throw new InvalidDataException($"道具 {propName} 找不到 motionRoot：{motionRootPath}");

                var segments = new List<PrefabProps.Segment>();
                if (spec["segments"] is JArray segArray)
                {
                    int segIdx = 0;
                    foreach (var segToken in segArray)
                    {
                        if (segToken is not JObject seg) throw new InvalidDataException("道具片段配置无效：" + propName);
                        segIdx++;
                        var action = (string)seg["action"] ?? throw new InvalidDataException("道具片段缺少 action：" + propName);
                        var start = (float?)seg["start"] ?? 0f;
                        var sampleRate = (float?)seg["sampleRate"] ?? 60f;
                        var clipPath = (string)seg["clip"] ?? throw new InvalidDataException("道具片段缺少 clip：" + propName);
                        var clipAssetPath = ImportPropAsset(clipPath, propScratch, $"Seg_{segIdx}.anim", isModel: false);
                        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipAssetPath)
                            ?? throw new FileNotFoundException("无法加载道具动画：" + clipAssetPath);
                        var duration = (float?)seg["duration"] ?? AnimationUtility.GetAnimationClipSettings(clip).stopTime;
                        if (!(duration > 0f)) duration = clip.length;
                        var clipStart = (float?)seg["clipStart"] ?? 0f;
                        var bones = BakePropBoneTracks(instance, motionRoot, clip, duration, sampleRate, clipStart);
                        Debug.Log($"ORIGINAL_PROP_TRACKS prop={propName} action={action} bones={bones.Length} animated={bones.Count(b => b.positions.Length > 1 || b.rotations.Length > 1 || b.scales.Length > 1)}");
                        var segment = new PrefabProps.Segment
                        {
                            action = action,
                            start = start,
                            duration = duration,
                            sampleRate = sampleRate,
                            bones = bones
                        };
                        segments.Add(segment);
                        if (seg["appearanceClips"] is JArray appearances)
                        {
                            var clips = new List<(float start, AnimationClip clip)>();
                            foreach (var source in appearances.OfType<JObject>())
                            {
                                var path = ImportPropAsset((string)source["clip"], propScratch,
                                    $"Appearance_{segIdx}_{clips.Count}.anim", isModel: false);
                                var visual = AssetDatabase.LoadAssetAtPath<AnimationClip>(path)
                                    ?? throw new InvalidDataException($"道具外观动画加载失败：{path}");
                                clips.Add(((float?)source["start"] ?? start, visual));
                            }
                            BakePropAppearance(instance, segment, clips, materialSegments);
                        }

                        if (materialSegments != null)
                        {
                            var segTracks = new List<PrefabMaterialTracks.Track>();
                            segTracks.AddRange(ExtractClipMaterialTracks(instance, clip));
                            if (seg["materialTracks"] is JArray mtArray)
                                segTracks.AddRange(ParseMaterialTrackSpecs(instance.transform, mtArray));
                            if (segTracks.Count > 0)
                            {
                                materialSegments.Add(new PrefabMaterialTracks.Segment
                                {
                                    action = action,
                                    start = start,
                                    duration = duration,
                                    tracks = segTracks.ToArray()
                                });
                            }
                        }
                    }
                }

                // GameObject activation and Renderer.enabled are distinct. A hidden mesh
                // can be revealed by an appearance clip. Retain its initial state until
                // the first clip that actually keys it, including on action replay.
                foreach (var target in initiallyHidden)
                {
                    if (!target.enabled || target.gameObject == instance) continue;
                    target.enabled = false;
                    foreach (var segment in segments)
                    {
                        var gate = segment.switches.FirstOrDefault(s => s.target == target);
                        if (gate == null)
                        {
                            if (!segments.Any(s => s.switches.Any(g => g.target == target))) continue;
                            gate = new PrefabProps.RendererSwitch { target = target, visible = new AnimationCurve() };
                            segment.switches = segment.switches.Append(gate).ToArray();
                        }
                        if (gate.visible.length == 0 || gate.visible.keys[0].time > 0)
                            gate.visible.AddKey(new Keyframe(0, 0, 0, float.PositiveInfinity));
                    }
                }

                instance.SetActive(false);
                items.Add(new PrefabProps.Item
                {
                    model = instance,
                    textures = texSet.ToArray(),
                    attachTarget = attachTarget,
                    motionRoot = motionRoot,
                    segments = segments.ToArray()
                });
                Debug.Log($"ORIGINAL_PROP name={propName} renderers={propRenderers.Length} textures={texSet.Count} segments={segments.Count} attach={attachBone ?? "root"}");
            }

            var props = root.AddComponent<PrefabProps>();
            props.items = items.ToArray();
            props.Validate(human.Hips);
        }

        // Skill-object bone clips and their effect clips run on the same action clock.
        // A closing clip only replaces the properties it actually keys. Other properties
        // keep their last value, e.g. a settled outline must not return to its spawn color.
        internal static void BakePropAppearance(GameObject model, PrefabProps.Segment segment,
            IEnumerable<(float start, AnimationClip clip)> clips, List<PrefabMaterialTracks.Segment> materials)
        {
            var gates = new Dictionary<Renderer, SortedDictionary<float, float>>();
            var end = segment.start + segment.duration;
            foreach (var (start, clip) in clips.OrderBy(item => item.start))
            {
                if (!float.IsFinite(start) || start < 0 || start >= end || !clip)
                    throw new InvalidDataException($"道具外观动画时间无效：{model.name}");
                var tracks = ExtractClipMaterialTracks(model, clip);
                if (tracks.Count > 0)
                    materials.Add(new PrefabMaterialTracks.Segment
                    {
                        action = segment.action, start = start, duration = end - start, tracks = tracks.ToArray()
                    });
                foreach (var binding in AnimationUtility.GetCurveBindings(clip))
                {
                    if (binding.type != typeof(GameObject) || binding.propertyName != "m_IsActive") continue;
                    var node = model.transform.Find(binding.path);
                    // Particle-only branches live under PrefabEffects. Do not enable a
                    // renderer explicitly excluded during import (LOD or missing material).
                    if (!node || !node.TryGetComponent<Renderer>(out var renderer) || !renderer.enabled) continue;
                    if (!gates.TryGetValue(renderer, out var keys))
                        gates[renderer] = keys = new SortedDictionary<float, float>();
                    var offset = start - segment.start;
                    foreach (var time in keys.Keys.Where(t => t >= offset).ToArray()) keys.Remove(time);
                    var curve = AnimationUtility.GetEditorCurve(clip, binding);
                    foreach (var key in curve.keys) keys[offset + key.time] = key.value;
                }
                Debug.Log($"ORIGINAL_PROP_APPEARANCE clip={clip.name} tracks={tracks.Count} switches={gates.Count}");
            }
            segment.switches = gates.Select(pair => new PrefabProps.RendererSwitch
            {
                target = pair.Key,
                visible = new AnimationCurve(pair.Value.Select(k =>
                    new Keyframe(k.Key, k.Value, 0, float.PositiveInfinity)).ToArray())
            }).ToArray();
        }

        private static string ImportPropAsset(string path, string propScratch, string fallbackFileName, bool isModel)
        {
            if (path.StartsWith("Assets/", StringComparison.Ordinal))
                return path;
            if (!Path.IsPathFullyQualified(path) || !File.Exists(path))
                throw new FileNotFoundException("找不到道具资产文件：" + path);
            var dest = propScratch + "/" + fallbackFileName;
            File.Copy(path, dest, overwrite: true);
            AssetDatabase.ImportAsset(dest, ImportAssetOptions.ForceSynchronousImport);
            if (isModel && AssetImporter.GetAtPath(dest) is ModelImporter importer)
            {
                importer.animationType = ModelImporterAnimationType.Generic;
                importer.useFileScale = false;
                importer.importAnimation = false;
                importer.preserveHierarchy = true;
                if (dest.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) PreserveFbxOrder(importer);
                importer.SaveAndReimport();
            }
            return dest;
        }

        private static void CollectMaterialTextures(Material mat, HashSet<Texture2D> set)
        {
            var shader = mat.shader;
            if (!shader) return;
            for (int i = 0; i < shader.GetPropertyCount(); i++)
            {
                if (shader.GetPropertyType(i) != UnityEngine.Rendering.ShaderPropertyType.Texture) continue;
                var tex = mat.GetTexture(shader.GetPropertyNameId(i)) as Texture2D;
                if (tex) set.Add(tex);
            }
        }

        // Sample prop AnimationClip offline at fixed rate and compress constant tracks to single-element arrays.
        internal static PrefabProps.BoneTrack[] BakePropBoneTracks(GameObject propRoot, Transform motionRoot,
            AnimationClip clip, float duration, float sampleRate, float clipStart = 0f,
            AnimationClip transitionFrom = null, float exitTime = 0f, float blendSeconds = 0f)
        {
            if (!(duration > 0f) || !(sampleRate > 0f && sampleRate <= 240f) || !float.IsFinite(clipStart) || clipStart < 0)
                throw new InvalidDataException("道具骨骼烘焙参数无效。");
            var targetPaths = AnimationUtility.GetCurveBindings(clip)
                .Where(b => b.type == typeof(Transform))
                .Select(b => b.path)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            // Exported FBX files can wrap the animated hierarchy in one or more effect nodes.
            // Sample the clip relative to the same transform used to resolve its bindings.
            Transform Resolve(Transform root, string path) => path.Length == 0 ? root : root.Find(path);
            bool Matches(Transform root) => targetPaths.All(path =>
            {
                var target = Resolve(root, path);
                return target && target.IsChildOf(motionRoot);
            });
            if (targetPaths.Length == 0)
                throw new InvalidDataException($"道具动画没有 Transform 轨道：{clip.name}");
            var sampleRoot = propRoot.transform;
            if (!Matches(sampleRoot))
            {
                var roots = motionRoot.GetComponentsInChildren<Transform>(true).Where(Matches).ToArray();
                if (roots.Length != 1)
                    throw new InvalidDataException($"道具动画 {clip.name} 的 {targetPaths.Length} 条骨骼路径匹配到 {roots.Length} 个根节点。");
                sampleRoot = roots[0];
            }
            var targets = targetPaths.Select(path => Resolve(sampleRoot, path)).ToList();

            var count = Mathf.RoundToInt(duration * sampleRate) + 1;
            var saved = targets.Select(t => (t, t.localPosition, t.localRotation, t.localScale)).ToArray();
            var posArr = targets.Select(_ => new Vector3[count]).ToArray();
            var rotArr = targets.Select(_ => new Quaternion[count]).ToArray();
            var sclArr = targets.Select(_ => new Vector3[count]).ToArray();
            try
            {
                for (int frame = 0; frame < count; frame++)
                {
                    var time = Mathf.Min(frame / sampleRate, duration);
                    clip.SampleAnimation(sampleRoot.gameObject, clipStart + time);
                    for (int i = 0; i < targets.Count; i++)
                    {
                        posArr[i][frame] = targets[i].localPosition;
                        var q = targets[i].localRotation;
                        var mag = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
                        rotArr[i][frame] = mag > 1e-6f ? new Quaternion(q.x / mag, q.y / mag, q.z / mag, q.w / mag) : Quaternion.identity;
                        sclArr[i][frame] = targets[i].localScale;
                    }
                    if (transitionFrom && time < blendSeconds)
                    {
                        transitionFrom.SampleAnimation(sampleRoot.gameObject, exitTime + time);
                        var weight = time / blendSeconds;
                        for (int i = 0; i < targets.Count; i++)
                        {
                            posArr[i][frame] = Vector3.Lerp(targets[i].localPosition, posArr[i][frame], weight);
                            rotArr[i][frame] = Quaternion.Slerp(targets[i].localRotation, rotArr[i][frame], weight);
                            sclArr[i][frame] = Vector3.Lerp(targets[i].localScale, sclArr[i][frame], weight);
                        }
                    }
                }
            }
            finally
            {
                foreach (var (t, p, r, s) in saved)
                {
                    t.SetLocalPositionAndRotation(p, r);
                    t.localScale = s;
                }
            }

            static Vector3[] CompressVec(Vector3[] arr) =>
                arr.All(v => (v - arr[0]).sqrMagnitude < 1e-10f) ? new[] { arr[0] } : arr;
            static Quaternion[] CompressQuat(Quaternion[] arr) =>
                arr.All(q => Mathf.Abs(Quaternion.Dot(q, arr[0])) > 0.999999f) ? new[] { arr[0] } : arr;

            var tracks = new PrefabProps.BoneTrack[targets.Count];
            for (int i = 0; i < targets.Count; i++)
            {
                tracks[i] = new PrefabProps.BoneTrack
                {
                    target = targets[i],
                    positions = CompressVec(posArr[i]),
                    rotations = CompressQuat(rotArr[i]),
                    scales = CompressVec(sclArr[i])
                };
            }
            return tracks;
        }

        private static void BuildMaterialTracks(GameObject root, JArray topLevelSpecs, List<PrefabMaterialTracks.Segment> collected)
        {
            if (topLevelSpecs != null)
            {
                foreach (var token in topLevelSpecs)
                {
                    if (token is not JObject seg) throw new InvalidDataException("动态材质片段配置无效。");
                    var action = (string)seg["action"] ?? throw new InvalidDataException("动态材质片段缺少 action。");
                    var start = (float?)seg["start"] ?? 0f;
                    var duration = (float?)seg["duration"] ?? 0f;
                    var tracks = ParseMaterialTrackSpecs(root.transform, seg["tracks"] as JArray);
                    if (tracks.Count == 0) continue;
                    collected.Add(new PrefabMaterialTracks.Segment
                    {
                        action = action,
                        start = start,
                        duration = duration,
                        tracks = tracks.ToArray()
                    });
                }
            }
            if (collected.Count == 0) return;
            var component = root.AddComponent<PrefabMaterialTracks>();
            component.segments = collected.ToArray();
            component.Validate();
            Debug.Log($"ORIGINAL_MATERIAL_TRACKS segments={collected.Count} tracks={collected.Sum(s => s.tracks.Length)}");
        }

        // A renderer-wide material binding can target an effect after an opaque submesh.
        // Resolve against the shader that declares it before applying generic aliases.
        private static Material BindingMaterial(Renderer renderer, int materialIndex, string property)
        {
            if (materialIndex >= 0) return renderer.sharedMaterials.ElementAtOrDefault(materialIndex);
            var first = renderer.sharedMaterial;
            if (first && first.HasProperty(property)) return first;
            return renderer.sharedMaterials.FirstOrDefault(m => m && m.HasProperty(property)) ?? first;
        }

        private static string MaterialTrackName(Material mat, string attr)
        {
            if (mat && (NativeToonStudy.UsesOriginalEffectProperties(mat.shader.name) ||
                NativeToonStudy.UsesVeilProperties(mat.shader.name) ||
                (attr == "_WeaponDissolveValue" && (mat.IsKeywordEnabled("ENABLE_CHARACTER_WEAPON_EFFECTS_ON") ||
                    mat.IsKeywordEnabled("WEAPONS_DISSOLVE"))) ||
                (attr.StartsWith("_CharacterDissolveV2", StringComparison.Ordinal) && mat.IsKeywordEnabled("CHARACTER_DISSOLVE_V2")) ||
                (attr.StartsWith("_CharacterDirectionDissolve", StringComparison.Ordinal) && mat.IsKeywordEnabled("ENABLE_CHARACTER_DIRECTION_DISSOLVE_ON"))))
                return attr;
            return NormalizeMaterialPropertyName(attr);
        }

        internal static string NormalizeMaterialPropertyName(string raw) => raw switch
        {
            "_DissolveVal" or "_DissolveValue" or "_DirectionDissolveValue" or
            "_ClipDissolveValue" or "_CharacterDissolveValue" or "_WeaponDissolveValue" or
            "_CharacterDissolveV2Val" or "_CharacterDirectionDissolveVal" => "_DissolveProgress",
            "_CharacterDissolveV2EdgeColor" or "_CharacterDirectionDissolveEdgeColor" => "_DissolveEdgeColor",
            "_DissolveEdgeColorWidth" or "_DissolveEdgeFade" => "_DissolveEdgeWidth",
            "_EdgeColor" => "_DissolveEdgeColor",
            "_EmissionIntensity" or "_BloomFactor" or "_ColorBrightness" => "_EmissionScaler",
            "_Alpha" or "_AlphaBrightness" or "_MainAlpha" => "_AlphaScale",
            "_TintColor" or "_BaseColor" or "_MainColor" => "_Color",
            "_RimColor" => "_FresnelColor",
            "_RimPower" => "_FresnelPower",
            _ => raw
        };

        // The high nibble selects XYZW (0..3), RGBA (4..7) or a scalar (8).
        // Only resolve unambiguous names in the runtime's material allowlist.
        internal static bool ResolveMaterialBinding(uint id, out string name, out int channel)
        {
            name = null;
            var tag = (int)(id >> 28);
            channel = tag == 8 ? -1 : tag & 3;
            if (tag > 8) return false;
            foreach (var property in PrefabMaterialTracks.AllowedProperties)
            {
                if (((uint)Animator.StringToHash(property) & 0x0fffffff) != (id & 0x0fffffff)) continue;
                if (!PrefabMaterialTracks.TryGetAllowedKind(property, out var kind) ||
                    (kind == PrefabMaterialTracks.ValueKind.Float) != (channel == -1) ||
                    (tag is >= 4 and <= 7 && kind != PrefabMaterialTracks.ValueKind.Color)) continue;
                if (name != null) return false;
                name = property;
            }
            return name != null;
        }

        internal static List<PrefabMaterialTracks.Track> ExtractClipMaterialTracks(GameObject targetRoot, AnimationClip clip)
        {
            var result = new List<PrefabMaterialTracks.Track>();
            if (!targetRoot || !clip) return result;

            var floatGroups = new Dictionary<(Renderer, string), AnimationCurve>();
            var vecGroups = new Dictionary<(Renderer, string), AnimationCurve[]>();
            foreach (var binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (!typeof(Renderer).IsAssignableFrom(binding.type) ||
                    !binding.propertyName.StartsWith("material.", StringComparison.Ordinal))
                    continue;
                var targetTf = string.IsNullOrEmpty(binding.path)
                    ? targetRoot.transform
                    : targetRoot.transform.Find(binding.path);
                var renderer = targetTf ? targetTf.GetComponent<Renderer>() : null;
                if (!renderer) continue;

                var attr = binding.propertyName["material.".Length..];
                int channel = -1;
                var dot = attr.LastIndexOf('.');
                if (dot > 0 && dot == attr.Length - 2)
                {
                    channel = attr[^1] switch
                    {
                        'r' or 'x' => 0,
                        'g' or 'y' => 1,
                        'b' or 'z' => 2,
                        'a' or 'w' => 3,
                        _ => -1
                    };
                    if (channel >= 0) attr = attr[..dot];
                }

                if (uint.TryParse(attr, out var id) && !ResolveMaterialBinding(id, out attr, out channel)) continue;
                var mat = BindingMaterial(renderer, -1, attr);
                var property = MaterialTrackName(mat, attr);
                if (!PrefabMaterialTracks.TryGetAllowedKind(property, out var kind)) continue;
                var curve = AnimationUtility.GetEditorCurve(clip, binding);
                if (curve == null || curve.length == 0) continue;

                if (kind == PrefabMaterialTracks.ValueKind.Float && channel < 0)
                {
                    // Only a legacy generic dissolve uses the inverse of weapon visibility.
                    if (attr == "_WeaponDissolveValue" && property == "_DissolveProgress" && mat)
                    {
                        var keys = curve.keys;
                        for (int i = 0; i < keys.Length; i++)
                        {
                            keys[i].value = 1f - keys[i].value;
                            if (float.IsFinite(keys[i].inTangent)) keys[i].inTangent *= -1;
                            if (float.IsFinite(keys[i].outTangent)) keys[i].outTangent *= -1;
                        }
                        curve = new AnimationCurve(keys);
                    }
                    floatGroups[(renderer, property)] = curve;
                }
                else if (kind != PrefabMaterialTracks.ValueKind.Float && channel is >= 0 and <= 3)
                {
                    if (!vecGroups.TryGetValue((renderer, property), out var arr))
                    {
                        arr = new AnimationCurve[4];
                        vecGroups[(renderer, property)] = arr;
                    }
                    arr[channel] = curve;
                }
            }

            foreach (var ((renderer, property), curve) in floatGroups)
            {
                EnsureDissolveKeyword(renderer, -1, property);
                result.Add(new PrefabMaterialTracks.Track
                {
                    target = renderer,
                    materialIndex = -1,
                    property = property,
                    kind = PrefabMaterialTracks.ValueKind.Float,
                    curves = new[] { curve }
                });
            }

            foreach (var ((renderer, property), channels) in vecGroups)
            {
                PrefabMaterialTracks.TryGetAllowedKind(property, out var kind);
                var fallback = ReadMaterialVectorFallback(renderer, -1, property, kind);
                for (int i = 0; i < 4; i++)
                    channels[i] ??= AnimationCurve.Constant(0f, Mathf.Max(0.01f, clip.length), fallback[i]);
                EnsureDissolveKeyword(renderer, -1, property);
                result.Add(new PrefabMaterialTracks.Track
                {
                    target = renderer,
                    materialIndex = -1,
                    property = property,
                    kind = kind,
                    curves = channels
                });
            }

            return result;
        }

        internal static List<PrefabMaterialTracks.Track> ParseMaterialTrackSpecsJson(Transform searchRoot, string json) =>
            ParseMaterialTrackSpecs(searchRoot, JArray.Parse(json));

        internal static List<PrefabMaterialTracks.Track> ParseMaterialTrackSpecs(Transform searchRoot, JArray specs)
        {
            var tracks = new List<PrefabMaterialTracks.Track>();
            if (specs == null) return tracks;
            foreach (var token in specs)
            {
                if (token is not JObject spec) throw new InvalidDataException("动态材质轨道配置无效。");
                var targetPath = (string)spec["target"] ?? "";
                var tf = string.IsNullOrEmpty(targetPath) ? searchRoot : searchRoot.Find(targetPath);
                var renderer = tf ? tf.GetComponent<Renderer>() : null;
                if (!renderer) throw new InvalidDataException("找不到动态材质目标渲染器：" + targetPath);
                var materialIndex = (int?)spec["materialIndex"] ?? -1;
                var rawProp = (string)spec["property"] ?? throw new InvalidDataException("动态材质轨道缺少 property。");
                var target = BindingMaterial(renderer, materialIndex, rawProp);
                var property = MaterialTrackName(target, rawProp);
                if (!PrefabMaterialTracks.TryGetAllowedKind(property, out var kind))
                    throw new InvalidDataException("动态材质属性不受支持：" + rawProp);
                var keysArr = spec["keys"] as JArray;
                if (keysArr == null || keysArr.Count == 0)
                    throw new InvalidDataException("动态材质轨道缺少关键帧：" + property);

                AnimationCurve[] curves;
                if (kind == PrefabMaterialTracks.ValueKind.Float)
                {
                    var kf = new Keyframe[keysArr.Count];
                    for (int i = 0; i < keysArr.Count; i++)
                    {
                        var pair = keysArr[i] as JArray;
                        if (pair == null || pair.Count < 2) throw new InvalidDataException("Float 关键帧格式应为 [time, value]。");
                        kf[i] = new Keyframe((float)pair[0], (float)pair[1]);
                    }
                    curves = new[] { new AnimationCurve(kf) };
                }
                else
                {
                    var kfs = Enumerable.Range(0, 4).Select(_ => new Keyframe[keysArr.Count]).ToArray();
                    for (int i = 0; i < keysArr.Count; i++)
                    {
                        var row = keysArr[i] as JArray;
                        if (row == null || row.Count < 5) throw new InvalidDataException("Color/Vector 关键帧格式应为 [time, x, y, z, w]。");
                        var t = (float)row[0];
                        for (int c = 0; c < 4; c++) kfs[c][i] = new Keyframe(t, (float)row[c + 1]);
                    }
                    curves = kfs.Select(k => new AnimationCurve(k)).ToArray();
                }

                EnsureDissolveKeyword(renderer, materialIndex, property);
                tracks.Add(new PrefabMaterialTracks.Track
                {
                    target = renderer,
                    materialIndex = materialIndex,
                    property = property,
                    kind = kind,
                    curves = curves
                });
            }
            return tracks;
        }

        private static Vector4 ReadMaterialVectorFallback(Renderer renderer, int materialIndex, string property, PrefabMaterialTracks.ValueKind kind)
        {
            var mat = BindingMaterial(renderer, materialIndex, property);
            if (mat && mat.HasProperty(property))
                return kind == PrefabMaterialTracks.ValueKind.Color ? (Vector4)mat.GetColor(property) : mat.GetVector(property);
            return property.EndsWith("_ST", StringComparison.Ordinal) ? new Vector4(1f, 1f, 0f, 0f) : Vector4.one;
        }

        private static void EnsureDissolveKeyword(Renderer renderer, int materialIndex, string property)
        {
            bool needsDissolve = property is "_DissolveProgress" or "_DissolveEdgeWidth" or "_DissolveEdgeColor" or
                "_DissolveDirection" or "_DissolveSpeed" or "_DynamicEmission" or "_DynamicEmissionColor";
            if (!needsDissolve) return;
            var mats = renderer.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (materialIndex >= 0 && i != materialIndex) continue;
                var mat = mats[i];
                if (!mat || !mat.shader) continue;
                if (mat.shader.name == NativeToonStudy.ToonShader &&
                    !mat.IsKeywordEnabled("ENABLE_CHARACTER_WEAPON_EFFECTS_ON") &&
                    !mat.IsKeywordEnabled("CHARACTER_DISSOLVE_V2") && !mat.IsKeywordEnabled("ENABLE_CHARACTER_DIRECTION_DISSOLVE_ON"))
                    mat.EnableKeyword("_TOON_DISSOLVE");
                else if (mat.shader.name == NativeToonStudy.EffectShader && property == "_DissolveProgress")
                    mat.EnableKeyword("_EFFECT_DISSOLVE");
            }
        }
    }
}
