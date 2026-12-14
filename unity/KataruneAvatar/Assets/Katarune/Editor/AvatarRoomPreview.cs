using System;
using System.IO;
using UniGLTF;
using UniVRM10;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Katarune.Avatar.Editor
{
    // Render through the actual immersive camera rig; keep the packaged model
    // hidden so a contact edge or a gap behind the avatar cannot escape review.
    public static class AvatarRoomPreview
    {
        // -batchmode -executeMethod Katarune.Avatar.Editor.AvatarRoomPreview.Capture
        // This runs in the real runtime scene, but never saves it or any asset.
        public static void Capture()
        {
            if (!Application.isBatchMode)
                throw new InvalidOperationException("Use a batch Editor for a room capture.");
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/AvatarRuntime.unity");
            var output = Path.GetFullPath(Path.Combine(Application.dataPath, "../../..", ".test-dist/room-preview"));
            Directory.CreateDirectory(output);
            var bytes = File.ReadAllBytes(AvatarDefaultAssets.EditorModelPath(Application.dataPath));
            var model = Vrm10.LoadBytesAsync(bytes, canLoadVrm0X: false, showMeshes: false,
                awaitCaller: new ImmediateCaller(), materialGenerator: new UrpVrm10MaterialDescriptorGenerator())
                .GetAwaiter().GetResult();
            var root = new GameObject("Room preview");
            try
            {
                var camera = root.AddComponent<Camera>();
                camera.fieldOfView = 30f;
                var rig = root.AddComponent<AvatarSceneRig>();
                rig.Configure(true);
                rig.Frame(model.gameObject);
                rig.SetBackground("apricot-room");
                foreach (var renderer in Resources.Load<GameObject>(AvatarBackgroundCatalog.Find("apricot-room").Path)
                             .GetComponentsInChildren<MeshRenderer>(true))
                {
                    var material = renderer.sharedMaterial;
                    if (material == null || ShaderUtil.ShaderHasError(material.shader))
                        throw new InvalidOperationException($"Invalid material on {renderer.name}");
                    if (material.HasProperty("_BaseMap") && material.mainTexture is Texture2D atlas)
                        Debug.Log($"ROOM_ATLAS {atlas.name}: {atlas.width}x{atlas.height} / {atlas.format}, mips={atlas.mipmapCount}");
                }
                Debug.Log($"ROOM_REFERENCE {GraphicsSettings.currentRenderPipeline} / {QualitySettings.activeColorSpace}");
                foreach (var lamp in UnityEngine.Object.FindObjectsByType<ApricotLamp>(FindObjectsSortMode.None)) lamp.Refresh();
                var rp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                int samples = camera.allowMSAA && rp != null ? rp.msaaSampleCount : 1;
                Debug.Log($"ROOM_MSAA {samples}");
                foreach (var view in new[] { "fullbody", "center", "closeup", "side", "overhead", "reverse", "portrait" })
                {
                    bool portrait = view == "portrait";
                    rig.SetDesktopPose(view == "reverse" ? 180f : 18f, 4f);
                    AvatarSceneRig.ConfigurePhysicalProjection(camera, portrait ? 9f / 16f : 16f / 9f);
                    rig.SetPresentationMode(true, view == "reverse" || portrait ? "fullbody" : view);
                    rig.AdvancePresentation(1f);
                    root.GetComponent<AvatarImmersiveBackdrop>().Advance(1f);
                    if (view == "fullbody") CaptureLighting(camera, output, samples);
                    SaveComposite(camera, samples, Path.Combine(output, view + ".png"),
                        portrait ? 1080 : 1920, portrait ? 1920 : 1080);
                }

                // Test the opaque and transparent layers with the same MSAA
                // setup as AvatarLiveOutput. No desktop window is created.
                var runtime = model.GetComponent<RuntimeGltfInstance>();
                runtime.EnableUpdateWhenOffscreen();
                runtime.ShowMeshes();
                foreach (var yaw in new[] { 18, 90, 135, 180, 235, 270 })
                {
                    rig.SetDesktopPose(yaw, 4f);
                    AvatarSceneRig.ConfigurePhysicalProjection(camera, 16f / 9f);
                    rig.SetPresentationMode(true, "fullbody");
                    rig.AdvancePresentation(1f);
                    root.GetComponent<AvatarImmersiveBackdrop>().Advance(1f);
                    SaveComposite(camera, samples, Path.Combine(output, "orbit-" + yaw + ".png"));
                    if (yaw == 18 && Array.IndexOf(Environment.GetCommandLineArgs(), "-roomTiming") >= 0)
                        ProbeCosts(camera, samples);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(model.gameObject);
            }
        }

        private static void CaptureLighting(Camera camera, string output, int samples)
        {
            var sun = RenderSettings.sun;
            if (!sun) throw new InvalidOperationException("Runtime sun was not loaded.");
            var lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            var lamps = UnityEngine.Object.FindObjectsByType<ApricotLamp>(FindObjectsSortMode.None);
            var key = Array.Find(lights, light => light.name == "Apricot window daylight");
            var ceiling = Array.Find(lights, light => light.name == "Heartstrings light");
            var meshes = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            var chair = Array.Find(meshes, part => part.sharedMaterial && part.sharedMaterial.name == "Chair");
            if (!key || !ceiling || !chair || lamps.Length != 3) throw new InvalidOperationException("Missing room lighting or test chair.");
            foreach (var light in lights)
                Debug.Log($"ROOM_LIGHT {light.name} {light.type} {light.intensity} {light.shadows} {light.renderingLayerMask}");
            foreach (var mesh in meshes)
            {
                if (!mesh.sharedMaterial || !mesh.sharedMaterial.HasProperty("_Breeze")) continue;
                var block = new MaterialPropertyBlock();
                mesh.GetPropertyBlock(block);
                block.SetFloat("_Breeze", 0f);
                mesh.SetPropertyBlock(block);
            }
            void Snapshot(string name)
            {
                foreach (var lamp in lamps) lamp.Refresh();
                SaveComposite(camera, samples, Path.Combine(output, name + ".png"));
            }
            var rotation = sun.transform.rotation;
            var shadows = key.shadows;
            var indirectShadows = ceiling.shadows;
            var position = chair.transform.localPosition;
            var caster = chair.shadowCastingMode;
            try
            {
                // Bring up URP before checking SupportsRenderRequest, without
                // exporting a misleading, still-cold single-sample frame.
                var warm = RenderTexture.GetTemporary(1920, 1080, 24,
                    RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, samples);
                var previousTarget = camera.targetTexture;
                try
                {
                    camera.targetTexture = warm;
                    camera.Render();
                }
                finally
                {
                    camera.targetTexture = previousTarget;
                    RenderTexture.ReleaseTemporary(warm);
                }
                Snapshot("lights-on");
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "-roomTiming") >= 0)
                {
                    SaveComposite(camera, 1, Path.Combine(output, "aa-single.png"));
                    SaveComposite(camera, samples, Path.Combine(output, "aa-720.png"), 1280, 720);
                    SaveComposite(camera, samples, Path.Combine(output, "aa-1440.png"), 2560, 1440);
                    SaveComposite(camera, samples, Path.Combine(output, "aa-hq.png"), 1920, 1080, 2);
                    SaveComposite(camera, 8, Path.Combine(output, "aa-eight.png"));
                }
                ceiling.shadows = LightShadows.None;
                Snapshot("ceiling-no-shadow");
                ceiling.shadows = indirectShadows;
                foreach (var light in lights) if (light.type == LightType.Point) light.enabled = false;
                Snapshot("practicals-off");
                foreach (var light in lights) if (light.type == LightType.Point) light.enabled = true;
                ceiling.enabled = false;
                Snapshot("ceiling-off");
                ceiling.enabled = true;
                sun.transform.rotation = Quaternion.Euler(53f, -44f, 0);
                Snapshot("sun-turned");
                sun.transform.rotation = rotation;
                foreach (var light in lights) if (light.type == LightType.Point || light == ceiling) light.enabled = false;
                Snapshot("lamps-off");
                foreach (var light in lights) if (light.type == LightType.Point || light == ceiling) light.enabled = true;
                key.enabled = false;
                Snapshot("window-off");
                key.enabled = true;
                key.shadows = LightShadows.None;
                Snapshot("shadows-off");
                key.shadows = shadows;

                // Only the shadow map sees this existing prop. Any difference
                // between these frames has to come from the moving projection.
                chair.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                chair.transform.localPosition = new Vector3(-.91f, 1.16f, 1.52f);
                Snapshot("caster-left");
                chair.transform.localPosition += Vector3.right * .56f;
                Snapshot("caster-right");
            }
            finally
            {
                chair.shadowCastingMode = caster;
                chair.transform.localPosition = position;
                sun.transform.rotation = rotation;
                key.enabled = true;
                key.shadows = shadows;
                ceiling.shadows = indirectShadows;
                foreach (var mesh in meshes)
                    if (mesh.sharedMaterial && mesh.sharedMaterial.HasProperty("_Breeze"))
                        mesh.SetPropertyBlock(null);
                foreach (var light in lights) if (light.type == LightType.Point || light == ceiling) light.enabled = true;
                foreach (var lamp in lamps) lamp.Refresh();
            }
        }

        // Editor wall time including a GPU fence and readback, not game FPS.
        private static void ProbeCosts(Camera camera, int samples)
        {
            const int width = 1920, height = 1080;
            var output = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            var probe = new Texture2D(1, 1, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            var previousTarget = camera.targetTexture;
            var enabled = camera.enabled;
            var lights = Array.FindAll(UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None),
                light => light.type == LightType.Spot && light.shadows != LightShadows.None);
            var old = Array.ConvertAll(lights, light => light.shadows);
            void Measure(string mode, int aa, int scale = 1)
            {
                var target = RenderTexture.GetTemporary(width * scale, height * scale, 24,
                    RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, aa);
                try
                {
                    for (int i = 0; i < lights.Length; i++)
                        lights[i].shadows = mode == "no-shadows" ? LightShadows.None : old[i];
                    target.filterMode = FilterMode.Bilinear;
                    camera.targetTexture = target;
                    var request = new RenderPipeline.StandardRequest { destination = target };
                    var times = new double[15];
                    var watch = new System.Diagnostics.Stopwatch();
                    for (int i = -5; i < times.Length; i++)
                    {
                        watch.Restart();
                        RenderPipeline.SubmitRenderRequest(camera, request);
                        Graphics.Blit(target, output);
                        RenderTexture.active = output;
                        probe.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
                        watch.Stop();
                        if (i >= 0) times[i] = watch.Elapsed.TotalMilliseconds;
                    }
                    Array.Sort(times);
                    Debug.Log($"ROOM_PROBE {mode} {target.width}x{target.height} MSAA={target.antiAliasing} n=15 median_ms={times[7]:F3} p90_ms={times[13]:F3}");
                }
                finally
                {
                    camera.targetTexture = previousTarget;
                    RenderTexture.ReleaseTemporary(target);
                }
            }
            try
            {
                camera.enabled = false;
                Measure("warm", samples);
                Measure("no-shadows", samples);
                Measure("single", 1);
                Measure("normal", samples);
                Measure("eight", 8);
                Measure("double", samples, 2);
                Measure("normal", samples);
            }
            finally
            {
                for (int i = 0; i < lights.Length; i++) lights[i].shadows = old[i];
                RenderTexture.active = previous;
                camera.enabled = enabled;
                UnityEngine.Object.DestroyImmediate(probe);
                RenderTexture.ReleaseTemporary(output);
            }
        }

        // Match AvatarLiveOutput: offscreen URP StandardRequest, multisampled
        // scene, single-sample alpha-preserving resolve, then the readback.
        private static void SaveComposite(Camera camera, int samples, string path,
            int width = 1920, int height = 1080, int scale = 1)
        {
            var target = RenderTexture.GetTemporary(width * scale, height * scale, 24,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, samples);
            var resolved = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var prior = RenderTexture.active;
            var previousTarget = camera.targetTexture;
            var wasEnabled = camera.enabled;
            try
            {
                target.filterMode = FilterMode.Bilinear;
                camera.targetTexture = target;
                camera.aspect = width / (float)height;
                var request = new RenderPipeline.StandardRequest { destination = target };
                if (!RenderPipeline.SupportsRenderRequest(camera, request))
                    throw new InvalidOperationException("No URP support for this camera target.");
                camera.enabled = false;
                RenderPipeline.SubmitRenderRequest(camera, request);
                // At exactly 2x the centre of each bilinear footprint falls
                // between four adjacent source samples in linear colour space.
                Graphics.Blit(target, resolved);
                RenderTexture.active = resolved;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
                var pixels = image.GetRawTextureData();
                int alphaHoles = 0;
                for (int i = 3; i < pixels.Length; i += 4)
                    if (pixels[i] < 255) ++alphaHoles;
                Debug.Log($"ROOM_RESOLVE {Path.GetFileName(path)} {target.width}x{target.height}/{target.antiAliasing}xAA to {width}x{height} sRGB={target.sRGB} alpha-holes={alphaHoles}");
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = prior;
                camera.targetTexture = previousTarget;
                camera.enabled = wasEnabled;
                UnityEngine.Object.DestroyImmediate(image);
                RenderTexture.ReleaseTemporary(resolved);
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}
