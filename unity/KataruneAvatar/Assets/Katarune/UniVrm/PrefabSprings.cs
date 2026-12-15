using System;
using System.Linq;
using UniHumanoid;
using UniGLTF.SpringBoneJobs;
using UniGLTF.SpringBoneJobs.Blittables;
using UniGLTF.SpringBoneJobs.InputPorts;
using UnityEngine;

namespace Katarune.Avatar
{
    internal sealed class PrefabSprings : IDisposable
    {
        // A knee can pass between the discrete spring particles. Rotate the
        // front panel to clear the thigh capsule in the parent's bind frame.
        private readonly struct SkirtAnchor
        {
            private readonly Transform _bone;
            private readonly Quaternion _bind, _parentBind;
            private readonly float _left, _right, _length, _restAngle, _radius;

            internal SkirtAnchor(PrefabSpringProfile.Chain chain, Humanoid human, float thighRadius)
            {
                _bone = chain.joints[0];
                _bind = _bone.localRotation;
                _parentBind = _bone.parent.rotation;
                var tip = chain.joints[^1].position - _bone.position;
                _length = Mathf.Max(.001f, new Vector2(tip.y, tip.z).magnitude);
                _restAngle = Mathf.Atan2(tip.z, -tip.y);
                _radius = thighRadius + chain.radius;
                var side = Mathf.InverseLerp(human.LeftUpperLeg.position.x, human.RightUpperLeg.position.x,
                    chain.joints[1].position.x);
                // The centre panel spans both thighs. Either knee can raise it.
                _left = Mathf.Clamp01(2f * (1f - side));
                _right = Mathf.Clamp01(2f * side);
            }

            internal void Reset() => _bone.localRotation = _bind;

            private float Clearance(Quaternion toBind, Transform hip, Transform knee)
            {
                var thigh = toBind * (knee.position - hip.position);
                if (thigh.z <= 0f) return 0f;
                var forward = new Vector2(thigh.z, -thigh.y).normalized;
                var pivot = toBind * (_bone.position - hip.position);
                // Project the offset between the waistband and hip onto the
                // outward thigh normal before solving for the minimum angle.
                var gap = _radius - Vector2.Dot(new Vector2(pivot.y, pivot.z), forward);
                var angle = Mathf.Atan2(thigh.z, -thigh.y) + Mathf.Asin(Mathf.Clamp(gap / _length, -1f, 1f));
                return Mathf.Max(0f, angle - _restAngle);
            }

            internal void Apply(Humanoid human)
            {
                var toBind = _parentBind * Quaternion.Inverse(_bone.parent.rotation);
                var lift = Mathf.Max(_left * Clearance(toBind, human.LeftUpperLeg, human.LeftLowerLeg),
                    _right * Clearance(toBind, human.RightUpperLeg, human.RightLowerLeg));
                var axis = Quaternion.Inverse(_parentBind) * Vector3.right;
                _bone.localRotation = Quaternion.AngleAxis(-lift * Mathf.Rad2Deg, axis) * _bind;
            }
        }

        // Some rigs attach several outer skirt panels to one chest accessory.
        // Keep their shared seam in the same bind frame as the inner panels.
        private readonly struct WaistOverlay
        {
            private readonly Transform _bone;
            private readonly Vector3 _offset, _localPosition;
            private readonly Quaternion _rotation, _localRotation;

            internal WaistOverlay(Transform bone, Transform waist)
            {
                _bone = bone;
                _localPosition = bone.localPosition;
                _localRotation = bone.localRotation;
                _offset = waist.InverseTransformPoint(bone.position);
                _rotation = Quaternion.Inverse(waist.rotation) * bone.rotation;
            }

            internal void Apply(Transform waist) =>
                _bone.SetPositionAndRotation(waist.TransformPoint(_offset), waist.rotation * _rotation);

            internal void Reset() => _bone.SetLocalPositionAndRotation(_localPosition, _localRotation);
        }

        private readonly WaistOverlay[] _overlays;
        private readonly PrefabSpringProfile.Chain[] _hems;
        private readonly Transform[] _hemRoots;
        private readonly Quaternion[] _hemRotations;
        private bool _lifted;
        private readonly Humanoid _human;
        private readonly SkirtAnchor[] _anchors;
        private readonly Transform _root, _center;
        private readonly FastSpringBoneSpring[] _springs;
        private readonly PrefabSpringProfile.Chain[] _chains;
        private readonly float[] _weights;
        private FastSpringBoneBufferCombiner _combiner;
        private FastSpringBoneBuffer _buffer;
        private FastSpringBoneScheduler _scheduler;
        private Vector3 _lastPosition;
        private Quaternion _lastRotation;

        internal PrefabSprings(PrefabSpringProfile profile)
        {
            _root = profile.transform;
            _chains = profile.chains;
            _weights = new float[_chains.Length];
            _human = profile.GetComponent<Humanoid>();
            bool Front(PrefabSpringProfile.Chain c) =>
                c.kind == PrefabSpringProfile.Kind.Skirt && c.joints.Length >= 3 &&
                c.joints[1].position.z - _human.Hips.position.z > c.radius * 4f;
            var thigh = profile.volumes.FirstOrDefault(v => v.bone == _human.LeftUpperLeg);
            var thighRadius = thigh.bone ? thigh.radius * thigh.bone.lossyScale.magnitude / Mathf.Sqrt(3f) : 0f;
            _anchors = profile.chains.Where(Front).Select(c => new SkirtAnchor(c, _human, thighRadius)).ToArray();
            // Only long panels can reach the support plane in a crouch.
            _hems = _chains.Where(c => c.hemBone &&
                c.hemBone.TransformPoint(c.localHem).y < _human.LeftLowerLeg.position.y).ToArray();
            var skirtParents = _chains.Where(c => c.kind == PrefabSpringProfile.Kind.Skirt)
                .Select(c => c.joints[0].parent).ToArray();
            var attachments = _human.Spine && _human.Chest && skirtParents.Contains(_human.Spine)
                ? skirtParents.GroupBy(p => p)
                    .Where(g => g.Count() >= 2 && g.Key && g.Key.parent == _human.Chest && g.Key != _human.UpperChest)
                    .Select(g => g.Key).ToArray()
                : Array.Empty<Transform>();
            _overlays = attachments.Select(b => new WaistOverlay(b, _human.Spine)).ToArray();
            // A bow, its centre and its tails must lift at the same pivot.
            _hemRoots = _hems.Select(c => c.joints[0])
                .Select(b => attachments.Contains(b.parent) ? b.parent : b).Distinct().ToArray();
            _hemRotations = new Quaternion[_hemRoots.Length];
            var waist = _human.Spine ? _human.Spine : _human.Hips;
            _center = new GameObject("SpringCenter").transform;
            _center.SetParent(_root, false);
            var colliders = profile.volumes.Select(v => new FastSpringBoneCollider {
                Transform = v.bone,
                Collider = new BlittableCollider(radius: v.radius, tailOrNormal: v.localEnd,
                    colliderType: v.localEnd == Vector3.zero ? BlittableColliderType.Sphere : BlittableColliderType.Capsule)
            }).ToArray();
            _springs = profile.chains.Select(chain =>
            {
                // A chain may start at the waistband while the authored spring
                // only starts several joints below it. Its prefix stays animated.
                var first = chain.responses?.Length > 0
                    ? Array.FindIndex(chain.responses, r => r.stiffness > 0f) : 0;
                var front = Front(chain);
                first = Mathf.Max(first, front ? 1 : 0);
                return new FastSpringBoneSpring
                {
                    // Give layered cloth a common moving frame. A crouch during
                    // landing shouldn't accelerate every layer independently.
                    center = front ? chain.joints[0] : chain.kind == PrefabSpringProfile.Kind.Skirt ? waist : _center,
                    colliders = colliders,
                    joints = chain.joints.Skip(first).Select((bone, i) => new FastSpringBoneJoint {
                        Transform = bone,
                        DefaultLocalRotation = bone.localRotation,
                        Joint = Settings(chain, i + first, 0f)
                    }).ToArray()
                };
            }).ToArray();
        }

        private static BlittableJointMutable Settings(PrefabSpringProfile.Chain chain, int index, float blend)
        {
            var response = index < chain.responses?.Length ? chain.responses[index] : default;
            var imported = response.stiffness > 0;
            return new BlittableJointMutable(
                stiffnessForce: imported ? Mathf.Lerp(response.stiffness, response.movingStiffness, blend)
                    : chain.stiffness * Mathf.Lerp(1f, .62f, (float)index / (chain.joints.Length - 1)),
                dragForce: imported ? Mathf.Lerp(response.drag, response.movingDrag, blend) : chain.drag,
                gravityDir: Vector3.down, gravityPower: .055f, radius: chain.radius,
                angleLimitType: (float)AnglelimitTypes.Cone,
                angleLimit1: chain.limitDegrees * Mathf.Deg2Rad, angleLimitOffset: Quaternion.identity);
        }

        private void UpdateResponses(float delta, bool moving)
        {
            for (int i = 0; i < _chains.Length; i++)
            {
                var chain = _chains[i];
                var duration = moving ? chain.blendIn : chain.blendOut;
                if (duration <= 0f) continue;
                var blend = Mathf.MoveTowards(_weights[i], moving ? 1f : 0f, delta / duration);
                if (blend == _weights[i]) continue;
                _weights[i] = blend;
                for (int j = 0; j < chain.joints.Length - 1; j++)
                    _combiner.Combined.SetJointLevel(chain.joints[j], Settings(chain, j, blend));
            }
        }

        // Project the hem onto the sagittal plane. Rotate the long panels
        // together, so clearing the floor cannot swap their depth order.
        private void LiftHems(float floor)
        {
            var lift = 0f;
            foreach (var panel in _hems)
            {
                var pivot = panel.joints[0].position;
                var point = panel.hemBone.TransformPoint(panel.localHem);
                var clearance = pivot.y - floor - panel.radius;
                var down = pivot.y - point.y;
                if (down <= clearance || clearance <= 0f) continue;
                var back = Vector3.Dot(pivot - point, _root.forward);
                var reach = Mathf.Sqrt(down * down + back * back);
                var angle = Mathf.Acos(clearance / reach) - Mathf.Atan2(back, down);
                lift = Mathf.Max(lift, Mathf.Min(panel.limitDegrees, angle * Mathf.Rad2Deg));
            }
            if (lift <= 0f) return;
            _lifted = true;
            var tilt = Quaternion.AngleAxis(lift, _root.right);
            for (var i = 0; i < _hemRoots.Length; i++)
            {
                var bone = _hemRoots[i];
                _hemRotations[i] = bone.localRotation;
                bone.rotation = tilt * bone.rotation;
            }
        }

        // A render-only contact correction must not feed the next spring step.
        private void RestoreHems()
        {
            if (!_lifted) return;
            for (var i = 0; i < _hemRoots.Length; i++)
                _hemRoots[i].localRotation = _hemRotations[i];
            _lifted = false;
        }

        internal void Step(float delta, bool moving, float standingRootY)
        {
            if (delta <= 0) return;
            var position = _root.position;
            var rotation = _root.rotation;
            if (_buffer != null && (delta > .2f || (position - _lastPosition).sqrMagnitude > .64f ||
                Quaternion.Angle(rotation, _lastRotation) > 100f))
                Reset();

            RestoreHems();
            foreach (var overlay in _overlays) overlay.Apply(_human.Spine);
            foreach (var anchor in _anchors) anchor.Apply(_human);

            // Follow most of the translation, but leave room for inertia on
            // acceleration and keep the simulation frame independent of yaw.
            _center.SetPositionAndRotation(position * .9f, Quaternion.identity);
            if (_buffer == null)
            {
                _combiner = new FastSpringBoneBufferCombiner();
                _buffer = new FastSpringBoneBuffer(_root, _springs);
                _combiner.Register(_buffer, null);
                _scheduler = new FastSpringBoneScheduler(_combiner);
                Array.Clear(_weights, 0, _weights.Length);
            }
            else UpdateResponses(delta, moving);
            _lastPosition = position;
            _lastRotation = rotation;
            _scheduler.Schedule(Mathf.Min(delta, .05f)).Complete();
            LiftHems(position.y - standingRootY);
        }

        internal void Reset()
        {
            if (_buffer == null) return;
            Dispose();
            foreach (var overlay in _overlays) overlay.Reset();
            foreach (var anchor in _anchors) anchor.Reset();
            foreach (var spring in _springs)
                foreach (var joint in spring.joints)
                    joint.Transform.localRotation = joint.DefaultLocalRotation;
        }

        public void Dispose()
        {
            RestoreHems();
            _scheduler?.Dispose();
            _scheduler = null;
            _combiner = null;
            _buffer?.Dispose();
            _buffer = null;
        }
    }
}
