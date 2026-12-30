using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using VRM10.MToon10;

namespace Katarune.Avatar.Editor
{
    public static class AvatarBuilder
    {
        [Serializable]
        private sealed class AppPackage
        {
            public string version = "";
        }

        private static bool Distribution => Environment.GetEnvironmentVariable("KATARUNE_AVATAR_DISTRIBUTION") == "1";

        public static void BuildWindows()
        {
            var companyName = PlayerSettings.companyName;
            var productName = PlayerSettings.productName;
            var bundleVersion = PlayerSettings.bundleVersion;
            var strippingLevel = PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Standalone);
            try
            {
                var packagePath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "package.json"));
                var package = JsonUtility.FromJson<AppPackage>(File.ReadAllText(packagePath));
                if (package == null || string.IsNullOrEmpty(package.version) || package.version.Length > 64 ||
                    !Regex.IsMatch(package.version, @"\A(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z"))
                    throw new InvalidDataException("package.json must define a MAJOR.MINOR.PATCH product version.");
                PlayerSettings.bundleVersion = package.version;
                BuildWindowsPlayer();
            }
            finally
            {
                // Building a release must not change the Editor/development data identity.
                PlayerSettings.companyName = companyName;
                PlayerSettings.productName = productName;
                PlayerSettings.bundleVersion = bundleVersion;
                PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, strippingLevel);
                AssetDatabase.SaveAssets();
            }
        }

        private static void BuildWindowsPlayer()
        {
            var backgrounds = AvatarBackgroundCatalog.Entries;
            if (backgrounds.Select(entry => entry.key).Distinct().Count() != backgrounds.Length)
                throw new InvalidOperationException("内置背景目录包含重复的 key。");
            AvatarBackgroundCatalog.Find(AvatarImmersiveBackdrop.DefaultBackgroundId);
            foreach (var entry in backgrounds)
            {
                if (entry.key == MovementRange.Id ? !Resources.Load<GameObject>(entry.Path) :
                    Resources.Load<UnityEngine.Object>(entry.Path) is not (Texture2D or Material or GameObject))
                    throw new InvalidOperationException($"内置背景资源无法加载：{entry.displayName}");
            }
            AvatarDefaultIdleBaker.Bake();
            var outputOverride = Environment.GetEnvironmentVariable("KATARUNE_AVATAR_BUILD_OUTPUT");
            var outputPath = string.IsNullOrEmpty(outputOverride) ? Path.GetFullPath(Path.Combine(
                Application.dataPath,
                "..",
                "Builds",
                "Windows-v1",
                "KataruneAvatar.exe")) : Path.GetFullPath(outputOverride);
            var outputDirectory = Path.GetDirectoryName(outputPath);
            if (string.IsNullOrEmpty(outputDirectory)) throw new InvalidOperationException("The build output directory could not be resolved.");

            Directory.CreateDirectory(outputDirectory);
            ConfigurePlayer();
            // Strip the release player without changing the Editor's development setting.
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.Medium);
            ConfigureTransparentUrp();
            ConfigureAvatarRenderingAssets();
            PreserveRuntimeShaders();
            var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            if (scenes.Length == 0) throw new InvalidOperationException("At least one enabled scene is required for the avatar build.");

            // Resolve the actual startup scene on a clean import before stripping.
            var scene = EditorSceneManager.OpenScene(scenes[0]);
            var components = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true)).ToArray();
            if (components.Any(component => !component) || !components.OfType<AvatarSceneRig>().Any() || !components.OfType<AvatarWindow>().Any())
                throw new InvalidOperationException("Avatar startup scene has missing scripts or required components.");

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = outputPath,
                target = BuildTarget.StandaloneWindows64,
                extraScriptingDefines = Distribution ? Array.Empty<string>() : new[] { "KATARUNE_OFFLINE_CAPTURE" },
                options = BuildOptions.None,
            });
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException($"Avatar build failed with result {report.summary.result} and {report.summary.totalErrors} errors.");
            }
            if (!Distribution) CopyLocalMotionPacks(outputDirectory);
            var motionConfig = MotionDefaults.ConfigPath(outputDirectory);
            Directory.CreateDirectory(Path.GetDirectoryName(motionConfig));
            if (!File.Exists(motionConfig))
                File.Copy("Assets/Katarune/Resources/OriginalMotionDefaults.json", motionConfig);
            File.WriteAllText(Path.Combine(outputDirectory, "app-version.txt"), PlayerSettings.bundleVersion + "\n");
            Debug.Log($"KATARUNE_AVATAR_BUILD_READY path={outputPath} bytes={report.summary.totalSize}");
        }

        private static void CopyLocalMotionPacks(string outputDirectory)
        {
            var destination = Path.Combine(outputDirectory, "MotionPacks");
            Directory.CreateDirectory(destination);
            if (!Directory.Exists(AvatarMotionPacks.DefaultDirectory)) return;
            foreach (var pack in Directory.GetFiles(AvatarMotionPacks.DefaultDirectory, "*" + AvatarMotionPacks.Extension))
                File.Copy(pack, Path.Combine(destination, Path.GetFileName(pack)), true);
        }

        public static void ConfigureAvatarRenderingAssets()
        {
            EnsureDefaultVisualProfile();
            EnsureMToonOutlineFeature("Assets/Settings/PC_Renderer.asset");
            EnsureMToonOutlineFeature("Assets/Settings/Mobile_Renderer.asset");
            AssetDatabase.SaveAssets();
            Debug.Log("KATARUNE_AVATAR_RENDERING_ASSETS_READY");
        }

        private static void EnsureDefaultVisualProfile()
        {
            const string resourcesFolder = "Assets/Katarune/Resources";
            const string profilePath = resourcesFolder + "/AvatarVisualProfile.asset";
            if (!AssetDatabase.IsValidFolder(resourcesFolder))
            {
                AssetDatabase.CreateFolder("Assets/Katarune", "Resources");
            }
            if (AssetDatabase.LoadAssetAtPath<AvatarVisualProfile>(profilePath) != null) return;

            var profile = ScriptableObject.CreateInstance<AvatarVisualProfile>();
            profile.name = "AvatarVisualProfile";
            AssetDatabase.CreateAsset(profile, profilePath);
        }

        private static void EnsureMToonOutlineFeature(string rendererDataPath)
        {
            var rendererData = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(rendererDataPath)
                ?? throw new InvalidOperationException($"URP renderer data was not found: {rendererDataPath}");
            if (rendererData.rendererFeatures.Any(feature => feature is MToonOutlineRenderFeature)) return;

            var outlineFeature = ScriptableObject.CreateInstance<MToonOutlineRenderFeature>();
            outlineFeature.name = "MToon Outline";
            outlineFeature.Create();
            AssetDatabase.AddObjectToAsset(outlineFeature, rendererData);
            rendererData.rendererFeatures.Add(outlineFeature);
            EditorUtility.SetDirty(rendererData);
        }

        private static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "Katarune";
            PlayerSettings.productName = Distribution ? "Katarune Avatar Desktop V1" : "Katarune Avatar V1";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.resizableWindow = false;
            PlayerSettings.allowFullscreenSwitch = false;
            PlayerSettings.runInBackground = true;
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;
            PlayerSettings.useFlipModelSwapchain = false;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(
                BuildTarget.StandaloneWindows64,
                new[] { GraphicsDeviceType.Direct3D11 });
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "app.katarune.avatar");
        }

        internal static void PreserveRuntimeShaders()
        {
            var shaderNames = new[]
            {
                "VRM10/Universal Render Pipeline/MToon10",
                "UniGLTF/UniUnlit",
                "Universal Render Pipeline/Lit",
                "Universal Render Pipeline/Unlit",
                NativeToonStudy.ToonShader,
                NativeToonStudy.IrisShader,
                NativeToonStudy.EffectShader,
                "Hidden/Katarune/Study/NativeHighlight",
            };
            var graphicsSettings = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            var shaders = graphicsSettings.FindProperty("m_AlwaysIncludedShaders")
                ?? throw new InvalidOperationException("Unity GraphicsSettings no longer exposes m_AlwaysIncludedShaders.");
            foreach (var shaderName in shaderNames)
            {
                var shader = Shader.Find(shaderName)
                    ?? throw new InvalidOperationException($"Required runtime shader was not found: {shaderName}");
                var isIncluded = Enumerable.Range(0, shaders.arraySize)
                    .Any(index => shaders.GetArrayElementAtIndex(index).objectReferenceValue == shader);
                if (isIncluded) continue;
                var index = shaders.arraySize;
                shaders.InsertArrayElementAtIndex(index);
                shaders.GetArrayElementAtIndex(index).objectReferenceValue = shader;
            }
            graphicsSettings.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        private static void ConfigureTransparentUrp()
        {
            var pipelineGuids = AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset");
            if (pipelineGuids.Length == 0)
            {
                throw new InvalidOperationException("No Universal Render Pipeline asset was found.");
            }

            foreach (var guid in pipelineGuids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
                // Transparent output still sets Camera.allowHDR to false. Only
                // the opt-in PC character baseline requests an HDR buffer.
                pipeline.supportsHDR = path == "Assets/Settings/PC_RPAsset.asset";
                if (pipeline.supportsHDR) pipeline.hdrColorBufferPrecision = HDRColorBufferPrecision._64Bits;

                var serialized = new SerializedObject(pipeline);
                var alphaProcessing = serialized.FindProperty("m_AllowPostProcessAlphaOutput")
                    ?? throw new InvalidOperationException($"URP asset has no Alpha Processing setting: {path}");
                alphaProcessing.boolValue = true;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(pipeline);
            }

            AssetDatabase.SaveAssets();
        }

    }
}
