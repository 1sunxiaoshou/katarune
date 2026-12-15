using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Katarune.Avatar.Editor
{
    // Preserve the original playback, camera, idle and body definitions. Only
    // author-facing metadata and the allowlist belong to the character editor.
    internal sealed class CharacterManifest
    {
        private readonly JObject _data;
        private CharacterManifest(JObject data) => _data = data;
        public override string ToString() => _data.ToString();

        internal static string Source(string id) => id == "default"
            ? "../../resources/characters/default-package/manifest.json"
            : $"../../.test-dist/native-characters/{id}.json";

        internal static CharacterManifest Read(string path)
        {
            var data = JObject.Parse(File.ReadAllText(path),
                new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if ((int?)data["formatVersion"] != 3 || data["actions"] is not JArray)
                throw new InvalidDataException("请选择 v3 人物包清单。");
            return new CharacterManifest(data);
        }

        private static IEnumerable<JToken> Editable(JObject manifest)
        {
            var idle = manifest["idle"];
            var skipped = new HashSet<string>(idle?["variations"]?.Values<string>() ?? Array.Empty<string>())
                { (string)idle?["base"] };
            return manifest["actions"].Where(a => !skipped.Contains((string)a["key"]) &&
                (a["id"] == null || !skipped.Contains((string)a["id"])));
        }

        internal void Sync(KataruneCharacter config)
        {
            var manifest = _data;
            var saved = config.actions.ToDictionary(a => a.key);
            var firstSync = saved.Count == 0 && config.expressions.Length == 0;
            var imported = firstSync && (bool?)manifest["useCapabilities"] != false
                ? manifest["capabilities"]?.ToObject<AvatarCapabilityDeclaration>() : null;
            imported?.Validate();
            var next = Editable(manifest).Select(action =>
            {
                var key = (string)action["key"];
                var kind = (string)action["playback"]?["kind"];
                if (saved.TryGetValue(key, out var entry) && entry.kind == kind) return entry;
                var name = (string)action["name"];
                var description = (string)action["description"];
                return new KataruneCharacter.ActionEntry {
                    key = key, kind = kind, name = name,
                    description = string.IsNullOrWhiteSpace(description) ? name : description,
                    allowAi = imported?.actions.Contains(key) == true
                };
            }).ToArray();
            if (imported != null)
            {
                if (imported.actions.Except(next.Select(a => a.key)).Any())
                    throw new InvalidDataException("清单授权了缺失或待机动作。");
                config.expressions = imported.expressions.Select(e =>
                    new KataruneCharacter.ExpressionEntry { expression = e }).ToArray();
            }
            config.actions = next;
            config.useCapabilities = true;
        }

        internal void Apply(KataruneCharacter config)
        {
            var manifest = _data;
            if (!config.useCapabilities)
            {
                if (manifest["capabilities"] != null && (bool?)manifest["useCapabilities"] != false)
                    throw new InvalidDataException("源清单已有权限声明，请先同步到人物变体。");
                return;
            }
            var entries = Editable(manifest).ToDictionary(a => (string)a["key"]);
            foreach (var row in config.actions)
            {
                if (!entries.TryGetValue(row.key, out var action) || (string)action["playback"]?["kind"] != row.kind)
                    throw new InvalidDataException($"动作 {row.key} 已丢失或类型变更，请同步清单。");
                action["name"] = row.name;
                action["description"] = row.description;
            }
            manifest["capabilities"] = JObject.FromObject(config.Declaration);
        }

        internal void PrepareVrmExport(KataruneCharacter config)
        {
            if (!config.useCapabilities || _data["useCapabilities"] != null ||
                !((string)_data["model"] ?? "").EndsWith(".vrm", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("请使用原始 v3 VRM 人物包的 manifest.json。");
            Apply(config);
        }

        internal static void WritePrefabManifest(string output, string id, KataruneCharacter config)
        {
            var manifest = Read(Source(id));
            manifest.Apply(config);
            var data = manifest._data;
            data["model"] = id + ".prefab.bundle";
            data["useCapabilities"] = config.useCapabilities;
            if (!config.useCapabilities) data.Remove("capabilities");
            var folder = Path.Combine(output, id);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "manifest.json"), data.ToString());
        }
    }
}
