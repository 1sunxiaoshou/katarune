using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Katarune.Avatar
{
    internal interface IAvatarModelLoader
    {
        Task<AvatarLoadCandidate> LoadAsync(
            string path,
            AvatarPresentationSettings presentation,
            CancellationToken cancellationToken);
        Task<AvatarLoadCandidate> LoadPackageAsync(AvatarCharacterPackage package, AvatarPresentationSettings presentation, CancellationToken cancellationToken);
    }

    internal interface IAvatarPreparedModel : IDisposable
    {
        Transform RootTransform { get; }
        IAvatarDriver Driver { get; }
        IAvatarVisualInstance Visual { get; }
        IAvatarMotionInstance Motion { get; }
        Bounds Bounds { get; }
        Vector3 PortraitTarget { get; }
        string Path { get; }
        string Name { get; }
        AvatarCapabilitySet Capabilities { get; }
        void Show();
        void Hide();
    }

    internal sealed class AvatarLoadCandidate : IDisposable
    {
        private IAvatarPreparedModel _model;

        public AvatarLoadCandidate(IAvatarPreparedModel model)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
        }

        public IAvatarPreparedModel Model => _model ?? throw new ObjectDisposedException(nameof(AvatarLoadCandidate));

        public IAvatarPreparedModel Take()
        {
            var model = Model;
            _model = null;
            return model;
        }

        public void Dispose()
        {
            _model?.Dispose();
            _model = null;
        }
    }
}
