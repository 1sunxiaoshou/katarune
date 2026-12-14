using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Tests
{
    public sealed class RoomContactTests
    {
        private static AvatarCharacterPackage LoadRoomActions()
        {
            var model = AvatarDefaultAssets.EditorModelPath(Application.dataPath);
            var root = Path.GetDirectoryName(Path.GetDirectoryName(model));
            var package = JsonUtility.FromJson<AvatarCharacterPackage>(File.ReadAllText(Path.Combine(root, "manifest.json")));
            package.id = "room-test";
            package.model = model;
            package.actions = package.actions.Where(a => a.key == package.idle.@base || a.key == package.body.walk.action).ToArray();
            foreach (var action in package.actions)
            {
                action.id = Guid.NewGuid().ToString();
                if (action.key == package.idle.@base) package.idle.@base = action.id;
                action.playback.motion = Path.Combine(root, action.playback.motion);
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
                rig.SetBackground("apricot-room");
                rig.SetPresentationMode(true, "fullbody");
                yield return new WaitForSecondsRealtime(1f);
                var model = rig.CaptureFraming().ShowcaseAvatar;
                var origin = model.position;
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
                deadline = Time.realtimeSinceStartup + 5f;
                while (facade.Snapshot.Motion.CurrentActionId == walk && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Debug.Log($"Reverse walk ended at {model.position:F5}");
                Assert.That(facade.Snapshot.Motion.CurrentActionId, Is.Not.EqualTo(walk));
                Assert.That(model.position.z, Is.InRange(-2.1f, -1.3f), "Walk across the rug to the opposite side");
                var floor = Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None)
                    .Single(item => item.size.x > 4f && item.size.y < .05f);
                Assert.That(model.position.y - package.body.standingRootY,
                    Is.EqualTo(floor.bounds.max.y).Within(.006f), "Step down from the rug onto the wood floor");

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
    }
}
