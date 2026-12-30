using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Katarune.Avatar.Editor
{
    public static partial class OriginalAvatarBuilder
    {
        private static void BuildOptions(GameObject root, OriginalAvatarBinding original, JArray options, string scratch)
        {
            if (options == null || options.Count == 0) return;
            if (!root.TryGetComponent<PrefabEffects>(out var effects))
                throw new InvalidDataException("形象选项缺少展示层。");
            var maps = new Dictionary<(string, long), Texture>();
            var serial = 0;
            effects.options = options.Select(option =>
            {
                string key = (string)option["key"], initial = (string)option["defaultValue"];
                var values = option["values"].Values<string>().ToArray();
                if (!values.Contains(initial)) throw new InvalidDataException("缺少默认选项值：" + key);
                var result = new PrefabEffects.Option { key = key, values = values };
                if (option["presets"] is not JArray presets) return result;
                if (values.Length != presets.Count || presets.Count(p => (bool?)p["original"] == true) != 1)
                    throw new InvalidDataException("材质预设缺失或重复：" + key);
                var slots = new Dictionary<(SkinnedMeshRenderer, int), PrefabEffects.MaterialSlot>();
                for (int i = 0; i < presets.Count; i++)
                {
                    var preset = presets[i];
                    if ((bool?)preset["original"] == true) continue;
                    var folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(scratch, $"Preset-{serial++}"));
                    foreach (var row in preset["rows"])
                    {
                        // Retain the original keywords, render state and every property
                        // outside the preset's selector, even when its donor differs.
                        Material source = null, variant = null;
                        foreach (var target in row["targets"])
                        {
                            var node = original.skeleton.Find((string)target["path"]);
                            var renderer = node ? node.GetComponent<SkinnedMeshRenderer>() : null;
                            int index = (int)target["index"];
                            var mat = renderer ? renderer.sharedMaterials.ElementAtOrDefault(index) : null;
                            if (!mat || mat.name != (string)row["original"] || source && source != mat)
                                throw new InvalidDataException("预设材质槽与原始材质不一致：" + row["original"]);
                            if (!source)
                            {
                                source = mat;
                                variant = new Material(source) { name = (string)row["name"] };
                                if (string.IsNullOrWhiteSpace(variant.name) || variant.name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                                    throw new InvalidDataException("无效的预设材质名。");
                                foreach (var property in row["properties"])
                                    SetPresetProperty(variant, property, (string)preset["toonSource"], scratch, maps);
                                AssetDatabase.CreateAsset(variant, $"{folder}/{variant.name}.mat");
                            }
                            if (!slots.TryGetValue((renderer, index), out var slot))
                            {
                                slot = new PrefabEffects.MaterialSlot { target = renderer, index = index,
                                    variants = Enumerable.Repeat(source, values.Length).ToArray() };
                                slots.Add((renderer, index), slot);
                            }
                            if (slot.variants[i] != source) throw new InvalidDataException("预设重复写入同一个材质槽。");
                            slot.variants[i] = variant;
                        }
                        if (!source) throw new InvalidDataException("预设没有目标材质槽。");
                    }
                }
                result.slots = slots.Values.ToArray();
                return result;
            }).ToArray();
            // Preserve the source renderer flags in the prefab. The instance applies
            // the selected values when loaded, before the first visible frame.
            effects.ValidateOptions();
        }

        private static void SetPresetProperty(Material material, JToken property, string source, string scratch,
            Dictionary<(string, long), Texture> maps)
        {
            string name = (string)property["name"];
            var index = material.shader.FindPropertyIndex(name);
            if (index == -1) throw new InvalidDataException("预设属性不存在：" + material.name + "/" + name);
            var kind = material.shader.GetPropertyType(index);
            var value = property["to"];
            switch ((int)property["type"])
            {
                case 1 when kind == ShaderPropertyType.Color:
                    material.SetColor(name, new Color((float)value["R"], (float)value["G"], (float)value["B"], (float)value["A"]));
                    break;
                case 3 when kind is ShaderPropertyType.Float or ShaderPropertyType.Range:
                    material.SetFloat(name, (float)value);
                    break;
                case 5 when kind == ShaderPropertyType.Texture:
                    if (value.Type == JTokenType.Null) { material.SetTexture(name, null); break; }
                    long id = (long)value["pathID"];
                    var key = ((string)value["cab"], id);
                    if (!maps.TryGetValue(key, out var map))
                    {
                        map = NativeToonStudy.ReadTexture(Path.Combine(source, id.ToString()), false);
                        AssetDatabase.CreateAsset(map, $"{scratch}/PresetMap-{maps.Count}.asset");
                        maps.Add(key, map);
                    }
                    material.SetTexture(name, map);
                    break;
                default: throw new InvalidDataException("预设属性类型不匹配：" + material.name + "/" + name);
            }
        }
    }
}
