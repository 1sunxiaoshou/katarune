using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Editor
{
    public static partial class OriginalAvatarBuilder
    {
        private static void AddSignatures(OriginalAvatarBinding binding, string source, string scratch, string guid,
            SortedSet<string> paths, List<OriginalAvatarBinding.Pair> pairs,
            List<AssetBundleBuild> bundles, List<(string source, string name)> copies) =>
            AddSignatures(binding, source + "/MarionetteActions/Ani_Avatar_Girl_Claymore_MarionetteNew_", scratch, guid,
                paths, pairs, bundles, copies, new[]
                {
                    ("show-01", new[] { "Show_01" }),
                    ("show-02", new[] { "Show_02" }),
                    ("entrance", new[] { "TeamConfig_01_BS", "TeamConfig_01_Loop", "TeamConfig_01_AS" }),
                }, strictTrackMatch: true);

        private static void AddSignatures(OriginalAvatarBinding binding, string clipPrefix, string scratch, string guid,
            SortedSet<string> paths, List<OriginalAvatarBinding.Pair> pairs,
            List<AssetBundleBuild> bundles, List<(string source, string name)> copies,
            IEnumerable<(string key, string[] sections)> definitions, bool strictTrackMatch)
        {
            var shapes = binding.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .SelectMany(r => Enumerable.Range(0, r.sharedMesh.blendShapeCount)
                    .Select(i => (mesh: r.name, shape: r.sharedMesh.GetBlendShapeName(i))))
                .SelectMany(s => new[] { (s.mesh, property: "blendShape." + s.shape, s.shape),
                    (s.mesh, property: "blendShape." + unchecked((uint)Animator.StringToHash(s.shape)), s.shape) })
                .Distinct().ToDictionary(s => (s.mesh, s.property), s => s.shape);
            var activeRenderers = new HashSet<string>(
                binding.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r => r.name),
                StringComparer.Ordinal);
            AnimationClip Load(string suffix)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPrefix + suffix + ".anim");
                if (!clip || !clip.isHumanMotion || clip.events.Length > 0 ||
                    AnimationUtility.GetObjectReferenceCurveBindings(clip).Length > 0)
                    throw new InvalidDataException("缺少或不支持专属动作 " + suffix);
                return clip;
            }

            void Add(string key, params string[] sections)
            {
                var parts = sections.Select(Load).ToArray();
                var rate = parts[0].frameRate;
                var durations = parts.Select(c => AnimationUtility.GetAnimationClipSettings(c).stopTime).ToArray();
                if (parts.Any(c => c.frameRate != rate) || durations.Any(t => !float.IsFinite(t) || t <= 0f))
                    throw new InvalidDataException("专属动作时间轴无效：" + key);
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
                        face.Add(new OriginalAvatarBinding.Shape { name = shape, weight = Curve(parts, durations, b) });
                    else if (!strictTrackMatch && (b.path is "EffectMesh" or "EyeStar" || !activeRenderers.Contains(b.path)))
                        continue;
                    else throw new InvalidDataException($"未匹配的专属轨道 {key}/{b.type}/{b.path}/{b.propertyName}");
                }
                var aux = Join(key + "-aux", parts, durations, auxiliary.ToArray());
                AssetDatabase.CreateAsset(aux, scratch + "/" + key + "-aux.anim");
                pairs.Add(new OriginalAvatarBinding.Pair { action = key, auxiliary = aux, period = duration,
                    shapes = face.ToArray(), authoredGaze = true });

                // Humanoid and transform/face tracks use identical section boundaries.
                // The humanoid asset lives only in this character's action bundle.
                var bodies = parts.Select(AvatarHumanoidClipValidator.ExtractHumanoidBody).ToArray();
                AnimationClip body;
                try
                {
                    body = Join(key, bodies, durations, bodies.SelectMany(AnimationUtility.GetCurveBindings).Distinct().ToArray());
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
                Debug.Log($"ORIGINAL_ACTION key={key} seconds={duration:F6} curves={auxiliary.Count} shapes={face.Count}");
            }
            foreach (var (key, sections) in definitions)
                Add(key, sections);
        }

        private static AnimationCurve Curve(AnimationClip[] parts, float[] durations, EditorCurveBinding binding)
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
                foreach (var sample in curve.keys)
                {
                    // Only the editor's extra interval would otherwise overlap
                    // the next part. Keep the endpoint of the final section.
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

        private static AnimationClip Join(string name, AnimationClip[] parts, float[] durations, EditorCurveBinding[] bindings)
        {
            var clip = new AnimationClip { name = name, frameRate = parts[0].frameRate };
            AnimationUtility.SetEditorCurves(clip, bindings, bindings.Select(b => Curve(parts, durations, b)).ToArray());
            var settings = AnimationUtility.GetAnimationClipSettings(parts[0]);
            settings.startTime = 0;
            settings.stopTime = durations.Sum();
            settings.loopTime = false;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }
    }
}
