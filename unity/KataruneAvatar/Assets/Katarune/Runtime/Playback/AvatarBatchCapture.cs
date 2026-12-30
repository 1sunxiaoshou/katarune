#if KATARUNE_OFFLINE_CAPTURE || UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Katarune.Avatar
{
    // Offline only. Packages are loaded through the same session as the desktop player.
    // Output paths are derived from numeric indices under the temporary job directory.
    internal sealed class AvatarBatchCapture
    {
        private const int Rate = 30, Width = 352, Height = 320;
        private readonly AvatarRuntimeFacade _facade;
        private readonly AvatarSceneRig _rig;
        private readonly Camera _camera;
        private readonly CancellationToken _token;
        private Texture2D _scanImage, _still;
        private AvatarFrameScan _scan;

#pragma warning disable CS0649 // Filled by JsonUtility
        [Serializable] private sealed class Plan
        {
            public bool portraits, shots, scan;
            public Item[] items;
        }
        [Serializable] private sealed class Item
        {
            public Motion[] motions;
            public OptionShot[] options;
            public StandbyRenderer[] standby;
        }
        [Serializable] private sealed class StandbyRenderer { public string path; public bool initial; }
        [Serializable] private sealed class OptionShot
        {
            public string key, motion, view;
            public int frame;
            public AvatarOptionValue[] values;
        }
        [Serializable] private sealed class Motion { public string id; public int count, still; }
#pragma warning restore CS0649

        internal AvatarBatchCapture(AvatarRuntimeFacade facade, AvatarSceneRig rig, CancellationToken token)
        {
            _facade = facade;
            _rig = rig;
            _camera = rig.GetComponent<Camera>();
            _token = token;
        }

        internal async Task Run(string file)
        {
            var plan = JsonUtility.FromJson<Plan>(File.ReadAllText(file));
            if (plan?.items == null || plan.items.Length == 0 || !(plan.portraits || plan.shots || plan.scan))
                throw new InvalidDataException("空的预览任务。");
            var root = Path.GetDirectoryName(Path.GetFullPath(file));
            Time.captureFramerate = Rate;
            QualitySettings.vSyncCount = 0;
            Application.backgroundLoadingPriority = UnityEngine.ThreadPriority.Normal;
            // Only explicit camera renders are needed. Never draw to the swap chain.
            _camera.enabled = false;
            if (plan.scan)
            {
                _scan = new AvatarFrameScan(Width * Height);
                _scanImage = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            }
            if (plan.shots) _still = new Texture2D(960, 880, TextureFormat.RGB24, false);
            try
            {
                for (int i = 0; i < plan.items.Length; i++)
                {
                    string folder = Path.Combine(root, i.ToString());
                    var pkg = JsonUtility.FromJson<AvatarCharacterPackage>(File.ReadAllText(Path.Combine(folder, "package.json")));
                    AvatarBootstrap.ResolvePackagePaths(pkg, folder);
                    var result = await _facade.LoadPackageAsync(pkg, _token);
                    if (result.Outcome != AvatarLoadOutcome.Loaded) throw new InvalidDataException(result.Error ?? result.Outcome.ToString());
                    try
                    {
                        await Capture(plan, plan.items[i], folder);
                        if (plan.items[i].standby is { Length: > 0 } standby)
                            Debug.Log($"KATARUNE_BATCH_VISIBILITY index={i} renderers={standby.Length}");
                        if (plan.shots && plan.items[i].options is { Length: > 0 } variants)
                            await CaptureOptions(pkg, variants, folder);
                        Debug.Log($"KATARUNE_BATCH_ITEM index={i} allocated={UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()}");
                    }
                    finally { _facade.Unload(); }
                    // Allow deferred destruction before loading the next bundle.
                    await Awaitable.NextFrameAsync(_token);
                }
                Debug.Log($"KATARUNE_BATCH_COMPLETE items={plan.items.Length}");
            }
            finally
            {
                if (_scanImage) UnityEngine.Object.Destroy(_scanImage);
                if (_still) UnityEngine.Object.Destroy(_still);
            }
        }

        private void View(string view)
        {
            bool desktop = view == "desktop";
            if (desktop)
            {
                _rig.SetDesktopPose(0, 0);
                _rig.SetDesktopPlacement(.5f, .5f, .85f);
            }
            _rig.SetPresentationMode(!desktop, desktop ? "center" : view);
            _rig.AdvancePresentation(1f);
            _rig.GetComponent<AvatarImmersiveBackdrop>()?.Advance(1f);
        }

        private void Still(string file, bool transparent = false, string detail = null)
        {
            _rig.AdvancePresentation(0f);
            if (detail != null) FrameLayer(detail);
            var image = AvatarSpeechCapture.RenderCamera(_camera, _still.width, _still.height, transparent,
                transparent ? null : _still);
            try { File.WriteAllBytes(file, image.EncodeToPNG()); }
            finally { if (image != _still) UnityEngine.Object.Destroy(image); }
        }

        // An animated prop may be entirely outside the avatar's full-body frame.
        // Inspect the actual enabled mesh after sampling, leaving the prop in place.
        private void FrameLayer(string key)
        {
            var effects = UnityEngine.Object.FindAnyObjectByType<PrefabEffects>();
            var target = effects.entries.SelectMany(e => e.layers)
                .Where(l => !l.muted && l.optionKey == key)
                .SelectMany(l => l.activations)
                .Select(a => a.renderer).OfType<SkinnedMeshRenderer>()
                .FirstOrDefault(r => r && r.enabled && r.gameObject.activeInHierarchy);
            if (!target) throw new InvalidDataException("选项预览帧没有可见的目标网格：" + key);
            var mesh = new Mesh();
            try
            {
                target.BakeMesh(mesh);
                mesh.RecalculateBounds();
                var t = target.transform;
                var center = t.TransformPoint(mesh.bounds.center);
                var radius = Vector3.Scale(mesh.bounds.extents, t.lossyScale).magnitude;
                var normal = Vector3.zero;
                foreach (var n in mesh.normals) normal += n;
                var front = normal.sqrMagnitude > 1e-6f ? t.TransformDirection(normal.normalized) : -_camera.transform.forward;
                var distance = Mathf.Max(radius + _camera.nearClipPlane, radius * 2f / Mathf.Sin(_camera.fieldOfView * .5f * Mathf.Deg2Rad));
                _camera.transform.SetPositionAndRotation(center + front * distance, Quaternion.LookRotation(-front));
            }
            finally { UnityEngine.Object.Destroy(mesh); }
        }

        private async Task CaptureOptions(AvatarCharacterPackage package, OptionShot[] variants, string folder)
        {
            var defaults = new AvatarOptionChange { packageId = package.id, options = package.options };
            for (int i = 0; i < variants.Length; i++)
            {
                var shot = variants[i];
                if (shot.frame < 1 || shot.frame > Rate * 30) throw new InvalidDataException("选项预览帧无效。");
                var detail = shot.view == "detail" ? shot.key : null;
                View(detail != null ? "fullbody" : shot.view);
                if (!string.IsNullOrEmpty(shot.motion) &&
                    _facade.RequestAction(shot.motion).Outcome != AvatarActionRequestOutcome.Started)
                    throw new InvalidDataException("选项预览动作未启动。");
                for (int frame = 0; frame < shot.frame; frame++) await Awaitable.NextFrameAsync(_token);
                var prefix = Path.Combine(folder, "option-" + i);
                Still(prefix + "-before.png", detail: detail);
                _facade.UpdateOptions(new AvatarOptionChange { packageId = package.id, options = shot.values });
                await Awaitable.NextFrameAsync(_token);
                Still(prefix + "-after.png", detail: detail);
                _facade.UpdateOptions(defaults);
                await Awaitable.NextFrameAsync(_token);
                Still(prefix + "-reset.png", detail: detail);
                if (!string.IsNullOrEmpty(shot.motion)) _facade.CancelAction();
                await Awaitable.NextFrameAsync(_token);
            }
        }

        // Compare the live instance with the source plan, not with the prefab's
        // own flags. A successful load alone cannot detect an obscured portrait.
        private static void CheckStandby(Item item)
        {
            if (item.standby == null || item.standby.Length == 0) return;
            var avatar = UnityEngine.Object.FindAnyObjectByType<OriginalAvatarBinding>();
            foreach (var expected in item.standby)
            {
                var node = avatar ? avatar.skeleton.Find(expected.path) : null;
                if (!node || !node.TryGetComponent<SkinnedMeshRenderer>(out var target) || target.enabled != expected.initial)
                    throw new InvalidDataException($"待机显隐不符合计划：{expected.path}，预期 enabled={expected.initial}");
            }
        }

        private async Task Capture(Plan plan, Item item, string folder)
        {
            if (plan.portraits || plan.shots)
            {
                View("desktop");
                for (int frame = 1; frame <= (plan.shots ? 42 : 24); frame++)
                {
                    await Awaitable.NextFrameAsync(_token);
                    if (frame == 24) CheckStandby(item);
                    if (plan.portraits && frame == 24) _rig.CapturePackageImages(Path.Combine(folder, "portrait.png"));
                }
            }
            if (plan.shots)
            {
                Still(Path.Combine(folder, "desktop.png"), transparent: true);
                View("closeup");
                await Awaitable.NextFrameAsync(_token);
                Still(Path.Combine(folder, "face.png"));
            }
            if (!(plan.shots || plan.scan)) return;
            View("fullbody");
            await Awaitable.NextFrameAsync(_token);
            CheckStandby(item);
            if (plan.shots) Still(Path.Combine(folder, "body.png"));
            for (int i = 0; i < item.motions.Length; i++)
            {
                var motion = item.motions[i];
                if (motion.count < 1 || motion.count > Rate * 30 ||
                    plan.shots && (motion.still < 1 || motion.still > motion.count))
                    throw new InvalidDataException("动作帧区间无效。");
                var result = _facade.RequestAction(motion.id);
                if (result.Outcome != AvatarActionRequestOutcome.Started)
                    throw new InvalidDataException($"预览动作 {i} 未启动 {result.Error ?? result.Outcome.ToString()}");
                var prefix = Path.Combine(folder, i.ToString());
                _scan?.Reset();
                for (int frame = 1; frame <= motion.count; frame++)
                {
                    await Awaitable.NextFrameAsync(_token);
                    if (plan.scan)
                    {
                        _rig.AdvancePresentation(0f);
                        AvatarSpeechCapture.RenderCamera(_camera, Width, Height, true, _scanImage);
                        _scan.Push(_scanImage);
                    }
                    if (plan.shots && frame == motion.still) Still(prefix + ".png");
                }
                if (plan.scan)
                    File.WriteAllText(prefix + ".json", JsonUtility.ToJson(_scan.Finish(_scanImage, prefix)));
                Debug.Log($"KATARUNE_BATCH_ACTION index={i} frames={motion.count}");
                _facade.CancelAction();
                await Awaitable.NextFrameAsync(_token);
                CheckStandby(item);
            }
        }
    }
}
#endif
