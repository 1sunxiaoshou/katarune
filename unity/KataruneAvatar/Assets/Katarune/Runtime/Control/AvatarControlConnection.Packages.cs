using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace Katarune.Avatar
{
    public sealed partial class AvatarControlConnection
    {
        private AvatarPackageHandoff _handoff;

        [Serializable] private sealed class Selection
        {
            public string type = "selection";
            public string id, selectionId, instanceId, packageId, version, state;
            public Capabilities capabilities;
        }

        private async void PreparePackage(Request request)
        {
            try
            {
                var package = JsonUtility.FromJson<AvatarCharacterPackage>(request.value);
                var (instanceId, model) = await _handoff.PrepareAsync(request.selectionId, package, destroyCancellationToken);
                var actions = (model.Motion as IAvatarMotionCatalog)?.AvailableActions ?? Array.Empty<AvatarActionInfo>();
                Complete(request, JsonUtility.ToJson(new Selection {
                    id = request.id, selectionId = request.selectionId, state = "prepared", instanceId = instanceId,
                    packageId = package.id, version = package.version, capabilities = Describe(model.Capabilities, actions)
                }));
            }
            catch (Exception error)
            {
                _handoff?.Cancel(request.selectionId);
                Reply(request, error.Message);
            }
        }

        private void ConfirmPackage(Request request)
        {
            var yaw = _rig?.DesktopYaw ?? 0f;
            var pitch = _rig?.DesktopPitch ?? 4f;
            if (request.operation == "commit-package" && _handoff.Commit(request.selectionId))
            {
                ResetSession(request.value, modelReplaced: true);
                _rig?.SetDesktopPose(yaw, pitch);
            }
            var available = _runtime.Snapshot.Capabilities;
            var package = available.Declaration as AvatarCharacterPackage;
            var capabilities = Describe(available, _runtime.AvailableActions);
            Complete(request, JsonUtility.ToJson(new Selection {
                id = request.id, selectionId = _handoff.Committed ?? "", state = "committed",
                instanceId = _handoff.InstanceId, packageId = package?.id ?? "", version = package?.version ?? "",
                capabilities = capabilities
            }));
            _lastCapabilities = JsonUtility.ToJson(new Ready { instanceId = _handoff.InstanceId, capabilities = capabilities });
        }

        private static Capabilities Describe(AvatarCapabilitySet available, IEnumerable<AvatarActionInfo> actions)
        {
            var declaration = available.Declaration;
            return new Capabilities {
                expressionOptions = declaration?.expressions.Select(e => new ExpressionInfo {
                    key = e.key, name = e.name, description = e.description
                }).ToArray() ?? Array.Empty<ExpressionInfo>(),
                actions = actions.Select(a => new ActionInfo {
                    id = a.Id, label = a.DisplayName, description = a.Description, durationSeconds = a.DurationSeconds, kind = a.Kind, key = a.Key, semantic = a.Semantic, layer = a.Layer, idle = a.IsIdle
                }).ToArray(),
                expressions = declaration != null
                    ? declaration.expressions.Select(e => e.key).Prepend("neutral").ToArray()
                    : Enum.GetValues(typeof(AvatarAffectPreset)).Cast<AvatarAffectPreset>()
                        .Where(p => available.SupportsAffect(p)).Select(p => p.ToString().ToLowerInvariant()).ToArray(),
            };
        }

        private void SendCapabilities(bool force = false)
        {
            var json = JsonUtility.ToJson(new Ready {
                instanceId = _handoff?.InstanceId,
                capabilities = Describe(_runtime.Snapshot.Capabilities, _runtime.AvailableActions)
            });
            if (force || json != _lastCapabilities) { Send(json); _lastCapabilities = json; }
        }

        private async void LoadModel(Request request)
        {
            CancelDance("角色模型已切换。");
            var cancellation = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            cancellation.CancelAfter(TimeSpan.FromSeconds(110));
            _packageCancellation?.Cancel(); _packageCancellation = cancellation;
            try {
                var yaw = _rig?.DesktopYaw ?? 0f; var pitch = _rig?.DesktopPitch ?? 4f;
                var behavior = _runtime.Snapshot.Behavior; var epoch = _epoch;
                var result = request.operation == "load-package"
                    ? await ((_runtime as IAvatarPackageRuntime) ?? throw new InvalidOperationException("Package runtime unavailable.")).LoadPackageAsync(JsonUtility.FromJson<AvatarCharacterPackage>(request.value), cancellation.Token)
                    : await _runtime.LoadAsync(request.value, cancellation.Token);
                if (result.Outcome == AvatarLoadOutcome.Loaded) {
                    _rig?.SetDesktopPose(yaw, pitch);
                    SendCapabilities(force: true);
                    var restored = epoch == _epoch ? behavior : _runtime.Snapshot.Behavior.WithGazeTracking(behavior.GazeTrackingMode);
                    if (restored.Expression != null || _runtime.Snapshot.Capabilities.Declaration != null)
                        restored = restored.WithAffect(AvatarAffectPreset.Neutral, 0);
                    _runtime.ApplyBehavior(restored);
                }
                Reply(request, result.Outcome == AvatarLoadOutcome.Loaded ? null : result.Error ?? "模型加载失败。");
            } catch (Exception error) { Reply(request, error.Message); }
            finally { if (ReferenceEquals(_packageCancellation, cancellation)) _packageCancellation = null; cancellation.Dispose(); }
        }

        private async void UpdateAction(Request request)
        {
            if (_packageCancellation != null) { Reply(request, "人物资源正在更新。"); return; }
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            cancellation.CancelAfter(TimeSpan.FromSeconds(110));
            _packageCancellation = cancellation;
            try
            {
                var change = JsonUtility.FromJson<AvatarActionChange>(request.value);
                var runtime = _runtime as IAvatarPackageRuntime ?? throw new InvalidOperationException("Package runtime unavailable.");
                await runtime.UpdateActionAsync(change, cancellation.Token);
                if (!change.enabled && _danceRequest?.value == change.actionId && _dance?.Started != true) CancelDance("演出已停用。");
                if (change.shared) SendCapabilities();
                Reply(request);
            }
            catch (Exception error) { Reply(request, error.Message); }
            finally { if (ReferenceEquals(_packageCancellation, cancellation)) _packageCancellation = null; }
        }

        private async void ValidatePackage(Request request)
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            cancellation.CancelAfter(TimeSpan.FromSeconds(110));
            _validations.Add(request.id, cancellation);
            try {
                await ((_runtime as IAvatarPackageRuntime) ?? throw new InvalidOperationException("Package runtime unavailable.")).ValidatePackageAsync(JsonUtility.FromJson<AvatarCharacterPackage>(request.value), cancellation.Token);
                Reply(request);
            } catch (Exception error) { Reply(request, error.Message); }
            finally { _validations.Remove(request.id); }
        }

    }
}
