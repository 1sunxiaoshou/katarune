using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Katarune.Avatar.Tests
{
    public sealed class AvatarImmersiveTests
    {
        [Test]
        public void ScreenSizeRefreshPreservesLiveProjectionAndResumesDesktopProjectionAfterStop()
        {
            var cameraObject = new GameObject("Live resize test camera");
            var camera = cameraObject.AddComponent<Camera>();
            var rig = cameraObject.AddComponent<AvatarSceneRig>();
            var avatar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                rig.Configure(true);
                rig.Frame(avatar);
                var screenAspect = Screen.width / Mathf.Max(1f, Screen.height);
                var outputAspect = screenAspect < 1f ? 16f / 9f : 9f / 16f;
                AvatarSceneRig.ConfigurePhysicalProjection(camera, outputAspect);
                var outputSensor = camera.sensorSize;
                var previousScreenSize = typeof(AvatarSceneRig).GetField("_lastScreenSize", BindingFlags.Instance | BindingFlags.NonPublic);
                var lateUpdate = typeof(AvatarSceneRig).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(previousScreenSize, Is.Not.Null);
                Assert.That(lateUpdate, Is.Not.Null);
                rig.LiveOutputActive = true;
                // Simulate a pending native-window size change without changing the Editor's own resolution.
                previousScreenSize.SetValue(rig, new Vector2Int(-1, -1));
                lateUpdate.Invoke(rig, null);
                Assert.That(camera.aspect, Is.EqualTo(outputAspect).Within(.001f));
                Assert.That(camera.sensorSize, Is.EqualTo(outputSensor));
                rig.LiveOutputActive = false;
                previousScreenSize.SetValue(rig, new Vector2Int(-1, -1));
                lateUpdate.Invoke(rig, null);
                Assert.That(camera.aspect, Is.EqualTo(screenAspect).Within(.001f),
                    "The desktop camera must follow its window again once live output stops.");
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(avatar);
            }
        }

        [Test]
        public void PresetsBlendFromCurrentCameraAndRestoreDesktopComposition()
        {
            var cameraObject = new GameObject("Immersive test camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 30f;
            var rig = cameraObject.AddComponent<AvatarSceneRig>();
            var avatar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            avatar.transform.localScale = new Vector3(.7f, 2f, .4f);
            try
            {
                rig.Configure(true);
                var bounds = rig.Frame(avatar);
                rig.SetDesktopPose(25f, 4f);
                rig.AdvanceShowcaseMotion(1f);
                var original = rig.CaptureFraming();
                rig.SetPresentationMode(true, "overhead");
                Assert.That(camera.transform.position, Is.EqualTo(original.CameraPosition));
                rig.AdvancePresentation(.45f);
                Assert.That(Vector3.Distance(camera.transform.position, original.CameraPosition), Is.GreaterThan(.01f));
                rig.AdvancePresentation(.45f);
                var overhead = camera.transform.position;
                Assert.That(camera.lensShift, Is.EqualTo(Vector2.zero));
                Assert.That(overhead.y, Is.GreaterThan(bounds.center.y));
                var center = camera.WorldToViewportPoint(bounds.center);
                Assert.That(center.x, Is.EqualTo(.5f).Within(.01f));
                Assert.That(center.y, Is.GreaterThan(.25f).And.LessThan(.5f));
                rig.SetPresentationMode(true, "closeup");
                rig.AdvancePresentation(.2f);
                var interrupted = camera.transform.position;
                rig.SetPresentationMode(true, "center");
                Assert.That(camera.transform.position, Is.EqualTo(interrupted));
                rig.AdvancePresentation(.9f);
                rig.SetPresentationMode(false, "center");
                rig.AdvancePresentation(.9f);
                Assert.That(Vector3.Distance(camera.transform.position, original.CameraPosition), Is.LessThan(.001f));
                Assert.That(Quaternion.Angle(camera.transform.rotation, original.CameraRotation), Is.LessThan(.01f));
                Assert.That(camera.lensShift, Is.EqualTo(original.CameraLensShift));
                Assert.That(camera.fieldOfView, Is.EqualTo(original.CameraFieldOfView).Within(.001f));
                Assert.That(rig.DesktopYaw, Is.EqualTo(25f));
                Assert.That(rig.DesktopCenter, Is.EqualTo(new Vector2(.78f,.5f)));
                Assert.That(rig.DesktopHeight, Is.EqualTo(.65f));
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(avatar);
            }
        }

        [Test]
        public void PortraitCloseupFramesTheFaceInsteadOfFittingTheFullArmSpan()
        {
            var cameraObject = new GameObject("Portrait crop camera");
            var camera = cameraObject.AddComponent<Camera>();
            var rig = cameraObject.AddComponent<AvatarSceneRig>();
            var avatar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            avatar.transform.localScale = new Vector3(2f, 2f, .1f);
            try
            {
                rig.Configure(true);
                var bounds = rig.Frame(avatar);
                AvatarSceneRig.ConfigurePhysicalProjection(camera, 9f / 16f);
                rig.SetPresentationMode(true, "fullbody"); rig.AdvancePresentation(1f);
                var fullbodyDistance = Vector3.Distance(camera.transform.position, bounds.center);
                rig.SetPresentationMode(true, "closeup"); rig.AdvancePresentation(1f);
                Assert.That(Vector3.Distance(camera.transform.position, bounds.center), Is.LessThan(fullbodyDistance * .5f));
                var eye = bounds.min + new Vector3(bounds.extents.x, bounds.size.y * .73f, bounds.extents.z);
                var eyeInFrame = camera.WorldToViewportPoint(eye);
                Assert.That(eyeInFrame.x, Is.EqualTo(.5f).Within(.01f));
                Assert.That(eyeInFrame.y, Is.InRange(.5f, .85f));
            }
            finally { Object.DestroyImmediate(cameraObject); Object.DestroyImmediate(avatar); }
        }

        [Test]
        public void BackgroundResourcesAreIncludedAndShaderCompiles()
        {
            foreach (var entry in AvatarBackgroundCatalog.Entries)
            {
                var content = Resources.Load<Object>(entry.Path);
                Assert.That(content, Is.Not.Null, entry.key);
                Assert.That(entry.SceneType == AvatarSceneType.World, Is.EqualTo(content is GameObject), entry.key);
            }
            var film = Resources.Load<Material>(AvatarBackgroundCatalog.Find("film").Path);
            Assert.That(film, Is.Not.Null);
            Assert.That(ShaderUtil.ShaderHasError(film.shader), Is.False);
            Assert.That(Resources.Load<Object>(AvatarBackgroundCatalog.Find("cloud-observatory").Path), Is.TypeOf<Texture2D>());
        }

        [Test]
        public void LakesideBedroomLoadsWithoutAnotherCameraOrAvatar()
        {
            var room = Resources.Load<GameObject>(AvatarBackgroundCatalog.Find("apricot-room").Path);
            Assert.That(room, Is.Not.Null);
            Assert.That(room.GetComponentsInChildren<Camera>(true), Is.Empty);
            Assert.That(room.GetComponentsInChildren<Animator>(true), Is.Empty);
            var meshes = room.GetComponentsInChildren<MeshRenderer>(true);
            Assert.That(meshes, Is.Not.Empty);
            foreach (var mesh in meshes)
            {
                Assert.That(mesh.GetComponent<MeshFilter>().sharedMesh, Is.Not.Null, mesh.name);
                foreach (var material in mesh.sharedMaterials)
                {
                    Assert.That(material, Is.Not.Null, mesh.name);
                    Assert.That(ShaderUtil.ShaderHasError(material.shader), Is.False, mesh.name);
                    Assert.That(material.renderQueue, Is.LessThan(2501), mesh.name);
                }
            }
        }

        // Windows composites the Player using its framebuffer alpha. A translucent
        // layer over an opaque room must change RGB without punching through to Windows.
        [TestCase("Voile")]
        [TestCase("Shadow34")]
        public void RoomLayerKeepsOpaqueDestinationAlpha(string name)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Requires a graphics device for RGBA readback.");
            var material = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Katarune/ApricotRoom/Room/{name}.mat");
            Assert.That(material, Is.Not.Null);
            var target = RenderTexture.GetTemporary(32, 32, 0, RenderTextureFormat.ARGB32);
            var pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            var stage = Shader.GetGlobalVector("_KataruneStage");
            try
            {
                Shader.SetGlobalVector("_KataruneStage", new Vector4(0, 0, 0, 1));
                using var draw = new UnityEngine.Rendering.CommandBuffer();
                draw.SetRenderTarget(target);
                draw.ClearRenderTarget(true, true, Color.blue);
                draw.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.identity);
                draw.DrawMesh(Resources.GetBuiltinResource<Mesh>("Quad.fbx"),
                    Matrix4x4.Translate(Vector3.forward * .5f), material, 0, 0);
                Graphics.ExecuteCommandBuffer(draw);
                RenderTexture.active = target;
                pixel.ReadPixels(new Rect(16, 16, 1, 1), 0, 0);
                Color32 sample = pixel.GetPixel(0, 0);
                Assert.That(sample.r, Is.InRange(1, 254), "Expected a blended layer.");
                Assert.That(sample.a, Is.EqualTo(255), name);
            }
            finally
            {
                Shader.SetGlobalVector("_KataruneStage", stage);
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixel);
            }
        }

        [Test]
        public void ImmersiveInputKeepsControlsExcludedFromFullScreenHitArea()
        {
            var screen = new AvatarWindow.Rectangle { x = -1920, y = 0, width = 1920, height = 1080 };
            var capsule = new AvatarWindow.Rectangle { x = -400, y = 900, width = 240, height = 64 };
            Assert.That(AvatarWindow.IsInControlArea(-1000, 400, screen, new[] { capsule }), Is.True);
            Assert.That(AvatarWindow.IsInControlArea(-350, 930, screen, new[] { capsule }), Is.False);
            Assert.That(AvatarWindow.IsInControlArea(10, 400, screen, new[] { capsule }), Is.False);
        }
    }
}
