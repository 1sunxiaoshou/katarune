using NUnit.Framework;
using UnityEngine;

namespace Katarune.Avatar.Tests
{
    public sealed class AvatarSceneRigTests
    {
        [Test]
        public void FrameScanDetectsIsolatedFlashesWithoutCountingAlphaOrLeakingBetweenActions()
        {
            var image = new Texture2D(2, 1, TextureFormat.RGBA32, false);
            var scan = new AvatarFrameScan(2);
            void Frame(byte value)
            {
                image.SetPixels32(new[] { new Color32(value, 10, 0, 255), new Color32(0, 0, 0, value) });
                scan.Push(image);
            }
            try
            {
                Frame(10); Frame(255); Frame(10);
                Assert.That(scan.Metrics.delta.frame, Is.EqualTo(2));
                Assert.That(scan.Metrics.delta.changed, Is.EqualTo(1));
                Assert.That(scan.Metrics.reversal.frame, Is.EqualTo(2));
                Assert.That(scan.Metrics.reversal.changed, Is.EqualTo(1));
                scan.Reset();
                Frame(200); Frame(200); Frame(10); Frame(10);
                Assert.That(scan.Metrics.count, Is.EqualTo(4));
                Assert.That(scan.Metrics.delta.frame, Is.EqualTo(3));
                Assert.That(scan.Metrics.reversal.changed, Is.Zero);
            }
            finally { Object.DestroyImmediate(image); }
        }

        [TestCase("Hidden/Katarune/SceneUI", "Resolve")]
        [TestCase("Hidden/Katarune/SceneUI", "ResolveDistorted")]
        [TestCase("Hidden/Katarune/KazePostProcess", "ColorGrading")]
        [TestCase("Hidden/Katarune/KazePostProcess", "DesktopResolve")]
        public void DesktopPremultipliesDisplayColorOnceAndPreservesCoverage(string shader, string passName)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Requires GPU readback.");
            var material = new Material(Shader.Find(shader));
            var source = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var pixel = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var saved = RenderTexture.active;
            var target = RenderTexture.GetTemporary(8, 8, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            try
            {
                int pass = material.FindPass(passName);
                Assert.That(pass, Is.GreaterThanOrEqualTo(0));
                material.SetTexture("_BlitTexture", source);
                material.SetTexture("_BloomTextureA", Texture2D.blackTexture);
                material.SetTexture("_DistortionVectorsTexture", Texture2D.whiteTexture);
                material.SetVector("_BlitScaleBias", new Vector4(1, 1, 0, 0));
                material.SetFloat("_Exposure", 1);
                material.SetFloat("_Contrast", 1);
                material.SetFloat("_Saturation", 1);

                Color Draw(bool desktop)
                {
                    material.SetFloat("_DesktopOutput", desktop ? 1 : 0);
                    RenderTexture.active = target;
                    GL.Clear(false, true, Color.magenta);
                    Assert.IsTrue(material.SetPass(pass));
                    Graphics.DrawProceduralNow(MeshTopology.Triangles, 3);
                    pixel.ReadPixels(new Rect(4, 4, 1, 1), 0, 0);
                    return pixel.GetPixel(0, 0);
                }

                var color = new Color(.42f, .2f, .13f, 1);
                source.SetPixel(0, 0, color);
                source.Apply();
                Color opaque = passName == "DesktopResolve" ? color : Draw(false);
                Assert.That(opaque.r, Is.GreaterThan(.1f));
                foreach (float alpha in new[] { 0f, .25f, .6f, 1f, 1.1f })
                {
                    float coverage = Mathf.Clamp01(alpha);
                    Color input = color * coverage;
                    input.a = alpha;
                    source.SetPixel(0, 0, input);
                    source.Apply();
                    Color output = Draw(true);
                    Assert.That(output.a, Is.EqualTo(coverage).Within(.001f));
                    for (int i = 0; i < 3; i++)
                        Assert.That(output.gamma[i], Is.EqualTo(opaque.gamma[i] * coverage).Within(.002f));
                    if (passName != "DesktopResolve" && coverage > 0)
                    {
                        Color capture = Draw(false);
                        for (int i = 0; i < 3; i++)
                            Assert.That(capture[i], Is.EqualTo(opaque[i]).Within(.002f));
                    }
                }
            }
            finally
            {
                RenderTexture.active = saved;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixel);
                Object.DestroyImmediate(source);
                Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void LocalDirectionWinsAndRemoteEdgesAreConsumedOnce()
        {
            var input = new AvatarMovementInput();
            var pressed = new AvatarMovementInput.Remote { x = 3, z = 4, sprint = true, walkToggleSeq = 1, jumpSeq = 1 };
            input.Receive(pressed, true);
            pressed.sprint = false;
            input.Receive(pressed, true);
            var first = input.Sample(Vector2.left, false, true, false, false);
            Assert.That(first.direction, Is.EqualTo(Vector2.left));
            Assert.That(first.sprint && !first.walk && first.jump);
            input.Receive(pressed, true);
            var next = input.Sample(Vector2.zero, false, false, false, false);
            Assert.That(next.direction.magnitude, Is.EqualTo(1).Within(.0001f));
            Assert.That(next.walk && !next.sprint && !next.jump);
        }

        [Test]
        public void DanceAndLiveSuppressionConsumeEdgesWithoutReplayingOnRelease()
        {
            var input = new AvatarMovementInput();
            input.Receive(new() { z = 1, sprint = true, jumpSeq = 1 }, true);
            input.Suspend();
            input.Receive(new() { sprint = true, jumpSeq = 2, walkToggleSeq = 1 }, false);
            input.Receive(new() { jumpSeq = 2, walkToggleSeq = 1 }, true);
            Assert.That(input.Sample(Vector2.zero, false, false, false, false),
                Is.EqualTo((Vector2.zero, false, false, false)));
            input.Receive(new() { jumpSeq = 3 }, true);
            Assert.That(input.Sample(Vector2.zero, false, false, false, false).jump);
        }

        [TestCase(1800f)]
        [TestCase(-1800f)]
        public void ContinuousOrbitNeverReversesAcrossHalfTurn(float rate)
        {
            var profile = ScriptableObject.CreateInstance<RoomMovementProfile>();
            try
            {
                var heading = new RoomHeading();
                var facing = Quaternion.identity;
                const float dt = .02f;
                for (int i = 1; i <= 60; i++)
                {
                    var direction = Quaternion.Euler(0, rate * dt * Mathf.Min(i, 50), 0) * Vector3.forward;
                    var previous = facing.eulerAngles.y;
                    facing = heading.Advance(profile, facing, new AvatarMoveCommand(direction, false, false, false, localDirection: Vector2.up), false, dt);
                    Assert.That(Mathf.DeltaAngle(previous, facing.eulerAngles.y) * Mathf.Sign(rate),
                        Is.GreaterThanOrEqualTo(-.01f), $"tick {i}");
                }
                Assert.That(Quaternion.Angle(facing, Quaternion.identity), Is.LessThan(.1f));
            }
            finally { Object.DestroyImmediate(profile); }
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void TapTurnsThroughIntermediateHeadingsWhileOrbitRemainsResponsive(int fps)
        {
            var profile = ScriptableObject.CreateInstance<RoomMovementProfile>();
            try
            {
                var dt = 1f / fps;
                foreach (var direction in new[] { Vector3.left, Vector3.right, Vector3.back, Vector3.forward })
                {
                    var pivot = new RoomHeading();
                    var rotation = pivot.Advance(profile, Quaternion.identity,
                        new AvatarMoveCommand(direction, false, false, false), false, dt);
                    Assert.That(Quaternion.Angle(rotation, Quaternion.identity), Is.LessThan(25f));
                    for (var i = 0; i < fps / 3; i++)
                        rotation = pivot.Advance(profile, rotation, new AvatarMoveCommand(Vector3.zero, false, false, false), false, dt);
                    Assert.That(Vector3.Angle(rotation * Vector3.forward, direction), Is.LessThan(.1f));
                }
                var tracker = new RoomHeading();
                var facing = Quaternion.identity;
                float expected = 0f, velocity = 0f;
                for (int i = 1; i <= fps; i++)
                {
                    var yaw = 540f * i * dt;
                    var direction = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                    facing = tracker.Advance(profile, facing,
                        new AvatarMoveCommand(direction, false, false, false), false, dt);
                    expected = Mathf.SmoothDampAngle(expected, yaw, ref velocity, .14f, Mathf.Infinity, dt);
                    Assert.That(Mathf.Abs(Mathf.DeltaAngle(expected, facing.eulerAngles.y)), Is.LessThan(.1f));
                }
                Assert.That(Vector3.Angle(facing * Vector3.forward, Vector3.back), Is.GreaterThan(25f));
            }
            finally { Object.DestroyImmediate(profile); }
        }

        [Test]
        public void RoomOrbitUsesIndependentHorizontalAndVerticalDeceleration()
        {
            var camera = new GameObject("Room camera driver", typeof(Camera));
            try
            {
                var rig = camera.AddComponent<AvatarSceneRig>();
                var first = rig.DriveRoomOrbit(1f, 1f, 1f / 60f);
                Assert.That(first.yaw, Is.InRange(.001f, .99f));
                Assert.That(first.pitch, Is.EqualTo(first.yaw).Within(.001f));
                var release = rig.DriveRoomOrbit(0f, 0f, 1f / 60f);
                Assert.That(release.yaw, Is.LessThan(first.yaw));
                Assert.That(release.pitch, Is.LessThan(release.yaw));
            }
            finally { Object.DestroyImmediate(camera); }
        }

        [Test]
        public void CameraRecenteringFollowsWafflusDirectionPitchAndSpeed()
        {
            Assert.That(AvatarSceneRig.RecenterTime(Vector2.zero, 87, false, 1), Is.Zero);
            Assert.That(AvatarSceneRig.RecenterTime(Vector2.up, 87, false, 1), Is.Zero);
            Assert.That(AvatarSceneRig.RecenterTime(Vector2.down, 79, false, 1), Is.Zero);
            Assert.That(AvatarSceneRig.RecenterTime(Vector2.down, -80, false, 1), Is.EqualTo(.5f));
            Assert.That(AvatarSceneRig.RecenterTime(Vector2.down, 85, true, .25f), Is.EqualTo(16f));
            Assert.That(AvatarSceneRig.RecenterTime(Vector2.left, 80, false, 2), Is.EqualTo(2f));
            Assert.That(AvatarSceneRig.RecenterTime(Vector2.one, 81, false, 1), Is.EqualTo(.3f));
        }

        [Test]
        public void DesktopPanCanMoveCenterOutsideScreenWhileLeavingARecoverableEdge()
        {
            var projected = new Rect(0.3f, 0.2f, 0.4f, 0.6f);
            var screen = new Vector2(1920f, 1080f);

            var lowerLeft = AvatarSceneRig.ClampDesktopCenter(new Vector2(-10f, -10f), projected, screen);
            var upperRight = AvatarSceneRig.ClampDesktopCenter(new Vector2(10f, 10f), projected, screen);

            Assert.That(lowerLeft.x, Is.LessThan(0f));
            Assert.That(lowerLeft.y, Is.LessThan(0f));
            Assert.That(upperRight.x, Is.GreaterThan(1f));
            Assert.That(upperRight.y, Is.GreaterThan(1f));
            Assert.That((lowerLeft.x + projected.width * 0.5f) * screen.x,
                Is.EqualTo(64f).Within(0.01f));
            Assert.That((lowerLeft.y + projected.height * 0.5f) * screen.y,
                Is.EqualTo(64f).Within(0.01f));
            Assert.That((1f - upperRight.x + projected.width * 0.5f) * screen.x,
                Is.EqualTo(64f).Within(0.01f));
            Assert.That((1f - upperRight.y + projected.height * 0.5f) * screen.y,
                Is.EqualTo(64f).Within(0.01f));
        }

        [Test]
        public void DesktopPanKeepsACharacterSmallerThanGrabAreaFullyVisible()
        {
            var projected = new Rect(0.495f, 0.49f, 0.01f, 0.02f);
            var moved = AvatarSceneRig.ClampDesktopCenter(new Vector2(-10f, 10f), projected,
                new Vector2(1920f, 1080f));

            Assert.That(moved.x - projected.width * 0.5f, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(moved.y + projected.height * 0.5f, Is.EqualTo(1f).Within(0.0001f));
        }

        [Test]
        public void PhysicalLensShiftMovesFramingWithoutMovingTheCameraOffAxis()
        {
            var cameraObject = new GameObject("Framing Test Camera");
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.aspect = 1.7f;
                camera.fieldOfView = 30f;
                AvatarSceneRig.ConfigurePhysicalProjection(camera, camera.aspect, 0.75f);
                var viewport = camera.WorldToViewportPoint(camera.transform.position + camera.transform.forward * 5f);

                Assert.That(viewport.x, Is.EqualTo(0.75f).Within(0.001f));
                Assert.That(camera.transform.position, Is.EqualTo(Vector3.zero));
                Assert.That(camera.transform.rotation, Is.EqualTo(Quaternion.identity));
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
            }
        }

        [Test]
        public void EndingRetiredDanceCannotReattachThePreviousModel()
        {
            var cameraObject = new GameObject("Handoff camera", typeof(Camera));
            var rig = cameraObject.AddComponent<AvatarSceneRig>();
            var first = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var next = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                rig.Configure(true);
                rig.Frame(first);
                var saved = rig.CaptureFraming();
                rig.SetDanceCamera("center");
                rig.Frame(next);
                rig.RestoreDanceCamera(saved);
                Assert.That(rig.CaptureFraming().ShowcaseAvatar, Is.SameAs(next.transform));
                Assert.That(rig.DanceCameraRestoring, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(next);
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(cameraObject);
            }
        }

        [Test]
        public void InitialFramingUsesThreeFifthsScaleAtTheBottomRightMargin()
        {
            var cameraObject = new GameObject("Initial Framing Camera") { tag = "MainCamera" };
            var camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 30f;
            var rig = cameraObject.AddComponent<AvatarSceneRig>();
            var avatar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            avatar.transform.localScale = new Vector3(0.8f, 2f, 0.6f);

            try
            {
                rig.Configure(true);
                var bounds = rig.Frame(avatar);
                var state = rig.CaptureFraming();
                var viewportBounds = AvatarSceneRig.GetViewportBounds(camera, bounds);

                Assert.That(viewportBounds.yMin, Is.EqualTo(0.08f).Within(0.001f));
                Assert.That(viewportBounds.xMax, Is.EqualTo(0.92f).Within(0.001f));
                Assert.That(state.ShowcaseAvatar.localScale, Is.EqualTo(new Vector3(0.8f, 2f, 0.6f)));
            }
            finally
            {
                Object.DestroyImmediate(avatar);
                Object.DestroyImmediate(cameraObject);
            }
        }

        [Test]
        public void ShowcaseDragRotatesAvatarAtWorldOriginWithoutOrbitingItsRendererBounds()
        {
            var cameraObject = new GameObject("Showcase Camera") { tag = "MainCamera" };
            cameraObject.AddComponent<Camera>();
            var rig = cameraObject.AddComponent<AvatarSceneRig>();
            var avatar = new GameObject("Showcase Avatar");
            avatar.transform.position = new Vector3(2.4f, 0f, -1.7f);
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.transform.SetParent(avatar.transform, false);
            body.transform.localPosition = new Vector3(0.4f, 1f, 1.2f);
            body.transform.localScale = new Vector3(0.8f, 2f, 0.6f);

            try
            {
                rig.Configure(true);
                rig.Frame(avatar);
                rig.SetCharacterShowcaseControlEnabled(true);
                var initial = rig.CaptureFraming();

                rig.BeginShowcaseDragForTests();
                rig.ApplyRotationDelta(90f, 1f / 60f);
                rig.AdvanceShowcaseMotion(1f / 60f);
                var moving = rig.CaptureFraming();

                Assert.That(initial.ShowcasePosition, Is.EqualTo(Vector3.zero));
                Assert.That(initial.ShowcaseBasePosition, Is.EqualTo(Vector3.zero));
                Assert.That(initial.FramingTarget.x, Is.EqualTo(0f).Within(0.0001f));
                Assert.That(initial.FramingTarget.z, Is.EqualTo(0f).Within(0.0001f));
                Assert.That(moving.ShowcaseYaw, Is.GreaterThan(0f).And.LessThan(90f));
                Assert.That(Quaternion.Angle(initial.ShowcaseRotation, moving.ShowcaseRotation), Is.GreaterThan(0f));
                Assert.That(moving.ShowcasePosition, Is.EqualTo(Vector3.zero));
                Assert.That(moving.CameraPosition, Is.EqualTo(initial.CameraPosition));
                Assert.That(moving.CameraRotation, Is.EqualTo(initial.CameraRotation));
            }
            finally
            {
                Object.DestroyImmediate(avatar);
                Object.DestroyImmediate(cameraObject);
            }
        }

        [Test]
        public void ShowcaseRotationUsesDampingAndReleaseInertia()
        {
            var cameraObject = new GameObject("Showcase Motion Camera") { tag = "MainCamera" };
            cameraObject.AddComponent<Camera>();
            var rig = cameraObject.AddComponent<AvatarSceneRig>();
            var avatar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            avatar.transform.position = new Vector3(0f, 1f, 0f);
            avatar.transform.localScale = new Vector3(0.8f, 2f, 0.6f);

            try
            {
                rig.Configure(true);
                rig.Frame(avatar);
                rig.SetCharacterShowcaseControlEnabled(true);
                rig.BeginShowcaseDragForTests();
                for (var index = 0; index < 4; index += 1)
                {
                    rig.ApplyRotationDelta(8f, 1f / 60f);
                    rig.AdvanceShowcaseMotion(1f / 60f);
                }
                var beforeRelease = rig.CaptureFraming();

                rig.ReleaseShowcaseDragForTests();
                var released = rig.CaptureFraming();
                rig.AdvanceShowcaseMotion(1f / 30f);
                var coasting = rig.CaptureFraming();

                Assert.That(Mathf.Abs(released.InertialYawVelocity), Is.GreaterThan(0f));
                Assert.That(coasting.ShowcaseYaw, Is.GreaterThan(beforeRelease.ShowcaseYaw));
                Assert.That(Mathf.Abs(coasting.InertialYawVelocity), Is.LessThan(Mathf.Abs(released.InertialYawVelocity)));
            }
            finally
            {
                Object.DestroyImmediate(avatar);
                Object.DestroyImmediate(cameraObject);
            }
        }

        [Test]
        public void ShowcaseReleaseInertiaHasABoundedSoftTail()
        {
            var cameraObject = new GameObject("Soft Inertia Camera") { tag = "MainCamera" };
            cameraObject.AddComponent<Camera>();
            var rig = cameraObject.AddComponent<AvatarSceneRig>();
            var avatar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            avatar.transform.localScale = new Vector3(0.8f, 2f, 0.6f);

            try
            {
                rig.Configure(true);
                rig.Frame(avatar);
                rig.BeginShowcaseDragForTests();
                for (var index = 0; index < 6; index += 1)
                {
                    rig.ApplyRotationDelta(30f, 1f / 60f);
                    rig.AdvanceShowcaseMotion(1f / 60f);
                }

                rig.ReleaseShowcaseDragForTests();
                var released = rig.CaptureFraming();
                for (var frame = 0; frame < 30; frame += 1)
                {
                    rig.AdvanceShowcaseMotion(1f / 60f);
                }
                var lingering = rig.CaptureFraming();
                for (var frame = 30; frame < 60; frame += 1)
                {
                    rig.AdvanceShowcaseMotion(1f / 60f);
                }
                var softTail = rig.CaptureFraming();
                for (var frame = 60; frame < 120; frame += 1)
                {
                    rig.AdvanceShowcaseMotion(1f / 60f);
                }
                var settled = rig.CaptureFraming();

                Assert.That(Mathf.Abs(released.InertialYawVelocity), Is.LessThanOrEqualTo(140f));
                Assert.That(Mathf.Abs(lingering.InertialYawVelocity), Is.GreaterThan(0f));
                Assert.That(Mathf.Abs(softTail.InertialYawVelocity), Is.GreaterThan(0f));
                Assert.That(
                    Mathf.Abs(settled.TargetShowcaseYaw - released.TargetShowcaseYaw),
                    Is.LessThan(30f));
                Assert.That(settled.InertialYawVelocity, Is.EqualTo(0f));
            }
            finally
            {
                Object.DestroyImmediate(avatar);
                Object.DestroyImmediate(cameraObject);
            }
        }

        [Test]
        public void ShowcaseVerticalOrbitIsLimitedAndKeepsTheAvatarUpright()
        {
            var cameraObject = new GameObject("Vertical Showcase Camera") { tag = "MainCamera" };
            cameraObject.AddComponent<Camera>();
            var rig = cameraObject.AddComponent<AvatarSceneRig>();
            var avatar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            avatar.transform.localScale = new Vector3(0.8f, 2f, 0.6f);

            try
            {
                rig.Configure(true);
                rig.Frame(avatar);
                var initial = rig.CaptureFraming();

                rig.BeginShowcaseDragForTests();
                rig.ApplyPitchDelta(100f);
                for (var frame = 0; frame < 30; frame += 1)
                {
                    rig.AdvanceShowcaseMotion(1f / 60f);
                }
                var upperLimit = rig.CaptureFraming();

                rig.ApplyPitchDelta(-200f);
                for (var frame = 0; frame < 30; frame += 1)
                {
                    rig.AdvanceShowcaseMotion(1f / 60f);
                }
                var lowerLimit = rig.CaptureFraming();

                Assert.That(upperLimit.TargetShowcasePitch, Is.EqualTo(45f));
                Assert.That(lowerLimit.TargetShowcasePitch, Is.EqualTo(-45f));
                Assert.That(upperLimit.CameraPosition, Is.Not.EqualTo(initial.CameraPosition));
                Assert.That(lowerLimit.CameraPosition, Is.Not.EqualTo(upperLimit.CameraPosition));
                Assert.That(
                    Vector3.Distance(upperLimit.CameraPosition, upperLimit.FramingTarget),
                    Is.EqualTo(Vector3.Distance(initial.CameraPosition, initial.FramingTarget)).Within(0.0001f));
                Assert.That(upperLimit.ShowcasePosition, Is.EqualTo(Vector3.zero));
                Assert.That(upperLimit.ShowcaseRotation, Is.EqualTo(initial.ShowcaseRotation));
                Assert.That(lowerLimit.ShowcaseRotation, Is.EqualTo(initial.ShowcaseRotation));
            }
            finally
            {
                Object.DestroyImmediate(avatar);
                Object.DestroyImmediate(cameraObject);
            }
        }

        [TestCase(20f, -3.2f)]
        [TestCase(-20f, 3.2f)]
        public void VerticalPointerDragUsesDirectManipulationDirection(
            float pointerDeltaY,
            float expectedPitchDelta)
        {
            Assert.That(
                AvatarSceneRig.GetPitchDeltaFromPointerDelta(pointerDeltaY),
                Is.EqualTo(expectedPitchDelta).Within(0.0001f));
        }

        [TestCase(220f, 1f)]
        [TestCase(-220f, -1f)]
        [TestCase(450f, 1f)]
        [TestCase(-450f, -1f)]
        public void FastShowcaseDragNeverChoosesTheOppositeWrappedDirection(
            float yawDelta,
            float expectedDirection)
        {
            var cameraObject = new GameObject("Fast Showcase Camera") { tag = "MainCamera" };
            cameraObject.AddComponent<Camera>();
            var rig = cameraObject.AddComponent<AvatarSceneRig>();
            var avatar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            avatar.transform.localScale = new Vector3(0.8f, 2f, 0.6f);

            try
            {
                rig.Configure(true);
                rig.Frame(avatar);
                rig.BeginShowcaseDragForTests();
                rig.ApplyRotationDelta(yawDelta, 1f / 60f);
                rig.AdvanceShowcaseMotion(1f / 60f);
                var state = rig.CaptureFraming();

                Assert.That(state.TargetShowcaseYaw, Is.EqualTo(yawDelta).Within(0.0001f));
                Assert.That(Mathf.Sign(state.ShowcaseYaw), Is.EqualTo(expectedDirection));
                Assert.That(Mathf.Sign(state.ShowcaseYawVelocity), Is.EqualTo(expectedDirection));
            }
            finally
            {
                Object.DestroyImmediate(avatar);
                Object.DestroyImmediate(cameraObject);
            }
        }

        [TestCase(30f, 2f, 15.261f)]
        [TestCase(30f, 0.5f, 56.374f)]
        public void ProjectionMagnificationUsesTangentSpace(float baseFieldOfView, float magnification, float expected)
        {
            Assert.That(
                AvatarSceneRig.GetFieldOfViewForMagnification(baseFieldOfView, magnification),
                Is.EqualTo(expected).Within(0.01f));
        }

        [Test]
        public void CameraRelativeMoveDirectionFollowsOrbitYawAndHandlesSteepOverheadPitch()
        {
            var lookBack = Quaternion.LookRotation(Vector3.back, Vector3.up);
            Assert.That(Vector3.Distance(
                AvatarSceneRig.ResolveCameraRelativeDirection(lookBack, Vector2.up),
                Vector3.back), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(
                AvatarSceneRig.ResolveCameraRelativeDirection(lookBack, Vector2.down),
                Vector3.forward), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(
                AvatarSceneRig.ResolveCameraRelativeDirection(lookBack, Vector2.right),
                Vector3.left), Is.LessThan(1e-4f));

            var steepDown = Quaternion.Euler(89.9f, 90f, 0f);
            var resolved = AvatarSceneRig.ResolveCameraRelativeDirection(steepDown, Vector2.up);
            Assert.That(resolved.y, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(Vector3.Distance(resolved, Vector3.right), Is.LessThan(1e-3f));
        }

        [Test]
        public void ImmersiveControllerOrbitsCameraIndependentlyOfAvatarAndTracksRemoteWalkToggle()
        {
            var cameraObject = new GameObject("Immersive Orbit Camera") { tag = "MainCamera" };
            var camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 30f;
            var rig = cameraObject.AddComponent<AvatarSceneRig>();
            var avatar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            avatar.transform.localScale = new Vector3(0.5f, 1.5f, 0.4f);
            try
            {
                rig.Configure(true);
                rig.Frame(avatar);
                rig.SetPresentationMode(true, "center");
                rig.AdvancePresentation(1f);
                var initialAvatarRotation = avatar.transform.rotation;

                rig.SetImmersiveControlEnabled(true);
                rig.AdvancePresentation(1f);
                var beforeOrbitDir = Vector3.ProjectOnPlane(camera.transform.position, Vector3.up).normalized;
                var beforeDistance = Vector3.Distance(camera.transform.position, new Vector3(0f, 1.5f * .52f, 0f));

                rig.ApplyOrbitDelta(90f, 20f, -3f);
                for (var i = 0; i < 60; i++) rig.AdvancePresentation(1f / 60f);

                var afterOrbitDir = Vector3.ProjectOnPlane(camera.transform.position, Vector3.up).normalized;
                var afterDistance = Vector3.Distance(camera.transform.position, new Vector3(0f, 1.5f * .52f, 0f));
                Assert.That(Vector3.Angle(beforeOrbitDir, afterOrbitDir), Is.EqualTo(90f).Within(1f));
                Assert.That(afterDistance, Is.GreaterThan(beforeDistance * 1.3f));
                Assert.That(avatar.transform.rotation, Is.EqualTo(initialAvatarRotation), "Orbiting camera must not spin the character body");

                Assert.That(rig.WalkToggled, Is.False);
                rig.ApplyRemoteMoveInput(@"{""x"":0,""z"":1,""sprint"":false,""walkHeld"":false,""walkToggleSeq"":1,""jumpSeq"":0}");
                Assert.That(rig.WalkToggled, Is.True);
                rig.ApplyRemoteMoveInput(@"{""x"":0,""z"":1,""sprint"":false,""walkHeld"":false,""walkToggleSeq"":1,""jumpSeq"":0}");
                Assert.That(rig.WalkToggled, Is.True, "Repeated sequence number must not double-toggle");
                rig.ApplyRemoteMoveInput(@"{""x"":0,""z"":1,""sprint"":false,""walkHeld"":false,""walkToggleSeq"":2,""jumpSeq"":0}");
                Assert.That(rig.WalkToggled, Is.False);

                rig.SetPresentationMode(false, "center");
                Assert.That(rig.ImmersiveControlEnabled, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(avatar);
                Object.DestroyImmediate(cameraObject);
            }
        }
    }
}
