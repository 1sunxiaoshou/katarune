using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UniGLTF;
using UniVRM10;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Editor
{
    public static class CharacterPrefabBuilder
    {
        private const string Staging = "Assets/KataruneLocal/CharacterPrefabs";

        // Only the import step depends on the source format. Keep the original VRM outside Assets.
        private static string ImportDefault()
        {
            Directory.CreateDirectory(Staging);
            const string asset = Staging + "/default.vrm";
            var source = Path.GetFullPath("../../resources/characters/default-package/avatar/model.vrm");
            if (!File.Exists(source)) throw new FileNotFoundException("缺少默认 VRM。");
            File.Copy(source, asset, true);
            AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(asset) as VrmScriptedImporter;
            if (!importer) throw new InvalidDataException("默认 VRM 导入失败。");
            if (importer.RenderPipeline != ImporterRenderPipelineTypes.UniversalRenderPipeline)
            {
                importer.RenderPipeline = ImporterRenderPipelineTypes.UniversalRenderPipeline;
                EditorUtility.SetDirty(importer);
                importer.SaveAndReimport();
            }
            var template = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
            if (!template || !template.GetComponent<Vrm10Instance>())
                throw new InvalidDataException("未找到 VRM 人物。");
            var root = Object.Instantiate(template);
            try
            {
                root.SetActive(false);
                const string path = Staging + "/default.prefab";
                if (!PrefabUtility.SaveAsPrefabAsset(root, path)) throw new InvalidDataException(path);
                return path;
            }
            finally { Object.DestroyImmediate(root); }
        }

        // Keep authored overrides out of the generated import. Rebuilding the
        // base must never recreate or silently replace a damaged variant.
        internal static GameObject PrepareVariant(string source, string destination, Action<KataruneCharacter> initialize = null)
        {
            var template = AssetDatabase.LoadAssetAtPath<GameObject>(source);
            if (!template) throw new InvalidDataException($"找不到人物底模 {source}。");
            if (!File.Exists(destination))
            {
                var scene = EditorSceneManager.NewPreviewScene();
                try
                {
                    var root = (GameObject)PrefabUtility.InstantiatePrefab(template, scene);
                    root.SetActive(false);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(root);
                    if (!root.GetComponent<KataruneCharacter>())
                    {
                        var config = root.AddComponent<KataruneCharacter>();
                        initialize?.Invoke(config);
                    }
                    if (!PrefabUtility.SaveAsPrefabAsset(root, destination)) throw new InvalidDataException(destination);
                }
                finally { EditorSceneManager.ClosePreviewScene(scene); }
            }
            var variant = AssetDatabase.LoadAssetAtPath<GameObject>(destination);
            if (!variant || PrefabUtility.GetCorrespondingObjectFromSource(variant) != template ||
                !variant.GetComponent<KataruneCharacter>())
                throw new InvalidDataException($"请检查 {destination} 的底模引用和根节点人物配置。");
            return variant;
        }

        internal static AssetBundleBuild Model(string id, string source, Action<KataruneCharacter> initialize = null)
        {
            const string folder = Staging + "/Authoring";
            if (!AssetDatabase.IsValidFolder(Staging)) AssetDatabase.CreateFolder("Assets/KataruneLocal", "CharacterPrefabs");
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(Staging, "Authoring");
            var path = $"{folder}/{id}.prefab";
            var prefab = PrepareVariant(source, path, initialize);
            CharacterPrefab.Validate(prefab);
            var shapes = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Sum(r => r.sharedMesh ? r.sharedMesh.blendShapeCount : 0);
            Debug.Log($"KATARUNE_PREFAB {id} renderers={prefab.GetComponentsInChildren<Renderer>(true).Length} vrm={prefab.GetComponent<Vrm10Instance>() != null} shapes={shapes} bindings={prefab.GetComponent<KataruneCharacter>().bindings.Length}");
            return new AssetBundleBuild
            {
                assetBundleName = id + ".prefab.bundle",
                assetNames = new[] { path },
                addressableNames = new[] { CharacterPrefab.Address }
            };
        }

        internal static void BuildBundles(string output, List<AssetBundleBuild> builds)
        {
            Directory.CreateDirectory(output);
            AssetDatabase.SaveAssets();
            if (!BuildPipeline.BuildAssetBundles(output, builds.ToArray(), BuildAssetBundleOptions.ChunkBasedCompression |
                BuildAssetBundleOptions.StrictMode, BuildTarget.StandaloneWindows64))
                throw new InvalidDataException("人物资源构建失败。");
        }

        // Build models independently of the sample-specific FBX/material and animation baking tools.
        public static void Build()
        {
            var output = Environment.GetEnvironmentVariable("KATARUNE_CHARACTER_OUTPUT");
            var ids = Environment.GetEnvironmentVariable("KATARUNE_PREFABS");
            if (string.IsNullOrWhiteSpace(output) || string.IsNullOrWhiteSpace(ids))
                throw new InvalidOperationException("请使用 npm run build:characters -- --prefabs default");
            var builds = new List<AssetBundleBuild>();
            foreach (var id in ids.Split(',').Distinct())
            {
                if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"\A[a-z][a-z0-9-]{0,39}\z"))
                    throw new InvalidDataException("未知的本地人物。");
                var path = id == "default" ? ImportDefault() : $"Assets/KataruneLocal/PrefabCharacters/{id}/character.prefab";
                if (!File.Exists(path)) throw new FileNotFoundException($"请先准备 {id} 的本地 Prefab。");
                builds.Add(Model(id, path));
            }
            BuildBundles(output, builds);
            foreach (var build in builds)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(build.assetNames[0]);
                WriteModelInfo(output, build.assetBundleName, prefab);
            }
        }

        // Derived from the model only. No action list, expression semantics or grants are baked here.
        internal static void WriteModelInfo(string output, string filename, GameObject prefab)
        {
            var config = prefab.GetComponent<KataruneCharacter>();
            var vrm = prefab.GetComponent<Vrm10Instance>();
            var sources = vrm
                ? UniVrmAvatarDriver.ReadExpressions(vrm, out _).Where(UniVrmAvatarDriver.CanDeclare)
                    .GroupBy(e => e.Name).Where(g => g.Count() == 1).Select(g => g.Key)
                : config.ExpressionSources().Keys.AsEnumerable();
            var channels = vrm
                ? UniVrmAvatarDriver.ReadExpressions(vrm, out _).Where(e => e.IsProcedual).Select(e => e.Name)
                : config.bindings.Select(b => b.channel.ToString());
            using var stream = File.OpenRead(Path.Combine(output, filename));
            using var sha = System.Security.Cryptography.SHA256.Create();
            var data = new JObject {
                ["sha256"] = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant(),
                ["sources"] = new JArray(sources.OrderBy(s => s, StringComparer.Ordinal)),
                ["channels"] = new JArray(channels.Distinct().OrderBy(s => s, StringComparer.Ordinal))
            };
            if (prefab.TryGetComponent<OriginalAvatarBinding>(out var original) && original.pairs != null)
                data["auxiliaryActions"] = new JArray(original.pairs.Select(p => p.action)
                    .Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal));
            File.WriteAllText(Path.Combine(output, filename + ".info.json"), data.ToString());
        }
    }
}
