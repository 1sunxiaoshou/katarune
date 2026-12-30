using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Editor
{
    public static partial class OriginalAvatarBuilder
    {
        // FBX stores one material index per polygon. Unity also allows further
        // material slots to draw the final submesh again, in renderer order.
        internal static Dictionary<Renderer, string[]> ReadMaterialLayers(IEnumerable<Renderer> renderers,
            string toonSource, string scratch, bool avatar = false, ISet<Renderer> initiallyHidden = null)
        {
            var result = new Dictionary<Renderer, string[]>();
            if (string.IsNullOrEmpty(toonSource)) return result;
            var file = Path.Combine(toonSource, "..", avatar ? "model.meta.json" : "prop.meta.json");
            if (!File.Exists(file))
            {
                // Legacy avatar exports omit GameObject.m_IsActive. All ten source
                // prefabs start these two meshes inactive. Prefer recorded flags.
                if (avatar && initiallyHidden != null)
                    foreach (var skin in renderers.OfType<SkinnedMeshRenderer>())
                        if (skin.name is "EyeStar" or "EffectMesh") initiallyHidden.Add(skin);
                return result;
            }
            var metadata = JObject.Parse(File.ReadAllText(file));
            var targets = renderers.ToLookup(r => r.name, StringComparer.Ordinal);
            foreach (var entry in metadata["renderers"] ?? new JArray())
            {
                var counts = entry["triangles"]?.ToObject<int[]>();
                var slots = entry["materials"]?.ToObject<string[]>();
                if (counts == null || counts.Length == 0 || slots == null || slots.Length < counts.Length) continue;
                var sameMaterial = counts.Length > 1 && slots.Take(counts.Length).Distinct().Count() == 1;
                bool layered = sameMaterial || slots.Length > counts.Length;
                bool inactive = (bool?)entry["active"] == false, disabled = (bool?)entry["enabled"] == false;
                if (!layered && (initiallyHidden == null || !inactive && !disabled)) continue;
                var name = (string)entry["name"];
                // A separately exported child can have all its bones outside the FBX subtree.
                var candidates = targets[name].ToArray();
                if (candidates.Length > 1)
                    candidates = candidates.Where(r => (r is SkinnedMeshRenderer) == (bool)entry["skinned"]).ToArray();
                // Only part of a prefab may be selected as an independent prop.
                if (!avatar && candidates.Length == 0) continue;
                if (candidates.Length != 1 || slots.Any(string.IsNullOrWhiteSpace))
                    throw new InvalidDataException($"材质分层记录无法唯一匹配：{name}");
                var renderer = candidates[0];
                if (initiallyHidden != null)
                {
                    if (disabled) renderer.enabled = false;
                    if (inactive) initiallyHidden.Add(renderer);
                }
                if (!layered) continue;
                var mesh = renderer is SkinnedMeshRenderer skin ? skin.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
                var names = renderer.sharedMaterials.Select(m => m ? m.name : null).ToArray();
                if (!mesh || names.Length == 0 || !names.SequenceEqual(slots.Take(names.Length)) ||
                    counts.Any(n => n <= 0) || counts.Sum(n => 3L * n) !=
                    Enumerable.Range(0, mesh.subMeshCount).Sum(i => (long)mesh.GetIndexCount(i)))
                    throw new InvalidDataException($"材质分层与 FBX 不一致：{name}");

                // A single shared material can instead collapse several adjacent
                // submeshes. Restore their ranges before adding the repeated slots.
                if (sameMaterial && mesh.subMeshCount == 1 && names.Length == 1)
                {
                    if (EditorUtility.IsPersistent(renderer))
                        throw new InvalidDataException($"请在实例上恢复子网格：{name}");
                    var copy = Object.Instantiate(mesh);
                    copy.subMeshCount = counts.Length;
                    int start = 0;
                    for (int i = 0; i < counts.Length; i++)
                    {
                        copy.SetSubMesh(i, new SubMeshDescriptor(start, counts[i] * 3));
                        start += counts[i] * 3;
                    }
                    AssetDatabase.CreateAsset(copy, $"{scratch}/Layers-{result.Count}.asset");
                    copy.name = mesh.name;
                    EditorUtility.SetDirty(copy);
                    if (renderer is SkinnedMeshRenderer skinned) skinned.sharedMesh = copy;
                    else renderer.GetComponent<MeshFilter>().sharedMesh = copy;
                    mesh = copy;
                }
                if (mesh.subMeshCount != counts.Length ||
                    counts.Where((n, i) => mesh.GetIndexCount(i) != n * 3L).Any())
                    throw new InvalidDataException($"材质分层子网格范围不匹配：{name}");
                if (slots.Length > names.Length) result.Add(renderer, slots.Skip(names.Length).ToArray());
            }
            return result;
        }

        internal static IEnumerable<Material> MaterialLayers(Renderer renderer, Dictionary<Renderer, string[]> layers,
            Dictionary<string, Material> materials)
        {
            return layers.TryGetValue(renderer, out var slots)
                ? slots.Select(key =>
                    materials.TryGetValue(key, out var mat) && mat ? mat :
                        throw new InvalidDataException($"缺少附加绘制材质：{renderer.name}/{key}"))
                : Array.Empty<Material>();
        }
    }
}
