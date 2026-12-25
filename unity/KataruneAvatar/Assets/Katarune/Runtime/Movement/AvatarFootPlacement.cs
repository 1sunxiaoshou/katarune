using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.Playables;

namespace Katarune.Avatar
{
    // Only the normalized control rig is edited. UniVRM performs the final skin writeback.
    internal sealed class AvatarFootPlacement
    {
        private readonly PackageMotionInstance _motion;
        private readonly Transform _hips, _spine;
        private readonly Leg _left, _right;
        private readonly float _pelvisLimit;
        private float _pelvisOffset, _grade;
        private RigBuilder _builder;

        internal AvatarFootPlacement(PackageMotionInstance motion)
        {
            _motion = motion;
            _hips = motion.ControlBone(HumanBodyBones.Hips);
            _spine = motion.ControlBone(HumanBodyBones.Spine);
            _left = new Leg(motion, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg,
                HumanBodyBones.LeftFoot);
            _right = new Leg(motion, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg,
                HumanBodyBones.RightFoot);
            _pelvisLimit = motion.Grounding.maxPelvisOffset;
        }

        internal void Reset()
        {
            _pelvisOffset = _grade = 0f;
            _left.Reset();
            _right.Reset();
        }

        // The animation lifts the ankle relative to its calibrated standing height.
        internal static float Contact(float lift) => 1f - Mathf.SmoothStep(0f, 1f, lift);

        internal void Apply(Transform root, float dt, float grade)
        {
            var walking = _motion.MovingOnGround;
            var stance = _motion.Stance;
            if (stance == null && !walking)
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
            // A synchronized correction over this frame's sampled pose. Keep the
            // controller and the camera on the support surface, independent of IK.
            _grade = Mathf.MoveTowards(_grade, !walking ? 0f : Mathf.Clamp(grade, -.6f, .6f), dt * 4f);
            if (!_motion.HasInclinePose && _spine != null && Mathf.Abs(_grade) > .001f)
                _spine.rotation = Quaternion.AngleAxis(_grade * 14f, root.right) * _spine.rotation;
            var plane = root.position.y - _motion.Body.standingRootY;
            var left = _left.Prepare(plane, stance?.left ?? 1f, root.forward, _grade, dt);
            var right = _right.Prepare(plane, stance?.right ?? 1f, root.forward, _grade, dt);
            var drop = Mathf.Clamp(Mathf.Min(left, right), -_pelvisLimit, 0f);
            _pelvisOffset = Mathf.Lerp(_pelvisOffset, drop, 1f - Mathf.Exp(-24f * dt));
            _hips.position += Vector3.up * _pelvisOffset;
            _builder.Evaluate(dt);
        }

#if UNITY_EDITOR
        internal Transform LeftTarget => _left.Target;
        internal Transform RightTarget => _right.Target;
#endif
        private sealed class Leg
        {
            private readonly Transform _upper, _lower, _foot;
            private readonly Vector3 _thigh, _shin;
            private readonly float _ankleHeight, _range;
            private TwoBoneIKConstraint _constraint;
#if UNITY_EDITOR
            internal Transform Target => _constraint && _constraint.weight > 0f ? _constraint.data.target : null;
#endif
            private float _surfaceOffset;

            internal void Reset()
            {
                _surfaceOffset = 0f;
                if (_constraint) _constraint.weight = 0f;
            }

            internal Leg(PackageMotionInstance motion, HumanBodyBones thigh, HumanBodyBones shin, HumanBodyBones ankle)
            {
                _upper = motion.ControlBone(thigh);
                _lower = motion.ControlBone(shin);
                _foot = motion.ControlBone(ankle);
                _thigh = motion.RestOffset(thigh, shin);
                _shin = motion.RestOffset(shin, ankle);
                _ankleHeight = motion.Grounding.ankleHeight;
                _range = motion.Grounding.maxPelvisOffset + .07f;
            }

            internal void Bind(Rig rig) => _constraint = BindLeg(rig, _upper, _lower, _foot);

            internal float Prepare(float plane, float blend, Vector3 forward, float grade, float dt)
            {
                _constraint.weight = 0f;
                if (blend <= 0f)
                {
                    Reset();
                    return 0f;
                }
                // UniVRM copies limb rotations, so sample with the model's own bone lengths.
                _lower.localPosition = _thigh;
                _foot.localPosition = _shin;
                var ankle = _foot.position;
                var lift = Mathf.Max(0f, ankle.y - plane - _ankleHeight);
                var contact = Contact(lift / (_ankleHeight * 2f));
                var incline = Mathf.Clamp01(Mathf.Abs(grade) * 3f);
                var reach = _range + incline * .24f;
                var origin = new Vector3(ankle.x, plane + reach, ankle.z);
                if (!Physics.Raycast(origin, Vector3.down, out var hit, 2f * reach,
                    AvatarImmersiveBackdrop.VisibleSurfaceMask, QueryTriggerInteraction.Ignore) || hit.normal.y < .5f)
                {
                    Reset();
                    return 0f;
                }
                // Maintain swing clearance on a rise. Smooth the tread discontinuity
                // per foot, without using the ankle height as a new root position.
                var offset = hit.point.y - plane;
                _surfaceOffset = Mathf.MoveTowards(_surfaceOffset, offset, dt * (2f + incline * 2f));
                // The incline pose already lifts the swing foot. Only resolve the
                // remaining tread penetration, without adding the rise a second time.
                var floor = plane + _surfaceOffset + _ankleHeight;
                var clearance = Mathf.SmoothStep(0f, 1f, (_surfaceOffset - lift) / .04f);
                var weight = blend * Mathf.Max(contact, clearance);
                if (weight <= 0f) return 0f;
                var goal = ankle;
                goal.y = floor + Mathf.Max(0f, lift - Mathf.Max(0f, _surfaceOffset));
                var tilt = Quaternion.FromToRotation(_foot.up, hit.normal);
                SetTarget(_constraint, goal, Quaternion.Slerp(_foot.rotation, tilt * _foot.rotation, contact), forward);
                _constraint.weight = weight;
                return _surfaceOffset * contact * blend;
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
