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

        [Test]
        public void NavigationRoutesAroundFurnitureAndRejectsMissingFloor()
        {
            var room = new GameObject("Navigation test room");
            var actor = new GameObject("Walker") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            var profile = ScriptableObject.CreateInstance<RoomMovementProfile>();
            var oldMode = Physics.simulationMode;
            try
            {
                var floor = room.AddComponent<BoxCollider>();
                floor.size = new Vector3(6, .1f, 6);
                floor.center = Vector3.down * .05f;
                var desk = new GameObject("Desk");
                desk.transform.SetParent(room.transform);
                desk.transform.position = Vector3.up * .5f;
                desk.AddComponent<BoxCollider>().size = new Vector3(1, 1, 2);
                actor.transform.position = Vector3.left * 2;
                var body = actor.AddComponent<CapsuleCollider>();
                body.radius = .21f;
                body.height = 1.24f;
                body.center = Vector3.up * .78f;
                var rigidbody = actor.AddComponent<Rigidbody>();
                rigidbody.useGravity = false;
                rigidbody.constraints = RigidbodyConstraints.FreezeRotation;
                Physics.simulationMode = SimulationMode.Script;
                Physics.SyncTransforms();
                var machine = new PlayerMovementStateMachine(rigidbody, body, profile);
                using var nav = new AvatarRoomNavigation(room.transform, body);
                var goal = Vector3.right * 2;
                Assert.That(nav.WalkTo(actor.transform.position, goal), Is.True);
                float detour = 0f;
                for (var i = 0; i < 500 && nav.Following; i++)
                {
                    var direction = nav.Advance(actor.transform.position, .02f);
                    machine.Tick(.02f, new AvatarMoveCommand(direction, false, true, false), 1.1f, false);
                    Physics.Simulate(.02f);
                    detour = Mathf.Max(detour, Mathf.Abs(actor.transform.position.z));
                }
                Assert.That(detour, Is.GreaterThan(1.18f));
                Assert.That(Vector3.Distance(actor.transform.position, goal), Is.LessThan(.12f));
                Assert.That(nav.Following, Is.False);
                Assert.That(nav.WalkTo(goal, Vector3.forward * 10), Is.False);
            }
            finally
            {
                Physics.simulationMode = oldMode;
                Object.DestroyImmediate(profile);
                Object.DestroyImmediate(actor);
                Object.DestroyImmediate(room);
            }
        }

        [Test]
        public void FloatingCapsuleCrossesRaisedTileWithoutBouncingOrLosingGround()
        {
            var mode = Physics.simulationMode;
            var profile = ScriptableObject.CreateInstance<RoomMovementProfile>();
            var floor = new GameObject("Floor");
            var tile = new GameObject("Raised tile");
            var actor = new GameObject("Walker") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                floor.transform.position = Vector3.down * .05f;
                floor.AddComponent<BoxCollider>().size = new Vector3(3, .1f, 8);
                tile.transform.position = new Vector3(0, .04f, 1.5f);
                tile.AddComponent<BoxCollider>().size = new Vector3(3, .08f, 1);
                var capsule = actor.AddComponent<CapsuleCollider>();
                capsule.radius = .21f;
                capsule.height = 1.24f;
                capsule.center = Vector3.up * .78f;
                var body = actor.AddComponent<Rigidbody>();
                body.constraints = RigidbodyConstraints.FreezeRotation;
                body.useGravity = false;
                Physics.SyncTransforms();
                var machine = new PlayerMovementStateMachine(body, capsule, profile);
                float travelY = 0f, peak = 0f;
                for (var i = 0; i < 150; i++)
                {
                    var before = body.position.y;
                    machine.Tick(.02f, new AvatarMoveCommand(Vector3.forward, false, true, false), 1.1f, false);
                    Physics.Simulate(.02f);
                    Assert.That(machine.Grounded, Is.True);
                    var dy = Mathf.Abs(body.position.y - before);
                    Assert.That(dy, Is.LessThan(.012f), "Climb over the footprint, not a single physics tick");
                    travelY += dy;
                    peak = Mathf.Max(peak, body.position.y);
                }
                Assert.That(body.position.z, Is.GreaterThan(3f));
                Assert.That(peak, Is.EqualTo(.08f).Within(.005f));
                Assert.That(travelY, Is.EqualTo(.16f).Within(.01f), "No repeated upward/downward corrections");
            }
            finally
            {
                Physics.simulationMode = mode;
                Object.DestroyImmediate(actor);
                Object.DestroyImmediate(tile);
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(profile);
            }
        }

        [TestCase(.08f)]
        [TestCase(.2f)]
        [TestCase(.3f)]
        public void OrdinaryStepsAreContinuousInBothDirections(float rise)
        {
            var oldMode = Physics.simulationMode;
            var profile = ScriptableObject.CreateInstance<RoomMovementProfile>();
            var floor = new GameObject("Stairs");
            var actor = new GameObject("Walker") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                floor.AddComponent<BoxCollider>().size = new Vector3(4, .1f, 12);
                floor.GetComponent<BoxCollider>().center = Vector3.down * .05f;
                for (int i = 0; i < 5; i++)
                {
                    var step = new GameObject("Riser");
                    step.transform.SetParent(floor.transform);
                    var height = rise * (i + 1);
                    step.transform.position = new Vector3(0, height * .5f, 1f + .8f * i);
                    step.AddComponent<BoxCollider>().size = new Vector3(3, height, .8f);
                }
                var capsule = actor.AddComponent<CapsuleCollider>();
                capsule.radius = .21f;
                capsule.height = 1.05f;
                capsule.center = Vector3.up * .875f;
                var body = actor.AddComponent<Rigidbody>();
                body.useGravity = false;
                body.constraints = RigidbodyConstraints.FreezeRotation;
                Physics.SyncTransforms();
                var machine = new PlayerMovementStateMachine(body, capsule, profile);
                foreach (var direction in new[] { Vector3.forward, Vector3.back })
                {
                    var command = new AvatarMoveCommand(direction, false, true, false);
                    for (int i = 0; i < 187; i++)
                    {
                        var last = body.position;
                        machine.Tick(.02f, command, 0f, false);
                        Physics.Simulate(.02f);
                        Assert.That(machine.Grounded, Is.True);
                        var delta = (body.position.y - last.y) * direction.z;
                        Assert.That(delta, Is.InRange(-.001f, .028f), "Smooth, monotonic height change");
                    }
                    Assert.That(body.position.y, Is.EqualTo(direction.z > 0f ? rise * 5f : 0f).Within(.005f));
                }
            }
            finally
            {
                Physics.simulationMode = oldMode;
                Object.DestroyImmediate(actor);
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(profile);
            }
        }

        [TestCase(30, false)]
        [TestCase(50, true)]
        [TestCase(120, false)]
        public void TravelFollowsInputWhileBodyTurnsAndBrakingFollowsHeading(int fps, bool usePreset)
        {
            var mode = Physics.simulationMode;
            var profile = ScriptableObject.CreateInstance<RoomMovementProfile>();
            var floor = new GameObject("Steering floor");
            var actor = new GameObject("Turning runner") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                floor.AddComponent<BoxCollider>().size = new Vector3(60, .1f, 60);
                floor.transform.position = new Vector3(40, -.05f, 0);
                actor.transform.position = Vector3.right * 40;
                var capsule = actor.AddComponent<CapsuleCollider>();
                capsule.height = 1.05f;
                capsule.center = Vector3.up * .875f;
                capsule.radius = .21f;
                var body = actor.AddComponent<Rigidbody>();
                body.useGravity = false;
                body.constraints = RigidbodyConstraints.FreezeRotation;
                Physics.SyncTransforms();
                var machine = new PlayerMovementStateMachine(body, capsule, profile,
                    usePreset ? PrefabLocomotion.For(PrefabLocomotion.Form.Girl) : null);
                float dt = 1f / fps;
                float Step(Vector3 direction, bool sprint, bool dash = false)
                {
                    var start = body.position;
                    machine.Tick(dt, new AvatarMoveCommand(direction, sprint, false, false), 0f, dash);
                    Physics.Simulate(dt);
                    var forward = body.rotation * Vector3.forward;
                    var travel = direction == Vector3.zero ? forward : direction.normalized;
                    var displacement = Vector3.ProjectOnPlane(body.position - start, Vector3.up);
                    if (displacement.sqrMagnitude > 1e-6f)
                        Assert.That(Vector3.Dot(displacement.normalized, travel), Is.GreaterThan(.999f), machine.StateName);
                    var lag = Vector3.Angle(direction, forward);
                    var velocity = Vector3.ProjectOnPlane(machine.Velocity, Vector3.up);
                    if (velocity.sqrMagnitude > .001f)
                        Assert.That(Vector3.Dot(velocity.normalized, travel),
                            Is.GreaterThan(.9999f), machine.StateName);
                    return lag;
                }
                var intent = new GroundMoveIntent();
                var held = new AvatarMoveCommand(Vector3.forward, false, false, false);
                var released = new AvatarMoveCommand(Vector3.zero, false, false, false);
                Assert.That(profile.movementGraceSeconds, Is.EqualTo(.08f));
                Step(intent.Resolve(held, false, false, dt, profile.movementGraceSeconds).WorldDirection, false);
                var runSpeed = Vector3.ProjectOnPlane(machine.Velocity, Vector3.up).magnitude;
                Assert.That(runSpeed, Is.GreaterThan(0f));
                for (int frame = 1; frame * dt <= .080001f; frame++)
                {
                    Step(intent.Resolve(released, machine.Moving, false, dt, profile.movementGraceSeconds).WorldDirection, false);
                    Assert.That(machine.Stopping, Is.False);
                    Assert.That(Vector3.ProjectOnPlane(machine.Velocity, Vector3.up).magnitude, Is.EqualTo(runSpeed).Within(.001f));
                }
                Assert.That(intent.Resolve(released, machine.Moving, false, dt, profile.movementGraceSeconds).WorldDirection,
                    Is.EqualTo(Vector3.zero));
                for (var i = 1; i <= fps; i++)
                    Step(Quaternion.Euler(0, i * dt * 180f, 0) * Vector3.forward, false);
                float peak = 0f;
                for (var i = 1; i <= fps; i++)
                    peak = Mathf.Max(peak, Step(Quaternion.Euler(0, 180f - i * dt * 1080f, 0) * Vector3.forward, true, i == 1));
                Assert.That(peak, Is.GreaterThan(25f));
                Debug.Log($"TURN {fps} Hz fast peak={peak:F2} degrees");
                Assert.That(machine.Sprinting, Is.True);
                for (var i = 0; i < fps / 3; i++) Step(Vector3.zero, false);
                Assert.That(Vector3.Angle(body.rotation * Vector3.forward, Vector3.back), Is.LessThan(.1f));
                for (var i = 0; i < fps / 2; i++) Step(Vector3.back, false);
                for (var i = 0; i < fps / 3; i++)
                {
                    var target = i < fps / 6 ? Vector3.right : Vector3.left;
                    var input = new AvatarMoveCommand(target, false, false, i == 0);
                    machine.Tick(dt, input, 0f, false);
                    Physics.Simulate(dt);
                    var facing = body.rotation * Vector3.forward;
                    if (i == 0)
                    {
                        Assert.IsTrue(machine.JumpStarted);
                        Assert.That(Vector3.Angle(Vector3.back, facing), Is.LessThan(25f));
                    }
                    Assert.That(machine.Pivot.Angle, Is.Zero);
                    var horizontal = Vector3.ProjectOnPlane(machine.Velocity, Vector3.up);
                    Assert.That(Vector3.Dot(horizontal.normalized, target), Is.GreaterThan(.999f));
                }
            }
            finally
            {
                Physics.simulationMode = mode;
                Object.DestroyImmediate(actor);
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(profile);
            }
        }

        [TestCase(30)]
        [TestCase(50)]
        [TestCase(60)]
        [TestCase(120)]
        public void StartCurveIntegratesAcrossStepsWithEntryOffset(int fps)
        {
            var motion = new OriginalAvatarBinding.StartMotion
            {
                forward = AnimationCurve.EaseInOut(0f, 3f, 1f, 5f), cycleSpeed = 2f
            };
            float distance = 0;
            for (int i = 0; i < fps; i++)
                distance += motion.Distance(.25f + i * .5f / fps, .25f + (i + 1) * .5f / fps, 4f);
            Assert.That(distance, Is.EqualTo(2.75f).Within(.001f));
        }

        [TestCase(PrefabLocomotion.Form.Lady, 1.05f, 5.85f, 7.34f, 2.725f)]
        [TestCase(PrefabLocomotion.Form.Girl, .98f, 5.40f, 6.87f, 2.533f)]
        [TestCase(PrefabLocomotion.Form.Loli, .85f, 4.94f, 6.61f, 2.575f)]
        public void NativeBurstAndGaitsUseFixedStepDistances(PrefabLocomotion.Form form,
            float walk, float run, float sprint, float burst)
        {
            var mode = Physics.simulationMode;
            var profile = ScriptableObject.CreateInstance<RoomMovementProfile>();
            var ground = new GameObject("Movement test floor");
            var actor = new GameObject("Movement test capsule") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var floor = ground.AddComponent<BoxCollider>();
                floor.size = new Vector3(50, .1f, 100);
                floor.center = Vector3.down * .05f;
                var capsule = actor.AddComponent<CapsuleCollider>();
                capsule.height = 1.05f;
                capsule.radius = .21f;
                capsule.center = Vector3.up * .875f;
                var body = actor.AddComponent<Rigidbody>();
                body.useGravity = false;
                body.constraints = RigidbodyConstraints.FreezeRotation;
                foreach (var fps in new[] { 30, 50, 60, 120 })
                {
                    float dt = 1f / fps;
                    actor.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    body.position = Vector3.zero;
                    body.rotation = Quaternion.identity;
                    Physics.SyncTransforms();
                    var machine = new PlayerMovementStateMachine(body, capsule, profile, PrefabLocomotion.For(form));
                    void Step(bool shift = false, bool slow = false, bool jump = false, bool press = false)
                    {
                        machine.Tick(dt, new AvatarMoveCommand(Vector3.forward, shift, slow, jump), 0f, press);
                        Physics.Simulate(dt);
                    }
                    Step(slow:true);
                    Assert.That(machine.Velocity.z, Is.EqualTo(walk).Within(.01f));
                    Step();
                    Assert.That(machine.Velocity.z, Is.EqualTo(run).Within(.01f));
                    float start = body.position.z;
                    int ticks = Mathf.RoundToInt(.3f * fps);
                    for (int i = 0; i < ticks; i++) Step(shift:i == 0, press:i == 0);
                    Assert.That(body.position.z - start, Is.EqualTo(burst).Within(.002f));
                    Step();
                    Assert.That(machine.Sprinting, Is.True, "Releasing Shift while moving keeps Sprint");
                    Step(slow:true);
                    Assert.That(machine.Sprinting || machine.Dashing, Is.False);
                    // Keep the second burst inside the one-second double-tap window.
                    for (int i = 0; i < ticks; i++) Step();
                    Assert.IsTrue(machine.Braking);
                    Assert.That(machine.Velocity.z, Is.GreaterThanOrEqualTo(run - .01f));
                    for (int i = 0; i <= ticks; i++) Step(shift:true, press:i == 0);
                    Assert.That(machine.Sprinting, Is.True);
                    Assert.That(machine.Velocity.z, Is.EqualTo(sprint).Within(.01f));
                    Step(slow:true);
                    Step(shift:true, press:true);
                    Assert.That(machine.Dashing, Is.True, "Burst allowed once previous burst finished");
                    Step(shift:true, press:true);
                    Assert.That(machine.Dashing, Is.True, "Second press during burst does not restart or cancel it");
                    Step(shift:true, jump:true);
                    Assert.That(machine.Velocity.z, Is.EqualTo(sprint).Within(.01f));
                    var peak = 0f;
                    for (int i = 0; i < fps && !machine.Grounded; i++)
                    {
                        Step(shift:true);
                        peak = Mathf.Max(peak, body.position.y);
                    }
                    Assert.That(peak, Is.EqualTo(1.35f).Within(.02f));
                    Assert.That(machine.Grounded, Is.True);
                    Assert.That(machine.Velocity.z, Is.EqualTo(sprint).Within(.01f));
                    Debug.Log($"NATIVE GAIT {form} {fps}Hz jump={peak:F3} sprint={machine.Velocity.z:F2}");
                }
            }
            finally
            {
                Physics.simulationMode = mode;
                Object.DestroyImmediate(actor);
                Object.DestroyImmediate(ground);
                Object.DestroyImmediate(profile);
            }
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void JumpTravelRespondsToAirInput(int fps)
        {
            var mode = Physics.simulationMode;
            var profile = ScriptableObject.CreateInstance<RoomMovementProfile>();
            var ground = new GameObject("Air control floor");
            var actor = new GameObject("Air control actor") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var floor = ground.AddComponent<BoxCollider>();
                floor.size = new Vector3(50, .1f, 50);
                floor.center = Vector3.down * .05f;
                var capsule = actor.AddComponent<CapsuleCollider>();
                capsule.height = 1.05f;
                capsule.radius = .21f;
                capsule.center = Vector3.up * .875f;
                var body = actor.AddComponent<Rigidbody>();
                body.useGravity = false;
                body.constraints = RigidbodyConstraints.FreezeRotation;
                var dt = 1f / fps;
                Vector3 Travel(Vector3 input, bool sprint)
                {
                    actor.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    body.position = Vector3.zero;
                    body.rotation = Quaternion.identity;
                    Physics.SyncTransforms();
                    var machine = new PlayerMovementStateMachine(body, capsule, profile);
                    void Step(Vector3 direction, bool jump = false)
                    {
                        machine.Tick(dt, new AvatarMoveCommand(direction, sprint, false, jump), 0f, false);
                        Physics.Simulate(dt);
                    }
                    Step(Vector3.forward);
                    var start = body.position;
                    Step(Vector3.forward, true);
                    Assert.That(machine.Grounded, Is.False);
                    for (var i = 0; i < fps * 2 && !machine.Grounded; i++) Step(input);
                    Assert.That(machine.Grounded, Is.True);
                    return body.position - start;
                }
                foreach (var sprint in new[] { false, true })
                {
                    var held = Travel(Vector3.forward, sprint);
                    var released = Travel(Vector3.zero, sprint);
                    var turned = Travel(Vector3.right, sprint);
                    Debug.Log($"Air travel {fps} fps sprint={sprint} hold={held.z:F3} release={released.z:F3} turnX={turned.x:F3}");
                    var speed = sprint ? profile.strongJump : profile.mediumJump;
                    Assert.That(held.z, Is.GreaterThan(1));
                    // Allow one fixed tick for the initial impulse before releasing.
                    Assert.That(released.z, Is.InRange(0f, speed * (.5f * profile.airBrakeSeconds + dt)));
                    Assert.That(turned.x, Is.GreaterThan(held.z * .5f));
                }
            }
            finally
            {
                Physics.simulationMode = mode;
                Object.DestroyImmediate(actor);
                Object.DestroyImmediate(ground);
                Object.DestroyImmediate(profile);
            }
        }

        [Serializable] private sealed class BodyCatalog
        {
            public AvatarCharacterPackage[] profiles = Array.Empty<AvatarCharacterPackage>();
        }

        internal static AvatarCharacterPackage LoadRoomActions(bool allGaits = false, bool allPoses = false)
        {
            var model = AvatarDefaultAssets.EditorModelPath(Application.dataPath);
            var root = Path.GetDirectoryName(Path.GetDirectoryName(model));
            var package = JsonUtility.FromJson<AvatarCharacterPackage>(File.ReadAllText(Path.Combine(root, "manifest.json")));
            var libraries = Path.Combine(Path.GetDirectoryName(root), "body-types");
            var library = Path.Combine(libraries, File.Exists(Path.Combine(libraries, "current", "manifest.json")) ? "current" : "stock");
            var catalog = JsonUtility.FromJson<BodyCatalog>(File.ReadAllText(Path.Combine(library, "manifest.json")));
            var inherited = catalog.profiles.Single(p => p.bodyType == package.bodyType).actions;
            foreach (var action in inherited) action.playback.motion = Path.Combine(library, action.playback.motion);
            package.actions = package.actions.Concat(inherited).ToArray();
            package.idle.@base = "idle";
            package.id = "room-test";
            package.aiWhitelist = new AvatarAiWhitelist();
            package.model = model;
            if (!allGaits) package.body.gaits = Array.Empty<AvatarPackageWalk>();
            if (!allPoses) package.body.grounding.poses = Array.Empty<AvatarPackageStance>();
            package.actions = package.actions.Where(a => a.key == package.idle.@base || a.key == package.body.walk.action ||
                package.body.gaits.Any(g => a.key == g.action) || package.body.grounding.poses.Any(p => a.key == p.action) ||
                LocomotionController.IsMovement(a.key) || a.key is "turn-left" or "turn-right").ToArray();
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
                Assert.That(contact.y, Is.EqualTo(hit.point.y).Within(.02f));

                var walk = package.actions.Single(a => a.key == package.body.walk.action).id;
                Assert.That(facade.RequestAction(walk).Outcome, Is.EqualTo(AvatarActionRequestOutcome.Started));
                float deadline = Time.realtimeSinceStartup + 9f;
                while (facade.Snapshot.Motion.CurrentActionId == walk && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Debug.Log($"Walk ended at {model.position:F5} action={facade.Snapshot.Motion.CurrentActionId}");
                Assert.That(facade.Snapshot.Motion.CurrentActionId, Is.Not.EqualTo(walk));
                var world = host.GetComponent<AvatarImmersiveBackdrop>().ActiveWorld;
                var door = world.Find("Door").GetComponent<BoxCollider>();
                Assert.That(model.position.z, Is.EqualTo(door.bounds.min.z - package.body.radius).Within(.08f),
                    "Walk across the room and stop at the entrance");
                rig.AdvancePresentation(1f);
                var eye = rig.CaptureFraming().CameraPosition;
                Assert.That(eye.z, Is.LessThan(door.bounds.min.z));
                Assert.That(Vector3.Distance(eye, model.position), Is.GreaterThan(1.5f),
                    "Showcase should find a clear angle near a wall");
                Assert.That(rug.transform.root.position, Is.EqualTo(Vector3.zero));
                rig.SetPresentationMode(false, "fullbody");
                Assert.That(model.position, Is.EqualTo(origin));
                Assert.That(model.GetComponent<AvatarRoomMotor>().InPhysics, Is.False);
                rig.SetPresentationMode(true, "fullbody");
                rig.BeginShowcaseDragForTests();
                rig.ApplyRotationDelta(180f, 1f);
                for (var i = 0; i < 120; i++) rig.AdvanceShowcaseMotion(1f / 60f);
                Assert.That(Vector3.Dot(model.forward, Vector3.back), Is.GreaterThan(.999f));
                Assert.That(facade.RequestAction(walk).Outcome, Is.EqualTo(AvatarActionRequestOutcome.Started));
                yield return null;
                var lowest = model.position.y;
                var highest = model.position.y;
                deadline = Time.realtimeSinceStartup + 14f;
                while (facade.Snapshot.Motion.CurrentActionId == walk && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    lowest = Mathf.Min(lowest, model.position.y);
                    highest = Mathf.Max(highest, model.position.y);
                }
                Debug.Log($"Reverse walk ended at {model.position:F5}, root travel Y={highest - lowest:F5}");
                Assert.That(highest - lowest, Is.LessThan(.005f), "Rug relief must not lift the capsule");
                Assert.That(facade.Snapshot.Motion.CurrentActionId, Is.Not.EqualTo(walk));
                var floor = world.Find("Floor").GetComponent<BoxCollider>();
                var rail = world.Find("Terrace rail").GetComponent<BoxCollider>();
                Assert.That(model.position.z, Is.EqualTo(rail.bounds.max.z + package.body.radius).Within(.08f),
                    "Walk through the arch and stop inside the terrace railing");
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
                Assert.That(Vector3.Distance(model.position, before), Is.LessThan(.005f), "Failed load must preserve the resting position");
                Assert.That(model.GetComponent<AvatarRoomMotor>().InPhysics, Is.True);

                rig.SetBackground("film");
                Assert.That(model.position, Is.EqualTo(origin));
                Assert.That(model.GetComponent<AvatarRoomMotor>().InPhysics, Is.False);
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
                // The full-body camera can pass above the console and directly into its vase.
                var world = host.GetComponent<AvatarImmersiveBackdrop>().ActiveWorld;
                var vase = world.Find("Vase1").GetComponent<MeshRenderer>().bounds;
                var start = vase.center + Vector3.back * .62f;
                Assert.That(Physics.SphereCast(start, .1f, Vector3.forward, out var decor, .62f,
                    AvatarImmersiveBackdrop.VisibleSurfaceMask, QueryTriggerInteraction.Ignore), Is.True);
                Assert.That(decor.point.z, Is.LessThanOrEqualTo(vase.min.z + .01f),
                    "The camera must stop before the visible surface, even above the tabletop");
                rig.SetImmersiveControlEnabled(true);
                void Settle()
                {
                    for (var i = 0; i < 180; i++) rig.AdvancePresentation(1f / 60f);
                }
                Settle();
                Assert.That(rig.CaptureFraming().CameraPosition.z,
                    Is.EqualTo(-4f * Mathf.Cos(10f * Mathf.Deg2Rad)).Within(.2f));
                rig.ApplyOrbitDelta(0f, -10f, -6f);
                Settle();
                var rear = rig.CaptureFraming();
                void AssertClearance(Vector3 position, Vector3 direction, string obstacle)
                {
                    var pivot = new Vector3(position.x, position.y, 0f);
                    Assert.That(Physics.Raycast(pivot, direction, out var hit, 7f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.True, obstacle);
                    var gap = Vector3.Dot(hit.point - position, direction);
                    Assert.That(gap, Is.InRange(.04f, .1f), obstacle);
                }
                Assert.That(rear.CameraPosition.z, Is.EqualTo(-6f).Within(.15f), "Open arch clears the zoomed-out camera");
                rig.ApplyOrbitDelta(180f, 0f);
                Settle();
                var front = rig.CaptureFraming();
                AssertClearance(front.CameraPosition, Vector3.forward, "Door");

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
                Assert.That(rig.CaptureFraming().CameraPosition.z, Is.EqualTo(free.z).Within(.02f),
                    "Zero recovery damping restores the chosen distance immediately");
                Settle();
                Assert.That(Vector3.Distance(rig.CaptureFraming().CameraPosition, free), Is.LessThan(.005f));
                rig.SetImmersiveControlEnabled(false);
                Debug.Log($"ORBIT rear={rear.CameraPosition.z:F3} door={front.CameraPosition.z:F3} close={close.z:F3} restored={free.z:F3}");
            }
            finally
            {
                Object.Destroy(blocker);
                Object.Destroy(host);
            }
        }

        [TestCase(MovementRange.Id, -30, 1, -38)]
        [TestCase("apricot-room", 3, 1, -9)]
        public void SkyCoversTransparentCameraAtBoundary(string background, float x, float y, float z)
        {
            var world = Object.Instantiate(Resources.Load<GameObject>(AvatarBackgroundCatalog.Find(background).Path));
            var camera = new GameObject("Sky coverage").AddComponent<Camera>();
            var target = RenderTexture.GetTemporary(96, 54, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            try
            {
                world.SetActive(true);
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.farClipPlane = 100f;
                camera.targetTexture = target;
                camera.transform.position = new Vector3(x, y, z);
                camera.transform.LookAt(background == MovementRange.Id ? new Vector3(51, 61, 54) : new Vector3(0, 4, -18));
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                Assert.That(pixels.GetPixels32().Count(p => p.a == 0), Is.Zero, "Sky leaked desktop pixels");
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
                Object.Destroy(camera.gameObject);
                Object.Destroy(world);
            }
        }

        [UnityTest]
        public IEnumerator MovementRangeProvidesRunwayObstaclesAndReferenceLens()
        {
            using var facade = AvatarRuntimePlayModeTests.CreateLocalRuntime("Movement range", out var host);
            var rig = host.GetComponent<AvatarSceneRig>();
            try
            {
                var loading = facade.LoadPackageAsync(LoadRoomActions(allGaits: true));
                while (!loading.IsCompleted) yield return null;
                Assert.That(loading.GetAwaiter().GetResult().Outcome, Is.EqualTo(AvatarLoadOutcome.Loaded));
                rig.SetBackground("movement-range");
                rig.SetPresentationMode(true, "center");
                rig.SetImmersiveControlEnabled(true);
                yield return null;
                var world = host.GetComponent<AvatarImmersiveBackdrop>().ActiveWorld;
                Assert.That(world.Find("Runway").GetComponent<BoxCollider>().bounds.size.z, Is.EqualTo(80f));
                Assert.That(world.Find("Steps"), Is.Not.Null);
                Physics.SyncTransforms();
                var capsuleMask = Physics.DefaultRaycastLayers & ~(1 << AvatarImmersiveBackdrop.FootSurfaceLayer);
                foreach (var lane in new[] { 9f, 15f, 21f })
                {
                    var previous = 0f;
                    for (int i = 0; i <= 210; i++)
                    {
                        var above = new Vector3(lane, 5f, 2f + i * .05f);
                        Assert.That(Physics.Raycast(above, Vector3.down, out var floor, 6f, capsuleMask), Is.True);
                        Assert.That(floor.point.y - previous, Is.InRange(-.001f, .02f), "Continuous capsule support");
                        previous = floor.point.y;
                    }
                    Assert.That(Physics.Raycast(new Vector3(lane, 5, 3.3f), Vector3.down, out var tread, 6f,
                        AvatarImmersiveBackdrop.VisibleSurfaceMask), Is.True);
                    Assert.That(tread.collider.name, Is.EqualTo("Steps"));
                    Assert.That(tread.point.y, Is.EqualTo(previous / 12f).Within(.001f));
                }
                Assert.That(world.Find("Drop platform").GetComponent<BoxCollider>().bounds.max.y, Is.EqualTo(4.5f));
                rig.AdvancePresentation(1f);
                var frame = rig.CaptureFraming();
                Assert.That(frame.CameraFieldOfView, Is.EqualTo(60f).Within(.01f));
                Assert.That(frame.CameraPosition.z, Is.EqualTo(-6f * Mathf.Cos(10f * Mathf.Deg2Rad)).Within(.2f));
                rig.SetBackground("apricot-room");
                Assert.That(world == null || !world.gameObject.activeSelf, Is.True);
                rig.SetBackground("film");
                yield return null;
            }
            finally { Object.Destroy(host); }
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

                var origin = rig.CaptureFraming().ShowcaseAvatar.position;

                rig.SetBackground("apricot-room");
                rig.SetPresentationMode(true, "center");
                yield return new WaitForSecondsRealtime(.2f);
                var model = rig.CaptureFraming().ShowcaseAvatar;
                var motor = model.GetComponent<AvatarRoomMotor>();

                rig.SetImmersiveControlEnabled(true);
                rig.AdvancePresentation(1f);

                var world = host.GetComponent<AvatarImmersiveBackdrop>().ActiveWorld;
                var rest = new AvatarMoveCommand(Vector3.zero, false, false, false);
                var auto = motor.Navigate(world, rest, false, new Vector3(0f, 0f, -8f), .02f);
                Assert.That(auto.WorldDirection.z, Is.LessThan(-.5f), "The terrace is reachable through the arch");
                Assert.That(auto.SlowWalk, Is.True);
                motor.Navigate(world, rest, true, null, .02f);
                Assert.That(motor.Navigating, Is.True);
                // Default WASD uses Run and turns toward camera-relative forward (+Z from behind the avatar).
                rig.ApplyRemoteMoveInput(@"{""x"":0,""z"":1,""sprint"":false,""walkHeld"":false,""walkToggleSeq"":0,""jumpSeq"":0}");
                for (var elapsed = 0f; elapsed < .35f; elapsed += Time.deltaTime) yield return null;
                Assert.That(motor.Motion.AnimatorMovement, Is.EqualTo("run-start"));
                Assert.That(motor.Navigating, Is.False, "Manual input takes priority");
                Assert.That(motor.Motion.MovementTransition, Is.EqualTo("run-start"));
                Assert.That(model.position.z, Is.GreaterThan(origin.z + .5f), "W moves away from camera into the room");
                Assert.That(Vector3.Dot(model.forward, Vector3.forward), Is.GreaterThan(.95f), "Smoothly turns toward movement direction");

                // Holding Ctrl switches to slow Walk; holding Shift overrides to Sprint.
                rig.ApplyRemoteMoveInput(@"{""x"":1,""z"":0,""sprint"":false,""walkHeld"":true,""walkToggleSeq"":0,""jumpSeq"":0}");
                var walkLimit = Time.realtimeSinceStartup + 1.5f;
                while (motor.Motion.AnimatorMovement != "walk" && Time.realtimeSinceStartup < walkLimit) yield return null;
                Assert.That(motor.Motion.AnimatorMovement, Is.EqualTo("walk"));

                rig.ApplyRemoteMoveInput(@"{""x"":-1,""z"":0,""sprint"":true,""walkHeld"":true,""walkToggleSeq"":0,""jumpSeq"":0}");
                var dashLimit = Time.realtimeSinceStartup + .65f;
                while (motor.Motion.AnimatorMovement != "sprint-start" && Time.realtimeSinceStartup < dashLimit) yield return null;
                Assert.That(motor.Motion.AnimatorMovement, Is.EqualTo("sprint-start"));
                Assert.That(motor.Motion.MovementTransition, Is.EqualTo("sprint-start"));
                var launchLimit = Time.realtimeSinceStartup + 1.2f;
                while (motor.Motion.AnimatorMovement != "sprint" && Time.realtimeSinceStartup < launchLimit)
                    yield return null;
                Assert.That(motor.Motion.AnimatorMovement, Is.EqualTo("sprint"));
                Assert.That(motor.Motion.MovementTransition, Is.Not.EqualTo("sprint-start"));

                Assert.That(rig.CaptureFraming().CameraFieldOfView, Is.EqualTo(50f).Within(.01f));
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
                Assert.That(peakY - groundY, Is.InRange(.7f, .95f));
                Assert.That(motor.Grounded, Is.True);
                Assert.That(motor.Motion.MovementTransition, Is.EqualTo("land-low"));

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

                // Second exit (leaving immersive mode) restores desktop origin and disables physics.
                rig.SetPresentationMode(false, "center");
                Assert.That(model.position, Is.EqualTo(origin));
                Assert.That(model.GetComponent<AvatarRoomMotor>().InPhysics, Is.False);
            }
            finally
            {
                Object.Destroy(host);
            }
        }
    }
}
