using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Tests
{
    public sealed class RoomContactTests
    {
        [Test]
        public void PlayerKeysOnlyDriveTheEnabledActionMap()
        {
            var fixture = new InputTestFixture();
            fixture.Setup();
            try
            {
                var keyboard = InputSystem.AddDevice<Keyboard>();
                using var controls = new AvatarInput();
                void Press(params Key[] keys)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
                    InputSystem.Update();
                }

                Press(Key.W, Key.Escape);
                Assert.That(controls.Move.ReadValue<Vector2>(), Is.EqualTo(Vector2.zero));
                Assert.That(controls.Escape.IsPressed(), Is.True);
                Press();
                controls.EnablePlayer(true);
                Press(Key.W, Key.D, Key.LeftShift, Key.Space);
                Assert.That(controls.Move.ReadValue<Vector2>().magnitude, Is.EqualTo(1f).Within(.001f));
                Assert.That(controls.Jump.WasPressedThisFrame(), Is.True);
                Assert.That(controls.Sprint.IsPressed(), Is.True);
                Press(Key.RightCtrl, Key.LeftArrow);
                Assert.That(controls.Move.ReadValue<Vector2>(), Is.EqualTo(Vector2.left));
                Assert.That(controls.Walk.IsPressed(), Is.True);
                Assert.That(controls.Jump.WasPressedThisFrame(), Is.False);
                Press();
                Assert.That(controls.WalkToggle.WasPerformedThisFrame(), Is.True);
                Press(Key.S);
                controls.EnablePlayer(false);
                Assert.That(controls.Move.ReadValue<Vector2>(), Is.EqualTo(Vector2.zero));
            }
            finally { fixture.TearDown(); }
        }

        internal static AvatarCharacterPackage LoadRoomActions(bool allGaits = false, bool allPoses = false)
        {
            var model = AvatarDefaultAssets.EditorModelPath(Application.dataPath);
            var root = Path.GetDirectoryName(Path.GetDirectoryName(model));
            var package = JsonUtility.FromJson<AvatarCharacterPackage>(File.ReadAllText(Path.Combine(root, "manifest.json")));
            package.id = "room-test";
            package.model = model;
            if (!allGaits) package.body.gaits = Array.Empty<AvatarPackageWalk>();
            if (!allPoses) package.body.grounding.poses = Array.Empty<AvatarPackageStance>();
            package.actions = package.actions.Where(a => a.key == package.idle.@base || a.key == package.body.walk.action ||
                package.body.gaits.Any(g => a.key == g.action) || package.body.grounding.poses.Any(p => a.key == p.action) ||
                (allGaits && a.key == "jump")).ToArray();
            foreach (var action in package.actions)
            {
                action.id = Guid.NewGuid().ToString();
                if (action.key == package.idle.@base) package.idle.@base = action.id;
                var clip = action.playback;
                clip.motion = Path.Combine(root, clip.motion);
                if (!string.IsNullOrEmpty(clip.enter)) clip.enter = Path.Combine(root, clip.enter);
                if (!string.IsNullOrEmpty(clip.exit)) clip.exit = Path.Combine(root, clip.exit);
            }
            package.idle.variations = Array.Empty<string>();
            package.bindings = Array.Empty<AvatarActionBinding>();
            return package;
        }

        [UnityTest]
        public IEnumerator StandingWalkCollisionAndLeavingRoom()
        {
            using var facade = AvatarRuntimePlayModeTests.CreateLocalRuntime("Room contact", out var host);
            var rig = host.GetComponent<AvatarSceneRig>();
            var mesh = new Mesh();
            try
            {
                var package = LoadRoomActions();
                var loading = facade.LoadPackageAsync(package);
                while (!loading.IsCompleted) yield return null;
                var result = loading.GetAwaiter().GetResult();
                Assert.That(result.Outcome, Is.EqualTo(AvatarLoadOutcome.Loaded), result.Error);
                var origin = rig.CaptureFraming().ShowcaseAvatar.position;
                rig.SetBackground("apricot-room");
                rig.SetPresentationMode(true, "fullbody");
                yield return new WaitForSecondsRealtime(1f);
                var model = rig.CaptureFraming().ShowcaseAvatar;
                var rug = Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None)
                    .Single(item => item.sharedMesh && item.sharedMesh.name == "Rug");
                Assert.That(rug.transform.root.localScale, Is.EqualTo(Vector3.one));
                Assert.That(rug.transform.root.position, Is.EqualTo(Vector3.zero));
                // Measure the actual deformed shoe mesh against the authored rug, not Renderer.bounds.
                var contact = new Vector3(0f, float.MaxValue, 0f);
                foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    skin.BakeMesh(mesh);
                    foreach (var v in mesh.vertices)
                    {
                        var position = skin.transform.TransformPoint(v);
                        if (position.y < contact.y) contact = position;
                    }
                }
                Assert.That(rug.Raycast(new Ray(contact + Vector3.up, Vector3.down), out var hit, 2f), Is.True);
                Debug.Log($"Standing contact gap: {contact.y - hit.point.y:F5} m");
                Assert.That(contact.y, Is.EqualTo(hit.point.y).Within(.003f));

                var walk = package.actions.Single(a => a.key == package.body.walk.action).id;
                Assert.That(facade.RequestAction(walk).Outcome, Is.EqualTo(AvatarActionRequestOutcome.Started));
                float deadline = Time.realtimeSinceStartup + 4f;
                while (facade.Snapshot.Motion.CurrentActionId == walk && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Debug.Log($"Walk ended at {model.position:F5} action={facade.Snapshot.Motion.CurrentActionId}");
                Assert.That(facade.Snapshot.Motion.CurrentActionId, Is.Not.EqualTo(walk));
                Assert.That(model.position.z, Is.InRange(.97f, 1.16f), "Stop at the front of the wardrobe");
                Assert.That(rug.transform.root.position, Is.EqualTo(Vector3.zero));
                rig.SetPresentationMode(false, "fullbody");
                Assert.That(model.position, Is.EqualTo(origin));
                Assert.That(model.GetComponent<CharacterController>().enabled, Is.False);
                rig.SetPresentationMode(true, "fullbody");
                rig.BeginShowcaseDragForTests();
                rig.ApplyRotationDelta(180f, 1f);
                for (var i = 0; i < 120; i++) rig.AdvanceShowcaseMotion(1f / 60f);
                Assert.That(Vector3.Dot(model.forward, Vector3.back), Is.GreaterThan(.999f));
                Assert.That(facade.RequestAction(walk).Outcome, Is.EqualTo(AvatarActionRequestOutcome.Started));
                yield return null;
                var lowest = model.position.y;
                var highest = model.position.y;
                deadline = Time.realtimeSinceStartup + 5f;
                while (facade.Snapshot.Motion.CurrentActionId == walk && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    lowest = Mathf.Min(lowest, model.position.y);
                    highest = Mathf.Max(highest, model.position.y);
                }
                Debug.Log($"Reverse walk ended at {model.position:F5}, root travel Y={highest - lowest:F5}");
                Assert.That(highest - lowest, Is.LessThan(.005f), "Rug relief must not lift the capsule");
                Assert.That(facade.Snapshot.Motion.CurrentActionId, Is.Not.EqualTo(walk));
                Assert.That(model.position.z, Is.InRange(-2.1f, -1.3f), "Walk across the rug to the opposite side");
                var floor = Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None)
                    .Single(item => item.size.x > 4f && item.size.y < .05f);
                Assert.That(model.position.y - package.body.standingRootY,
                    Is.EqualTo(floor.bounds.max.y).Within(.006f), "Capsule follows the wood floor beneath the rug");

                var before = model.position;
                var invalid = LoadRoomActions();
                invalid.body.walk.action = "missing";
                LogAssert.Expect(LogType.Exception, "InvalidDataException: 人物包的行走动作或速度无效。");
                var failed = facade.LoadPackageAsync(invalid);
                while (!failed.IsCompleted) yield return null;
                Assert.That(failed.GetAwaiter().GetResult().Outcome, Is.EqualTo(AvatarLoadOutcome.Failed));
                Assert.That(rig.CaptureFraming().ShowcaseAvatar, Is.SameAs(model));
                Assert.That(model.position, Is.EqualTo(before));
                Assert.That(model.GetComponent<CharacterController>().enabled, Is.True);

                rig.SetBackground("film");
                Assert.That(model.position, Is.EqualTo(origin));
                Assert.That(model.GetComponent<CharacterController>().enabled, Is.False);
                rig.SetPresentationMode(false, "fullbody");
                facade.RequestAction(walk);
                yield return new WaitForSecondsRealtime(.2f);
                Assert.That(model.position, Is.EqualTo(origin), "Desktop walk must stay in place.");
            }
            finally
            {
                Object.Destroy(mesh);
                Object.Destroy(host);
            }
        }

        [UnityTest]
        public IEnumerator OrbitStopsBeforeRoomAndFurnitureThenRecoversUserZoom()
        {
            using var facade = AvatarRuntimePlayModeTests.CreateLocalRuntime("Orbit collision", out var host);
            var rig = host.GetComponent<AvatarSceneRig>();
            var blocker = new GameObject("Movable furniture");
            try
            {
                var loading = facade.LoadPackageAsync(LoadRoomActions());
                while (!loading.IsCompleted) yield return null;
                Assert.That(loading.GetAwaiter().GetResult().Outcome, Is.EqualTo(AvatarLoadOutcome.Loaded));
                rig.SetBackground("apricot-room");
                rig.SetPresentationMode(true, "center");
                yield return new WaitForSecondsRealtime(.3f);
                rig.SetImmersiveControlEnabled(true);
                rig.ApplyOrbitDelta(0f, -10f, -6f);
                void Settle()
                {
                    for (var i = 0; i < 90; i++) rig.AdvancePresentation(1f / 60f);
                }
                Settle();
                Assert.That(Shader.GetGlobalFloat("_KataruneThirdPerson"), Is.EqualTo(1f));
                var rear = rig.CaptureFraming();
                void AssertClearance(Vector3 position, Vector3 direction, string obstacle)
                {
                    var pivot = new Vector3(position.x, position.y, 0f);
                    Assert.That(Physics.Raycast(pivot, direction, out var hit, 5f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.True, obstacle);
                    var gap = Vector3.Dot(hit.point - position, direction);
                    Assert.That(gap, Is.InRange(.04f, .1f), obstacle);
                }
                AssertClearance(rear.CameraPosition, Vector3.back, "Rear wall");
                rig.ApplyOrbitDelta(180f, 0f);
                Settle();
                var front = rig.CaptureFraming();
                AssertClearance(front.CameraPosition, Vector3.forward, "Wardrobe");

                rig.ApplyOrbitDelta(-180f, 0f, 12f);
                Settle();
                var free = rig.CaptureFraming().CameraPosition;
                var box = blocker.AddComponent<BoxCollider>();
                box.size = new Vector3(1f, 1f, .1f);
                blocker.transform.position = new Vector3(free.x, free.y, -.75f);
                Physics.SyncTransforms();
                rig.AdvancePresentation(1f / 60f);
                var close = rig.CaptureFraming().CameraPosition;
                Assert.That(close.z, Is.InRange(-.67f, -.55f), "Retract before the first obstructed frame");
                box.isTrigger = true;
                rig.AdvancePresentation(1f / 60f);
                Assert.That(rig.CaptureFraming().CameraPosition.z, Is.InRange(free.z + .1f, close.z),
                    "Cinemachine must damp the recovery rather than snap to full distance");
                for (var i = 0; i < 10; i++) rig.AdvancePresentation(1f / 60f);
                Assert.That(rig.CaptureFraming().CameraPosition.z, Is.InRange(free.z + .01f, close.z - .01f));
                Settle();
                Assert.That(Vector3.Distance(rig.CaptureFraming().CameraPosition, free), Is.LessThan(.005f));
                rig.SetImmersiveControlEnabled(false);
                Assert.That(Shader.GetGlobalFloat("_KataruneThirdPerson"), Is.Zero);
                Debug.Log($"ORBIT rear={rear.CameraPosition.z:F3} wardrobe={front.CameraPosition.z:F3} close={close.z:F3} restored={free.z:F3}");
            }
            finally
            {
                Object.Destroy(blocker);
                Object.Destroy(host);
            }
        }

        [UnityTest]
        public IEnumerator ThirdPersonControllerDrivesGaitsJumpAndPreservesRoomSpotUntilLeavingImmersive()
        {
            using var facade = AvatarRuntimePlayModeTests.CreateLocalRuntime("Room controller", out var host);
            var rig = host.GetComponent<AvatarSceneRig>();
            try
            {
                var package = LoadRoomActions(allGaits: true);
                var loading = facade.LoadPackageAsync(package);
                while (!loading.IsCompleted) yield return null;
                Assert.That(loading.GetAwaiter().GetResult().Outcome, Is.EqualTo(AvatarLoadOutcome.Loaded));

                var walkId = package.actions.Single(a => a.key == "walk").id;
                var runId = package.actions.Single(a => a.key == "run").id;
                var sprintId = package.actions.Single(a => a.key == "sprint").id;
                var jumpId = package.actions.Single(a => a.key == "jump").id;
                var origin = rig.CaptureFraming().ShowcaseAvatar.position;

                rig.SetBackground("apricot-room");
                rig.SetPresentationMode(true, "center");
                yield return new WaitForSecondsRealtime(.2f);
                var model = rig.CaptureFraming().ShowcaseAvatar;
                var motor = model.GetComponent<AvatarRoomMotor>();

                rig.SetImmersiveControlEnabled(true);
                rig.AdvancePresentation(1f);

                // Default WASD uses Run and turns toward camera-relative forward (+Z from behind the avatar).
                rig.ApplyRemoteMoveInput(@"{""x"":0,""z"":1,""sprint"":false,""walkHeld"":false,""walkToggleSeq"":0,""jumpSeq"":0}");
                for (var elapsed = 0f; elapsed < .35f; elapsed += Time.deltaTime) yield return null;
                Assert.That(facade.Snapshot.Motion.CurrentActionId, Is.EqualTo(runId));
                Assert.That(model.position.z, Is.GreaterThan(origin.z + .5f), "W moves away from camera into the room");
                Assert.That(Vector3.Dot(model.forward, Vector3.forward), Is.GreaterThan(.95f), "Smoothly turns toward movement direction");

                // Holding Ctrl switches to slow Walk; holding Shift overrides to Sprint.
                rig.ApplyRemoteMoveInput(@"{""x"":1,""z"":0,""sprint"":false,""walkHeld"":true,""walkToggleSeq"":0,""jumpSeq"":0}");
                for (var elapsed = 0f; elapsed < .1f; elapsed += Time.deltaTime) yield return null;
                Assert.That(facade.Snapshot.Motion.CurrentActionId, Is.EqualTo(walkId));

                rig.ApplyRemoteMoveInput(@"{""x"":-1,""z"":0,""sprint"":true,""walkHeld"":true,""walkToggleSeq"":0,""jumpSeq"":0}");
                for (var elapsed = 0f; elapsed < .1f; elapsed += Time.deltaTime) yield return null;
                Assert.That(facade.Snapshot.Motion.CurrentActionId, Is.EqualTo(sprintId));

                Assert.That(rig.CaptureFraming().CameraFieldOfView, Is.GreaterThan(39f));
                // Space triggers vertical jump arc and returns cleanly to ground.
                var groundY = model.position.y;
                rig.ApplyRemoteMoveInput(@"{""x"":0,""z"":0,""sprint"":false,""walkHeld"":false,""walkToggleSeq"":0,""jumpSeq"":1}");
                var peakY = groundY;
                var deadline = Time.realtimeSinceStartup + 2f;
                var sawAirborne = false;
                while (Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    peakY = Mathf.Max(peakY, model.position.y);
                    if (!motor.Grounded) sawAirborne = true;
                    else if (sawAirborne) break;
                }
                Assert.That(sawAirborne, Is.True);
                Assert.That(peakY - groundY, Is.GreaterThan(.85f));
                Assert.That(motor.Grounded, Is.True);
                Assert.That(facade.Snapshot.Motion.CurrentActionId, Is.EqualTo(jumpId).Or.Null);

                rig.ApplyOrbitDelta(0f, -85f, -5f);
                for (var i = 0; i < 60; i++) rig.AdvancePresentation(1f / 60f);
                var lowAngle = rig.CaptureFraming();
                Assert.That((lowAngle.CameraRotation * Vector3.forward).y, Is.GreaterThan(.94f));
                Assert.That(lowAngle.CameraPosition.y, Is.GreaterThan(model.position.y - motor.StandingRootY + .04f));

                // First exit (disabling controller) keeps the character at her new spot and heading in the room.
                var parkedPosition = model.position;
                var parkedForward = model.forward;
                rig.SetImmersiveControlEnabled(false);
                rig.AdvancePresentation(1f);
                yield return new WaitForSecondsRealtime(1.5f);
                Assert.That(motor.Motion.Gait, Is.Null, "A released gait must not resume after the jump");
                Assert.That(Vector3.Distance(model.position, parkedPosition), Is.LessThan(.02f));
                Assert.That(Vector3.Dot(model.forward, parkedForward), Is.GreaterThan(.99f));

                // Second exit (leaving immersive mode) restores desktop origin and disables CharacterController.
                rig.SetPresentationMode(false, "center");
                Assert.That(model.position, Is.EqualTo(origin));
                Assert.That(model.GetComponent<CharacterController>().enabled, Is.False);
            }
            finally
            {
                Object.Destroy(host);
            }
        }
    }
}
