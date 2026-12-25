using System.IO;
using UniGLTF;
using UniVRM10;

namespace Katarune.Avatar
{
    public static class LegacyVrmConverter
    {
        public static void Convert(string source, string destination)
        {
            using var original = new GlbLowLevelParser(string.Empty, File.ReadAllBytes(source)).Parse();
            using var converted = Vrm10Data.Migrate(original, out var vrm, out _);
            if (converted == null || vrm == null)
                throw new InvalidDataException("无法将此 VRM 0.x 模型转换为 VRM 1.0。");

            var bytes = Glb.Create(converted.Chunks[0].Bytes, converted.Chunks[1].Bytes).ToBytes();
            using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write);
            output.Write(bytes, 0, bytes.Length);
        }
    }
}
