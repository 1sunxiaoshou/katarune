using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UniGLTF;
using UniVRM10;
using UnityEditor;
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

        internal static AssetBundleBuild Model(string id, string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            CharacterPrefab.Validate(prefab);
            Debug.Log($"KATARUNE_PREFAB {id} renderers={prefab.GetComponentsInChildren<Renderer>(true).Length} vrm={prefab.GetComponent<Vrm10Instance>() != null}");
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
                if (id != "default" && !NativeCharacterBuilder.HasModel(id))
                    throw new InvalidDataException("未知的本地人物。");
                var path = id == "default" ? ImportDefault() : $"Assets/KataruneLocal/PrefabCharacters/{id}/character.prefab";
                if (!File.Exists(path)) throw new FileNotFoundException($"请先准备 {id} 的本地 Prefab。");
                builds.Add(Model(id, path));
            }
            BuildBundles(output, builds);
        }
    }
}
