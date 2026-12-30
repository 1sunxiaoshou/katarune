using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UniHumanoid;
using UniVRM10;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Katarune.Avatar
{
    internal sealed class NativePrefabModel : IAvatarPreparedModel
    {
        private sealed class Entry
        {
            internal AssetBundle Bundle;
            internal int References;
            internal Task<GameObject> Loading;
            internal async Task<GameObject> Load(string path)
            {
                var request = AssetBundle.LoadFromFileAsync(path);
                await Awaitable.FromAsyncOperation(request);
                Bundle = request.assetBundle;
                if (!Bundle || Bundle.isStreamedSceneAssetBundle)
                    throw new InvalidDataException("无法加载 Prefab 人物包。");
                var loading = Bundle.LoadAssetAsync<GameObject>(CharacterPrefab.Address);
                await Awaitable.FromAsyncOperation(loading);
                var prefab = loading.asset as GameObject;
                CharacterPrefab.Validate(prefab);
                return prefab;
            }
        }

        private static readonly Dictionary<string,Entry> Entries = new(StringComparer.OrdinalIgnoreCase);
        private GameObject _root;
        private Entry _entry;
        private PrefabPoseDriver _pose;
        private Vrm10Instance _vrm;
        public Transform RootTransform => _root.transform;
        public IAvatarDriver Driver { get; private set; }
        public IAvatarVisualInstance Visual { get; private set; }
        public IAvatarMotionInstance Motion { get; private set; }
        public Bounds Bounds { get; private set; }
        public Vector3 PortraitTarget { get; private set; }
        public string Path { get; private set; }
        public string Name => _root.name;
        public AvatarCapabilitySet Capabilities { get; private set; }

        internal static async Task<AvatarLoadCandidate> LoadAsync(AvatarCharacterPackage package,
            AvatarVisualController visuals, AvatarPresentationSettings settings, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var path = System.IO.Path.GetFullPath(package.model);
            if (!Entries.TryGetValue(path, out var entry))
            {
                entry = new Entry();
                Entries.Add(path, entry);
                entry.Loading = entry.Load(path);
            }
            entry.References++;
            var model = new NativePrefabModel { Path = path, _entry = entry };
            try
            {
                var prefab = await entry.Loading;
                token.ThrowIfCancellationRequested();
                // Validated templates are inactive. Let the operation finish before
                // releasing its bundle, even if the handoff was cancelled.
                var cloning = Object.InstantiateAsync(prefab);
                await Awaitable.FromAsyncOperation(cloning);
                var root = model._root = cloning.Result[0];
                token.ThrowIfCancellationRequested();
                root.name = prefab.name;
                AvatarModelGeometry.SetLayerRecursively(root, LayerMask.NameToLayer("Ignore Raycast"));
                var human = root.GetComponent<Humanoid>();
                package.Validate();
                if (root.TryGetComponent<PrefabEffects>(out var effects))
                {
                    effects.ApplyOptions(package.options);
                    // Apply the display state while the clone is still inactive.
                    effects.ApplyVisibility();
                }
                else if (package.options is { Length: > 0 }) throw new InvalidDataException("模型没有声明形象选项。");
                var height = package.body?.height ?? 0f;
                if (height < .4f || height > 2.5f || !float.IsFinite(height))
                    throw new InvalidDataException("原生人物包需要有效的身高。");
                model.Bounds = new Bounds(Vector3.up * (height * .5f - package.body.standingRootY),
                    new Vector3(.55f * height,height,.4f * height));
                model.PortraitTarget = human.Head.position;
                model._vrm = root.GetComponent<Vrm10Instance>();
                var original = root.GetComponent<OriginalAvatarBinding>();
                if (!model._vrm && !original) root.AddComponent<Animator>();
                await Awaitable.NextFrameAsync(token);
                model._pose = root.AddComponent<PrefabPoseDriver>();
                model._pose.Initialize(human, settings.SoftOutlineEnabled, package);
                model.Driver = model._pose;
                model.Visual = model._pose;
                if (model._vrm)
                {
                    await Awaitable.NextFrameAsync(token);
                    model.Bounds = AvatarModelGeometry.MeasureBounds(root);
                    model.PortraitTarget = AvatarModelGeometry.MeasurePortraitTarget(root.transform, model.Bounds);
                    model._vrm.UpdateType = Vrm10Instance.UpdateTypes.LateUpdate;
                    // UniVRM resolves active renderers and clones instance materials.
                    // Do this synchronously, before yielding or showing the candidate.
                    root.SetActive(true);
                    model.Driver = new UniVrmAvatarDriver(model._vrm, model._pose.Rig, package);
                    model.Visual = visuals.Prepare(root, settings);
                    root.SetActive(false);
                }
                await Awaitable.NextFrameAsync(token);
                var motion = await PackageMotionInstance.PrepareRigAsync(model._pose.Rig, package, token, original: original);
                if (root.TryGetComponent<PrefabAccessoryMotion>(out var accessories))
                    motion.MatchStandbyPeriod(accessories.standby.parts[0]);
                model.Motion = model._pose.Motion = motion;
                if (model.Driver is UniVrmAvatarDriver vrmDriver) vrmDriver.AttachMotion(motion);
                token.ThrowIfCancellationRequested();
                model.Capabilities = AvatarModelLoader.ReadCapabilities(model.Driver, model.Motion, package);
                return new AvatarLoadCandidate(model);
            }
            catch { model.Dispose(); throw; }
        }

        public void Show() => _root.SetActive(true);
        public void Hide() => _root.SetActive(false);
        public void Dispose()
        {
            if (_entry == null) return;
            if (_root) Hide();
            if (!ReferenceEquals(Driver, _pose)) Driver?.Dispose();
            if (!ReferenceEquals(Visual, _pose)) Visual?.Dispose();
            Motion?.Dispose();
            if (_pose) _pose.Dispose();
            if (_vrm) _vrm.DisposeRuntime();
            if (_root) Object.Destroy(_root);
            if (--_entry.References == 0)
            {
                Entries.Remove(Path);
                if (_entry.Bundle) _entry.Bundle.Unload(true);
            }
            _entry = null;
        }
    }
}
