using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UniGLTF;
using UniVRM10;
using UnityEngine;

namespace Katarune.Avatar
{
    internal sealed class AvatarModelLoader : IAvatarModelLoader
    {
        private readonly AvatarVisualController _visuals;
        private readonly AvatarMotionController _motions;

        public AvatarModelLoader(AvatarVisualController visuals, AvatarMotionController motions)
        {
            _visuals = visuals ?? throw new ArgumentNullException(nameof(visuals));
            _motions = motions ?? throw new ArgumentNullException(nameof(motions));
        }

        public Task<AvatarLoadCandidate> LoadPackageAsync(AvatarCharacterPackage package, AvatarPresentationSettings presentation, CancellationToken token)
            => package.prefab || package.model?.EndsWith(".prefab.bundle", StringComparison.OrdinalIgnoreCase) == true
                ? NativePrefabModel.LoadAsync(package, _visuals, presentation, token)
                : PrepareAsync(package.model, presentation, token, package);

        public Task<AvatarLoadCandidate> LoadAsync(string path, AvatarPresentationSettings presentation, CancellationToken token)
            => PrepareAsync(path, presentation, token, null);

        private async Task<AvatarLoadCandidate> PrepareAsync(
            string path,
            AvatarPresentationSettings presentation,
            CancellationToken cancellationToken, AvatarCharacterPackage package)
        {
            var fullPath = package != null ? Path.GetFullPath(path) : ResolveModelPath(path);
            Vrm10Instance loaded = null;
            IAvatarDriver driver = null;
            AvatarVisualInstance visual = null;
            IAvatarMotionInstance motion = null;
            try
            {
                var bytes = await Task.Run(() => File.ReadAllBytes(fullPath), cancellationToken);
                using (var data = await Task.Run(() => new GlbLowLevelParser(fullPath, bytes).Parse(), cancellationToken))
                {
                    VrmaSource.ValidateSelfContained(data);
                    if (!UniGLTF.Extensions.VRMC_vrm.GltfDeserializer.TryGet(data.GLTF.extensions, out _))
                        throw new InvalidOperationException("当前仅支持 VRM 1.0。请先将 VRM 0.x 模型离线转换为 VRM 1.0，再重新连接桌宠。");
                    loaded = await Vrm10.LoadGltfDataAsync(
                        data,
                        canLoadVrm0X: false,
                        showMeshes: false,
                        awaitCaller: new RuntimeOnlyAwaitCaller(),
                        textureDeserializer: Application.isBatchMode ? null : new AvatarTextureDeserializer(cancellationToken),
                        // The Player can load before URP creates its first pipeline instance.
                        // Auto-detection would select Built-in shaders at that point.
                        materialGenerator: new UrpVrm10MaterialDescriptorGenerator(),
                        ct: cancellationToken);
                }
                if (loaded == null) throw new InvalidOperationException("UniVRM returned no avatar instance.");

                var runtimeInstance = loaded.GetComponent<RuntimeGltfInstance>();
                if (runtimeInstance == null)
                {
                    throw new InvalidOperationException("The loaded avatar has no RuntimeGltfInstance.");
                }

                // Geometry belongs to the imported model, not the last validation sample.
                // Freeze automatic VRM updates while asynchronous animation preparation
                // writes temporary control-rig poses and awaits additional resources.
                var updateType = loaded.UpdateType;
                loaded.UpdateType = Vrm10Instance.UpdateTypes.None;
                await Awaitable.NextFrameAsync(cancellationToken);
                var bounds = AvatarModelGeometry.MeasureBounds(loaded.gameObject);
                var portraitTarget = AvatarModelGeometry.MeasurePortraitTarget(loaded.transform, bounds);
                runtimeInstance.EnableUpdateWhenOffscreen();
                driver = new UniVrmAvatarDriver(loaded, declaration: package);
                var rigBinding = CreateRigBinding(loaded);
                await Awaitable.NextFrameAsync(cancellationToken);
                motion = package == null && _motions.HasInstalledLibrary
                    ? _motions.Prepare(rigBinding)
                    : await PackageMotionInstance.PrepareAsync(loaded, package ?? new AvatarCharacterPackage { descriptorVersion = 1, id = "builtin:default" }, bytes, cancellationToken);
                ((UniVrmAvatarDriver)driver).AttachMotion(motion as PackageMotionInstance);
                await Awaitable.NextFrameAsync(cancellationToken);
                visual = _visuals.Prepare(loaded.gameObject, presentation);
                var capabilities = ReadCapabilities(driver, motion, package);
                loaded.name = Path.GetFileNameWithoutExtension(fullPath);
                AvatarModelGeometry.SetLayerRecursively(loaded.gameObject, LayerMask.NameToLayer("Ignore Raycast"));
                loaded.gameObject.SetActive(false);
                loaded.UpdateType = updateType;

                var model = new AvatarActiveModel(
                    loaded,
                    runtimeInstance,
                    driver,
                    visual,
                    motion,
                    bounds,
                    portraitTarget,
                    fullPath,
                    Path.GetFileNameWithoutExtension(fullPath),
                    capabilities);
                loaded = null;
                driver = null;
                visual = null;
                motion = null;
                return new AvatarLoadCandidate(model);
            }
            finally
            {
                driver?.Dispose();
                visual?.Dispose();
                motion?.Dispose();
                if (loaded != null) UnityEngine.Object.Destroy(loaded.gameObject);
            }
        }

        private static string ResolveModelPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("A VRM model path is required.", nameof(path));
            }

            var fullPath = Path.GetFullPath(path.Trim().Trim('"'));
            if (!File.Exists(fullPath)) throw new FileNotFoundException("The VRM model was not found.", fullPath);
            if (!string.Equals(Path.GetExtension(fullPath), ".vrm", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("The selected model must use the .vrm extension.", nameof(path));
            }
            return fullPath;
        }

        internal static AvatarCapabilitySet ReadCapabilities(
            IAvatarDriver driver,
            IAvatarMotionInstance motion, AvatarCapabilityDeclaration declaration = null)
        {
            declaration?.ValidateActions((motion as IAvatarMotionCatalog)?.AvailableActions);
            var affects = AvatarAffectCapabilities.None;
            foreach (AvatarAffectPreset preset in Enum.GetValues(typeof(AvatarAffectPreset)))
            {
                if (driver.SupportsAffect(preset)) affects |= (AvatarAffectCapabilities)(1 << (int)preset);
            }
            return new AvatarCapabilitySet(
                affects,
                motion?.Actions ?? AvatarActionCapabilities.None, declaration);
        }

        private static ICharacterRigBinding CreateRigBinding(Vrm10Instance loaded)
        {
            var animator = loaded.Runtime?.ControlRig?.ControlRigAnimator;
            if (animator == null)
            {
                throw new InvalidOperationException("The VRM control rig has no Animator.");
            }

            return new HumanoidCharacterRigBinding(
                animator,
                CharacterRigCapabilities.HumanoidBody);
        }
    }

    internal sealed class AvatarActiveModel : IAvatarPreparedModel
    {
        private bool _disposed;

        public AvatarActiveModel(
            Vrm10Instance instance,
            RuntimeGltfInstance runtimeInstance,
            IAvatarDriver driver,
            AvatarVisualInstance visual,
            IAvatarMotionInstance motion,
            Bounds bounds,
            Vector3 portraitTarget,
            string path,
            string name,
            AvatarCapabilitySet capabilities)
        {
            Instance = instance ?? throw new ArgumentNullException(nameof(instance));
            RuntimeInstance = runtimeInstance ?? throw new ArgumentNullException(nameof(runtimeInstance));
            Driver = driver ?? throw new ArgumentNullException(nameof(driver));
            Visual = visual ?? throw new ArgumentNullException(nameof(visual));
            Motion = motion;
            Bounds = bounds;
            PortraitTarget = portraitTarget;
            Path = path;
            Name = name;
            Capabilities = capabilities;
        }

        public Vrm10Instance Instance { get; }
        public RuntimeGltfInstance RuntimeInstance { get; }
        public Transform RootTransform => Instance.transform;
        public IAvatarDriver Driver { get; }
        public IAvatarVisualInstance Visual { get; }
        public IAvatarMotionInstance Motion { get; }
        public Bounds Bounds { get; }
        public Vector3 PortraitTarget { get; }
        public string Path { get; }
        public string Name { get; }
        public AvatarCapabilitySet Capabilities { get; }

        public void Show()
        {
            Instance.gameObject.SetActive(true);
            RuntimeInstance.ShowMeshes();
        }

        public void Hide()
        {
            if (Instance != null) Instance.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Driver.Dispose();
            Visual.Dispose();
            Motion?.Dispose();
            if (Instance != null) UnityEngine.Object.Destroy(Instance.gameObject);
        }
    }
}
