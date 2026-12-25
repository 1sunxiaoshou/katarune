using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Katarune.Avatar
{
    // Candidate loads and the currently displayed model can share the same bundle.
    // Key by content because imported resources have opaque, extensionless paths.
    internal sealed class NativeMotionClipLease : IDisposable
    {
        private sealed class Entry
        {
            internal int References;
            internal readonly HashSet<string> Keys = new(StringComparer.OrdinalIgnoreCase);
            internal Task Loading;
            internal AssetBundle Bundle;
            internal AnimationClip Clip, Mirror;
            internal bool FootIK;
            internal AvatarSourceTracks Tracks;
        }
        // Verified bundles use their import digest. Standalone descriptors without
        // metadata also remember the path until the last owner releases the clip.
        private static readonly Dictionary<string, Entry> Entries = new(StringComparer.OrdinalIgnoreCase);
        private Entry _entry;
        public AnimationClip Clip => _entry.Clip;
        internal AnimationClip Mirror => _entry.Mirror;
        public AvatarSourceTracks Tracks => _entry.Tracks;
        public bool FootIK => _entry.FootIK;
        private NativeMotionClipLease(Entry entry) { _entry = entry; }

        internal static bool IsResident(string path) => Entries.ContainsKey(path);

        private static bool IsDigest(string value)
        {
            if (value.Length != 64) return false;
            foreach (var c in value) if (!Uri.IsHexDigit(c)) return false;
            return true;
        }

        public static async Task<NativeMotionClipLease> LoadAsync(string path, CancellationToken token, string sha256 = null)
        {
            token.ThrowIfCancellationRequested();
            byte[] bytes = null;
            var unindexed = string.IsNullOrEmpty(sha256);
            if (!unindexed && !IsDigest(sha256))
                throw new InvalidDataException("原生动画摘要无效。");

            if (unindexed && !Entries.ContainsKey(path))
            {
                (bytes, sha256) = await Task.Run(() => {
                    var data = ReadBundle(path);
                    using var sha = SHA256.Create();
                    return (data, BitConverter.ToString(sha.ComputeHash(data)).Replace("-", ""));
                }, token);
                token.ThrowIfCancellationRequested();
            }
            var key = string.IsNullOrEmpty(sha256) ? path : sha256;
            if (!Entries.TryGetValue(key, out var entry))
            {
                entry = new Entry();
                Entries.Add(key, entry);
                entry.Keys.Add(key);
                entry.Loading = LoadBundle(entry, path, bytes);
            }
            if (unindexed && entry.Keys.Add(path)) Entries.Add(path, entry);
            entry.References++;
            var lease = new NativeMotionClipLease(entry);
            try
            {
                await entry.Loading;
                token.ThrowIfCancellationRequested();
                return lease;
            }
            catch { lease.Dispose(); throw; }
        }

        private static byte[] ReadBundle(string path)
        {
            using var stream = File.OpenRead(path);
            if (stream.Length < 8 || stream.Length > 128 * 1024 * 1024) throw new InvalidDataException("原生动画大小无效。");
            using var reader = new BinaryReader(stream);
            var bytes = reader.ReadBytes((int)stream.Length);
            if (bytes.Length != stream.Length) throw new EndOfStreamException();
            return bytes;
        }

        private static async Task LoadBundle(Entry entry, string path, byte[] bytes)
        {
            // A pending read belongs to all borrowers, even if its initiator cancels.
            bytes ??= await Task.Run(() => ReadBundle(path));
            var request = AssetBundle.LoadFromMemoryAsync(bytes);
            await Awaitable.FromAsyncOperation(request);
            entry.Bundle = request.assetBundle;
            if (entry.Bundle == null || entry.Bundle.isStreamedSceneAssetBundle) throw new InvalidDataException("无法加载原生动画包。");
            var loading = entry.Bundle.LoadAssetAsync<AvatarMotionLibrary>(AvatarMotionPacks.LibraryAssetName);
            await Awaitable.FromAsyncOperation(loading);
            var library = loading.asset as AvatarMotionLibrary;
            entry.Clip = AvatarMotionPacks.ValidatePackageClip(library);
            entry.FootIK = library.ApplyFootIK;
            if (entry.Bundle.Contains(AvatarMotionPacks.MirrorAssetName))
            {
                var mirrored = entry.Bundle.LoadAssetAsync<AnimationClip>(AvatarMotionPacks.MirrorAssetName);
                await Awaitable.FromAsyncOperation(mirrored);
                entry.Mirror = mirrored.asset as AnimationClip;
                AvatarMotionPacks.ValidateMirror(entry.Clip, entry.Mirror);
            }
            if (entry.Bundle.Contains(AvatarSourceTracks.Address))
            {
                var source = entry.Bundle.LoadAssetAsync<AvatarSourceTracks>(AvatarSourceTracks.Address);
                await Awaitable.FromAsyncOperation(source);
                entry.Tracks = source.asset as AvatarSourceTracks;
                if (!entry.Tracks) throw new InvalidDataException("原始动画资源无效。");
                entry.Tracks.Validate(entry.Clip.length);
            }
        }

        public void Dispose()
        {
            if (_entry == null) return;
            var entry = _entry; _entry = null;
            if (--entry.References != 0) return;
            foreach (var key in entry.Keys) Entries.Remove(key);
            if (entry.Bundle != null) entry.Bundle.Unload(true);
        }
    }
}
