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

    // SceneRig presents the interpolated body before motion sampling (9000). The feet consume
    // the resulting pose after behavior (10000) and before UniVRM (11000).
    [DefaultExecutionOrder(10500)]
    [DisallowMultipleComponent]
    internal sealed class AvatarRoomMotor : MonoBehaviour
    {
        private const float TurnDegreesPerSecond = 600f;
        private const float FallbackWalkSpeed = 1.1f;
        private const float FallbackRunSpeed = 3.8f;
        private const float FallbackSprintSpeed = 5.4f;
        private PackageMotionInstance _motion;
        private RoomMovementProfile _profile;
        private PrefabLocomotion.Preset _gaits;
        private bool _ownsProfile;
        private Rigidbody _body;
        private CapsuleCollider _capsule;
        private PhysicsMaterial _material;
        private PlayerMovementStateMachine _machine;
        private AvatarMoveCommand _command;
        private bool _pendingJump, _pendingDash, _sprintHeld;
        private bool _startedJump, _landed;
        private string _lastState, _boundClip;
        private bool _sprintMirror;

        private void EndSprintStart()
        {
            if (_motion?.SprintStartId != null && _motion.CurrentActionId == _motion.SprintStartId)
                _motion.CancelAction(_motion.SprintStartId);
            if (_motion?.MovementTransition is "sprint-start" or "dash") _motion.PlayMovementTransition(null);
        }

        private void OnMovementMarker(string key, bool transition)
        {
            if (_boundClip == key) _machine?.OnMarker(transition);
        }

        private void PlayStateClip(string key)
        {
            _motion.PlayMovementTransition(key);
            _boundClip = _motion.MovementTransition;
            _machine.BindClip(_motion.TransitionDuration);
        }
        private Vector3 _lastPosition, _carry;
        private float _blockedTime;
        internal bool InPhysics => _machine != null;
        private AvatarFootPlacement _feet;
        private AvatarRoomNavigation _navigation;
        private Transform _navigationWorld;

        internal bool Navigating => _navigation != null && (_navigation.Roaming || _navigation.Following);

        internal void StopNavigation() => _navigation?.Stop();

        private void OnDisable() => PausePhysics();

        private void OnDestroy()
        {
            if (_motion != null) _motion.MovementMarker -= OnMovementMarker;
            ReleaseNavigation();
            if (_body) Destroy(_body.gameObject);
            if (_material) Destroy(_material);
            if (_ownsProfile && _profile) Destroy(_profile);
        }

        private void ReleaseNavigation()
        {
            _navigation?.Dispose();
            _navigation = null;
            _navigationWorld = null;
        }

        internal AvatarMoveCommand Navigate(Transform world, AvatarMoveCommand command, bool roam,
            Vector3? destination, float dt)
        {
            if (_navigationWorld != world) ReleaseNavigation();
            if (!command.Active || command.Jump || command.Sprint || command.WorldDirection.sqrMagnitude > 1e-4f ||
                world == null || _motion.BodyProfile?.CanMove != true || _machine?.Dashing == true)
            {
                StopNavigation();
                return command;
            }
            if (!Grounded) return command;
            var position = transform.position - Vector3.up * StandingRootY;
            if (roam || destination.HasValue)
            {
                _navigationWorld = world;
                _navigation ??= new AvatarRoomNavigation(world, _capsule);
                if (destination.HasValue) _navigation.WalkTo(position, destination.Value);
                else _navigation.ToggleRoaming();
            }
            if (!Navigating) return command;
            return new AvatarMoveCommand(_navigation.Advance(position, dt), false, true, false);
        }
        internal bool Sprinting { get; private set; }
        private string _manualGaitId;
        private string _jumpAction;
        private int _simulationFrame = -1;
        internal PackageMotionInstance Motion => _motion;
#if UNITY_EDITOR
        internal CapsuleCollider PracticeCapsule => _capsule;
        internal Vector3 PracticeVelocity => _body.linearVelocity;
        internal string PracticeState => _machine?.StateName;
        internal float BrakeProgress => _machine?.BrakeProgress ?? 0f;
        internal float BrakeSpeed => _machine?.Braking == true ? _machine.BrakeSpeed : 0f;
        internal AvatarFootPlacement PracticeFeet => _feet;
        internal RoomMovementProfile PracticeProfile => _profile;
        internal PrefabLocomotion.Preset PracticeGaits => _gaits;

        internal void PreparePractice(Vector3 spawn)
        {
            if (!_ownsProfile)
            {
                _profile = Instantiate(_profile);
                _ownsProfile = true;
            }
            _gaits = _gaits.PracticeCopy();
            transform.position = spawn + Vector3.up * StandingRootY;
        }
#endif
        internal bool Grounded => _machine?.Grounded == true;
        internal float StandingRootY { get; private set; }

        internal void Configure(PackageMotionInstance motion, Bounds restBounds)
        {
            if (_motion != null) _motion.MovementMarker -= OnMovementMarker;
            _motion = motion;
            if (_motion != null) _motion.MovementMarker += OnMovementMarker;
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
            _gaits = TryGetComponent<PrefabLocomotion>(out var movement) ? PrefabLocomotion.For(movement.form) : null;
            _profile = Resources.Load<RoomMovementProfile>("RoomMovementProfile");
            _ownsProfile = !_profile;
            if (_ownsProfile) _profile = ScriptableObject.CreateInstance<RoomMovementProfile>();

            // Keep physics independent of model retargeting, root motion and presentation transforms.
            var actor = new GameObject("Room floating capsule") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            actor.SetActive(false);
            _body = actor.AddComponent<Rigidbody>();
            _body.useGravity = false;
            _body.constraints = RigidbodyConstraints.FreezeRotation;
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _capsule = actor.AddComponent<CapsuleCollider>();
            _capsule.excludeLayers = 1 << AvatarImmersiveBackdrop.FootSurfaceLayer;
            // ResizableCapsuleCollider: lift the bottom only. Keep low furniture solid.
            var step = Mathf.Min(height * _profile.stepHeightPercentage, height - 2f * radius);
            _capsule.height = height - step;
            _capsule.radius = radius;
            _capsule.center = Vector3.up * ((height + step) * .5f);
            _material = new PhysicsMaterial("Room movement")
            {
                staticFriction = 0f, dynamicFriction = 0f, frictionCombine = PhysicsMaterialCombine.Minimum
            };
            _capsule.sharedMaterial = _material;
        }

        private static float FallbackManualSpeed(bool sprint, bool slowWalk) =>
            sprint ? FallbackSprintSpeed : slowWalk ? FallbackWalkSpeed : FallbackRunSpeed;

        internal void StopManualMotion()
        {
            _command = default;
            _pendingDash = _pendingJump = _sprintHeld = false;
            Sprinting = false;
            if (_boundClip is "sprint-start" or "dash") EndSprintStart();
            _lastState = _boundClip = null;
            FinishManualGait();
        }

        private void FinishManualGait()
        {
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

        internal void PausePhysics()
        {
            if (!InPhysics) return;
            StopNavigation();
            StopManualMotion();
            _motion?.PlayMovementTransition(null);
            if (_jumpAction != null && _motion?.CurrentActionId == _jumpAction) _motion.CancelAction(_jumpAction);
            _jumpAction = null;
            _startedJump = _landed = false;
            _simulationFrame = -1;
            _blockedTime = 0f;
            _carry = Vector3.zero;
            _feet?.Reset();
            if (_motion != null) _motion.GroundGrade = 0f;
            _machine = null;
            if (_body) _body.gameObject.SetActive(false);
        }

        internal void LeaveRoom(Vector3 origin)
        {
            ReleaseNavigation();
            var active = InPhysics;
            PausePhysics();
            if (!active) return;
            transform.position = origin;
            if (_motion.Gait != null) _motion.FinishAction(_motion.CurrentActionId);
        }

        internal void Submit(AvatarMoveCommand command)
        {
            if (!InPhysics)
            {
                var feet = transform.position - Vector3.up * StandingRootY;
                // Snap only at spawn, before the first interpolation pair.
                if (Physics.Raycast(feet + Vector3.up * .2f, Vector3.down, out var hit, .4f,
                    Physics.DefaultRaycastLayers & ~(1 << AvatarImmersiveBackdrop.FootSurfaceLayer),
                    QueryTriggerInteraction.Ignore) && hit.normal.y >= .707f) feet.y = hit.point.y;
                _body.transform.SetPositionAndRotation(feet, transform.rotation);
                _body.gameObject.SetActive(true);
                _body.linearVelocity = Vector3.zero;
                _body.angularVelocity = Vector3.zero;
                _lastPosition = feet;
                _machine = new PlayerMovementStateMachine(_body, _capsule, _profile, _gaits);
            }
            if (!command.Active && _command.Active) StopManualMotion();
            _command = command;
            _pendingJump |= command.Active && command.Jump;
            _pendingDash |= command.Active && command.Sprint && !_sprintHeld;
            _sprintHeld = command.Active && command.Sprint;
        }

        private void FixedUpdate() => StepPhysics(Time.fixedDeltaTime);

        internal void StepPhysics(float dt)
        {
            if (!InPhysics || _motion.DanceActive) return;
            var input = _command;
            var direction = input.Active ? input.WorldDirection : _motion.Gait != null ? transform.forward : Vector3.zero;
            var gait = input.Active ? _motion.BodyProfile?.Gait(SelectManualGait(input.Sprint, input.SlowWalk)) : _motion.Gait;
            var speed = gait?.metersPerSecond ?? FallbackManualSpeed(input.Sprint, input.SlowWalk);
            var wasLanding = _machine.Landed;
            _machine.Tick(dt, new AvatarMoveCommand(direction, input.Sprint, input.SlowWalk, _pendingJump, input.Active),
                speed, _pendingDash);
            _pendingJump = _pendingDash = false;
            _startedJump |= _machine.JumpStarted;
            _landed |= !wasLanding && _machine.Landed;
            _carry += _machine.Carry;
        }

        // Cinemachine, IK and the distance-driven animation all read the same rendered pose.
        internal void Present(float dt)
        {
            if (!InPhysics) return;
            _simulationFrame = Time.frameCount;
            var command = _command;
            var position = _body.transform.position;
            var moved = Vector3.ProjectOnPlane(position - _lastPosition - _carry, Vector3.up).magnitude;
            _carry = Vector3.zero;
            _lastPosition = position;
            transform.position = position + Vector3.up * StandingRootY;
            if (!command.Active)
            {
                if (_body.rotation != transform.rotation) _body.rotation = transform.rotation;
            }
            else if (_gaits == null) transform.rotation = _body.transform.rotation;
            else
            {
                // The capsule still owns physics. Sample steering every rendered frame,
                // even when no fixed step ran, including during landing recovery.
                var direction = Vector3.ProjectOnPlane(command.WorldDirection, Vector3.up);
                if (direction.sqrMagnitude > 1e-6f)
                {
                    float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                    float next = Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, _machine.TurnRate * dt);
                    transform.rotation = Quaternion.Euler(0f, next, 0f);
                }
            }

            _motion.GroundGrade = Grounded ? _machine.Grade : 0f;
            var prior = _motion.Gait;
            if (prior != null)
            {
                _motion.SetTravel(prior, Grounded ? moved : 0f);
            }
            // Only finish a scripted loop once physics has actually stopped it.
            // Tangential movement along a collider still advances the stride.
            if (!command.Active && prior != null && Grounded && moved < prior.metersPerSecond * dt * .15f)
            {
                _blockedTime += dt;
                if (_blockedTime >= .12f) _motion.FinishAction(_motion.CurrentActionId);
            }
            else _blockedTime = 0f;

            var landed = _landed;
            _landed = false;
            if (!command.Active)
            {
                _startedJump = false;
                if (_motion.MovementTransition == "fall-loop") _motion.PlayMovementTransition(null);
                if (Grounded) _jumpAction = null;
                return;
            }
            var entered = _lastState != _machine.StateName;
            var fromSprintStart = entered && (_boundClip is "sprint-start" or "dash");
            if (fromSprintStart)
            {
                EndSprintStart();
                _boundClip = null;
            }
            _lastState = _machine.StateName;
            Sprinting = _machine.Sprinting;
            var desired = _machine.Moving ? SelectManualGait(Sprinting, _machine.Walking) :
                landed && !_machine.HardLanding && !_machine.Rolling && command.WorldDirection.sqrMagnitude > .0001f
                    ? SelectManualGait(command.Sprint, command.SlowWalk) : null;
            var previous = _manualGaitId == _motion.CurrentActionId ? prior : null;
            var phase = _motion.GaitPhase;
            if (_machine.Dashing)
            {
                if (entered)
                {
                    _sprintMirror = prior != null && _motion.LeftFootBehind;
                    FinishManualGait();
                    _motion.StartSprint(_sprintMirror);
                    _boundClip = _motion.MovementTransition;
                    if (_gaits == null) _machine.BindClip(_motion.TransitionDuration);
                }
                return;
            }
            if (_startedJump)
            {
                _startedJump = false;
                var mirror = (fromSprintStart || prior != null) && _motion.LeftFootBehind;
                _jumpAction = _motion.BodyProfile?.JumpActionId(fromSprintStart ? SelectManualGait(true, false) : _manualGaitId);
                FinishManualGait();
                if (_jumpAction != null) _motion.StartJump(_jumpAction, mirror);
            }
            if (!Grounded)
            {
                if (_machine.Falling && _motion.MovementTransition != "fall-loop" &&
                    (_motion.CurrentActionId == null || _motion.CurrentActionId == _jumpAction || prior != null))
                {
                    FinishManualGait();
                    _motion.StartFalling(_jumpAction);
                }
                return;
            }
            if (_motion.MovementTransition == "fall-loop") _motion.PlayMovementTransition(null);
            if (landed && _jumpAction != null)
            {
                if (_motion.CurrentActionId == _jumpAction) _motion.CancelAction(_jumpAction);
                _jumpAction = null;
            }
            if (desired != null)
            {
                if (_motion.CurrentActionId != desired) _motion.RequestAction(desired);
                _manualGaitId = desired;
                if (_motion.Gait != null) _motion.SetTravel(_motion.Gait, moved);
            }
            else FinishManualGait();

            var current = _motion.Gait;
            if (current == null && _motion.CurrentActionId != null) return;
            if (fromSprintStart && Sprinting && current != null)
                _motion.MatchSprintStride(_sprintMirror, _gaits?.SprintPhase ?? .45f);
            else if (fromSprintStart && current?.action == "run")
                _motion.ReturnToRun(_gaits, true, _sprintMirror, phase);
            else if (entered && _machine.Stopping)
            {
                var left = _gaits != null && _machine.StopKey == "sprint"
                    ? !_motion.LeftFootBehind
                    : fromSprintStart ? !_sprintMirror : phase < .5f;
                PlayStateClip(_machine.StopKey + (left ? "-stop-left" : "-stop-right"));
            }
            else if (landed)
                PlayStateClip(_machine.Rolling ? "roll" : _machine.HardLanding ? "land-high" :
                    command.WorldDirection.sqrMagnitude < .0001f || command.SlowWalk ? "land-low" :
                    command.Sprint ? "land-sprint" : "land-run");
            // The body lane blends from the cached landing pose into the new gait.
            // Do not keep a stationary recovery layered over moving legs.
            else if (current != null && previous == null && _motion.MovementTransition is "land-high" or "land-low")
                _motion.PlayMovementTransition(null);
            else if (current != null && previous == null && !(_motion.MovementTransition?.StartsWith("land-") ?? false))
                _motion.PlayMovementTransition(current.action switch
                {
                    "run" => "run-start", "sprint" => "sprint-start", _ => null
                });
            else if (previous?.action == "walk" && current?.action == "run")
                _motion.PlayMovementTransition("run-start", _motion.LeftFootBehind);
            else if (previous?.action == "sprint" && current?.action == "run")
                _motion.ReturnToRun(_gaits, false, _motion.LeftFootBehind, phase);
            else if (previous?.action == "run" && current?.action == "walk")
                _motion.PlayMovementTransition("run-to-walk", _motion.LeftFootBehind);
            if (_gaits != null)
                _motion.SyncBrake(_gaits, _machine.Braking ? _machine.BrakeTime : -1f,
                    _profile.brakeBlendSeconds, _profile.brakePlayback);
        }

        private void LateUpdate() => ApplyGrounding(Time.deltaTime);

        internal void ApplyGrounding(float dt)
        {
            if (_feet == null) return;
            if (_simulationFrame != Time.frameCount || !Grounded || _machine.Rolling || _machine.Dashing || _machine.HardLanding || _motion.DanceActive)
            {
                _feet.Reset();
                return;
            }
            _feet.Apply(transform, dt, _machine.Grade);
        }
    }
}
