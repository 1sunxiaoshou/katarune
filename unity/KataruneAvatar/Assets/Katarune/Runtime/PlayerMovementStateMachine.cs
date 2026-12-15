// Adapted from Wafflus, copyright (c) 2022 Gustavo Vieira. See StreamingAssets/Wafflus-LICENSE.md.
using UnityEngine;

namespace Katarune.Avatar
{
    // Wafflus StateMachine / IState: input is latched by SceneRig and the package
    // player has no Animator events. State transitions run on the physics clock.
    internal abstract class MovementStateMachine
    {
        protected abstract class PlayerMovementState
        {
            protected readonly PlayerMovementStateMachine stateMachine;
            protected PlayerMovementState(PlayerMovementStateMachine machine) => stateMachine = machine;
            protected Rigidbody Body => stateMachine.Body;
            protected RoomMovementProfile Data => stateMachine.Data;
            internal float Elapsed;
            internal virtual void Enter() { }
            internal virtual void HandleInput() { }
            internal virtual float JumpSpeed => 0f;
            internal virtual void Exit() { }
            internal abstract void PhysicsUpdate();

            protected Vector3 GetPlayerHorizontalVelocity()
            {
                Vector3 playerHorizontalVelocity = Body.linearVelocity;
                playerHorizontalVelocity.y = 0f;
                return playerHorizontalVelocity;
            }

            protected void Move(Vector3 target)
            {
                Vector3 currentPlayerHorizontalVelocity = GetPlayerHorizontalVelocity();
                Body.AddForce(target - currentPlayerHorizontalVelocity, ForceMode.VelocityChange);
            }
        }

        protected PlayerMovementState currentState;

        protected void ChangeState(PlayerMovementState newState)
        {
            if (currentState == newState) return;
            currentState?.Exit();

            currentState = newState;

            currentState.Elapsed = 0f;
            currentState.Enter();
        }
    }

    internal sealed class PlayerMovementStateMachine : MovementStateMachine
    {
        internal readonly Rigidbody Body;
        internal readonly RoomMovementProfile Data;
        private readonly CapsuleCollider _capsule;
        private readonly PrefabLocomotion.Preset _gaits;
        private float Gravity => _gaits == null ? -Physics.gravity.y : Data.jumpGravity;
        private float SprintSpeed => _gaits?.Sprint ?? Data.strongJump;
        private readonly PlayerIdlingState IdlingState;
        private readonly PlayerMovingState WalkingState, RunningState, SprintingState;
        private readonly PlayerStoppingState LightStoppingState, MediumStoppingState, HardStoppingState;
        private readonly PlayerDashingState DashingState;
        private readonly PlayerJumpingState JumpingState;
        private readonly PlayerFallingState FallingState;
        private readonly PlayerLightLandingState LightLandingState;
        private readonly PlayerHardLandingState HardLandingState;
        private readonly PlayerRollingState RollingState;
        private float _targetYaw, _turnTime, _jumpSpeed;
        private PlayerMovementState _markedState;
        private bool _transition, _unlocked;
        private float _deadline;
        internal string StateName => currentState.GetType().Name;
        internal bool Walking => currentState == WalkingState;
        internal bool Sprinting => currentState == SprintingState;
        internal float TurnRate => Dashing || Sprinting ? Data.sprintTurnRate : Data.runTurnRate;
        internal bool Moving => currentState is PlayerMovingState;
        internal float Grade { get; private set; }
        internal bool Rolling => currentState == RollingState;
        internal bool Stopping => currentState is PlayerStoppingState;
        private BrakeCurve _brake;
        private Vector3 _incoming;
        private float _brakeTime;
        internal float BrakeProgress => _brake == null ? 0f : Mathf.Clamp01(_brakeTime / _brake.Duration);
        internal bool Braking => _brake != null;
        internal float BrakeTime => _brakeTime;
        internal float BrakeSpeed { get; private set; }

        private void BeginBrake(PlayerMovementState previous)
        {
            _brake = null;
            _brakeTime = BrakeSpeed = 0f;
            if (_gaits == null || !_command.Active) return;
            var form = _gaits.BodyForm;
            if (Stopping) _brake = BrakeCurve.For(form, StopKey);
            else if (currentState == RunningState && (previous == SprintingState || previous == DashingState))
                _brake = BrakeCurve.For(form, "sprint-to-run");
            else if (Walking && previous == RunningState)
                _brake = BrakeCurve.For(form, "run-to-walk");
            _incoming = Vector3.ProjectOnPlane(Body.linearVelocity, Vector3.up);
        }

        private Vector3 BrakeVelocity()
        {
            float step = _dt * Data.brakePlayback;
            float next = _brakeTime + step;
            float weight = (_brake.Travel(next) - _brake.Travel(_brakeTime)) / step;
            _brakeTime = next;
            float target = Stopping ? 0f : _speed * SlopeSpeedModifier;
            float excess = Mathf.Max(0f, _incoming.magnitude - target);
            BrakeSpeed = target + excess * weight * Data.brakeInertia;
            if (!Stopping) RotateTowardsTargetRotation(_direction, Data.rotationTime);
            return (Stopping ? _incoming.normalized : _direction) * BrakeSpeed;
        }
        internal string StopKey => currentState == LightStoppingState ? "walk" :
            currentState == HardStoppingState ? "sprint" : "run";
        internal void BindClip(float duration)
        {
            _markedState = currentState;
            _deadline = duration;
            _transition = _unlocked = false;
        }
        internal void OnMarker(bool transition)
        {
            if (_markedState != currentState) return;
            if (transition) _transition = true;
            else _unlocked = true;
        }
        private bool Finished(float fallback)
        {
            if (_markedState != currentState || _deadline <= 0f) return currentState.Elapsed >= fallback;
            return _transition || currentState.Elapsed >= _deadline + .1f;
        }
        private Vector3 _direction, _footprintAxis;
        private float _speed, _dt, _rotationVelocity, _dashWindow, _cooldown;
        private int _consecutiveDashesUsed;
        private Transform _support;
        private Vector3 _supportPoint;
        private RaycastHit _ground;
        private bool _supported, _walkPressed;
        private AvatarMoveCommand _command;

        internal bool Grounded => currentState is PlayerGroundedState;
        internal bool Dashing => currentState == DashingState;
        internal bool Falling => currentState == FallingState;
        internal bool JumpStarted { get; private set; }
        internal bool Landed => currentState is PlayerLandingState || Rolling;
        internal bool HardLanding => currentState == HardLandingState;
        internal bool Jumped { get; private set; }
        internal float TakeoffY { get; private set; }
        internal Vector3 Carry { get; private set; }
        internal float SlopeSpeedModifier { get; private set; } = 1f;

        internal PlayerMovementStateMachine(Rigidbody body, CapsuleCollider capsule, RoomMovementProfile data,
            PrefabLocomotion.Preset gaits = null)
        {
            Body = body;
            Data = data;
            _gaits = gaits;
            _capsule = capsule;
            IdlingState = new PlayerIdlingState(this);
            DashingState = new PlayerDashingState(this);
            LightStoppingState = new PlayerLightStoppingState(this);
            MediumStoppingState = new PlayerMediumStoppingState(this);
            HardStoppingState = new PlayerHardStoppingState(this);
            WalkingState = new PlayerWalkingState(this);
            RunningState = new PlayerRunningState(this);
            SprintingState = new PlayerSprintingState(this);
            JumpingState = new PlayerJumpingState(this);
            FallingState = new PlayerFallingState(this);
            LightLandingState = new PlayerLightLandingState(this);
            HardLandingState = new PlayerHardLandingState(this);
            RollingState = new PlayerRollingState(this);
            ChangeState(IdlingState);
        }

        internal void Tick(float dt, AvatarMoveCommand command, float speed, bool dash)
        {
            currentState.Elapsed += dt;
            _dt = dt;
            _walkPressed = command.SlowWalk && !_command.SlowWalk;
            _command = command;
            _speed = speed;
            _direction = Vector3.ProjectOnPlane(command.WorldDirection, Vector3.up).normalized;
            _dashWindow -= dt;
            _cooldown -= dt;
            JumpStarted = false;
            var previous = currentState;
            Carry = Vector3.zero;
            // Track the previous point of support, independent of our own travel.
            if (_support && Grounded)
            {
                Carry = _support.TransformPoint(_supportPoint) - _ground.point;
                if (Carry.sqrMagnitude > 1e-10f) Body.position += Carry;
            }
            var center = Body.position + _capsule.center;
            var reach = Grounded ? Mathf.Max(.1f, _capsule.center.y - _capsule.height * .5f) : Mathf.Max(.01f, -Body.linearVelocity.y * dt);
            _supported = Physics.Raycast(center, Vector3.down, out _ground, _capsule.center.y + reach,
                Physics.DefaultRaycastLayers & ~(1 << AvatarImmersiveBackdrop.FootSurfaceLayer),
                QueryTriggerInteraction.Ignore) && _ground.normal.y > 0f && Data.slopeSpeedAngles.Evaluate(Vector3.Angle(_ground.normal, Vector3.up)) > 0f;
            Grade = _supported ? -Vector3.Dot(_ground.normal, _direction) / Mathf.Max(.25f, _ground.normal.y) : 0f;
            _support = _supported ? _ground.transform : null;
            if (_support) _supportPoint = _support.InverseTransformPoint(_ground.point);

            if (Grounded)
            {
                if (!_supported) ChangeState(FallingState);
                else if (!command.Active)
                    ChangeState(_direction == Vector3.zero ? IdlingState : RunningState);
                else if (command.Jump && !Rolling && !HardLanding)
                {
                    _jumpSpeed = currentState.JumpSpeed;
                    ChangeState(JumpingState);
                }
                else if (dash && !Dashing && !Rolling && !HardLanding && _cooldown <= 0f) ChangeState(DashingState);
                else currentState.HandleInput();
            }
            else if (currentState == JumpingState && Body.linearVelocity.y <= 0f)
                ChangeState(FallingState);
            if (Falling && _supported && Body.linearVelocity.y <= 0f)
            {
                var step = _capsule.center.y - _capsule.height * .5f;
                if (!Jumped && FallingState.Distance <= step)
                {
                    if (_direction == Vector3.zero) ChangeState(IdlingState);
                    else OnMove();
                }
                else if (FallingState.Distance < Data.hardFallDistance) ChangeState(LightLandingState);
                else if (_direction == Vector3.zero || _command.SlowWalk) ChangeState(HardLandingState);
                else ChangeState(RollingState);
            }

            if (previous != currentState)
            {
                BeginBrake(previous);
                _markedState = null;
                _transition = _unlocked = false;
            }
            else if (!command.Active || BrakeProgress >= 1f) _brake = null;
            if (command.Active)
                _speed = _gaits != null
                    ? Walking ? _gaits.Walk : Sprinting ? _gaits.Sprint : _gaits.Run
                    : Data.baseSpeed * (Walking ? Data.walkModifier : Sprinting ? Data.sprintModifier : 1f);
            currentState.PhysicsUpdate();
        }

        private void OnMove()
        {
            ChangeState(_command.Sprint ? SprintingState : _command.SlowWalk ? WalkingState : RunningState);
        }

        private void RotateTowardsTargetRotation(Vector3 direction, float reachTime)
        {
            if (direction == Vector3.zero || !_command.Active) return;
            float currentYAngle = Body.rotation.eulerAngles.y;
            float target = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            if (_gaits != null)
            {
                Body.MoveRotation(Quaternion.Euler(0f, Mathf.MoveTowardsAngle(currentYAngle, target, TurnRate * _dt), 0f));
                return;
            }
            if (Mathf.Abs(Mathf.DeltaAngle(_targetYaw, target)) > .01f)
            {
                _turnTime = 0f;
                _targetYaw = target;
            }
            float smoothedYAngle = Mathf.SmoothDampAngle(currentYAngle, target, ref _rotationVelocity,
                Mathf.Max(.0001f, reachTime - _turnTime), Mathf.Infinity, _dt);
            _turnTime += _dt;
            Body.MoveRotation(Quaternion.Euler(0f, smoothedYAngle, 0f));
        }

        private abstract class PlayerGroundedState : PlayerMovementState
        {
            protected PlayerGroundedState(PlayerMovementStateMachine machine) : base(machine) { }
            internal override void PhysicsUpdate()
            {
                Float();
                if (stateMachine.Braking) Move(stateMachine.BrakeVelocity());
                else MoveOnGround();
            }

            // Probe the leading and trailing edges of the footprint. Blend across
            // shallow risers only. A drop, wall or separate moving platform is never a ramp.
            private float SupportHeight(RaycastHit center)
            {
                if (stateMachine._direction != Vector3.zero) stateMachine._footprintAxis = stateMachine._direction;
                var motion = stateMachine._footprintAxis;
                var capsule = stateMachine._capsule;
                var step = capsule.center.y - capsule.height * .5f;
                var height = center.point.y;
                if (center.normal.y < .999f || motion == Vector3.zero || center.rigidbody || step <= .001f)
                    return height;
                var radius = capsule.radius;
                var origin = center.point + Vector3.up * (step + .03f);
                var mask = Physics.DefaultRaycastLayers & ~(1 << AvatarImmersiveBackdrop.FootSurfaceLayer);
                float Offset(float distance)
                {
                    if (!Physics.Raycast(origin + motion * distance, Vector3.down, out var hit,
                        2f * step + .04f, mask, QueryTriggerInteraction.Ignore) ||
                        hit.rigidbody || hit.normal.y < .999f || Mathf.Abs(hit.point.y - height) > step + .001f)
                        return 0f;
                    return hit.point.y - height;
                }
                var front = Offset(radius);
                var back = Offset(-radius);
                if (Mathf.Abs(front - back) < .002f) return height;
                // Find the edge to avoid discrete height changes at each sample.
                var side = Mathf.Abs(front) > Mathf.Abs(back) ? 1f : -1f;
                var delta = side > 0 ? front : back;
                var near = 0f;
                var far = radius;
                for (var i = 0; i < 4; ++i)
                {
                    var mid = (near + far) * .5f;
                    if (Mathf.Abs(Offset(mid * side) - delta) < .002f) far = mid;
                    else near = mid;
                }
                if (stateMachine._direction != Vector3.zero) stateMachine.Grade = side * delta / (2f * radius);
                return height + delta * .5f * (1f - near / radius);
            }

            private void Float()
            {
                var hit = stateMachine._ground;
                float groundAngle = Vector3.Angle(hit.normal, Vector3.up);
                stateMachine.SlopeSpeedModifier = Data.slopeSpeedAngles.Evaluate(groundAngle);
                float distanceToFloatingPoint = SupportHeight(hit) - Body.position.y;
                // Cancel residual vertical velocity even at exactly zero error. Gravity
                // is applied only in the airborne states to avoid idle oscillation.
                float amountToLift = distanceToFloatingPoint * Mathf.Min(Data.stepReachForce, 1f / stateMachine._dt)
                    - Body.linearVelocity.y;
                Vector3 liftForce = new Vector3(0f, amountToLift, 0f);
                Body.AddForce(liftForce, ForceMode.VelocityChange);
            }

            protected virtual void MoveOnGround()
            {
                stateMachine.RotateTowardsTargetRotation(stateMachine._direction, Data.rotationTime);
                Move(stateMachine._direction * (stateMachine._speed * stateMachine.SlopeSpeedModifier));
            }
        }

        private sealed class PlayerIdlingState : PlayerGroundedState
        {
            internal PlayerIdlingState(PlayerMovementStateMachine machine) : base(machine) { }
            internal override void Enter() => stateMachine._rotationVelocity = 0f;
            internal override void HandleInput()
            {
                if (stateMachine._direction != Vector3.zero) stateMachine.OnMove();
            }
        }

        private abstract class PlayerMovingState : PlayerGroundedState
        {
            protected PlayerMovingState(PlayerMovementStateMachine machine) : base(machine) { }
        }

        private sealed class PlayerWalkingState : PlayerMovingState
        {
            internal PlayerWalkingState(PlayerMovementStateMachine machine) : base(machine) { }
            internal override float JumpSpeed => stateMachine._gaits?.Walk ?? Data.weakJump;
            internal override void HandleInput()
            {
                if (stateMachine._direction == Vector3.zero) stateMachine.ChangeState(stateMachine.LightStoppingState);
                else if (!stateMachine._command.SlowWalk) stateMachine.OnMove();
            }
        }

        private sealed class PlayerRunningState : PlayerMovingState
        {
            internal PlayerRunningState(PlayerMovementStateMachine machine) : base(machine) { }
            internal override float JumpSpeed => stateMachine._gaits?.Run ?? Data.mediumJump;
            internal override void HandleInput()
            {
                if (stateMachine._direction == Vector3.zero) stateMachine.ChangeState(stateMachine.MediumStoppingState);
                else if (stateMachine._command.SlowWalk && (stateMachine._walkPressed || Elapsed >= Data.runToWalkTime))
                    stateMachine.ChangeState(stateMachine.WalkingState);
            }
        }

        private sealed class PlayerSprintingState : PlayerMovingState
        {
            internal PlayerSprintingState(PlayerMovementStateMachine machine) : base(machine) { }
            internal override float JumpSpeed => stateMachine.SprintSpeed;
            internal override void HandleInput()
            {
                if (stateMachine._direction == Vector3.zero) stateMachine.ChangeState(stateMachine.HardStoppingState);
                else if (!stateMachine._command.Sprint)
                    stateMachine.ChangeState(stateMachine.RunningState);
            }
        }

        private abstract class PlayerStoppingState : PlayerGroundedState
        {
            protected PlayerStoppingState(PlayerMovementStateMachine machine) : base(machine) { }
            protected abstract float Deceleration { get; }
            internal override void HandleInput()
            {
                if (stateMachine._direction != Vector3.zero) stateMachine.OnMove();
                else if (stateMachine.Braking ? stateMachine.BrakeProgress >= 1f : stateMachine.Finished(1f))
                    stateMachine.ChangeState(stateMachine.IdlingState);
            }
            protected override void MoveOnGround()
            {
                var velocity = GetPlayerHorizontalVelocity();
                if (velocity.sqrMagnitude < .01f) Move(Vector3.zero);
                else Body.AddForce(-velocity * Deceleration, ForceMode.Acceleration);
            }
        }
        private sealed class PlayerLightStoppingState : PlayerStoppingState
        {
            internal PlayerLightStoppingState(PlayerMovementStateMachine machine) : base(machine) { }
            protected override float Deceleration => Data.lightDeceleration;
            internal override float JumpSpeed => stateMachine._gaits?.Walk ?? Data.weakJump;
        }
        private sealed class PlayerMediumStoppingState : PlayerStoppingState
        {
            internal PlayerMediumStoppingState(PlayerMovementStateMachine machine) : base(machine) { }
            protected override float Deceleration => Data.mediumDeceleration;
            internal override float JumpSpeed => stateMachine._gaits?.Run ?? Data.mediumJump;
        }
        private sealed class PlayerHardStoppingState : PlayerStoppingState
        {
            internal PlayerHardStoppingState(PlayerMovementStateMachine machine) : base(machine) { }
            protected override float Deceleration => Data.hardDeceleration;
            internal override float JumpSpeed => stateMachine.SprintSpeed;
        }

        private sealed class PlayerDashingState : PlayerGroundedState
        {
            internal override float JumpSpeed => stateMachine.SprintSpeed;
            private Vector3 _dashDirection;
            private float _entrySpeed, _launchTime;
            internal PlayerDashingState(PlayerMovementStateMachine machine) : base(machine) { }

            internal override void Enter()
            {
                _entrySpeed = GetPlayerHorizontalVelocity().magnitude;
                _launchTime = -1f;
                _dashDirection = stateMachine._direction == Vector3.zero
                    ? Body.rotation * Vector3.forward : stateMachine._direction;
                if (stateMachine._dashWindow <= 0f) stateMachine._consecutiveDashesUsed = 0;
                stateMachine._dashWindow = Data.consecutiveWindow;
                if (++stateMachine._consecutiveDashesUsed >= Data.consecutiveDashesLimit)
                {
                    stateMachine._consecutiveDashesUsed = 0;
                    stateMachine._cooldown = stateMachine._gaits != null ? Data.burstCooldown : Data.dashCooldown;
                }
            }

            internal override void HandleInput()
            {
                if (stateMachine._gaits != null)
                {
                    if (Elapsed + 1e-5f < PrefabLocomotion.Preset.BurstSeconds) return;
                    FinishBurst();
                    return;
                }
                // The Playables marker releases the burst. Bound the wait for missing or
                // interrupted clips, and time the burst from launch, not from Shift.
                if (_launchTime < 0f)
                {
                    var fallback = stateMachine._markedState == this && stateMachine._deadline > 0f ? .32f : .15f;
                    if (!stateMachine._unlocked && Elapsed < fallback) return;
                    _launchTime = Elapsed;
                }
                if (!stateMachine.Finished(_launchTime + 11f / 30f)) return;
                FinishBurst();
            }

            private void FinishBurst()
            {
                if (stateMachine._direction == Vector3.zero) stateMachine.ChangeState(stateMachine.HardStoppingState);
                else stateMachine.OnMove();
            }

            protected override void MoveOnGround()
            {
                if (stateMachine._gaits != null)
                {
                    float dt = stateMachine._dt;
                    if (stateMachine._direction != Vector3.zero)
                        _dashDirection = Vector3.RotateTowards(_dashDirection, stateMachine._direction,
                            Data.sprintTurnRate * Mathf.Deg2Rad * dt, 0f);
                    stateMachine.RotateTowardsTargetRotation(_dashDirection, Data.dashRotationTime);
                    // Integrate across sample boundaries, including at non-60 Hz physics rates.
                    var curve = stateMachine._gaits;
                    var travel = curve.Distance(Elapsed + dt) - curve.Distance(Elapsed);
                    Move(_dashDirection * (travel / dt * stateMachine.SlopeSpeedModifier));
                    return;
                }
                if (stateMachine._direction != Vector3.zero) _dashDirection = stateMachine._direction;
                stateMachine.RotateTowardsTargetRotation(_dashDirection, Data.dashRotationTime);
                var acceleration = _launchTime < 0f ? 0f : (Elapsed - _launchTime + stateMachine._dt) / .09f;
                var speed = Mathf.SmoothStep(_entrySpeed, Data.baseSpeed * Data.dashModifier, acceleration);
                Move(_dashDirection * (speed * stateMachine.SlopeSpeedModifier));
            }
        }

        private abstract class PlayerAirborneState : PlayerMovementState
        {
            protected PlayerAirborneState(PlayerMovementStateMachine machine) : base(machine) { }
            protected void ApplyAirInput()
            {
                if (!stateMachine._command.Active) return;
                var direction = stateMachine._direction;
                var cap = stateMachine._jumpSpeed;
                var response = direction == Vector3.zero ? Data.airBrakeSeconds : Data.airControlSeconds;
                var velocity = Vector3.MoveTowards(GetPlayerHorizontalVelocity(), direction * cap,
                    cap * stateMachine._dt / Mathf.Max(.01f, response));
                Move(velocity);
                stateMachine.RotateTowardsTargetRotation(direction, Data.rotationTime);
            }

            internal override void PhysicsUpdate()
            {
                // The floating state handles support. Only airborne states apply scene gravity.
                Body.AddForce(Vector3.down * stateMachine.Gravity, ForceMode.Acceleration);
            }
        }

        private sealed class PlayerJumpingState : PlayerAirborneState
        {
            internal PlayerJumpingState(PlayerMovementStateMachine machine) : base(machine) { }
            internal override void Enter()
            {
                stateMachine.Jumped = stateMachine.JumpStarted = true;
                stateMachine.TakeoffY = Body.position.y;
                var forward = stateMachine._direction;
                if (stateMachine._jumpSpeed <= 0f) stateMachine._jumpSpeed = stateMachine._gaits?.Run ?? Data.mediumJump;
                var angle = Vector3.Angle(stateMachine._ground.normal, Vector3.up);
                var force = forward * stateMachine._jumpSpeed;
                // Compensate the semi-implicit first gravity step for a height in metres.
                force.y = stateMachine._gaits == null ? Data.jumpForce :
                    Mathf.Sqrt(2f * Data.jumpGravity * Data.jumpHeight) + .5f * stateMachine._dt * Data.jumpGravity;
                if (Body.linearVelocity.y > .01f)
                {
                    var factor = Data.uphillJump.Evaluate(angle);
                    force.x *= factor;
                    force.z *= factor;
                }
                if (Body.linearVelocity.y < -.01f) force.y *= Data.downhillJump.Evaluate(angle);
                Body.linearVelocity = Vector3.zero;
                Body.AddForce(force, ForceMode.VelocityChange);
            }

            internal override void PhysicsUpdate()
            {
                base.PhysicsUpdate();
                // Enter already queued the launch impulse for the first physics step.
                if (Elapsed > 0f) ApplyAirInput();
                if (stateMachine._gaits == null && Body.linearVelocity.y > 0f)
                    Body.AddForce(Vector3.down * (Body.linearVelocity.y * Data.jumpDeceleration), ForceMode.Acceleration);
            }
        }

        private sealed class PlayerFallingState : PlayerAirborneState
        {
            private float _startY;
            internal float Distance => _startY - Body.position.y;
            internal PlayerFallingState(PlayerMovementStateMachine machine) : base(machine) { }
            internal override void Enter()
            {
                _startY = Body.position.y;
                Body.linearVelocity = GetPlayerHorizontalVelocity();
                if (!stateMachine.Jumped)
                    stateMachine._jumpSpeed = Mathf.Max(stateMachine._gaits?.Run ?? Data.mediumJump, Body.linearVelocity.magnitude);
            }
            internal override void PhysicsUpdate()
            {
                ApplyAirInput();
                var velocity = Mathf.Max(-stateMachine.Gravity * stateMachine._dt, -Data.fallSpeedLimit - Body.linearVelocity.y);
                Body.AddForce(Vector3.up * velocity, ForceMode.VelocityChange);
            }
        }

        private abstract class PlayerLandingState : PlayerGroundedState
        {
            protected PlayerLandingState(PlayerMovementStateMachine machine) : base(machine) { }
            internal override void Enter() => stateMachine.Jumped = false;
            protected override void MoveOnGround() => Move(Vector3.zero);
            internal override void HandleInput()
            {
                if (stateMachine._direction != Vector3.zero) stateMachine.OnMove();
                else if (stateMachine.Finished(stateMachine.HardLanding ? 55f / 30f : 25f / 30f))
                    stateMachine.ChangeState(stateMachine.IdlingState);
            }
        }

        private sealed class PlayerLightLandingState : PlayerLandingState
        {
            internal PlayerLightLandingState(PlayerMovementStateMachine machine) : base(machine) { }
            protected override void MoveOnGround()
            {
                if (stateMachine._gaits != null && stateMachine._command.Sprint)
                    Move(stateMachine._direction * (stateMachine.SprintSpeed * stateMachine.SlopeSpeedModifier));
                else base.MoveOnGround();
            }
        }

        private sealed class PlayerHardLandingState : PlayerLandingState
        {
            internal PlayerHardLandingState(PlayerMovementStateMachine machine) : base(machine) { }
        }

        private sealed class PlayerRollingState : PlayerGroundedState
        {
            private Vector3 _coastDirection;
            internal PlayerRollingState(PlayerMovementStateMachine machine) : base(machine) { }
            internal override void Enter()
            {
                stateMachine.Jumped = false;
                _coastDirection = Body.rotation * Vector3.forward;
            }
            internal override void HandleInput()
            {
                if (!stateMachine.Finished(32f / 30f)) return;
                if (stateMachine._direction == Vector3.zero) stateMachine.ChangeState(stateMachine.IdlingState);
                else stateMachine.OnMove();
            }
            protected override void MoveOnGround()
            {
                // The clip controls recovery time. Live input steers the roll just like ground travel.
                if (stateMachine._direction != Vector3.zero)
                {
                    _coastDirection = stateMachine._direction;
                    stateMachine.RotateTowardsTargetRotation(_coastDirection, Data.rotationTime);
                    Move(_coastDirection * Data.baseSpeed);
                    return;
                }
                var duration = stateMachine._markedState == this && stateMachine._deadline > 0f
                    ? stateMachine._deadline : 35f / 30f;
                var phase = Mathf.InverseLerp(.45f, 32f / 35f, Elapsed / duration);
                Move(_coastDirection * (Data.baseSpeed * Mathf.SmoothStep(1f, 0f, phase)));
            }
        }
    }
}
