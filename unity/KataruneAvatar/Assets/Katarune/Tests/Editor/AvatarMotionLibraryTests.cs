using NUnit.Framework;
using UnityEngine;

namespace Katarune.Avatar.Tests
{
    public sealed class AvatarMotionLibraryTests
    {
        [Test]
        public void PlayerStartsWithoutUnitySplashScreen()
        {
            Assert.That(UnityEditor.PlayerSettings.SplashScreen.show, Is.False);
            Assert.That(UnityEditor.PlayerSettings.SplashScreen.showUnityLogo, Is.False);
        }

        [Test]
        public void LibraryPublishesOnlyInstalledActionCapabilities()
        {
            var library = ScriptableObject.CreateInstance<AvatarMotionLibrary>();
            var idle = new AnimationClip { name = "Idle" };
            var talking = new AnimationClip { name = "Talking" };
            var wave = new AnimationClip { name = "Wave" };
            var celebrate = new AnimationClip { name = "Celebrate" };
            celebrate.SetCurve(
                string.Empty,
                typeof(Transform),
                "localPosition.x",
                new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(4f, 0f)));
            var cough = new AnimationClip { name = "Cough" };
            library.Configure(
                idle,
                new[]
                {
                    new AvatarActionDefinition(AvatarPresetAction.GreetWave, wave),
                    new AvatarActionDefinition(AvatarPresetAction.Explain, talking, 2.4f),
                    new AvatarActionDefinition(AvatarPresetAction.Celebrate, celebrate, 3f),
                    new AvatarActionDefinition(AvatarPresetAction.Cough, cough),
                });

            Assert.That(library.IsValid, Is.True);
            Assert.That(library.ApplyFootIK, Is.True);
            Assert.That(library.Actions, Is.EqualTo(AvatarActionCapabilities.GreetWave
                | AvatarActionCapabilities.Explain | AvatarActionCapabilities.Celebrate | AvatarActionCapabilities.Cough));
            Assert.That(library.TryGetBase(out var baseResult), Is.True);
            Assert.That(baseResult, Is.SameAs(idle));
            Assert.That(library.TryGetAction(AvatarPresetAction.Celebrate, out var action), Is.True);
            Assert.That(action.Duration, Is.EqualTo(3f));

            var gameObject = new GameObject("Motion Controller");
            var controller = gameObject.AddComponent<AvatarMotionController>();
            controller.Configure(library, loadFromResources: false);
            Assert.That(controller.AvailableActions[2].DurationSeconds, Is.EqualTo(3f));

            Object.DestroyImmediate(gameObject);
            Object.DestroyImmediate(library);
            Object.DestroyImmediate(idle);
            Object.DestroyImmediate(talking);
            Object.DestroyImmediate(wave);
            Object.DestroyImmediate(celebrate);
            Object.DestroyImmediate(cough);
        }

    }
}
