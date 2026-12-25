using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Katarune.Avatar
{
    // All motion formats write the same rig. The mixer owns the snapshots
    // across a transition, and restores bones outside the sampled layer.
    internal sealed class PoseLayerMixer
    {
        internal sealed class LayerBlend
        {
            public Quaternion[] From, Cache;
            public Vector3[] Positions, FromPositions;
            public float Time, Seconds;
            public bool Additive;
            public string ActionId, InstanceId;
            public PackageActionPhase Phase;
        }

        private readonly IReadOnlyList<Transform> _bones;
        private readonly IReadOnlyList<HumanBodyBones> _ids;
        private readonly Quaternion[] _rotations;
        private readonly Vector3[] _positions;
        private readonly LayerBlend[] _layers = new LayerBlend[3];

        internal LayerBlend this[int index] => _layers[index];

        internal PoseLayerMixer(IReadOnlyList<Transform> bones, IReadOnlyList<HumanBodyBones> ids)
        {
            _bones = bones;
            _ids = ids;
            _rotations = new Quaternion[bones.Count];
            _positions = new Vector3[bones.Count];
            Capture();
            for (var i = 0; i < _layers.Length; i++)
                _layers[i] = new LayerBlend {
                    From = _rotations.ToArray(), Cache = _rotations.ToArray(),
                    Positions = _positions.ToArray(), FromPositions = _positions.ToArray()
                };
        }

        internal void ResetFromCurrentPose()
        {
            foreach (var state in _layers)
                for (var i = 0; i < _bones.Count; i++)
                {
                    state.From[i] = state.Cache[i] = _bones[i].localRotation;
                    state.Positions[i] = state.FromPositions[i] = _bones[i].localPosition;
                }
        }

        internal void Capture()
        {
            for (var i = 0; i < _bones.Count; i++)
            {
                _rotations[i] = _bones[i].localRotation;
                _positions[i] = _bones[i].localPosition;
            }
        }

        internal float ApplyBody(float deltaTime, bool alreadyMixed)
        {
            var body = _layers[0];
            body.Time = Mathf.Min(body.Seconds, body.Time + deltaTime);
            var weight = !alreadyMixed && body.Seconds > 0f ? body.Time / body.Seconds : 1f;
            for (var i = 0; i < _bones.Count; i++)
            {
                var bone = _bones[i];
                bone.localRotation = body.Cache[i] = Quaternion.Slerp(body.From[i], bone.localRotation, weight);
                bone.localPosition = body.Positions[i] = Vector3.Lerp(body.FromPositions[i], bone.localPosition, weight);
            }
            return weight;
        }

        internal void ApplyOverlay(PackageActionLayer layer, float deltaTime, bool sampled, Quaternion[] reference)
        {
            var state = _layers[(int)layer];
            state.Time = Mathf.Min(state.Seconds, state.Time + deltaTime);
            var weight = state.Seconds > 0f ? state.Time / state.Seconds : 1f;
            for (var i = 0; i < _bones.Count; i++)
            {
                var bone = _bones[i];
                var basis = _rotations[i];
                if (!ContainsBone(layer, _ids[i])) bone.localRotation = basis;
                else
                {
                    var contribution = !sampled ? (state.Additive ? Quaternion.identity : basis)
                        : state.Additive ? Quaternion.Inverse(reference[i]) * bone.localRotation : bone.localRotation;
                    state.Cache[i] = Quaternion.Slerp(state.From[i], contribution, weight);
                    bone.localRotation = state.Additive ? basis * state.Cache[i] : state.Cache[i];
                }
                bone.localPosition = _positions[i];
            }
        }

        internal static bool ContainsBone(PackageActionLayer layer, HumanBodyBones bone)
        {
            if (layer == PackageActionLayer.Body) return true;
            if (bone == HumanBodyBones.LastBone) return false;
            if (layer == PackageActionLayer.Head) return bone == HumanBodyBones.Neck || bone == HumanBodyBones.Head;
            return bone != HumanBodyBones.Hips && bone != HumanBodyBones.LeftUpperLeg && bone != HumanBodyBones.RightUpperLeg
                && bone != HumanBodyBones.LeftLowerLeg && bone != HumanBodyBones.RightLowerLeg && bone != HumanBodyBones.LeftFoot && bone != HumanBodyBones.RightFoot
                && bone != HumanBodyBones.LeftToes && bone != HumanBodyBones.RightToes && bone != HumanBodyBones.LeftEye && bone != HumanBodyBones.RightEye && bone != HumanBodyBones.Jaw;
        }
    }
}
