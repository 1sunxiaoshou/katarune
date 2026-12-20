#if UNITY_EDITOR
using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Katarune.Avatar
{
    [DisallowMultipleComponent, DefaultExecutionOrder(-100)]
    public sealed class PracticeSceneController : MonoBehaviour
    {
        public enum Character { 桑多涅, 哥伦比娅, 可莉 }
        public Character character;
        public Transform spawnPoint;
        public Camera previewCamera;
        public GameObject court;
        public bool kaze = true, postProcess = true;
        [Range(.2f, 5)] public float walk = .98f;
        [Range(1, 12)] public float run = 5.4f;
        [Range(1, 18)] public float sprint = 6.87f;
        [Range(.1f, 5)] public float jumpHeight = 1.35f;
        [Range(1, 55)] public float gravity = 22;
        [Range(0f, 2f)] public float brakeInertia = 1f;
        [Range(.25f, 2f)] public float brakePlayback = 1f;
        [Range(.01f, .5f)] public float brakeBlendSeconds = .16f;
        [Range(1, 12)] public float distance = 6;
        [Range(25, 95)] public float fieldOfView = 60;
        public bool showCollider, showFootIK, showVelocity = true, showAnimation = true;
        internal AvatarRoomMotor Motor { get; private set; }
        internal string CharacterId => character switch
        {
            Character.桑多涅 => "marionette", Character.哥伦比娅 => "columbina", Character.可莉 => "klee",
            _ => throw new InvalidDataException("未知的练习场角色")
        };
        internal string PrefabPath => $"Assets/KataruneLocal/PrefabCharacters/{CharacterId}/character.prefab";
        private static string Folder => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.test-dist/native-characters"));
        internal bool PackageReady => File.Exists(Path.Combine(Folder, CharacterId + ".json")) &&
            File.Exists(Path.Combine(Folder, CharacterId + ".prefab.bundle"));
        private AvatarSceneRig _rig;
        private string _status = "正在载入人物包…";

        public void ResetSpeeds()
        {
            var preset = PrefabLocomotion.For(character == Character.可莉 ? PrefabLocomotion.Form.Loli : PrefabLocomotion.Form.Girl);
            walk = preset.Walk;
            run = preset.Run;
            sprint = preset.Sprint;
        }

        private void Awake()
        {
            if (!previewCamera || !court || !spawnPoint)
                throw new InvalidOperationException("练习场缺少相机、场地或出生点");
            previewCamera.gameObject.AddComponent<AvatarSceneRig>();
            gameObject.AddComponent<AvatarBootstrap>();
        }

        private AvatarCharacterPackage ReadPackage()
        {
            if (!PackageReady) throw new InvalidDataException("请先运行 npm run build:characters 生成人物包");
            var folder = Folder;
            var package = JsonUtility.FromJson<AvatarCharacterPackage>(File.ReadAllText(Path.Combine(folder, CharacterId + ".json")));
            if (package?.formatVersion != 3 || package.id != CharacterId || package.model != CharacterId + ".prefab.bundle" ||
                package.actions == null || package.actions.Length is < 1 or > 256)
                throw new InvalidDataException("练习场人物包不匹配");
            package.model = Path.Combine(folder, package.model);
            var form = character == Character.可莉 ? "loli" : "girl";
            foreach (var action in package.actions)
            {
                var clip = action?.playback;
                if (clip == null || !Regex.IsMatch(action.key ?? "", @"\A[a-z0-9]+(?:-[a-z0-9]+)*\z") ||
                    (clip.motion != form + "/" + action.key + ".bundle" && clip.motion != CharacterId + "/" + action.key + ".bundle"))
                    throw new InvalidDataException("练习场动作与人物不匹配");
                clip.motion = Path.Combine(folder, clip.motion);
            }
            return package;
        }

        internal async Task LoadAsync(AvatarRuntimeFacade facade, AvatarSceneRig rig, CancellationToken token)
        {
            try
            {
                var result = await facade.LoadPackageAsync(ReadPackage(), token);
                token.ThrowIfCancellationRequested();
                if (result.Outcome != AvatarLoadOutcome.Loaded) throw new InvalidOperationException(result.Error);
                _rig = rig;
                rig.SetBackground(MovementRange.Id, court);
                rig.SetPresentationMode(true, "center");
                rig.SetImmersiveControlEnabled(true);
                var motor = rig.CaptureFraming().ShowcaseAvatar.GetComponent<AvatarRoomMotor>();
                motor.PreparePractice(spawnPoint.position);
                Motor = motor;
                ApplySettings();
                _status = null;
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                _status = error.Message;
                throw;
            }
        }

        private void ApplySettings()
        {
            Motor.PracticeGaits.SetPracticeSpeeds(walk, run, sprint);
            Motor.PracticeProfile.jumpHeight = jumpHeight;
            Motor.PracticeProfile.jumpGravity = gravity;
            Motor.PracticeProfile.brakeInertia = brakeInertia;
            Motor.PracticeProfile.brakePlayback = brakePlayback;
            Motor.PracticeProfile.brakeBlendSeconds = brakeBlendSeconds;
            _rig.RoomDistance = distance;
            _rig.RoomFov = fieldOfView;
            _rig.KazeRequested = kaze;
            _rig.EnableKazePost = postProcess;
        }

        private void Update()
        {
            if (!Motor) return;
            ApplySettings();
            if (!Application.isFocused || Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                _rig.PracticePaused = true;
            else if (Mouse.current?.leftButton.wasPressedThisFrame == true)
                _rig.PracticePaused = false;
        }

        private void OnGUI()
        {
            if (_status != null) { GUI.Box(new Rect(12, 12, 490, 28), _status); return; }
            if (!Motor) return;
            var text = _rig.PracticePaused ? "点击 Game 继续" : "Esc 释放鼠标";
            if (showVelocity)
            {
                var v = Motor.PracticeVelocity;
                text += $"\n水平 {new Vector2(v.x, v.z).magnitude:F2} m/s    垂直 {v.y:F2} m/s";
            }
            bool braking = Motor.BrakeProgress > 0f;
            if (showVelocity && braking) text += $"    期望 {Motor.BrakeSpeed:F2} m/s";
            if (showAnimation && braking) text += $"    刹车 {Motor.BrakeProgress:P0}";
            if (showAnimation)
                text += $"\n{Motor.PracticeState}    {Motor.Motion.MovementTransition ?? Motor.Motion.Gait?.action ?? "—"}";
            GUI.Box(new Rect(12, 12, 380, 28 + (showVelocity ? 20 : 0) + (showAnimation ? 20 : 0)), text);
        }
    }
}
#endif
