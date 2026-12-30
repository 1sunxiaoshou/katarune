using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Katarune.Avatar.Editor
{
    public static class AvatarMotionPackBuilder
    {
        private const string SourceDirectory = "Assets/KataruneLocal/MotionPacks";

        [MenuItem("Katarune/动作/导出角色动作包（.bundle）")]
        public static void BuildSelected()
        {
            if (Selection.activeObject is AvatarMotionLibrary library)
            {
                Build(library, library.PackId);
                return;
            }
            var clips = Selection.objects.OfType<AnimationClip>().ToArray();
            if (clips.Length == 0) throw new InvalidOperationException("Select .anim clips or a motion library asset first.");
            foreach (var clip in clips)
            {
                var path = AssetDatabase.GetAssetPath(clip);
                var id = "clip-" + AssetDatabase.AssetPathToGUID(path);
                BuildClip(clip, id, Path.GetFileNameWithoutExtension(path));
            }
        }

        public static void BuildFromCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            string Read(string flag)
            {
                var index = Array.IndexOf(args, flag);
                return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
            }
            var path = Read("--motion-source");
            var id = Read("--motion-id");
            if (!AvatarActionIds.IsValid(id)) throw new ArgumentException("Provide a valid --motion-id.");
            if (Path.IsPathRooted(path))
            {
                if (!string.Equals(Path.GetExtension(path), ".anim", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("The source must be an .anim file.");
                Directory.CreateDirectory(SourceDirectory);
                var imported = $"{SourceDirectory}/{id}-source.anim";
                if (!string.Equals(Path.GetFullPath(path), Path.GetFullPath(imported), StringComparison.OrdinalIgnoreCase)) File.Copy(path, imported, true);
                AssetDatabase.ImportAsset(imported, ImportAssetOptions.ForceSynchronousImport);
                path = imported;
            }
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path ?? string.Empty);
            BuildClip(clip, id, Read("--motion-name") ?? Path.GetFileNameWithoutExtension(path), Read("--motion-output"));
        }

        public static void BuildBatchFromJson()
        {
            var specPath = Environment.GetEnvironmentVariable("KATARUNE_MOTION_BATCH_JSON");
            if (string.IsNullOrWhiteSpace(specPath) || !Path.IsPathFullyQualified(specPath) || !File.Exists(specPath))
                throw new ArgumentException("Set KATARUNE_MOTION_BATCH_JSON to an existing absolute JSON file.");
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
                throw new InvalidOperationException("Switch the Editor build target to Windows x64 first.");
            var items = JArray.Parse(File.ReadAllText(specPath));
            if (items.Count == 0) throw new InvalidDataException("Motion batch specification is empty.");

            var guid = AssetDatabase.CreateFolder("Assets", "MotionBatch_" + Guid.NewGuid().ToString("N"));
            var scratch = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(scratch)) throw new IOException("Cannot create motion batch staging directory.");
            try
            {
                var staged = new List<(string id, string displayName, string importedPath, string outputPath, string bundleName)>();
                for (var i = 0; i < items.Count; i++)
                {
                    var item = (JObject)items[i];
                    var id = (string)item["id"];
                    var displayName = (string)item["name"] ?? id;
                    var source = (string)item["source"];
                    var output = (string)item["output"];
                    if (!AvatarActionIds.IsValid(id) || string.IsNullOrWhiteSpace(source) || !File.Exists(source) ||
                        !string.Equals(Path.GetExtension(source), ".anim", StringComparison.OrdinalIgnoreCase) ||
                        string.IsNullOrWhiteSpace(output) || !Path.IsPathFullyQualified(output) ||
                        !string.Equals(Path.GetExtension(output), AvatarMotionPacks.Extension, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException($"Invalid motion batch item at index {i}: {id}");
                    var imported = $"{scratch}/{i:D3}-{id}-source.anim";
                    File.Copy(source, imported, true);
                    staged.Add((id, displayName, imported, output, $"{i:D3}-{id}{AvatarMotionPacks.Extension}"));
                }
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

                var builds = new List<AssetBundleBuild>(staged.Count);
                for (var i = 0; i < staged.Count; i++)
                {
                    var entry = staged[i];
                    var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(entry.importedPath)
                        ?? throw new InvalidDataException("Failed to load imported clip: " + entry.importedPath);
                    var body = AvatarHumanoidClipValidator.ExtractHumanoidBody(clip);
                    var bodyPath = $"{scratch}/{i:D3}-{entry.id}-body.anim";
                    AssetDatabase.CreateAsset(body, bodyPath);
                    var libPath = $"{scratch}/{i:D3}-{entry.id}.asset";
                    var library = ScriptableObject.CreateInstance<AvatarMotionLibrary>();
                    AssetDatabase.CreateAsset(library, libPath);
                    library.Configure(null, new[] { new AvatarActionDefinition(entry.id, entry.displayName, body) }, true);
                    library.StampPack(entry.id);
                    AvatarMotionPacks.Validate(library);
                    AvatarHumanoidClipValidator.ValidateBindings(body);
                    EditorUtility.SetDirty(library);
                    builds.Add(SourceTrackBuilder.Bundle(entry.bundleName, libPath, null));
                }
                AssetDatabase.SaveAssets();

                var stage = Path.GetFullPath("Temp/MotionPackBatch/" + guid);
                Directory.CreateDirectory(stage);
                try
                {
                    var manifest = BuildPipeline.BuildAssetBundles(stage, builds.ToArray(),
                        BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode,
                        BuildTarget.StandaloneWindows64);
                    if (manifest == null) throw new InvalidOperationException("Batch motion pack build failed.");
                    foreach (var entry in staged)
                    {
                        if (manifest.GetAllDependencies(entry.bundleName).Length != 0)
                            throw new InvalidOperationException("Motion pack has external dependencies: " + entry.bundleName);
                        Directory.CreateDirectory(Path.GetDirectoryName(entry.outputPath)!);
                        File.Copy(Path.Combine(stage, entry.bundleName), entry.outputPath, true);
                    }
                    Debug.Log($"KATARUNE_MOTION_BATCH_BUILT count={staged.Count}");
                }
                finally
                {
                    if (Directory.Exists(stage)) Directory.Delete(stage, true);
                }
            }
            finally
            {
                if (AssetDatabase.AssetPathToGUID(scratch) == guid) AssetDatabase.DeleteAsset(scratch);
                EditorUtility.UnloadUnusedAssetsImmediate();
            }
        }

        private static void BuildClip(AnimationClip clip, string id, string displayName, string outputPath = null)
        {
            if (clip == null || !AvatarActionIds.IsValid(id))
                throw new ArgumentException("Provide an imported .anim and a valid stable motion ID.");
            Directory.CreateDirectory(SourceDirectory);
            AssetDatabase.Refresh();
            var body = AvatarHumanoidClipValidator.ExtractHumanoidBody(clip);
            var bodyPath = $"{SourceDirectory}/{id}-body.anim";
            var previous = AssetDatabase.LoadAssetAtPath<AnimationClip>(bodyPath);
            if (previous != null) { EditorUtility.CopySerialized(body, previous); UnityEngine.Object.DestroyImmediate(body); body = previous; EditorUtility.SetDirty(body); }
            else AssetDatabase.CreateAsset(body, bodyPath);
            var path = $"{SourceDirectory}/{id}.asset";
            var library = AssetDatabase.LoadAssetAtPath<AvatarMotionLibrary>(path);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<AvatarMotionLibrary>();
                AssetDatabase.CreateAsset(library, path);
            }
            library.Configure(null, new[] { new AvatarActionDefinition(id, displayName, body) }, true);
            var tracks = SourceTrackBuilder.Keep(false)
                ? SourceTrackBuilder.Save($"{SourceDirectory}/{id}-tracks.asset", AnimationUtility.GetAnimationClipSettings(clip).cycleOffset, clip)
                : null;
            if (tracks)
            {
                tracks.parts[0].bodySeconds = body.length;
                EditorUtility.SetDirty(tracks);
            }
            Build(library, id, outputPath, tracks);
        }

        public static void Build(AvatarMotionLibrary library, string id, string outputPath = null, AvatarSourceTracks tracks = null)
        {
            if (library == null || !AvatarActionIds.IsValid(id)) throw new ArgumentException("The pack needs a valid ID.");
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
                throw new InvalidOperationException("Switch the Editor build target to Windows x64 first.");
            var sourcePath = AssetDatabase.GetAssetPath(library);
            if (string.IsNullOrEmpty(sourcePath) || sourcePath.Contains("/Resources/"))
                throw new InvalidOperationException("Save the library outside Resources before packing it.");
            library.StampPack(id);
            AvatarMotionPacks.Validate(library);
            var clips = library.Definitions.Select(action => action.Clip).ToList();
            if (library.TryGetBase(out var baseClip)) clips.Add(baseClip);
            foreach (var clip in clips)
                if (!AssetDatabase.GetAssetPath(clip).EndsWith(".anim", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Extract clips to standalone .anim files before packing.");
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            foreach (var clip in clips) AvatarHumanoidClipValidator.ValidateBindings(clip);
            var stage = Path.GetFullPath("Temp/MotionPackBuild/" + id);
            Directory.CreateDirectory(stage);
            var filename = id + AvatarMotionPacks.Extension;
            var manifest = BuildPipeline.BuildAssetBundles(stage, new[]
            {
                SourceTrackBuilder.Bundle(filename, sourcePath, tracks),
            }, BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode,
                BuildTarget.StandaloneWindows64);
            if (manifest == null || manifest.GetAllDependencies(filename).Length != 0)
                throw new InvalidOperationException("Motion pack build failed or has external dependencies.");
            var output = string.IsNullOrEmpty(outputPath) ? Path.Combine(AvatarMotionPacks.DefaultDirectory, filename) : Path.GetFullPath(outputPath);
            if (!string.Equals(Path.GetExtension(output), AvatarMotionPacks.Extension, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("The output must use the .bundle extension.");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.Copy(Path.Combine(stage, filename), output, true);
            Debug.Log($"KATARUNE_MOTION_PACK_BUILT path={output} actions={library.Definitions.Count}");
        }

    }
}
