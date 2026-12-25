using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using UniVRM10;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Tests
{
    public sealed class FootPlacementTests
    {
#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator OriginalMarkedMovement() => RunOriginalMovement(false);

        [UnityTest]
        public IEnumerator OriginalSteeringAcrossFrameRates() => RunOriginalMovement(true);

        private static IEnumerator RunOriginalMovement(bool steeringOnly)
        {
            var path = System.Environment.GetEnvironmentVariable("KATARUNE_ORIGINAL_TEST_PACKAGE");
            if (!File.Exists(path)) Assert.Ignore("Set KATARUNE_ORIGINAL_TEST_PACKAGE to the prepared local package.");
            var package = JsonUtility.FromJson<AvatarCharacterPackage>(File.ReadAllText(path));
            var pack = AssetBundle.LoadFromFile(package.model);
            var root = Object.Instantiate(pack.LoadAsset<GameObject>("character"));
            var floor = new GameObject("Marker test floor");
            var mode = Physics.simulationMode;
            try
            {
                root.SetActive(true);
                var rig = root.GetComponent<OriginalAvatarBinding>();
                var loading = PackageMotionInstance.PrepareRigAsync(null, package, CancellationToken.None, original: rig);
                while (!loading.IsCompleted) yield return null;
                using var motion = loading.GetAwaiter().GetResult();
                motion.SetSceneType(AvatarSceneType.World);
                Assert.NotNull(motion.Ground);
                var timing = OriginalMotionSettings.Parse(package.originalMotionJson);
                var motor = root.AddComponent<AvatarRoomMotor>();
                motor.enabled = false;
                motor.Configure(motion, default);
                motor.PracticeProfile.movementGraceSeconds = 0f;
                Assert.AreEqual(package.bodyType, motor.PracticeGaits.BodyForm.ToString().ToLowerInvariant());
                floor.AddComponent<BoxCollider>().size = new Vector3(8, .1f, 800f);
                floor.transform.position = new Vector3(40, -.05f, 0);
                root.transform.position = new Vector3(40, motor.StandingRootY, 0);
                Physics.SyncTransforms();
                Physics.simulationMode = SimulationMode.Script;
                const float dt = 1f / 60;
                var walk = new AvatarMoveCommand(Vector3.forward, false, true, false);
                var press = new AvatarMoveCommand(Vector3.forward, true, false, false);
                var stop = new AvatarMoveCommand(Vector3.zero, false, false, false);
                System.Action<AvatarMoveCommand> CreateRenderer(int fps)
                {
                    var frameDt = 1f / fps;
                    return input =>
                    {
                        motor.Submit(input);
                        motor.Present(frameDt);
                        motion.Tick(frameDt);
                    };
                }
                if (steeringOnly)
                {
                    foreach (var fps in new[] { 30, 120 })
                    {
                        motor.PausePhysics();
                        motion.CancelAction();
                        root.transform.SetPositionAndRotation(new Vector3(40, motor.StandingRootY, 0), Quaternion.identity);
                        var render = CreateRenderer(fps);
                        for (var i = 0; i < fps; i++) render(walk);
                        // Rendering between physics ticks must not predict a different heading.
                        float peak = 0f;
                        for (int i = 1; i <= fps; i++)
                        {
                            var camera = Quaternion.Euler(0, i * 180f / fps, 0);
                            var direction = AvatarSceneRig.ResolveCameraRelativeDirection(camera, Vector2.up);
                            render(new AvatarMoveCommand(direction, false, true, false));
                            var travel = Vector3.ProjectOnPlane(motor.PracticeVelocity, Vector3.up);
                            Assert.That(Vector3.Dot(direction.normalized, travel.normalized), Is.GreaterThan(.999f));
                            Assert.IsNull(motion.PivotClip);
                            peak = Mathf.Max(peak, Mathf.Abs(Mathf.DeltaAngle(root.transform.eulerAngles.y, camera.eulerAngles.y)));
                        }
                        Debug.Log($"YAW {fps} fps, 50 Hz physics, peak relative error={peak:F4}");
                        for (int i = 0; i < 1 + fps / 50; i++) render(stop);
                        var braking = Vector3.ProjectOnPlane(motor.PracticeVelocity, Vector3.up);
                        if (braking.sqrMagnitude > .001f)
                            Assert.That(Vector3.Dot(braking.normalized, root.transform.forward), Is.GreaterThan(.999f));
                        for (int i = 0; i < fps / 3; i++) render(stop);
                        Assert.That(Vector3.Angle(root.transform.forward, Vector3.back), Is.LessThan(.1f));
                    }
                    yield break;
                }
                void Step(AvatarMoveCommand input)
                {
                    motor.Submit(input);
                    motor.StepPhysics(dt);
                    Physics.Simulate(dt);
                    motor.Present(dt);
                    motion.Tick(dt);
                    motor.ApplyGrounding(dt);
                }
                string Key() => motion.MovementTransition ?? motion.Gait?.action ?? "idle";
                var running = new AvatarMoveCommand(Vector3.forward, false, false, false);
                var movingJump = new AvatarMoveCommand(Vector3.forward, false, false, true);
                void Until(string key, AvatarMoveCommand input)
                {
                    for (int i = 0; i < 540 && Key() != key; ++i) Step(input);
                    Assert.That(Key(), Is.EqualTo(key), motor.PracticeState);
                }
                if (motion.UsesOriginalAvatar)
                {
                    Assert.That(motor.StandingRootY, Is.EqualTo(motion.Body.standingRootY));
                    var skin = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == "Body");
                    var mesh = new Mesh();
                    try
                    {
                        for (int i = 0; i < 10; i++) Step(stop);
                        skin.BakeMesh(mesh);
                        var low = mesh.vertices.Min(v => skin.transform.TransformPoint(v).y);
                        Assert.That(low, Is.InRange(-.003f, .006f), "Standing shoe height");
                    }
                    finally { Object.Destroy(mesh); }
                }
                foreach (var direction in new[] { Vector3.left, Vector3.right, Vector3.back })
                {
                    motor.PausePhysics();
                    motion.CancelAction();
                    root.transform.SetPositionAndRotation(new Vector3(40, motor.StandingRootY, 0), Quaternion.identity);
                    var input = new AvatarMoveCommand(direction, false, false, false);
                    for (var frame = 0; frame < 16; frame++)
                    {
                        motor.Submit(frame < 2 ? input : stop);
                        motor.StepPhysics(dt);
                        Physics.Simulate(dt);
                        motor.Present(dt);
                        motion.Tick(dt);
                        if (frame == 0)
                        {
                            Assert.That(Vector3.Angle(root.transform.forward, Vector3.forward), Is.LessThan(15f));
                            Assert.That(motion.PivotClip, Is.EqualTo(direction.x < 0 ? "turn-left" : "turn-right"));
                        }
                    }
                    Assert.That(motion.PivotClip, Is.Null);
                    Assert.That(Vector3.Angle(root.transform.forward, direction), Is.LessThan(.1f));
                }
                // Exercise both sides without assuming a frame count, foot order or blend duration.
                foreach (var gait in new[] { walk, running, press })
                {
                    var cycle = gait.Sprint ? "sprint" : gait.SlowWalk ? "walk" : "run";
                    var sides = new HashSet<bool>();
                    for (int sample = 0; sample < 4; sample++)
                    {
                        motor.PausePhysics();
                        motion.CancelAction();
                        root.transform.SetPositionAndRotation(new Vector3(40, motor.StandingRootY, 0), Quaternion.identity);
                        Step(gait);
                        Until(cycle, gait);
                        var length = motion.GaitDuration;
                        for (int i = 0; i < length * (.25f + sample * .25f) / dt; i++) Step(gait);
                        Until(cycle + "-stop-left", stop);
                        sides.Add(motion.Ground.Mirror);
                        Assert.AreEqual(motion.Ground.Key, motion.AnimatorMovement);
                        Until("walk", walk);
                        Assert.AreEqual(motion.Ground.Seconds, motion.BodyActionSeconds, .001f);
                    }
                    Assert.AreEqual(2, sides.Count, cycle);
                }
                // A brief sprint input is latched until a valid phase exit.
                yield return null;
                foreach (var fps in new[] { 30, 120 })
                {
                    motor.PausePhysics();
                    motion.CancelAction();
                    var render = CreateRenderer(fps);
                    for (var i = 0; i < fps; i++) render(walk);
                    var seen = new List<string> { Key() };
                    for (var i = 0; i < fps * 16; i++)
                    {
                        render(i == 0 ? press : walk);
                        if (seen[^1] == Key()) continue;
                        seen.Add(Key());
                        if (Key() == "walk") break;
                    }
                    CollectionAssert.AreEqual(new[] { "walk", "sprint-start", "sprint", "sprint-to-run",
                        "run", "run-to-walk", "walk" }, seen, $"render at {fps} fps");
                }
                // Take off from a run and from the accelerating portion of SprintBS.
                // Releasing movement in the air must not erase launch momentum.
                float JumpTravel(bool burst)
                {
                    motor.PausePhysics();
                    motion.CancelAction();
                    root.transform.SetPositionAndRotation(new Vector3(40, motor.StandingRootY, 0), Quaternion.identity);
                    var run = new AvatarMoveCommand(Vector3.forward, false, false, false);
                    Step(run);
                    Until("run", run);
                    if (burst)
                    {
                        Until("sprint-start", press);
                        for (int tick = 0; tick < 540 && motion.Ground.Phase < .5f && Key() == "sprint-start"; tick++) Step(press);
                        Assert.That(Key(), Is.EqualTo("sprint-start"));
                    }
                    var speed = motor.PracticeVelocity.z;
                    var start = root.transform.position.z;
                    Step(new AvatarMoveCommand(Vector3.forward, burst, false, true));
                    Assert.That(motor.PracticeVelocity.z, Is.EqualTo(speed).Within(.01f));
                    for (int i = 0; i < 60 && !motor.Grounded; i++) Step(stop);
                    Assert.That(motor.Grounded, Is.True, $"takeoff={speed}, position={root.transform.position}");
                    var distance = root.transform.position.z - start;
                    Debug.Log($"TRAVEL burst={burst} takeoff={speed:F3} distance={distance:F3}");
                    return distance;
                }
                var runningDistance = JumpTravel(false);
                Assert.Positive(runningDistance);
                Assert.Positive(JumpTravel(true));
                foreach (var next in new[] { running, press })
                {
                    motor.PausePhysics();
                    motion.CancelAction();
                    Step(next);
                    Until(next.Sprint ? "sprint" : "run", next);
                    Step(new AvatarMoveCommand(Vector3.forward, next.Sprint, false, true));
                    var takeoff = motion.Mirrored(next.Sprint ? "jump-sprint" : "jump-run");
                    for (var i = 0; i < 60 && !motor.Grounded; i++) Step(next);
                    var impact = next.Sprint ? "land-sprint" : "land-run";
                    Assert.That(Key(), Is.EqualTo(impact));
                    Assert.That(motion.Mirrored(impact), Is.EqualTo(takeoff));
                    var handoff = next.Sprint ? timing.air.landingPhase.sprint : timing.air.landingPhase.run;
                    Until(next.Sprint ? "sprint" : "run", next);
                    Assert.That(Key(), Is.EqualTo(next.Sprint ? "sprint" : "run"));
                    var phaseError = Mathf.Abs(Mathf.DeltaAngle(motion.GaitPhase * 360, handoff * 360)) / 360;
                    Assert.That(phaseError * motion.GaitDuration, Is.LessThan(dt * 1.1f), impact);
                }
                // A static impact cannot be skipped by an extra physics tick.
                foreach (var next in new[] { running, press })
                {
                    motor.PausePhysics();
                    motion.CancelAction();
                    Step(stop);
                    Step(new AvatarMoveCommand(Vector3.zero, false, false, true));
                    for (var i = 0; i < 60 && !motor.Grounded; ++i)
                    {
                        motor.Submit(stop);
                        motor.StepPhysics(dt);
                        Physics.Simulate(dt);
                        if (motor.Grounded) break;
                        motor.Present(dt);
                        motion.Tick(dt);
                    }
                    for (var i = 0; i < 3; ++i)
                    {
                        motor.Submit(next);
                        motor.StepPhysics(dt);
                        Physics.Simulate(dt);
                        Assert.That(motor.PracticeState, Is.EqualTo("FallOnGroundLit"));
                    }
                    motor.Present(dt);
                    motion.Tick(dt);
                    Assert.That(motion.AnimatorMovement, Is.EqualTo("land-low"));
                    Step(next);
                    Assert.That(motor.PracticeState, Is.EqualTo(next.Sprint ? "Sprint" : "Run"));
                    Assert.That(motion.AnimatorMovement, Is.EqualTo(next.Sprint ? "sprint" : "run"));
                    Assert.That(motion.BodyBlend, Is.EqualTo(1f / 8f).Within(.001f));
                    Assert.That(motion.AnimatorTargetWeight, Is.EqualTo(1f / 8f).Within(.001f));
                }
                // Jump selection switches independently from the Animator exit time.
                foreach (var after in new[] { false, true })
                {
                    motor.PausePhysics();
                    motion.CancelAction();
                    Step(running);
                    Until("run", running);
                    Until("run-to-walk", walk);
                    if (after)
                        for (int tick = 0; tick < 540 && Key() == "run-to-walk" && motion.Ground.Phase < timing.air.walkAfter; tick++) Step(walk);
                    Assert.AreEqual("run-to-walk", Key());
                    Step(movingJump);
                    Assert.AreEqual(after ? "jump-walk" : "jump-run", motion.AnimatorMovement);
                }
                motor.PausePhysics();
                motion.CancelAction();
                for (var i = 0; i < 20; i++) Step(stop);
                var ground = root.transform.position.y;
                Step(new AvatarMoveCommand(Vector3.zero, false, false, true));
                float rise = 0f;
                bool landed = false;
                for (var i = 1; i <= 60; i++)
                {
                    Step(stop);
                    rise = Mathf.Max(rise, root.transform.position.y - ground);
                    Assert.That(Key(), Is.Not.EqualTo("fall-loop"));
                    if (!motor.Grounded) Assert.That(motor.PracticeState, Is.EqualTo("Jump"));
                    landed |= motor.Grounded && Key() == "land-low";
                }
                Debug.Log($"Original jump rise={rise:F3} m");
                Assert.That(rise, Is.EqualTo(1.35f).Within(.05f));
                Assert.That(landed, Is.True);
                // The package supplies four separate one-shots, each with its own duration.
                foreach (var (gait, key) in new[] { ((string)null, "jump"), ("walk", "jump-walk"),
                    ("run", "jump-run"), ("sprint", "jump-sprint") })
                {
                    var gaitId = gait == null ? null : package.actions.Single(a => a.key == gait).id;
                    Assert.That(motion.BodyProfile.JumpActionId(gaitId), Is.EqualTo(package.actions.Single(a => a.key == key).id));
                }
                Step(new AvatarMoveCommand(Vector3.zero, false, false, true));
                floor.transform.position += Vector3.down * 6;
                Physics.SyncTransforms();
                var fallStart = dt;
                for (var i = 0; i < 90 && Key() != "fall-loop"; i++)
                {
                    Step(stop);
                    fallStart += dt;
                }
                Assert.That(Key(), Is.EqualTo("fall-loop"));
                var overlap = MotionDefaults.Current.BlendSeconds("jump", "fall-loop");
                Debug.Log($"Jump to fall starts at {fallStart:F3} s with {overlap:F3} s overlap");
                // The original standing jump is 66 frames plus the imported endpoint.
                Assert.That(fallStart + overlap, Is.EqualTo(67 * dt).Within(2 * dt));
                Assert.That(root.transform.position.y, Is.LessThan(ground));
                for (var i = 0; i < 60 && !motor.Grounded; i++) Step(stop);
                Assert.That(Key(), Is.EqualTo("land-high"));
                var rule = timing.EventsFor("land-high");
                var release = motion.TransitionDuration * rule.release.Value / rule.frames;
                for (var i = 0; i < 180 && motion.TransitionTime < release; ++i)
                {
                    Step(movingJump);
                    Assert.That(motor.PracticeState, Is.EqualTo("FallOnGround"));
                }
                Assert.That(motion.TransitionTime, Is.GreaterThanOrEqualTo(release));
                Step(running);
                Assert.That(motor.PracticeState, Is.EqualTo("Run"));
                floor.SetActive(false);
                Physics.SyncTransforms();
                Step(stop);
                Assert.That(Key(), Is.EqualTo("fall-loop"), "Without a jump the drop starts immediately");
                motor.PausePhysics();
                var jump = package.actions.Single(a => a.key == "jump-run").id;
                var fallFrames = Mathf.RoundToInt(MotionDefaults.Current.BlendSeconds("jump-run", "fall-loop") * 60);
                var legs = new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg,
                    HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg }.Select(motion.ControlBone).ToArray();
                Quaternion[] Pose() => legs.Select(b => b.localRotation).ToArray();
                float Change(Quaternion[] pose) => Pose().Zip(pose, Quaternion.Angle).Max();
                Quaternion[] midpoint = null, descent = null;
                foreach (var mirror in new[] { false, true })
                {
                    // Both trials must begin at rest, including any prior fall transition.
                    for (var i = 0; i < 35; ++i) motion.Tick(dt);
                    Assert.That(motion.AnimatorMovement, Is.EqualTo("idle"));
                    Assert.That(motion.BodyBlend, Is.EqualTo(1f));
                    motion.StartJump(jump, mirror);
                    for (var i = 0; i < 21; i++) motion.Tick(dt);
                    Assert.That(motion.AnimatorMovement, Is.EqualTo("jump-run"));
                    Assert.That(motion.BodyBlend, Is.EqualTo(1f));
                    var apex = Pose();
                    motion.StartFalling(jump);
                    Assert.That(motion.MovementTransition, Is.EqualTo("fall-loop"));
                    motion.Tick(0);
                    var delta = Change(apex);
                    Debug.Log($"Jump apex mirror={mirror} instantaneous leg change={delta:F3} degrees");
                    if (fallFrames > 0)
                        Assert.That(delta, Is.LessThan(.1f), "Starting the fade must preserve the takeoff side");
                    for (var i = 0; i < fallFrames / 2; i++) motion.Tick(dt);
                    if (midpoint != null && fallFrames > 1)
                        Assert.That(Change(midpoint), Is.GreaterThan(.1f), "Both jump sides must still contribute halfway");
                    if (fallFrames > 1)
                    {
                        var outgoing = motion.MovementWeights(0);
                        var incoming = motion.MovementWeights(1);
                        Assert.That(outgoing.body, Is.InRange(.4f, .6f));
                        Assert.That(outgoing.body + incoming.body, Is.EqualTo(1f).Within(.001f));
                        Assert.That(outgoing.auxiliary, Is.EqualTo(outgoing.body).Within(.001f));
                        Assert.That(incoming.auxiliary, Is.EqualTo(incoming.body).Within(.001f));
                    }
                    midpoint = Pose();
                    for (var i = fallFrames / 2; i < fallFrames; i++) motion.Tick(dt);
                    Assert.That(motion.AnimatorMovement, Is.EqualTo("fall-loop"));
                    Assert.That(motion.BodyBlend, Is.EqualTo(1f).Within(.001f));
                    if (descent != null) Assert.That(Change(descent), Is.LessThan(.1f));
                    descent = Pose();
                    motion.PlayMovementTransition(null);
                    motion.CancelAction();
                }
            }
            finally
            {
                Physics.simulationMode = mode;
                Object.Destroy(root);
                Object.Destroy(floor);
                pack.Unload(false);
            }
        }

        [UnityTest]
        public IEnumerator OriginalGaitReflectionSwapsFootTrajectories()
        {
            var folder = System.Environment.GetEnvironmentVariable("KATARUNE_ORIGINAL_SOURCE")
                ?? "Assets/KataruneLocal/OriginalSample";
            if (!File.Exists(folder + "/Character.prefab")) Assert.Ignore("Requires the original rig sample.");
            var bodyFolder = System.Environment.GetEnvironmentVariable("KATARUNE_ORIGINAL_BODY_SOURCE") ?? folder;
            var auxiliaryFolder = Directory.Exists(folder + "/Animations") ? folder + "/Animations" : folder;
            var root = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(folder + "/Character.prefab"));
            try
            {
                root.SetActive(true);
                var animator = root.GetComponentInChildren<Animator>(true);
                animator.Rebind();
                var binding = root.AddComponent<OriginalAvatarBinding>();
                binding.avatar = animator.avatar;
                binding.skeleton = animator.transform;
                var skirt = binding.skeleton.GetComponentsInChildren<Transform>(true)
                    .Single(t => t.name == "Bone_SkirtA01_M");
                binding.paths = new[] { UnityEditor.AnimationUtility.CalculateTransformPath(skirt, binding.skeleton) };
                binding.pairs = new[] { "WalkCycle", "RunCycle" }.Select(gait => new OriginalAvatarBinding.Pair
                {
                    action = gait,
                    auxiliary = UnityEditor.AssetDatabase.LoadAssetAtPath<AnimationClip>(
                        Directory.GetFiles(auxiliaryFolder, "Ani_Avatar_*_*_*_" + gait + ".anim").Single())
                }).ToArray();
                var left = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                var right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                root.transform.rotation = Quaternion.Euler(0, 65, 0);
                using var sampler = new NativePackageMotionSampler(null, binding);
                Vector3 Foot(Transform foot) => animator.transform.InverseTransformPoint(foot.position);
                foreach (var gait in new[] { "WalkCycle", "RunCycle" })
                {
                    var clip = UnityEditor.AssetDatabase.LoadAssetAtPath<AnimationClip>(
                        bodyFolder + "/Ani_Avatar_Girl_" + gait + ".anim");
                    using var source = sampler.Create(clip, gait);
                    var maxSkirt = 0f;
                    var rest = skirt.localRotation;
                    var maxStride = 0f;
                    for (var i = 0; i < 12; i++)
                    {
                        var t = clip.length * i / 12f;
                        source.Sample(t, null);
                        var l = Foot(left);
                        var r = Foot(right);
                        maxStride = Mathf.Max(maxStride, Mathf.Abs(l.z - r.z));
                        Assert.That(sampler.SampleMirrored(source, t, null), Is.True);
                        maxSkirt = Mathf.Max(maxSkirt, Quaternion.Angle(rest, skirt.localRotation));
                        l.x = -l.x;
                        r.x = -r.x;
                        Assert.That(Vector3.Distance(Foot(right), l), Is.LessThan(.015f), gait + " right " + i);
                        Assert.That(Vector3.Distance(Foot(left), r), Is.LessThan(.015f), gait + " left " + i);
                    }
                    Assert.That(maxStride, Is.GreaterThan(.12f));
                    Assert.That(maxSkirt, Is.GreaterThan(.5f));
                }
            }
            finally { Object.Destroy(root); }
            yield return null;
        }
#endif

        [UnityTest]
        public IEnumerator DefaultSolesAndStride()
        {
            var package = RoomContactTests.LoadRoomActions(allGaits: true, allPoses: true);
            var loading = Vrm10.LoadPathAsync(package.model);
            while (!loading.IsCompleted) yield return null;
            var model = loading.GetAwaiter().GetResult();
            model.UpdateType = Vrm10Instance.UpdateTypes.None;
            model.gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
            var mode = Physics.simulationMode;
            var ground = new GameObject("Foot placement floor");
            var baked = new Mesh();
            PackageMotionInstance motion = null;
            try
            {
                var shoe = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(s => s.name.Contains("Shoes"));
                shoe.BakeMesh(baked);
                var isLeft = baked.vertices.Select(v => shoe.transform.TransformPoint(v).x < 0f).ToArray();
                Assert.That(isLeft.Distinct().Count(), Is.EqualTo(2));
                // Use a fixed mesh vertex at each ball of the foot to detect sliding.
                var rest = baked.vertices.Select(v => shoe.transform.TransformPoint(v)).ToArray();
                int Ball(HumanBodyBones bone)
                {
                    var point = model.Runtime.ControlRig.GetBoneTransform(bone).position;
                    point.y -= .026f;
                    return Enumerable.Range(0, rest.Length).OrderBy(i => (rest[i] - point).sqrMagnitude).First();
                }
                var leftBall = Ball(HumanBodyBones.LeftToes);
                var rightBall = Ball(HumanBodyBones.RightToes);
                var vertices = new List<Vector3>(isLeft.Length);
                var prepare = PackageMotionInstance.PrepareAsync(model, package, File.ReadAllBytes(package.model), CancellationToken.None);
                while (!prepare.IsCompleted) yield return null;
                motion = prepare.GetAwaiter().GetResult();
                motion.SetSceneType(AvatarSceneType.World);
                var motor = model.gameObject.AddComponent<AvatarRoomMotor>();
                motor.enabled = false;
                motor.Configure(motion, default);
                motor.PracticeProfile.movementGraceSeconds = 0f;
                var floor = ground.AddComponent<BoxCollider>();
                floor.size = new Vector3(4f, .1f, 100f);
                ground.transform.position = new Vector3(4f, -.05f, 0);
                var origin = new Vector3(4f, motor.StandingRootY, 0);
                model.transform.position = origin;
                Physics.SyncTransforms();

                Physics.simulationMode = SimulationMode.Script;
                var dt = 1f / 60f;
                void Simulate(AvatarMoveCommand command)
                {
                    motor.Submit(command);
                    motor.StepPhysics(dt);
                    Physics.Simulate(dt);
                    motor.Present(dt);
                }
                void Step(AvatarMoveCommand command = default)
                {
                    Simulate(command);
                    motion.Tick(dt);
                    var capsulePosition = model.transform.position;
                    motor.ApplyGrounding(dt);
                    Assert.That(model.transform.position, Is.EqualTo(capsulePosition), "IK must not move the capsule");
                    model.Runtime.Process();
                }
                void Sample(out Vector3 left, out Vector3 right, Vector3 axis = default)
                {
                    shoe.BakeMesh(baked);
                    baked.GetVertices(vertices);
                    if (axis == default) axis = Vector3.up;
                    left = right = axis * 1000f;
                    var matrix = shoe.transform.localToWorldMatrix;
                    for (int i = 0; i < vertices.Count; ++i)
                    {
                        var point = matrix.MultiplyPoint3x4(vertices[i]);
                        if (isLeft[i]) { if (Vector3.Dot(point - left, axis) < 0) left = point; }
                        else if (Vector3.Dot(point - right, axis) < 0) right = point;
                    }
                }
                for (int i=0;i<30;i++) Step();
                Sample(out var l, out var r);
                Debug.Log($"GROUND idle left {l:F4}, right {r:F4}");
                Assert.That(Mathf.Max(Mathf.Abs(l.y), Mathf.Abs(r.y)), Is.LessThan(.02f));

                Assert.That(package.body.grounding.poses, Is.Not.Empty);
                dt = 1f / 30f;
                foreach (var pose in package.body.grounding.poses)
                {
                    var id = package.actions.Single(a => a.key == pose.action).id;
                    Assert.That(motion.RequestAction(id).Outcome, Is.EqualTo(AvatarActionRequestOutcome.Started));
                    var sink = 0f;
                    var gap = 0f;
                    var free = Vector2.zero;
                    for (int i = 0; i < 100; ++i)
                    {
                        Step();
                        Sample(out l, out r);
                        sink = Mathf.Min(sink, Mathf.Min(l.y, r.y));
                        gap = Mathf.Max(gap, Mathf.Min(l.y, r.y));
                        free = Vector2.Max(free, new Vector2(l.y, r.y));
                    }
                    Debug.Log($"GROUND pose {pose.action} sink={sink:F4} gap={gap:F4} swing={free:F4}");
                    Assert.That(sink, Is.GreaterThan(-.02f), $"{pose.action} penetration");
                    motion.CancelAction();
                    for (int i = 0; i < 12; ++i) Step();
                }

                foreach (var moving in new[] { false, true })
                {
                    motor.LeaveRoom(origin + Vector3.up * 4.5f);
                    var input = new AvatarMoveCommand(moving ? Vector3.forward : Vector3.zero, false, false, false);
                    var key = moving ? "roll" : "land-high";
                    bool ended = false;
                    void Marker(string action, bool transition) => ended |= transition && action == key;
                    motion.MovementMarker += Marker;
                    for (var i = 0; i < 200 && !ended; i++) Step(input);
                    motion.MovementMarker -= Marker;
                    if (!moving || Resources.Load<AnimationClip>("MovementTest/Roll") != null)
                        Assert.That(ended, Is.True, key);
                    Step(input);
                    Assert.That(motor.Grounded, Is.True);
                    motion.CancelAction();
                }
                motor.LeaveRoom(origin);
                Step();
                var sprint = new AvatarMoveCommand(Vector3.forward, true, false, false);
                Step(sprint);
                Assert.That(motion.Ground.Profile, Is.EqualTo("Girl"));
                Assert.That(motion.AnimatorMovement, Is.EqualTo("sprint-start"));
                Assert.That(motion.Gait, Is.Null, "SprintBS owns the body before the loop");
                Step(new AvatarMoveCommand(Vector3.forward, false, false, true));
                Assert.That(motion.MovementTransition, Is.EqualTo("jump-sprint"));
                Assert.That(motion.AnimatorMovement, Is.EqualTo("jump-sprint"));
                for (var i = 0; i < 60; i++) Step(new AvatarMoveCommand(Vector3.zero, false, false, false));
                Assert.That(motor.Grounded, Is.True);
                Assert.That(motion.Gait, Is.Null, "A cancelled launch cannot resume after landing");
                foreach (var fps in new[] { 30, 60, 120 })
                {
                    dt = 1f / fps;
                    motor.LeaveRoom(origin);
                    Step();
                    var released = new AvatarMoveCommand(Vector3.zero, false, false, false);
                    Step(new AvatarMoveCommand(Vector3.zero, true, false, false));
                    Assert.That(motion.MovementTransition, Is.EqualTo("sprint-start"));
                    for (var j = 1; j < fps; j++)
                    {
                        Step(released);
                        if ((j + 1) * dt <= .14f)
                            Assert.That(model.transform.position.z - origin.z, Is.EqualTo(0f).Within(.01f),
                                "Sprint anticipation must precede acceleration");
                    }
                    var dash = model.transform.position.z - origin.z;
                    Assert.That(dash, Is.InRange(3.5f, 6.2f), "Tap Shift and release without WASD");
                    Assert.That(motion.Gait, Is.Null);
                    Step(new AvatarMoveCommand(Vector3.zero, false, false, true));
                    float rise = 0f;
                    bool fell = false, landed = false;
                    for (var j = 1; j < fps; j++)
                    {
                        Step(released);
                        fell |= !motor.Grounded && motion.MovementTransition == "fall-loop";
                        landed |= motor.Grounded && motion.MovementTransition == "land-low";
                        rise = Mathf.Max(rise, model.transform.position.y - origin.y);
                    }
                    Debug.Log($"CONTROL {fps} fps dash={dash:F3} jump={rise:F3}");
                    Assert.That(rise, Is.InRange(.65f, 1.1f));
                    Assert.That(motor.Grounded, Is.True);
                    Assert.That(fell, Is.False, "A level jump keeps its own descent");
                    Assert.That(landed, Is.True);
                    motion.CancelAction();
                    motor.LeaveRoom(origin);
                    foreach (var gait in package.body.gaits.Prepend(package.body.walk))
                    {
                        var action = package.actions.Single(a => a.key == gait.action);
                        Assert.That(motion.RequestAction(action.id).Outcome, Is.EqualTo(AvatarActionRequestOutcome.Started));
                        var start = model.transform.position;
                        var samples = Mathf.CeilToInt(3f * motion.GaitDuration / dt);
                        var ls = new Metrics();
                        var rs = new Metrics();
                        float startSink = 0f, endSink = 0f;
                        for (int i = 0; i < samples; i++)
                        {
                            Step();
                            Sample(out l, out r);
                            if (i * dt < .3f)
                            {
                                startSink = Mathf.Min(startSink, Mathf.Min(l.y, r.y));
                                continue;
                            }
                            ls.Measure(l.y);
                            rs.Measure(r.y);
                        }
                        var distance = Vector3.Distance(start, model.transform.position);
                        Debug.Log($"GROUND {fps} fps {action.key} travel={distance:F4} left {ls}, right {rs}");
                        Assert.That(distance, Is.EqualTo(samples * dt * gait.metersPerSecond).Within(.01f));
                        Assert.That(Mathf.Abs(Mathf.DeltaAngle(motion.GaitPhase * 360f, samples * dt / motion.GaitDuration * 360f)),
                            Is.LessThan(.25f), "Gait must play at the authored frame rate");
                        ls.Verify($"{action.key}, {fps} fps, left");
                        rs.Verify($"{action.key}, {fps} fps, right");
                        Assert.That(motion.FinishAction(action.id), Is.True);
                        for (int i = 0; i * dt < .4f; i++)
                        {
                            Step();
                            Sample(out l, out r);
                            endSink = Mathf.Min(endSink, Mathf.Min(l.y, r.y));
                        }
                        Debug.Log($"GROUND blend {fps} fps {action.key} startSink={startSink:F4} endSink={endSink:F4}");
                        Assert.That(startSink, Is.GreaterThan(-.02f), $"{action.key}, {fps} fps start penetration");
                        Assert.That(endSink, Is.GreaterThan(-.02f), $"{action.key}, {fps} fps stop penetration");
                    }
                }

                dt = 1f / 60f;
                motor.LeaveRoom(origin);
                var maxStep = 0f;
                var turnSink = 0f;
                Step();
                Sample(out l, out r);
                var oldLeft = shoe.transform.TransformPoint(vertices[leftBall]);
                var oldRight = shoe.transform.TransformPoint(vertices[rightBall]);
                for (var i = 1; i <= 90; ++i)
                {
                    model.transform.rotation = Quaternion.Euler(0, i * 4f, 0);
                    Step();
                    Sample(out l, out r);
                    turnSink = Mathf.Min(turnSink, Mathf.Min(l.y, r.y));
                    var newLeft = shoe.transform.TransformPoint(vertices[leftBall]);
                    var newRight = shoe.transform.TransformPoint(vertices[rightBall]);
                    maxStep = Mathf.Max(maxStep, Mathf.Max((newLeft - oldLeft).magnitude, (newRight - oldRight).magnitude));
                    oldLeft = newLeft;
                    oldRight = newRight;
                }
                Debug.Log($"GROUND turn jump {maxStep:F4} sink={turnSink:F4}");
                Assert.That(maxStep, Is.LessThan(.04f), "Turn should not snap foot");
                Assert.That(turnSink, Is.GreaterThan(-.02f), "Turn penetration");
                model.transform.rotation = Quaternion.identity;
                motor.LeaveRoom(origin);
                var lower = new GameObject("Lower tile");
                lower.transform.SetParent(ground.transform);
                lower.transform.localPosition = new Vector3(1.01f, -.04f, 0f);
                lower.AddComponent<BoxCollider>().size = new Vector3(2f,.1f,4f);
                floor.center = new Vector3(-.99f, 0, 0);
                floor.size = new Vector3(2f,.1f,4f);
                Physics.SyncTransforms();
                for (int i=0; i<60; i++) Step();
                Sample(out l, out r);
                Assert.That(l.y, Is.EqualTo(0f).Within(.02f), "Left foot on upper tile");
                Assert.That(r.y, Is.EqualTo(-.04f).Within(.02f), "Right foot on lower tile");
                Assert.That(Vector3.Distance(model.transform.position, origin),
                    Is.LessThanOrEqualTo(.005f), "Remain on upper tile");

                motor.LeaveRoom(origin);
                lower.SetActive(false);
                floor.size = new Vector3(4f,.1f,4f);
                floor.center = Vector3.zero;
                ground.transform.rotation = Quaternion.AngleAxis(-12f, Vector3.right);
                var surface = new Vector3(4f,0,0);
                ground.transform.position = surface - ground.transform.up * .05f;
                Physics.SyncTransforms();
                for (int i=0; i<60; i++) Step();
                var normal = ground.transform.up;
                Sample(out l, out r, normal);
                Assert.That(Vector3.Dot(l - surface, normal), Is.EqualTo(0f).Within(.02f), "Left foot on slope");
                Assert.That(Vector3.Dot(r - surface, normal), Is.EqualTo(0f).Within(.02f), "Right foot on slope");
                var startPosition = model.transform.position;
                var carry = new Vector3(.05f,.02f,.025f);
                ground.transform.position += carry;
                Physics.SyncTransforms();
                Step();
                Assert.That((model.transform.position - startPosition - carry).magnitude, Is.LessThan(.008f));

                var jump = package.actions.Single(a => a.key == "jump");
                Assert.That(motion.RequestAction(jump.id).Outcome, Is.EqualTo(AvatarActionRequestOutcome.Started));
                var ankle = motion.ControlBone(HumanBodyBones.LeftFoot);
                var hips = motion.ControlBone(HumanBodyBones.Hips);
                for (int i=0; i<60; i++)
                {
                    Simulate(default);
                    motion.Tick(dt);
                    var before = ankle.position;
                    var pelvis = hips.position;
                    motor.ApplyGrounding(dt);
                    Assert.That(ankle.position, Is.EqualTo(before), "Jump is authored without foot locks");
                    Assert.That(hips.position, Is.EqualTo(pelvis));
                }

                motion.CancelAction();
                motor.LeaveRoom(origin);
                ground.transform.SetPositionAndRotation(new Vector3(4f, -.05f, 0), Quaternion.identity);
                Physics.SyncTransforms();
                Step();
                var forward = new AvatarMoveCommand(Vector3.forward, false, false, false);
                // Scripted requests carry their loop phase independently of the manual ground clock.
                motion.RequestAction(motion.BodyProfile.RunActionId);
                for (int i = 0; i < 12; i++) Step();
                var runPhase = motion.GaitPhase;
                Assert.That(runPhase, Is.GreaterThan(.01f));
                motion.RequestAction(motion.BodyProfile.WalkActionId);
                Assert.That(motion.GaitPhase, Is.EqualTo(runPhase).Within(.0001f), "Run to walk keeps contact phase");
                var walkSeconds = motion.GaitDuration;
                Step(new AvatarMoveCommand(Vector3.forward, false, true, false));
                Assert.That(motion.Ground.Key, Is.EqualTo("walk"));
                Assert.That(motion.Ground.Phase, Is.EqualTo(Mathf.Repeat(runPhase + dt / walkSeconds, 1f)).Within(.001f));
                Step(forward);
                Assert.That(motion.MovementTransition, Is.EqualTo("run-start"), "WalkToRun plays RunBS");
                Step(new AvatarMoveCommand(Vector3.left + Vector3.back, false, false, false));
                Assert.That(motion.MovementTransition, Is.EqualTo("run-start"), "Reversing must not replace the running pose with a standing turn");
                Step(new AvatarMoveCommand(Vector3.zero, false, false, false));
                Assert.That(motion.MovementTransition, Does.StartWith("run-stop-"));
                for (var i = 0; i < 180 && motion.MovementTransition != null; i++) Step();
                Assert.That(motion.MovementTransition, Is.Null);

                Step(new AvatarMoveCommand(Vector3.zero, false, false, true));
                for (var i = 0; i < 30; i++) Step(new AvatarMoveCommand(Vector3.zero, false, false, false));
                Assert.That(motion.AnimatorMovement, Is.EqualTo("jump"), "A level jump keeps its own descent");
                ground.transform.position += Vector3.down * 4;
                Physics.SyncTransforms();
                for (var i = 0; i < 60 && motion.MovementTransition != "fall-loop"; i++)
                    Step(new AvatarMoveCommand(Vector3.zero, false, false, false));
                Assert.That(motion.MovementTransition, Is.EqualTo("fall-loop"));
                for (var i = 0; i < 60; i++) Step();
                Assert.That(motion.MovementTransition, Is.Null, "Disabling control while falling releases the loop");
            }
            finally
            {
                Physics.simulationMode = mode;
                motion?.Dispose();
                Object.Destroy(ground);
                Object.Destroy(baked);
                Object.Destroy(model.gameObject);
            }
        }

        private sealed class Metrics
        {
            private float _low = float.PositiveInfinity, _high = float.NegativeInfinity;
            internal void Measure(float height)
            {
                _low = Mathf.Min(_low, height);
                _high = Mathf.Max(_high, height);
            }

            public override string ToString() => $"low={_low:F3} high={_high:F3}";
            internal void Verify(string context)
            {
                Assert.That(_low, Is.InRange(-.02f, .02f), context + " foot must reach ground");
                Assert.That(_high - _low, Is.GreaterThan(.004f), context + " swing must still lift");
            }
        }
    }
}
