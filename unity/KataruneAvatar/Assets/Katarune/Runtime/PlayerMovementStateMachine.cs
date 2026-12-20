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
                Vector3 playerHorizontalVelocity = stateMachine.Velocity;
                playerHorizontalVelocity.y = 0f;
                return playerHorizontalVelocity;
            }

            protected void Move(float speed)
            {
                var target = stateMachine.TravelForward * speed;
                stateMachine.Velocity = new Vector3(target.x, stateMachine.Velocity.y, target.z);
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
        private readonly bool _useJumpHeight;
        private float Gravity => _useJumpHeight ? Data.jumpGravity : -Physics.gravity.y;
        private float SprintSpeed => _gaits?.Sprint ?? Data.strongJump;
        private readonly Standby IdlingState;
        private readonly PlayerMovingState WalkingState, RunningState, SprintingState;
        private readonly MovingLanding _landRun, _landSprint;
        private readonly PlayerStoppingState LightStoppingState, MediumStoppingState, HardStoppingState;
        private readonly SprintBS DashingState;
        private readonly Jump JumpingState, _jumpForWalk, _jumpForRun, _jumpForSprint;
        private readonly DropDown FallingState;
        private readonly FallOnGroundLit LightLandingState;
        private readonly FallOnGround HardLandingState;
        private readonly FallToGroundRunHard RollingState;
        private float _jumpSpeed;
        private bool _carryJump;
        private PlayerMovementState _markedState;
        private bool _transition, _unlocked;
        private float _deadline;
        internal string StateName => currentState switch
        {
            MovingLanding move => move.Name,
            Jump jump => jump.Name,
            _ => currentState.GetType().Name
        };
        private PlayerMovementState Destination => currentState is MovingLanding move ? move.Target : currentState;
        internal bool TargetsWalk => Destination == WalkingState;
        internal bool Sprinting => currentState == SprintingState;
        internal bool TargetsSprint => Destination == SprintingState || (MarkedGaits && Dashing);
        internal string GroundRequest => currentState switch
        {
            SprintBS => "sprint-start",
            Sprint => "sprint",
            Walk => "walk",
            Run => "run",
            WalkToIdle => "walk-stop",
            RunToIdle => "run-stop",
            SprintToIdle => "sprint-stop",
            _ => "idle"
        };
        internal string TakeoffGait { get; private set; }
        private readonly OriginalMotionSettings.AirSettings _air;
        private bool _landingPresented, _landingComplete;
        private float _jumpRequest, _launchRemaining;

        internal void ObserveClip(string presented, string clip, float phase, string animatorState)
        {
            // Latch the contact until a render sample has actually selected its state.
            // A second physics tick must not consume the first landing before presentation.
            if (Landed && presented == StateName && animatorState == LandingClip)
                _landingPresented = true;
            _landingComplete = currentState is MovingLanding && presented == StateName && clip != LandingClip;
            // Only the takeoff variant uses the phase of an in-progress downshift.
            _jumpSource = _air == null ? null : clip switch
            {
                "run-to-walk" when Walking && phase < _air.walkAfter => RunningState,
                "sprint-to-run" when (Walking || Running) && phase < _air.runAfter => SprintingState,
                _ => null
            };
        }
        private PlayerMovingState _jumpSource;
        internal bool Walking => currentState == WalkingState;
        internal bool Running => currentState == RunningState;
        private bool MarkedGaits => _air != null;
        internal bool Moving => currentState is PlayerMovingState;
        internal bool ResumingRun { get; private set; }
        internal float Grade { get; private set; }
        internal bool Rolling => currentState == RollingState;
        internal bool Stopping => currentState is PlayerStoppingState;
        private readonly GroundPhysicsProfile _physics;
        private BrakeCurve _brake;
        private float _brakeTime;
        internal float BrakeProgress => _brake == null ? 0f : Mathf.Clamp01(_brakeTime / _brake.Duration);
        internal bool Braking => _brake != null;
        internal float BrakeTime => _brakeTime;
        internal float BrakeDuration => _brake?.Duration ?? 0f;
        internal float BrakeSpeed { get; private set; }

        private void BeginBrake(PlayerMovementState previous)
        {
            _brake = null;
            _brakeTime = BrakeSpeed = 0f;
            if (_gaits == null || !_command.Active) return;
            if (Stopping) _brake = _physics.Brake(StopKey);
            else if ((Running || Walking) && (previous == SprintingState || previous == DashingState || previous == _landSprint))
                _brake = _physics.Brake("sprint-to-run");
            else if (Walking && (previous == RunningState || previous == _landRun))
                _brake = _physics.Brake("run-to-walk");
        }

        private float AdvanceBrakeSpeed()
        {
            float step = _dt * Data.brakePlayback;
            float next = _brakeTime + step;
            float weight = (_brake.Travel(next) - _brake.Travel(_brakeTime)) / step;
            _brakeTime = next;
            float target = Stopping ? 0f : _speed * SlopeSpeedModifier;
            float excess = Mathf.Max(0f, _entrySpeed - target);
            BrakeSpeed = target + excess * weight * Data.brakeInertia;
            return BrakeSpeed;
        }
        internal string StopKey => currentState == LightStoppingState ? "walk" :
            currentState == HardStoppingState ? "sprint" : "run";
        private float _entrySpeed;

        internal bool? GroundMirror { get; private set; }
        internal float? GroundEntryOffset { get; private set; }
        private GroundAnimator _groundClock;
        private bool _entryMirror, _queuedDash;

        // Ground input has priority over the previous request, even during a blend.
        // While in a ground cycle (Walk/Run/Sprint), the half-stride exit point buffers
        // input so physics and animation always commit on the exact same tick.
        private void ResolveNormalMove()
        {
            if (Dashing) return;
            PlayerMovementState desired;
            if (_direction == Vector3.zero)
            {
                if (!Moving)
                {
                    _groundClock?.ClearWait();
                    currentState.HandleInput();
                    return;
                }
                desired = TargetsSprint ? HardStoppingState : Walking ? LightStoppingState : MediumStoppingState;
            }
            else
            {
                desired = !_command.SlowWalk && Sprinting ? SprintingState :
                    _command.SlowWalk ? WalkingState : RunningState;
            }
            if (desired == currentState)
            {
                _groundClock?.ClearWait();
                return;
            }
            if (currentState is MovingLanding && desired == Destination && !_landingComplete) return;
            var clip = (currentState, desired) switch
            {
                (Walk, WalkToIdle) => "walk-stop-left",
                (Walk, Run) => "run-start",
                (Run, RunToIdle) => "run-stop-left",
                (Run, Walk) => "run-to-walk",
                (Sprint, SprintToIdle) => "sprint-stop-left",
                (Sprint, Run) => "sprint-to-run",
                _ => null
            };
            if (clip != null && _groundClock?.Active == true)
            {
                if (!_groundClock.TryExit(clip, _dt, _entryMirror, out var mirror, out var offset)) return;
                GroundMirror = mirror;
                GroundEntryOffset = offset;
            }
            ChangeState(desired);
        }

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
            if (MarkedGaits && Landed)
                return (_markedState == currentState && _transition) ||
                    (_markedState == currentState && _deadline > 0f ? currentState.Elapsed >= _deadline + .1f : currentState.Elapsed >= fallback);
            if (_markedState != currentState || _deadline <= 0f) return currentState.Elapsed >= fallback;
            return _transition || currentState.Elapsed >= _deadline + .1f;
        }
        internal Vector3 TravelForward { get; private set; }
        internal Vector3 Position { get; private set; }
        internal Quaternion Rotation { get; private set; } = Quaternion.identity;
        internal Vector3 Velocity { get; set; }
        private readonly RaycastHit[] _castHits = new RaycastHit[8];
        private readonly Collider[] _overlaps = new Collider[16];
        private static readonly int SolidMask =
            Physics.DefaultRaycastLayers & ~(1 << AvatarImmersiveBackdrop.FootSurfaceLayer);

        internal void SetRotation(Quaternion rotation)
        {
            Rotation = rotation;
            if (Body)
            {
                Body.rotation = rotation;
                Body.transform.rotation = rotation;
            }
        }

        internal void SetPose(Vector3 position, Quaternion rotation)
        {
            Position = position;
            Rotation = rotation;
            Velocity = Vector3.zero;
            if (Body)
            {
                Body.position = position;
                Body.rotation = rotation;
                Body.transform.SetPositionAndRotation(position, rotation);
            }
        }
        private Vector3 _direction, _footprintAxis;
        private float _speed, _dt;
        private Transform _support;
        private Vector3 _supportPoint;
        private RaycastHit _ground;
        private bool _supported, _walkPressed;
        private AvatarMoveCommand _command;

        internal bool Grounded => currentState is PlayerGroundedState;
        internal bool Dashing => currentState == DashingState;
        internal bool Falling => currentState == FallingState;
        private float _descentY;
        internal bool JumpStarted { get; private set; }
        internal bool Landed => currentState is PlayerLandingState || Rolling || currentState == _landRun || currentState == _landSprint;
        internal string LandingClip => Rolling ? "roll" : HardLanding ? "land-high" :
            currentState == _landRun ? "land-run" : currentState == _landSprint ? "land-sprint" : currentState == LightLandingState ? "land-low" : null;
        internal bool HardLanding => currentState == HardLandingState;
        internal bool Jumped { get; private set; }
        internal float TakeoffY { get; private set; }
        internal Vector3 Carry { get; private set; }
        internal float SlopeSpeedModifier { get; private set; } = 1f;

        internal PlayerMovementStateMachine(Rigidbody body, CapsuleCollider capsule, RoomMovementProfile data,
            PrefabLocomotion.Preset gaits = null, OriginalMotionSettings.AirSettings air = null,
            GroundPhysicsProfile physics = null)
        {
            _air = air;
            _physics = physics ?? (gaits != null ? GroundPhysicsProfile.Load(gaits.BodyForm.ToString()) : null);
            Body = body;
            if (Body)
            {
                Body.useGravity = false;
                Body.isKinematic = true;
                Body.interpolation = RigidbodyInterpolation.None;
                Position = Body.transform.position;
                Rotation = Body.transform.rotation;
            }
            Data = data;
            _gaits = gaits;
            _useJumpHeight = air != null || gaits != null;
            _capsule = capsule;
            IdlingState = new Standby(this);
            DashingState = new SprintBS(this);
            LightStoppingState = new WalkToIdle(this);
            MediumStoppingState = new RunToIdle(this);
            HardStoppingState = new SprintToIdle(this);
            WalkingState = new Walk(this);
            RunningState = new Run(this);
            SprintingState = new Sprint(this);
            _landRun = new MovingLanding(this, "FallToGroundRun", RunningState);
            _landSprint = new MovingLanding(this, "FallToGroundSprint", SprintingState);
            JumpingState = new Jump(this, "Jump", null);
            _jumpForWalk = new Jump(this, "JumpForWalk", "walk");
            _jumpForRun = new Jump(this, "JumpForRun", "run");
            _jumpForSprint = new Jump(this, "JumpForSprint", "sprint");
            FallingState = new DropDown(this);
            LightLandingState = new FallOnGroundLit(this);
            HardLandingState = new FallOnGround(this);
            RollingState = new FallToGroundRunHard(this);
            ChangeState(IdlingState);
        }

        internal void Tick(float dt, AvatarMoveCommand command, float speed, bool dash, bool hasGaitSpeed = false)
        {
            SelectState(dt, command, speed, dash, hasGaitSpeed);
            Advance();
        }

        internal void SelectState(float dt, AvatarMoveCommand command, float speed, bool dash, bool hasGaitSpeed,
            GroundAnimator ground = null, bool entryMirror = false)
        {
            _groundClock = ground;
            _entryMirror = entryMirror;
            GroundMirror = null;
            GroundEntryOffset = null;
            if (!Running) ResumingRun = false;
            currentState.Elapsed += dt;
            _dt = dt;
            _walkPressed = command.SlowWalk && !_command.SlowWalk;
            _command = command;
            if (_air != null)
            {
                _jumpRequest = !command.Active || Rolling || HardLanding ? 0f : command.Jump ? _air.jumpBufferSeconds :
                    Mathf.Max(0f, _jumpRequest - dt);
                _launchRemaining = Mathf.Max(0f, _launchRemaining - dt);
            }
            _speed = speed;
            _direction = Vector3.ProjectOnPlane(command.WorldDirection, Vector3.up).normalized;
            Steer();
            JumpStarted = false;
            var previous = currentState;
            Carry = Vector3.zero;
            // Track the previous point of support, independent of our own travel.
            if (_support && Grounded)
            {
                Carry = _support.TransformPoint(_supportPoint) - _ground.point;
                if (Carry.sqrMagnitude > 1e-10f) Position += Carry;
            }
            var center = Position + _capsule.center;
            var reach = Grounded ? Mathf.Max(.1f, _capsule.center.y - _capsule.height * .5f) : Mathf.Max(.01f, -Velocity.y * dt);
            _supported = Physics.Raycast(center, Vector3.down, out _ground, _capsule.center.y + reach,
                SolidMask, QueryTriggerInteraction.Ignore) && _ground.normal.y > 0f && Data.slopeSpeedAngles.Evaluate(Vector3.Angle(_ground.normal, Vector3.up)) > 0f;
            _support = _supported ? _ground.transform : null;
            if (_support) _supportPoint = _support.InverseTransformPoint(_ground.point);

            if (Grounded)
            {
                if (!_supported) { _queuedDash = false; ChangeState(FallingState); }
                else if (!command.Active)
                {
                    _queuedDash = false;
                    ChangeState(_direction == Vector3.zero ? IdlingState : RunningState);
                }
                else if (!MarkedGaits || !Landed || currentState == LightLandingState || _landingPresented || currentState.Elapsed >= .25f)
                    ((PlayerGroundedState)currentState).Dispatch(dash);
            }
            else if (currentState is Jump && Velocity.y <= 0f)
                ChangeState(FallingState);
            if (Falling && _supported && Velocity.y <= 0f)
            {
                ResolveTouchdown();
            }

            if (previous != currentState)
            {
                _landingPresented = false;
                _entrySpeed = Vector3.ProjectOnPlane(Velocity, Vector3.up).magnitude;
                BeginBrake(previous);
                _markedState = null;
                _transition = _unlocked = false;
            }
            else if (!command.Active || BrakeProgress >= 1f) _brake = null;
            if (command.Active)
                _speed = _gaits != null
                    ? TargetsWalk ? _gaits.Walk : TargetsSprint ? _gaits.Sprint : _gaits.Run
                    : hasGaitSpeed ? speed : Data.baseSpeed * (TargetsWalk ? Data.walkModifier : TargetsSprint ? Data.sprintModifier : 1f);
            Grade = _supported ? -Vector3.Dot(_ground.normal, _direction) / Mathf.Max(.25f, _ground.normal.y) : 0f;
        }

        // Animation can supply an authored speed and the end of an accepted burst.
        // It cannot select a different requested gait or cancel a jump/landing.
        internal void Advance(float? startRate = null, bool burstComplete = false)
        {
            if (Dashing && burstComplete)
            {
                var previous = currentState;
                DashingState.CompleteBurst();
                if (previous != currentState)
                {
                    _landingPresented = false;
                    _entrySpeed = Vector3.ProjectOnPlane(Velocity, Vector3.up).magnitude;
                    BeginBrake(previous);
                    _markedState = null;
                    _transition = _unlocked = false;
                    if (_command.Active)
                        _speed = _gaits != null
                            ? TargetsWalk ? _gaits.Walk : TargetsSprint ? _gaits.Sprint : _gaits.Run
                            : Data.baseSpeed * (TargetsWalk ? Data.walkModifier : TargetsSprint ? Data.sprintModifier : 1f);
                }
            }
            if (startRate.HasValue && !Braking)
                _speed = Mathf.Max(_entrySpeed, _speed * Mathf.Max(0f, startRate.Value));
            currentState.PhysicsUpdate();
            Integrate(_dt);
            if (Body)
            {
                Body.position = Position;
                Body.rotation = Rotation;
                Body.transform.SetPositionAndRotation(Position, Rotation);
            }
        }

        private void CapsuleEnds(Vector3 pos, out Vector3 bottom, out Vector3 top, out float radius)
        {
            radius = _capsule.radius;
            var halfAxis = Mathf.Max(0f, _capsule.height * .5f - radius);
            var center = pos + _capsule.center;
            bottom = center - Vector3.up * halfAxis;
            top = center + Vector3.up * halfAxis;
        }

        private bool CastCapsule(Vector3 pos, float radius, Vector3 dir, float distance, out RaycastHit closest)
        {
            closest = default;
            var halfAxis = Mathf.Max(0f, _capsule.height * .5f - _capsule.radius);
            var center = pos + _capsule.center;
            var count = Physics.CapsuleCastNonAlloc(
                center - Vector3.up * halfAxis,
                center + Vector3.up * halfAxis,
                radius, dir, _castHits, distance, SolidMask, QueryTriggerInteraction.Ignore);
            var found = false;
            var best = float.PositiveInfinity;
            for (var i = 0; i < count; i++)
            {
                var hit = _castHits[i];
                if (hit.collider == _capsule || hit.distance >= best) continue;
                best = hit.distance;
                closest = hit;
                found = true;
            }
            return found;
        }

        private void Integrate(float dt)
        {
            if (dt <= 0f) return;
            const float skin = .004f;
            var castRadius = Mathf.Max(.01f, _capsule.radius - skin);
            var grounded = Grounded;

            // 1. Horizontal collide-and-slide along the unified heading velocity.
            var remaining = new Vector3(Velocity.x * dt, 0f, Velocity.z * dt);
            for (var bounce = 0; bounce < 4 && remaining.sqrMagnitude > 1e-10f; bounce++)
            {
                var dist = remaining.magnitude;
                var dir = remaining / dist;
                if (!CastCapsule(Position, castRadius, dir, dist + skin, out var hit))
                {
                    Position += remaining;
                    break;
                }
                var safe = Mathf.Max(0f, hit.distance - skin);
                Position += dir * safe;
                remaining -= dir * safe;
                var normal = hit.normal;
                var walkable = normal.y > 0f && Data.slopeSpeedAngles.Evaluate(Vector3.Angle(normal, Vector3.up)) > 0f;
                if (grounded && !walkable)
                {
                    var flat = new Vector3(normal.x, 0f, normal.z);
                    if (flat.sqrMagnitude > 1e-6f) normal = flat.normalized;
                }
                remaining = Vector3.ProjectOnPlane(remaining, normal);
                if (grounded) remaining.y = 0f;
                var into = Vector3.Dot(Velocity, normal);
                if (into < 0f)
                {
                    var cancel = normal * into;
                    if (grounded) cancel.y = 0f;
                    Velocity -= cancel;
                }
            }

            // 2. Vertical travel with ceiling guard and airborne floor clamp.
            var dy = Velocity.y * dt;
            if (dy > 1e-6f)
            {
                if (CastCapsule(Position, castRadius, Vector3.up, dy + skin, out var ceiling))
                {
                    Position += Vector3.up * Mathf.Max(0f, ceiling.distance - skin);
                    Velocity = new Vector3(Velocity.x, 0f, Velocity.z);
                }
                else Position += Vector3.up * dy;
            }
            else if (dy < -1e-6f)
            {
                if (!grounded && Physics.Raycast(Position + _capsule.center, Vector3.down, out var floor,
                    _capsule.center.y - dy + .01f, SolidMask, QueryTriggerInteraction.Ignore) &&
                    floor.normal.y > 0f && Data.slopeSpeedAngles.Evaluate(Vector3.Angle(floor.normal, Vector3.up)) > 0f)
                {
                    var nextY = Position.y + dy;
                    if (nextY < floor.point.y)
                        Position = new Vector3(Position.x, floor.point.y, Position.z);
                    else Position += Vector3.up * dy;
                }
                else Position += Vector3.up * dy;
            }

            // 3. Final depenetration against static/moving obstacles.
            CapsuleEnds(Position, out var bottom, out var top, out var radius);
            var count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, _overlaps, SolidMask, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var other = _overlaps[i];
                if (!other || other == _capsule) continue;
                if (!Physics.ComputePenetration(_capsule, Position, Quaternion.identity,
                    other, other.transform.position, other.transform.rotation, out var pushDir, out var pushDist))
                    continue;
                if (grounded && pushDir.y < .5f)
                {
                    var flat = new Vector3(pushDir.x, 0f, pushDir.z);
                    if (flat.sqrMagnitude > 1e-6f) pushDir = flat.normalized;
                }
                Position += pushDir * pushDist;
            }
        }

        private void StartJump()
        {
            _jumpRequest = 0f;
            var source = _jumpSource ?? Destination;
            _jumpSpeed = source.JumpSpeed;
            var gait = source == WalkingState ? "walk" : source == RunningState ? "run" :
                source == SprintingState || Dashing ? "sprint" : null;
            ChangeState(gait switch
            {
                "walk" => _jumpForWalk,
                "run" => _jumpForRun,
                "sprint" => _jumpForSprint,
                _ => JumpingState
            });
        }

        private void ResolveTouchdown()
        {
            var step = _capsule.center.y - _capsule.height * .5f;
            if (!Jumped && (_descentY - Position.y) <= step)
            {
                if (_direction == Vector3.zero) ChangeState(IdlingState);
                else OnMove();
            }
            else if (_descentY - Position.y >= Data.hardFallDistance)
                ChangeState(_direction == Vector3.zero || _command.SlowWalk ? HardLandingState : RollingState);
            else if (MarkedGaits && _direction != Vector3.zero && !_command.SlowWalk)
                ChangeState(TakeoffGait == "sprint" || _command.Sprint ? _landSprint : _landRun);
            else ChangeState(LightLandingState);
        }

        private void OnMove()
        {
            ResumingRun = currentState == MediumStoppingState && !_command.Sprint && !_command.SlowWalk &&
                Vector3.ProjectOnPlane(Velocity, Vector3.up).magnitude > .5f * (_gaits?.Run ?? Data.baseSpeed);
            ChangeState(_command.Sprint ? SprintingState : _command.SlowWalk ? WalkingState : RunningState);
        }

        internal RoomHeading Pivot;

        internal float CameraSpeedRatio
        {
            get
            {
                if (Dashing) return Data.dashModifier;
                if (!Moving) return 1f;
                var ratio = _speed * SlopeSpeedModifier / (_gaits?.Run ?? Data.baseSpeed);
                return ratio > 0f ? ratio : 1f;
            }
        }

        private void Steer()
        {
            if (!_command.Active)
            {
                Pivot = default;
                TravelForward = _direction != Vector3.zero ? _direction : Rotation * Vector3.forward;
                return;
            }
            // Wafflus: travel directly along the target input direction while body yaw smoothly turns around its own center.
            Rotation = Pivot.Advance(Data, Rotation, _command, Dashing && !_command.Jump, _dt);
            TravelForward = _direction != Vector3.zero ? _direction : Rotation * Vector3.forward;
        }

        private abstract class PlayerGroundedState : PlayerMovementState
        {
            protected PlayerGroundedState(PlayerMovementStateMachine machine) : base(machine) { }

            internal virtual void Dispatch(bool dash)
            {
                if (stateMachine._command.Jump || stateMachine._jumpRequest > 0f)
                {
                    stateMachine._queuedDash = false;
                    stateMachine.StartJump();
                }
                else if ((dash || stateMachine._queuedDash) && !stateMachine.Dashing)
                {
                    if (stateMachine._groundClock?.Active == true && (stateMachine.Walking || stateMachine.Running))
                    {
                        if (!stateMachine._groundClock.TryExit("sprint-start", stateMachine._dt, stateMachine._entryMirror,
                            out var mirror, out var offset))
                        {
                            stateMachine._queuedDash = true;
                            return;
                        }
                        stateMachine.GroundMirror = mirror;
                        stateMachine.GroundEntryOffset = offset;
                    }
                    stateMachine._queuedDash = false;
                    stateMachine.ChangeState(stateMachine.DashingState);
                }
                else if (stateMachine.MarkedGaits) stateMachine.ResolveNormalMove();
                else HandleInput();
            }
            internal override void PhysicsUpdate()
            {
                Float();
                if (stateMachine.Braking) Move(stateMachine.AdvanceBrakeSpeed());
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
                float distanceToFloatingPoint = SupportHeight(hit) - stateMachine.Position.y;
                // Cancel residual vertical velocity even at exactly zero error. Gravity
                // is applied only in the airborne states to avoid idle oscillation.
                float lift = distanceToFloatingPoint * Mathf.Min(Data.stepReachForce, 1f / stateMachine._dt);
                stateMachine.Velocity = new Vector3(stateMachine.Velocity.x, lift, stateMachine.Velocity.z);
            }

            protected virtual void MoveOnGround()
            {
                var moving = stateMachine._direction != Vector3.zero || stateMachine.Moving && stateMachine.MarkedGaits;
                Move(moving ? stateMachine._speed * stateMachine.SlopeSpeedModifier : 0f);
            }
        }

        private sealed class Standby : PlayerGroundedState
        {
            internal Standby(PlayerMovementStateMachine machine) : base(machine) { }
            internal override void HandleInput()
            {
                if (stateMachine._direction != Vector3.zero) stateMachine.OnMove();
            }
        }

        private abstract class PlayerMovingState : PlayerGroundedState
        {
            protected PlayerMovingState(PlayerMovementStateMachine machine) : base(machine) { }
        }

        private sealed class MovingLanding : PlayerMovingState
        {
            internal readonly string Name;
            internal readonly PlayerMovingState Target;
            internal MovingLanding(PlayerMovementStateMachine machine, string name, PlayerMovingState target) : base(machine)
            {
                Name = name;
                Target = target;
            }
            internal override void Enter() => stateMachine.Jumped = false;
        }

        private sealed class Walk : PlayerMovingState
        {
            internal Walk(PlayerMovementStateMachine machine) : base(machine) { }
            internal override float JumpSpeed => stateMachine._gaits?.Walk ?? Data.weakJump;
            internal override void HandleInput()
            {
                if (stateMachine._direction == Vector3.zero)
                {
                    stateMachine.ChangeState(stateMachine.LightStoppingState);
                }
                else if (!stateMachine._command.SlowWalk) stateMachine.OnMove();
            }
        }

        private sealed class Run : PlayerMovingState
        {
            internal Run(PlayerMovementStateMachine machine) : base(machine) { }
            internal override float JumpSpeed => stateMachine._gaits?.Run ?? Data.mediumJump;
            internal override void HandleInput()
            {
                if (stateMachine._direction == Vector3.zero)
                {
                    stateMachine.ChangeState(stateMachine.MediumStoppingState);
                }
                else if (stateMachine._command.SlowWalk && (stateMachine._walkPressed || Elapsed >= Data.runToWalkTime))
                    stateMachine.ChangeState(stateMachine.WalkingState);
            }
        }

        private sealed class Sprint : PlayerMovingState
        {
            internal Sprint(PlayerMovementStateMachine machine) : base(machine) { }
            internal override float JumpSpeed => stateMachine.SprintSpeed;
            internal override void HandleInput()
            {
                if (stateMachine._direction == Vector3.zero)
                {
                    stateMachine.ChangeState(stateMachine.HardStoppingState);
                }
                else if (stateMachine._command.SlowWalk)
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
                var speed = GetPlayerHorizontalVelocity().magnitude;
                Move(speed < .1f ? 0f : speed * Mathf.Max(0f, 1f - Deceleration * stateMachine._dt));
            }
        }
        private sealed class WalkToIdle : PlayerStoppingState
        {
            internal WalkToIdle(PlayerMovementStateMachine machine) : base(machine) { }
            protected override float Deceleration => Data.lightDeceleration;
            internal override float JumpSpeed => stateMachine._gaits?.Walk ?? Data.weakJump;
        }
        private sealed class RunToIdle : PlayerStoppingState
        {
            internal RunToIdle(PlayerMovementStateMachine machine) : base(machine) { }
            protected override float Deceleration => Data.mediumDeceleration;
            internal override float JumpSpeed => stateMachine._gaits?.Run ?? Data.mediumJump;
        }
        private sealed class SprintToIdle : PlayerStoppingState
        {
            internal SprintToIdle(PlayerMovementStateMachine machine) : base(machine) { }
            protected override float Deceleration => Data.hardDeceleration;
            internal override float JumpSpeed => stateMachine.SprintSpeed;
        }

        private sealed class SprintBS : PlayerGroundedState
        {
            internal override float JumpSpeed => stateMachine.SprintSpeed;
            private float _launchTime;
            internal SprintBS(PlayerMovementStateMachine machine) : base(machine) { }

            internal override void Enter()
            {
                _launchTime = -1f;
            }

            internal void CompleteBurst()
            {
                if (stateMachine._direction == Vector3.zero) stateMachine.ChangeState(stateMachine.HardStoppingState);
                else if (stateMachine._command.SlowWalk) stateMachine.ChangeState(stateMachine.WalkingState);
                else stateMachine.ChangeState(stateMachine.SprintingState);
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
                else if (stateMachine._command.SlowWalk)
                    stateMachine.ChangeState(stateMachine.RunningState);
                else stateMachine.ChangeState(stateMachine.SprintingState);
            }

            protected override void MoveOnGround()
            {
                if (stateMachine._gaits != null)
                {
                    float dt = stateMachine._dt;
                    var preset = stateMachine._gaits;
                    var burstSpeed = stateMachine.MarkedGaits ? stateMachine._speed :
                        (preset.Distance(Elapsed + dt) - preset.Distance(Elapsed)) / dt;
                    Move(burstSpeed * stateMachine.SlopeSpeedModifier);
                    return;
                }
                var acceleration = _launchTime < 0f ? 0f : (Elapsed - _launchTime + stateMachine._dt) / .09f;
                var speed = Mathf.SmoothStep(stateMachine._entrySpeed, Data.baseSpeed * Data.dashModifier, acceleration);
                Move(speed * stateMachine.SlopeSpeedModifier);
            }
        }

        private abstract class PlayerAirborneState : PlayerMovementState
        {
            protected PlayerAirborneState(PlayerMovementStateMachine machine) : base(machine) { }
            protected void ApplyAirInput()
            {
                if (!stateMachine._command.Active) return;
                var direction = stateMachine._direction;
                var speed = GetPlayerHorizontalVelocity().magnitude;
                if (stateMachine._carryJump && (direction == Vector3.zero || stateMachine._launchRemaining > 0f))
                {
                    Move(speed);
                    return;
                }
                var cap = stateMachine._jumpSpeed;
                var response = direction == Vector3.zero ? Data.airBrakeSeconds : Data.airControlSeconds;
                var nextSpeed = Mathf.MoveTowards(speed, direction == Vector3.zero ? 0f : cap,
                    cap * stateMachine._dt / Mathf.Max(.01f, response));
                Move(nextSpeed);
            }

            internal override void PhysicsUpdate()
            {
                // The floating state handles support. Only airborne states apply scene gravity.
                stateMachine.Velocity += Vector3.down * (stateMachine.Gravity * stateMachine._dt);
            }
        }

        private sealed class Jump : PlayerAirborneState
        {
            internal readonly string Name;
            private readonly string _gait;
            internal Jump(PlayerMovementStateMachine machine, string name, string gait) : base(machine)
            {
                Name = name;
                _gait = gait;
            }
            internal override void Enter()
            {
                stateMachine.TakeoffGait = _gait;
                stateMachine._launchRemaining = stateMachine._air?.stopAnimatorMoveTime.For(_gait) ?? 0f;
                stateMachine.Jumped = stateMachine.JumpStarted = true;
                stateMachine.TakeoffY = stateMachine.Position.y;
                var forward = stateMachine._direction;
                if (stateMachine._jumpSpeed <= 0f) stateMachine._jumpSpeed = stateMachine._gaits?.Run ?? Data.mediumJump;
                var angle = Vector3.Angle(stateMachine._ground.normal, Vector3.up);
                var force = forward * stateMachine._jumpSpeed;
                // A burst or braking stride can be far from its nominal loop speed.
                // Preserve horizontal speed, including a release on the takeoff tick.
                var incoming = GetPlayerHorizontalVelocity();
                stateMachine._carryJump = stateMachine.MarkedGaits && incoming.sqrMagnitude > .0001f;
                if (stateMachine._carryJump)
                {
                    force = stateMachine._command.Active ? stateMachine.TravelForward * incoming.magnitude : incoming;
                    stateMachine._jumpSpeed = incoming.magnitude;
                }
                // Compensate the semi-implicit first gravity step for a height in metres.
                force.y = !stateMachine._useJumpHeight ? Data.jumpForce :
                    Mathf.Sqrt(2f * Data.jumpGravity * Data.jumpHeight) + .5f * stateMachine._dt * Data.jumpGravity;
                if (!stateMachine._carryJump && stateMachine.Velocity.y > .01f)
                {
                    var factor = Data.uphillJump.Evaluate(angle);
                    force.x *= factor;
                    force.z *= factor;
                }
                if (stateMachine.Velocity.y < -.01f) force.y *= Data.downhillJump.Evaluate(angle);
                stateMachine.Velocity = force;
            }

            internal override void PhysicsUpdate()
            {
                base.PhysicsUpdate();
                // Enter already queued the launch impulse for the first physics step.
                if (Elapsed > 0f) ApplyAirInput();
                if (!stateMachine._useJumpHeight && stateMachine.Velocity.y > 0f)
                    stateMachine.Velocity += Vector3.down * (stateMachine.Velocity.y * Data.jumpDeceleration * stateMachine._dt);
            }
        }

        private sealed class DropDown : PlayerAirborneState
        {
            internal DropDown(PlayerMovementStateMachine machine) : base(machine) { }
            internal override void Enter()
            {
                stateMachine._descentY = stateMachine.Position.y;
                stateMachine.Velocity = GetPlayerHorizontalVelocity();
                if (stateMachine.Jumped) return;
                stateMachine._carryJump = false;
                stateMachine._jumpSpeed = Mathf.Max(stateMachine._gaits?.Run ?? Data.mediumJump, stateMachine.Velocity.magnitude);
            }
            internal override void PhysicsUpdate()
            {
                ApplyAirInput();
                var nextY = Mathf.Max(stateMachine.Velocity.y - stateMachine.Gravity * stateMachine._dt, -Data.fallSpeedLimit);
                stateMachine.Velocity = new Vector3(stateMachine.Velocity.x, nextY, stateMachine.Velocity.z);
            }
        }

        private abstract class PlayerLandingState : PlayerGroundedState
        {
            protected PlayerLandingState(PlayerMovementStateMachine machine) : base(machine) { }
            internal override void Enter() => stateMachine.Jumped = false;
            protected override void MoveOnGround() => Move(0f);
            internal override void HandleInput()
            {
                if (stateMachine._direction != Vector3.zero) stateMachine.OnMove();
                else if (stateMachine.Finished(stateMachine.HardLanding ? 55f / 30f : 25f / 30f))
                    stateMachine.ChangeState(stateMachine.IdlingState);
            }
        }

        private sealed class FallOnGroundLit : PlayerLandingState
        {
            internal FallOnGroundLit(PlayerMovementStateMachine machine) : base(machine) { }
            protected override void MoveOnGround()
            {
                if (!stateMachine.MarkedGaits && stateMachine._gaits != null && stateMachine._command.Sprint)
                    Move(stateMachine._direction == Vector3.zero ? 0f : stateMachine.SprintSpeed * stateMachine.SlopeSpeedModifier);
                else base.MoveOnGround();
            }
        }

        private sealed class FallOnGround : PlayerLandingState
        {
            internal FallOnGround(PlayerMovementStateMachine machine) : base(machine) { }

            // Wafflus hard landing: movement release and return to idle are distinct
            // events. Jump is disabled for the whole state. Dash is a separate action.
            internal override void Dispatch(bool dash)
            {
                if (!stateMachine.MarkedGaits) { HandleInput(); return; }
                if (dash)
                    stateMachine.ChangeState(stateMachine.DashingState);
                else if (stateMachine._unlocked && !stateMachine._command.SlowWalk &&
                    stateMachine._direction != Vector3.zero)
                    stateMachine.ChangeState(stateMachine.RunningState);
                else if (stateMachine.Finished(55f / 30f))
                    stateMachine.ChangeState(stateMachine.IdlingState);
            }
        }

        private sealed class FallToGroundRunHard : PlayerGroundedState
        {
            internal FallToGroundRunHard(PlayerMovementStateMachine machine) : base(machine) { }
            internal override void Dispatch(bool dash) => HandleInput();
            internal override void Enter()
            {
                stateMachine.Jumped = false;
            }
            internal override void HandleInput()
            {
                if (!stateMachine.Finished(32f / 30f)) return;
                if (stateMachine._direction == Vector3.zero) stateMachine.ChangeState(stateMachine.MediumStoppingState);
                else stateMachine.OnMove();
            }
            protected override void MoveOnGround()
            {
                // The clip controls recovery time. Live input steers the roll just like ground travel.
                if (stateMachine._direction != Vector3.zero)
                {
                    Move(Data.baseSpeed);
                    return;
                }
                var duration = stateMachine._markedState == this && stateMachine._deadline > 0f
                    ? stateMachine._deadline : 35f / 30f;
                var phase = Mathf.InverseLerp(.45f, 32f / 35f, Elapsed / duration);
                Move(Data.baseSpeed * Mathf.SmoothStep(1f, 0f, phase));
            }
        }
    }
}
