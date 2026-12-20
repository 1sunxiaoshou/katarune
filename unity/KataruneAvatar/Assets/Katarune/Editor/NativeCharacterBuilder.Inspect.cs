using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Editor
{
    public static partial class NativeCharacterBuilder
    {
        // Inspect an exported rig before adding it to the roster. Use the same
        // import scale, bind pose, chain construction and matching as the Player.
        public static void InspectRigs()
        {
            var source = Environment.GetEnvironmentVariable("KATARUNE_CHARACTER_SOURCE");
            var output = Environment.GetEnvironmentVariable("KATARUNE_CHARACTER_OUTPUT");
            if (!Directory.Exists(source) || string.IsNullOrEmpty(output))
                throw new InvalidDataException("请指定人物源目录和检查输出目录。");
            var files = Directory.GetFiles(source, "*", SearchOption.AllDirectories);
            var clips = files.Where(f => f.EndsWith(".anim", StringComparison.OrdinalIgnoreCase))
                .ToLookup(f => Path.GetFileNameWithoutExtension(f));
            var report = new JArray();
            foreach (var file in files.Where(f => Regex.IsMatch(Path.GetFileName(f),
                @"\AAvatar_(Girl|Lady|Loli)_[A-Za-z0-9_]+\.fbx\z")).OrderBy(f => f, StringComparer.Ordinal))
            {
                var model = Path.GetFileNameWithoutExtension(file);
                var sample = Models.SingleOrDefault(m => m.model == model);
                var id = sample?.id ?? model.Split('_').Last().ToLowerInvariant();
                var temp = "Assets/KataruneLocal/RigCheck-" + Guid.NewGuid().ToString("N");
                var row = new JObject { ["model"] = model };
                report.Add(row);
                var root = new GameObject(id);
                try
                {
                    var standby = clips["Ani_" + model + "_Standby"].SingleOrDefault();
                    Stage(file, temp + "/model.fbx");
                    if (standby != null) Stage(standby, temp + "/accessory-standby.anim");
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                    var instance = ImportRig(temp + "/", root);
                    var human = Bind(root);
                    var bounds = new Bounds(human.Hips.position, Vector3.zero);
                    foreach (var skin in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        if (skin.name is "EyeStar" or "EffectMesh") continue;
                        IncludeBounds(skin, ref bounds);
                    }
                    if (!(bounds.size.y > .65f && bounds.size.y < 2.5f)) throw new InvalidDataException("请检查 FBX 比例");
                    instance.transform.position -= Vector3.up * bounds.min.y;
                    BindAccessoriesAndColliders(human, bounds.size.y, model, temp + "/");
                    var idle = root.GetComponent<PrefabAccessoryMotion>();
                    var accessories = idle ? new AccessoryPose(human, idle.standby) : null;
                    row["matched"] = accessories?.MatchedBones ?? 0;
                    row["period"] = idle ? idle.standby.parts[0].StandbyPeriod() : 0f;
                }
                catch (Exception e)
                {
                    row["error"] = e.GetType().Name;
                    Debug.LogWarning($"Cannot inspect {model}: {e.Message}");
                }
                finally
                {
                    Object.DestroyImmediate(root);
                    if (AssetDatabase.IsValidFolder(temp) && !AssetDatabase.DeleteAsset(temp))
                        throw new IOException("无法清理本次骨架检查的临时导入目录。");
                }
            }
            if (report.Count == 0) throw new InvalidDataException("没有找到支持体型的人物 FBX。");
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "rigs.json"), report.ToString());
        }
    }
}

