using System.Collections.Generic;
using System.Linq;
using UniHumanoid;
using UnityEngine;

namespace Katarune.Avatar
{
    // Only evaluate matching secondary joints. Never bind source clips to the visible model.
    internal sealed class AccessoryPose
    {
        private struct Local
        {
            internal Vector3 position, scale;
            internal Quaternion rotation;
            internal Local(Transform bone)
            {
                position = bone.localPosition;
                rotation = bone.localRotation;
                scale = bone.localScale;
            }
            internal void Write(Transform bone)
            {
                bone.SetLocalPositionAndRotation(position, rotation);
                bone.localScale = scale;
            }
            internal static Local Blend(Local a, Local b, float t) => new() {
                position = Vector3.Lerp(a.position, b.position, t),
                scale = Vector3.Lerp(a.scale, b.scale, t),
                rotation = Quaternion.Slerp(a.rotation, b.rotation, t)
            };
        }

        private sealed class Joint
        {
            internal Transform bone;
            internal string path, alias;
            internal Local rest, mixed, from, last;
            internal float weight;
            internal bool dirty;

            internal bool TrySample(AvatarSourceTracks.Part part, AvatarSourceTracks.Frame t, out Local pose)
            {
                pose = rest;
                var c = part.Find(path, alias);
                if (c == null) return false;
                if (c.HasRotation)
                {
                    var q = c.Rotation(t);
                    if (!(Quaternion.Dot(q, q) > 1e-8f)) return false;
                    pose.rotation = q.normalized;
                }
                var p = rest.position;
                var s = rest.scale;
                pose.position = new Vector3(c.At(4, t, p.x), c.At(5, t, p.y), c.At(6, t, p.z));
                pose.scale = new Vector3(c.At(7, t, s.x), c.At(8, t, s.y), c.At(9, t, s.z));
                return float.IsFinite(pose.position.sqrMagnitude) && float.IsFinite(pose.scale.sqrMagnitude) &&
                    float.IsFinite(pose.rotation.w);
            }
        }

        private readonly AvatarSourceTracks _standby;
        private readonly Joint[] _joints;
        private bool _initialized, _dance;
        private int _change;
        private float _danceFade = 1f;
        internal int MatchedBones => _standby ? _joints.Count(j => _standby.parts[0].Find(j.path, j.alias) != null) : 0;
        internal int ActiveBones { get; private set; }

        internal AccessoryPose(Humanoid humanoid, AvatarSourceTracks standby)
        {
            _standby = standby;
            var skeleton = humanoid.Hips.parent;
            string PathOf(Transform bone) => bone == skeleton ? bone.name : PathOf(bone.parent) + "/" + bone.name;
            var human = humanoid.BoneMap.Select(p => p.Item1).ToHashSet();
            // The Humanoid rig owns the body, including ancestors of its bones.
            // The source clip owns all other skinned branches that match by path.
            var reserved = new HashSet<Transform>();
            foreach (var mapped in human)
                for (var b = mapped; b && b != skeleton; b = b.parent) reserved.Add(b);
            var candidates = new HashSet<Transform>();
            foreach (var skin in humanoid.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            foreach (var weighted in skin.bones)
            {
                if (!weighted || !weighted.IsChildOf(skeleton)) continue;
                for (var b = weighted; b && b != skeleton && !reserved.Contains(b); b = b.parent)
                    candidates.Add(b);
            }
            var joints = new List<Joint>();
            foreach (var bone in candidates)
            {
                var path = PathOf(bone);
                var rest = new Local(bone);
                joints.Add(new Joint {
                    bone = bone, rest = rest, last = rest,
                    path = path, alias = "path_" + unchecked((uint)Animator.StringToHash(path))
                });
            }
            _joints = joints.GroupBy(j => j.alias).Where(g => g.Count() == 1).Select(g => g.Single()).ToArray();
        }

        private void Sample(AvatarSourceTracks.Part part, float time, float weight)
        {
            if (!(weight > 0f)) return;
            var frame = new AvatarSourceTracks.Frame(part.times, time);
            foreach (var j in _joints)
            {
                if (!j.TrySample(part, frame, out var pose)) continue;
                j.weight += weight;
                j.mixed = j.weight == weight ? pose : Local.Blend(j.mixed, pose, weight / j.weight);
            }
        }

        internal void Apply(PackageMotionInstance motion, float delta)
        {
            if (motion == null) return;
            foreach (var j in _joints) j.weight = 0f;
            if (!motion.DanceActive)
            foreach (var input in motion.AccessorySamples)
            {
                var tracks = input.tracks ? input.tracks : _standby;
                if (!tracks) continue;
                var t = input.time;
                int i = tracks.Locate(ref t);
                // An entrance can cut abruptly between the loop and exit.
                float partWeight = i == 0 ? 1f : Mathf.SmoothStep(0f, 1f, t / .1f);
                if (partWeight < 1f)
                {
                    var previous = tracks.parts[i - 1];
                    Sample(previous, previous.seconds, input.weight * (1f - partWeight));
                }
                Sample(tracks.parts[i], t, input.weight * partWeight);
            }
            bool danceChanged = _dance != motion.DanceActive;
            bool changed = !_initialized || _change != motion.AccessoryChange || danceChanged;
            _dance = motion.DanceActive;
            _danceFade = danceChanged ? 0f : Mathf.Min(1f, _danceFade + delta / .16f);
            _change = motion.AccessoryChange;
            float blend = Mathf.Min(_danceFade, motion.AccessoryBlend);
            ActiveBones = 0;
            foreach (var j in _joints)
            {
                if (changed) j.from = _initialized ? j.last : j.rest;
                var target = j.weight > 0f ? Local.Blend(j.rest, j.mixed, Mathf.Clamp01(j.weight)) : j.rest;
                if (j.weight > 0f) ++ActiveBones;
                j.last = blend >= 1f ? target : Local.Blend(j.from, target, blend);
                bool active = j.weight > 0f || blend < 1f;
                if (active || j.dirty)
                {
                    j.last.Write(j.bone);
                    j.dirty = active;
                }
            }
            _initialized = true;
        }

        internal void Reset()
        {
            foreach (var j in _joints)
            {
                if (!j.dirty) continue;
                j.rest.Write(j.bone);
                j.last = j.rest;
                j.dirty = false;
            }
            _initialized = false;
            ActiveBones = 0;
        }
    }
}
