using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UniHumanoid;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Katarune.Avatar
{
    // Developer-built Windows packages only. Public character imports remain VRM.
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
                var loading = Bundle.LoadAssetAsync<GameObject>("character");
                await Awaitable.FromAsyncOperation(loading);
                if (loading.asset is not GameObject prefab || prefab.activeSelf ||
                    !prefab.TryGetComponent<Humanoid>(out _) ||
                    prefab.GetComponentsInChildren<Component>(true).Any(component =>
                        component is not (Transform or SkinnedMeshRenderer or MeshFilter or MeshRenderer or Humanoid or PrefabSpringProfile or PrefabLocomotion)))
                    throw new InvalidDataException("人物 Prefab 必须停用且只包含骨骼、网格、Humanoid 映射、移动和摆动配置。");
                if (prefab.TryGetComponent<PrefabLocomotion>(out var movement)) PrefabLocomotion.For(movement.form);
                return prefab;
            }
        }

        private static readonly Dictionary<string,Entry> Entries = new(StringComparer.OrdinalIgnoreCase);
        private GameObject _root;
        private Entry _entry;
        private PrefabPoseDriver _driver;
        public Transform RootTransform => _root.transform;
        public IAvatarDriver Driver => _driver;
        public IAvatarVisualInstance Visual => _driver;
        public IAvatarMotionInstance Motion { get; private set; }
        public Bounds Bounds { get; private set; }
        public Vector3 PortraitTarget { get; private set; }
        public string Path { get; private set; }
        public string Name => _root.name;
        public AvatarCapabilitySet Capabilities { get; private set; }

        internal static async Task<AvatarLoadCandidate> LoadAsync(AvatarCharacterPackage package,
            AvatarPresentationSettings settings, CancellationToken token)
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
                var root = model._root = Object.Instantiate(prefab);
                root.name = prefab.name;
                UniVrmAvatarLoader.SetLayerRecursively(root, LayerMask.NameToLayer("Ignore Raycast"));
                var human = root.GetComponent<Humanoid>();
                if (human.Hips == null || human.Head == null || human.LeftFoot == null || human.RightFoot == null)
                    throw new InvalidDataException("人物骨架缺少必要节点。");
                var height = package.body?.height ?? 0f;
                if (height < .4f || height > 2.5f || !float.IsFinite(height))
                    throw new InvalidDataException("原生人物包需要有效的身高。");
                model.Bounds = new Bounds(Vector3.up * (height * .5f - package.body.standingRootY),
                    new Vector3(.55f * height,height,.4f * height));
                model.PortraitTarget = human.Head.position;
                root.AddComponent<Animator>();
                model._driver = root.AddComponent<PrefabPoseDriver>();
                model._driver.Initialize(human, settings.SoftOutlineEnabled);
                model.Motion = model._driver.Motion = await PackageMotionInstance.PrepareRigAsync(model._driver.Rig, package, token);
                token.ThrowIfCancellationRequested();
                model.Capabilities = UniVrmAvatarLoader.ReadCapabilities(model.Driver, model.Motion);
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
            Motion?.Dispose();
            if (_driver) _driver.Dispose();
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
