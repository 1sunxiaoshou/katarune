// Adapted from Wafflus, copyright (c) 2022 Gustavo Vieira. See StreamingAssets/Wafflus-LICENSE.md.
using UnityEngine;

namespace Katarune.Avatar
{
    // PlayerSO and SlopeData, with package-specific gait speeds supplied by AvatarBodyProfile.
    [CreateAssetMenu(menuName = "Katarune/Room Movement Profile")]
    public sealed class RoomMovementProfile : ScriptableObject
    {
        [Range(.01f, .4f)] public float stepHeightPercentage = .25f;
        [Range(1f, 50f)] public float stepReachForce = 25f;
        [Min(.01f)] public float dashRotationTime = .02f;
        [Min(.1f)] public float baseSpeed = 5f;
        public float walkModifier = .225f, sprintModifier = 1.7f, dashModifier = 2f;
        public float runToWalkTime = .5f;
        // Tuning for native locomotion sets. Generic avatars retain the floating motor defaults.
        [Range(0f, 2f)] public float brakeInertia = 1f;
        [Range(.25f, 2f)] public float brakePlayback = 1f;
        [Range(.01f, .5f)] public float brakeBlendSeconds = .16f;
        [Min(0f)] public float burstCooldown = .8f;
        [Min(0f)] public float movementGraceSeconds = .08f;
        [Min(.01f)] public float targetRotationReachTime = .14f;
        [Min(.1f)] public float jumpHeight = 1.35f, jumpGravity = 22f;
        [Min(1)] public int consecutiveDashesLimit = 2;
        [Min(0f)] public float consecutiveWindow = 1f;
        [Min(0f)] public float dashCooldown = 1.75f;
        public float jumpForce = 5f, weakJump = 1f, mediumJump = 3.5f, strongJump = 5f;
        public float jumpDeceleration = 1.5f;
        // Seconds to accelerate from rest to the airborne speed cap, or brake
        // from that cap to rest. Keep vertical motion independent of steering.
        [Min(.01f)] public float airControlSeconds = .2f;
        [Min(.01f)] public float airBrakeSeconds = .2f;
        public AnimationCurve uphillJump = new(new Keyframe(0,1), new Keyframe(20,.75f),
            new Keyframe(35.1f,.5f), new Keyframe(75.1f,1));
        public AnimationCurve downhillJump = new(new Keyframe(0,1), new Keyframe(20,.85f), new Keyframe(70.1f,1));
        [Min(1f)] public float fallSpeedLimit = 10f;
        [Min(.1f)] public float hardFallDistance = 3f;
        [Min(1f)] public float lightDeceleration = 5f;
        [Min(1f)] public float mediumDeceleration = 6.5f;
        [Min(1f)] public float hardDeceleration = 5f;
        public AnimationCurve slopeSpeedAngles = new(
            new Keyframe(0f, 1f, -1f / 60f, -1f / 60f),
            new Keyframe(15f, .75f, -1f / 60f, 0f),
            new Keyframe(55.1f, .4f), new Keyframe(65.1f, 0f));
    }

    // PlayerMovementState.UpdateTargetRotationData / RotateTowardsTargetRotation.
    // A changed target restarts the reach clock, preserving angular velocity.
    internal struct RoomHeading
    {
        private bool _hadDirection;
        private Vector2 _localDirection;
        private float _yaw, _elapsed, _velocity, _pivotAngle, _pivotTime, _pivotDuration, _error;
        private bool _hasTarget;
        internal bool Turning => Mathf.Abs(_error) > .001f;
        private bool PivotActive => _pivotAngle != 0f && (Turning || _pivotTime < _pivotDuration);
        internal float Progress => !PivotActive ? 1f : _pivotDuration > 0f
            ? Mathf.Clamp01(_pivotTime / _pivotDuration)
            : Mathf.Clamp01(1f - _error / _pivotAngle);
        internal float Elapsed => _pivotTime;
        internal float Angle => PivotActive ? _pivotAngle : 0f;

        internal Quaternion Advance(RoomMovementProfile profile, Quaternion current, AvatarMoveCommand command,
            bool dash, float dt)
        {
            if (!command.Active)
            {
                this = default;
                return current;
            }
            if (dt <= 0f) return current;
            var direction = command.WorldDirection;
            float yaw = current.eulerAngles.y;
            if (direction.sqrMagnitude > .0001f)
            {
                var target = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                var delta = Mathf.DeltaAngle(yaw, target);
                var orbit = _hadDirection && command.LocalDirection != Vector2.zero &&
                    command.LocalDirection == _localDirection;
                if (!_hasTarget || _yaw != target)
                {
                    // Keep the winding of a continuous orbit even when the body trails by >180°.
                    // A new movement key instead takes the shortest route from the current pose.
                    _error = orbit ? _error + Mathf.DeltaAngle(_yaw, target) : delta;
                    _yaw = target;
                    _elapsed = 0f;
                    _hasTarget = true;
                }
                if (!_hadDirection && !command.Jump && Mathf.Abs(delta) >= 40f)
                {
                    _pivotAngle = delta;
                    _pivotTime = 0f;
                    _pivotDuration = Mathf.Lerp(.16f, .24f, Mathf.InverseLerp(40f, 180f, Mathf.Abs(delta)));
                }
                _localDirection = command.LocalDirection;
                _hadDirection = true;
            }
            else _hadDirection = false;
            if (!_hasTarget) return current;

            // Correct for the measured pose without losing the selected winding.
            _error += Mathf.DeltaAngle(yaw + _error, _yaw);
            var reach = dash ? profile.dashRotationTime : profile.targetRotationReachTime;
            var step = Mathf.SmoothDamp(0f, _error, ref _velocity, Mathf.Max(.005f, reach - _elapsed), Mathf.Infinity, dt);
            var next = yaw + step;
            _elapsed += dt;
            _pivotTime += dt;
            _error -= step;
            if (_pivotTime >= _pivotDuration && (!Turning || _error * _pivotAngle <= 0f)) _pivotAngle = 0f;
            return Quaternion.Euler(0f, next, 0f);
        }
    }
}
