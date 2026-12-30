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
    public static partial class OriginalAvatarBuilder
    {
        internal static void SplitAdjust(AnimationClip[] parts, float[] durations, Transform skeleton, UniHumanoid.Humanoid human,
            string scratch, string key, SortedSet<string> adjustPaths, out AnimationClip adjustBody, out AnimationClip adjustAux)
        {
            adjustBody = null;
            adjustAux = null;
            var allBindings = parts.SelectMany(AnimationUtility.GetCurveBindings).Distinct().ToArray();
            var hasBody = allBindings.Any(b => b.type == typeof(Animator) && b.path.Length == 0);
            if (hasBody)
            {
                var bodies = parts.Select(AvatarHumanoidClipValidator.ExtractHumanoidBody).ToArray();
                try
                {
                    adjustBody = parts.Length == 1 ? bodies[0]
                        : Join(key + "-adjust", bodies, durations, bodies.SelectMany(AnimationUtility.GetCurveBindings).Distinct().ToArray());
                    if (parts.Length > 1)
                        foreach (var part in bodies) Object.DestroyImmediate(part);
                }
                catch
                {
                    foreach (var part in bodies) if (part) Object.DestroyImmediate(part);
                    throw;
                }
                AvatarHumanoidClipValidator.ValidateBindings(adjustBody);
                AssetDatabase.CreateAsset(adjustBody, $"{scratch}/{key}-adjust.anim");
            }

            var auxBindings = allBindings.Where(b =>
            {
                if (b.type != typeof(Transform) || string.IsNullOrEmpty(b.path)) return false;
                var bone = skeleton.Find(b.path);
                return bone && bone != skeleton && bone.IsChildOf(skeleton) && !human.TryGetBoneForTransform(bone, out _);
            }).ToArray();
            if (auxBindings.Length > 0)
            {
                adjustPaths.UnionWith(auxBindings.Select(b => b.path));
                adjustAux = Join(key + "-adjust-aux", parts, durations, auxBindings);
                AssetDatabase.CreateAsset(adjustAux, $"{scratch}/{key}-adjust-aux.anim");
            }
        }

        private static void AddSignatures(OriginalAvatarBinding binding, UniHumanoid.Humanoid human, string clipPrefix, string scratch, string guid,
            SortedSet<string> paths, SortedSet<string> adjustPaths, List<OriginalAvatarBinding.Pair> pairs,
            List<AssetBundleBuild> bundles, List<(string source, string name)> copies,
            IEnumerable<(string key, string[] sections, JArray phases)> definitions)
        {
            var shapes = binding.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .SelectMany(r => Enumerable.Range(0, r.sharedMesh.blendShapeCount)
                    .Select(i => (mesh: r.name, shape: r.sharedMesh.GetBlendShapeName(i))))
                .SelectMany(s => new[] { (s.mesh, property: "blendShape." + s.shape, s.shape),
                    (s.mesh, property: "blendShape." + unchecked((uint)Animator.StringToHash(s.shape)), s.shape) })
                .Distinct().ToDictionary(s => (s.mesh, s.property), s => s.shape);
            var activeRenderers = new HashSet<string>(
                binding.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.enabled).Select(r => r.name),
                StringComparer.Ordinal);
            AnimationClip Load(string suffix)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPrefix + suffix + ".anim");
                if (!clip || !clip.isHumanMotion || clip.events.Length > 0 ||
                    AnimationUtility.GetObjectReferenceCurveBindings(clip).Length > 0)
                    throw new InvalidDataException("缺少或不支持专属动作 " + suffix);
                return clip;
            }

            void Add(string key, string[] sections, JArray phases)
            {
                var parts = sections.Select(Load).ToArray();
                var rate = parts[0].frameRate;
                var durations = parts.Select(c => AnimationUtility.GetAnimationClipSettings(c).stopTime).ToArray();
                if (parts.Any(c => c.frameRate != rate) || durations.Any(t => !float.IsFinite(t) || t <= 0f))
                    throw new InvalidDataException("专属动作时间轴无效：" + key);
                var blends = new float[parts.Length];
                if (phases != null)
                {
                    if (phases.Count != parts.Length) throw new InvalidDataException("展示分段数不匹配：" + key);
                    for (int i = 0; i < parts.Length; i++)
                    {
                        var length = (float)phases[i]["length"];
                        var blend = (float)phases[i]["blend"];
                        if ((string)phases[i]["section"] != sections[i] ||
                            Mathf.Abs((float)phases[i]["duration"] - durations[i]) > .0001f ||
                            !(length > 0 && length <= durations[i] + .0001f && blend >= 0 && blend <= length) ||
                            i == 0 && blend != 0) throw new InvalidDataException("控制器时间轴不匹配：" + sections[i]);
                        durations[i] = length;
                        blends[i] = blend;
                    }
                }
                var duration = durations.Sum();
                var bindings = parts.SelectMany(AnimationUtility.GetCurveBindings).Distinct().ToArray();
                var auxiliary = new List<EditorCurveBinding>();
                var face = new List<OriginalAvatarBinding.Shape>();
                foreach (var b in bindings)
                {
                    if (b.type == typeof(Animator) && b.path.Length == 0) continue;
                    if (b.type == typeof(Transform) && binding.skeleton.Find(b.path))
                    {
                        auxiliary.Add(b);
                        paths.Add(b.path);
                    }
                    else if (b.type == typeof(SkinnedMeshRenderer) && shapes.TryGetValue((b.path, b.propertyName), out var shape))
                        face.Add(new OriginalAvatarBinding.Shape { name = shape, weight = Curve(parts, durations, b, blends) });
                    else if (!activeRenderers.Contains(b.path))
                        Debug.LogWarning($"未匹配专属轨道 {key}/{b.path}/{b.propertyName}，请检查配套资源。");
                    else throw new InvalidDataException($"未匹配的专属轨道 {key}/{b.type}/{b.path}/{b.propertyName}");
                }
                var expressions = ExpressionPhases(phases, shapes, face);
                var aux = Join(key + "-aux", parts, durations, auxiliary.ToArray(), blends);
                AssetDatabase.CreateAsset(aux, scratch + "/" + key + "-aux.anim");
                AnimationClip adjustBody = null, adjustAux = null;
                if (sections.All(s => File.Exists(clipPrefix + s + "_Adjust.anim")))
                {
                    var adjustParts = sections.Select(s => Load(s + "_Adjust")).ToArray();
                    var adjustDurations = adjustParts.Select(c => AnimationUtility.GetAnimationClipSettings(c).stopTime).ToArray();
                    SplitAdjust(adjustParts, adjustDurations, binding.skeleton, human, scratch, key, adjustPaths, out adjustBody, out adjustAux);
                }
                pairs.Add(new OriginalAvatarBinding.Pair { action = key, auxiliary = aux, adjust = adjustBody, adjustAuxiliary = adjustAux,
                    period = duration, shapes = face.ToArray(), expressions = expressions, authoredGaze = true });

                // Humanoid and transform/face tracks use identical section boundaries.
                // The humanoid asset lives only in this character's action bundle.
                var bodies = parts.Select(AvatarHumanoidClipValidator.ExtractHumanoidBody).ToArray();
                AnimationClip body;
                try
                {
                    body = Join(key, bodies, durations, bodies.SelectMany(AnimationUtility.GetCurveBindings).Distinct().ToArray(), blends);
                }
                finally { foreach (var part in bodies) Object.DestroyImmediate(part); }
                AvatarHumanoidClipValidator.ValidateBindings(body);
                AssetDatabase.CreateAsset(body, scratch + "/" + key + ".anim");
                var library = ScriptableObject.CreateInstance<AvatarMotionLibrary>();
                library.Configure(null, new[] { new AvatarActionDefinition(key, key, body) }, true);
                library.StampPack(key);
                AvatarMotionPacks.ValidatePackageClip(library);
                var file = $"{scratch}/{key}.asset";
                AssetDatabase.CreateAsset(library, file);
                var name = $"actions/{key}-{guid}.bundle";
                bundles.Add(SourceTrackBuilder.Bundle(name, file, null));
                copies.Add((name, $"actions/{key}.bundle"));
                Debug.Log($"ORIGINAL_ACTION key={key} seconds={duration:F6} curves={auxiliary.Count} shapes={face.Count} expressionPhases={expressions.Length}");
            }
            foreach (var (key, sections, phases) in definitions)
                Add(key, sections, phases);
        }

        // SequenceClipBakeData has its own clock in seconds. Keep negative lead-in
        // keys and stepped tangents. The body controller's crossfades and clip
        // lengths do not rescale these event-triggered curves.
        private static OriginalAvatarBinding.ExpressionPhase[] ExpressionPhases(JArray phases,
            Dictionary<(string mesh, string property), string> shapes, List<OriginalAvatarBinding.Shape> face)
        {
            if (phases == null || !phases.Any(p => p["expression"] != null))
                return Array.Empty<OriginalAvatarBinding.ExpressionPhase>();
            var result = new List<OriginalAvatarBinding.ExpressionPhase>();
            foreach (var phase in phases)
            {
                var tracks = new List<OriginalAvatarBinding.Shape>();
                if (phase["expression"] is JObject expression)
                {
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var track in (JArray)expression["shapes"])
                    {
                        string renderer = (string)track["renderer"], name = (string)track["shape"];
                        if (!shapes.TryGetValue((renderer, "blendShape." + name), out var bound) || bound != name ||
                            !seen.Add(name) || face.Any(item => item.name == name))
                            throw new InvalidDataException($"表情目标缺失或重复：{expression["name"]}/{renderer}/{name}");
                        var keys = track["keys"].Select(k =>
                            new Keyframe((float)k[0], (float)k[1], (float)k[2], (float)k[3])).ToArray();
                        if (keys.Length == 0 || keys.Skip(1).Where((k, i) => k.time <= keys[i].time).Any())
                            throw new InvalidDataException("表情关键帧缺失或顺序无效：" + name);
                        tracks.Add(new OriginalAvatarBinding.Shape { name = name, weight = new AnimationCurve(keys) });
                    }
                }
                // An empty phase releases the preceding expression at this boundary.
                result.Add(new OriginalAvatarBinding.ExpressionPhase
                    { start = (float)phase["start"], shapes = tracks.ToArray() });
            }
            return result.ToArray();
        }

        internal static AnimationCurve Curve(AnimationClip[] parts, float[] durations, EditorCurveBinding binding, float[] blends = null)
        {
            if (parts.Length == 1) return AnimationUtility.GetEditorCurve(parts[0], binding);
            var keys = new List<Keyframe>();
            var offset = 0f;
            for (int i = 0; i < parts.Length; i++)
            {
                var curve = AnimationUtility.GetEditorCurve(parts[i], binding);
                if (curve == null)
                {
                    // Nine transform tracks (including teeth and arm twists)
                    // end with the entrance. Hold their last authored value.
                    if (binding.type == typeof(Transform) && keys.Count != 0)
                    {
                        var end = keys[^1];
                        end.outTangent = 0;
                        keys[^1] = end;
                        curve = AnimationCurve.Constant(0, durations[i], end.value);
                    }
                    else if (!binding.propertyName.Contains("TDOF."))
                        throw new InvalidDataException($"专属分段缺少轨道 {parts[i].name}/{binding.path}/{binding.propertyName}");
                    else curve = AnimationCurve.Constant(0, durations[i], 0);
                }
                // Crossfade on the destination clock at the controller's actual exit
                // time. Keep all authored keys and tangents outside this interval.
                float blend = blends?[i] ?? 0f;
                if (blend > 0 && i > 0)
                {
                    var from = AnimationUtility.GetEditorCurve(parts[i - 1], binding);
                    var exit = durations[i - 1];
                    var count = Mathf.CeilToInt(blend * parts[i].frameRate);
                    var previous = keys.Count == 0 ? curve.Evaluate(0) : keys[^1].value;
                    var property = binding.propertyName;
                    int component = property.Length > 2 && property[^2] == '.' ? "xyzw".IndexOf(property[^1]) : -1;
                    bool rotation = component >= 0 && (property.EndsWith("Q." + property[^1], StringComparison.Ordinal)
                        || property.StartsWith("m_LocalRotation.", StringComparison.Ordinal));
                    AnimationCurve[] Rotation(AnimationClip source)
                    {
                        var channels = new AnimationCurve[4];
                        var b = binding;
                        for (int axis = 0; axis < channels.Length; axis++)
                        {
                            b.propertyName = property[..^1] + "xyzw"[axis];
                            channels[axis] = AnimationUtility.GetEditorCurve(source, b);
                        }
                        return channels;
                    }
                    static Quaternion Read(AnimationCurve[] channels, float t) =>
                        new Quaternion(channels[0].Evaluate(t), channels[1].Evaluate(t),
                            channels[2].Evaluate(t), channels[3].Evaluate(t)).normalized;
                    var a = rotation ? Rotation(parts[i - 1]) : null;
                    var b = rotation ? Rotation(parts[i]) : null;
                    rotation = rotation && a.All(c => c != null) && b.All(c => c != null);
                    float Value(float t)
                    {
                        var outgoing = exit + t;
                        if (parts[i - 1].isLooping) outgoing %= exit;
                        if (rotation)
                            return Quaternion.Slerp(Read(a, outgoing), Read(b, t), t / blend)[component];
                        return Mathf.Lerp(from?.Evaluate(outgoing) ?? previous, curve.Evaluate(t), t / blend);
                    }
                    if (keys.Count > 0 && keys[^1].time >= offset - .00001f) keys.RemoveAt(keys.Count - 1);
                    for (int frame = 0; frame <= count; frame++)
                    {
                        var time = frame * blend / count;
                        var value = Value(time);
                        var left = Mathf.Max(0, time - blend / count);
                        var right = Mathf.Min(blend, time + blend / count);
                        var slope = (Value(right) - Value(left)) / (right - left);
                        keys.Add(new Keyframe(offset + time, value, slope, slope));
                    }
                }
                foreach (var sample in curve.keys)
                {
                    if (blend > 0 && sample.time < blend - .00001f) continue;
                    if (i + 1 < parts.Length && sample.time > durations[i] + .00001f) break;
                    var next = sample;
                    next.time += offset;
                    if (keys.Count != 0 && next.time <= keys[^1].time + .00001f)
                    {
                        next.inTangent = keys[^1].inTangent;
                        keys[^1] = next;
                    }
                    else keys.Add(next);
                }
                offset += durations[i];
            }
            return new AnimationCurve(keys.ToArray());
        }

        private static AnimationClip Join(string name, AnimationClip[] parts, float[] durations, EditorCurveBinding[] bindings, float[] blends = null)
        {
            var clip = new AnimationClip { name = name, frameRate = parts[0].frameRate };
            AnimationUtility.SetEditorCurves(clip, bindings, bindings.Select(b => Curve(parts, durations, b, blends)).ToArray());
            if (blends?.Any(t => t > 0) == true) clip.EnsureQuaternionContinuity();
            var settings = AnimationUtility.GetAnimationClipSettings(parts[0]);
            settings.startTime = 0;
            settings.stopTime = durations.Sum();
            settings.loopTime = false;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }
    }
}
