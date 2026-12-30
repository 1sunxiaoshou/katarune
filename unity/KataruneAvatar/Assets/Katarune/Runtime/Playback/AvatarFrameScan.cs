#if KATARUNE_OFFLINE_CAPTURE || UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;

namespace Katarune.Avatar
{
    // Rank frames for inspection. A large intended transition is not a failure.
    // Only the two peak triplets and a three-frame history are retained.
    internal sealed class AvatarFrameScan
    {
        [Serializable]
        internal sealed class Peak
        {
            public int frame, changed, files;
            private readonly Color32[][] _images = new Color32[3][];
            internal void Store(int index, Color32[] pixels)
            {
                _images[index] ??= new Color32[pixels.Length];
                Array.Copy(pixels, _images[index], pixels.Length);
                files = index + 1;
            }
            internal void Save(Texture2D texture, string prefix)
            {
                for (int i = 0; i < files; i++)
                {
                    texture.SetPixels32(_images[i]);
                    File.WriteAllBytes(prefix + i + ".png", texture.EncodeToPNG());
                }
            }
        }

        [Serializable]
        internal sealed class Result
        {
            public int count;
            public Peak delta = new(), reversal = new();
        }

        private Color32[] _current, _last, _older;
        private readonly Result _result = new();

        internal AvatarFrameScan(int pixels)
        {
            _current = new Color32[pixels];
            _last = new Color32[pixels];
            _older = new Color32[pixels];
        }

        // Compare the same RGB values used by the PNG path, excluding alpha.
        private static bool Changed(Color32 a, Color32 b, int threshold) =>
            Math.Abs(a.r - b.r) > threshold || Math.Abs(a.g - b.g) > threshold || Math.Abs(a.b - b.b) > threshold;

        internal void Push(Texture2D texture)
        {
            if (texture.format != TextureFormat.RGBA32 || texture.width * texture.height != _current.Length)
                throw new InvalidDataException("逐帧复查的图像格式不一致。");
            texture.GetRawTextureData<Color32>().CopyTo(_current);
            var frame = ++_result.count;
            if (frame > 1)
            {
                int delta = 0, reversal = 0;
                for (int i = 0; i < _current.Length; i++)
                {
                    if (!Changed(_current[i], _last[i], 90)) continue;
                    delta++;
                    // The middle frame of A -> B -> A is a potential flash.
                    if (frame > 2 && !Changed(_current[i], _older[i], 27) && Changed(_last[i], _older[i], 90))
                        reversal++;
                }
                var d = _result.delta;
                if (frame == 2 || delta > d.changed)
                {
                    d.frame = frame;
                    d.changed = delta;
                    d.Store(0, _last);
                    d.Store(1, _current);
                }
                else if (frame == d.frame + 1) d.Store(2, _current);

                var r = _result.reversal;
                if (frame == 3 || reversal > r.changed)
                {
                    r.frame = frame - 1;
                    r.changed = reversal;
                    r.Store(0, _older);
                    r.Store(1, _last);
                    r.Store(2, _current);
                }
            }
            (_older, _last, _current) = (_last, _current, _older);
        }

        internal Result Finish(Texture2D texture, string prefix)
        {
            if (_result.count < 3) throw new InvalidDataException("逐帧复查缺少完整帧。");
            _result.delta.Save(texture, prefix + "-delta-");
            _result.reversal.Save(texture, prefix + "-reversal-");
            return _result;
        }

        internal void Reset()
        {
            _result.count = 0;
            _result.delta.changed = _result.reversal.changed = 0;
        }

        internal Result Metrics => _result;
    }
}
#endif
