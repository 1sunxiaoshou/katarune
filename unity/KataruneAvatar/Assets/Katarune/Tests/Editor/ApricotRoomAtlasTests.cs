using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Katarune.Avatar.Tests
{
    public sealed class ApricotRoomAtlasTests
    {
        private const string Room = "Assets/Katarune/ApricotRoom/Room";

        [Test]
        public void PaintSwatchesKeepExactSrgbAndSeparateEmissionMasks()
        {
            var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { Room });
            Assert.That(guids, Is.Not.Empty);
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                Assert.That(texture, Is.Not.Null, path);
                importer.GetSourceTextureWidthAndHeight(out int width, out int height);
                Assert.That(texture.width, Is.EqualTo(width), path);
                Assert.That(texture.height, Is.EqualTo(height), path);
                Assert.That(importer.sRGBTexture, Is.True, path);
                Assert.That(importer.alphaIsTransparency, Is.False, path);
                Assert.That(texture.mipmapCount, Is.EqualTo(1), path);
                Assert.That(texture.wrapMode, Is.EqualTo(TextureWrapMode.Clamp), path);
                Assert.That(texture.filterMode, Is.EqualTo(FilterMode.Point), path);
                var masked = texture.name == "Linens" || texture.name == "Study" || texture.name == "Peony";
                Assert.That(texture.format, Is.EqualTo(masked ? TextureFormat.RGBA32 : TextureFormat.RGB24), path);
            }
        }

        [Test]
        public void AFaceSamplesOnePaintAndOnlyLampSurfacesEmit()
        {
            var room = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Katarune/ApricotRoom/ApricotRoom.prefab");
            var emitters = new HashSet<string>();
            var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                foreach (var renderer in room.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var material = renderer.sharedMaterial;
                    if (!material.HasProperty("_BaseMap")) continue;
                    var paint = material.GetTexture("_BaseMap") as Texture2D;
                    if (paint == null || !AssetDatabase.GetAssetPath(paint).StartsWith(Room + "/", System.StringComparison.Ordinal))
                        continue; // Voile and the outdoor trees do not use the room paint palette.

                    var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    var uv = new List<Vector2>();
                    mesh.GetUVs(3, uv); // TEXCOORD3: keep UV0 and the two lightmap channels independent.
                    Assert.That(uv.Count, Is.EqualTo(mesh.vertexCount), mesh.name);
                    var indices = mesh.triangles;
                    for (var i = 0; i < indices.Length; i += 3)
                    {
                        var a = uv[indices[i]];
                        if (a != uv[indices[i + 1]] || a != uv[indices[i + 2]])
                            Assert.Fail($"{mesh.name}: triangle {i / 3} interpolates between paints");
                    }

                    // Read the source copy instead of keeping a readable copy in the player.
                    Assert.That(source.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(paint))), Is.True);
                    var pixels = source.GetPixels32();
                    bool hasEmitter = false, hasBody = false;
                    foreach (var point in new HashSet<Vector2>(uv))
                    {
                        int x = (int)(point.x * source.width), y = (int)(point.y * source.height);
                        Assert.That(x, Is.InRange(1, source.width - 2), mesh.name);
                        Assert.That(y, Is.InRange(1, source.height - 2), mesh.name);
                        var sample = pixels[y * source.width + x];
                        for (var dy = -1; dy <= 1; dy++)
                        for (var dx = -1; dx <= 1; dx++)
                            Assert.That(pixels[(y + dy) * source.width + x + dx], Is.EqualTo(sample), mesh.name);

                        if (paint.format != TextureFormat.RGBA32) continue;
                        if (sample.a == 255) hasEmitter = true;
                        else if (sample.a == 0) hasBody = true;
                        else Assert.Fail($"{mesh.name}: mixed coverage on emission mask");
                    }
                    if (hasEmitter)
                    {
                        Assert.That(hasBody, Is.True, mesh.name);
                        emitters.Add(mesh.name);
                    }
                }
            }
            finally { Object.DestroyImmediate(source); }
            Assert.That(emitters, Is.EquivalentTo(new[] { "Lamp", "Moonlamp", "Heartstrings" }));
        }
    }
}
