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
        public static Task<PackageMotionInstance> PrepareAsync(Vrm10Instance model, AvatarCharacterPackage package, byte[] modelBytes, CancellationToken token)
            => PrepareRigAsync(model.Runtime.ControlRig, package, token, model, modelBytes);

        private static async Task AddActionAsync(PackageMotionInstance instance, AvatarCharacterPackage package,
            AvatarPackageAction action, CancellationToken token, bool live = false)
        {
            var rig = instance._target;
            Task<IPackageMotionSource> Read(string path, string slotKey) =>
                instance._sources.ReadAsync(path, slotKey, token, action.playback.BundleHash(path));
            // Finish asynchronous reads before sampling the live rig.
            if (action == null || !AvatarActionIds.IsValid(action.id) || instance._clips.ContainsKey(action.id)
                || !Guid.TryParse(action.id, out _))
                throw new InvalidDataException("动作 ID 无效或重复。");
            var playback = action.playback ?? throw new InvalidDataException("动作缺少播放定义。");
            if (playback.kind != "oneShot" && playback.kind != "loop" && playback.kind != "performance") throw new InvalidDataException("动作播放类型无效。");
            var loop = playback.kind == "loop";
            var dance = playback.kind == "performance";
            var layer = playback.layer switch { null or "" or "body" => PackageActionLayer.Body, "upperBody" => PackageActionLayer.UpperBody, "head" => PackageActionLayer.Head, _ => throw new InvalidDataException("动作通道无效。") };
            var blending = string.IsNullOrEmpty(playback.blending) ? (layer == PackageActionLayer.Head ? "additive" : "override") : playback.blending;
            if ((blending != "override" && blending != "additive") || (layer == PackageActionLayer.Body && blending == "additive") || (!string.IsNullOrEmpty(playback.reference) && blending != "additive"))
                throw new InvalidDataException("动作混合定义无效。");
            if (!loop && (!string.IsNullOrEmpty(playback.enter) || !string.IsNullOrEmpty(playback.exit)))
                throw new InvalidDataException("一次性动作不能包含循环片段。");
            if (dance && (layer != PackageActionLayer.Body || blending != "override" || !string.IsNullOrEmpty(playback.reference)))
                throw new InvalidDataException("舞蹈使用全身覆盖播放。");
            if (!dance && (!string.IsNullOrEmpty(playback.audio) || !string.IsNullOrEmpty(playback.subtitles) || playback.HasCamera))
                throw new InvalidDataException("伴奏、字幕和镜头仅用于舞蹈。");
            var clips = new Clips { Main = await Read(playback.motion, action.key), Additive = blending == "additive" };
            if (dance)
            {
                if (playback.HasCamera && playback.camera.kind != "track" && playback.camera.kind != "presets") throw new InvalidDataException("镜头配置类型无效。");
                if (playback.camera?.kind == "presets" && (!string.IsNullOrEmpty(playback.camera.file) || (playback.camera.keys?.Length ?? 0) == 0)) throw new InvalidDataException("预设镜头配置无效。");
                if (playback.camera?.kind == "track")
                {
                    if ((playback.camera.keys?.Length ?? 0) > 0) throw new InvalidDataException("镜头轨道与预设镜头不能同时配置。");
                    var track = await Task.Run(() => AvatarDanceCameraTrack.Read(playback.camera.file, playback.camera), token);
                    track.ValidateDuration(clips.Main.Duration);
                }
                if ((playback.camera?.keys?.Length ?? 0) > 64) throw new InvalidDataException("舞蹈镜头提示过多。");
                var previous = -1f;
                foreach (var cue in playback.camera?.keys ?? Array.Empty<AvatarDanceCameraCue>())
                {
                    if (cue == null || !float.IsFinite(cue.at) || cue.at < 0 || cue.at <= previous || cue.at > clips.Main.Duration
                        || !AvatarCameraViews.IsSupported(cue.view))
                        throw new InvalidDataException("舞蹈镜头提示无效。");
                    previous = cue.at;
                }
                if (!string.IsNullOrEmpty(playback.audio))
                {
                    AudioClip audio = null;
                    try
                    {
                        audio = await AvatarAudioClipLoader.LoadAsync(playback.audio, token);
                        if (audio.length > 3600f) throw new InvalidDataException("舞蹈伴奏不能超过一小时。");
                        if (audio.length + .05f < clips.Main.Duration) throw new InvalidDataException("舞蹈伴奏短于动作。");
                    }
                    finally { AvatarAudioClipLoader.Release(audio); }
                }
                if (!string.IsNullOrEmpty(playback.subtitles))
                {
                    var subtitles = await Task.Run(() => AvatarDanceSubtitles.Read(playback.subtitles), token);
                    subtitles.ValidateDuration(clips.Main.Duration);
                }
            }
            if (loop && !string.IsNullOrEmpty(playback.enter)) clips.Enter = await Read(playback.enter, action.key + "-enter");
            if (loop && !string.IsNullOrEmpty(playback.exit)) clips.Exit = await Read(playback.exit, action.key + "-exit");
            var reference = !clips.Additive ? null : string.IsNullOrEmpty(playback.reference)
                ? clips.Enter ?? clips.Main : await Read(playback.reference, null);
            token.ThrowIfCancellationRequested();
            if (instance._disposed) throw new ObjectDisposedException(nameof(PackageMotionInstance));
            var pose = live ? instance._bones.Select(b => (b.localPosition, b.localRotation, b.localScale)).ToArray() : null;
            try
            {
                if (live)
                    foreach (var source in new[] { clips.Main, clips.Enter, clips.Exit, reference }.Where(s => s != null).Distinct())
                    {
                        source.Sample(0f, rig);
                        source.Sample(source.Duration * .5f, rig);
                    }
                if (reference != null)
                {
                    reference.Sample(0f, rig);
                    clips.Reference = instance._bones.Select(b => b.localRotation).ToArray();
                }
            }
            finally
            {
                if (pose != null)
                    for (var i = 0; i < pose.Length; i++)
                    {
                        instance._bones[i].SetLocalPositionAndRotation(pose[i].localPosition, pose[i].localRotation);
                        instance._bones[i].localScale = pose[i].localScale;
                    }
            }
            if (dance) instance._dances.Add(action.id, playback);
            instance._clips.Add(action.id, clips);
            if (!action.key.StartsWith("shared-" + action.id, StringComparison.Ordinal) && layer == PackageActionLayer.Body && !clips.Additive &&
                (playback.kind == "oneShot" || (loop && (action.key is "fall-loop" or "walk-rise" or "walk-descent" or "run-rise" or "run-descent" or
                    "walk-uphill" or "walk-downhill" or "run-uphill" or "run-downhill"))))
            {
                instance._movementClips.Add(action.key, clips.Main);
            }
            // A one-shot can begin its authored exit while its remaining
            // samples continue to play on the outgoing side of the mix.
            var scheduled = playback.kind == "oneShot" && instance._original
                ? clips.Main.Duration * MotionDefaults.Current.ExitFraction(action.key) : clips.Main.Duration;
            var timing = playback.interaction;
            // JsonUtility can create an empty nested object for an omitted field.
            if (instance._original && timing != null && timing.startBlend != 0f)
            {
                if (!(timing.startBlend > 0 && timing.startBlend <= 2 && timing.returnBlend >= 0 && timing.returnBlend <= 2 &&
                    timing.returnAt > 0 && timing.returnAt <= 1) || dance ||
                    (loop && (layer != PackageActionLayer.Body || clips.Enter == null || clips.Exit == null ||
                    !(timing.loopAt > 0 && timing.loopAt <= 1 && timing.loopBlend >= 0 && timing.loopBlend <= 2 &&
                    timing.exitBlend >= 0 && timing.exitBlend <= 2 && timing.loopOffset >= 0 && timing.loopOffset < 1 &&
                    timing.exitOffset >= 0 && timing.exitOffset < timing.returnAt))))
                    throw new InvalidDataException("互动动作过渡参数无效 " + action.key);
                clips.Interaction = timing;
                if (!loop) scheduled = clips.Main.Duration * timing.returnAt;
            }
            else timing = null;
            instance._controller.Add(new PackageActionDefinition(action.id, loop, scheduled,
                (clips.Enter?.Duration ?? 0f) * (timing?.loopAt ?? 1f),
                clips.Exit?.Duration ?? 0f, playback.blendSeconds, layer,
                clips.Main.Duration * (timing?.loopOffset ?? 0f), (clips.Exit?.Duration ?? 0f) * (timing?.exitOffset ?? 0f),
                timing?.returnAt ?? 1f));
            instance._actions.Add(new AvatarActionInfo(action.id, action.name, loop ? 0f : scheduled,
                action.description, playback.kind, action.key, package.bindings?.FirstOrDefault(b => b.actionId == action.id)?.role, layer == PackageActionLayer.Head ? "head" : layer == PackageActionLayer.UpperBody ? "upperBody" : "body", package.idle?.@base == action.id));
        }

        private readonly HashSet<string> _disabled = new(StringComparer.Ordinal);
        private readonly List<AvatarPackageAction> _retiring = new();
        private AvatarCharacterPackage _package;
        private bool _loadingAction;

        private void SetEnabled(string id, bool enabled)
        {
            if (enabled) _disabled.Remove(id);
            else
            {
                _disabled.Add(id);
                _controller.Retire(id);
            }
            if (_package.entrance == id) _automatic.Entrance = enabled ? id : null;
            if (_package.idle?.variations?.Contains(id) == true)
            {
                _automatic.Variations.Remove(id);
                if (enabled) _automatic.Variations.Add(id);
            }
        }

        internal async Task UpdateActionAsync(AvatarCharacterPackage package, AvatarActionChange change, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (_disposed || change == null || package != _package || package.id != change.packageId ||
                !Guid.TryParse(change.actionId, out _) || package.programActionIds?.Contains(change.actionId) == true)
                throw new InvalidDataException("动作与当前形象不匹配。");
            var id = change.actionId;
            var actions = package.actions;
            var grants = package.grants.actions;
            var existing = actions.FirstOrDefault(a => a.id == id);
            var action = change.shared && change.enabled ? change.action : existing;
            if (action == null || action.id != id || !AvatarCapabilityDeclaration.ValidKey(action.key) ||
                (change.shared && !(action.key == "shared-" + id || action.key.StartsWith("shared-" + id + "-", StringComparison.Ordinal))))
                throw new InvalidDataException("动作标识无效。");
            if (change.enabled == grants.Contains(action.key)) throw new InvalidDataException("动作状态已经改变。");
            if (change.enabled && grants.Length >= 256) throw new InvalidDataException("已达动作数量上限。");
            if (change.shared && change.enabled)
            {
                if (existing != null || actions.Length >= 288 || actions.Any(a => a.key == action.key))
                    throw new InvalidDataException("共享动作重复或超过数量上限。");
                var retiring = _retiring.Find(a => a.id == id);
                if (retiring != null) _retiring.Remove(retiring);
                else
                {
                    _loadingAction = true;
                    try { await AddActionAsync(this, package, action, token, live: true); }
                    catch { if (!_disposed) _sources.ReleaseUnused(actions.Concat(_retiring)); throw; }
                    finally { _loadingAction = false; }
                }
                package.actions = actions.Append(action).ToArray();
            }
            else if (change.shared)
            {
                package.actions = actions.Where(a => a.id != id).ToArray();
                _retiring.Add(action);
            }
            package.grants.actions = change.enabled ? grants.Append(action.key).ToArray()
                : grants.Where(key => key != action.key).ToArray();
            SetEnabled(id, change.enabled);
            CollectRetiredActions();
            Changed?.Invoke();
        }

        // The host observes the loaded catalog to release files only after playback.
        private void CollectRetiredActions()
        {
            if (_loadingAction || _retiring.Count == 0) return;
            var removed = false;
            for (var i = _retiring.Count - 1; i >= 0; i--)
            {
                var id = _retiring[i].id;
                if (_danceId == id || _controller.InstanceFor(id) != null || _outgoing == _clips[id].Main) continue;
                _controller.Remove(id);
                _actions.RemoveAll(a => a.Id == id);
                _dances.Remove(id);
                _clips.Remove(id);
                _disabled.Remove(id);
                _retiring.RemoveAt(i);
                removed = true;
            }
            if (removed) _sources.ReleaseUnused(_package.actions.Concat(_retiring));
        }

        internal static async Task<PackageMotionInstance> PrepareRigAsync(Vrm10RuntimeControlRig rig,
            AvatarCharacterPackage package, CancellationToken token, Vrm10Instance model = null, byte[] modelBytes = null, OriginalAvatarBinding original = null)
        {
            if (package == null || package.descriptorVersion != 1 || string.IsNullOrWhiteSpace(package.id)) throw new InvalidDataException("角色包描述无效。");
            if (!original && !string.IsNullOrEmpty(package.originalMotionJson))
                throw new InvalidDataException("原生动作配置需要对应的原始骨架。");
            var timing = original ? OriginalMotionSettings.Parse(package.originalMotionJson)
                : string.IsNullOrEmpty(package.bodyType) ? null
                : OriginalMotionSettings.Parse(Resources.Load<TextAsset>("OriginalMotion")?.text);
            var instance = new PackageMotionInstance(rig, original, timing) { _package = package };
            try
            {
                var sliceStart = Time.realtimeSinceStartupAsDouble;
                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var action in package.actions ?? Array.Empty<AvatarPackageAction>())
                {
                    if (action == null || string.IsNullOrEmpty(action.key) || !keys.Add(action.key)) throw new InvalidDataException("动作标识无效或重复。");
                    var frame = Time.frameCount;
                    await AddActionAsync(instance, package, action, token);
                    if (Time.frameCount != frame) sliceStart = Time.realtimeSinceStartupAsDouble;
                    // Reused clips can complete synchronously in a single frame.
                    if (Time.realtimeSinceStartupAsDouble - sliceStart >= .002)
                    {
                        await Awaitable.NextFrameAsync(token);
                        sliceStart = Time.realtimeSinceStartupAsDouble;
                    }
                }
                AvatarPackageAction IdleAction(string id, string kind)
                {
                    var action = package.actions?.FirstOrDefault(a => a.id == id);
                    if (action?.playback?.kind != kind || (action.playback.layer != null && action.playback.layer != "" && action.playback.layer != "body") || (action.playback.blending != null && action.playback.blending != "" && action.playback.blending != "override")) throw new InvalidDataException("待机动作引用或播放类型无效。");
                    return action;
                }
                if (!string.IsNullOrEmpty(package.idle?.@base))
                {
                    var idle = IdleAction(package.idle.@base, "loop");
                    if (!string.IsNullOrEmpty(idle.playback.enter) || !string.IsNullOrEmpty(idle.playback.exit)) throw new InvalidDataException("基础待机只包含循环主体。");
                    instance._idle = instance._clips[idle.id].Main;
                    instance._idlePeriod = instance._idle.Duration;
                }
                foreach (var id in package.idle?.variations ?? Array.Empty<string>())
                {
                    var variation = IdleAction(id, "oneShot");
                    if (instance._automatic.Variations.Contains(variation.id)) throw new InvalidDataException("待机变化重复。");
                    instance._automatic.Variations.Add(variation.id);
                }
                if (!string.IsNullOrEmpty(package.entrance))
                {
                    var entrance = IdleAction(package.entrance, "oneShot");
                    if (instance._automatic.Variations.Contains(entrance.id)) throw new InvalidDataException("入场动作不能重复用作待机变化。");
                    instance._automatic.Entrance = entrance.id;
                }
                if (package.programActionIds != null)
                {
                    var enabled = new HashSet<string>(package.grants.actions);
                    var controls = new HashSet<string>(package.programActionIds);
                    foreach (var action in package.actions)
                        if (!controls.Contains(action.id) && !enabled.Contains(action.key)) instance.SetEnabled(action.id, false);
                }
                instance._profile = new AvatarBodyProfile(package);
                if (model != null)
                {
                    instance.AddLocalMovementClip("dash", "Dash");
                    instance.AddLocalMovementClip("roll", "Roll");
                }
                if (timing != null)
                {
                    instance._sources.RequireSampler();
                    instance.PrepareLocomotion(package.bodyType);
                }
                var roles = new HashSet<string>(StringComparer.Ordinal);
                foreach (var binding in package.bindings ?? Array.Empty<AvatarActionBinding>())
                    if (binding == null || string.IsNullOrWhiteSpace(binding.role) || !roles.Add(binding.role) || !instance._clips.ContainsKey(binding.actionId) || instance._dances.ContainsKey(binding.actionId)) throw new InvalidDataException("用途绑定无效。");
                await Awaitable.NextFrameAsync(token);
                sliceStart = Time.realtimeSinceStartupAsDouble;
                foreach (var source in instance._sources.Loaded)
                {
                    token.ThrowIfCancellationRequested();
                    source.Sample(0f, instance._target);
                    source.Sample(source.Duration * .5f, instance._target);
                    if (Time.realtimeSinceStartupAsDouble - sliceStart >= .002)
                    {
                        await Awaitable.NextFrameAsync(token);
                        sliceStart = Time.realtimeSinceStartupAsDouble;
                    }
                }
                if (instance._idle != null) instance._idle.Sample(0f, instance._target);
                else
                {
                    if (original) throw new InvalidDataException("原始 Avatar 缺少基础待机。");
                    FixedIdlePose.Default.Apply(instance._target);
                    if (model != null)
                    {
                        var baked = await AdaptiveIdleBaker.PrepareAsync(model, modelBytes, token);
                        instance._generatedIdle = model.gameObject.AddComponent<AdaptiveIdlePlayback>();
                        instance._generatedIdle.Configure(baked); instance._generatedIdle.Tick(0f, true);
                    }
                }
                instance._layers.ResetFromCurrentPose();
                return instance;
            }
            catch { instance.Dispose(); throw; }
        }
    }
}
