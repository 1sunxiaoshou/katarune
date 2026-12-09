using System;
using System.IO;
using UnityEngine;

namespace Katarune.Avatar.Editor
{
    public static class AvatarModelConverter
    {
        public static void ConvertFromEnvironment()
        {
            var source = Environment.GetEnvironmentVariable("KATARUNE_VRM_SOURCE");
            var destination = Environment.GetEnvironmentVariable("KATARUNE_VRM_OUTPUT");
            if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(destination))
                throw new ArgumentException("Set KATARUNE_VRM_SOURCE and KATARUNE_VRM_OUTPUT to distinct file paths.");
            source = Path.GetFullPath(source);
            destination = Path.GetFullPath(destination);
            if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase) || File.Exists(destination))
                throw new IOException("Conversion requires a new output file; existing assets are never overwritten.");
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            LegacyVrmConverter.Convert(source, destination);
            Debug.Log("KATARUNE_VRM_CONVERTED bytes=" + new FileInfo(destination).Length);
        }
    }
}
