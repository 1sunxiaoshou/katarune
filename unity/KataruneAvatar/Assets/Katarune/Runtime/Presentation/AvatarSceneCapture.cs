using System.IO;
using UnityEngine;

namespace Katarune.Avatar
{
    internal static class AvatarSceneCapture
    {
        internal static void Portrait(string path, Camera source, GameObject floor, Bounds bounds, Vector3 portraitTarget)
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(path));
            Directory.CreateDirectory(folder);
            var camera = new GameObject("Portrait Camera").AddComponent<Camera>();
            var floorActive = floor && floor.activeSelf;
            try
            {
                if (floor) floor.SetActive(false);
                camera.CopyFrom(source);
                camera.enabled = false;
                camera.usePhysicalProperties = false;
                camera.lensShift = Vector2.zero;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.orthographic = true;
                void Render(string output, int width, int height, Vector3 center, float size)
                {
                    camera.aspect = (float)width / height;
                    camera.orthographicSize = size;
                    camera.transform.SetPositionAndRotation(center + Vector3.forward * 3f, Quaternion.Euler(0, 180, 0));
                    var texture = AvatarSpeechCapture.RenderCamera(camera, width, height, true);
                    try { File.WriteAllBytes(output, texture.EncodeToPNG()); }
                    finally { UnityEngine.Object.Destroy(texture); }
                }
                Render(path, 768, 1024, bounds.center, bounds.size.y * .57f);
                Render(Path.Combine(folder, "thumbnail.png"), 384, 384,
                    portraitTarget + Vector3.up * bounds.size.y * .015f, bounds.size.y * .225f);
            }
            finally
            {
                if (floor) floor.SetActive(floorActive);
                UnityEngine.Object.Destroy(camera.gameObject);
            }
        }

        internal static void Screen(string path)
        {
            var fullPath = Path.GetFullPath(path);
            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            ScreenCapture.CaptureScreenshot(fullPath);
        }

    }
}
