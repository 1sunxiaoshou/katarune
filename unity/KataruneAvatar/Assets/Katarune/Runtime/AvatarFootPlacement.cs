using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.Playables;

namespace Katarune.Avatar
{
    // Only the normalized control rig is edited. UniVRM performs the final skin writeback.
    internal sealed class AvatarFootPlacement
    {
        private readonly PackageMotionInstance _motion;
        private readonly Transform _hips;
        private readonly Leg _left, _right;
        private readonly float _pelvisLimit;
        private float _pelvisOffset;
        private Quaternion _lastRotation;
        private object _profile;
        private RigBuilder _builder;

        internal AvatarFootPlacement(PackageMotionInstance motion)
        {
            _motion = motion;
            _hips = motion.ControlBone(HumanBodyBones.Hips);
            _left = new Leg(motion, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg,
                HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes);
            _right = new Leg(motion, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg,
                HumanBodyBones.RightFoot, HumanBodyBones.RightToes);
            _pelvisLimit = motion.Grounding.maxPelvisOffset;
        }

        internal void Reset()
        {
            _left.Reset();
            _right.Reset();
            _pelvisOffset = 0f;
            _profile = null;
        }

        internal static bool Probe(Vector3 point, float range, out RaycastHit hit)
        {
            // The avatar uses Ignore Raycast. Triggers and wall faces are not support surfaces.
            return Physics.Raycast(point + Vector3.up * range, Vector3.down, out hit, 2f * range,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.normal.y >= .707f;
        }

        internal static float Contact(float phase, float[] interval)
        {
            var span = Mathf.Repeat(interval[1] - interval[0], 1f);
            var elapsed = Mathf.Repeat(phase - interval[0], 1f);
            var edge = Mathf.Min(elapsed, span - elapsed);
            return Mathf.SmoothStep(0f, 1f, edge / Mathf.Min(.04f, span * .25f));
        }

        internal void Apply(Transform root, float dt)
        {
            var gait = _motion.Gait;
            var stance = _motion.Stance;
            var stride = gait?.stride;
            if (stance == null && !(stride?.cycleMeters > 0))
            {
                Reset();
                return;
            }
            if (_builder == null)
            {
                // Bind the normalized control hierarchy, leaving the VRM Humanoid animator alone.
                _hips.gameObject.AddComponent<RigTransform>();
                var rig = Child(_hips.parent, "Foot placement").gameObject.AddComponent<Rig>();
                _left.Bind(rig);
                _right.Bind(rig);
                _builder = Build(rig);
            }
            var profile = (object)stance ?? stride;
            if (profile != _profile)
            {
                _left.Release();
                _right.Release();
                _profile = profile;
            }
            else if (!_lastRotation.Equals(root.rotation))
            {
                // Showcase dragging explicitly turns the whole body about the capsule.
                // Carry both planted points through the turn instead of twisting the knees.
                var turn = root.rotation * Quaternion.Inverse(_lastRotation);
                _left.Turn(root.position, turn);
                _right.Turn(root.position, turn);
            }
            _lastRotation = root.rotation;
            var phase = _motion.GaitPhase;
            var left = stance != null ? stance.left : Contact(phase, stride.left);
            var right = stance != null ? stance.right : Contact(phase, stride.right);
            var plane = root.position.y - _motion.Body.standingRootY;
            var blend = _motion.BodyBlend;
            var response = 1f - Mathf.Exp(-24f * dt);
            _left.Prepare(plane, left, blend, gait != null, response);
            _right.Prepare(plane, right, blend, gait != null, response);

            // Lower the hips just enough for the supporting leg to reach the goal.
            var target = Mathf.Min(_left.PelvisLimit, _right.PelvisLimit);
            target = Mathf.Max(-_pelvisLimit, target);
            // A late descent leaves a stretched leg above its foothold. Ease the recovery instead.
            _pelvisOffset = target < _pelvisOffset ? target : Mathf.Lerp(_pelvisOffset, target, response);
            _hips.position += Vector3.up * _pelvisOffset;
            _left.SetGoal(root.forward, _pelvisOffset);
            _right.SetGoal(root.forward, _pelvisOffset);
            _builder.Evaluate(dt);
        }

        private sealed class Leg
        {
            private readonly Transform _upper, _lower, _foot, _toes;
            private readonly Vector3 _thigh, _shin, _toeJoint;
            private readonly float _length, _width, _range;
            private readonly Vector3 _heel, _ball, _tip;
            private Vector3 _normal = Vector3.up;
            private Vector3 _target, _anchor;
            private Quaternion _rotation;
            private Transform _surface;
            private float _weight, _minimumY;
            private bool _active;
            private TwoBoneIKConstraint _constraint;
            internal void Bind(Rig rig) => _constraint = BindLeg(rig, _upper, _lower, _foot);
            internal float PelvisLimit { get; private set; }

            internal Leg(PackageMotionInstance motion, HumanBodyBones thigh, HumanBodyBones shin,
                HumanBodyBones ankle, HumanBodyBones toes)
            {
                _upper = motion.ControlBone(thigh);
                _lower = motion.ControlBone(shin);
                _foot = motion.ControlBone(ankle);
                _toes = motion.ControlBone(toes);
                _thigh = motion.RestOffset(thigh, shin);
                _shin = motion.RestOffset(shin, ankle);
                _toeJoint = _toes ? motion.RestOffset(ankle, toes) : Vector3.zero;
                _length = _thigh.magnitude + _shin.magnitude;
                var shoe = motion.Grounding;
                _width = shoe.halfWidth;
                _range = shoe.maxPelvisOffset + .07f;
                _heel = new Vector3(0, -shoe.ankleHeight, -shoe.heel);
                _ball = new Vector3(0, -shoe.ankleHeight + .5f * shoe.toeLift, shoe.toe * .5f);
                _tip = new Vector3(0, -shoe.ankleHeight + shoe.toeLift, shoe.toe);
            }

            internal void Release() => _surface = null;

            internal void Turn(Vector3 pivot, Quaternion turn)
            {
                if (!_surface) return;
                var point = pivot + turn * (_surface.TransformPoint(_anchor) - pivot);
                _anchor = _surface.InverseTransformPoint(point);
            }

            internal void Reset()
            {
                Release();
                _normal = Vector3.up;
                _active = false;
            }

            internal void Prepare(float plane, float contact, float blend, bool moving, float response)
            {
                PelvisLimit = 0;
                _active = false;
                if (!moving && contact <= 0f) { Release(); return; }

                // Humanoid retargeting may stretch its sampler, but VRM only copies limb
                // rotations. Compute reach and foot positions with the model's real lengths.
                _lower.localPosition = _thigh;
                _foot.localPosition = _shin;
                var ankle = _foot.position;
                var toeRotation = _toes ? _toes.localRotation : Quaternion.identity;
                var ball = _toeJoint + toeRotation * (_ball - _toeJoint);
                var tip = _toeJoint + toeRotation * (_tip - _toeJoint);
                var pivot = ankle + _foot.rotation * ball;
                var probe = new Vector3(pivot.x, plane, pivot.z);
                if (!Probe(probe, _range, out var ground)) { Reset(); return; }

                // A step down is a valid target. Fade only when the pose itself lifts the foot.
                var height = pivot.y - plane;
                if (!moving) contact *= 1f - Mathf.SmoothStep(0f, 1f, (height - .04f) / .05f);
                _weight = contact * blend;
                _normal = Vector3.Slerp(_normal, ground.normal, response);
                var tilt = Quaternion.Slerp(Quaternion.identity, Quaternion.RotateTowards(Quaternion.identity,
                    Quaternion.FromToRotation(Vector3.up, _normal), 35f), _weight);
                _rotation = tilt * _foot.rotation;

                // Store the contact in support-local space so moving floors carry the foot.
                var offset = Vector3.zero;
                if (_weight <= .001f || blend < .9f) Release();
                else
                {
                    if (_surface != ground.transform)
                    {
                        _surface = ground.transform;
                        _anchor = _surface.InverseTransformPoint(pivot);
                    }
                    offset = Vector3.ProjectOnPlane(_surface.TransformPoint(_anchor) - pivot, Vector3.up);
                    // Let an overstretched contact slide instead of snapping to the source pose.
                    offset = Vector3.ClampMagnitude(offset, _length * .2f) * _weight;
                }

                var origin = ankle + offset;
                var heelPoint = origin + _rotation * _heel;
                var ballPoint = origin + _rotation * ball;
                var tipPoint = origin + _rotation * tip;
                var side = _rotation * Vector3.right * _width;
                // Check the actual heights under the shoe, including a toe rolling off a ledge.
                var lift = float.NegativeInfinity;
                Check(heelPoint, side * .55f, .001f, plane, ref lift);
                Check(ballPoint, side, .0005f, plane, ref lift);
                Check(tipPoint, side * .4f, .001f, plane, ref lift);
                if (!float.IsFinite(lift)) { Release(); return; }
                lift = Mathf.Clamp(lift, -_range, _range);
                _target = origin + Vector3.up * (lift * _weight);
                // Preserve clearance through starts, abrupt stops and transitions back to idle.
                // Only the pull toward a lower surface should fade with the pose.
                _minimumY = origin.y + lift;
                _active = true;
                var delta = _target - _upper.position;
                var horizontal = delta.x * delta.x + delta.z * delta.z;
                var reach = Mathf.Sqrt(Mathf.Max(0f, _length * _length - horizontal));
                PelvisLimit = Mathf.Min(0f, delta.y + reach - .0005f) * _weight;
            }

            private void Check(Vector3 center, Vector3 halfWidth, float rounding, float plane, ref float lift)
            {
                if (!Probe(new Vector3(center.x, plane, center.z), _range, out var hit)) return;
                var normal = hit.normal;
                var edge = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(halfWidth, normal)) - rounding);
                lift = Mathf.Max(lift, (Vector3.Dot(hit.point - center, normal) + edge) / normal.y);
            }

            internal void SetGoal(Vector3 forward, float pelvisOffset)
            {
                _constraint.weight = _active ? 1f : 0f;
                if (!_active) return;
                var goal = _target + Vector3.up * (pelvisOffset * (1f - _weight));
                // A swinging leg follows the pelvis until its sole would clip the ground.
                goal.y = Mathf.Max(goal.y, _minimumY);
                SetTarget(_constraint, goal, _rotation, forward);
            }
        }

        private static Transform Child(Transform parent, string name)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        internal static RigBuilder Build(Rig rig)
        {
            var builder = rig.transform.parent.gameObject.AddComponent<RigBuilder>();
            // Evaluate exactly once between package sampling and UniVRM writeback.
            builder.enabled = false;
            builder.layers.Add(new RigLayer(rig));
            if (!builder.Build()) throw new System.InvalidOperationException("Cannot bind foot placement constraints.");
            builder.graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            return builder;
        }

        internal static TwoBoneIKConstraint BindLeg(Rig rig, Transform hip, Transform knee, Transform foot)
        {
            // The package sampler writes the scene pose outside this graph.
            hip.gameObject.AddComponent<RigTransform>();
            knee.gameObject.AddComponent<RigTransform>();
            foot.gameObject.AddComponent<RigTransform>();
            var constraint = Child(rig.transform, foot.name + " IK").gameObject.AddComponent<TwoBoneIKConstraint>();
            // Runtime AddComponent does not invoke the editor Reset callback for IK weights.
            constraint.Reset();
            var data = constraint.data;
            data.root = hip;
            data.mid = knee;
            data.tip = foot;
            data.target = Child(constraint.transform, "Target");
            data.hint = Child(constraint.transform, "Knee hint");
            constraint.data = data;
            return constraint;
        }

        internal static void SetTarget(TwoBoneIKConstraint constraint, Vector3 goal, Quaternion rotation, Vector3 forward)
        {
            var data = constraint.data;
            data.target.SetPositionAndRotation(goal, rotation);
            var hip = data.root.position;
            var bend = Vector3.ProjectOnPlane(data.mid.position - hip, data.tip.position - hip);
            data.hint.position = hip + (bend.sqrMagnitude < 1e-6f ? forward : bend.normalized);
        }
    }
}
