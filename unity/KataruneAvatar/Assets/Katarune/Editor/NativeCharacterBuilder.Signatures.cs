using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Editor
{
    public static partial class NativeCharacterBuilder
    {
        private static readonly string[] Sections = { "BS", "Loop", "AS" };

        private static void StageSignatureClips(ILookup<string,string> clips, Sample sample,
            Dictionary<string,string> selected, HashSet<(string, string)> segments)
        {
            var (id, model) = (sample.id, sample.model);
            void Take(string name, string key, bool segmented)
            {
                var source = clips["Ani_" + model + "_" + name].SingleOrDefault();
                if (source == null) throw new FileNotFoundException("缺少人物专属动画 " + id + "/" + name);
                Stage(source, Root + id + "/" + key + ".anim");
                if (!segmented) selected.Add(key, id);
            }
            void Signature(string name, string key)
            {
                var prefix = "Ani_" + model + "_" + name;
                if (Sections.Any(part => clips.Contains(prefix + "_" + part)))
                {
                    foreach (var part in Sections) Take(name + "_" + part, key + "-" + part, true);
                    selected.Add(key, id);
                    segments.Add((id, key));
                }
                else Take(name, key, false);
            }

            foreach (var action in sample.actions)
            {
                var key = (string)action["key"];
                var clip = (string)action["clip"];
                if (!AvatarCapabilityDeclaration.ValidKey(key) || selected.ContainsKey(key) ||
                    !System.Text.RegularExpressions.Regex.IsMatch(clip ?? "", @"\A[A-Za-z0-9_+-]+\z"))
                    throw new InvalidDataException("无效或重复的角色动作 " + key);
                Signature(clip, key);
            }
        }

        // Idle variations and entrances are finite. Preserve authored keyframe
        // tangents and include one complete loop instead of pausing mid-pose.
        private static AnimationClip JoinSignatureClips(string path, out float[] durations)
        {
            var parts = new List<AnimationClip>();
            try
            {
                foreach (var section in Sections)
                    parts.Add(AvatarHumanoidClipValidator.ExtractHumanoidBody(
                        AssetDatabase.LoadAssetAtPath<AnimationClip>(path + "-" + section + ".anim")));
                durations = parts.Select(p => p.length).ToArray();
                var bindings = parts.SelectMany(AnimationUtility.GetCurveBindings).Distinct().ToArray();
                var curves = new List<AnimationCurve>();
                foreach (var binding in bindings)
                {
                    var keys = new List<Keyframe>();
                    var offset = 0f;
                    foreach (var part in parts)
                    {
                        var curve = AnimationUtility.GetEditorCurve(part, binding);
                        if (curve == null)
                        {
                            // Some clips omit an otherwise constant translation DOF.
                            if (!binding.propertyName.Contains("TDOF."))
                                throw new InvalidDataException($"缺少 {part.name}/{binding.propertyName}");
                            curve = AnimationCurve.Constant(0, part.length, 0);
                        }
                        foreach (var key in curve.keys)
                        {
                            var next = key;
                            next.time += offset;
                            if (keys.Count != 0 && next.time <= keys[^1].time + .00001f)
                            {
                                next.inTangent = keys[^1].inTangent;
                                keys[^1] = next;
                            }
                            else keys.Add(next);
                        }
                        offset += part.length;
                    }
                    curves.Add(new AnimationCurve(keys.ToArray()));
                }
                var joined = new AnimationClip { name = Path.GetFileName(path), frameRate = parts[0].frameRate };
                AnimationUtility.SetEditorCurves(joined, bindings, curves.ToArray());
                joined.EnsureQuaternionContinuity();
                var settings = AnimationUtility.GetAnimationClipSettings(joined);
                settings.startTime = 0f;
                settings.stopTime = parts.Sum(c => c.length);
                settings.loopTime = false;
                AnimationUtility.SetAnimationClipSettings(joined, settings);
                AvatarHumanoidClipValidator.ValidateBindings(joined);
                return joined;
            }
            finally { foreach (var part in parts) Object.DestroyImmediate(part); }
        }

        // Reference measurements for type-only declarations. An authored
        // character's collider and grounding take precedence over these.
        private static AvatarPackageBody TypeDefaults(string type)
        {
            var height = type switch { "Girl" => 1.64f, "Loli" => 1.36f, "Lady" => 1.76f,
                _ => throw new InvalidDataException(type) };
            var body = new AvatarPackageBody { height = height, radius = height * .14f };
            Gaits(body, type, key => type);
            return body;
        }

        private static void Gaits(AvatarPackageBody body, string type, Func<string,string> folder)
        {
            var speeds = PrefabLocomotion.For(Enum.Parse<PrefabLocomotion.Form>(type));
            AvatarPackageWalk Gait(string key, float speed)
            {
                var cycle = AssetDatabase.LoadAssetAtPath<AnimationClip>(Root + folder(key) + "/" + key + ".anim");
                if (!cycle || cycle.length <= 0f) throw new InvalidDataException("Missing gait cycle " + key);
                // The long floating run and sprint have no planted step to
                // lock to distance. Advance those cycles on the clip clock.
                var floating = key is "run" or "sprint" && Models.Any(m => m.id == folder(key) && m.floating);
                return new AvatarPackageWalk {
                    action = key, metersPerSecond = speed,
                    stride = floating ? null : new AvatarPackageStride { cycleMeters = speed * cycle.length /
                        (key == "walk" ? 1f : PrefabLocomotion.Preset.TravelScale) }
                };
            }
            body.walk = Gait("walk", speeds.Walk);
            body.gaits = new[] { Gait("run", speeds.Run), Gait("sprint", speeds.Sprint) };
        }
    }
}
