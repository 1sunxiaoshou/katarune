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
    internal interface IPackageMotionSource : IDisposable
    {
        float Duration { get; }
        void Sample(float time, Vrm10RuntimeControlRig target, AvatarVrmAnimationTracks tracks = null);
    }

    // A clip source is local to one target rig. NativeMotionClipLease shares
    // the immutable clip across rigs until the final user releases it.
    internal sealed class PackageMotionSources : IDisposable
    {
        private readonly Dictionary<(string path, string key), IPackageMotionSource> _files = new();
        private readonly Vrm10RuntimeControlRig _target;
        private readonly OriginalAvatarBinding _original;
        private readonly OriginalVrmaTarget _vrmaTarget;
        private bool _disposed;
        internal NativePackageMotionSampler Sampler { get; private set; }
        internal IEnumerable<IPackageMotionSource> Loaded => _files.Values;

        internal PackageMotionSources(Vrm10RuntimeControlRig target, OriginalAvatarBinding original)
        {
            _target = target;
            _original = original;
            if (original) _vrmaTarget = new OriginalVrmaTarget(original);
        }

        internal NativePackageMotionSampler RequireSampler()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(PackageMotionSources));
            return Sampler ??= new NativePackageMotionSampler(_target, _original);
        }

        internal async Task<IPackageMotionSource> ReadAsync(string path, string key, CancellationToken token, string sha256 = null)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(path)) throw new InvalidDataException("动作片段缺少资源。");
            var cacheKey = (path, key ?? "");
            if (_files.TryGetValue(cacheKey, out var shared)) return shared;
            var native = !string.IsNullOrEmpty(sha256) || NativeMotionClipLease.IsResident(path) ||
                (!VrmaSource.IsResident(path) && await Task.Run(() => IsNativeBundle(path), token));
            IPackageMotionSource source;
            if (native)
            {
                // The sampler reconstructs the saved rest pose, independent of
                // earlier additive-reference samples during package preparation.
                token.ThrowIfCancellationRequested();
                if (_disposed) throw new ObjectDisposedException(nameof(PackageMotionSources));
                var sampler = RequireSampler();
                var lease = await NativeMotionClipLease.LoadAsync(path, token, sha256);
                try
                {
                    token.ThrowIfCancellationRequested();
                    if (_disposed) throw new ObjectDisposedException(nameof(PackageMotionSources));
                    source = sampler.Create(lease, key);
                }
                catch { lease.Dispose(); throw; }
            }
            else
            {
                source = await VrmaSource.LoadAsync(path, token, _vrmaTarget);
            }
            if (_disposed || token.IsCancellationRequested)
            {
                source.Dispose();
                token.ThrowIfCancellationRequested();
                throw new ObjectDisposedException(nameof(PackageMotionSources));
            }
            _files.Add(cacheKey, source); return source;
        }

        private static bool IsNativeBundle(string path)
        {
            using var file = File.OpenRead(path);
            if (file.Length < 8 || file.Length > 128 * 1024 * 1024) throw new InvalidDataException("动画文件大小无效。");
            using var reader = new BinaryReader(file);
            var header = reader.ReadBytes(8);
            if (System.Text.Encoding.ASCII.GetString(header) == "UnityFS\0") return true;
            if (BitConverter.ToUInt32(header, 0) == 0x46546c67) return false;
            throw new InvalidDataException("动作需要 VRMA 或原生 .bundle；请先用 Unity 将 .anim 打包。");
        }

        internal void ReleaseUnused(IEnumerable<AvatarPackageAction> actions)
        {
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var action in actions)
            {
                var p = action.playback;
                used.Add(p.motion); used.Add(p.enter); used.Add(p.exit); used.Add(p.reference);
            }
            foreach (var entryKey in _files.Keys.Where(k => !used.Contains(k.path)).ToArray())
            {
                _files[entryKey].Dispose();
                _files.Remove(entryKey);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var source in _files.Values) source.Dispose();
            _files.Clear();
            Sampler?.Dispose();
        }
    }
}
