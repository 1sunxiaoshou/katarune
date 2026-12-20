using UnityEngine;

namespace Katarune.Avatar
{
    // Original Avatar rigs. The ankle axes differ from the VRM control rig.
    // Keep all local translations, the authored bend plane and the shoe rotation.
    internal sealed class OriginalFootPlacement
    {
        private readonly PackageMotionInstance _motion;
        private readonly Leg _left, _right;
        private readonly GroundPhysicsProfile _physics;

        internal OriginalFootPlacement(PackageMotionInstance motion, GroundPhysicsProfile physics)
        {
            _motion = motion;
            _physics = physics;
            _left = new Leg(motion, true);
            _right = new Leg(motion, false);
        }

        internal void Reset()
        {
            _left.Reset();
            _right.Reset();
        }

        internal void Apply(Transform root, float dt)
        {
            var key = _motion.Ground?.Key ?? _motion.MovementTransition ?? _motion.BodyActionKey ?? "idle";
            var seconds = _motion.Ground?.Active == true ? _motion.Ground.Seconds
                : _motion.MovementTransition != null ? _motion.TransitionTime : _motion.BodyActionSeconds;
            if (key is not ("idle" or "walk" or "run" or "sprint" or "run-start" or "sprint-start"
                or "run-to-walk" or "sprint-to-run" or "walk-stop-left" or "walk-stop-right"
                or "run-stop-left" or "run-stop-right" or "sprint-stop-left" or "sprint-stop-right"
                or "land-low" or "land-high" or "land-run" or "land-sprint"))
            {
                Reset();
                return;
            }
            var plane = root.position.y - _motion.Body.standingRootY;
            var flip = _motion.Mirrored(key) || key.EndsWith("-right", System.StringComparison.Ordinal);
            _left.Apply(plane, _physics.ContactWeight(key, seconds, !flip), dt);
            _right.Apply(plane, _physics.ContactWeight(key, seconds, flip), dt);
        }

        private sealed class Leg
        {
            private readonly Transform _upper, _lower, _foot;
            private readonly float _side;
            private float _surface;
            internal Leg(PackageMotionInstance motion, bool left)
            {
                _upper = motion.ControlBone(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                _lower = motion.ControlBone(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                _foot = motion.ControlBone(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                _side = left ? 1 : -1;
            }

            internal void Reset() => _surface = 0;

            internal void Apply(float plane, float weight, float dt)
            {
                if (!_foot || !_upper || !_lower) return;
                var ankle = _foot.position;
                var origin = new Vector3(ankle.x, plane + .32f, ankle.z);
                if (!Physics.Raycast(origin, Vector3.down, out var hit, .64f,
                    AvatarImmersiveBackdrop.VisibleSurfaceMask, QueryTriggerInteraction.Ignore) || hit.normal.y < .5f)
                {
                    Reset();
                    return;
                }
                _surface = Mathf.MoveTowards(_surface, hit.point.y - plane, 3f * dt);
                // Heel, ball and toe envelope measured in the animated shoe's local space.
                float Height(float x, float y, float z)
                {
                    var p = _foot.TransformPoint(x, y, z * _side);
                    return p.y + Vector3.Dot(p - ankle, new Vector3(hit.normal.x, 0, hit.normal.z)) / hit.normal.y;
                }
                float sole = Mathf.Min(Height(-.1f, -.032f, -.003f),
                    Mathf.Min(Height(-.099f, .093f, .03f), Height(-.099f, .093f, -.037f)));
                sole = Mathf.Min(sole, Mathf.Min(Height(-.102f, .115f, -.027f), Height(-.102f, .115f, .021f)));
                sole = Mathf.Min(sole, Mathf.Min(Height(-.095f, .131f, -.003f), Height(-.08f, .135f, -.003f)));
                // The extra clearance guard is unilateral, including during SprintBS.
                var clearance = plane + _surface - sole;
                var rise = Mathf.Clamp(clearance, 0, .08f);
                if (clearance < 0 && weight > 0)
                {
                    // Within a support window, settle small gaps and follow a lower
                    // tread. Reduce pull as the authored foot starts to swing.
                    var lift = Mathf.Max(0f, sole - plane);
                    var contact = 1f - Mathf.SmoothStep(0f, 1f, lift / .045f);
                    rise = Mathf.Max(clearance, -.12f) * weight * contact;
                }
                if (Mathf.Abs(rise) < .00005f) return;
                Solve(ankle + Vector3.up * rise);
            }

            private void Solve(Vector3 target)
            {
                var hip = _upper.position;
                var knee = _lower.position;
                var foot = _foot.position;
                var rotation = _foot.rotation;
                var a = Vector3.Distance(hip, knee);
                var b = Vector3.Distance(knee, foot);
                var axis = (target - hip).normalized;
                var bend = Vector3.ProjectOnPlane(knee - hip, (foot - hip).normalized);
                if (bend.sqrMagnitude < 1e-8f || axis == Vector3.zero || Mathf.Min(a, b) < .001f) return;
                bend = Vector3.ProjectOnPlane(bend, axis).normalized;
                var d = Mathf.Clamp(Vector3.Distance(hip, target), Mathf.Abs(a - b) + .0001f, a + b - .0001f);
                var x = (d * d + a * a - b * b) / (2f * d);
                var newKnee = hip + axis * x + bend * Mathf.Sqrt(Mathf.Max(0, a * a - x * x));
                _upper.rotation = Quaternion.FromToRotation(knee - hip, newKnee - hip) * _upper.rotation;
                _lower.rotation = Quaternion.FromToRotation(_foot.position - _lower.position,
                    hip + axis * d - _lower.position) * _lower.rotation;
                _foot.rotation = rotation;
            }
        }
    }
}
