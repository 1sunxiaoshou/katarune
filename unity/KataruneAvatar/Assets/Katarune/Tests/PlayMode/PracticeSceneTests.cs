#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Katarune.Avatar.Tests
{
    public sealed class PracticeSceneTests
    {
        [UnityTest]
        public IEnumerator CourtUsesSelectedPackageAndLiveSettings()
        {
            if (!File.Exists(Path.Combine(Application.dataPath, "../../../.test-dist/native-characters/marionette.json")))
                Assert.Ignore("Local native fixtures not prepared");
            const string path = "Assets/Scenes/MovementRange.unity";
            foreach (var selection in new[] { PracticeSceneController.Character.桑多涅,
                PracticeSceneController.Character.哥伦比娅, PracticeSceneController.Character.可莉 })
            {
                PracticeSceneController controller = null;
                void Choose(Scene scene, LoadSceneMode mode)
                {
                    if (scene.path != path) return;
                    controller = scene.GetRootGameObjects().Select(o => o.GetComponent<PracticeSceneController>()).Single(c => c);
                    controller.character = selection;
                    controller.ResetSpeeds();
                    controller.spawnPoint.position = Vector3.right;
                }

                SceneManager.sceneLoaded += Choose;
                try
                {
                    yield return EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Additive));
                    Assert.That(controller, Is.Not.Null);
                    var end = Time.realtimeSinceStartup + 40f;
                    while (!controller.Motor && Time.realtimeSinceStartup < end) yield return null;
                    var motor = controller.Motor;
                    Assert.That(motor, Is.Not.Null);
                    yield return new WaitForSeconds(.25f);
                    var camera = controller.previewCamera;
                    var rig = camera.GetComponent<AvatarSceneRig>();
                    Assert.That(camera.GetComponent<AvatarImmersiveBackdrop>().ActiveWorld, Is.EqualTo(controller.court.transform));
                    Assert.IsTrue(rig.ImmersiveControlEnabled);
                    Assert.That(motor.transform.position.x, Is.EqualTo(1).Within(.05));
                    var preset = PrefabLocomotion.For(motor.GetComponent<PrefabLocomotion>().form);
                    var original = preset.Run;
                    rig.ApplyRemoteMoveInput("{\"z\":1}");
                    yield return new WaitForSeconds(.65f);
                    Assert.That(motor.PracticeVelocity.magnitude, Is.EqualTo(original).Within(.25f));
                    controller.run = 3.25f;
                    controller.jumpHeight = 2.1f;
                    controller.gravity = 18f;
                    controller.fieldOfView = 48;
                    controller.distance = 4;
                    controller.postProcess = false;
                    yield return new WaitForSeconds(.75f);
                    Assert.That(motor.PracticeVelocity.magnitude, Is.EqualTo(3.25f).Within(.25f));
                    Assert.AreEqual(2.1f, motor.PracticeProfile.jumpHeight);
                    Assert.AreEqual(18f, motor.PracticeProfile.jumpGravity);
                    Assert.AreEqual(original, preset.Run);
                    Assert.AreEqual(4f, rig.RoomDistance);
                    Assert.AreEqual(48f, camera.fieldOfView, .2f);
                    Assert.IsFalse(rig.EnableKazePost);
                    var start = motor.transform.position.y;
                    rig.ApplyRemoteMoveInput("{\"jumpSeq\":1}");
                    yield return new WaitForSeconds(.48f);
                    Assert.That(motor.transform.position.y - start, Is.InRange(1.7f, 2.4f));
                    Debug.Log("Practice passed " + controller.CharacterId);
                }
                finally
                {
                    SceneManager.sceneLoaded -= Choose;
                    if (SceneManager.GetSceneByPath(path).isLoaded) SceneManager.UnloadSceneAsync(path);
                }
                while (SceneManager.GetSceneByPath(path).IsValid()) yield return null;
            }
        }
    }
}
#endif
