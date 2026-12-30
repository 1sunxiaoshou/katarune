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
            public Vector3[] Positions, FromPositions, Scales, FromScales;
            public float Time, Seconds;
            public bool Additive;
            public string ActionId, InstanceId;
            public PackageActionPhase Phase;
        }

        private readonly IReadOnlyList<Transform> _bones;
        private readonly IReadOnlyList<HumanBodyBones> _ids;
        private readonly IReadOnlyList<HumanBodyBones> _overlayIds;
        private readonly Quaternion[] _rotations;
        private readonly Vector3[] _positions;
        private readonly Vector3[] _bodyScales, _fromScales;
        private readonly LayerBlend[] _layers = new LayerBlend[3];
        private bool _returnToIdle;

        internal LayerBlend this[int index] => _layers[index];
        internal bool ReturningToIdle => _returnToIdle && _layers[0].Time < _layers[0].Seconds;
        internal float BodyWeight
        {
            get
            {
                var body = _layers[0];
                var t = body.Seconds > 0f ? Mathf.Clamp01(body.Time / body.Seconds) : 1f;
                return _returnToIdle ? Mathf.SmoothStep(0f, 1f, t) : t;
            }
        }

        internal PoseLayerMixer(IReadOnlyList<Transform> bones, IReadOnlyList<HumanBodyBones> ids,
            IReadOnlyList<HumanBodyBones> overlayIds = null)
        {
            _bones = bones;
            _ids = ids;
            _overlayIds = overlayIds ?? ids;
            _rotations = new Quaternion[bones.Count];
            _positions = new Vector3[bones.Count];
            _bodyScales = new Vector3[bones.Count];
            _fromScales = new Vector3[bones.Count];
            Capture();
            ResetScales();
            for (var i = 0; i < _layers.Length; i++)
                _layers[i] = new LayerBlend {
                    From = _rotations.ToArray(), Cache = _rotations.ToArray(),
                    Positions = _positions.ToArray(), FromPositions = _positions.ToArray(),
                    Scales = _bodyScales.ToArray(), FromScales = _bodyScales.ToArray()
                };
        }

        internal void ResetFromCurrentPose()
        {
            ResetScales();
            foreach (var state in _layers)
                for (var i = 0; i < _bones.Count; i++)
                {
                    state.From[i] = state.Cache[i] = _bones[i].localRotation;
                    state.Positions[i] = state.FromPositions[i] = _bones[i].localPosition;
                    state.Scales[i] = state.FromScales[i] = _bones[i].localScale;
                }
        }

        private void ResetScales()
        {
            for (var i = 0; i < _bones.Count; i++)
                if (_ids[i] == HumanBodyBones.LastBone)
                    _fromScales[i] = _bodyScales[i] = _bones[i].localScale;
        }

        internal void BeginTransition(PackageActionLayer layer, bool returnToIdle)
        {
            var state = _layers[(int)layer];
            state.Cache.CopyTo(state.From, 0);
            state.Positions.CopyTo(state.FromPositions, 0);
            state.Scales.CopyTo(state.FromScales, 0);
            state.Time = 0f;
            if (layer != PackageActionLayer.Body) return;
            _bodyScales.CopyTo(_fromScales, 0);
            _returnToIdle = returnToIdle;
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
            // Locomotion can mix its own clips, but its graph has no outgoing
            // performance pose when it takes over from the action lane.
            var weight = alreadyMixed && !ReturningToIdle ? 1f : BodyWeight;
            for (var i = 0; i < _bones.Count; i++)
            {
                var bone = _bones[i];
                bone.localRotation = body.Cache[i] = Quaternion.Slerp(body.From[i], bone.localRotation, weight);
                bone.localPosition = body.Positions[i] = Vector3.Lerp(body.FromPositions[i], bone.localPosition, weight);
                if (_ids[i] == HumanBodyBones.LastBone)
                {
                    var target = bone.localScale;
                    var scale = weight >= 1f ? target : Vector3.Lerp(_fromScales[i], target, weight);
                    if (!scale.Equals(target)) bone.localScale = scale;
                    _bodyScales[i] = scale;
                }
            }
            return weight;
        }

        internal void ApplyOverlay(PackageActionLayer layer, float deltaTime, bool sampled, Quaternion[] reference,
            bool includeAuxiliary = false)
        {
            var state = _layers[(int)layer];
            state.Time = Mathf.Min(state.Seconds, state.Time + deltaTime);
            var weight = state.Seconds > 0f ? state.Time / state.Seconds : 1f;
            for (var i = 0; i < _bones.Count; i++)
            {
                var bone = _bones[i];
                var basis = _rotations[i];
                var isAux = _ids[i] == HumanBodyBones.LastBone;
                if (!ContainsBone(layer, _overlayIds[i]))
                {
                    bone.localRotation = basis;
                    bone.localPosition = _positions[i];
                    if (sampled && isAux && !bone.localScale.Equals(_bodyScales[i]))
                        bone.localScale = _bodyScales[i];
                    continue;
                }
                var active = sampled && (!isAux || includeAuxiliary);
                var contribution = !active ? (state.Additive ? Quaternion.identity : basis)
                    : state.Additive ? Quaternion.Inverse(reference[i]) * bone.localRotation : bone.localRotation;
                state.Cache[i] = Quaternion.Slerp(state.From[i], contribution, weight);
                bone.localRotation = state.Additive ? basis * state.Cache[i] : state.Cache[i];
                if (isAux && !state.Additive)
                {
                    state.Positions[i] = Vector3.Lerp(state.FromPositions[i], active ? bone.localPosition : _positions[i], weight);
                    bone.localPosition = state.Positions[i];
                    var scale = Vector3.Lerp(state.FromScales[i], active ? bone.localScale : _bodyScales[i], weight);
                    state.Scales[i] = scale;
                    if (!bone.localScale.Equals(scale)) bone.localScale = scale;
                }
                else
                {
                    bone.localPosition = _positions[i];
                    if (sampled && isAux && !bone.localScale.Equals(_bodyScales[i]))
                        bone.localScale = _bodyScales[i];
                }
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
