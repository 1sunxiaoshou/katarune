using UnityEngine;

namespace Katarune.Avatar
{
    internal readonly struct AvatarMoveCommand
    {
        internal readonly Vector3 WorldDirection;
        internal readonly bool Sprint;
        internal readonly bool SlowWalk;
        internal readonly bool Jump;
        internal readonly bool Active;

        internal AvatarMoveCommand(Vector3 worldDirection, bool sprint, bool slowWalk, bool jump, bool active = true)
        {
            WorldDirection = worldDirection;
            Sprint = sprint;
            SlowWalk = slowWalk;
            Jump = jump;
            Active = active;
        }
    }

    // SceneRig moves the capsule before motion sampling (9000). The feet consume
    // the resulting pose after behavior (10000) and before UniVRM (11000).
    [DefaultExecutionOrder(10500)]
    [DisallowMultipleComponent]
    internal sealed class AvatarRoomMotor : MonoBehaviour
    {
        private const float Step = .08f;
        private const float Skin = .003f;
        private const float TurnDegreesPerSecond = 600f;
        private const float JumpHeight = 1.1f;
        private const float TimeToApex = .36f;
        private const float JumpSpeed = 2f * JumpHeight / TimeToApex;
        private const float Gravity = JumpSpeed / TimeToApex;
        private const float DashDuration = .28f;
        private const float DashDistance = 2.1f;
        private const float DashCooldown = .45f;
        private const float FallbackWalkSpeed = 1.1f;
        private const float FallbackRunSpeed = 3.8f;
        private const float FallbackSprintSpeed = 5.4f;
        private PackageMotionInstance _motion;
        private CharacterController _controller;
        private AvatarFootPlacement _feet;
        private Transform _support;
        private Vector3 _supportPoint;
        private float _verticalSpeed;
        private Vector3 _airVelocity, _dashDirection;
        private float _takeoffY, _dashRemaining, _dashCooldown;
        private bool _sprintHeld;
        internal bool Sprinting { get; private set; }
        internal float JumpRise => _jumping ? Mathf.Max(0f, transform.position.y - _takeoffY) : 0f;
        private string _manualGaitId;
        private bool _jumping;
        private int _simulationFrame = -1;
        internal PackageMotionInstance Motion => _motion;
        internal bool Grounded { get; private set; }
        internal float StandingRootY { get; private set; }

        internal void Configure(PackageMotionInstance motion, Bounds restBounds)
        {
            _motion = motion;
            var hasBounds = restBounds.size.y > .1f;
            StandingRootY = motion.Body?.standingRootY ?? (hasBounds ? transform.position.y - restBounds.min.y : 0f);
            if (motion.Grounding != null) _feet = new AvatarFootPlacement(motion);
            var body = motion.Body;
            var height = body != null && body.height > 0f
                ? body.height
                : Mathf.Clamp(hasBounds ? restBounds.size.y * .88f : 1.4f, .4f, 2.5f);
            var radius = body != null && body.radius > 0f
                ? body.radius
                : Mathf.Clamp(height * .15f, .08f, Mathf.Min(.45f, height * .4f));
            _controller = gameObject.AddComponent<CharacterController>();
            _controller.enabled = false;
            _controller.excludeLayers = 1 << AvatarImmersiveBackdrop.FootSurfaceLayer;
            _controller.height = height;
            _controller.radius = radius;
            _controller.center = Vector3.up * (height * .5f - StandingRootY);
            _controller.stepOffset = Mathf.Min(Step, height * .15f);
            _controller.slopeLimit = 45f;
            _controller.skinWidth = Skin;
            _controller.minMoveDistance = 0f;
        }

        private static float FallbackManualSpeed(bool sprint, bool slowWalk) =>
            sprint ? FallbackSprintSpeed : slowWalk ? FallbackWalkSpeed : FallbackRunSpeed;

        internal void StopManualMotion()
        {
            _dashRemaining = 0f;
            Sprinting = false;
            if (_manualGaitId != null)
            {
                if (_motion?.CurrentActionId == _manualGaitId) _motion.FinishAction(_manualGaitId);
                _manualGaitId = null;
            }
        }

        internal string SelectManualGait(bool sprint, bool slowWalk)
        {
            var profile = _motion?.BodyProfile;
            if (profile == null || !profile.CanMove) return null;
            if (sprint) return profile.SprintActionId;
            if (slowWalk) return profile.WalkActionId;
            return profile.RunActionId;
        }

        internal void ApplyInPlaceControl(float deltaTime, AvatarMoveCommand command)
        {
            if (_motion == null || _motion.DanceActive || deltaTime <= 0f) return;
            if (!command.Active)
            {
                StopManualMotion();
                return;
            }
            var dt = Mathf.Min(deltaTime, .1f);
            var direction = Vector3.ProjectOnPlane(command.WorldDirection, Vector3.up);
            var moving = direction.sqrMagnitude > 1e-4f;
            if (moving)
            {
                direction.Normalize();
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation,
                    Quaternion.LookRotation(direction, Vector3.up),
                    TurnDegreesPerSecond * dt);
            }
            var desiredGait = moving ? SelectManualGait(command.Sprint, command.SlowWalk) : null;
            if (command.Jump)
            {
                var jumpId = _motion.BodyProfile?.JumpActionId(desiredGait);
                if (jumpId != null)
                {
                    StopManualMotion();
                    _motion.RequestAction(jumpId);
                    return;
                }
            }
            if (desiredGait != null)
            {
                if (_motion.CurrentActionId != desiredGait &&
                    (_manualGaitId != null || _motion.CurrentActionId == null || _motion.Gait != null))
                {
                    _motion.RequestAction(desiredGait);
                }
                if (_motion.CurrentActionId == desiredGait)
                {
                    _manualGaitId = desiredGait;
                    var gait = _motion.BodyProfile.Gait(desiredGait);
                    if (gait != null) _motion.SetTravel(gait, gait.metersPerSecond * dt);
                }
            }
            else StopManualMotion();
        }

        internal void LeaveRoom(Vector3 origin)
        {
            StopManualMotion();
            _jumping = false;
            _verticalSpeed = 0f;
            _airVelocity = Vector3.zero;
            _dashCooldown = 0f;
            _sprintHeld = false;
            if (_controller == null || !_controller.enabled) return;
            _controller.enabled = false;
            _support = null;
            Grounded = false;

            _simulationFrame = -1;
            _feet?.Reset();
            transform.position = origin;
            if (_motion.Gait != null) _motion.FinishAction(_motion.CurrentActionId);
        }

        internal void Advance(float deltaTime, AvatarMoveCommand command = default)
        {
            if (_controller == null || deltaTime <= 0f) return;
            var dt = Mathf.Min(deltaTime, .1f);
            _simulationFrame = Time.frameCount;
            var entering = !_controller.enabled;
            if (entering) _controller.enabled = true;

            // Follow the supporting object's translation before measuring actual strides.
            if (_support != null && !_jumping)
            {
                var carry = _support.TransformPoint(_supportPoint) - transform.position;
                if (carry.sqrMagnitude > 1e-9f) _controller.Move(carry);
            }

            var wasGrounded = Grounded;
            string desiredGait = null;
            var direction = Vector3.ProjectOnPlane(command.WorldDirection, Vector3.up);
            var hasMoveInput = command.Active && direction.sqrMagnitude > 1e-4f;
            _dashCooldown = Mathf.Max(0f, _dashCooldown - dt);
            if (command.Active && command.Sprint && !_sprintHeld && Grounded && !command.Jump && _dashCooldown <= 0f)
            {
                _dashDirection = hasMoveInput ? direction.normalized : transform.forward;
                _dashRemaining = DashDuration;
                _dashCooldown = DashCooldown;
            }
            _sprintHeld = command.Active && command.Sprint;
            var dashing = command.Active && _dashRemaining > 0f;
            if (dashing)
            {
                direction = _dashDirection;
                hasMoveInput = true;
            }
            Sprinting = hasMoveInput && (dashing || command.Sprint);
            if (hasMoveInput)
            {
                direction.Normalize();
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation,
                    Quaternion.LookRotation(direction, Vector3.up),
                    TurnDegreesPerSecond * dt);
                desiredGait = SelectManualGait(Sprinting, command.SlowWalk);
            }
            else if (!command.Active)
            {
                StopManualMotion();
            }

            if (command.Active && command.Jump && Grounded && !_jumping)
            {
                _jumping = true;
                _verticalSpeed = JumpSpeed;
                _takeoffY = transform.position.y;

                Grounded = false;
                _support = null;
                var activeGait = desiredGait != null ? _motion.BodyProfile?.Gait(desiredGait) : null;
                _airVelocity = direction * (activeGait?.metersPerSecond ?? FallbackManualSpeed(Sprinting, command.SlowWalk));
                // A one-shot suspends its previous loop. End the manual gait first
                // so releasing movement in the air cannot restart it after landing.
                StopManualMotion();
                var jumpId = _motion.BodyProfile?.JumpActionId(desiredGait);
                if (jumpId != null) _motion.RequestAction(jumpId);
            }

            var displacement = Vector3.zero;
            AvatarPackageWalk travelGait = null;
            if (_jumping)
            {
                var speed = desiredGait != null ? _motion.BodyProfile.Gait(desiredGait).metersPerSecond
                    : FallbackManualSpeed(command.Sprint, command.SlowWalk);
                // Keep takeoff momentum when the player releases the keys. Allow steering in mid-air.
                _airVelocity = command.Active
                    ? Vector3.MoveTowards(_airVelocity, direction * speed, (hasMoveInput ? 16f : 4f) * dt)
                    : Vector3.zero;
                displacement = _airVelocity * dt;
            }
            else if (command.Active)
            {
                if (hasMoveInput)
                {
                    var gait = desiredGait != null ? _motion.BodyProfile.Gait(desiredGait) : null;
                    if (gait != null)
                    {
                        if (_motion.CurrentActionId != desiredGait) _motion.RequestAction(desiredGait);
                        _manualGaitId = desiredGait;
                    }
                    var distance = (gait?.metersPerSecond ?? FallbackManualSpeed(Sprinting, command.SlowWalk)) * dt;
                    if (dashing)
                    {
                        // Integrate a decelerating burst over the exact fraction of the dash in this frame.
                        var before = _dashRemaining / DashDuration;
                        _dashRemaining = Mathf.Max(0f, _dashRemaining - dt);
                        var after = _dashRemaining / DashDuration;
                        distance = DashDistance * (before - after) * (.7f + .3f * (before + after));
                    }
                    displacement = direction * distance;
                    travelGait = gait;
                }
                else StopManualMotion();
            }
            else if (_motion.Gait != null)
            {
                travelGait = _motion.Gait;
                displacement = transform.forward * (travelGait.metersPerSecond * dt);
            }

            // One collision result drives landing, support and stride. Only a grounded
            // capsule follows a descending step. In the air integrate gravity instead.
            var distanceRequested = displacement.magnitude;
            var from = transform.position;
            var rise = Grounded || entering ? -_controller.stepOffset : (_verticalSpeed - .5f * Gravity * dt) * dt;
            _verticalSpeed = Mathf.Max(_verticalSpeed - Gravity * dt, -20f);
            _support = null;
            var flags = _controller.Move(displacement + Vector3.up * rise);
            Grounded = (flags & CollisionFlags.Below) != 0 && rise <= 0f;
            if (Grounded)
            {
                _verticalSpeed = 0f;
                _jumping = false;
                if (_support != null) _supportPoint = _support.InverseTransformPoint(transform.position);
            }
            else
            {
                _support = null;
                if ((flags & CollisionFlags.Above) != 0) _verticalSpeed = Mathf.Min(0f, _verticalSpeed);
            }

            var moved = Vector3.ProjectOnPlane(transform.position - from, Vector3.up);
            if (travelGait != null)
            {
                var travel = command.Active ? moved.magnitude : Vector3.Dot(moved, transform.forward);
                _motion.SetTravel(travelGait, Mathf.Clamp(travel, 0f, distanceRequested));
            }
            if ((flags & CollisionFlags.Sides) != 0)
            {
                if (!command.Active && travelGait != null) _motion.FinishAction(_motion.CurrentActionId);
                if (moved.magnitude < distanceRequested * .25f) _dashRemaining = 0f;
            }
            if (!wasGrounded && Grounded && command.Active && desiredGait != null)
            {
                _motion.RequestAction(desiredGait);
                _manualGaitId = desiredGait;
            }
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.controller == _controller && hit.normal.y >= Mathf.Cos(_controller.slopeLimit * Mathf.Deg2Rad))
                _support = hit.transform;
        }

        private void LateUpdate() => ApplyGrounding(Time.deltaTime);

        internal void ApplyGrounding(float dt)
        {
            if (_feet == null) return;
            if (_simulationFrame != Time.frameCount || !Grounded || _motion.DanceActive)
            {
                _feet.Reset();
                return;
            }
            _feet.Apply(transform, dt);
        }
    }
}
