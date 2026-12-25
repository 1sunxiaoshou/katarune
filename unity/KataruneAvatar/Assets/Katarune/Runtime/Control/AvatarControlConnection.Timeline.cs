using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace Katarune.Avatar
{
    public sealed partial class AvatarControlConnection
    {
        private sealed class SubtitleBlock { public string Text = ""; public bool Complete; public string RunId; public string Id; public bool SpeechEnabled; public bool ChatOnly; public Request Audio; public string SpokenText; }
        private readonly Dictionary<string, SubtitleBlock> _dialogues = new Dictionary<string, SubtitleBlock>();
        [Serializable] private sealed class DialogueCompleted { public string type = "dialogue-completed"; public string runId; public string dialogueId; }
        [Serializable] private sealed class DialogueDelivery { public string type = "dialogue-delivery"; public string runId; public string dialogueId; public string delivery; }
        private sealed class TimelineItem
        {
            public string Kind;
            public SubtitleBlock Subtitle;
            public string ToolCallId;
            public string ToolName;
            public string RunId;
            public Request Command;
        }

        private readonly Queue<TimelineItem> _timeline = new Queue<TimelineItem>();
        private readonly Dictionary<string, TimelineItem> _toolNodes = new Dictionary<string, TimelineItem>();
        private readonly Dictionary<string, Request> _commands = new Dictionary<string, Request>();
        private readonly Dictionary<string, SubtitleBlock> _textBlocks = new Dictionary<string, SubtitleBlock>();

        private void DiscardTimeline()
        {
            foreach (var item in _timeline)
                if (item.Kind == "drain") Reply(item.Command, "会话已结束。");
            _timeline.Clear();
        }

        private void ConsumeEvent(StreamEvent chunk, string runId = null, bool speechEnabled = false)
        {
            if (chunk == null) return;
            if (!string.IsNullOrEmpty(runId)) _activeRunId = runId;
            switch (chunk.type)
            {
                case "text-start":
                    if (string.IsNullOrEmpty(chunk.id) || _textBlocks.ContainsKey(chunk.id)) return;
                    var chatOnly = _chatOnlyRuns.Contains(runId) || (_danceRequest != null && _danceRequest.runId != runId);
                    if (chatOnly) _chatOnlyRuns.Add(runId);
                    var block = new SubtitleBlock { RunId = runId, Id = chunk.id, SpeechEnabled = speechEnabled, ChatOnly = chatOnly };
                    _dialogues[runId + ":" + chunk.id] = block;
                    _textBlocks.Add(chunk.id, block);
                    _timeline.Enqueue(new TimelineItem { Kind = "dialogue", Subtitle = block });
                    EnsureTimeline();
                    break;
                case "text-delta":
                    if (chunk.id != null && _textBlocks.TryGetValue(chunk.id, out var current)) current.Text += chunk.delta;
                    break;
                case "text-end":
                    if (chunk.id != null && _textBlocks.TryGetValue(chunk.id, out var ended))
                    { ended.Complete = true; _textBlocks.Remove(chunk.id); }
                    break;
                case "tool-input-available":
                    if ((chunk.toolName != "avatar_action" && chunk.toolName != "set_expression" && chunk.toolName != "avatar_perform" && chunk.toolName != "avatar_control" && chunk.toolName != "avatar_play")
                        || string.IsNullOrWhiteSpace(chunk.toolCallId) || _toolNodes.ContainsKey(chunk.toolCallId)) return;
                    var item = new TimelineItem { Kind = "tool", ToolCallId = chunk.toolCallId, ToolName = chunk.toolName, RunId = runId };
                    if (_commands.TryGetValue(chunk.toolCallId, out var command))
                    {
                        _commands.Remove(chunk.toolCallId);
                        if (command.Interrupted) return;
                        if (MatchesTool(item, command)) { PrepareCommand(item, command); item.Command = command; }
                        else
                        {
                            item.Kind = "skip";
                            ReportInstructionFailure(command, "工具事件与执行请求不匹配。");
                        }
                    }
                    else if (_rig && _rig.InWorld) return;
                    else _toolNodes.Add(chunk.toolCallId, item);
                    _timeline.Enqueue(item);
                    EnsureTimeline();
                    break;
                case "tool-input-error": case "tool-output-error": case "tool-output-denied":
                    // Main may reject a tool before sending any execution request.
                    // Release only that run's unmatched placeholder so its next
                    // dialogue can play while the Agent continues generating.
                    if (chunk.toolCallId != null && _toolNodes.TryGetValue(chunk.toolCallId, out var failedTool)
                        && failedTool.RunId == runId)
                    {
                        failedTool.Kind = "skip";
                        _toolNodes.Remove(chunk.toolCallId);
                        EnsureTimeline();
                    }
                    break;
                case "finish-step": case "finish": case "error": case "abort": CompleteText(); break;
            }
        }

        private void AcceptCommand(Request request)
        {
            if (string.IsNullOrWhiteSpace(request.toolCallId)) throw new ArgumentException("工具调用缺少 toolCallId。");
            if (_commands.Count + _toolNodes.Count >= 32) throw new ArgumentException("角色编排队列已满。");
            if (_commands.ContainsKey(request.toolCallId)) throw new ArgumentException("重复的工具调用。");
            if (_toolNodes.TryGetValue(request.toolCallId, out var item))
            {
                if (item.Command != null) throw new ArgumentException("重复的工具调用。");
                if (!MatchesTool(item, request))
                {
                    item.Kind = "skip";
                    _toolNodes.Remove(request.toolCallId);
                    EnsureTimeline();
                    throw new ArgumentException("工具事件与执行请求不匹配。");
                }
                PrepareCommand(item, request);
                item.Command = request;
                _toolNodes.Remove(request.toolCallId);
            }
            else
            {
                // Validate and retain the request before acknowledging it, even when the native
                // stream event arrives later. Binding to the run still requires that event.
                if (request.operation == "performance") PrepareCommand(new TimelineItem(), request);
                if ((request.operation == "performance-finish" || request.operation == "performance-cancel") && !_performances.ContainsKey(request.value))
                    throw new ArgumentException("表演已经释放。");
                _commands.Add(request.toolCallId, request);
            }
            Reply(request);
            EnsureTimeline();
        }

        private static bool MatchesTool(TimelineItem item, Request request) =>
            (item.ToolName == "avatar_action" && (request.operation == "action" || request.operation == "action-finish" || request.operation == "action-cancel"))
            || (item.ToolName == "set_expression" && request.operation == "expression")
            || (item.ToolName == "avatar_perform" && request.operation == "performance")
            || (item.ToolName == "avatar_play" && request.operation == "dance")
            || (item.ToolName == "avatar_control" && (request.operation == "performance-finish" || request.operation == "performance-cancel" || request.operation == "dance-cancel"));

        private void PrepareCommand(TimelineItem item, Request request)
        {
            if (request.operation == "dance") {
                if (!string.IsNullOrEmpty(request.runId) && request.runId != item.RunId) throw new ArgumentException("舞蹈与会话运行不匹配。");
                request.runId = item.RunId;
                RouteAfterDance(item);
            }
            else if (request.operation == "dance-cancel") {
                // A repeated stop for an older dance must not release a newer performance.
                if (_danceRequest == null) _chatOnlyRuns.Remove(item.RunId);
                item.Kind = "skip";
            }
            else if (request.operation == "performance")
            {
                if (_performances.TryGetValue(request.id, out var accepted))
                {
                    if (accepted.RunId != null) throw new ArgumentException("重复表演请求。");
                    accepted.RunId = item.RunId; return;
                }
                if (_performances.Count >= 64)
                {
                    var terminal = _performances.FirstOrDefault(p => p.Value.Terminal);
                    if (terminal.Key == null) throw new InvalidOperationException("角色表演队列已满。");
                    _performances.Remove(terminal.Key);
                }
                _performances.Add(request.id, new AvatarPerformance(request.id, request.toolCallId, item.RunId,
                    JsonUtility.FromJson<AvatarPerformanceRequest>(request.value), _runtime,
                    state => Send(JsonUtility.ToJson(new PerformanceEvent { performance = state })),
                    () => _chatExpression = true));
            }
            else if (request.operation == "performance-finish" || request.operation == "performance-cancel")
            {
                if (!_performances.TryGetValue(request.value, out var performance)) throw new ArgumentException("表演已经释放。");
                performance.Control(request.operation == "performance-cancel");
                item.Kind = "skip";
            }
        }
        private void CancelRun(string runId)
        {
            _mutedRuns.Add(runId);
            foreach (var performance in _performances.Values.Where(p => p.RunId == runId).ToArray()) performance.Control(true);
            foreach (var pair in _toolNodes.Where(p => p.Value.RunId == runId && p.Value.ToolName != "avatar_play").ToArray())
            { pair.Value.Kind = "skip"; _toolNodes.Remove(pair.Key); }
            if (_activeRunId == runId)
            {
                foreach (var command in _commands.Values.Where(command => command.operation != "dance").ToArray()) {
                    ReportInstructionFailure(command, "回复已取消。"); _commands.Remove(command.toolCallId);
                }
            }
            if (_runtime is IAvatarActionControl control)
                foreach (var action in _runningActions.Values.Where(r => r.runId == runId).ToArray())
                    if (action.instanceId != null && control.GetActionInstanceId(action.value) == action.instanceId) control.CancelAction(action.value);
            if (_playingRunId == runId) _speech?.Stop();
            EnsureTimeline();
        }
        private void ClearPerformances()
        {
            foreach (var performance in _performances.Values.ToArray()) performance.Control(true);
            _performances.Clear();
        }
        private void BindPerformances(SubtitleBlock block)
        {
            foreach (var performance in _performances.Values.Where(p => p.RunId == block.RunId)) performance.Bind(block.Id);
        }
        private void ProgressPerformances(SubtitleBlock block, int sentence, bool ended = false)
        {
            foreach (var performance in _performances.Values.Where(p => p.RunId == block.RunId)) performance.Progress(block.Id, sentence, ended);
        }

        private void ReportInstructionFailure(Request request, string error)
        {
            if (request.operation == "dance") EndDance(request, "failed", error);
            else if (request.operation == "dance-cancel") { /* The stop was already acknowledged. */ }
            else if (request.operation == "performance" || request.operation.StartsWith("performance-", StringComparison.Ordinal))
            {
                if (_performances.TryGetValue(request.id, out var performance)) performance.Reject(error);
            }
            else if (request.operation.StartsWith("action", StringComparison.Ordinal)) ReportAction(request, "failed", error);
            else ReportExpression(request, "failed", error);
        }

        private void RejectUnmatchedCommands()
        {
            foreach (var command in _commands.Values)
                if (!command.Interrupted) ReportInstructionFailure(command, "未收到对应的时间线事件。");
            _commands.Clear();
            foreach (var item in _toolNodes.Values) item.Kind = "skip";
            _toolNodes.Clear();
        }

        private void EnsureTimeline()
        {
            if (_timelineRunning || _timeline.Count == 0) return;
            _timelineRoutine = RunTimeline();
            StartCoroutine(_timelineRoutine);
        }

        private void CompleteText()
        {
            foreach (var block in _textBlocks.Values) block.Complete = true;
            _textBlocks.Clear();
        }

        private IEnumerator Speak(SubtitleBlock block)
        {
            var consumed = 0;
            var spoken = block.SpokenText ?? block.Text;
            while (!_mutedRuns.Contains(block.RunId))
            {
                spoken = block.SpokenText ?? block.Text;
                consumed = Math.Min(consumed, spoken.Length);
                var page = AvatarSpeechSubtitles.ReadPage(spoken.Substring(consumed), block.Complete, out var length, out var ready);
                if (page.Length == 0)
                {
                    if (block.Complete) break;
                    yield return null; continue;
                }
                ProgressPerformances(block, AvatarDialogueAnchors.SentenceStarts(spoken).Count(start => start <= consumed));
                ShowSubtitle(page);
                if (!ready) { yield return null; continue; }
                var remaining = Mathf.Clamp(new StringInfo(page).LengthInTextElements / 9f + 0.5f, 1.4f, 7f);
                var readingSeconds = remaining;
                while (remaining > 0f && !_mutedRuns.Contains(block.RunId))
                {
                    var offset = consumed + (int)(length * (1f - remaining / readingSeconds));
                    ProgressPerformances(block, AvatarDialogueAnchors.SentenceStarts(spoken).Count(start => start <= offset));
                    yield return null;
                    remaining -= Time.unscaledDeltaTime;
                }
                consumed += length;
            }
            if (!_userSubtitleActive) ClearSubtitle();
        }

        private IEnumerator RunTimeline()
        {
            _timelineRunning = true;
            try
            {
                while (_connected && _timeline.Count > 0)
                {
                    var item = _timeline.Peek();
                    if (item.Kind == "dialogue")
                    {
                        var block = item.Subtitle;
                        if (block.ChatOnly || _mutedRuns.Contains(block.RunId)) {
                            Send(JsonUtility.ToJson(new DialogueDelivery { runId = block.RunId, dialogueId = block.Id, delivery = "chat-only" }));
                            _dialogues.Remove(block.RunId + ":" + block.Id);
                            Send(JsonUtility.ToJson(new DialogueCompleted { runId = block.RunId, dialogueId = block.Id }));
                            _timeline.Dequeue(); continue;
                        }
                        Send(JsonUtility.ToJson(new DialogueDelivery { runId = block.RunId, dialogueId = block.Id, delivery = "spoken" }));
                        BindPerformances(block);
                        // The normalized spoken text is sent at text-end. Wait only for bound performances;
                        // ordinary silent subtitles retain their incremental display.
                        if (_performances.Values.Any(p => !p.Terminal && p.RunId == block.RunId && p.DialogueId == block.Id))
                            while (_connected && block.SpokenText == null && !_mutedRuns.Contains(block.RunId)) yield return null;
                        if (block.SpeechEnabled && !_mutedRuns.Contains(block.RunId))
                        {
                            while (_connected && block.Audio == null && block.SpeechEnabled && !_mutedRuns.Contains(block.RunId)) yield return null;
                            if (!_connected) yield break;
                        }
                        if (!_mutedRuns.Contains(block.RunId) && block.Audio != null && !block.Audio.failed && _speech != null)
                        {
                            var finished = false;
                            var failed = false;
                            var started = false;
                            var liveSubtitles = new AvatarSpeechSubtitles.StreamingTimeline(block.Audio.text);
                            AvatarSpeechSubtitles.Timeline subtitles = null;
                            try {
                                _speech.Play(Guid.NewGuid().ToString(), block.Audio.value, (id, status, error) => {
                                    Send(JsonUtility.ToJson(new SpeechEvent { id = id, runId = block.RunId, status = status, error = error }));
                                    if (status == "started") { started = true; ProgressPerformances(block, 1); _playingRunId = block.RunId; Send(JsonUtility.ToJson(new PlaybackEvent { runId = block.RunId, active = true, state = "playing" })); }
                                    if (status != "started") { finished = true; failed = status == "failed"; }
                                }, block.Audio.profilePath, block.Audio.streaming);
                            } catch { finished = true; failed = true; }
                            while (_connected && !finished)
                            {
                                if (started) ProgressPerformances(block, AvatarDialogueAnchors.SentenceAt(block.Audio.text, _speech.PositionSeconds,
                                    block.Audio.streaming ? _speech.StreamSegments : block.Audio.segments, _speech.DurationSeconds, block.Audio.streaming));
                                if (_speech.IsStreaming) {
                                    if (started) ShowSubtitle(liveSubtitles.TextAt(_speech.PositionSeconds, _speech.StreamSegments, _speech.DurationSeconds));
                                }
                                else if (_speech.DurationSeconds > 0) {
                                    subtitles ??= new AvatarSpeechSubtitles.Timeline(block.Audio.text, block.Audio.segments, _speech.DurationSeconds);
                                    ShowSubtitle(subtitles.TextAt(_speech.PositionSeconds));
                                }
                                yield return null;
                            }
                            if (!_userSubtitleActive) ClearSubtitle();
                            if (_playingRunId == block.RunId) { _playingRunId = null; Send(JsonUtility.ToJson(new PlaybackEvent { runId = block.RunId, active = false, state = _mutedRuns.Contains(block.RunId) ? "interrupted" : "completed" })); }
                            if (failed && !started) yield return Speak(block);
                        }
                        else if (!_mutedRuns.Contains(block.RunId)) yield return Speak(block);
                        ProgressPerformances(block, 0, true);
                        _dialogues.Remove(block.RunId + ":" + block.Id);
                        if (!string.IsNullOrEmpty(block.RunId)) Send(JsonUtility.ToJson(new DialogueCompleted {
                            runId = block.RunId, dialogueId = block.Id,
                        }));
                    }
                    else if (item.Kind == "tool")
                    {
                        if (_mutedRuns.Contains(item.RunId) && item.ToolName != "avatar_play") { _timeline.Dequeue(); continue; }
                        while (_connected && item.Kind == "tool" && item.Command == null && (!_mutedRuns.Contains(item.RunId) || item.ToolName == "avatar_play")) yield return null;
                        if (!_connected) yield break;
                        if (item.Kind == "skip" || (_mutedRuns.Contains(item.RunId) && item.ToolName != "avatar_play")) { _timeline.Dequeue(); continue; }
                        if (item.Command.operation == "dance") yield return PlayDance(item.Command);
                        else if (item.Command.operation == "performance") _performances[item.Command.id].Armed = true;
                        else if (item.Command.operation == "expression") ApplyExpression(item.Command);
                        else
                        {
                            var action = _runtime.AvailableActions.FirstOrDefault(a => a.Id == item.Command.value);
                            var layer = action.Layer ?? "body";
                            var barrier = item.Command.operation == "action" && action.Kind != "loop";
                            while (_connected && item.Kind == "tool" && barrier && _blockingActions.ContainsKey(layer) && !_mutedRuns.Contains(item.RunId)) yield return null;
                            if (!_connected) yield break;
                            if (item.Kind == "skip" || _mutedRuns.Contains(item.RunId)) { _timeline.Dequeue(); continue; }
                            item.Command.runId = item.RunId;
                            _pendingActions.Add(item.Command.id);
                            if (barrier) _blockingActions[layer] = item.Command.id;
                            item.Command.Routine = Act(item.Command);
                            StartCoroutine(item.Command.Routine);
                            while (_connected && _pendingActions.Contains(item.Command.id)) yield return null;
                            if (!item.Command.allowSpeech)
                                while (_connected && _blockingActions.Values.Contains(item.Command.id)) yield return null;
                        }
                    }
                    else if (item.Kind == "dance") yield return PlayDance(item.Command);
                    else if (item.Kind == "drain")
                    {
                        foreach (var performance in _performances.Values.Where(p => p.RunId == item.Command.value)) performance.NoDialogue();
                        while (_connected && _performances.Values.Any(p => p.RunId == item.Command.value && !p.Terminal)) yield return null;
                        while (_connected && _blockingActions.Count > 0) yield return null;
                        if (_connected) Reply(item.Command);
                        _mutedRuns.Remove(item.Command.value);
                        _chatOnlyRuns.Remove(item.Command.value);
                    }
                    _timeline.Dequeue();
                }
            }
            finally
            {
                _timelineRunning = false;
                _timelineRoutine = null;
            }
        }
    }
}
