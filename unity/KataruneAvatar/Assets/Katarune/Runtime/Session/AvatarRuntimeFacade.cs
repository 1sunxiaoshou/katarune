using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Katarune.Avatar
{
    public sealed class AvatarRuntimeFacade : IAvatarRuntimeFacade, IAvatarPackageRuntime, IAvatarActionControl, IAvatarDanceRuntime
    {
        public System.Collections.Generic.IReadOnlyList<AvatarActionInfo> AvailableActions => _motions.AvailableActions;
        private readonly AvatarRuntimeSession _session;
        private readonly AvatarBehaviorController _behavior;
        private readonly AvatarVisualController _visuals;
        private readonly AvatarSceneRig _sceneRig;
        private readonly AvatarMotionController _motions;
        private AvatarPresentationSettings _presentation;
        private long _revision;
        private bool _disposed;

        internal AvatarRuntimeFacade(
            AvatarRuntimeSession session,
            AvatarBehaviorController behavior,
            AvatarVisualController visuals,
            AvatarSceneRig sceneRig,
            AvatarMotionController motions,
            AvatarPresentationSettings presentation)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _behavior = behavior ?? throw new ArgumentNullException(nameof(behavior));
            _visuals = visuals ?? throw new ArgumentNullException(nameof(visuals));
            _sceneRig = sceneRig ?? throw new ArgumentNullException(nameof(sceneRig));
            _motions = motions ?? throw new ArgumentNullException(nameof(motions));
            _presentation = Normalize(presentation);
            _session.Changed += OnSessionChanged;
            _motions.Changed += OnMotionChanged;
            Snapshot = CreateSnapshot(_revision);
        }

        public AvatarRuntimeSnapshot Snapshot { get; private set; }
        public AvatarPoseFrame CurrentPose => _behavior.CurrentFrame;
        public event Action<AvatarRuntimeSnapshot> Changed;

        public async Task<AvatarLoadResult> LoadAsync(
            string path,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            return await _session.LoadAsync(path, () => _presentation, cancellationToken);
        }

        public Task<AvatarLoadResult> LoadPackageAsync(AvatarCharacterPackage package, CancellationToken token = default)
        {
            ThrowIfDisposed(); return _session.LoadPackageAsync(package, () => _presentation, token);
        }
        internal Task<AvatarLoadCandidate> StageAsync(AvatarCharacterPackage package, CancellationToken token)
        {
            ThrowIfDisposed();
            return _session.StageAsync(package, _presentation, token);
        }

        internal void Activate(AvatarLoadCandidate candidate)
        {
            ThrowIfDisposed();
            _session.Activate(candidate, _presentation);
        }

        public void UpdateOptions(AvatarOptionChange change)
        {
            ThrowIfDisposed();
            _session.UpdateOptions(change);
        }

        public Task UpdateActionAsync(AvatarActionChange change, CancellationToken token = default)
        {
            ThrowIfDisposed(); return _session.UpdateActionAsync(change, token);
        }
        public Task ValidatePackageAsync(AvatarCharacterPackage package, CancellationToken token = default)
        {
            ThrowIfDisposed(); return _session.ValidatePackageAsync(package, _presentation, token);
        }

        public void Unload()
        {
            ThrowIfDisposed();
            _session.Unload();
        }

        public void ApplyBehavior(AvatarBehaviorSettings settings)
        {
            ThrowIfDisposed();
            var normalized = Normalize(settings);
            if (_behavior.Settings.Equals(normalized)) return;
            _behavior.ApplySettings(normalized);
            PublishIfChanged();
        }

        public void ApplyPresentation(AvatarPresentationSettings settings)
        {
            ThrowIfDisposed();
            var normalized = Normalize(settings);
            if (_presentation.Equals(normalized)) return;
            _presentation = normalized;
            _visuals.SetSoftOutlineEnabled(normalized.SoftOutlineEnabled);
            PublishIfChanged();
        }

        internal void InterruptAutomatic() => _session.InterruptAutomatic();
        internal void SetSpeaking(bool speaking) => _session.SetSpeaking(speaking);

        public void SetManualVisemes(AvatarVisemeWeights weights, bool immediate = false)
        {
            ThrowIfDisposed();
            _behavior.SetManualVisemes(new AvatarVisemeWeights(
                Mathf.Clamp01(weights.Aa),
                Mathf.Clamp01(weights.Ih),
                Mathf.Clamp01(weights.Ou),
                Mathf.Clamp01(weights.Ee),
                Mathf.Clamp01(weights.Oh)), immediate);
        }

        public void RequestBlink()
        {
            ThrowIfDisposed();
            _behavior.RequestBlink();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _session.Changed -= OnSessionChanged;
            _motions.Changed -= OnMotionChanged;
            _session.Dispose();
        }

        public AvatarActionRequestResult RequestAction(AvatarPresetAction action)
            => RequestAction(AvatarActionIds.FromPreset(action));

        public AvatarActionRequestResult RequestAction(string action)
        {
            ThrowIfDisposed();
            if (!AvatarActionIds.IsValid(action)) throw new ArgumentException("Invalid action ID.", nameof(action));
            if (_session.State != AvatarRuntimeState.Ready)
            {
                return new AvatarActionRequestResult(
                    AvatarActionRequestOutcome.NotReady,
                    "An avatar must be ready before requesting an action.");
            }
            return _motions.RequestAction(action);
        }

        public void CancelAction()
        {
            ThrowIfDisposed();
            _motions.CancelAction();
        }
        public bool FinishAction(string actionId, bool completeCycle = false) { ThrowIfDisposed(); return _session.State == AvatarRuntimeState.Ready && _motions.FinishAction(actionId, completeCycle); }
        public string CurrentInstanceId => _motions.CurrentInstanceId;
        public string GetActionInstanceId(string actionId) => _motions.GetActionInstanceId(actionId);
        public bool CancelAction(string actionId) => _motions.CancelAction(actionId);
        public PerformanceInstanceState? GetActionState(string instanceId) => _motions.GetActionState(instanceId);
        public bool DanceActive => _motions.DanceActive;
        public string DanceError => _motions.DanceError;
        public AvatarPackagePlayback GetDancePlayback(string actionId) => _motions.GetDancePlayback(actionId);
        public void BeginDance(string actionId) { ThrowIfDisposed(); _motions.BeginDance(actionId); }
        public void SampleDance(string actionId, float seconds) { ThrowIfDisposed(); _motions.SampleDance(actionId, seconds); }
        public void EndDance(bool immediate = false) { if (!_disposed) _motions.EndDance(immediate); }

        public BehaviorRequestResult RequestBehavior(
            BehaviorIntent intent,
            PerformanceRequestPolicy policy = PerformanceRequestPolicy.Queue)
        {
            ThrowIfDisposed();
            if (_session.State != AvatarRuntimeState.Ready)
            {
                return new BehaviorRequestResult(
                    BehaviorRequestOutcome.Unavailable,
                    error: "An avatar must be ready before requesting a behavior.");
            }
            return _motions.RequestBehavior(intent, policy);
        }

        public PerformanceTransitionOutcome ApplyPerformanceCommand(
            string instanceId,
            PerformanceCommand command)
        {
            ThrowIfDisposed();
            return _motions.ApplyPerformanceCommand(instanceId, command);
        }

        private static AvatarBehaviorSettings Normalize(AvatarBehaviorSettings settings)
        {
            ValidateEnum(settings.Affect, nameof(settings.Affect));
            ValidateEnum(settings.GazeTrackingMode, nameof(settings.GazeTrackingMode));
            return new AvatarBehaviorSettings(
                settings.Affect,
                Mathf.Clamp01(settings.AffectIntensity),
                settings.BlinkingEnabled,
                settings.GazeTrackingMode, settings.Expression);
        }

        private static AvatarPresentationSettings Normalize(AvatarPresentationSettings settings)
        {
            return settings;
        }

        private static void ValidateEnum<T>(T value, string name) where T : struct
        {
            if (!Enum.IsDefined(typeof(T), value)) throw new ArgumentOutOfRangeException(name, value, null);
        }

        private void OnSessionChanged()
        {
            PublishIfChanged();
        }

        private void OnMotionChanged()
        {
            PublishIfChanged();
        }

        private void PublishIfChanged()
        {
            var next = CreateSnapshot(_revision);
            if (Snapshot != null && Snapshot.ContentEquals(next)) return;
            _revision += 1;
            Snapshot = CreateSnapshot(_revision);
            Changed?.Invoke(Snapshot);
        }

        private AvatarRuntimeSnapshot CreateSnapshot(long revision)
        {
            AvatarModelInfo? model = null;
            if (_session.HasAvatar)
            {
                model = new AvatarModelInfo(_session.ModelPath, _session.ModelName, _session.ModelHeight);
            }
            return new AvatarRuntimeSnapshot(
                revision,
                _session.State,
                model,
                _session.LastError,
                _behavior.Settings,
                _presentation,
                _session.Capabilities,
                _motions.Snapshot);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(AvatarRuntimeFacade));
        }
    }
}
