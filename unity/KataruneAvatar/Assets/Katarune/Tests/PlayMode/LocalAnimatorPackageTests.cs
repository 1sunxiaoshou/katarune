using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Tests
{
    public sealed class LocalAnimatorPackageTests
    {
        private static IEnumerable<string> Packages()
        {
            var folder = System.Environment.GetEnvironmentVariable("KATARUNE_PHASE_WORK");
            if (string.IsNullOrEmpty(folder)) return new string[] { null };
            return Directory.GetDirectories(folder).Where(d => File.Exists(Path.Combine(d, "runtime.json")))
                .Select(d => Path.GetFileName(d)).OrderBy(id => id).ToArray();
        }

        [UnityTest]
        public IEnumerator GroundAndLanding([ValueSource(nameof(Packages))] string id)
        {
            if (id == null) Assert.Ignore("Set KATARUNE_PHASE_WORK to the prepared runtime package directory.");
            var path = Path.Combine(System.Environment.GetEnvironmentVariable("KATARUNE_PHASE_WORK"), id, "runtime.json");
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
                Assert.AreEqual(package.bodyType, rig.bodyType);
                Assert.Greater(rig.runStart.forward.length, 1);
                Assert.Greater(rig.sprintStart.forward.length, 1);
                Assert.That(motion.Body.standingRootY, Is.EqualTo(package.body.standingRootY));
                var motor = root.AddComponent<AvatarRoomMotor>();
                motor.enabled = false;
                motor.Configure(motion, default);
                motor.PracticeProfile.movementGraceSeconds = 0f;
                floor.AddComponent<BoxCollider>().size = new Vector3(8, .1f, 800f);
                floor.transform.position = new Vector3(40, -.05f, 0);
                root.transform.position = new Vector3(40, motor.StandingRootY, 0);
                Physics.SyncTransforms();
                Physics.simulationMode = SimulationMode.Script;
                const float dt = 1f / 60;
                var run = new AvatarMoveCommand(Vector3.forward, false, false, false);
                var stop = new AvatarMoveCommand(Vector3.zero, false, false, false);
                void Step(AvatarMoveCommand input)
                {
                    motor.Submit(input);
                    motor.StepPhysics(dt);
                    Physics.Simulate(dt);
                    motor.Present(dt);
                    motion.Tick(dt);
                    motor.ApplyGrounding(dt);
                    Assert.That(float.IsFinite(root.transform.position.sqrMagnitude), Is.True);
                }
                var walk = new AvatarMoveCommand(Vector3.forward, false, true, false);
                var sprint = new AvatarMoveCommand(Vector3.forward, true, false, false);
                void Reach(AvatarMoveCommand cmd, string target, int limit = 320)
                {
                    var last = "";
                    for (int i = 0; i < limit; i++)
                    {
                        Step(cmd);
                        var key = motion.AnimatorMovement;
                        last = key;
                        if (key == target) return;
                    }
                    Assert.Fail($"{id} expected {target} got {last} {motor.PracticeState}");
                }
                Reach(run, "run-start");
                for (int frame = 0; frame < 5; frame++)
                {
                    Step(run);
                    var current = motion.MovementWeights(0);
                    var incoming = motion.MovementWeights(1);
                    Assert.That(current.body + incoming.body, Is.EqualTo(1f).Within(.001f));
                    Assert.That(current.auxiliary, Is.EqualTo(current.body).Within(.001f));
                    Assert.That(incoming.auxiliary, Is.EqualTo(incoming.body).Within(.001f));
                }
                // Cancelling a one-way clip must not wait for the destination loop.
                Step(stop);
                Assert.AreEqual("RunToIdle", motor.PracticeState, id);
                Assert.AreEqual("run-stop-left", motion.AnimatorMovement, id);
                Reach(run, "run-start");
                Step(walk);
                Assert.AreEqual("Walk", motor.PracticeState, id);
                Assert.AreEqual("walk", motion.AnimatorMovement, id);
                Reach(run, "run");
                var foot = motion.ControlBone(HumanBodyBones.LeftFoot);
                var start = root.transform.InverseTransformPoint(foot.position);
                var aux = rig.paths.Select(p => rig.skeleton.Find(p)).Where(b => b != null).ToArray();
                var before = aux.Select(b => b.localRotation).ToArray();
                for (int i = 0; i < 18; i++) Step(run);
                Assert.That(Vector3.Distance(start, root.transform.InverseTransformPoint(foot.position)), Is.GreaterThan(.01f));
                Assert.That(aux.Where((b, i) => Quaternion.Angle(before[i], b.localRotation) > .1f).Count(), Is.GreaterThan(0));
                Reach(walk, "run-to-walk");
                Step(run);
                Assert.AreEqual("Run", motor.PracticeState, id);
                Assert.AreEqual("run", motion.AnimatorMovement, id);
                Reach(walk, "run-to-walk");
                Reach(walk, "walk");
                Reach(run, "run-start");
                Reach(run, "run");
                Step(sprint);
                // A single press survives release while buffered to the half-stride gate, then commits physics and animation together.
                Reach(run, "sprint-start");
                Assert.AreEqual("SprintBS", motor.PracticeState, id);
                Reach(run, "sprint-to-run");
                Reach(run, "run");
                Reach(stop, "run-stop-left");
                Reach(stop, "idle");
                Reach(walk, "walk");
                Reach(stop, "walk-stop-left");
                Reach(stop, "idle", 520);
                Reach(sprint, "sprint-start");
                Reach(sprint, "sprint");
                Reach(stop, "sprint-stop-left");
                Reach(stop, "idle");
                Assert.That(root.transform.position.z, Is.GreaterThan(.1f));
                Reach(run, "run");
                Step(new AvatarMoveCommand(Vector3.forward, false, false, true));
                Assert.That(motor.Grounded, Is.False);
                Reach(run, "land-run");
                Assert.IsTrue(motor.Grounded);
                Step(walk);
                Assert.AreEqual("Walk", motor.PracticeState, id);
                Reach(walk, "walk");
                Reach(run, "run-start");
                Step(new AvatarMoveCommand(Vector3.forward, false, false, true));
                Assert.AreEqual("JumpForRun", motor.PracticeState, id);
                Assert.IsFalse(motion.Ground.Active);
                Reach(stop, "land-low");
                Step(run);
                Assert.AreEqual("Run", motor.PracticeState, id);
                Reach(run, "run");
                Assert.That(motor.Grounded, Is.True);
                var hips = motion.ControlBone(HumanBodyBones.Hips);
                Vector3 Hip() => root.transform.InverseTransformPoint(hips.position);
                // 1. Rapid W tapping (3 frames hold / 3 frames release x 40 cycles).
                for (var cycle = 0; cycle < 40; ++cycle)
                {
                    for (var f = 0; f < 6; ++f)
                    {
                        Step(f < 3 ? run : stop);
                        var h = Hip();
                        Assert.That(h.y, Is.GreaterThan(.2f), $"{id} rapid W hip sank: {h}");
                        Assert.That(Mathf.Abs(h.z), Is.LessThan(.6f), $"{id} rapid W hip shifted: {h}");
                    }
                }
                Reach(stop, "idle", 260);
                // 2. Rapid Shift tapping while running + immediate re-press after releasing Sprint.
                Reach(run, "run");
                for (var j = 0; j < 400; ++j)
                {
                    Step(j % 12 == 0 ? sprint : j % 110 < 65 ? sprint : run);
                    var h = Hip();
                    Assert.That(h.y, Is.GreaterThan(.2f), $"{id} rapid Shift hip sank at frame {j}: {h} ({motion.AnimatorMovement})");
                    Assert.That(Mathf.Abs(h.z), Is.LessThan(.6f), $"{id} rapid Shift hip shifted at frame {j}: {h} ({motion.AnimatorMovement})");
                }
                // Release Shift 1 frame before releasing W while sprinting: must enter sprint-stop-left, never stall in sprint loop.
                Reach(sprint, "sprint");
                Step(run);
                Reach(stop, "sprint-stop-left", 25);
                Reach(stop, "idle", 320);
                // Tap Shift+W from Standby and release immediately: SprintBS -> SprintToIdle must use authored BrakeCurve.
                Step(sprint);
                Assert.AreEqual("SprintBS", motor.PracticeState, $"{id} tap Shift+W enters SprintBS");
                var sawSprintBsBrake = false;
                for (var j = 0; j < 120; ++j)
                {
                    Step(stop);
                    if (motor.PracticeState == "SprintToIdle")
                    {
                        if (motor.BrakeSpeed > .5f) sawSprintBsBrake = true;
                        break;
                    }
                }
                Assert.IsTrue(sawSprintBsBrake, $"{id} SprintBS -> SprintToIdle must engage authored BrakeCurve");
                Reach(stop, "idle", 320);
                // Release from Sprint and immediately re-press Shift: must enter a fresh SprintBS, not snap back to Sprint.
                Reach(sprint, "sprint");
                Step(run);
                Step(sprint);
                Assert.AreEqual("SprintBS", motor.PracticeState, $"{id} re-dash right after sprint release");
                Assert.AreEqual("sprint-start", motion.AnimatorMovement, $"{id} re-dash clip");
                foreach (var cmd in new[] { run, stop })
                {
                    motor.PausePhysics();
                    motion.CancelAction();
                    motor.PreparePractice(new Vector3(40, 6, 0));
                    Physics.SyncTransforms();
                    for (int j = 0; j < 180; j++)
                        Step(j < 120 ? cmd : run);
                    Assert.AreEqual("Run", motor.PracticeState, $"{id} failed to regain control after high fall");
                    Assert.That(motor.Grounded, Is.True);
                    Reach(stop, "idle", 260);
                }
                // 3. Run -> SprintBS -> jump off 4.5m ledge -> release W -> land in FallOnGround: must never leak BodyActionKey=="run".
                motor.PausePhysics();
                motion.CancelAction();
                var ledge = new GameObject("Ledge");
                ledge.AddComponent<BoxCollider>().size = new Vector3(8, 4.5f, 40);
                ledge.transform.position = new Vector3(40, 2.25f, 0);
                motor.PreparePractice(new Vector3(40, 4.5f, -18f));
                Physics.SyncTransforms();
                try
                {
                    Reach(run, "run");
                    Step(sprint);
                    Reach(sprint, "sprint-start");
                    Step(new AvatarMoveCommand(Vector3.forward, false, false, true));
                    // Clear the 4.5m ledge after takeoff so the jump drops cleanly onto the floor.
                    ledge.SetActive(false);
                    Physics.SyncTransforms();
                    var sawHardLanding = false;
                    var trace = new System.Collections.Generic.List<string>();
                    for (int j = 0; j < 220; j++)
                    {
                        Step(j < 130 ? stop : run);
                        var tag = $"{motor.PracticeState}:{motion.AnimatorMovement}:{root.transform.position.y:F2}";
                        if (trace.Count == 0 || trace[^1] != tag) trace.Add(tag);
                        if (motor.PracticeState == "FallOnGround")
                        {
                            sawHardLanding = true;
                            Assert.IsNull(motion.BodyActionKey, $"{id} leaked gait {motion.BodyActionKey} during FallOnGround");
                            Assert.AreEqual("land-high", motion.AnimatorMovement, $"{id} must play land-high during FallOnGround");
                        }
                    }
                    Assert.IsTrue(sawHardLanding, $"{id} expected FallOnGround from 4.5m ledge; trace={string.Join(" -> ", trace)}");
                    Assert.AreEqual("Run", motor.PracticeState, $"{id} must regain Run after FallOnGround");
                }
                finally { Object.Destroy(ledge); }
                motor.PausePhysics();
            }
            finally
            {
                Physics.simulationMode = mode;
                Object.Destroy(root);
                Object.Destroy(floor);
                pack.Unload(false);
            }
        }
    }
}
