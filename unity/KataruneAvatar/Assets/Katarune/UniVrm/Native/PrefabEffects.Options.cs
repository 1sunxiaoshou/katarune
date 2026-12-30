using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Katarune.Avatar
{
    public sealed partial class PrefabEffects
    {
        [Serializable]
        public sealed class MaterialSlot
        {
            public SkinnedMeshRenderer target;
            public int index;
            public Material[] variants;
        }

        [Serializable]
        public sealed class Option
        {
            public string key;
            public string[] values;
            public MaterialSlot[] slots = Array.Empty<MaterialSlot>();
        }

        public Option[] options = Array.Empty<Option>();

        internal void ValidateOptions()
        {
            var definitions = options ?? Array.Empty<Option>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            var slots = new HashSet<(Renderer, int)>();
            if (definitions.Length > 32) throw new InvalidDataException("形象选项过多。");
            static bool Invalid(string id) => string.IsNullOrWhiteSpace(id) || id.Length > 48;
            foreach (var option in definitions)
            {
                if (option == null || Invalid(option.key) || !names.Add(option.key) ||
                    option.values == null || option.values.Length is < 2 or > 32 || option.values.Any(Invalid) ||
                    option.values.Distinct().Count() != option.values.Length || option.slots == null || option.slots.Length > 256)
                    throw new InvalidDataException("形象选项或其候选值无效。");
                foreach (var slot in option.slots)
                {
                    if (slot == null || !slot.target || !slot.target.transform.IsChildOf(transform) ||
                        !slots.Add((slot.target, slot.index)) || slot.index < 0 || slot.index >= slot.target.sharedMaterials.Length ||
                        slot.variants == null || slot.variants.Length != option.values.Length)
                        throw new InvalidDataException("形象选项材质槽无效。");
                    var original = slot.target.sharedMaterials[slot.index];
                    if (!original || !slot.variants.Contains(original) ||
                        slot.variants.Any(m => !m || m.shader != original.shader || m.renderQueue != original.renderQueue))
                        throw new InvalidDataException("形象选项引用了不匹配的材质。");
                }
            }
            void Check(string key, string value)
            {
                if (string.IsNullOrEmpty(key) && string.IsNullOrEmpty(value)) return;
                if (!definitions.Any(o => o.key == key && o.values.Contains(value)))
                    throw new InvalidDataException("展示层引用未知的形象选项。");
            }
            foreach (var gate in visibility ?? Array.Empty<Visibility>()) Check(gate.optionKey, gate.visibleValue);
            foreach (var entry in entries ?? Array.Empty<Entry>())
                foreach (var layer in entry.layers ?? Array.Empty<Segment>()) Check(layer.optionKey, layer.optionValue);
        }

        // Check the entire snapshot before changing any renderer. Only the instantiated
        // prefab holds state. Shared materials and the animation clock stay untouched.
        internal void ApplyOptions(AvatarOptionValue[] selection)
        {
            var count = options?.Length ?? 0;
            if ((selection?.Length ?? 0) != count) throw new InvalidDataException("形象选项与模型声明不一致。");
            if (count == 0) return;
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var item in selection)
                if (item?.key == null || !values.TryAdd(item.key, item.value))
                    throw new InvalidDataException("形象选项重复或为空。");
            foreach (var option in options)
                if (!values.TryGetValue(option.key, out var value) || !option.values.Contains(value))
                    throw new InvalidDataException("模型不支持该选项或取值。");

            foreach (var option in options)
            {
                var index = Array.IndexOf(option.values, values[option.key]);
                foreach (var slot in option.slots)
                {
                    var materials = slot.target.sharedMaterials;
                    if (materials[slot.index] == slot.variants[index]) continue;
                    materials[slot.index] = slot.variants[index];
                    slot.target.sharedMaterials = materials;
                }
            }
            foreach (var gate in visibility ?? Array.Empty<Visibility>())
                if (!string.IsNullOrEmpty(gate.optionKey))
                {
                    gate.selected = values[gate.optionKey] == gate.visibleValue;
                    gate.target.enabled = gate.selected.Value;
                }
            foreach (var entry in entries ?? Array.Empty<Entry>())
                foreach (var layer in entry.layers ?? Array.Empty<Segment>())
                    if (!string.IsNullOrEmpty(layer.optionKey))
                        layer.muted = values[layer.optionKey] != layer.optionValue;
        }
    }
}
