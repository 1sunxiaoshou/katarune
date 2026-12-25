using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
namespace Katarune.Avatar.Tests
{
    public sealed class AvatarModelFramingTests
    {
        [UnityTest]
        public IEnumerator PostProcessingKeepsTransparentPixelsAroundBrightGeometry()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Requires a graphics device for the HDR render target.");
            var rig = new GameObject("Alpha camera").AddComponent<AvatarSceneRig>();
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            Texture2D frame = null;
            try
            {
                rig.Configure(true);
                rig.SetBackground("apricot-room", cube);
                rig.SetPresentationMode(true, "center");
                cube.GetComponent<Renderer>().sharedMaterial = material;
                material.SetColor("_BaseColor", Color.white * 4f);
                rig.ApplyVideo(new AvatarVideoSettings());
                yield return null;
                var camera = rig.GetComponent<Camera>();
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = 1;
                camera.aspect = 1;
                camera.backgroundColor = Color.clear;
                camera.transform.SetPositionAndRotation(Vector3.back * 3, Quaternion.identity);
                cube.transform.position = Vector3.zero;
                frame = AvatarSpeechCapture.RenderCamera(camera, 64, 64, true);
                Assert.That(frame.GetPixel(32, 32).a, Is.EqualTo(1f));
                Assert.That(frame.GetPixel(12, 32), Is.EqualTo(Color.clear));
            }
            finally
            {
                if (frame) UnityEngine.Object.Destroy(frame);
                UnityEngine.Object.Destroy(material);
                UnityEngine.Object.Destroy(rig.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator CameraPostProcessingFollowsVideoSwitchAcrossScenesWithoutAnAvatar()
        {
            var rig = new GameObject("World camera").AddComponent<AvatarSceneRig>();
            var world = new GameObject("Test world");
            try
            {
                rig.Configure(true);
                var camera = rig.GetComponent<Camera>();
                Assert.That(rig.PostProcessingActive && camera.allowHDR, Is.True, "Empty desktop");
                rig.ApplyVideo(new AvatarVideoSettings { postProcessing = false });
                rig.SetBackground("apricot-room", world);
                rig.SetPresentationMode(true, "center");
                yield return null;
                Assert.That(rig.PostProcessingActive || camera.allowHDR, Is.False, "World honors off");
                Assert.That(rig.SceneType, Is.EqualTo(AvatarSceneType.World));
                rig.ApplyVideo(new AvatarVideoSettings { postProcessing = true });
                Assert.That(rig.PostProcessingActive && camera.allowHDR, Is.True);
                rig.SetBackground("film");
                yield return null;
                Assert.That(rig.PostProcessingActive && camera.allowHDR, Is.True, "Screen background");
                Assert.That(rig.SceneType, Is.EqualTo(AvatarSceneType.Stage));
                rig.SetPresentationMode(false, "center");
                yield return null;
                Assert.That(rig.PostProcessingActive && camera.allowHDR, Is.True, "Back to desktop");
                rig.enabled = false;
                Assert.That(rig.PostProcessingActive || camera.allowHDR, Is.False);
                rig.enabled = true;
                Assert.That(rig.PostProcessingActive && camera.allowHDR, Is.True, "Re-enabled camera rig");
            }
            finally
            {
                UnityEngine.Object.Destroy(rig.gameObject);
                if (world) UnityEngine.Object.Destroy(world);
            }
        }

        [UnityTest]
        public IEnumerator StudioPreservesSunColorAndRestoresLightingOnSwitchAndDisable()
        {
            var previousSun = RenderSettings.sun;
            var ambient = RenderSettings.ambientLight;
            var source = new GameObject("Studio test sun").AddComponent<Light>();
            var rig = new GameObject("Studio camera").AddComponent<AvatarSceneRig>();
            var native = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var other = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                source.type = LightType.Directional;
                source.color = new Color(.68f, .8f, 1f);
                source.intensity = .55f;
                RenderSettings.sun = source;
                var initial = source.color;
                native.AddComponent<OriginalAvatarBinding>();
                rig.Configure(true);
                rig.Frame(native);
                yield return null;
                Assert.That(source.color, Is.EqualTo(initial));
                Assert.That(source.intensity, Is.Not.EqualTo(.55f));
                rig.Frame(other);
                yield return null;
                Assert.That(source.color, Is.EqualTo(initial));
                Assert.That(source.intensity, Is.EqualTo(.55f));
                Assert.That(RenderSettings.ambientLight, Is.EqualTo(ambient));
                rig.Frame(native);
                yield return null;
                rig.enabled = false;
                Assert.That(source.color, Is.EqualTo(initial));
                Assert.That(source.intensity, Is.EqualTo(.55f));
                Assert.That(RenderSettings.ambientLight, Is.EqualTo(ambient));
            }
            finally
            {
                UnityEngine.Object.Destroy(rig.gameObject);
                RenderSettings.sun = previousSun;
                RenderSettings.ambientLight = ambient;
                UnityEngine.Object.Destroy(source.gameObject);
                UnityEngine.Object.Destroy(native);
                UnityEngine.Object.Destroy(other);
            }
        }

        [Serializable] class Measurement { public string name; public Vector3 center,size,portrait,camera; public float fov; }
        [Serializable] class Report { public List<Measurement> rows=new(); }
        [UnityTest]
        public IEnumerator ModelFramingIsIndependentOfAnimationFormatAndPreparationOrder()
        {
            var folder=Environment.GetEnvironmentVariable("KATARUNE_FRAMING_FIXTURES");
            if(string.IsNullOrEmpty(folder))Assert.Ignore("Set KATARUNE_FRAMING_FIXTURES to native.json and vrma.json package inputs.");
            var native=JsonUtility.FromJson<AvatarCharacterPackage>(File.ReadAllText(Path.Combine(folder,"native.json")));
            var vrma=JsonUtility.FromJson<AvatarCharacterPackage>(File.ReadAllText(Path.Combine(folder,"vrma.json")));
            var reversed=JsonUtility.FromJson<AvatarCharacterPackage>(File.ReadAllText(Path.Combine(folder,"native.json")));Array.Reverse(reversed.actions);
            var empty=new AvatarCharacterPackage { descriptorVersion = 1,id="framing-baseline",model=native.model,actions=Array.Empty<AvatarPackageAction>()};
            var host=new GameObject("Framing regression");var camera=host.AddComponent<Camera>();
            var rig=host.AddComponent<AvatarSceneRig>();rig.Configure(false);rig.enabled=false;
            var visuals=host.AddComponent<AvatarVisualController>();visuals.Configure();
            var motions=host.AddComponent<AvatarMotionController>();motions.Configure();
            var loader=new AvatarModelLoader(visuals,motions);var report=new Report();
            var dance=native.actions.First(a=>a.playback.kind=="performance").playback;
            var track=AvatarDanceCameraTrack.Read(dance.camera.file,dance.camera);
            try
            {
                var packages=new[]{empty,vrma,native,reversed};var names=new[]{"model-only","vrma","native","native-reversed"};
                for(var i=0;i<packages.Length;i++)
                {
                    var task=loader.LoadPackageAsync(packages[i],new AvatarPresentationSettings(false),CancellationToken.None);
                    while(!task.IsCompleted)yield return null;
                    using(var candidate=task.GetAwaiter().GetResult())
                    {
                        var model=candidate.Model;model.Show();rig.ActivateFraming(model.RootTransform,model.Bounds,model.PortraitTarget);
                        var framing=rig.CaptureFraming();rig.SetDanceCameraTrack(track,10f);
                        report.rows.Add(new Measurement {name=names[i],center=model.Bounds.center,size=model.Bounds.size,portrait=framing.PortraitTarget,camera=camera.transform.position,fov=camera.fieldOfView});
                        rig.ClearFraming();model.Hide();
                    }
                    yield return null;
                }
                File.WriteAllText(Path.Combine(folder,"framing-comparison.json"),JsonUtility.ToJson(report,true));
                foreach(var row in report.rows.Skip(1))
                {
                    Assert.That(Vector3.Distance(row.size,report.rows[0].size),Is.LessThan(.0001f),row.name+" must retain model dimensions");
                    Assert.That(Vector3.Distance(row.center,report.rows[0].center),Is.LessThan(.0001f),row.name+" must retain ground/center");
                    Assert.That(Vector3.Distance(row.portrait,report.rows[0].portrait),Is.LessThan(.0001f),row.name+" must retain portrait anchor");
                    Assert.That(Vector3.Distance(row.camera,report.rows[0].camera),Is.LessThan(.0001f),row.name+" must retain authored dance camera position");
                }
            }
            finally { UnityEngine.Object.Destroy(host); }
        }
    }
}
