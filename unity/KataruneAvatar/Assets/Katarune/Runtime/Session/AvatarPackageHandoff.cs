using System;
using System.Threading;
using System.Threading.Tasks;

namespace Katarune.Avatar
{
    // Owned on the Unity thread. The hidden candidate has exactly one owner
    // until Activate transfers its model into the runtime session.
    internal sealed class AvatarPackageHandoff : IDisposable
    {
        private readonly AvatarRuntimeFacade _runtime;
        private CancellationTokenSource _preparing;
        private AvatarLoadCandidate _candidate;
        private string _pending;
        private string _nextInstance;

        public string InstanceId { get; private set; } = Guid.NewGuid().ToString();
        public string Committed { get; private set; }

        public AvatarPackageHandoff(AvatarRuntimeFacade runtime) => _runtime = runtime;

        public async Task<(string instanceId, IAvatarPreparedModel model)> PrepareAsync(
            string id, AvatarCharacterPackage package, CancellationToken lifetime)
        {
            if (!Guid.TryParse(id, out _) || id == Committed) throw new ArgumentException("无效的角色选择。");
            if (_pending == id && _candidate != null) return (_nextInstance, _candidate.Model);
            Dispose();
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
            cancellation.CancelAfter(TimeSpan.FromSeconds(110));
            _pending = id;
            _preparing = cancellation;
            AvatarLoadCandidate prepared = null;
            try
            {
                prepared = await _runtime.StageAsync(package, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                if (!ReferenceEquals(_preparing, cancellation)) throw new OperationCanceledException();
                _nextInstance = Guid.NewGuid().ToString();
                _candidate = prepared;
                prepared = null;
                return (_nextInstance, _candidate.Model);
            }
            finally
            {
                prepared?.Dispose();
                if (ReferenceEquals(_preparing, cancellation))
                {
                    _preparing = null;
                    if (_candidate == null) _pending = null;
                }
            }
        }

        public void Cancel(string id)
        {
            if (_pending == id) Dispose();
        }

        public bool Commit(string id)
        {
            if (id == Committed && id != null) return false;
            if (_pending != id || _candidate == null) throw new InvalidOperationException("待切换的角色已失效。");
            _runtime.Activate(_candidate);
            Committed = id;
            InstanceId = _nextInstance;
            Dispose();
            return true;
        }

        public void Dispose()
        {
            var cancellation = _preparing;
            _preparing = null;
            _pending = null;
            cancellation?.Cancel();
            _candidate?.Dispose();
            _candidate = null;
        }
    }
}
