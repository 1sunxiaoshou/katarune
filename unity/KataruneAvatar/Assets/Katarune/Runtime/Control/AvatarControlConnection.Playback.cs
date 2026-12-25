using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Katarune.Avatar
{
    public sealed partial class AvatarControlConnection
    {
        private void DispatchReadyCommand(Request request)
        {
            if (_rig && _rig.InWorld && request.operation is "action" or "action-finish" or "action-cancel"
                or "expression" or "performance" or "performance-finish" or "performance-cancel" or "dance" or "dance-cancel")
                throw new InvalidOperationException(ManualOnly);
            switch (request.operation)
            {
                case "dance":
                    if (!_runtime.AvailableActions.Any(a => a.Id == request.value && _runtime.Snapshot.Capabilities.AllowsAction(a)))
                        throw new ArgumentException("当前人物未授权该演出。");
                    StartDance(request);
                    break;
                case "desktop-affect":
                    (_runtime as AvatarRuntimeFacade)?.InterruptAutomatic();
                    _runtime.ApplyBehavior(_runtime.Snapshot.Capabilities.SelectExpression(_runtime.Snapshot.Behavior, request.value, false));
                    _chatExpression = false;
                    Reply(request);
                    break;
                case "desktop-action-stop":
                    var stoppedAction = _runtime.AvailableActions.FirstOrDefault(action => action.Id == request.value);
                    if (stoppedAction.Id == null) throw new ArgumentException("动作不可用。");
                    if (_danceRequest?.value == request.value) CancelDance("舞蹈已停止。");
                    else if (_runtime is IAvatarActionControl stopControl)
                    {
                        if (stoppedAction.Kind == "loop") stopControl.FinishAction(request.value);
                        else stopControl.CancelAction(request.value);
                    }
                    Reply(request);
                    break;
                case "desktop-action":
                    var stopAll = request.value == "none";
                    var selectedAction = stopAll
                        ? default
                        : _runtime.AvailableActions.FirstOrDefault(action => action.Id == request.value);
                    if (!stopAll && (selectedAction.Id == null || (_runtime.Snapshot.Capabilities.Declaration is AvatarCharacterPackage { programActionIds: not null } && !_runtime.Snapshot.Capabilities.AllowsAction(selectedAction)))) throw new ArgumentException("动作不可用。");
                    CancelDance(stopAll ? "舞蹈已停止。" : "已切换动作，舞蹈已中止。");
                    if (selectedAction.IsDance)
                    {
                        StartDance(request);
                        break;
                    }
                    if (stopAll)
                    {
                        if (_runtime is IAvatarActionControl control)
                        {
                            // Release temporary gestures first, then naturally exit the
                            // restored loops. Other action selections keep independent lanes.
                            foreach (var action in _runtime.AvailableActions.Where(a => a.Kind != "loop"))
                                if (control.GetActionInstanceId(action.Id) != null) control.CancelAction(action.Id);
                            foreach (var action in _runtime.AvailableActions.Where(a => a.Kind == "loop"))
                                if (control.GetActionInstanceId(action.Id) != null) control.FinishAction(action.Id);
                        }
                        else _runtime.CancelAction();
                    }
                    else
                    {
                        RequireNoDance();
                        var result = _runtime.RequestAction(request.value);
                        if (result.Outcome != AvatarActionRequestOutcome.Started) throw new InvalidOperationException(result.Error ?? "动作不可用。");
                        // Re-selecting a loop can reuse its instance. Transfer ownership even in that case.
                        var manual = (_runtime as IAvatarActionControl)?.GetActionInstanceId(request.value);
                        if (manual != null)
                        {
                            foreach (var performance in _performances.Values) performance.Relinquish(manual);
                            foreach (var action in _runningActions.Values)
                                if (action.instanceId == manual) action.instanceId = null;
                        }
                    }
                    Reply(request);
                    break;
                case "background":
                    if (_rig == null) throw new InvalidOperationException("角色画面尚未就绪。");
                    _rig.SetBackground(request.value);
                    Reply(request);
                    break;
                case "blink":
                    (_runtime as AvatarRuntimeFacade)?.InterruptAutomatic();
                    _runtime.RequestBlink();
                    Reply(request);
                    break;
                case "gaze":
                    var gazeMode = request.value switch {
                        "none" => AvatarGazeTrackingMode.None,
                        "mouse" => AvatarGazeTrackingMode.Mouse,
                        "camera" => AvatarGazeTrackingMode.Camera,
                        _ => throw new InvalidOperationException("视线追踪模式无效。"),
                    };
                    _runtime.ApplyBehavior(_runtime.Snapshot.Behavior.WithGazeTracking(gazeMode));
                    Reply(request);
                    break;
                case "outline":
                    _runtime.ApplyPresentation(_runtime.Snapshot.Presentation.WithSoftOutline(request.value == "true"));
                    Reply(request);
                    break;
                case "speech":
                    RequireNoDance();
                    if (_speech == null) throw new InvalidOperationException("Speech player is unavailable.");
                    StartCoroutine(SpeakManual(request));
                    break;
                case "speech-stop":
                    _speech?.Stop(request.value);
                    Reply(request);
                    break;
                case "drain":
                    CompleteText();
                    RejectUnmatchedCommands();
                    _timeline.Enqueue(new TimelineItem { Kind = "drain", Command = request });
                    EnsureTimeline();
                    break;
                case "dance-cancel":
                    if (_danceRequest?.id != request.value && !_endedDances.Contains(request.value)) throw new ArgumentException("该舞蹈不属于当前会话或已经释放。");
                    if (_danceRequest?.id == request.value) CancelDance("舞蹈已停止。");
                    if (string.IsNullOrEmpty(request.toolCallId)) Reply(request);
                    else AcceptCommand(request);
                    break;
                case "performance":
                    RequireNoDance();
                    AcceptCommand(request);
                    break;
                case "performance-finish":
                case "performance-cancel":
                    AcceptCommand(request);
                    break;
                case "action":
                case "action-finish":
                case "action-cancel":
                    RequireNoDance();
                    RequireActionCommand(request);
                    AcceptCommand(request);
                    break;
                case "expression":
                    RequireNoDance();
                    if (!_runtime.Snapshot.Capabilities.SupportsExpression(request.value, true))
                        throw new ArgumentException("当前模型不支持此表情。");
                    AcceptCommand(request);
                    break;
                default:
                    throw new ArgumentException("未知角色操作。");
            }
        }

        private void RequireActionCommand(Request request)
        {
            var action = _runtime.AvailableActions.FirstOrDefault(candidate => candidate.Id == request.value);
            if (action.Id == null || !_runtime.Snapshot.Capabilities.AllowsAction(action))
                throw new ArgumentException("动作不可用。");
            if (action.IsDance)
                throw new ArgumentException("舞蹈需要独立播放。");
            if (request.operation == "action" && !request.allowSpeech && action.Kind == "loop")
                throw new ArgumentException("持续姿态需要允许同时说话。");
        }

        private string[] PlayingActions(string primaryAction)
        {
            if (_runtime.AvailableActions.Any(action => action.Id == primaryAction && action.IsDance)) return new[] { primaryAction };
            if (_runtime is not IAvatarActionControl control) return string.IsNullOrEmpty(primaryAction) ? Array.Empty<string>() : new[] { primaryAction };
            var playing = _runtime.AvailableActions.Where(action => {
                var state = control.GetActionState(control.GetActionInstanceId(action.Id));
                return state == PerformanceInstanceState.Running || state == PerformanceInstanceState.Exiting;
            }).Select(action => action.Id).ToArray();
            return playing.Length == 0 && !string.IsNullOrEmpty(primaryAction) ? new[] { primaryAction } : playing;
        }

        private void RequireNoDance()
        {
            if (_danceRequest != null || _dance?.Active == true) throw new InvalidOperationException("舞蹈已安排或正在播放，请等待结束或明确停止演出。");
        }

        private void StartDance(Request request)
        {
            RequireNoDance();
            if (_pendingActions.Count > 0
                || _commands.Values.Any(value => !value.Interrupted && value.operation == "action")
                || _timeline.Any(value => value.Kind == "tool" && value.Command?.operation == "action"))
                throw new InvalidOperationException("存在尚未绑定对白的动作安排，不能同时安排完整演出。");
            if (!_runtime.AvailableActions.Any(action => action.Id == request.value && action.IsDance)) throw new ArgumentException("当前角色没有该舞蹈。");
            _danceRequest = request;
            ReportDance(request, "accepted");
            if (string.IsNullOrEmpty(request.toolCallId)) {
                // Manual entry uses the same queue; only a currently playing introduction may finish.
                foreach (var item in _timeline.Skip(_timelineRunning ? 1 : 0))
                    if (item.Subtitle != null) item.Subtitle.ChatOnly = true;
                _timeline.Enqueue(new TimelineItem { Kind = "dance", Command = request });
                Reply(request); EnsureTimeline();
            } else {
                try { AcceptCommand(request); }
                catch { EndDance(request, "failed", "未能安排舞蹈。"); throw; }
            }
        }

        private void ReportDance(Request request, string status, string error = null) =>
            Send(JsonUtility.ToJson(new DanceEvent { id = request.id, actionId = request.value, status = status, error = error ?? "" }));
        private void EndDance(Request request, string status, string error)
        {
            if (_danceRequest?.id != request.id) return;
            _danceRequest = null;
            if (_endedDances.Count >= 64) _endedDances.Remove(_endedDances.First());
            _endedDances.Add(request.id);
            ClearSubtitle();
            ReportDance(request, status, status == "failed" ? error : null);
        }
        private void CancelDance(string reason)
        {
            var request = _danceRequest;
            if (request == null) { _dance?.Cancel(reason); return; }
            if (_dance?.Active == true) _dance.Cancel(reason);
            else EndDance(request, "cancelled", null);
        }
        private IEnumerator PlayDance(Request request)
        {
            if (_performances.Values.Any(value => !value.Terminal && value.DialogueId == null)) {
                EndDance(request, "failed", "存在尚未绑定对白的动作安排，不能同时开始完整演出。"); yield break;
            }
            while (_connected && _danceRequest == request && (_manualSpeech || _performances.Values.Any(value => !value.Terminal) || _runningActions.Count > 0)) yield return null;
            if (!_connected || _danceRequest != request) yield break;
            ClearSubtitle();
            ReportDance(request, "preparing");
            try {
                _dance.Play(request.value, (status, error) => {
                    if (status == "started") ReportDance(request, status);
                    else EndDance(request, status, error);
                });
            } catch (Exception error) { EndDance(request, "failed", error.Message); }
            // Only startup ordering is queued. The independent performance owns its remaining lifetime.
        }

        private void RouteAfterDance(TimelineItem marker)
        {
            if (string.IsNullOrEmpty(marker.RunId)) return;
            _chatOnlyRuns.Add(marker.RunId);
            var after = false;
            foreach (var item in _timeline) {
                if (item == marker) after = true;
                else if (after && item.Subtitle?.RunId == marker.RunId) item.Subtitle.ChatOnly = true;
            }
        }

        private IEnumerator SpeakManual(Request request)
        {
            _manualSpeech = true;
            try {
            var finished = false;
            AvatarSpeechSubtitles.Timeline subtitles = null;
            _speech.Play(request.id, request.value, (id, status, error) => {
                var json = JsonUtility.ToJson(new SpeechEvent { id = id, status = status, error = error });
                if (status == "started") Send(json);
                else Complete(request, json);
                if (status != "started") finished = true;
            }, request.profilePath);
            while (_connected && !finished)
            {
                if (_speech.DurationSeconds > 0) {
                    subtitles ??= new AvatarSpeechSubtitles.Timeline(request.text, request.segments, _speech.DurationSeconds);
                    ShowSubtitle(subtitles.TextAt(_speech.PositionSeconds));
                }
                yield return null;
            }
            if (!_userSubtitleActive) ClearSubtitle();
            } finally { _manualSpeech = false; }
        }

        private void ApplyExpression(Request request)
        {
            try
            {
                if (_runtime.Snapshot.RuntimeState != AvatarRuntimeState.Ready) throw new InvalidOperationException("角色尚未就绪。");
                _runtime.ApplyBehavior(_runtime.Snapshot.Capabilities.SelectExpression(_runtime.Snapshot.Behavior, request.value, true));
                _chatExpression = true;
                ReportExpression(request, "applied");
            }
            catch (Exception error) { ReportExpression(request, "failed", error.Message); }
        }

        private IEnumerator Act(Request request)
        {
            var control = _runtime as IAvatarActionControl;
            var loop = _runtime.AvailableActions.Any(action => action.Id == request.value && action.Kind == "loop");
            string instanceId = null;
            _runningActions[request.id] = request;
            try
            {
                if (_runtime.Snapshot.RuntimeState != AvatarRuntimeState.Ready)
                { ReportAction(request, "failed", "角色尚未就绪。"); yield break; }
                if (request.operation == "action-cancel")
                {
                    instanceId = control?.GetActionInstanceId(request.value);
                    if (control != null ? !control.CancelAction(request.value) : _runtime.Snapshot.Motion.CurrentActionId != request.value)
                    { ReportAction(request, "failed", "该动作当前未播放。"); yield break; }
                    if (control == null) _runtime.CancelAction();
                    ReportAction(request, "completed", instanceId: instanceId, loop: loop); yield break;
                }
                if (request.operation == "action-finish")
                {
                    instanceId = control?.GetActionInstanceId(request.value);
                    if (control == null || !control.FinishAction(request.value))
                    { ReportAction(request, "failed", "该持续姿态当前未播放。"); yield break; }
                }
                else
                {
                    var result = _runtime.RequestAction(request.value);
                    if (result.Outcome != AvatarActionRequestOutcome.Started)
                    { ReportAction(request, "failed", result.Error ?? "动作不可用。"); yield break; }
                    instanceId = control?.GetActionInstanceId(request.value);
                }
                request.instanceId = instanceId;
                while (instanceId != null && control.GetActionState(instanceId) == PerformanceInstanceState.Requested
                    && _runtime.Snapshot.RuntimeState == AvatarRuntimeState.Ready) yield return null;
                if (instanceId != null && control.GetActionState(instanceId)?.IsTerminal() == true) {
                    var terminal = control.GetActionState(instanceId);
                    ReportAction(request, terminal == PerformanceInstanceState.Completed ? "completed" : terminal == PerformanceInstanceState.Failed ? "failed" : "cancelled", instanceId: instanceId, loop: loop); yield break;
                }
                ReportAction(request, "started", instanceId: instanceId, loop: loop);
                _pendingActions.Remove(request.id);
                // Holding a pose is not a dialogue barrier. Its coroutine only observes
                // the authoritative instance, so a later gesture cannot deadlock on it.
                var sequence = _runtime.Snapshot.Motion.ActionSequence;
                while (_runtime.Snapshot.RuntimeState == AvatarRuntimeState.Ready
                    || (instanceId != null && _runtime.Snapshot.RuntimeState == AvatarRuntimeState.Loading))
                {
                    if (instanceId != null)
                    {
                        var state = control.GetActionState(instanceId);
                        if (!state.HasValue || state.Value.IsTerminal()) break;
                    }
                    else if (_runtime.Snapshot.Motion.ActionSequence != sequence || _runtime.Snapshot.Motion.CurrentActionId != request.value) break;
                    yield return null;
                }
                var final = instanceId != null ? control.GetActionState(instanceId) : null;
                var cancelled = instanceId != null ? final != PerformanceInstanceState.Completed
                    : _runtime.Snapshot.RuntimeState != AvatarRuntimeState.Ready || _runtime.Snapshot.Motion.ActionSequence != sequence;
                var failed = final == PerformanceInstanceState.Failed;
                ReportAction(request, failed ? "failed" : cancelled ? "cancelled" : "completed", failed ? "动作播放失败。" : null, instanceId, loop);
            }
            finally
            {
                _pendingActions.Remove(request.id);
                _runningActions.Remove(request.id);
                foreach (var layer in _blockingActions.Where(pair => pair.Value == request.id).Select(pair => pair.Key).ToArray()) _blockingActions.Remove(layer);
            }
        }

        private void ReportAction(Request request, string status, string error = null, string instanceId = null, bool loop = false) =>
            Send(JsonUtility.ToJson(new ActionEvent { id = request.id, status = status, error = error ?? "", instanceId = instanceId, loop = loop }));

        private void ReportExpression(Request request, string status, string error = null) =>
            Send(JsonUtility.ToJson(new ExpressionEvent { id = request.id, status = status, error = error ?? "" }));
    }
}
