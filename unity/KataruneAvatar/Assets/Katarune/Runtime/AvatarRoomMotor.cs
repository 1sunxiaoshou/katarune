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
        internal readonly bool Navigation;
        internal readonly Vector2 LocalDirection;

        internal AvatarMoveCommand(Vector3 worldDirection, bool sprint, bool slowWalk, bool jump, bool active = true, bool navigation = false, Vector2 localDirection = default)
        {
            WorldDirection = worldDirection;
            Sprint = sprint;
            SlowWalk = slowWalk;
            Jump = jump;
            Active = active;
            Navigation = navigation;
            LocalDirection = localDirection.normalized;
        }
    }

    // Physics-time intent, independent of render frequency. Never replay edge actions.
    internal struct GroundMoveIntent
    {
        private AvatarMoveCommand _last;
        private float _gap;

        internal AvatarMoveCommand Resolve(AvatarMoveCommand raw, bool moving, bool dash, float dt, float grace)
        {
            if (!raw.Active || raw.Navigation || raw.Jump || dash)
            {
                this = default;
                return raw;
            }
            if (raw.WorldDirection.sqrMagnitude > .0001f)
            {
                this = default;
                _last = raw;
                return raw;
            }
            _gap += dt;
            if (moving && _last.Active && _gap <= grace + .000001f)
            {
                return _last;
            }
            this = default;
            return raw;
        }
    }

    // SceneRig presents the interpolated body before motion sampling (9000). The feet consume
    // the resulting pose after behavior (10000) and before UniVRM (11000).
    [DefaultExecutionOrder(10500)]
    [DisallowMultipleComponent]
    internal sealed class AvatarRoomMotor : MonoBehaviour
    {
        private const float FallbackWalkSpeed = 1.1f;
        private const float FallbackRunSpeed = 3.8f;
        private const float FallbackSprintSpeed = 5.4f;
        private PackageMotionInstance _motion;
        private GroundPhysicsProfile _groundPhysics;
        private RoomMovementProfile _profile;
        private PrefabLocomotion.Preset _gaits;
        private bool _ownsProfile;
        private Rigidbody _body;
        private CapsuleCollider _capsule;
        private PhysicsMaterial _material;
        private PlayerMovementStateMachine _machine;
        private GroundAnimator Ground => _motion?.Ground;
        private OriginalFootPlacement _originalFeet;
        private AvatarMoveCommand _command;
        private bool _pendingJump, _pendingDash, _sprintHeld;
        private bool _startedJump, _landed;
        private string _lastState, _boundClip;
        private bool _sprintMirror;
        private float _lastGroundPhase;
        private bool _lastGroundMirror;

        private void EndSprintStart()
        {
            if (_motion?.SprintStartId != null && _motion.CurrentActionId == _motion.SprintStartId)
                _motion.CancelAction(_motion.SprintStartId);
            if (_motion?.MovementTransition is "sprint-start" or "dash") _motion.PlayMovementTransition(null);
            if (_machine?.Moving != true) FinishManualGait();
        }

        private void OnMovementMarker(string key, bool transition)
        {
            if (_boundClip == key) _machine?.OnMarker(transition);
        }

        private bool EntryMirror() => _motion.FootLead is float lead && Mathf.Abs(lead) > .03f
            ? lead > 0f : _motion.LeftFootBehind;

        private void FollowGround()
        {
            if (_motion.CurrentActionId != null && !_motion.DanceActive) _motion.CancelAction();
            _manualGaitId = null;
            _motion.FollowGround();
        }

        private void PlayStateClip(string key, PackageMotionInstance.AirPose air = default)
        {
            var mirror = Ground != null && key is ("land-run" or "land-sprint") &&
                (air.Key is "jump" or "jump-walk" or "jump-run" or "jump-sprint"
                    ? _motion.Mirrored(air.Key) : EntryMirror());
            _motion.PlayMovementTransition(key, mirror, air);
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
            return new AvatarMoveCommand(_navigation.Advance(position, dt), false, true, false, navigation: true);
        }
        internal bool Sprinting { get; private set; }
        private string _manualGaitId;
        private string _jumpAction;
        private int _simulationFrame = -1;
        private int _manualStepFrame = -1;
        internal PackageMotionInstance Motion => _motion;
#if UNITY_EDITOR
        internal CapsuleCollider PracticeCapsule => _capsule;
        internal Vector3 PracticeVelocity => _machine?.Velocity ?? Vector3.zero;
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
            _groundPhysics = Ground != null ? GroundPhysicsProfile.Load(Ground.Profile) : null;
            if (motion.UsesOriginalAvatar)
                _originalFeet = new OriginalFootPlacement(motion, _groundPhysics);
            else if (motion.Grounding != null) _feet = new AvatarFootPlacement(motion);
            var body = motion.Body;
            var height = body != null && body.height > 0f
                ? body.height
                : Mathf.Clamp(hasBounds ? restBounds.size.y * .88f : 1.4f, .4f, 2.5f);
            var radius = body != null && body.radius > 0f
                ? body.radius
                : Mathf.Clamp(height * .15f, .08f, Mathf.Min(.45f, height * .4f));
            // OriginalAvatar bundles do not carry the native prefab component.
            var preset = Ground != null ? PrefabLocomotion.For(motion.BodyForm) :
                TryGetComponent<PrefabLocomotion>(out var movement) ? PrefabLocomotion.For(movement.form) : null;
            _gaits = preset?.WithSpeeds(motion.BodyProfile);
            _profile = Resources.Load<RoomMovementProfile>("RoomMovementProfile");
            _ownsProfile = !_profile;
            if (_ownsProfile) _profile = ScriptableObject.CreateInstance<RoomMovementProfile>();

            // Keep physics independent of model retargeting, root motion and presentation transforms.
            var actor = new GameObject("Room floating capsule") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            actor.SetActive(false);
            _body = actor.AddComponent<Rigidbody>();
            _body.useGravity = false;
            _body.isKinematic = true;
            _body.constraints = RigidbodyConstraints.FreezeRotation;
            _body.interpolation = RigidbodyInterpolation.None;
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
            _motion?.LeaveGround();
            _intent = default;
            _stoppedRunPhase = null;
            _inPlaceHeading = default;
            _motion?.SetPivot(0f, 1f, 0f);
            if (Ground != null && _motion.MovementTransition != null) _motion.PlayMovementTransition(null);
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
                if (_motion?.CurrentActionId == _manualGaitId) _motion.CancelAction(_manualGaitId);
                _manualGaitId = null;
            }
            if (_motion?.Gait != null) _motion.CancelAction(_motion.CurrentActionId);
        }

        internal string SelectManualGait(bool sprint, bool slowWalk)
        {
            var profile = _motion?.BodyProfile;
            if (profile == null || !profile.CanMove) return null;
            if (sprint) return profile.SprintActionId;
            if (slowWalk) return profile.WalkActionId;
            return profile.RunActionId;
        }

        private GroundMoveIntent _intent;
        private float? _stoppedRunPhase;
        private RoomHeading _inPlaceHeading;
        internal float CameraSpeedRatio => _machine?.CameraSpeedRatio ?? 1f;
        internal bool CameraWalking => _machine?.TargetsWalk == true;
        internal bool Turning => InPhysics ? _machine.Pivot.Turning : _inPlaceHeading.Turning;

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
            transform.rotation = _inPlaceHeading.Advance(_profile, transform.rotation, command, false, dt);
            _motion.SetPivot(_inPlaceHeading.Angle, _inPlaceHeading.Progress, _inPlaceHeading.Elapsed);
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
                }
            }
            else if (_manualGaitId != null) FinishManualGait();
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
            _manualStepFrame = -1;
            _blockedTime = 0f;
            _carry = Vector3.zero;
            _originalFeet?.Reset();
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
                _lastPosition = feet;
                _machine = new PlayerMovementStateMachine(_body, _capsule, _profile, _gaits, _motion.Air, _groundPhysics);
            }
            if (!command.Active && _command.Active) StopManualMotion();
            // Latch input for Present() to step heading and kinematic movement on the same frame.
            _command = command;
            _pendingJump |= command.Active && command.Jump;
            _pendingDash |= command.Active && command.Sprint && !_sprintHeld;
            _sprintHeld = command.Active && command.Sprint;
        }

        internal void StepPhysics(float dt)
        {
            _manualStepFrame = Time.frameCount;
            StepSimulation(dt);
        }

        private void StepSimulation(float dt)
        {
            if (!InPhysics || _motion.DanceActive) return;
            var input = _command;
            var direction = input.Active ? input.WorldDirection : _motion.Gait != null ? transform.forward : Vector3.zero;
            _machine.ObserveClip(_lastState, _motion.MovementTransition, _motion.TransitionDuration > 0 ? _motion.TransitionTime / _motion.TransitionDuration : 0f, _motion.AnimatorMovement);
            var previousLanding = _machine.LandingClip;
            var raw = new AvatarMoveCommand(direction, input.Sprint, input.SlowWalk, _pendingJump, input.Active, input.Navigation, input.LocalDirection);
            var command = _intent.Resolve(raw, _machine.Moving || _machine.Dashing, _pendingDash, dt, _profile.movementGraceSeconds);
            var gait = input.Active ? _motion.BodyProfile?.Gait(SelectManualGait(command.Sprint, command.SlowWalk)) : _motion.Gait;
            var speed = gait?.metersPerSecond ?? FallbackManualSpeed(command.Sprint, command.SlowWalk);
            var entryMirror = EntryMirror();
            if (Ground?.Active == true)
            {
                _lastGroundPhase = Ground.Phase;
                _lastGroundMirror = Ground.Mirror;
            }
            _machine.SelectState(dt, command, speed, _pendingDash, gait != null, Ground, entryMirror);
            if (Ground != null && command.Active && _machine.Grounded && !_machine.Landed)
            {
                var request = _machine.GroundRequest;
                var resumeAction = previousLanding switch
                {
                    "land-sprint" => "sprint",
                    "land-run" or "roll" => "run",
                    _ => _motion.Gait?.action
                };
                var resumePhase = previousLanding is "land-run" or "land-sprint"
                    ? _motion.LandingResumePhase(previousLanding)
                    : _motion.GaitPhase;
                Ground.Step(request, _machine.GroundMirror, _machine.GroundEntryOffset, dt,
                    resumeAction, resumePhase, entryMirror);
                _machine.Advance(Ground.StartRate, Ground.BurstComplete);
            }
            else
            {
                _motion.LeaveGround();
                _machine.Advance();
            }
            _pendingJump = false;
            _pendingDash = false;
            _startedJump |= _machine.JumpStarted;
            _landed |= _machine.Landed && previousLanding != _machine.LandingClip;
            _carry += _machine.Carry;
        }

        // Heading, kinematic travel, Cinemachine, IK and animation all run on the same render frame.
        internal void Present(float dt)
        {
            if (!InPhysics) return;
            _simulationFrame = Time.frameCount;
            var command = _command;
            if (!command.Active && _machine.Rotation != transform.rotation)
                _machine.SetRotation(transform.rotation);
            if (_manualStepFrame != Time.frameCount && dt > 0f)
            {
                var clamped = Mathf.Min(dt, .1f);
                var steps = Mathf.Max(1, Mathf.CeilToInt(clamped / .025f));
                var stepDt = clamped / steps;
                for (var i = 0; i < steps; i++) StepSimulation(stepDt);
            }
            var position = _machine.Position;
            var moved = Vector3.ProjectOnPlane(position - _lastPosition - _carry, Vector3.up).magnitude;
            _carry = Vector3.zero;
            _lastPosition = position;
            transform.position = position + Vector3.up * StandingRootY;
            if (command.Active) transform.rotation = _machine.Rotation;

            _motion.GroundGrade = Grounded ? _machine.Grade : 0f;
            var pivot = Grounded && !_machine.Landed && !_machine.Dashing ? _machine.Pivot : default;
            _motion.SetPivot(pivot.Angle, pivot.Progress, pivot.Elapsed);
            var prior = _motion.Gait;
            // Only finish a scripted loop once physics has actually stopped it.
            // Tangential movement along a collider still advances the stride.
            if (!command.Active && prior != null && Grounded && moved < prior.metersPerSecond * dt * .15f)
            {
                _blockedTime += dt;
                if (_blockedTime >= .12f) _motion.FinishAction(_motion.CurrentActionId);
            }
            else _blockedTime = 0f;

            var landed = _landed && _machine.Landed;
            _landed = false;
            if (!command.Active)
            {
                _startedJump = false;
                if (_motion.MovementTransition == "fall-loop") _motion.PlayMovementTransition(null);
                if (Grounded) _jumpAction = null;
                return;
            }
            if (Ground != null)
            {
                _lastState = _machine.StateName;
                Sprinting = _machine.TargetsSprint;
                if (Ground.Active && !_startedJump && !landed)
                {
                    _boundClip = null;
                    FollowGround();
                    return;
                }
                if (_startedJump)
                {
                    _startedJump = false;
                    if (_motion.CurrentActionId != null && !_motion.DanceActive) _motion.CancelAction();
                    _manualGaitId = null;
                    _jumpAction = null;
                    var takeoff = _machine.TakeoffGait;
                    var jumpKey = takeoff switch
                    {
                        "walk" => "jump-walk",
                        "run" => "jump-run",
                        "sprint" => "jump-sprint",
                        _ => "jump"
                    };
                    var mirror = takeoff == null ? EntryMirror()
                        : _motion.JumpMirror(takeoff, _lastGroundPhase) is bool jumpMarker
                            ? jumpMarker ^ _lastGroundMirror : _motion.LeftFootBehind;
                    _boundClip = null;
                    _motion.PlayMovementTransition(jumpKey, mirror);
                }
                if (!Grounded)
                {
                    if (_machine.Falling && _motion.MovementTransition != "fall-loop" && !_motion.JumpStillPlaying(null, dt))
                        _motion.StartFalling(null);
                    return;
                }
                var groundAir = landed ? _motion.CaptureAirPose(null) : default;
                if (_motion.MovementTransition == "fall-loop") _motion.PlayMovementTransition(null);
                if (landed)
                {
                    if (_motion.CurrentActionId != null && !_motion.DanceActive) _motion.CancelAction();
                    _manualGaitId = null;
                    PlayStateClip(_machine.LandingClip, groundAir);
                }
                return;
            }
            var entered = _lastState != _machine.StateName;
            var fromSprintStart = entered && (_boundClip is "sprint-start" or "dash");
            if (fromSprintStart || (!_machine.Dashing && _motion.SprintStartId != null && _motion.CurrentActionId == _motion.SprintStartId))
            {
                EndSprintStart();
                _boundClip = null;
            }
            _lastState = _machine.StateName;
            Sprinting = _machine.TargetsSprint;
            var desired = _machine.Moving ? SelectManualGait(Sprinting, _machine.TargetsWalk) :
                landed && Ground == null &&
                    !_machine.HardLanding && !_machine.Rolling && command.WorldDirection.sqrMagnitude > .0001f
                    ? SelectManualGait(command.Sprint, command.SlowWalk) : null;
            var previous = _manualGaitId == _motion.CurrentActionId ? prior : null;
            var phase = _motion.GaitPhase;
            if (entered && _machine.Stopping)
                _stoppedRunPhase = previous?.action == "run" ? phase : null;
            var resumePhase = entered && _machine.Running ? _stoppedRunPhase : null;
            if (!_machine.Stopping) _stoppedRunPhase = null;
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
                var mirror = (fromSprintStart || prior != null) &&
                    ((_motion.MovementTransition == null ? _motion.JumpMirror(prior?.action, phase) : null)
                        ?? _motion.LeftFootBehind);
                var takeoff = _machine.TakeoffGait;
                if (Ground != null && takeoff == null) mirror = EntryMirror();
                // JumpForRunL opens with the opposite stride to walk and sprint.
                if (Ground != null && takeoff is ("walk" or "run" or "sprint"))
                    mirror = _motion.MovementTransition == null && _motion.JumpMirror(prior?.action, phase) is bool jumpMarker
                        ? jumpMarker ^ _motion.Mirrored(prior?.action) : mirror;
                var gaitId = takeoff != null ? SelectManualGait(takeoff == "sprint", takeoff == "walk") :
                    fromSprintStart ? SelectManualGait(true, false) : _manualGaitId;
                _jumpAction = _motion.BodyProfile?.JumpActionId(gaitId);
                var from = fromSprintStart ? "sprint-start" : _motion.MovementTransition ?? prior?.action;
                FinishManualGait();
                if (_jumpAction != null) _motion.StartJump(_jumpAction, mirror, from);
            }
            if (!Grounded)
            {
                if (_machine.Falling && _motion.MovementTransition != "fall-loop" && !_motion.JumpStillPlaying(_jumpAction, dt) &&
                    (_motion.CurrentActionId == null || _motion.CurrentActionId == _jumpAction || prior != null))
                {
                    FinishManualGait();
                    _motion.StartFalling(_jumpAction);
                }
                return;
            }
            var air = landed ? _motion.CaptureAirPose(_jumpAction) : default;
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
            }
            else FinishManualGait();

            var current = _motion.Gait;
            if (!landed && current == null && _motion.CurrentActionId != null) return;
            if (landed && Ground != null)
                PlayStateClip(_machine.LandingClip, air);
            else if (landed)
                PlayStateClip(_machine.Rolling ? "roll" : _machine.HardLanding ? "land-high" :
                    command.WorldDirection.sqrMagnitude < .0001f || command.SlowWalk ? "land-low" :
                    command.Sprint ? "land-sprint" : "land-run", air);
            else if (resumePhase.HasValue && current?.action == "run" && _machine.ResumingRun)
            {
                _motion.ResumeRun(resumePhase.Value);
            }
            else if (fromSprintStart && Sprinting && current != null)
                _motion.MatchSprintStride(_sprintMirror, _gaits?.SprintPhase ?? .45f);
            else if (Ground == null && fromSprintStart && current?.action == "run")
                _motion.ReturnToRun(_gaits, true, _sprintMirror, phase);
            else if (entered && _machine.Stopping)
            {
                var left = _gaits != null && _machine.StopKey == "sprint"
                    ? !_motion.LeftFootBehind
                    : fromSprintStart ? !_sprintMirror : phase < .5f;
                PlayStateClip(_machine.StopKey + (left ? "-stop-left" : "-stop-right"));
            }
            else if (Ground != null)
            {
                // State-specific entries above own all original-package gait transitions.
                if (current != null && _motion.MovementTransition is "land-high" or "land-low")
                    _motion.PlayMovementTransition(null);
            }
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
                _motion.PlayMovementTransition("run-start",
                    _motion.LeftFootBehind);
            else if (previous?.action == "sprint" && current?.action == "run")
                _motion.ReturnToRun(_gaits, false, _motion.LeftFootBehind, phase);
            else if (previous?.action == "run" && current?.action == "walk")
                _motion.PlayMovementTransition("run-to-walk",
                    _motion.LeftFootBehind);
            if (_gaits != null)
                _motion.SyncBrake(_gaits, _machine.Braking ? _machine.BrakeTime : -1f, _machine.BrakeDuration,
                    _profile.brakeBlendSeconds, _profile.brakePlayback);
        }

        private void LateUpdate() => ApplyGrounding(Time.deltaTime);

        internal void ApplyGrounding(float dt)
        {
            if (_originalFeet != null)
            {
                if (_simulationFrame == Time.frameCount && Grounded && !_machine.Rolling && !_motion.DanceActive)
                    _originalFeet.Apply(transform, dt);
                else _originalFeet.Reset();
                return;
            }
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
