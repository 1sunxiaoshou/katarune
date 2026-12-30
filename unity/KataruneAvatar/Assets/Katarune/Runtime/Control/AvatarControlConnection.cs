using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace Katarune.Avatar
{
    public sealed partial class AvatarControlConnection : MonoBehaviour
    {
        [Serializable] private sealed class Request { [NonSerialized] public bool Interrupted; [NonSerialized] public IEnumerator Routine; public string type; public StreamEvent @event; public string id; public string selectionId; public string operation; public string value; public bool allowSpeech = true; public string toolCallId; public string instanceId; public string runId; public string dialogueId; public bool speechEnabled; public bool failed; public bool streaming; public bool enabled; public string phase; public string error; public float level; public string text; public AvatarSpeechSegment[] segments; public string profilePath; public int epoch; }
        [Serializable] private sealed class StreamEvent { public string type; public string id; public string delta; public string toolCallId; public string toolName; }
        [Serializable] private sealed class ActionInfo { public string id; public string label; public string description; public float durationSeconds; public string kind; public string key; public string semantic; public string layer; public bool idle; }
        [Serializable] private sealed class ExpressionInfo { public string key, name, description; }
        [Serializable] private sealed class Capabilities
        {
            public ActionInfo[] actions;
            public string[] expressions;
            public ExpressionInfo[] expressionOptions;
        }
        [Serializable] private sealed class Ready { public string type = "ready"; public string instanceId; public Capabilities capabilities; }
        [Serializable] private sealed class StartupError { public string type = "startup-error"; public string error; }
        [Serializable] private sealed class Result { public string type = "result"; public string id; public bool ok; public string error; }
        [Serializable] private sealed class PlaybackEvent { public string type = "playback"; public string runId; public bool active; public string state; }
        [Serializable] private sealed class DanceEvent { public string type = "dance"; public string id; public string actionId; public string status; public string error; }

        [Serializable] private sealed class ActionEvent { public string type = "action"; public string id; public string status; public string error; public string instanceId; public bool loop; }
        [Serializable] private sealed class ExpressionEvent { public string type = "expression"; public string id; public string status; public string error; }

        [Serializable] private sealed class PerformanceEvent { public string type = "performance"; public AvatarPerformanceStatus performance; }
        private readonly Dictionary<string, AvatarPerformance> _performances = new();
        private readonly AvatarControlTransport _transport = new();
        private readonly AvatarCommandHistory _history = new();
        private bool _connected => _transport.Connected;
        private bool _disconnected;
        private IAvatarRuntimeFacade _runtime;
        private int _epoch;
        private string _subtitleText = "";
        internal string CurrentSubtitle => _dance?.Active == true ? _dance.SubtitleText : _subtitleText;
        internal bool ShowingDanceSubtitle => _dance?.Active == true;
        internal Color CurrentSubtitleColor => ShowingDanceSubtitle ? new Color(1f, 143f / 255f, 179f / 255f)
            : _userSubtitleActive ? new Color(.12f, .18f, .25f) : Color.white;
        internal Color CurrentSubtitleBackground => _userSubtitleActive ? new Color(.92f,.96f,1f,.94f) : new Color(.11f,.10f,.14f,.92f);
        private AvatarSceneRig _rig;
        private long _presentationRevision = -1;
        private string _presentationBackgroundId;
        private string _presentationSceneType;
        private Vector2 _presentationReference;
        private string _lastPresentation;
        private AvatarWindow _window;
        private CancellationTokenSource _packageCancellation;
        private readonly Dictionary<string, CancellationTokenSource> _validations = new();
        private bool _timelineRunning;
        private IEnumerator _timelineRoutine;
        private bool _chatExpression;
        private readonly Dictionary<string, string> _blockingActions = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Request> _runningActions = new(StringComparer.Ordinal);
        private readonly HashSet<string> _pendingActions = new(StringComparer.Ordinal);
        private string _lastCapabilities;
        private bool _startupErrorSent;
        private string _activeRunId;
        private string _playingRunId;
        private readonly HashSet<string> _mutedRuns = new HashSet<string>();
        private AvatarSpeechPlayer _speech;
        private AvatarDancePlayer _dance;
        private AvatarLiveOutput _liveOutput;
        // This connection is the presentation coordinator. Players retain their own clocks.
        private Request _danceRequest;
        private readonly HashSet<string> _endedDances = new();
        private readonly HashSet<string> _chatOnlyRuns = new();
        private bool _manualSpeech;
        private bool _userSubtitleActive;
        private readonly AvatarSubtitleOverlay _overlay = new();

        [Serializable] private sealed class SpeechEvent { public string type = "speech"; public string runId; public string id; public string status; public string error; }

        [Serializable] private sealed class Presentation {
            public string type = "presentation"; public string modelName; public string modelPath; public bool loading;
            public string affect; public string action; public string[] playingActions; public string gaze; public bool outline; public string error;
            public string backgroundId, sceneType;
            public float referenceWidth; public float referenceHeight;
        }
        public void Configure(IAvatarRuntimeFacade runtime, string pipeName, AvatarSpeechPlayer speech = null)
        {
            AvatarDiagnostics.Sender = _transport.TryPublish;
            _speech = speech; _runtime = runtime;
            if (runtime is AvatarRuntimeFacade facade) _handoff = new AvatarPackageHandoff(facade);
            _rig = FindFirstObjectByType<AvatarSceneRig>();
            if (_rig) _rig.EnteredWorld += StopStageControl;
            _dance = gameObject.AddComponent<AvatarDancePlayer>();
            _dance.Configure(runtime, _rig);
            _liveOutput = gameObject.AddComponent<AvatarLiveOutput>();
            _liveOutput.Configure(this, _speech, _dance);
            _window = FindFirstObjectByType<AvatarWindow>();
            if (_window != null) _window.StateChanged += Send;
            _transport.Start(pipeName);
        }

        private Request _pendingBackgroundRequest;
        private ResourceRequest _pendingBackgroundLoad;

        private void Update()
        {
            if (_runtime == null) return;
            foreach (var performance in _performances.Values.ToArray()) performance.Tick();
            if (!_connected)
            {
                _pendingBackgroundRequest = null;
                _pendingBackgroundLoad = null;
                if (_transport.Closed && !_disconnected)
                {
                    _disconnected = true;
                    CancelLoading();
                    _liveOutput?.End();
                    ClearDisconnectedPlayback();
                    if (_transport.Managed) Application.Quit();
                }
                return;
            }

            PublishPresentation();
            if (_pendingBackgroundLoad != null)
            {
                if (!_pendingBackgroundLoad.isDone) return;
                if (_pendingBackgroundLoad.asset == null)
                    RejectRequest(_pendingBackgroundRequest, new InvalidOperationException("内置背景资源无法加载。"));
                else
                    DispatchSafely(_pendingBackgroundRequest);
                _pendingBackgroundRequest = null;
                _pendingBackgroundLoad = null;
            }

            for (var count = 0; count < 128 && _connected && _transport.TryReceive(out var line); count++)
            {
                Request request = null;
                try
                {
                    request = JsonUtility.FromJson<Request>(line);
                    if (_transport.Managed && request != null && !string.IsNullOrEmpty(request.operation)
                        && !string.IsNullOrEmpty(request.id))
                    {
                        try
                        {
                            if (!Guid.TryParse(request.id, out _)) throw new ArgumentException("无效的请求标识。");
                            if (!_history.Begin(request.id, out var replay))
                            {
                                if (replay != null) Send(replay);
                                continue;
                            }
                        }
                        catch (Exception error)
                        {
                            Send(JsonUtility.ToJson(new Result { id = request.id, ok = false, error = error.Message }));
                            continue;
                        }
                    }
                    var key = request?.operation switch
                    {
                        "background" => request.value,
                        "live-start" or "live-update" => AvatarLiveOutput.ReadBackgroundId(request.value),
                        _ => null
                    };
                    if (key != null && key != _rig?.BackgroundId)
                    {
                        var entry = AvatarBackgroundCatalog.Find(key);
                        _pendingBackgroundLoad = Resources.LoadAsync<UnityEngine.Object>(entry.Path);
                        _pendingBackgroundRequest = request;
                        return;
                    }
                    DispatchRequest(request);
                }
                catch (Exception error) { RejectRequest(request, error); }
            }
        }

        private void DispatchSafely(Request request)
        {
            try { DispatchRequest(request); }
            catch (Exception error) { RejectRequest(request, error); }
        }

        private void RejectRequest(Request request, Exception error)
        {
            if (request == null) return;
            if (!string.IsNullOrEmpty(request.toolCallId) && _toolNodes.TryGetValue(request.toolCallId, out var rejected))
            {
                rejected.Kind = "skip";
                _toolNodes.Remove(request.toolCallId);
                EnsureTimeline();
            }
            Reply(request, error.Message);
        }

        private void ClearDisconnectedPlayback()
        {
            CancelDance("连接已断开。");
            ClearPerformances();
            StopAllCoroutines();
            _runtime.CancelAction();
            _speech?.Stop();
            _manualSpeech = false;
            _chatExpression = false;
            _lastCapabilities = null;
            ClearConversation();
            ClearSubtitle();
        }

        private void ClearConversation()
        {
            DiscardTimeline();
            _toolNodes.Clear();
            _commands.Clear();
            _textBlocks.Clear();
            _dialogues.Clear();
            _mutedRuns.Clear();
            _chatOnlyRuns.Clear();
            _endedDances.Clear();
            _activeRunId = null;
            _playingRunId = null;
            _timelineRunning = false;
            _timelineRoutine = null;
            _blockingActions.Clear();
            _pendingActions.Clear();
            _runningActions.Clear();
        }

        private void PublishPresentation()
        {
            if (!_startupErrorSent && _lastCapabilities == null
                && (_runtime.Snapshot.RuntimeState == AvatarRuntimeState.Error
                    || _runtime.Snapshot.RuntimeState == AvatarRuntimeState.Empty))
            {
                var error = _runtime.Snapshot.RuntimeState == AvatarRuntimeState.Empty
                    ? "未提供角色模型，请检查角色包后重新连接桌宠。"
                    : _runtime.Snapshot.LastError;
                if (string.IsNullOrWhiteSpace(error)) error = "角色模型加载失败。";
                Send(JsonUtility.ToJson(new StartupError { error = error.Length > 4000 ? error.Substring(0, 4000) : error }));
                _startupErrorSent = true;
            }
            if (_runtime.Snapshot.RuntimeState == AvatarRuntimeState.Ready) SendCapabilities();
            var snapshot = _runtime.Snapshot;
            var reference = _rig != null ? _rig.ReferenceWindowSize : new Vector2(0.3f, 0.8f);
            var backgroundId = _rig?.BackgroundId ?? AvatarImmersiveBackdrop.DefaultBackgroundId;
            var sceneType = _rig && _rig.InWorld ? "world" : "stage";
            if (snapshot.Revision != _presentationRevision || reference != _presentationReference ||
                backgroundId != _presentationBackgroundId || sceneType != _presentationSceneType)
            {
                _presentationSceneType = sceneType;
                _presentationRevision = snapshot.Revision;
                _presentationReference = reference;
                _presentationBackgroundId = backgroundId;
                var presentation = JsonUtility.ToJson(new Presentation {
                    modelName = snapshot.Model?.Name ?? "",
                    modelPath = snapshot.Model?.Path ?? "",
                    loading = snapshot.RuntimeState == AvatarRuntimeState.Loading,
                    affect = snapshot.Behavior.Expression ?? snapshot.Behavior.Affect.ToString().ToLowerInvariant(),
                    action = snapshot.Motion.CurrentActionId ?? "",
                    playingActions = PlayingActions(snapshot.Motion.CurrentActionId),
                    gaze = snapshot.Behavior.GazeTrackingMode.ToString().ToLowerInvariant(),
                    outline = snapshot.Presentation.SoftOutlineEnabled,
                    backgroundId = backgroundId,
                    sceneType = sceneType,
                    error = snapshot.LastError ?? "",
                    referenceWidth = reference.x,
                    referenceHeight = reference.y,
                });
                if (presentation != _lastPresentation)
                {
                    if (_transport.TryPublish(presentation)) _lastPresentation = presentation;
                    else _presentationRevision = -1;
                }
            }
        }

        private void DispatchRequest(Request request)
        {
            if (_transport.Managed && request != null && request.type != "binding"
                && request.operation != "query-selection" && request.operation != "commit-package"
                && request.epoch != _epoch && request.type is not ("window-layout" or "window-input-zones" or "window-move-input"))
            {
                if (!string.IsNullOrEmpty(request.id)) Reply(request, "角色会话已改变。");
                return;
            }
            // Output commands also work before the avatar is ready.
            switch (request?.operation)
            {
                case "video-settings":
                    _rig.ApplyVideo(AvatarVideoSettings.Parse(request.value));
                    Reply(request);
                    return;
                case "live-start":
                    _liveOutput.Begin(request.value);
                    Reply(request);
                    return;
                case "live-update":
                    _liveOutput.UpdateSettings(request.value);
                    Reply(request);
                    return;
                case "live-danmaku":
                    _liveOutput.UpdateDanmaku(request.value);
                    if (!string.IsNullOrEmpty(request.id)) Reply(request);
                    return;
                case "live-stop":
                    _liveOutput.End();
                    Reply(request);
                    return;
            }

            switch (request?.type)
            {
                case "binding":
                    _epoch = request.epoch;
                    ClearSubtitle();
                    return;
                case "window-layout":
                    _window?.ApplyLayout(request.value);
                    return;
                case "window-input-zones":
                    _window?.ApplyInputZones(request.value);
                    return;
                case "window-move-input":
                    _rig?.ApplyRemoteMoveInput(request.value);
                    return;
                case "run-start":
                    (_runtime as AvatarRuntimeFacade)?.InterruptAutomatic();
                    if (_danceRequest != null && _danceRequest.runId != request.runId)
                        _chatOnlyRuns.Add(request.runId);
                    return;
                case "user-subtitle":
                    (_runtime as AvatarRuntimeFacade)?.InterruptAutomatic();
                    if (_runtime.Snapshot.RuntimeState == AvatarRuntimeState.Ready)
                        ShowUserSubtitle(request.text);
                    return;
                case "event":
                    ConsumeEvent(request.@event, request.runId, request.speechEnabled);
                    return;
                case "dialogue-text":
                    if (_dialogues.TryGetValue(request.runId + ":" + request.dialogueId, out var text))
                        text.SpokenText = request.text ?? "";
                    return;
                case "dialogue-audio":
                    if (_dialogues.TryGetValue(request.runId + ":" + request.dialogueId, out var dialogue))
                        dialogue.Audio = request;
                    return;
            }

            switch (request?.operation)
            {
                case "cancel-prepare":
                    _handoff?.Cancel(request.selectionId);
                    return;
                case "cancel-validation":
                    if (_validations.TryGetValue(request.value, out var validation)) validation.Cancel();
                    return;
                case "bind-thread":
                    BindThread(request.value);
                    Reply(request);
                    return;
                case "session-reset":
                    ResetSession(request.value);
                    Reply(request);
                    return;
                case "run-cancel":
                    CancelRun(request.value);
                    Reply(request);
                    return;
                case "voice-pause":
                case "voice-resume":
                    if (request.value == _playingRunId)
                    {
                        var paused = request.operation == "voice-pause";
                        if (paused) _speech?.Pause();
                        else _speech?.Resume();
                        Send(JsonUtility.ToJson(new PlaybackEvent {
                            runId = request.value, active = true, state = paused ? "paused" : "playing"
                        }));
                    }
                    return;
                case "voice-interrupt":
                    CancelRun(request.value);
                    foreach (var dialogue in _dialogues.Values)
                        if (dialogue.RunId == request.value) dialogue.SpeechEnabled = false;
                    if (_playingRunId == request.value) _speech?.Stop();
                    ClearSubtitle();
                    return;
            }

            if (request == null || !Guid.TryParse(request.id, out _)
                || (request.operation != "drain" && string.IsNullOrWhiteSpace(request.value)))
                throw new ArgumentException("Invalid avatar request.");

            switch (request.operation)
            {
                case "prepare-package":
                    PreparePackage(request);
                    return;
                case "commit-package":
                case "query-selection":
                    ConfirmPackage(request);
                    return;
                case "load-model":
                case "load-package":
                    LoadModel(request);
                    return;
                case "validate-package":
                    ValidatePackage(request);
                    return;
            }
            if (_runtime.Snapshot.RuntimeState != AvatarRuntimeState.Ready)
                throw new InvalidOperationException("角色尚未就绪。");

            if (request.operation == "update-options")
            {
                if (_packageCancellation != null) throw new InvalidOperationException("人物资源正在更新。");
                var runtime = _runtime as IAvatarPackageRuntime ?? throw new InvalidOperationException("当前形象不支持切换选项。");
                runtime.UpdateOptions(JsonUtility.FromJson<AvatarOptionChange>(request.value));
                Reply(request);
                return;
            }
            if (request.operation == "update-action")
            {
                UpdateAction(request);
                return;
            }
            DispatchReadyCommand(request);
        }

        private void ResetSession(string value, bool modelReplaced = false)
        {
            CancelDance("会话已切换。");
            _packageCancellation?.Cancel();
            ClearPerformances();
            StopAllCoroutines();
            if (int.TryParse(value, out var epoch)) _epoch = epoch;
            _speech?.Stop();
            _chatExpression = false;
            if (!modelReplaced) _runtime.CancelAction();
            _runtime.ApplyBehavior(_runtime.Snapshot.Behavior.WithAffect(AvatarAffectPreset.Neutral, 0f));
            _manualSpeech = false;
            ClearConversation();
            ClearSubtitle();
        }

        // Thread changes leave the model, manual controls and their clocks alone.
        private void BindThread(string value)
        {
            if (!int.TryParse(value, out var epoch) || epoch <= _epoch) throw new ArgumentException("会话序号已失效。");
            _epoch = epoch;
            if (_danceRequest?.operation == "dance") CancelDance("会话已切换。");
            ClearPerformances();
            DiscardTimeline();
            if (_timelineRoutine != null) StopCoroutine(_timelineRoutine);
            foreach (var action in _runningActions.Values.ToArray())
            {
                if (action.instanceId != null && _runtime is IAvatarActionControl control
                    && control.GetActionInstanceId(action.value) == action.instanceId)
                    control.CancelAction(action.value);
                if (action.Routine != null) StopCoroutine(action.Routine);
                ReportAction(action, "cancelled", instanceId: action.instanceId);
            }
            ClearConversation();
            if (!_manualSpeech)
            {
                _speech?.Stop();
                ClearSubtitle();
            }
            ReleaseChatExpression();
            // A manual dance can still be awaiting the previous introduction.
            if (_danceRequest?.operation == "desktop-action" && _dance?.Active != true)
            {
                _timeline.Enqueue(new TimelineItem { Kind = "dance", Command = _danceRequest });
                EnsureTimeline();
            }
        }

        private void ReleaseChatExpression()
        {
            if (!_chatExpression) return;
            _chatExpression = false;
            _runtime.ApplyBehavior(_runtime.Snapshot.Behavior.WithAffect(AvatarAffectPreset.Neutral, 0f));
        }

        private const string ManualOnly = "世界仅支持手动控制，请切换到舞台后再安排角色动作。";

        private void StopStageControl()
        {
            // Keep dialogue and manual commands. Release only instances owned by AI.
            ReleaseChatExpression();
            if (_danceRequest?.operation == "dance") CancelDance(ManualOnly);
            foreach (var performance in _performances.Values.ToArray()) performance.Control(true);
            if (_runtime is IAvatarActionControl control)
                foreach (var action in _runningActions.Values.ToArray())
                    if (action.instanceId != null && control.GetActionInstanceId(action.value) == action.instanceId)
                        control.CancelAction(action.value);
            foreach (var item in _timeline.Where(item => item.Kind == "tool").ToArray())
            {
                item.Kind = "skip";
                if (item.Command != null && !_runningActions.ContainsKey(item.Command.id)
                    && item.Command.operation is "action" or "action-finish" or "action-cancel" or "expression")
                    ReportInstructionFailure(item.Command, ManualOnly);
            }
            _toolNodes.Clear();
            // An acknowledged command may still be waiting for its stream marker.
            foreach (var command in _commands.Values)
            {
                if (command.Interrupted) continue;
                command.Interrupted = true;
                if (command.operation is "action" or "action-finish" or "action-cancel" or "expression")
                    ReportInstructionFailure(command, ManualOnly);
            }
        }

        private void ShowUserSubtitle(string text)
        {
            if (_danceRequest != null || _dance?.Active == true) return;
            if (string.IsNullOrWhiteSpace(text) || text.Length > 20000) return;
            PublishSubtitle("你：" + text.Trim(), true);
        }

        private void ShowSubtitle(string text) { if (_dance?.Active != true) PublishSubtitle(text, false); }
        private void ClearSubtitle() => PublishSubtitle("", false);
        private void PublishSubtitle(string text, bool user)
        {
            text = string.IsNullOrWhiteSpace(text) ? "" : text;
            if (_subtitleText == text && _userSubtitleActive == user) return;
            _subtitleText = text; _userSubtitleActive = user;
        }
        private void OnGUI()
        {
            if (_liveOutput?.Active == true) return;
            var text = CurrentSubtitle;
            if (string.IsNullOrEmpty(text)) return;
            var scale = _window != null ? _window.UiScale : Mathf.Max(1f, Screen.dpi / 96f);
            var wide = (_rig != null && _rig.Immersive) || ShowingDanceSubtitle;
            _overlay.Draw(text, CurrentSubtitleColor, CurrentSubtitleBackground, scale, wide);
        }

        private void Reply(Request request, string error = null) =>
            Complete(request, JsonUtility.ToJson(new Result { id = request.id, ok = error == null, error = error ?? "" }));

        private void Complete(Request request, string json)
        {
            if (!_transport.Managed || (request.id != null && _history.Complete(request.id, json))) Send(json);
        }

        private void Send(string json) => _transport.Send(json);

        private void CancelLoading()
        {
            _packageCancellation?.Cancel();
            _handoff?.Dispose();
            foreach (var pending in _validations.Values.ToArray()) pending.Cancel();
        }

        private void OnDestroy()
        {
            AvatarDiagnostics.Sender = null;
            if (_rig) _rig.EnteredWorld -= StopStageControl;
            CancelDance("桌宠已停止。");
            _overlay.Dispose();
            if (_window != null) _window.StateChanged -= Send;
            ClearPerformances();
            CancelLoading();
            _transport.Dispose();
        }
    }
}
