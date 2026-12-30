using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UniVRM10;
using UnityEngine;

namespace Katarune.Avatar
{
    internal sealed partial class PackageMotionInstance
    {
        private readonly Dictionary<string, IPackageMotionSource> _movementClips = new();
        private IPackageMotionSource _transition;
        private string _previousGait;
        private float _transitionTime;
        private float? _landingPhase;
        internal bool UsesOriginalAvatar => _original;
        internal float TransitionTime => _transitionTime;
        internal bool EnteringTransition => _transition != null &&
            _transitionTime + .000001f < Mathf.Min(_transitionBlendIn, _transition.Duration * .5f);
        private bool _holdFall;
        private float _transitionBlendIn, _transitionBlendOut;
        private float MovementBlend(string from, string to) => _timing != null ? MotionDefaults.Current.BlendSeconds(from, to) : 0f;
        private AirPose _airFrom;
        internal readonly struct AirPose
        {
            internal readonly string Key;
            internal readonly IPackageMotionSource Source;
            internal readonly float Time;
            internal readonly bool Mirror, Loop;
            internal AirPose(string key, IPackageMotionSource source, float time, bool mirror, bool loop)
                => (Key, Source, Time, Mirror, Loop) = (key, source, time, mirror, loop);
        }

        // Jump has no authored apex exit. Reserve only the final overlap for a long fall.
        internal bool JumpStillPlaying(string jump, float dt)
        {
            if (Ground != null && MovementTransition is "jump" or "jump-walk" or "jump-run" or "jump-sprint" && _transition != null)
            {
                var left = _transition.Duration - _transitionTime;
                return left > dt && left > MovementBlend(MovementTransition, "fall-loop");
            }
            if (jump == null || jump != _controller.CurrentActionId) return false;
            var remaining = _clips[jump].Main.Duration - _controller.Time;
            // Present runs before Tick. Resolve even a zero-frame cut before the one-shot expires.
            return remaining > dt && remaining > MovementBlend(BodyActionKey, "fall-loop");
        }

        internal AirPose CaptureAirPose(string jump)
        {
            if (MovementTransition is "jump" or "jump-walk" or "jump-run" or "jump-sprint")
                return new AirPose(MovementTransition, EnteringTransition ? null : _transition, _transitionTime, _mirrorTransition, false);
            if (MovementTransition is "land-low" or "land-high")
                return new AirPose(MovementTransition, EnteringTransition ? null : _transition, _transitionTime, false, false);
            // An interrupted overlap is already in the body cache.
            if (MovementTransition == "fall-loop")
                return new AirPose("fall-loop", _transitionTime >= _transitionBlendIn && !_holdFall ? _transition : null,
                    _transitionTime, false, true);
            return jump != null && _controller.CurrentActionId == jump
                ? new AirPose(BodyActionKey, BodyBlend >= 1f ? Selected(BodyActionKey, _clips[jump].Main) : null, _controller.Time, _mirrorBody, false) : default;
        }
        internal string MovementTransition { get; private set; }
        private float _transitionMarker, _exitMarker;
        internal event Action<string, bool> MovementMarker;
        internal float TransitionDuration => _transition?.Duration ?? 0f;

        private void AddLocalMovementClip(string key, string name)
        {
            if (NativeSampler == null || _movementClips.ContainsKey(key)) return;
            var clip = Resources.Load<AnimationClip>("MovementTest/" + name);
            if (clip != null && clip.humanMotion && clip.length > 0f)
                _movementClips.Add(key, NativeSampler.Create(clip));
        }

        // The two layers use the same selector, including all children of Cline.
        internal enum MirrorParameter
        {
            Walk, Run, Sprint, SprintBS, WalkToRun, RunToWalk, SprintToRun,
            WalkToIdle, RunToIdle, SprintToIdle, Jump, JumpForWalk, JumpForRun, JumpForSprint, FallToGroundRun, FallToGroundSprint
        }
        private readonly bool[] _parameters = new bool[Enum.GetValues(typeof(MirrorParameter)).Length];
        internal bool Parameter(MirrorParameter parameter) => _parameters[(int)parameter];
        internal static MirrorParameter? Selector(string key) => key switch
        {
            "walk" or "walk-rise" or "walk-descent" or "walk-uphill" or "walk-downhill" => MirrorParameter.Walk,
            "run" or "run-rise" or "run-descent" or "run-uphill" or "run-downhill" => MirrorParameter.Run,
            "sprint" => MirrorParameter.Sprint,
            "sprint-start" => MirrorParameter.SprintBS,
            "run-start" => MirrorParameter.WalkToRun,
            "run-to-walk" => MirrorParameter.RunToWalk,
            "sprint-to-run" => MirrorParameter.SprintToRun,
            "walk-stop-left" or "walk-stop-right" => MirrorParameter.WalkToIdle,
            "run-stop-left" or "run-stop-right" => MirrorParameter.RunToIdle,
            "sprint-stop-left" or "sprint-stop-right" => MirrorParameter.SprintToIdle,
            "jump" => MirrorParameter.Jump,
            "land-run" => MirrorParameter.FallToGroundRun,
            "land-sprint" => MirrorParameter.FallToGroundSprint,
            "jump-walk" => MirrorParameter.JumpForWalk,
            "jump-run" => MirrorParameter.JumpForRun,
            "jump-sprint" => MirrorParameter.JumpForSprint,
            _ => null
        };
        private void Assign(string key, bool mirrored)
        {
            if (mirrored && _locomotion != null && NativePackageMotionSampler.AuthoredMirror(ResolveMotion(key)) == null)
                mirrored = false;
            if (_locomotion != null && Selector(key) is MirrorParameter parameter)
                _parameters[(int)parameter] = mirrored;
        }
        internal bool Mirrored(string key) => Selector(key) is MirrorParameter parameter && Parameter(parameter);
        private IPackageMotionSource Selected(string key, IPackageMotionSource source) =>
            Mirrored(key) ? NativePackageMotionSampler.AuthoredMirror(source)
                ?? throw new InvalidDataException("缺少配套镜像 " + key) : source;

        private bool _mirrorBody, _mirrorTransition;
        internal bool UsesAuthoredMirror { get; private set; }
        internal bool LeftFootBehind => FootLead < 0f;

        internal float? FootLead
        {
            get
            {
                var left = ControlBone(HumanBodyBones.LeftFoot);
                var right = ControlBone(HumanBodyBones.RightFoot);
                var hips = ControlBone(HumanBodyBones.Hips);
                if (!left || !right || !hips || !hips.parent) return null;
                return Vector3.Dot(left.position - right.position, hips.parent.forward);
            }
        }

        private readonly OriginalMotionSettings _timing;
        internal OriginalMotionSettings.AirSettings Air => _timing?.air;
        internal GroundAnimator Ground { get; private set; }
        private bool GroundActive => Ground?.Active == true;
        private bool _stage = true;

        internal void SetSceneType(AvatarSceneType sceneType)
        {
            var stage = sceneType == AvatarSceneType.Stage;
            if (_stage == stage) return;
            _stage = stage;
            _timedBlend = false;
            _outgoing = null;
            _previousGait = null;
            _locomotion?.Reset();
            if (!_stage) InterruptAutomatic();
        }

        internal PrefabLocomotion.Form BodyForm { get; private set; }

        private void PrepareLocomotion(string bodyType)
        {
            if (!Enum.TryParse<PrefabLocomotion.Form>(bodyType, true, out var form) ||
                !string.Equals(form.ToString(), bodyType, StringComparison.OrdinalIgnoreCase) ||
                (_original && _original.bodyType != bodyType))
                throw new InvalidDataException("人物包与骨架体型不一致，请重新打包。");
            BodyForm = form;
            if (_original) ValidateOriginalBinding();
            var replaced = _original && Array.Exists(_original.pairs, p => p.action == "run" && p.replacement);
            Ground = new GroundAnimator(form, replaced, _original ? _original.sprintStart : null, ResolveMotion);
            _locomotion = new LocomotionController(ResolveMotion, AddLocomotionSample);
        }

        private void ValidateOriginalBinding()
        {
            if (_original.runStart == null || _original.sprintStart == null)
                throw new InvalidDataException("人物包缺少起步曲线。");
            _original.runStart.Validate();
            _original.sprintStart.Validate();
            foreach (var (key, _) in LocomotionController.States)
            {
                var source = ResolveMotion(key);
                if (source == null && key == "fall-loop") continue;
                if (source == null) throw new InvalidDataException("缺少动作 " + key);
                if (Selector(key) == null) continue;
                var pair = Array.Find(_original.pairs, p => p.action == key);
                var mirror = NativePackageMotionSampler.AuthoredMirror(source);
                // Some replacement clips ship only a single take. The Animator
                // still requires every auxiliary slot actually referenced by its graph.
                if (mirror == null && pair.replacement && !Array.Exists(_original.pairs, p => p.action == key + "+Mirror")) continue;
                if (mirror == null)
                    throw new InvalidDataException("缺少或不匹配的镜像 " + key);
            }
        }

        private LocomotionController _locomotion;
        internal (float body, float auxiliary) MovementWeights(int port) => NativeSampler.PortWeights(port);
        internal string AnimatorMovement => Ground?.Key ?? _locomotion?.Key;
        internal float AnimatorTargetWeight => _locomotion.TargetWeight;
        private IPackageMotionSource ResolveMotion(string key)
        {
            if (key == "idle") return _idle;
            if (_movementClips.TryGetValue(key, out var source)) return source;
            var action = _actions.FirstOrDefault(a => a.Key == key);
            return action.Id != null && _clips.TryGetValue(action.Id, out var pair) ? pair.Main : null;
        }

        internal float LandingResumePhase(string landingClip) => landingClip switch
        {
            "land-run" => _timing?.air?.landingPhase?.run ?? 0f,
            "land-sprint" => _timing?.air?.landingPhase?.sprint ?? 0f,
            _ => 0f
        };

        internal void FollowGround()
        {
            var key = Ground.Key;
            var transition = key is "idle" or "walk" or "run" or "sprint" ? null : key;
            if (transition != MovementTransition || transition != null && Ground.Mirror != _mirrorTransition)
                PlayMovementTransition(transition, Ground.Mirror);
            _landingPhase = null;
            _transitionTime = Ground.Seconds;
            Assign(key, Ground.Mirror);
        }

        internal void LeaveGround()
        {
            if (!GroundActive) return;
            Ground.Reset();
        }

        internal bool? JumpMirror(string gait, float phase) => _timing?.air.leftJump.Mirror(gait, phase);
        private IPackageMotionSource _outgoing;
        private float _outgoingTime, _sampledBodyTime;
        private bool _outgoingOneShot;
        private bool _timedBlend;
        private bool _phaseMix;
        private float _phaseStart;
        // Evaluate the outgoing clip throughout the overlap, including its auxiliary tracks.
        private bool MixTimed(IPackageMotionSource next, float seconds, float dt)
        {
            if (!_timedBlend || _outgoing == null || NativeSampler == null) return false;
            var body = _layers[0];
            if (body.Time >= body.Seconds) { _outgoing = null; return false; }
            // The controller carries the fractional remainder past the authored exit.
            var elapsed = _phaseMix ? Mathf.Max(0f, seconds - _phaseStart) : body.Time;
            var t = _phaseMix ? Mathf.Clamp01(elapsed / body.Seconds) : Mathf.SmoothStep(0f, 1f, elapsed / body.Seconds);
            var time = _outgoingTime + elapsed;
            if (_outgoingOneShot) time = Mathf.Min(time, _outgoing.Duration);
            else time %= _outgoing.Duration;
            NativePackageMotionSampler.SampleFace(_outgoing, AnimationTracks, time, 1f - t);
            NativePackageMotionSampler.SampleFace(next, AnimationTracks, seconds, t);
            NativeSampler.BeginMix();
            AddBodyInput(_outgoing, time, 1 - t);
            var auxKey = BodyActionKey ?? "idle";
            if (_mirrorBody && t > 0f) return NativeSampler.EvaluateMix(_target, next, seconds, t, dt, auxKey);
            if (!_mirrorBody) AddBodyInput(next, seconds, t);
            return NativeSampler.EvaluateMix(_target, null, 0, 0, dt, auxKey);
        }

        internal void StartJump(string id, bool mirror, string from = null)
        {
            from ??= MovementTransition ?? BodyActionKey;
            RequestAction(id);
            if (_controller.CurrentActionId != id) return;
            Assign(BodyActionKey, mirror);
            _mirrorBody = !_original && mirror;
            if (NativeSampler == null) return;
            _layers[0].Seconds = MovementBlend(from, BodyActionKey);
            _outgoing = null;
        }

        internal void StartFalling(string jumpAction)
        {
            if (_locomotion != null && !_locomotion.Contains("fall-loop")) return;
            var air = _locomotion == null ? CaptureAirPose(jumpAction) : default;
            PlayMovementTransition("fall-loop", air: air);
            _outgoing = null;
            if (_transition != null || NativeSampler == null) return;
            // Only non-original avatars may omit the authored loop. Sample the descending end of the corresponding
            // jump once and hold it. Never repeat the takeoff or a ground stride.
            if (jumpAction != null && _clips.TryGetValue(jumpAction, out var jump))
            {
                _transition = Selected(BodyActionKey, jump.Main);
                _mirrorTransition = _mirrorBody;
            }
            else if (!_movementClips.TryGetValue("jump", out _transition)) return;
            _holdFall = true;
            MovementTransition = "fall-loop";
        }

        internal void PlayMovementTransition(string key, bool mirror = false, AirPose air = default)
        {
            var from = air.Key ?? MovementTransition ?? AnimatorMovement ?? BodyActionKey;
            _holdFall = false;
            // Shared right stops contain only the body. Prefer the character's
            // paired mirror so skirt, hair and ribbons follow the same clock.
            var clipKey = key;
            if (_locomotion != null && key is ("walk-stop-right" or "run-stop-right" or "sprint-stop-right"))
            {
                var left = key.Replace("-right", "-left");
                clipKey = left;
                mirror = !mirror;
            }
            if (clipKey == key && key != null && (!_original || key == "turn-right") && !_movementClips.ContainsKey(key) &&
                (key is "turn-right" or "walk-stop-right" or "run-stop-right" or "sprint-stop-right"))
            {
                clipKey = key = key.Substring(0, key.Length - "right".Length) + "left";
                mirror = true;
            }
            Assign(key, mirror);
            if (_locomotion != null && Selector(key) != null) mirror = Mirrored(key);
            _mirrorTransition = mirror;
            _transitionTime = 0f;
            _transition = NativeSampler != null && clipKey != null
                ? (_movementClips.TryGetValue(clipKey, out var source) ? source : (_original ? ResolveMotion(clipKey) : null))
                : null;
            if (_locomotion != null && key != null && _transition == null && key is not ("fall-loop" or "roll"))
                throw new InvalidDataException("缺少角色移动片段 " + key);
            UsesAuthoredMirror = mirror && NativePackageMotionSampler.AuthoredMirror(_transition) != null;
            if (UsesAuthoredMirror) _transition = NativePackageMotionSampler.AuthoredMirror(_transition);
            MovementTransition = _transition == null ? null : key;
            if (_transition != null)
            {
                _transitionBlendIn = MovementBlend(from, key);
                _transitionBlendOut = MovementBlend(key, BodyActionKey);
            }
            if (_locomotion != null && key is ("run-start" or "land-run" or "land-sprint"))
                Assign(key == "land-sprint" ? "sprint" : "run", Mirrored(key));
            _airFrom = _transition == null || _locomotion != null ? default : air;
            if (_airFrom.Key != null)
            {
                _outgoing = null;
                _layers[0].Seconds = _airFrom.Source == null ? _transitionBlendIn : 0f;
            }
            _landingPhase = null;
            if (_locomotion != null && _transition != null && Gait != null &&
                (Gait.action == "run" && key == "land-run" || Gait.action == "sprint" && key == "land-sprint"))
                _landingPhase = key == "land-run" ? _timing.air.landingPhase.run : _timing.air.landingPhase.sprint;
            // A scheduled gait-to-idle crossfade must not consume the opening of a stop clip.
            if (MovementTransition is "walk-stop-left" or "walk-stop-right" or "run-stop-left" or "run-stop-right")
                _outgoing = null;
            if (_original)
            {
                var rule = _timing.EventsFor(key);
                var duration = _transition != null ? _transition.Duration : 0f;
                // Cap long replacement clips (e.g. trailing run loops) to the 30 Hz reference window.
                _transitionMarker = rule != null
                    ? Mathf.Min((float)rule.transition / rule.frames, duration > 0f ? rule.transition / (30f * duration) : 1f)
                    : float.PositiveInfinity;
                _exitMarker = rule?.release is int release
                    ? Mathf.Min((float)release / rule.frames, duration > 0f ? release / (30f * duration) : 1f)
                    : float.PositiveInfinity;
                return;
            }
            // Normalized marker positions from the reference clips. Never dispatch arbitrary
            // AnimationEvent function names from imported assets.
            _transitionMarker = key switch
            {
                "sprint-start" when _transition != null => Mathf.Min(.6f, .62f / _transition.Duration),
                "dash" => .65f,
                "roll" => 32f / 35f, "land-high" => 11f / 12f,
                "land-low" or "land-run" or "land-sprint" => 1f,
                "walk-stop-left" or "walk-stop-right" => .5f,
                "run-stop-left" or "run-stop-right" => 30f / 49f,
                "sprint-stop-left" or "sprint-stop-right" => 20f / 27f,
                _ => float.PositiveInfinity
            };
            // A short anticipation precedes propulsion. Let the remaining stride blend into the loop.
            _exitMarker = key switch
            {
                "sprint-start" or "dash" when _transition != null =>
                    Mathf.Min(.2f, .18f / _transition.Duration),
                _ => float.PositiveInfinity
            };
        }

        // These are the same inputs that drive the body mixer. A null source
        // represents the independent character idle, never a shared action.
        internal readonly List<(AvatarSourceTracks tracks, float time, float weight)> AccessorySamples = new(6);
        internal float AccessoryBlend { get; private set; }
        internal int AccessoryChange { get; private set; }

        private void AddAccessory(IPackageMotionSource source, float seconds, float weight)
        {
            if (weight <= 0 || DanceActive) return;
            if (source == _idle && _controller.CurrentActionId == null)
            {
                if (_accessoryPeriod > 0f) AccessorySamples.Add((null, (float)(_idleTime % _accessoryPeriod), weight));
            }
            else if (NativePackageMotionSampler.TracksFor(source) is { } tracks)
                AccessorySamples.Add((tracks, seconds, weight));
        }

        private void AddBodyInput(IPackageMotionSource source, float seconds, float weight)
        {
            NativeSampler.AddInput(source, seconds, weight);
            AddAccessory(source, seconds, weight);
        }

        private float _incline;
        internal float GroundGrade { get; set; }

        internal float InclineWeight { get; private set; }
        internal bool HasInclinePose => InclineWeight > 0f;

        // Both sides of a gait change sample the same contact phase and grade.
        private float AddGait(IPackageMotionSource source, string gait, float time, float weight, float flatBlend)
        {
            if (weight <= 0f) return 0f;
            var up = _incline > 0f;
            if (gait is not ("walk" or "run") || Mathf.Abs(_incline) < .001f ||
                !_movementClips.TryGetValue(gait + (up ? "-uphill" : "-downhill"), out var steep))
            {
                AddBodyInput(source, time, weight * flatBlend);
                return 0f;
            }
            var degrees = Mathf.Abs(_incline) * 60f;
            var pivot = !up && gait == "run" ? 50f : 5f;
            var phase = time / source.Duration;
            var hasMiddle = _movementClips.TryGetValue(gait + (up ? "-rise" : "-descent"), out var middle);
            if (NativePackageMotionSampler.IsMirror(source))
            {
                steep = NativePackageMotionSampler.AuthoredMirror(steep) ?? steep;
                if (hasMiddle) middle = NativePackageMotionSampler.AuthoredMirror(middle) ?? middle;
            }
            var steepWeight = weight * Mathf.InverseLerp(hasMiddle ? pivot : 0f, 60f, degrees);
            var flatWeight = weight * (1f - Mathf.Clamp01(degrees / (hasMiddle ? pivot : 60f)));
            AddBodyInput(source, time, flatWeight * flatBlend);
            if (hasMiddle) AddBodyInput(middle, phase * middle.Duration, weight - flatWeight - steepWeight);
            AddBodyInput(steep, phase * steep.Duration, steepWeight);
            return weight - flatWeight;
        }

        private void DispatchMovementMarkers(float duration)
        {
            if (_transitionTime >= duration * _exitMarker)
            {
                _exitMarker = float.PositiveInfinity;
                MovementMarker?.Invoke(MovementTransition, false);
            }
            if (_transitionTime >= duration * _transitionMarker)
            {
                _transitionMarker = float.PositiveInfinity;
                MovementMarker?.Invoke(MovementTransition, true);
            }
        }

        private IPackageMotionSource _pivot;
        private float _pivotTime, _pivotWeight;
        private bool _pivotMirrored;
        internal string PivotClip { get; private set; }

        internal void SetPivot(float angle, float phase, float elapsed)
        {
            _pivot = null;
            _pivotMirrored = false;
            PivotClip = null;
            if (Mathf.Abs(angle) < 40f) return;
            var key = angle < 0f ? "turn-left" : "turn-right";
            if (!_movementClips.TryGetValue(key, out _pivot))
            {
                if (key != "turn-right" || !_movementClips.TryGetValue("turn-left", out var left)) return;
                var authored = NativePackageMotionSampler.AuthoredMirror(left);
                _pivot = authored ?? left;
                _pivotMirrored = authored == null;
            }
            PivotClip = key;
            // Play at authored speed with a crisp plateau envelope so start-turns and sharp turns read clearly.
            _pivotTime = Mathf.Min(_pivot.Duration, elapsed);
            var enter = Mathf.Clamp01(phase / .15f);
            var exit = Mathf.Clamp01((1f - phase) / .35f);
            var strength = Mathf.Lerp(.75f, 1f, Mathf.InverseLerp(40f, 110f, Mathf.Abs(angle)));
            _pivotWeight = Mathf.SmoothStep(0f, 1f, Mathf.Min(enter, exit)) * strength;
        }

        private float _turnWeight;

        private void SampleGround(float dt)
        {
            _sampledBodyTime = Ground.Seconds;
            if (_transition != null) DispatchMovementMarkers(_transition.Duration);
            _locomotion.Evaluate(Ground.Key, Ground.Mirror, Ground.Seconds, dt, false);
            _turnWeight = _pivot != null && Ground.Key is ("idle" or "walk" or "run" or "run-start" or
                "walk-stop-left" or "run-stop-left") ? _pivotWeight : 0f;
            MixLocomotion(Ground.Key, dt);
        }

        private void SampleLocomotion(float dt)
        {
            var sample = BodyActionKey == null ? (float)(_idleTime % _idlePeriod) : _controller.Time;
            if (_transition != null)
            {
                if (MovementTransition == "sprint-start") _transitionTime = sample;
                else
                    _transitionTime += dt;
                var duration = _transition.Duration;
                DispatchMovementMarkers(duration);
                var remaining = duration - _transitionTime;
                if (_landingPhase != null && _transitionTime >= duration * .5f && Gait != null)
                {
                    var reflected = _mirrorTransition != Mirrored(Gait.action);
                    sample = Mathf.Repeat((_landingPhase.Value + (reflected ? .5f : 0f)) * GaitDuration - remaining, GaitDuration);
                    _controller.Lane(PackageActionLayer.Body).MatchLoopPhase(sample / GaitDuration);
                    _landingPhase = null;
                }
                var handoffLead = MovementTransition is "run-start" or "land-run" or "land-sprint" && _transitionBlendOut > 0f
                    ? Mathf.Min(_transitionBlendOut, duration * .45f) : 0f;
                if (remaining <= handoffLead + .000001f &&
                    MovementTransition is not ("fall-loop" or "sprint-start" or "jump" or "jump-walk" or "jump-run" or "jump-sprint"))
                    PlayMovementTransition(null);
            }
            _sampledBodyTime = sample;
            var key = MovementTransition ?? BodyActionKey ?? "idle";
            var seconds = _transition == null ? sample : MovementTransition == "fall-loop"
                ? Mathf.Repeat(_transitionTime, _transition.Duration) : Mathf.Min(_transitionTime, _transition.Duration);
            _locomotion.Evaluate(key, Mirrored(key), seconds, dt, false);
            _turnWeight = _pivot != null && (Gait != null || _controller.CurrentActionId == null) &&
                MovementTransition is (null or "run-start" or "walk-stop-left" or "walk-stop-right" or "run-stop-left" or "run-stop-right")
                ? _pivotWeight : 0f;
            MixLocomotion(key, dt);
        }

        // VRMA replacements sample on the control rig, outside the native AnimationMixerPlayable.
        // Apply the same interrupted-transition weights to both kinds of source.
        private readonly List<(VrmaSource clip, float time, float weight)> _vrmaInputs = new(4);
        private float _nativeWeight;

        private void MixLocomotion(string key, float dt)
        {
            _vrmaInputs.Clear();
            _nativeWeight = 0f;
            NativeSampler.BeginMix();
            _locomotion.Sample();
            if (_turnWeight > 0f && !_pivotMirrored) AddBodyInput(_pivot, _pivotTime, _turnWeight);
            var mirroredPivot = _turnWeight > 0f && _pivotMirrored ? _pivot : null;
            var sampled = NativeSampler.EvaluateMix(_target, mirroredPivot, _pivotTime, _turnWeight, dt, key);
            if (!sampled && _vrmaInputs.Count == 0)
                throw new InvalidDataException("Animator 未输出有效的角色动作 " + key);
            var total = sampled ? _nativeWeight + _turnWeight : 0f;
            foreach (var (clip, time, weight) in _vrmaInputs)
            {
                if (total > 0f)
                    for (var i = 0; i < _bones.Count; i++)
                    {
                        _fromRotations[i] = _bones[i].localRotation;
                        _fromPositions[i] = _bones[i].localPosition;
                    }
                clip.Sample(time, _target, AnimationTracks);
                if (total > 0f)
                {
                    var t = weight / (total + weight);
                    for (var i = 0; i < _bones.Count; i++)
                    {
                        var bone = _bones[i];
                        bone.SetLocalPositionAndRotation(Vector3.Lerp(_fromPositions[i], bone.localPosition, t),
                            Quaternion.Slerp(_fromRotations[i], bone.localRotation, t));
                    }
                }
                total += weight;
            }
        }

        private void AddLocomotionSample(string key, IPackageMotionSource source, float time, float weight)
        {
            weight *= 1f - _turnWeight;
            if (weight <= 0f) return;
            if (source is VrmaSource vrma)
            {
                _vrmaInputs.Add((vrma, time, weight));
                return;
            }
            _nativeWeight += weight;
            NativePackageMotionSampler.SampleFace(source, AnimationTracks, time, weight);
            InclineWeight += AddGait(source, key, time, weight, 1f);
        }

        private bool MixIndependentMotion(IPackageMotionSource source, float time, float dt)
        {
            if (DanceActive) return false;
            float transitionWeight = 0f, sampleTime = 0f;
            if (_transition != null)
            {
                var mainClip = ReferenceEquals(source, _transition);
                if (mainClip) _transitionTime = time;
                else _transitionTime += dt;
                var duration = _transition.Duration;
                var loop = MovementTransition == "fall-loop";
                DispatchMovementMarkers(duration);
                // SprintBS owns the body lane. Never mix the same playable into itself.
                if (mainClip || NativeSampler == null) return false;
                var remaining = loop ? duration : duration - _transitionTime;
                if (remaining <= 0f) PlayMovementTransition(null);
                else
                {
                    var air = loop || MovementTransition is "land-low" or "land-high" or "land-run" or "land-sprint" or "roll";
                    var fade = _timing == null && !air ? .1f : _transitionBlendOut;
                    fade = Mathf.Min(fade, duration * (air || _timing != null ? .5f : .25f));
                    var enter = loop ? _transitionBlendIn : Mathf.Min(_transitionBlendIn, duration * .5f);
                    if (!air && _timing == null) enter = fade;
                    var inWeight = enter <= 0f ? 1f : _transitionTime / enter;
                    var outWeight = loop || fade <= 0f ? 1f : remaining / fade;
                    transitionWeight = Mathf.SmoothStep(0f, 1f, Mathf.Min(inWeight, outWeight));
                    sampleTime = _holdFall ? duration : _transitionTime % duration;
                }
            }
            var change = _previousGait != null && BodyBlend < 1f;
            var pivot = _pivot != null && (Gait != null || _controller.CurrentActionId == null) &&
                MovementTransition is (null or "run-start" or "walk-stop-left" or "walk-stop-right" or "run-stop-left" or "run-stop-right")
                ? _pivotWeight : 0f;
            if (NativeSampler == null || (pivot <= 0f && _transition == null && !change &&
                (Gait?.action is not ("walk" or "run") || Mathf.Abs(_incline) < .001f))) return false;

            NativeSampler.BeginMix();
            // Keep the takeoff side even when the body lane has already changed to idle or a gait.
            if (_airFrom.Source is { } from && transitionWeight < 1f &&
                (MovementTransition == "fall-loop" || _transitionTime < _transition.Duration * .5f))
            {
                var elapsed = _airFrom.Time + _transitionTime;
                var t = _airFrom.Loop ? elapsed % from.Duration : Mathf.Min(elapsed, from.Duration);
                if (!_airFrom.Mirror) AddBodyInput(from, t, 1f - transitionWeight);
                AddBodyInput(_transition, sampleTime, transitionWeight);
                return NativeSampler.EvaluateMix(_target, _airFrom.Mirror ? from : null, t, 1f - transitionWeight);
            }
            // A level-ground gait transition replaces the flat part of the tree.
            // Keep the terrain contribution even during a full-length RunBS.
            var gaitTransition = MovementTransition is "run-start" or "run-to-walk" or "sprint-to-run";
            var baseWeight = (gaitTransition ? 1f : 1f - transitionWeight) * (1f - pivot);
            var flatBlend = gaitTransition ? 1f - transitionWeight : 1f;
            var previousWeight = change ? baseWeight * (1f - BodyBlend) : 0f;
            var incline = AddGait(source, Gait?.action, time, baseWeight - previousWeight, flatBlend);
            if (change)
            {
                var previous = _clips[_previousGait].Main;
                var previousTime = GaitPhase * previous.Duration;
                incline += AddGait(previous, _profile.Gait(_previousGait).action,
                    previousTime, previousWeight, flatBlend);
            }
            if (gaitTransition) transitionWeight *= Mathf.Clamp01(1f - incline);
            var mirror = _mirrorTransition && !UsesAuthoredMirror && transitionWeight > 0f;
            if (pivot > 0f)
            {
                AddBodyInput(_pivot, _pivotTime, pivot);
                transitionWeight *= 1f - pivot;
            }
            if (!mirror) AddBodyInput(_transition, sampleTime, transitionWeight);
            if (!NativeSampler.EvaluateMix(_target, mirror ? _transition : null, sampleTime, transitionWeight))
                return false;
            InclineWeight = incline;
            return true;
        }
    }
}
