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
        [UnityTest]
        public IEnumerator StandingJumpKeepsRearRibbonOutsideSkirtAndHemAboveFloor()
        {
            var dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.test-dist/native-characters"));
            var file = Path.Combine(dir, "marionette.json");
            if (!File.Exists(file)) Assert.Ignore("Local native fixtures not prepared");
            using var facade = AvatarRuntimePlayModeTests.CreateLocalRuntime("Rear skirt test", out var host);
            var rig = host.GetComponent<AvatarSceneRig>();
            var previous = Time.captureFramerate;
            var mesh = new Mesh();
            try
            {
                var package = JsonUtility.FromJson<AvatarCharacterPackage>(File.ReadAllText(file));
                package.model = Path.Combine(dir, package.model);
                foreach (var action in package.actions) action.playback.motion = Path.Combine(dir, action.playback.motion);
                var load = facade.LoadPackageAsync(package);
                while (!load.IsCompleted) yield return null;
                var result = load.GetAwaiter().GetResult();
                Assert.That(result.Outcome, Is.EqualTo(AvatarLoadOutcome.Loaded), result.Error);
                Time.captureFramerate = 60;
                rig.SetBackground("movement-range");
                rig.SetPresentationMode(true, "center");
                rig.SetImmersiveControlEnabled(true);
                var model = rig.CaptureFraming().ShowcaseAvatar;
                var motor = model.GetComponent<AvatarRoomMotor>();
                var body = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == "Body");
                var bones = model.GetComponentsInChildren<Transform>();
                var ribbon = bones.Single(t => t.name == "Bone_SkirtF03_L");
                var skirt = bones.Single(t => t.name == "Bone_SkirtC03_L");
                for (var frame = 0; frame < 70; frame++) yield return null;
                var origin = model.position;
                var floor = origin.y - motor.StandingRootY;
                var vertices = new System.Collections.Generic.List<Vector3>();
                var airborne = false;
                rig.ApplyRemoteMoveInput(@"{""jumpSeq"":1}");
                for (var frame = 0; frame < 110; frame++)
                {
                    yield return null;
                    airborne |= !motor.Grounded;
                    Assert.That(Vector3.Dot(skirt.position - ribbon.position, model.forward), Is.Positive,
                        "Rear ribbon hidden by the inner skirt at frame " + frame);
                    if (!airborne || !motor.Grounded) continue;
                    body.BakeMesh(mesh);
                    mesh.GetVertices(vertices);
                    var lowest = float.PositiveInfinity;
                    var matrix = body.transform.localToWorldMatrix;
                    foreach (var v in vertices) lowest = Mathf.Min(lowest, matrix.MultiplyPoint3x4(v).y);
                    Assert.That(lowest, Is.GreaterThanOrEqualTo(floor - .01f), "Landing frame " + frame);
                }
                Assert.That(airborne && motor.Grounded, Is.True);
                Assert.That(Vector3.ProjectOnPlane(model.position - origin, Vector3.up).magnitude, Is.LessThan(.05f));
            }
            finally
            {
                Time.captureFramerate = previous;
                Object.Destroy(mesh);
                Object.Destroy(host);
            }
        }

        [UnityTest]
        public IEnumerator NativePrefabsShareMovementAndCanSwitchBackToVrm()
        {
            var dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.test-dist/native-characters"));
            if (!File.Exists(Path.Combine(dir,"marionette.json"))) Assert.Ignore("Local native fixtures not prepared");
            using var facade = AvatarRuntimePlayModeTests.CreateLocalRuntime("Prefab test", out var host);
            var rig = host.GetComponent<AvatarSceneRig>();
            try
            {
                foreach (var id in new[] { "marionette", "columbina", "klee", "klee" })
                {
                    var package = JsonUtility.FromJson<AvatarCharacterPackage>(File.ReadAllText(Path.Combine(dir,id+".json")));
                    package.model = Path.Combine(dir, package.model);
                    foreach (var action in package.actions) action.playback.motion = Path.Combine(dir, action.playback.motion);
                    var load = facade.LoadPackageAsync(package);
                    while (!load.IsCompleted) yield return null;
                    var result = load.GetAwaiter().GetResult();
                    Assert.That(result.Outcome, Is.EqualTo(AvatarLoadOutcome.Loaded), result.Error);
                    rig.SetBackground("movement-range");
                    rig.SetPresentationMode(true,"center");
                    rig.SetImmersiveControlEnabled(true);
                    var model = rig.CaptureFraming().ShowcaseAvatar;
                    var human = model.GetComponent<UniHumanoid.Humanoid>();
                    Assert.That(human, Is.Not.Null);
                    var renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>();
                    Assert.That(renderers.Length, Is.GreaterThan(1));
                    Assert.That(renderers.All(r => r.sharedMaterials.All(m => m.shader.name == "URPGenshinToon" && m.shader.isSupported)), Is.True);
                    var materials = renderers.SelectMany(r => r.sharedMaterials).Distinct().ToArray();
                    var face = materials.Single(m => m.name == "Face");
                    Assert.That(face.IsKeywordEnabled("_IS_FACE"), Is.True);
                    Assert.That(face.GetFloat("_UseCustomMaterialType"), Is.EqualTo(1f));
                    foreach (var material in materials.Where(m => m.IsKeywordEnabled("_NORMAL_MAP")))
                    {
                        var normal = material.GetTexture("_NormalMap");
                        Assert.That(normal, Is.Not.Null, material.name);
                        Assert.That(normal.name, Is.EqualTo(material.GetTexture("_BaseMap").name.Replace("_Diffuse", "_Normalmap")));
                        Assert.That(normal.isDataSRGB, Is.False);
                    }
                    if (id != "klee") Assert.That(materials.Any(m => m.IsKeywordEnabled("_NORMAL_MAP")), Is.True);
                    yield return null;
                    if (id == "marionette")
                    {
                        var pupil = renderers.Single(r => r.name == "Pupil").sharedMaterial;
                        Assert.That(pupil.IsKeywordEnabled("_LAYERED_PUPIL"), Is.True);
                        foreach (var slot in new[] { "_BaseMap", "_PupilGear", "_PupilCore", "_PupilReflection", "_PupilRamp", "_EyeHighlight", "_PupilMatcap", "_PupilPackedRamp" })
                            Assert.That(pupil.GetTexture(slot), Is.Not.Null, slot);
                    }
                    var camera = rig.GetComponent<Camera>();
                    var driver = model.GetComponent<PrefabPoseDriver>();
                    Assert.That(rig.KazeActive || camera.allowHDR, Is.False);
                    rig.KazeRequested = true;
                    yield return null;
                    Assert.That(rig.KazeActive && driver.KazeBaseline, Is.True);
                    Assert.That(materials.Where(m => m.IsKeywordEnabled("_SPECULAR") &&
                        !m.IsKeywordEnabled("_ALPHATEST_ON")).All(m => m.GetFloat("_UseSmoothNormal") == 1f), Is.True);
                    Assert.That(face.GetFloat("_KazeEmission"), Is.Zero);
                    Assert.That(materials.Any(m => Mathf.Approximately(m.GetFloat("_KazeEmission"), .2f)), Is.True);
                    rig.LiveOutputActive = true;
                    yield return null;
                    Assert.That(camera.allowHDR || driver.KazeBaseline, Is.False);
                    rig.LiveOutputActive = false;
                    yield return null;
                    Assert.That(rig.KazeActive, Is.True);
                    rig.KazeRequested = false;
                    yield return null;
                    Assert.That(camera.allowHDR || driver.KazeBaseline, Is.False);
                    var springs = model.GetComponent<PrefabSpringProfile>();
                    Assert.That(springs, Is.Not.Null);
                    CollectionAssert.IsSubsetOf(new[] { "roll", "walk-rise", "walk-descent", "run-rise", "run-descent",
                        "walk-uphill", "walk-downhill", "run-uphill", "run-downhill" }, package.actions.Select(a => a.key));
                    if (springs.sourceRoots > 0)
                    {
                        Assert.That(springs.sourceRoots, Is.EqualTo(id switch { "marionette" => 14, "columbina" => 19, _ => 9 }));
                        Assert.That(springs.chains.Count(c => c.responses?.Any(r => r.stiffness > 0) == true),
                            Is.GreaterThanOrEqualTo(springs.sourceRoots));
                        if (id == "columbina") Assert.That(springs.chains.Any(c => c.blendIn > 0 && c.blendOut > 0), Is.True);
                    }
                    var joints = springs.chains.SelectMany(c => c.joints.SkipLast(1)
                        .Select(j => (bone: j, c.kind, initial: j.localRotation))).ToArray();
                    Assert.That(joints.Select(j => j.bone).Distinct().Count(), Is.EqualTo(joints.Length));
                    Assert.That(springs.volumes.Any(v => v.bone == human.LeftUpperLeg), Is.True);
                    Assert.That(springs.volumes.Any(v => v.bone == human.RightUpperLeg), Is.True);
                    // This weighted bone used to stay at bind height while the
                    // Humanoid pelvis moved underneath it during gait and IK.
                    var hipSkin = renderers.SelectMany(r => r.bones)
                        .First(b => b && b.name == "+PelvisTwist CF A01");
                    var hair = 0f;
                    var skirt = 0f;
                    var pose = human.LeftUpperLeg.localRotation;
                    var origin = model.position;
                    rig.ApplyRemoteMoveInput(@"{""x"":0,""z"":1}");
                    var maxTurn = 0f;
                    for (float t = 0; t < .55f; t += Time.deltaTime)
                    {
                        yield return null;
                        Assert.That(Vector3.Distance(hipSkin.position, human.Hips.position), Is.LessThan(.001f),
                            id + " hip skin detached from the animated pelvis");
                        maxTurn = Mathf.Max(maxTurn, Quaternion.Angle(pose, human.LeftUpperLeg.localRotation));
                        foreach (var joint in joints)
                        {
                            var angle = Quaternion.Angle(joint.initial, joint.bone.localRotation);
                            if (!float.IsFinite(angle)) Assert.Fail(joint.bone.name + " has invalid rotation");
                            if (joint.kind == PrefabSpringProfile.Kind.Hair) hair = Mathf.Max(hair, angle);
                            if (joint.kind == PrefabSpringProfile.Kind.Skirt) skirt = Mathf.Max(skirt, angle);
                        }
                    }
                    Debug.Log($"Moving {id}: hair {hair:F1}°, skirt {skirt:F1}°");
                    Assert.That(hair, Is.InRange(.2f, 45f), id + " hair");
                    Assert.That(skirt, Is.InRange(.2f, 65f), id + " skirt");
                    Assert.That(maxTurn, Is.GreaterThan(5f), id + " must animate the original thigh");
                    Assert.That(Vector3.Distance(model.position,origin), Is.GreaterThan(.2f));
                    // Sample in one frame, without moving the controller. Imported root
                    // travel must not carry the rendered body out of the capsule.
                    var motor = model.GetComponent<AvatarRoomMotor>();
                    var motion = motor.Motion;
                    var hips = motion.ControlBone(HumanBodyBones.Hips);
                    var maxOffset = 0f;
                    void Sample()
                    {
                        motion.Tick(1f / 60f);
                        var p = model.InverseTransformPoint(hips.position);
                        maxOffset = Mathf.Max(maxOffset, new Vector2(p.x, p.z).magnitude);
                        Assert.That(p.y, Is.InRange(-.1f, 1.8f), id + " vertical root travel");
                    }
                    motion.PlayMovementTransition(null);
                    foreach (var key in new[] { "walk", "run" })
                    {
                        motion.RequestAction(package.actions.Single(a => a.key == key).id);
                        foreach (var grade in new[] { .25f, -.25f, 1.6f, -1.6f })
                        {
                            motion.GroundGrade = grade;
                            for (int frame = 0; frame < 90; frame++) Sample();
                            Assert.That(motion.HasInclinePose, Is.True, id + " " + key);
                        }
                    }
                    motion.CancelAction();
                    var mode = Physics.simulationMode;
                    var ledge = new GameObject("Run off platform");
                    try
                    {
                        Physics.simulationMode = SimulationMode.Script;
                        const float dt = 1f / 60f;
                        var preset = PrefabLocomotion.For(id == "klee" ? PrefabLocomotion.Form.Loli : PrefabLocomotion.Form.Girl);
                        Assert.That(model.GetComponent<PrefabLocomotion>().form,
                            Is.EqualTo(id == "klee" ? PrefabLocomotion.Form.Loli : PrefabLocomotion.Form.Girl));
                        void Drive(Vector3 heading, bool shift, bool jump = false, bool slow = false)
                        {
                            motor.Submit(new AvatarMoveCommand(heading, shift, slow, jump));
                            motor.StepPhysics(dt);
                            Physics.Simulate(dt);
                            motor.Present(dt);
                            Sample();
                        }
                        motor.LeaveRoom(origin);
                        model.rotation = Quaternion.identity;
                        Drive(Vector3.forward, false);
                        Drive(Vector3.back, false);
                        Assert.That(motion.Gait?.action, Is.EqualTo("run"));
                        Assert.That(motion.MovementTransition, Is.Not.EqualTo("turn-right").And.Not.EqualTo("turn-left"));

                        // Grounding corrects height and tilt without pinning the ankle in XZ.
                        motor.LeaveRoom(origin);
                        model.rotation = Quaternion.identity;
                        // Project the sampled rotations using the character's actual limb lengths.
                        var thigh = motion.ControlBone(HumanBodyBones.LeftUpperLeg);
                        var shin = motion.ControlBone(HumanBodyBones.LeftLowerLeg);
                        var kneeOffset = motion.RestOffset(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg);
                        var ankleOffset = motion.RestOffset(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
                        int contacts = 0;
                        for (int i = 0; i < 90; i++)
                        {
                            Drive(Quaternion.Euler(0, i * 2f, 0) * Vector3.forward, false);
                            var raw = thigh.TransformPoint(kneeOffset) + shin.TransformVector(ankleOffset);
                            motor.ApplyGrounding(dt);
                            var target = motor.PracticeFeet.LeftTarget;
                            if (!target) continue;
                            contacts++;
                            Assert.That(Vector3.ProjectOnPlane(target.position - raw, Vector3.up).magnitude,
                                Is.LessThan(.001f), id + " grounding must preserve the animated horizontal position");
                        }
                        Assert.That(contacts, Is.GreaterThan(0));
                        // Constant 120 degrees/s input must turn the rendered model even
                        // between two 50 Hz physics ticks, without rotating the capsule.
                        foreach (int fps in new[] { 60, 120 })
                        {
                            motor.LeaveRoom(origin);
                            model.rotation = Quaternion.identity;
                            Drive(Vector3.forward, false);
                            int clock = 0;
                            for (int i = 1; i <= fps / 2; i++)
                            {
                                var before = model.eulerAngles.y;
                                var direction = Quaternion.AngleAxis(i * 120f / fps, Vector3.up) * Vector3.forward;
                                motor.Submit(new AvatarMoveCommand(direction, false, false, false));
                                clock += 50;
                                if (clock >= fps)
                                {
                                    motor.StepPhysics(.02f);
                                    Physics.Simulate(.02f);
                                    clock -= fps;
                                }
                                motor.Present(1f / fps);
                                Assert.That(Mathf.DeltaAngle(before, model.eulerAngles.y),
                                    Is.EqualTo(120f / fps).Within(.01f), $"{id} at {fps} FPS, frame {i}");
                            }
                        }
                        foreach (var gait in new[] { "walk", "run" })
                        {
                            motor.LeaveRoom(origin);
                            model.rotation = Quaternion.identity;
                            for (int i = 0; i < 40; i++) Drive(Vector3.forward, false, slow:gait == "walk");
                            var release = model.position;
                            for (int i = 0; i < 8; i++) Drive(Vector3.zero, false);
                            Assert.That(motion.MovementTransition, Does.StartWith(gait + "-stop-"));
                            Assert.That(model.position.z, Is.GreaterThan(release.z + .04f));
                            Drive(Vector3.forward, false);
                            Assert.That(motion.Gait?.action, Is.EqualTo("run"), "Input interrupts the stop");
                            for (int i = 0; i < 12; i++) Drive(Vector3.forward, false, slow:true);
                            Assert.That(motion.MovementTransition, Is.EqualTo("run-to-walk"));
                            Assert.That(motor.BrakeSpeed, Is.GreaterThan(preset.Walk));
                            Drive(Vector3.zero, false);
                            Drive(Vector3.forward, true);
                            Assert.That(motion.MovementTransition, Is.EqualTo("sprint-start"), "Burst interrupts the stop");
                            motion.CancelAction();
                        }
                        foreach (var stop in new[] { true, false })
                        {
                            motor.LeaveRoom(origin);
                            model.rotation = Quaternion.identity;
                            Drive(Vector3.forward, true);
                            Assert.That(motion.MovementTransition, Is.EqualTo("sprint-start"));
                            var heading = stop ? Vector3.zero : Vector3.forward;
                            for (int frame = 1; frame < 18; frame++) Drive(heading, false);
                            var distance = model.position.z - origin.z;
                            Assert.That(distance, Is.EqualTo(preset.Distance(.3f)).Within(.02f), id);
                            Drive(heading, false);
                            if (stop)
                            {
                                Assert.That(motion.MovementTransition, Does.StartWith("sprint-stop-"));
                                Assert.That(motion.TransitionTime, Is.EqualTo(dt).Within(.002f), "Keep the full lead-in");
                                for (int i = 1; i < 18; i++) Drive(heading, false);
                                Assert.That(motion.TransitionTime, Is.EqualTo(.30f).Within(.002f));
                                var braking = model.position.z;
                                for (int i = 0; i < 6; i++) Drive(heading, false);
                                Assert.That(model.position.z, Is.GreaterThan(braking + .1f), "Still stepping after 300 ms");
                                for (int i = 24; i < 150; i++) Drive(heading, false);
                                Assert.That(motion.MovementTransition, Is.Null);
                                var end = model.position;
                                Drive(heading, false);
                                Assert.That(model.position.z, Is.EqualTo(end.z).Within(.001f));
                                Debug.Log($"Burst {id} 300ms={distance:F3} stopped={end.z-origin.z:F3}");
                            }
                            else
                            {
                                Assert.That(motion.Gait?.action, Is.EqualTo("run"));
                                Assert.That(motion.MovementTransition, Is.EqualTo("sprint-to-run"));
                            }
                            motion.CancelAction();
                        }
                        motor.LeaveRoom(origin);
                        model.rotation = Quaternion.identity;
                        for (int i = 0; i < 26; i++) Drive(Vector3.forward, true);
                        Assert.That(motion.Gait?.action, Is.EqualTo("sprint"));
                        Drive(Vector3.forward, true, true);
                        Assert.That(motion.CurrentActionId, Is.EqualTo(package.actions.Single(a => a.key == "jump-sprint").id));
                        for (int i = 0; i < 70 && !motor.Grounded; i++) Drive(Vector3.forward, true);
                        Assert.That(motion.MovementTransition, Is.EqualTo("land-sprint"));
                        Drive(Vector3.forward, true);
                        Assert.That(motion.Gait?.action, Is.EqualTo("sprint"));
                        Drive(Vector3.forward, false);
                        Assert.That(motion.Gait?.action, Is.EqualTo("run"));
                        motion.CancelAction();
                        // Reproduce a tap mid-run and a release from the sustained sprint.
                        foreach (int held in new[] { 1, 37 })
                        {
                            motor.LeaveRoom(origin);
                            model.rotation = Quaternion.identity;
                            for (int i = 0; i < 80; i++) Drive(Vector3.forward, false);
                            for (int i = 0; i < Mathf.Max(18, held); i++) Drive(Vector3.forward, i < held);
                            var legs = new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg,
                                HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg }.Select(motion.ControlBone).ToArray();
                            var last = legs.Select(b => b.localRotation).ToArray();
                            float entry = 0f, exit = 0f, stride = 0f;
                            for (int i = 0; i < 120; i++)
                            {
                                Drive(Vector3.forward, false);
                                Assert.That(motion.Gait?.action, Is.EqualTo("run"));
                                if (i == 0) Assert.That(motion.MovementTransition, Is.EqualTo("sprint-to-run"));
                                for (int j = 0; j < legs.Length; j++)
                                {
                                    var angle = Quaternion.Angle(last[j], legs[j].localRotation);
                                    last[j] = legs[j].localRotation;
                                    if (i < 12) entry = Mathf.Max(entry, angle);
                                    else if (i < 60) exit = Mathf.Max(exit, angle);
                                    else stride = Mathf.Max(stride, angle);
                                }
                            }
                            Assert.That(motion.MovementTransition, Is.Null, "Run cycle resumed");
                            Assert.That(exit, Is.LessThan(stride * 1.35f), "Late leg snap in SprintToRun");
                            Debug.Log($"HANDOFF {id} held={held} entry={entry:F2} exit={exit:F2} run={stride:F2}");
                            motion.CancelAction();
                        }
                        motor.LeaveRoom(origin);
                        model.rotation = Quaternion.identity;
                        for (int i = 0; i < 50; i++) Drive(Vector3.forward, true);
                        for (int i = 0; i < 18; i++) Drive(Vector3.zero, false);
                        Assert.That(motion.MovementTransition, Does.StartWith("sprint-stop-"));
                        Assert.That(motion.TransitionTime, Is.EqualTo(.30f).Within(.002f));
                        var coasting = model.position.z;
                        for (int i = 0; i < 84; i++) Drive(Vector3.zero, false);
                        Assert.That(model.position.z, Is.GreaterThan(coasting + .1f));
                        var stopped = model.position;
                        var feet = new[] { motion.ControlBone(HumanBodyBones.LeftFoot), motion.ControlBone(HumanBodyBones.RightFoot) };
                        var lastFeet = feet.Select(foot => foot.position).ToArray();
                        float maxSlide = 0f;
                        for (int i = 0; i < 15; i++)
                        {
                            Drive(Vector3.zero, false);
                            Assert.That(model.position.z, Is.EqualTo(stopped.z).Within(.001f));
                            for (int j = 0; j < feet.Length; j++)
                            {
                                var pos = feet[j].position;
                                if (pos.y - stopped.y <= motion.Grounding.ankleHeight + .03f)
                                    maxSlide = Mathf.Max(maxSlide, Mathf.Abs(pos.z - lastFeet[j].z));
                                lastFeet[j] = pos;
                            }
                        }
                        Debug.Log($"STOP {id} max near-floor foot travel/frame {maxSlide:F4}");
                        motion.CancelAction();
                        // The middle staircase has a 20 cm rise and an 80 cm tread.
                        foreach (var uphill in new[] { true, false })
                        {
                            var z = uphill ? 4f : 10f;
                            var direction = uphill ? Vector3.forward : Vector3.back;
                            motor.LeaveRoom(new Vector3(15f, motor.StandingRootY + (z - 2.2f) * .25f, z));
                            model.rotation = Quaternion.LookRotation(direction);
                            for (int frame = 0; frame < 72; frame++)
                            {
                                motor.Submit(new AvatarMoveCommand(direction, false, uphill, false));
                                motor.StepPhysics(dt);
                                Physics.Simulate(dt);
                                motor.Present(dt);
                                Sample();
                                if (frame < 24) continue;
                                Assert.That(motion.Gait?.action, Is.EqualTo(uphill ? "walk" : "run"));
                                Assert.That(motion.GroundGrade, Is.EqualTo(uphill ? .25f : -.25f).Within(.005f));
                                Assert.That(motion.InclineWeight, Is.EqualTo(uphill ? 1f :
                                    Mathf.Atan(.25f) * Mathf.Rad2Deg / 50f).Within(.01f), id);
                            }
                            // Change gaits without leaving the staircase. Both the outgoing
                            // and incoming stride must still follow the terrain during the fade.
                            for (int frame = 0; frame < 8; frame++)
                            {
                                motor.Submit(new AvatarMoveCommand(direction, false, !uphill, false));
                                motor.StepPhysics(dt);
                                Physics.Simulate(dt);
                                motor.Present(dt);
                                Sample();
                                Assert.That(motion.InclineWeight, Is.InRange(.27f, 1.001f), id + " gait fade");
                            }
                            Assert.That(motion.Gait?.action, Is.EqualTo(uphill ? "run" : "walk"));
                        }
                        motion.CancelAction();
                        var top = origin + Vector3.up * 4.5f;
                        motor.LeaveRoom(top);
                        model.rotation = Quaternion.identity;
                        for (int i = 0; i < 120 && motion.MovementTransition != "land-high"; i++)
                            Drive(Vector3.zero, false);
                        Assert.That(motion.MovementTransition, Is.EqualTo("land-high"));
                        Drive(Vector3.right, false, slow: true);
                        Assert.That(motor.PracticeVelocity.x, Is.Positive, id + " move on the first step after landing");
                        Assert.That(motion.Gait?.action, Is.EqualTo("walk"));
                        Assert.That(motion.MovementTransition, Is.Not.EqualTo("land-high"));
                        motion.CancelAction();
                        ledge.transform.position = top - Vector3.up * (motor.StandingRootY + .05f);
                        ledge.AddComponent<BoxCollider>().size = new Vector3(4, .1f, 4);
                        Physics.SyncTransforms();
                        motor.LeaveRoom(top);
                        model.rotation = Quaternion.identity;
                        var rolling = false;
                        var steered = false;
                        var airborne = false;
                        var ran = false;
                        var finished = false;
                        for (int i = 0; i < 200 && !finished; i++)
                        {
                            var direction = !rolling ? Vector3.forward : steered ? Vector3.zero : Vector3.right;
                            motor.Submit(new AvatarMoveCommand(direction, false, false, false));
                            motor.StepPhysics(dt);
                            Physics.Simulate(dt);
                            motor.Present(dt);
                            Sample();
                            if (motor.Grounded && motion.Gait != null) ran = true;
                            if (!motor.Grounded)
                            {
                                Assert.That(ran, Is.True, "Run on the platform before crossing the edge");
                                Assert.That(motion.Gait, Is.Null, "No ground stride while falling");
                                Assert.That(motion.MovementTransition, Is.EqualTo("fall-loop"));
                                airborne = true;
                            }
                            if (motion.MovementTransition == "roll")
                            {
                                Assert.That(motor.Grounded, Is.True);
                                if (rolling && !steered)
                                {
                                    Assert.That(motor.PracticeVelocity.x, Is.Positive, id + " steer during roll");
                                    Assert.That(model.forward.x, Is.Positive, id + " render the turn immediately");
                                    steered = true;
                                }
                                rolling = true;
                            }
                            else if (rolling) finished = true;
                        }
                        Assert.That(airborne, Is.True);
                        Assert.That(steered, Is.True, id + " exercise steering before the roll ends");
                        Assert.That(finished, Is.True, id + " must play and finish a moving hard landing");
                    }
                    finally
                    {
                        Object.DestroyImmediate(ledge);
                        Physics.simulationMode = mode;
                    }
                    Debug.Log($"Slope and roll {id} horizontal pelvis offset {maxOffset:F3} m");
                    Assert.That(maxOffset, Is.LessThan(.8f), id + " horizontal root travel");
                    rig.SetImmersiveControlEnabled(false);
                    rig.SetPresentationMode(false,"center");
                }
                var vrm = facade.LoadPackageAsync(LoadRoomActions());
                while (!vrm.IsCompleted) yield return null;
                Assert.That(vrm.GetAwaiter().GetResult().Outcome, Is.EqualTo(AvatarLoadOutcome.Loaded));
                Assert.That(rig.CaptureFraming().ShowcaseAvatar.GetComponent<UniVRM10.Vrm10Instance>(), Is.Not.Null);
                rig.KazeRequested = true;
                rig.SetPresentationMode(true, "center");
                yield return null;
                Assert.That(rig.KazeActive || rig.GetComponent<Camera>().allowHDR, Is.False);
                rig.SetBackground("film");
            }
            finally { Object.Destroy(host); }
        }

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
                    body.position = body.linearVelocity = Vector3.zero;
                    Physics.SyncTransforms();
                    var machine = new PlayerMovementStateMachine(body, capsule, profile, PrefabLocomotion.For(form));
                    void Step(bool shift = false, bool slow = false, bool jump = false, bool press = false)
                    {
                        machine.Tick(dt, new AvatarMoveCommand(Vector3.forward, shift, slow, jump), 0f, press);
                        Physics.Simulate(dt);
                    }
                    Step(slow:true);
                    Assert.That(body.linearVelocity.z, Is.EqualTo(walk).Within(.01f));
                    Step();
                    Assert.That(body.linearVelocity.z, Is.EqualTo(run).Within(.01f));
                    float start = body.position.z;
                    int ticks = Mathf.RoundToInt(.3f * fps);
                    for (int i = 0; i < ticks; i++) Step(shift:i == 0, press:i == 0);
                    Assert.That(body.position.z - start, Is.EqualTo(burst).Within(.002f));
                    Step();
                    Assert.That(machine.Sprinting || machine.Dashing, Is.False);
                    // Keep the second burst inside the one-second double-tap window.
                    for (int i = 0; i < ticks; i++) Step();
                    Assert.IsTrue(machine.Braking);
                    Assert.That(body.linearVelocity.z, Is.GreaterThanOrEqualTo(run - .01f));
                    for (int i = 0; i <= ticks; i++) Step(shift:true, press:i == 0);
                    Assert.That(machine.Sprinting, Is.True);
                    Assert.That(body.linearVelocity.z, Is.EqualTo(sprint).Within(.01f));
                    Step();
                    Step(shift:true, press:true);
                    Assert.That(machine.Dashing, Is.False, "Third burst during cooldown");
                    for (int i = 0; i < fps; i++) Step();
                    Assert.That(body.linearVelocity.z, Is.EqualTo(run).Within(.01f));
                    Step(shift:true, press:true);
                    Assert.That(machine.Dashing, Is.True, "Burst after cooldown");
                    Step(shift:true, jump:true);
                    Assert.That(body.linearVelocity.z, Is.EqualTo(sprint).Within(.01f));
                    var peak = 0f;
                    for (int i = 0; i < fps && !machine.Grounded; i++)
                    {
                        Step(shift:true);
                        peak = Mathf.Max(peak, body.position.y);
                    }
                    Assert.That(peak, Is.EqualTo(1.35f).Within(.02f));
                    Assert.That(machine.Grounded, Is.True);
                    Assert.That(body.linearVelocity.z, Is.EqualTo(sprint).Within(.01f));
                    Debug.Log($"NATIVE GAIT {form} {fps}Hz jump={peak:F3} sprint={body.linearVelocity.z:F2}");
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
                    body.position = body.linearVelocity = Vector3.zero;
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
                (allGaits && a.key is "jump" or "fall-loop" or "land-low" or "land-high" or "land-run" or "land-sprint" or "sprint-start" or "run-start" or "run-stop-left" or "run-stop-right" or "turn-left" or "turn-right")).ToArray();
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
                float deadline = Time.realtimeSinceStartup + 4f;
                while (facade.Snapshot.Motion.CurrentActionId == walk && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Debug.Log($"Walk ended at {model.position:F5} action={facade.Snapshot.Motion.CurrentActionId}");
                Assert.That(facade.Snapshot.Motion.CurrentActionId, Is.Not.EqualTo(walk));
                Assert.That(model.position.z, Is.InRange(.97f, 1.16f), "Stop at the front of the wardrobe");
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
                var floor = Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None)
                    .Single(item => item.size.x > 4f && item.size.y < .05f);
                Assert.That(model.position.z, Is.InRange(floor.bounds.min.z + package.body.radius, -1.3f),
                    "Cross the rug without crossing the far wall, even when sliding past furniture");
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
                rig.SetImmersiveControlEnabled(true);
                rig.ApplyOrbitDelta(0f, -10f, -6f);
                void Settle()
                {
                    for (var i = 0; i < 180; i++) rig.AdvancePresentation(1f / 60f);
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
                Assert.That(rig.CaptureFraming().CameraPosition.z, Is.EqualTo(free.z).Within(.02f),
                    "Zero recovery damping restores the chosen distance immediately");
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

        [Test]
        public void MovementRangeSkyCoversTransparentCameraAtFarCorner()
        {
            var world = Object.Instantiate(Resources.Load<GameObject>(AvatarBackgroundCatalog.Find(MovementRange.Id).Path));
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
                camera.transform.position = new Vector3(-30, 1, -38);
                camera.transform.LookAt(new Vector3(51, 61, 54));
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

                var world = host.GetComponent<AvatarImmersiveBackdrop>().ActiveWorld;
                var rest = new AvatarMoveCommand(Vector3.zero, false, false, false);
                var auto = motor.Navigate(world, rest, false, new Vector3(0f, 0f, -.8f), .02f);
                Assert.That(auto.WorldDirection.z, Is.LessThan(-.5f), "ApricotRoom supports point navigation");
                Assert.That(auto.SlowWalk, Is.True);
                motor.Navigate(world, rest, true, null, .02f);
                Assert.That(motor.Navigating, Is.True);
                // Default WASD uses Run and turns toward camera-relative forward (+Z from behind the avatar).
                rig.ApplyRemoteMoveInput(@"{""x"":0,""z"":1,""sprint"":false,""walkHeld"":false,""walkToggleSeq"":0,""jumpSeq"":0}");
                for (var elapsed = 0f; elapsed < .35f; elapsed += Time.deltaTime) yield return null;
                Assert.That(facade.Snapshot.Motion.CurrentActionId, Is.EqualTo(runId));
                Assert.That(motor.Navigating, Is.False, "Manual input takes priority");
                Assert.That(motor.Motion.MovementTransition, Is.EqualTo("run-start"));
                Assert.That(model.position.z, Is.GreaterThan(origin.z + .5f), "W moves away from camera into the room");
                Assert.That(Vector3.Dot(model.forward, Vector3.forward), Is.GreaterThan(.95f), "Smoothly turns toward movement direction");

                // Holding Ctrl switches to slow Walk; holding Shift overrides to Sprint.
                rig.ApplyRemoteMoveInput(@"{""x"":1,""z"":0,""sprint"":false,""walkHeld"":true,""walkToggleSeq"":0,""jumpSeq"":0}");
                for (var elapsed = 0f; elapsed < .1f; elapsed += Time.deltaTime) yield return null;
                Assert.That(facade.Snapshot.Motion.CurrentActionId, Is.EqualTo(walkId));

                rig.ApplyRemoteMoveInput(@"{""x"":-1,""z"":0,""sprint"":true,""walkHeld"":true,""walkToggleSeq"":0,""jumpSeq"":0}");
                for (var elapsed = 0f; elapsed < .1f; elapsed += Time.deltaTime) yield return null;
                Assert.That(facade.Snapshot.Motion.CurrentActionId, Is.EqualTo(package.actions.Single(a => a.key == "sprint-start").id));
                Assert.That(motor.Motion.MovementTransition, Is.EqualTo("sprint-start"));
                var launchLimit = Time.realtimeSinceStartup + 1.2f;
                while (facade.Snapshot.Motion.CurrentActionId != sprintId && Time.realtimeSinceStartup < launchLimit)
                    yield return null;
                Assert.That(facade.Snapshot.Motion.CurrentActionId, Is.EqualTo(sprintId));
                Assert.That(motor.Motion.MovementTransition, Is.Not.EqualTo("sprint-start"));

                Assert.That(rig.CaptureFraming().CameraFieldOfView, Is.EqualTo(60f).Within(.01f));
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
