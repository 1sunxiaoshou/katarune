using System;
using UnityEngine;

namespace Katarune.Avatar
{
    // Explicit opt-in for the NativeToon study camera. No changes to the desktop camera.
    public sealed class NativeHighlightStudy : IDisposable
    {
        private static readonly int Hdr = Shader.PropertyToID("_KataruneStudyHDR");
        private readonly Material _post;

        public NativeHighlightStudy(Shader shader)
        {
            if (!shader || !shader.isSupported || shader.passCount != 4)
                throw new ArgumentException("NativeHighlight shader unavailable", nameof(shader));
            _post = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        // Source has a depth buffer and MSAA. Destination is single-sampled, straight alpha.
        public void Render(Camera camera, RenderTexture source, RenderTexture destination,
            bool hdr, float strength = 0.12f)
        {
            if (source == destination || source.width != destination.width ||
                source.height != destination.height || destination.antiAliasing != 1 ||
                (hdr && source.format != RenderTextureFormat.ARGBHalf))
                throw new ArgumentException("Invalid highlight study targets");

            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            var oldHdr = camera.allowHDR;
            var oldFlag = Shader.GetGlobalFloat(Hdr);
            var oldWrite = GL.sRGBWrite;
            RenderTexture a = null, b = null;
            try
            {
                camera.targetTexture = source;
                camera.allowHDR = hdr;
                Shader.SetGlobalFloat(Hdr, hdr ? 1 : 0);
                camera.Render();
                if (hdr)
                {
                    GL.sRGBWrite = false;
                    a = RenderTexture.GetTemporary(Math.Max(1, source.width / 2),
                        Math.Max(1, source.height / 2), 0, RenderTextureFormat.ARGBHalf);
                    b = RenderTexture.GetTemporary(a.descriptor);
                    a.filterMode = b.filterMode = FilterMode.Bilinear;
                    a.wrapMode = b.wrapMode = TextureWrapMode.Clamp;
                    Graphics.Blit(source, a, _post, 0);
                    _post.SetVector("_Axis", Vector2.right);
                    Graphics.Blit(a, b, _post, 1);
                    _post.SetVector("_Axis", Vector2.up);
                    Graphics.Blit(b, a, _post, 1);
                    _post.SetTexture("_BloomTex", a);
                    _post.SetFloat("_Strength", strength);
                }
                GL.sRGBWrite = destination.sRGB;
                Graphics.Blit(source, destination, _post, hdr ? 2 : 3);
            }
            finally
            {
                _post.SetTexture("_BloomTex", null);
                if (a) RenderTexture.ReleaseTemporary(a);
                if (b) RenderTexture.ReleaseTemporary(b);
                Shader.SetGlobalFloat(Hdr, oldFlag);
                camera.allowHDR = oldHdr;
                camera.targetTexture = oldTarget;
                RenderTexture.active = oldActive;
                GL.sRGBWrite = oldWrite;
            }
        }

        public void Dispose() => UnityEngine.Object.Destroy(_post);
    }
}
