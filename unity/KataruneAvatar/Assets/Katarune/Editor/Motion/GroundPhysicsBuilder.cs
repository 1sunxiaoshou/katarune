using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Katarune.Avatar.Editor
{
    // Editor-only conversion from animation curves and phase tables to gameplay data.
    public static class GroundPhysicsBuilder
    {
        private const string Folder = "Assets/Katarune/Resources/GroundPhysics";

        public static void Build()
        {
            var path = Environment.GetEnvironmentVariable("KATARUNE_GROUND_PHYSICS");
            var inputs = JObject.Parse(File.ReadAllText(path));
            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder("Assets/Katarune/Resources", "GroundPhysics");
            foreach (var (name, input) in inputs)
            {
                if (!Resources.Load<RuntimeAnimatorController>("Ground/" + name))
                    throw new InvalidDataException("Missing controller " + name);
                var file = $"{Folder}/{name}.asset";
                var profile = AssetDatabase.LoadAssetAtPath<GroundPhysicsProfile>(file);
                var isNew = !profile;
                if (isNew) profile = ScriptableObject.CreateInstance<GroundPhysicsProfile>();
                profile.inherited = null;
                if (input["inherit"] is JValue parent)
                {
                    profile.inherited = AssetDatabase.LoadAssetAtPath<GroundPhysicsProfile>($"{Folder}/{parent}.asset");
                    if (!profile.inherited || profile.inherited == profile) throw new InvalidDataException("Invalid parent");
                }
                profile.brakes = ((JObject)input["brakes"]).Properties()
                    .Select(p => Bake(p.Name, (string)p.Value)).ToArray();
                var contacts = new List<GroundPhysicsProfile.Contact>();
                foreach (var entry in ((JObject)input["phases"]).Properties())
                {
                    var table = JObject.Parse(File.ReadAllText((string)entry.Value));
                    foreach (var zone in table["_zoneList"])
                    {
                        var key = (string)zone["_name"];
                        if (key is not ("LeftFootHillIK" or "RightFootHillIK" or "LeftFootStandIK" or "RightFootStandIK"))
                            continue;
                        contacts.Add(new GroundPhysicsProfile.Contact {
                            action = entry.Name, left = key.StartsWith("Left", StringComparison.Ordinal),
                            start = (float)zone["_timeSpan"]["x"], end = (float)zone["_timeSpan"]["y"]
                        });
                    }
                }
                profile.contacts = contacts.ToArray();
                if (isNew) AssetDatabase.CreateAsset(profile, file);
                EditorUtility.SetDirty(profile);
                Debug.Log($"GROUND_PHYSICS {name} brakes={profile.brakes.Length} contacts={contacts.Count}");
            }
            AssetDatabase.SaveAssets();
        }

        private static BrakeCurve Bake(string action, string path)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (!clip) throw new InvalidDataException(path);
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            var duration = settings.stopTime - settings.startTime;
            var count = Mathf.RoundToInt(duration * clip.frameRate);
            if (count < 4) throw new InvalidDataException("Short brake clip " + action);
            var step = duration / count;
            var moving = action is "sprint-to-run" or "run-to-walk";
            var deltas = new float[count];
            void Read(string channel)
            {
                var curve = AnimationUtility.GetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), channel));
                if (curve == null) throw new InvalidDataException(path + " missing " + channel);
                var previous = curve.Evaluate(settings.startTime);
                for (int i = 0; i < count; i++)
                {
                    var next = Mathf.Max(previous, curve.Evaluate(settings.startTime + (i + 1) * step));
                    deltas[i] = next - previous;
                    previous = next;
                }
            }
            Read("MotionT.z");
            // A stationary motion track may still have an initial pelvis advance.
            if (!moving && deltas.Sum() < .0001f) Read("RootT.z");
            var start = deltas.Take(4).Average();
            var end = moving ? deltas.Skip(count - 4).Average() : 0f;
            var keys = new List<Keyframe> { new(0f, 0f) };
            float travel = 0f;
            for (int i = 0; i < count; i++)
            {
                var rate = Mathf.InverseLerp(end, start, deltas[i]);
                travel += step * rate;
                var last = keys[^1];
                last.outTangent = rate;
                keys[^1] = last;
                if (i > 0 && Mathf.Approximately(last.inTangent, rate)) keys.RemoveAt(keys.Count - 1);
                keys.Add(new Keyframe((i + 1) * step, travel, rate, 0f));
            }
            return new BrakeCurve { action = action, duration = duration, response = new AnimationCurve(keys.ToArray()) };
        }
    }
}
