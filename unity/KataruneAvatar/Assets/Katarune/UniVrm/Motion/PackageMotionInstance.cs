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
    internal sealed partial class PackageMotionInstance : IAvatarMotionInstance, IAvatarMotionCatalog, IAvatarActionControl, IAvatarDanceRuntime
    {
        private sealed class Clips
        {
            public IPackageMotionSource Enter, Main, Exit;
            public AvatarInteractionTiming Interaction;
            public bool Additive;
            public Quaternion[] Reference;
        }
        private readonly Vrm10RuntimeControlRig _target;
        private readonly OriginalAvatarBinding _original;
        private readonly PackageMotionSources _sources;
        private readonly Dictionary<HumanBodyBones, Transform> _authoredBones = new();
        private readonly Dictionary<HumanBodyBones, Vector3> _rest = new();
        private NativePackageMotionSampler NativeSampler => _sources.Sampler;
        private readonly Dictionary<string, Clips> _clips = new(StringComparer.Ordinal);
        private readonly Dictionary<string, AvatarPackagePlayback> _dances = new(StringComparer.Ordinal);
        private readonly List<AvatarActionInfo> _actions = new();
        private readonly AutomaticActions _automatic;
        private readonly List<Transform> _bones = new();
        private readonly List<HumanBodyBones> _boneIds = new();
        private readonly List<Quaternion> _fromRotations = new();
        private readonly List<Vector3> _fromPositions = new();
        private readonly PackageActionController _controller = new();
        private readonly PoseLayerMixer _layers;
        private IPackageMotionSource _idle;
        private AdaptiveIdlePlayback _generatedIdle;
        private double _idleTime;
        private float _idlePeriod, _accessoryPeriod;

        internal void MatchStandbyPeriod(AvatarSourceTracks.Part standby)
        {
            _accessoryPeriod = standby.StandbyPeriod();
            if (_idle != null && _accessoryPeriod < standby.seconds &&
                (Mathf.Abs(_idle.Duration - standby.times[^1]) < .0001f ||
                 Mathf.Abs(_idle.Duration - standby.seconds) < .0001f))
                _idlePeriod = _accessoryPeriod;
        }
        private bool _disposed;
        private string _danceId;
        private float _danceTime, _danceBlendTime, _danceWeight, _danceEndWeight;
        private bool _danceEnding;
        private long _danceRevision;
        private Quaternion[] _danceBaseRotations;
        private Vector3[] _danceBasePositions;
        private AvatarBodyProfile _profile;
        internal bool FreeArms => !DanceActive && (_controller.ActiveCount == 0 || (Gait != null && _controller.ActiveCount == 1));
        internal string BodyActionKey { get; private set; }
        internal float BodyActionSeconds => GroundActive ? Ground.Seconds : _controller.Time;
        internal AvatarBodyProfile BodyProfile => _profile;
        internal AvatarPackageBody Body => _profile?.Body;
        internal AvatarPackageGrounding Grounding => _profile?.Grounding;
        internal bool MovingOnGround => Gait != null ||
            Ground?.Key is "walk" or "run" or "sprint" or "run-start" or "sprint-to-run" or "run-to-walk";
        internal bool CanMove => _profile?.CanMove == true;
        internal AvatarPackageWalk Gait => DanceActive ? null : _profile?.Gait(_controller.CurrentActionId);
        internal AvatarPackageStance Stance => DanceActive ? null : _profile?.Stance(_controller.CurrentActionId);
        internal float GaitDuration => Gait == null ? 0f : _clips[_controller.CurrentActionId].Main.Duration;
        internal float GaitPhase => Gait == null ? 0f : BodyActionSeconds / GaitDuration;
        internal float BodyBlend => AnimatorMovement != null && !_layers.ReturningToIdle
            ? _locomotion.Progress : _layers.BodyWeight;

        internal Transform ControlBone(HumanBodyBones bone) => _original
            ? (_authoredBones.TryGetValue(bone, out var t) ? t : null) : _target.GetBoneTransform(bone);
        internal Vector3 RestOffset(HumanBodyBones parent, HumanBodyBones child) =>
            _original ? _rest[child] - _rest[parent] : _target.Bones[child].InitialTargetGlobalPosition - _target.Bones[parent].InitialTargetGlobalPosition;

        public bool DanceActive => _danceId != null;
        public string DanceError { get; private set; }
        internal AvatarVrmAnimationTracks AnimationTracks { get; } = new();
        public IReadOnlyList<AvatarActionInfo> AvailableActions => _actions;
        public bool HasAuthoredBodyPose => !_disposed;
        public float ProceduralBodyWeight => HasAuthoredBodyPose ? 0f : 1f;
        public float ProceduralArmWeight => HasAuthoredBodyPose ? 0f : 1f;
        public string CurrentActionId => _danceId ?? (_automatic.Active ? null : _controller.CurrentActionId);

        internal void BeginEntrance()
        {
            if (_stage && !_disposed && !DanceActive) _automatic.BeginEntrance();
        }

        internal void InterruptAutomatic() => _automatic.Interrupt();
        internal void SetSpeaking(bool speaking) => _automatic.SetSpeaking(speaking);
        public string CurrentInstanceId => _controller.CurrentInstanceId;
        public AvatarPresetAction? CurrentAction => null;
        public ulong ActionSequence => _controller.ActionSequence;
        public AvatarActionCapabilities Actions => AvatarActionCapabilities.None;
        public long PerformanceRevision => _controller.Revision + _danceRevision;
        public int ActivePerformanceCount => _controller.ActiveCount + (DanceActive ? 1 : 0);
        public int QueuedPerformanceCount => _controller.QueuedCount;
        public string PerformanceDiagnostics => _controller.Diagnostics + (_danceId == null ? "" : $"; dance[action={_danceId}; time={_danceTime.ToString("F4", System.Globalization.CultureInfo.InvariantCulture)}; exiting={_danceEnding}]");
        public event Action Changed;
        private PackageMotionInstance(Vrm10RuntimeControlRig target, OriginalAvatarBinding original, OriginalMotionSettings timing)
        {
            _target = target;
            _sources = new PackageMotionSources(target, original);
            _original = original;
            _timing = timing;
            UniHumanoid.Humanoid humanoid = null;
            if (original)
            {
                humanoid = original.GetComponent<UniHumanoid.Humanoid>();
                foreach (var (t, id) in humanoid.BoneMap)
                {
                    if (!t) continue;
                    _authoredBones[id] = t;
                    _rest[id] = t.position;
                }
            }
            else if (target == null) throw new ArgumentNullException(nameof(target));
            var overlayIds = new List<HumanBodyBones>();
            for (var bone = 0; bone < (int)HumanBodyBones.LastBone; bone++)
            { var transform = ControlBone((HumanBodyBones)bone); if (transform != null) { _bones.Add(transform); _boneIds.Add((HumanBodyBones)bone); overlayIds.Add((HumanBodyBones)bone); } }
            // Blend authored secondary bones with the same weight as the body.
            if (original)
                foreach (var path in original.paths)
                {
                    var auxBone = original.skeleton.Find(path);
                    _bones.Add(auxBone);
                    _boneIds.Add(HumanBodyBones.LastBone);
                    var ancestor = HumanBodyBones.LastBone;
                    if (auxBone && humanoid)
                    {
                        for (var cur = auxBone.parent; cur && cur != original.skeleton; cur = cur.parent)
                        {
                            if (humanoid.TryGetBoneForTransform(cur, out var anc))
                            {
                                ancestor = anc;
                                break;
                            }
                        }
                    }
                    overlayIds.Add(ancestor);
                }
            foreach (var bone in _bones) { _fromRotations.Add(bone.localRotation); _fromPositions.Add(bone.localPosition); }
            _danceBaseRotations = new Quaternion[_bones.Count]; _danceBasePositions = new Vector3[_bones.Count];
            _layers = new PoseLayerMixer(_bones, _boneIds, overlayIds);
            _controller.LayerChanged += OnLayerChanged;
            _automatic = new AutomaticActions(_controller);
        }
        private IPackageMotionSource SourceForPhase(string actionId, PackageActionPhase phase)
        {
            if (actionId == null || !_clips.TryGetValue(actionId, out var clips)) return _idle;
            var source = phase == PackageActionPhase.Enter ? clips.Enter
                : phase == PackageActionPhase.Exit ? clips.Exit : clips.Main;
            return source ?? clips.Main;
        }
        private void OnLayerChanged(PackageActionLayer layer)
        {
            var state = _layers[(int)layer]; var lane = _controller.Lane(layer);
            var previousKey = BodyActionKey;
            var interrupted = MovementTransition;
            var previousId = state.ActionId;
            var previousPhase = state.Phase;
            var previousBlendComplete = _layers[0].Seconds <= 0f || _layers[0].Time >= _layers[0].Seconds;
            var sameInstance = state.InstanceId == lane.CurrentInstanceId;
            var timing = _clips.GetValueOrDefault(lane.CurrentActionId ?? previousId ?? "")?.Interaction;
            var continuous = sameInstance && (state.Phase == lane.Phase
                || (timing == null && state.Phase == PackageActionPhase.Enter && lane.Phase == PackageActionPhase.Loop));
            if (layer == PackageActionLayer.Body && !continuous)
            {
                AccessoryChange++;
                BodyActionKey = lane.CurrentActionId == null ? null : _actions.FirstOrDefault(a => a.Id == lane.CurrentActionId).Key;
                if (BodyActionKey is "walk" or "run") Assign(BodyActionKey, false);
                _mirrorBody = false;
                // A jump may finish before contact. Preserve the airborne pose
                // until the motor reports landing or another action takes over.
                if (MovementTransition != "fall-loop" || lane.CurrentActionId != null)
                    PlayMovementTransition(null);
                _previousGait = !_stage && _profile?.Gait(state.ActionId) != null && Gait != null &&
                    state.Phase == PackageActionPhase.Loop && lane.Phase == PackageActionPhase.Loop
                    ? state.ActionId : null;
            }
            state.ActionId = lane.CurrentActionId; state.Phase = lane.Phase;
            state.InstanceId = lane.CurrentInstanceId;
            // Legacy clips already meet at the boundary. NPC clips overlap instead.
            if (continuous) { Changed?.Invoke(); return; }
            if (lane.CurrentActionId != null)
            {
                var additive = _clips[lane.CurrentActionId].Additive;
                if (additive != state.Additive)
                    for (var i = 0; i < _bones.Count; i++) state.Cache[i] = additive ? Quaternion.identity : _bones[i].localRotation;
                state.Additive = additive; state.Seconds = lane.BlendSeconds;
            }
            // Stage and non-program actions still use live dual-clip blending when both
            // sides are native clips and no prior blend was interrupted mid-way.
            var nonProgram = _package?.programActionIds != null &&
                ((previousId != null && !_package.programActionIds.Contains(previousId)) ||
                 (state.ActionId != null && !_package.programActionIds.Contains(state.ActionId)));
            var stageStyle = _stage || nonProgram;
            var usePoseBlend = stageStyle;
            float? authored = timing == null ? null : lane.CurrentActionId == null ? timing.returnBlend
                : !sameInstance ? timing.startBlend : lane.Phase == PackageActionPhase.Loop ? timing.loopBlend : timing.exitBlend;
            if (layer == PackageActionLayer.Body && _original)
            {
                var from = interrupted ?? previousKey;
                var prevSource = SourceForPhase(previousId, previousPhase);
                var nextSource = SourceForPhase(state.ActionId, state.Phase);
                var nativePair = previousBlendComplete &&
                    NativePackageMotionSampler.IsNative(prevSource) &&
                    NativePackageMotionSampler.IsNative(nextSource);
                if (stageStyle || authored.HasValue)
                {
                    state.Seconds = authored ?? StageMotion.BlendSeconds;
                    _timedBlend = nativePair && state.Seconds > 0f;
                    if (_timedBlend) usePoseBlend = false;
                }
                else
                {
                    state.Seconds = MotionDefaults.Current.BlendSeconds(from, BodyActionKey);
                    // Package-only performances (sitting, showcases) remain on the action lane.
                    _timedBlend = !(_locomotion.Contains(from) && _locomotion.Contains(BodyActionKey)) &&
                        MotionDefaults.Current.TryBlend(from, BodyActionKey, out _) && state.Seconds > 0f && nativePair;
                }
                _outgoing = _timedBlend ? prevSource : null;
                _outgoingOneShot = previousId != null && previousPhase != PackageActionPhase.Loop;
                _outgoingTime = _sampledBodyTime;
                _phaseMix = _timedBlend && timing != null && sameInstance && previousPhase == PackageActionPhase.Enter &&
                    lane.Phase == PackageActionPhase.Loop;
                if (_phaseMix)
                {
                    _outgoingTime = prevSource.Duration * timing.loopAt;
                    _phaseStart = nextSource.Duration * timing.loopOffset;
                }
            }
            else if (usePoseBlend || authored.HasValue)
            {
                state.Seconds = authored ?? StageMotion.BlendSeconds;
                if (layer == PackageActionLayer.Body) { _timedBlend = false; _outgoing = null; }
            }
            _layers.BeginTransition(layer, returnToIdle: usePoseBlend && previousId != null && state.ActionId == null);
            _automatic.Postpone(); Changed?.Invoke();
        }
        public AvatarActionRequestResult RequestAction(AvatarPresetAction action) => RequestAction(AvatarActionIds.FromPreset(action));
        public AvatarActionRequestResult RequestAction(string actionId)
        {
            if (_disposed || _disabled.Contains(actionId) || !_actions.Any(action => action.Id == actionId))
                return new AvatarActionRequestResult(AvatarActionRequestOutcome.Unavailable, "当前角色包没有该动作。");
            if (DanceActive) return new AvatarActionRequestResult(AvatarActionRequestOutcome.Unavailable, "舞蹈正在播放。");
            if (_dances.ContainsKey(actionId)) return new AvatarActionRequestResult(AvatarActionRequestOutcome.Unavailable, "舞蹈需要独立播放入口。");
            _automatic.TakeOver(actionId);
            // Match foot contacts across clips of different lengths. Authored
            // entry and exit phases still run on their own clocks.
            var carryPhase = !_stage && Gait != null && _profile.Gait(actionId) != null &&
                _controller.Phase == PackageActionPhase.Loop && actionId != _controller.CurrentActionId;
            var phase = carryPhase ? GaitPhase : 0f;
            _controller.Request(actionId, waitForExit: !_stage || _original);
            if (carryPhase && _controller.CurrentActionId == actionId)
                _controller.Lane(PackageActionLayer.Body).MatchLoopPhase(phase);
            return new AvatarActionRequestResult(AvatarActionRequestOutcome.Started);
        }
        public bool FinishAction(string actionId, bool completeCycle = false) => !_disposed && _controller.Finish(actionId, completeCycle);
        public string GetActionInstanceId(string actionId) => _controller.InstanceFor(actionId);
        public bool CancelAction(string actionId) => !_disposed && _controller.CancelAction(actionId);
        public PerformanceInstanceState? GetActionState(string instanceId) => _controller.GetState(instanceId);
        public void CancelAction() { EndDance(true); _controller.Cancel(); }
        public void CancelAllBehaviors() => CancelAction();
        public BehaviorRequestResult RequestBehavior(BehaviorIntent intent, PerformanceRequestPolicy policy)
        {
            var result = RequestAction(intent.BehaviorId);
            return new BehaviorRequestResult(result.Outcome == AvatarActionRequestOutcome.Started ? BehaviorRequestOutcome.Started : BehaviorRequestOutcome.Unavailable,
                GetActionInstanceId(intent.BehaviorId), result.Error);
        }
        public PerformanceTransitionOutcome ApplyPerformanceCommand(string instanceId, PerformanceCommand command)
        {
            if (GetActionState(instanceId)?.IsTerminal() == true) return PerformanceTransitionOutcome.AlreadyTerminal;
            var actionId = _controller.ActionFor(instanceId);
            if (actionId == null) return PerformanceTransitionOutcome.Rejected;
            if (command.Kind == PerformanceCommandKind.CancelImmediate) return CancelAction(actionId) ? PerformanceTransitionOutcome.Applied : PerformanceTransitionOutcome.Rejected;
            if (command.Kind == PerformanceCommandKind.ExitAtSafePoint) return FinishAction(actionId) ? PerformanceTransitionOutcome.Applied : PerformanceTransitionOutcome.Unsupported;
            return PerformanceTransitionOutcome.Unsupported;
        }
        public void Tick(float deltaTime)
        {
            if (_disposed) return;
            AnimationTracks.Clear();
            AccessorySamples.Clear();
            deltaTime = Mathf.Max(0f, deltaTime); _idleTime += deltaTime;
            // The ground clock already advanced with the capsule.
            float? bodyDelta = GroundActive ? 0f : null;
            if (!DanceActive) _controller.Tick(deltaTime, bodyDelta);
            CollectRetiredActions();
            if (_stage && !DanceActive && !GroundActive && MovementTransition == null) _automatic.Tick(deltaTime);
            var target = !MovingOnGround ? 0f : Mathf.Atan(GroundGrade) * Mathf.Rad2Deg / 60f;
            _incline = Mathf.MoveTowards(_incline, Mathf.Clamp(target, -1f, 1f), deltaTime * 4f);
            InclineWeight = 0f;
            var mixedGaits = false;
            if (!_stage && _locomotion != null && !DanceActive &&
                (GroundActive || _locomotion.Contains(MovementTransition ?? BodyActionKey)) &&
                !(_timedBlend && _outgoing != null && BodyActionKey == null))
            {
                if (GroundActive) SampleGround(deltaTime);
                else SampleLocomotion(deltaTime);
                mixedGaits = true;
            }
            else if (_controller.CurrentActionId != null)
            {
                var clips = _clips[_controller.CurrentActionId];
                var source = _controller.Phase == PackageActionPhase.Enter ? clips.Enter : _controller.Phase == PackageActionPhase.Exit ? clips.Exit : clips.Main;
                if (_original) source = Selected(BodyActionKey, source);
                // Fade out the entry offset by the authored handoff. Phase must
                // never change the duration or distance of a physical burst.
                var sample = _controller.Time;
                _sampledBodyTime = sample;
                _locomotion?.Reset();
                if (MixTimed(source, sample, deltaTime)) mixedGaits = true;
                else if (!MixIndependentMotion(source, sample, deltaTime))
                {
                    AccessorySamples.Clear();
                    if (!_mirrorBody) AddAccessory(source, sample, 1f);
                    if (!_mirrorBody || NativeSampler == null || !NativeSampler.SampleMirrored(source, sample, _target))
                        source.Sample(sample, _target, AnimationTracks);
                    NativeSampler?.PrimeAuxiliary(BodyActionKey ?? "idle");
                }
                // A live gait crossfade already includes its outgoing pose.
                else mixedGaits = _previousGait != null;
            }
            else if (_idle != null)
            {
                _locomotion?.Reset();
                var time = (float)(_idleTime % _idlePeriod);
                _sampledBodyTime = time;
                if (MixTimed(_idle, time, deltaTime)) mixedGaits = true;
                else if (!MixIndependentMotion(_idle, time, deltaTime))
                {
                    AccessorySamples.Clear();
                    AddAccessory(_idle, time, 1f);
                    _idle.Sample(time, _target, AnimationTracks);
                    NativeSampler?.PrimeAuxiliary("idle");
                }
            }
            else FixedIdlePose.Default.Apply(_target);
            _generatedIdle?.Tick(deltaTime, !DanceActive && _controller.ActiveCount == 0);
            AccessoryBlend = _layers.ApplyBody(deltaTime, mixedGaits || _airFrom.Source != null);
            ApplyLayer(PackageActionLayer.UpperBody, deltaTime);
            ApplyLayer(PackageActionLayer.Head, deltaTime);
            ApplyDance(deltaTime);
        }
        public AvatarPackagePlayback GetDancePlayback(string actionId) => !_disposed && !_disabled.Contains(actionId) && _dances.TryGetValue(actionId, out var playback) ? playback : null;
        public void BeginDance(string actionId)
        {
            if (_disposed || DanceActive || _disabled.Contains(actionId) || !_dances.ContainsKey(actionId)) throw new InvalidOperationException("舞蹈不可用或已有舞蹈在播放。");
            InterruptAutomatic();
            _danceId = actionId; _danceTime = _danceBlendTime = _danceWeight = 0f; _danceEnding = false; DanceError = null;
            _danceRevision++; Changed?.Invoke();
        }
        public void SampleDance(string actionId, float seconds)
        {
            if (_danceId != actionId || _danceEnding || !float.IsFinite(seconds) || seconds < 0f) throw new InvalidOperationException("舞蹈播放游标无效。");
            _danceTime = Mathf.Min(seconds, _clips[actionId].Main.Duration);
        }
        public void EndDance(bool immediate = false)
        {
            if (_danceId == null) return;
            if (immediate) { _danceId = null; _danceEnding = false; _danceWeight = 0; AnimationTracks.Clear(); _danceRevision++; Changed?.Invoke(); }
            else if (!_danceEnding) { _danceEnding = true; _danceEndWeight = _danceWeight; _danceBlendTime = 0f; }
        }
        private void ApplyDance(float deltaTime)
        {
            if (_danceId == null || DanceError != null) return;
            var blend = StageMotion.BlendSeconds;
            _danceBlendTime += deltaTime;
            var t = blend > 0 ? Mathf.Clamp01(_danceBlendTime / blend) : 1f;
            _danceWeight = _danceEnding ? _danceEndWeight * (1f - t) : t;
            if (_danceEnding && t >= 1f) { EndDance(true); return; }
            for (var i = 0; i < _bones.Count; i++) { _danceBaseRotations[i] = _bones[i].localRotation; _danceBasePositions[i] = _bones[i].localPosition; }
            // A dance owns facial/gaze input too; its missing tracks mean neutral, never an idle overlay.
            AnimationTracks.Clear();
            try { _clips[_danceId].Main.Sample(_danceTime, _target, AnimationTracks); }
            catch (Exception error)
            {
                for (var i = 0; i < _bones.Count; i++) { _bones[i].localRotation = _danceBaseRotations[i]; _bones[i].localPosition = _danceBasePositions[i]; }
                DanceError = "舞蹈动作采样失败：" + error.Message;
                return;
            }
            for (var i = 0; i < _bones.Count; i++)
            {
                _bones[i].localRotation = Quaternion.Slerp(_danceBaseRotations[i], _bones[i].localRotation, _danceWeight);
                _bones[i].localPosition = Vector3.Lerp(_danceBasePositions[i], _bones[i].localPosition, _danceWeight);
            }
        }
        private void ApplyLayer(PackageActionLayer layer, float deltaTime)
        {
            var lane = _controller.Lane(layer);
            _layers.Capture();
            Clips clips = null;
            var includeAuxiliary = false;
            if (lane.CurrentActionId != null)
            {
                clips = _clips[lane.CurrentActionId];
                var source = lane.Phase == PackageActionPhase.Enter ? clips.Enter : lane.Phase == PackageActionPhase.Exit ? clips.Exit : clips.Main;
                includeAuxiliary = NativePackageMotionSampler.HasAuxiliary(source);
                source.Sample(lane.Time, _target, AnimationTracks);
            }
            _layers.ApplyOverlay(layer, deltaTime, clips != null, clips?.Reference, includeAuxiliary);
        }
        public void Dispose()
        {
            if (_disposed) return; EndDance(true); _disposed = true; _controller.Cancel(); _controller.LayerChanged -= OnLayerChanged;
            _clips.Clear(); _automatic.Variations.Clear();
            Ground?.Dispose();
            _locomotion?.Dispose();
            _sources.Dispose();
            if (_generatedIdle != null) UnityEngine.Object.Destroy(_generatedIdle);
        }
    }
}
