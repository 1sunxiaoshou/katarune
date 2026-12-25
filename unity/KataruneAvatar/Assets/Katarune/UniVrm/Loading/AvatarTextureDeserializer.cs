using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UniGLTF;
using UnityEngine;
using UnityEngine.Networking;

namespace Katarune.Avatar
{
    // Embedded PNG/JPEG data normally enters Unity through synchronous LoadImage.
    // A local file URI lets DownloadHandlerTexture decode it on a worker thread.
    internal sealed class AvatarTextureDeserializer : ITextureDeserializer
    {
        private readonly CancellationToken _token;
        private readonly UnityTextureDeserializer _other = new(ImportedTexturesAccessibility.Auto);

        internal AvatarTextureDeserializer(CancellationToken token) => _token = token;

        public async Task<Texture2D> LoadTextureAsync(DeserializingTextureInfo info, IAwaitCaller caller)
        {
            _token.ThrowIfCancellationRequested();
            if (info.ImageData == null || info.DataMimeType is not ("image/png" or "image/jpeg"))
                return await _other.LoadTextureAsync(info, caller);

            var path = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N") + ".image");
            try
            {
                await File.WriteAllBytesAsync(path, info.ImageData, _token);
                _token.ThrowIfCancellationRequested();
                var settings = DownloadedTextureParams.Default;
                settings.mipmapChain = info.UseMipmap;
                settings.linearColorSpace = info.ColorSpace == UniGLTF.ColorSpace.Linear;
                settings.readable = !ImportedTexturesAccessibility.Auto.ToMarkNonReadable();
                using var request = UnityWebRequestTexture.GetTexture(new Uri(path), settings);
                await Awaitable.FromAsyncOperation(request.SendWebRequest());
                if (request.result != UnityWebRequest.Result.Success)
                    throw new InvalidDataException("角色贴图解码失败。");
                var texture = DownloadHandlerTexture.GetContent(request);
                texture.wrapModeU = info.WrapModeU;
                texture.wrapModeV = info.WrapModeV;
                texture.filterMode = info.FilterMode;
                return texture;
            }
            finally { File.Delete(path); }
        }
    }
}
