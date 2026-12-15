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
                var motor = model.gameObject.AddComponent<AvatarRoomMotor>();
                motor.enabled = false;
                motor.Configure(motion, default);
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
                Assert.That(motion.CurrentActionId, Is.EqualTo(motion.SprintStartId));
                Assert.That(motion.Gait, Is.Null, "SprintBS owns the body before the loop");
                Step(new AvatarMoveCommand(Vector3.forward, false, false, true));
                Assert.That(motion.MovementTransition, Is.Null);
                Assert.That(motion.CurrentActionId, Is.EqualTo(package.actions.Single(a => a.key == "jump").id));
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
                    Assert.That(fell && landed, Is.True, "Air and landing clips follow capsule contacts");
                    motion.CancelAction();
                    motor.LeaveRoom(origin);
                    foreach (var gait in package.body.gaits.Prepend(package.body.walk))
                    {
                        var action = package.actions.Single(a => a.key == gait.action);
                        Assert.That(motion.RequestAction(action.id).Outcome, Is.EqualTo(AvatarActionRequestOutcome.Started));
                        var start = model.transform.position;
                        var samples = Mathf.CeilToInt(3f * gait.stride.cycleMeters / gait.metersPerSecond / dt);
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
                        Assert.That(Mathf.Abs(Mathf.DeltaAngle(motion.GaitPhase * 360f, distance / gait.stride.cycleMeters * 360f)),
                            Is.LessThan(.25f), "Travel and phase must remain synchronized");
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
                for (int i = 0; i < 12; i++) Step(forward);
                var runPhase = motion.GaitPhase;
                Assert.That(runPhase, Is.GreaterThan(.01f));
                motion.RequestAction(motion.BodyProfile.WalkActionId);
                Assert.That(motion.GaitPhase, Is.EqualTo(runPhase).Within(.0001f), "Run to walk keeps contact phase");
                Step(new AvatarMoveCommand(Vector3.forward, false, true, false));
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
