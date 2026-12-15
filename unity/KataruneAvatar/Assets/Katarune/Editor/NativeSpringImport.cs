using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Katarune.Avatar.Editor
{
    // Local, versioned JSON from the AnimeStudio DynamicBoneArray export.
    internal static class NativeSpringImport
    {
        [Serializable] private class Packet
        {
            public int format;
            public string model, component;
            public Group[] groups;
        }
        [Serializable] private class Group
        {
            public string[] roots;
            public Channel[] channels;
            public State[] states;
        }
        [Serializable] private class State
        {
            public string[] names;
            public Channel[] channels;
            public float transitionA, transitionB;
        }
        [Serializable] private class Channel
        {
            public float scale;
            public Point[] keys;
        }
        [Serializable] private struct Point
        {
            public float time, value, inTangent, outTangent;
        }

        // Base accessory pose is authored separately from the shared body motion.
        // Only sample rotation on known auxiliary transforms; no events or components.
        internal static void ApplyStandby(Transform[] bones, AnimationClip standby)
        {
            if (!standby) return;
            var bindings = AnimationUtility.GetCurveBindings(standby)
                .Where(b => b.type == typeof(Transform) && b.propertyName.StartsWith("m_LocalRotation."))
                .ToLookup(b => b.path.Split('/').Last());
            var count = 0;
            foreach (var bone in bones)
            {
                var axes = bindings[bone.name].OrderBy(b => b.propertyName[^1]).ToArray();
                if (axes.Length != 4) continue;
                float Value(int index) => AnimationUtility.GetEditorCurve(standby, axes[index]).Evaluate(0);
                // Ordinal suffix order is w, x, y, z.
                var pose = new Quaternion(Value(1), Value(2), Value(3), Value(0));
                if (Mathf.Abs(Quaternion.Dot(pose, pose) - 1f) > .01f ||
                    !float.IsFinite(pose.w) || !(Quaternion.Angle(pose, bone.localRotation) < 60f)) continue;
                bone.localRotation = pose.normalized;
                count++;
            }
            Debug.Log($"NATIVE {standby.name} accessory rotations={count}");
        }

        private static AnimationCurve[] Curves(Channel[] channels)
        {
            if (channels == null || channels.Length != 4) throw new InvalidDataException("Missing spring channels");
            return channels.Select(c =>
            {
                if (c == null || !float.IsFinite(c.scale) || c.scale < 0 || c.scale > 2 ||
                    c.keys == null || c.keys.Length > 32) throw new InvalidDataException("Invalid spring curve");
                if (c.keys.Length == 0) return AnimationCurve.Constant(0, 1, c.scale);
                var previous = -1f;
                return new AnimationCurve(c.keys.Select(k =>
                {
                    if (!(k.time >= 0 && k.time <= 1 && k.time > previous && k.value >= 0 && k.value <= 1.01f &&
                        Mathf.Abs(k.inTangent) < 100 && Mathf.Abs(k.outTangent) < 100))
                        throw new InvalidDataException("Invalid spring key");
                    previous = k.time;
                    return new Keyframe(k.time, k.value * c.scale, k.inTangent * c.scale, k.outTangent * c.scale);
                }).ToArray());
            }).ToArray();
        }

        internal static void Apply(PrefabSpringProfile profile, string model, string file)
        {
            if (!File.Exists(file)) return;
            var packet = JsonUtility.FromJson<Packet>(File.ReadAllText(file));
            if (packet?.format != 1 || packet.model != model || packet.component != "DynamicBoneArray" ||
                packet.groups == null || packet.groups.Length > 64) throw new InvalidDataException("Invalid spring export");
            var used = new HashSet<string>();
            foreach (var group in packet.groups)
            {
                if (group?.roots == null || group.roots.Length == 0 || group.roots.Length > 128 ||
                    group.roots.Any(string.IsNullOrWhiteSpace) || group.states == null ||
                    group.states.Any(state => state?.names == null))
                    throw new InvalidDataException("Invalid spring group");
                var rest = Curves(group.channels);
                var gait = group.states.SingleOrDefault(s => s.names.Contains("Run") &&
                    s.names.Contains("Walk") && s.names.Contains("Sprint"));
                var moving = gait == null ? rest : Curves(gait.channels);
                if (gait != null && !(gait.transitionA >= 0 && gait.transitionA <= 5 &&
                    gait.transitionB >= 0 && gait.transitionB <= 5)) throw new InvalidDataException("Invalid spring transition");
                foreach (var root in group.roots)
                {
                    if (!used.Add(root)) throw new InvalidDataException("Duplicate spring root " + root);
                    // A shared fork is fixed. Distribute its tuning to each outgoing
                    // chain without letting several jobs rotate the same transform.
                    var matched = false;
                    for (int index = 0; index < profile.chains.Length; index++)
                    {
                        var joints = profile.chains[index].joints;
                        var first = Array.FindIndex(joints, b => b.name == root);
                        if (first < 0 && joints[0].parent.name != root) continue;
                        Bind(index, Mathf.Max(first, 0));
                        matched = true;
                    }
                    if (matched) ++profile.sourceRoots;
                    else Debug.LogWarning("No skinned spring chain for " + root);
                }

                void Bind(int index, int first)
                {
                    ref var chain = ref profile.chains[index];
                    if (chain.responses != null && chain.responses.Length != 0)
                        throw new InvalidDataException("Overlapping spring controls at " + chain.joints[0].name);
                    var last = chain.joints.Length - 2;
                    chain.responses = new PrefabSpringProfile.Response[last + 1];
                    chain.blendIn = gait?.transitionA ?? 0;
                    chain.blendOut = gait?.transitionB ?? 0;
                    var scale = chain.stiffness;
                    for (int i = first; i <= last; ++i)
                    {
                        float t = Mathf.InverseLerp(first, last, i);
                        // Source has no field labels. Preserve curve variation, not assumed solver units.
                        float Drag(AnimationCurve[] set) => Mathf.Clamp(set[0].Evaluate(t), .12f, .92f);
                        float Force(AnimationCurve[] set) => ChainForce(set, t, scale);
                        chain.responses[i] = new PrefabSpringProfile.Response {
                            drag = Drag(rest), movingDrag = Drag(moving),
                            stiffness = Force(rest), movingStiffness = Force(moving)
                        };
                    }
                }
            }
            Debug.Log($"NATIVE {model} dynamic roots={profile.sourceRoots}/{used.Count}");
        }

        private static float ChainForce(AnimationCurve[] set, float t, float scale) =>
            scale * Mathf.Clamp(set[1].Evaluate(t) + set[2].Evaluate(t), .35f, 1.8f);
    }
}
