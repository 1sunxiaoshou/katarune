using System.IO;

namespace Katarune.Avatar
{
    public static class AvatarDefaultAssets
    {
        // Only Editor previews and baking resolve repository resources themselves.
        // The standalone Player receives a package descriptor or an explicit --vrm path.
        public static string EditorModelPath(string assetsPath) =>
            Path.GetFullPath(Path.Combine(assetsPath, "..", "..", "..", "resources", "characters", "default-package", "avatar", "model.vrm"));
    }
}
