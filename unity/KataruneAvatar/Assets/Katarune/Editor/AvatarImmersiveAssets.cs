using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Katarune.Avatar.Editor
{
    public sealed class AvatarImmersiveTextureImporter : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (assetPath.StartsWith("Assets/Katarune/ApricotRoom/Room/", StringComparison.Ordinal))
            {
                var atlas = (TextureImporter)assetImporter;
                // UV3 indexes unlit paint swatches. Alpha marks emitters, not opacity:
                // transparency dilation would replace the non-emissive RGB colours.
                atlas.sRGBTexture = true;
                atlas.alphaSource = TextureImporterAlphaSource.FromInput;
                atlas.alphaIsTransparency = false;
                atlas.npotScale = TextureImporterNPOTScale.None;
                atlas.maxTextureSize = 64;
                atlas.textureCompression = TextureImporterCompression.Uncompressed;
                atlas.wrapMode = TextureWrapMode.Clamp;
                atlas.filterMode = FilterMode.Point;
                atlas.mipmapEnabled = false;
                return;
            }
            if (!assetPath.StartsWith("Assets/Katarune/Resources/Backgrounds/", StringComparison.Ordinal)) return;
            var importer = (TextureImporter)assetImporter;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = 4096;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.wrapMode = assetPath.EndsWith("/背景1.png", StringComparison.Ordinal)
                ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = true;
        }
    }

    public static class AvatarImmersivePreview
    {
        // Render the actual URP background without loading a scene or personal model.
        public static void Capture()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Run the background capture in a batch Editor.");
            var output = Path.GetFullPath(Path.Combine(Application.dataPath,"../../..",".test-dist/immersive-reference"));
            Directory.CreateDirectory(output);
            var root = new GameObject("Immersive background capture camera");
            var camera = root.AddComponent<Camera>();
            try
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                var backdrop = root.AddComponent<AvatarImmersiveBackdrop>();
                backdrop.SetVisible(true);
                backdrop.Advance(1f);
                var material = root.GetComponentInChildren<MeshRenderer>().sharedMaterial;
                foreach (var time in new[] { 0, 5 })
                {
                    material.SetFloat("_MotionTime",time);
                    SaveFrame(camera,1920,1080,Path.Combine(output,$"shader-{time}.png"));
                }
                backdrop.SetBackground("cloud-observatory");
                SaveFrame(camera,1920,1080,Path.Combine(output,"cloud-observatory-landscape.png"));
                SaveFrame(camera,1080,1920,Path.Combine(output,"cloud-observatory-portrait.png"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        internal static void SaveFrame(Camera camera, int width, int height, string path)
        {
            var target = new RenderTexture(width,height,24,RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(width,height,TextureFormat.RGB24,false);
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.aspect = width/(float)height;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0,0,width,height),0,0);
                pixels.Apply();
                File.WriteAllBytes(path,pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
    }
}
