using System;
using System.IO;
using UnityEngine;
using Unity.Cinemachine;

namespace Katarune.Avatar
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class AvatarSceneRig : MonoBehaviour
    {
        private const float PhysicalSensorHeightMillimeters = 24f;
        private const float RotationDegreesPerPixel = 0.32f;
        private const float RotationSmoothTimeSeconds = 0.055f;
        private const float MaximumRotationSpeedDegreesPerSecond = 900f;
        private const float DragVelocityResponse = 20f;
        private const float InertiaReleaseVelocityScale = 0.22f;
        private const float MaximumInertiaSpeedDegreesPerSecond = 140f;
        private const float InertiaDamping = 5f;
        private const float InertiaStopSpeedDegreesPerSecond = 0.05f;
        private const float VerticalRotationDegreesPerPixel = 0.16f;
        private const float VerticalRotationSmoothTimeSeconds = 0.08f;
        private const float MinimumShowcasePitchDegrees = -45f;
        private const float MaximumShowcasePitchDegrees = 45f;
        private const float MinimumZoomMagnification = 1f / 3f;
        private const float MaximumZoomMagnification = 1f / 0.35f;
        private const float MinimumVisibleDesktopPixels = 64f;

        [Header("初始构图")]
        [SerializeField, Range(MinimumZoomMagnification, 1f)]
        private float initialZoomMagnification = 0.6f;
        [SerializeField, Range(0f, 0.25f)] private float rightViewportMargin = 0.08f;
        [SerializeField, Range(0f, 0.25f)] private float bottomViewportMargin = 0.08f;
        [SerializeField, Min(1f)] private float framingDistancePadding = 1.1f;

        private Camera _camera;
        private GameObject _floor;
        private Material _floorMaterial;
        private Bounds _framedBounds;
        private Vector3 _portraitTarget;
        private bool _hasFramedBounds;
        private Vector2Int _lastScreenSize;
        private Transform _showcaseAvatar;
        private AvatarRoomMotor _roomMotor;
        private Vector3 RoomOffset => _roomMotor != null ? _showcaseAvatar.position - _showcaseBasePosition : Vector3.zero;
        private bool InBedroom => _immersive && BackgroundId == "apricot-room";
        internal AvatarSceneType SceneType { get; private set; } = AvatarSceneType.Stage;
        internal bool InWorld => SceneType == AvatarSceneType.World;
        internal string WorldMovementKey => InWorld
            ? _roomMotor?.Motion?.Ground?.Key ?? _roomMotor?.Motion?.MovementTransition
            : null;
        internal event Action EnteredWorld;
        private float DefaultOrbitScale => InBedroom ? 4f / RoomDistance : 1f;
        private Vector3 _showcaseBasePosition;
        private Quaternion _showcaseBaseRotation;
        private Vector3 _framingTarget;
        private Vector3 _fixedCameraPosition;
        private Quaternion _fixedCameraRotation;
        private Vector2 _fixedLensShift;
        private float _showcaseYaw;
        private float _targetShowcaseYaw;
        private float _showcaseYawVelocity;
        private float _inertialYawVelocity;
        private float _filteredDragVelocity;
        private float _showcasePitch;
        private float _targetShowcasePitch;
        private float _showcasePitchVelocity;
        private bool _isDragging;
        private Vector2 _previousPointerPosition;
        private bool _transparent;
        private float _baseVerticalFieldOfViewDegrees;
        private Vector2 _desktopCenter = new Vector2(0.78f, 0.5f);
        private float _desktopHeight = 0.65f;
        [Serializable]
        private sealed class RemoteMovePayload
        {
            public float x;
            public float z;
            public bool sprint;
            public bool walkHeld;
            public int walkToggleSeq;
            public int jumpSeq;
        }

        private const float OrbitYawSensitivity = .16f;
        private const float OrbitPitchSensitivity = .1f;
        // Keep a horizontal component for camera-relative movement at the poles.
        private const float MinimumOrbitPitchDegrees = -89f;
        private const float MaximumOrbitPitchDegrees = 89f;
        private const float MinimumOrbitDistanceScale = 0.25f;
        private const float MaximumOrbitDistanceScale = 2.6f;
        private const float OrbitSmoothTimeSeconds = 0.045f;

        private bool _immersive, _cameraTransition;
        private float _transitionDuration = .9f;
        private bool _immersiveControlEnabled;
        private bool _cursorCaptured;
        private float _orbitYaw, _targetOrbitYaw, _orbitYawVelocity;
        private float _orbitPitch, _targetOrbitPitch, _orbitPitchVelocity;
        private float _orbitDistanceScale = 1f, _targetOrbitDistanceScale = 1f, _orbitDistanceVelocity;
        private CinemachineBrain _brain;
        private CinemachineCamera _thirdPerson;
        private CinemachineThirdPersonFollow _follow;
        private Transform _cameraTarget;
        private int _cameraFrame;
        private bool _hasRoomHeading;
        private float _roomHeadingYaw;
        private bool _walkToggled;
        private AvatarInput _controls;
        internal AvatarInput Controls => _controls ??= new AvatarInput();
        private Vector2 _remoteMove;
        private bool _remoteSprint, _pendingSprint;
        private DefaultInputAxisDriver _mouseYaw = new() { AccelTime = .8f, DecelTime = .25f };
        private DefaultInputAxisDriver _mousePitch = new() { AccelTime = .8f, DecelTime = .05f };
        private InputAxis _recenterYaw = new() { Range = new Vector2(0f, 360f), Wrap = true };
        private bool _orbitInput;
        private Vector2 _movementInput;
        private bool _remoteWalkHeld;
        private int _lastRemoteWalkToggleSeq;
        private int _lastRemoteJumpSeq;
        private bool _pendingRemoteJump;
        internal bool ImmersiveControlEnabled => _immersiveControlEnabled;
        internal bool CursorCaptured => _cursorCaptured;
        internal bool WalkToggled => _walkToggled;
        private float CurrentAvatarYaw => _immersive && _hasRoomHeading ? _roomHeadingYaw : _showcaseYaw;
        private bool CanCaptureScenePointer => _desktopWindow == null || !_desktopWindow.IsClickThrough;
        private string _cameraView = "center";
        private string _danceCameraView;
        private AvatarDanceCameraTrack _danceCameraTrack;
        private float _danceCameraTime;
        private float _transitionElapsed, _desktopFieldOfView;
        private Vector3 _transitionPosition;
        private Quaternion _transitionRotation;
        private Vector2 _transitionLensShift;
        private float _transitionFieldOfView;
        private AvatarImmersiveBackdrop _immersiveBackdrop;
        internal bool Immersive => _immersive;
        internal string BackgroundId => _immersiveBackdrop?.BackgroundId ?? AvatarImmersiveBackdrop.DefaultBackgroundId;

        internal float RoomFov { get; set; } = 60f;
        internal float RoomDistance { get; set; } = 6f;
        internal void SetBackground(string id) => SetBackground(id, null);

        internal void SetBackground(string id, GameObject sceneWorld)
        {
            if (_immersiveBackdrop == null) _immersiveBackdrop = gameObject.AddComponent<AvatarImmersiveBackdrop>();
            bool changingWorld = id != BackgroundId;
            if (changingWorld && InWorld) _roomMotor?.LeaveRoom(_showcaseBasePosition);
            _immersiveBackdrop.SetBackground(id, sceneWorld);
            if (changingWorld && _immersiveControlEnabled)
                _orbitDistanceScale = _targetOrbitDistanceScale = DefaultOrbitScale;
            _immersiveBackdrop.SetVisible(_immersive);
            UpdateSceneMode();
        }

        private void UpdateSceneMode()
        {
            var next = _immersive && _immersiveBackdrop ? _immersiveBackdrop.SceneType : AvatarSceneType.Stage;
            if (SceneType != next)
            {
                SceneType = next;
                _roomMotor?.Motion?.SetSceneType(next);
                if (InWorld) EnteredWorld?.Invoke();
            }
            if (!_hasFramedBounds || _showcaseAvatar == null) return;
            if (!InWorld && _roomMotor != null)
            {
                _roomMotor.LeaveRoom(_showcaseBasePosition);
                if (!_immersiveControlEnabled && _hasRoomHeading)
                {
                    _hasRoomHeading = false;
                    ApplyShowcaseRotation();
                }
            }
            if (_floor != null) _floor.SetActive(!InWorld);
        }
        internal bool LiveOutputActive;
        internal string CameraView => _cameraView;
        internal string EffectiveCameraView => _danceCameraTrack != null ? "track" : _danceCameraView ?? _cameraView;
        internal bool DancePresentationActive { get; set; }
        private bool _danceCameraRestoring;
        private AvatarFramingState _danceRestoreTarget;
        internal bool DanceCameraRestoring => _danceCameraRestoring;

        private (float Pitch, float FieldOfView, float TargetHeight, float VisibleHeight, float Yaw, float PortraitWidth) CameraPreset(string view)
        {
            switch (view)
            {
                case "fullbody" when InBedroom: return (5f, 38f, .55f, 1.44f, 0f, 0f);
                case "fullbody": return (3f, 28f, .52f, 1.18f, 0f, 0f);
                case "center": return (3f, 26f, .68f, .62f, 0f, .36f);
                case "closeup": return (4f, 20f, .68f, .34f, 0f, .22f);
                case "overhead": return (16f, 28f, .64f, .90f, 0f, 0f);
                case "side": return (3f, 26f, .68f, .62f, 20f, .36f);
                default: throw new ArgumentException("Unknown camera view.", nameof(view));
            }
        }

        private void StartCameraTransition(float duration = .9f)
        {
            if (_camera == null || !_hasFramedBounds) return;
            _transitionPosition = _camera.transform.position;
            _transitionRotation = _camera.transform.rotation;
            _transitionLensShift = _camera.lensShift;
            _transitionFieldOfView = _camera.fieldOfView;
            _transitionElapsed = 0f;
            _transitionDuration = Mathf.Max(.05f, duration);
            _cameraTransition = true;
        }

        internal void SetImmersiveControlEnabled(bool enabled)
        {
            var next = enabled && _immersive && !DancePresentationActive;
            if (_immersiveControlEnabled == next) return;
            _immersiveControlEnabled = next;
            StopThirdPerson();
            ReleaseOrbitCursor();
            Controls.EnablePlayer(next);
            if (!next) _roomMotor?.StopNavigation();
            ClearRemoteMoveInput();
            if (next)
            {
                var preset = CameraPreset(_cameraView);
                _orbitYaw = _targetOrbitYaw = CurrentAvatarYaw + 180f;
                _orbitPitch = _targetOrbitPitch = Mathf.Max(preset.Pitch, 10f);
                _orbitDistanceScale = _targetOrbitDistanceScale = DefaultOrbitScale;
                _orbitYawVelocity = _orbitPitchVelocity = _orbitDistanceVelocity = 0f;
                StartCameraTransition(.45f);
            }
            else
            {
                _roomMotor?.StopManualMotion();
                StartCameraTransition(.55f);
            }
        }

        internal void ApplyRemoteMoveInput(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                ClearRemoteMoveInput();
                return;
            }
            var payload = JsonUtility.FromJson<RemoteMovePayload>(json);
            if (payload == null || !_immersive || !_immersiveControlEnabled)
            {
                ClearRemoteMoveInput();
                return;
            }
            _remoteMove = Vector2.ClampMagnitude(
                new Vector2(
                    float.IsFinite(payload.x) ? payload.x : 0f,
                    float.IsFinite(payload.z) ? payload.z : 0f),
                1f);
            if (payload.sprint && !_remoteSprint) _pendingSprint = true;
            _remoteSprint = payload.sprint;
            _remoteWalkHeld = payload.walkHeld;
            if (payload.walkToggleSeq == 0) _lastRemoteWalkToggleSeq = 0;
            else if (payload.walkToggleSeq != _lastRemoteWalkToggleSeq)
            {
                _lastRemoteWalkToggleSeq = payload.walkToggleSeq;
                _walkToggled = !_walkToggled;
            }
            if (payload.jumpSeq == 0) _lastRemoteJumpSeq = 0;
            else if (payload.jumpSeq != _lastRemoteJumpSeq)
            {
                _lastRemoteJumpSeq = payload.jumpSeq;
                _pendingRemoteJump = true;
            }
        }

        private void ClearRemoteMoveInput()
        {
            _remoteMove = Vector2.zero;
            _remoteSprint = _pendingSprint = false;
            _recenterYaw.CancelRecentering();
            _movementInput = Vector2.zero;
            _remoteWalkHeld = false;
            _pendingRemoteJump = false;
            _lastRemoteWalkToggleSeq = 0;
            _lastRemoteJumpSeq = 0;
        }

        internal void ApplyOrbitDelta(float yawDeltaDegrees, float pitchDeltaDegrees, float scrollDelta = 0f)
        {
            if (!_immersive || !_immersiveControlEnabled) return;
            _cameraTransition = false;
            _orbitInput |= yawDeltaDegrees != 0f || pitchDeltaDegrees != 0f;
            _targetOrbitYaw += yawDeltaDegrees;
            _targetOrbitPitch = Mathf.Clamp(_targetOrbitPitch + pitchDeltaDegrees, MinimumOrbitPitchDegrees, MaximumOrbitPitchDegrees);
            if (Mathf.Abs(scrollDelta) > 1e-4f)
            {
                _targetOrbitDistanceScale = InWorld
                    ? Mathf.Clamp(_targetOrbitDistanceScale - scrollDelta / RoomDistance, 1f / RoomDistance, 1f)
                    : Mathf.Clamp(
                    _targetOrbitDistanceScale * Mathf.Pow(0.88f, scrollDelta),
                    MinimumOrbitDistanceScale,
                    MaximumOrbitDistanceScale);
            }
        }

        internal static Vector3 ResolveCameraRelativeDirection(Quaternion cameraRotation, Vector2 moveInput)
        {
            if (moveInput.sqrMagnitude <= 1e-5f) return Vector3.zero;
            var clamped = Vector2.ClampMagnitude(moveInput, 1f);
            var forward = Vector3.ProjectOnPlane(cameraRotation * Vector3.forward, Vector3.up);
            if (forward.sqrMagnitude <= 1e-6f)
                forward = Vector3.ProjectOnPlane(cameraRotation * Vector3.up, Vector3.up);
            var right = Vector3.ProjectOnPlane(cameraRotation * Vector3.right, Vector3.up);
            if (forward.sqrMagnitude > 1e-6f) forward.Normalize();
            if (right.sqrMagnitude > 1e-6f) right.Normalize();
            var world = forward * clamped.y + right * clamped.x;
            return world.sqrMagnitude > 1e-6f ? world.normalized : Vector3.zero;
        }

        internal void SetPresentationMode(bool immersive, string cameraView)
        {
            if (!AvatarCameraViews.IsSupported(cameraView))
                throw new ArgumentException("Unknown camera view.", nameof(cameraView));
            if (_immersive == immersive && _cameraView == cameraView) return;
            var exitedImmersive = _immersive && !immersive;
            var changedView = _cameraView != cameraView;
            _immersive = immersive;
            _cameraView = cameraView;
            if (exitedImmersive)
            {
                _immersiveControlEnabled = false;
                ReleaseOrbitCursor();
                _hasRoomHeading = false;
                _walkToggled = false;
                Controls.EnablePlayer(false);
                ClearRemoteMoveInput();
                _roomMotor?.StopManualMotion();
                ApplyShowcaseRotation();
            }
            else if (immersive && changedView && _immersiveControlEnabled)
            {
                var preset = CameraPreset(cameraView);
                _targetOrbitYaw = _orbitYaw + Mathf.DeltaAngle(_orbitYaw, CurrentAvatarYaw + 180f);
                _targetOrbitPitch = Mathf.Max(preset.Pitch, 4f);
                _targetOrbitDistanceScale = DefaultOrbitScale;
            }
            if (Application.isPlaying && immersive && _immersiveBackdrop == null)
                _immersiveBackdrop = gameObject.AddComponent<AvatarImmersiveBackdrop>();
            _immersiveBackdrop?.SetVisible(immersive);
            UpdateSceneMode();
            StartCameraTransition(.9f);
        }
        internal void SetDanceCamera(string view)
        {
            if (view != null && !AvatarCameraViews.IsSupported(view)) throw new ArgumentException("舞蹈镜头无效。");
            if (_danceCameraView == view) return;
            _danceCameraView = view;
            if (_camera == null || !_hasFramedBounds) return;
            _transitionPosition = _camera.transform.position; _transitionRotation = _camera.transform.rotation;
            _transitionLensShift = _camera.lensShift; _transitionFieldOfView = _camera.fieldOfView;
            _transitionElapsed = 0f; _cameraTransition = true;
        }
        internal void RestoreDanceCamera(AvatarFramingState framing)
        {
            _danceCameraTrack = null; _danceCameraView = null; _cameraTransition = false; _danceCameraRestoring = false; RestoreFraming(framing);
        }
        internal void SetDanceCameraTrack(AvatarDanceCameraTrack track, float seconds)
        {
            _danceCameraTrack = track; _danceCameraTime = seconds; _cameraTransition = false;
            ApplyDanceCameraTrack();
        }
        private void ApplyDanceCameraTrack()
        {
            if (_danceCameraTrack == null || _camera == null || !_hasFramedBounds) return;
            var sample = _danceCameraTrack.SampleAt(_danceCameraTime);
            var scale = _danceCameraTrack.ReferenceHeight > 0 ? _framedBounds.size.y / _danceCameraTrack.ReferenceHeight : 1f;
            var origin = new Vector3(_showcaseBasePosition.x, _framedBounds.min.y, _showcaseBasePosition.z) + RoomOffset;
            var yaw = Quaternion.AngleAxis(CurrentAvatarYaw, Vector3.up);
            _camera.transform.SetPositionAndRotation(origin + yaw * (sample.Position * scale), yaw * sample.Rotation);
            _camera.lensShift = Vector2.zero; _camera.fieldOfView = sample.FieldOfView;
            _camera.orthographic = sample.Orthographic; _camera.orthographicSize = sample.OrthographicSize * scale;
            _camera.nearClipPlane = sample.NearClip * scale; _camera.farClipPlane = sample.FarClip * scale;
        }
        internal void BeginDanceCameraRestore(AvatarFramingState framing)
        {
            _danceCameraTrack = null;
            if (_camera == null || !_hasFramedBounds) { RestoreDanceCamera(framing); return; }
            var position = _camera.transform.position; var rotation = _camera.transform.rotation;
            var lensShift = _camera.lensShift; var fieldOfView = _camera.fieldOfView;
            RestoreFraming(framing); SetCharacterShowcaseControlEnabled(false);
            _camera.transform.SetPositionAndRotation(position, rotation); _camera.lensShift = lensShift; _camera.fieldOfView = fieldOfView;
            _transitionPosition = position; _transitionRotation = rotation; _transitionLensShift = lensShift; _transitionFieldOfView = fieldOfView;
            _transitionElapsed = 0f; _cameraTransition = false; _danceCameraView = null;
            _danceRestoreTarget = framing; _danceCameraRestoring = true;
        }

        private AvatarWindow _desktopWindow;
        public Vector2 ReferenceWindowSize { get; private set; } = new Vector2(0.3f, 0.8f);
        internal float DesktopYaw => _targetShowcaseYaw;
        internal float DesktopPitch => _targetShowcasePitch;
        internal Vector2 DesktopCenter => _desktopCenter;
        internal float DesktopHeight => _desktopHeight;
        internal void SetDesktopPlacement(float x, float y, float height)
        {
            if (DancePresentationActive) return;
            if (float.IsNaN(x) || float.IsInfinity(x) || float.IsNaN(y) || float.IsInfinity(y) ||
                float.IsNaN(height) || float.IsInfinity(height)) return;
            _desktopCenter = new Vector2(x, y);
            _desktopHeight = Mathf.Max(0.05f, height);
            if (_hasFramedBounds && _camera != null) ApplyDesktopProjection();
        }
        internal void MoveDesktopByPixels(float deltaX, float deltaY)
        {
            SetDesktopPlacement(_desktopCenter.x + deltaX / Mathf.Max(1, Screen.width),
                _desktopCenter.y - deltaY / Mathf.Max(1, Screen.height), _desktopHeight);
        }
        internal void ZoomDesktop(float scroll)
        {
            SetDesktopPlacement(_desktopCenter.x, _desktopCenter.y,
                _desktopHeight * Mathf.Pow(1.08f, scroll));
        }
        internal Rect DesktopControlBounds
        {
            get
            {
                if (!_hasFramedBounds || _camera == null) return Rect.zero;
                var bounds = GetViewportBounds(_camera, _framedBounds);
                return Rect.MinMaxRect(Mathf.Clamp01(bounds.xMin - 0.035f),
                    Mathf.Clamp01(bounds.yMin - 0.035f), Mathf.Clamp01(bounds.xMax + 0.035f),
                    Mathf.Clamp01(bounds.yMax + 0.035f));
            }
        }
        internal void SetDesktopPose(float yaw, float pitch)
        {
            if (DancePresentationActive) return;
            EndShowcaseDrag(preserveInertia: false);
            _hasRoomHeading = false;
            _showcaseYaw = _targetShowcaseYaw = yaw;
            _showcasePitch = _targetShowcasePitch = Mathf.Clamp(pitch, -45f, 45f);
            _showcaseYawVelocity = _showcasePitchVelocity = _inertialYawVelocity = 0;
            ApplyShowcaseRotation();
        }

        public bool CharacterShowcaseControlEnabled { get; private set; }

        public void Configure(bool transparent)
        {
            _transparent = transparent;
            if (transparent && !Application.isEditor) _desktopWindow = FindFirstObjectByType<AvatarWindow>();
            _camera = GetComponent<Camera>();
            if (_camera == null)
            {
                throw new InvalidOperationException("AvatarSceneRig must be attached to the avatar camera.");
            }

            _baseVerticalFieldOfViewDegrees = Mathf.Clamp(_camera.fieldOfView, 1f, 179f);
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = transparent
                ? new Color(0f, 0f, 0f, 0f)
                : new Color(0.91f, 0.915f, 0.96f, 1f);
            ConfigurePhysicalProjection(
                _camera,
                Mathf.Max(0.1f, Screen.width / Mathf.Max(1f, Screen.height)));
            _camera.fieldOfView = _baseVerticalFieldOfViewDegrees;
            var initialVideo = Environment.GetEnvironmentVariable("KATARUNE_AVATAR_VIDEO");
            if (!string.IsNullOrEmpty(initialVideo)) Video = AvatarVideoSettings.Parse(initialVideo);
            _camera.allowHDR = PostProcessingActive;
            _camera.allowMSAA = true;
            _camera.nearClipPlane = 0.01f;
            _camera.farClipPlane = 100f;

            EnsureOpaqueFloor();
            ApplyOpaqueBackdrop();
        }

        public void SetCharacterShowcaseControlEnabled(bool enabled)
        {
            if (enabled && DancePresentationActive) return;
            CharacterShowcaseControlEnabled = enabled;
            if (!enabled)
            {
                EndShowcaseDrag(preserveInertia: false);
                _targetShowcaseYaw = _showcaseYaw;
                _showcaseYawVelocity = 0f;
                _inertialYawVelocity = 0f;
                _targetShowcasePitch = _showcasePitch;
                _showcasePitchVelocity = 0f;
            }
        }

        public Bounds Frame(GameObject avatar)
        {
            if (avatar == null) throw new ArgumentNullException(nameof(avatar));

            var renderers = avatar.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) throw new InvalidOperationException("The avatar contains no renderers.");
            var bounds = renderers[0].bounds;
            for (var index = 1; index < renderers.Length; index += 1) bounds.Encapsulate(renderers[index].bounds);

            ActivateFraming(avatar.transform, bounds);
            return bounds;
        }

        internal AvatarFramingState CaptureFraming()
        {
            return new AvatarFramingState(
                _hasFramedBounds,
                _framedBounds,
                _camera != null ? _camera.transform.position : Vector3.zero,
                _camera != null ? _camera.transform.rotation : Quaternion.identity,
                _camera != null ? _camera.lensShift : Vector2.zero,
                CharacterShowcaseControlEnabled,
                _showcaseAvatar,
                _showcaseAvatar != null ? _showcaseAvatar.position : Vector3.zero,
                _showcaseAvatar != null ? _showcaseAvatar.rotation : Quaternion.identity,
                _showcaseBasePosition,
                _showcaseBaseRotation,
                _framingTarget,
                _fixedCameraPosition,
                _fixedCameraRotation,
                _fixedLensShift,
                _showcaseYaw,
                _targetShowcaseYaw,
                _showcaseYawVelocity,
                _inertialYawVelocity,
                _showcasePitch,
                _targetShowcasePitch,
                _showcasePitchVelocity,
                _desktopFieldOfView,
                _camera != null ? _camera.fieldOfView : _baseVerticalFieldOfViewDegrees,
                ReferenceWindowSize,
                _floor != null && _floor.activeSelf,
                _floor != null ? _floor.transform.position : Vector3.zero,
                _floor != null ? _floor.transform.localScale : Vector3.one,
                _camera != null && _camera.orthographic,
                _camera != null ? _camera.orthographicSize : 5f,
                _camera != null ? _camera.nearClipPlane : .1f,
                _camera != null ? _camera.farClipPlane : 1000f,
                _portraitTarget);
        }

        internal void RestoreFraming(AvatarFramingState state)
        {
            EndShowcaseDrag(preserveInertia: false);
            ReferenceWindowSize = state.ReferenceWindowSize;
            _hasFramedBounds = state.HasBounds;
            _framedBounds = state.Bounds;
            _portraitTarget = state.PortraitTarget;
            CharacterShowcaseControlEnabled = state.CharacterShowcaseControlEnabled;
            _showcaseAvatar = state.ShowcaseAvatar;
            _roomMotor = _showcaseAvatar != null ? _showcaseAvatar.GetComponent<AvatarRoomMotor>() : null;
            _showcaseBasePosition = state.ShowcaseBasePosition;
            _showcaseBaseRotation = state.ShowcaseBaseRotation;
            _framingTarget = state.FramingTarget;
            _fixedCameraPosition = state.FixedCameraPosition;
            _fixedCameraRotation = state.FixedCameraRotation;
            _fixedLensShift = state.FixedLensShift;
            _showcaseYaw = state.ShowcaseYaw;
            _targetShowcaseYaw = state.TargetShowcaseYaw;
            _showcaseYawVelocity = state.ShowcaseYawVelocity;
            _inertialYawVelocity = state.InertialYawVelocity;
            _showcasePitch = state.ShowcasePitch;
            _targetShowcasePitch = state.TargetShowcasePitch;
            _showcasePitchVelocity = state.ShowcasePitchVelocity;
            _desktopFieldOfView = state.DesktopFieldOfView;
            if (_showcaseAvatar != null)
            {
                _showcaseAvatar.SetPositionAndRotation(state.ShowcasePosition, state.ShowcaseRotation);
            }
            if (_camera != null)
            {
                _camera.transform.SetPositionAndRotation(state.CameraPosition, state.CameraRotation);
                _camera.lensShift = state.CameraLensShift;
                _camera.fieldOfView = state.CameraFieldOfView;
                _camera.orthographic = state.CameraOrthographic; _camera.orthographicSize = state.CameraOrthographicSize;
                _camera.nearClipPlane = state.CameraNearClip; _camera.farClipPlane = state.CameraFarClip;
            }
            if (_floor != null)
            {
                _floor.SetActive(state.FloorActive);
                _floor.transform.position = state.FloorPosition;
                _floor.transform.localScale = state.FloorScale;
            }
            _lastScreenSize = new Vector2Int(Screen.width, Screen.height);
            UpdateSceneMode();
        }

        internal void ActivateFraming(Transform avatar, Bounds bounds, Vector3? portraitTarget = null)
        {
            if (avatar == null) throw new ArgumentNullException(nameof(avatar));
            _showcaseAvatar = avatar;
            _roomMotor = avatar.GetComponent<AvatarRoomMotor>();
            _roomMotor?.Motion?.SetSceneType(SceneType);
            _showcaseBasePosition = Vector3.up * (_roomMotor != null ? _roomMotor.StandingRootY : 0f);
            var worldOffsetToOrigin = _showcaseBasePosition - avatar.position;
            bounds.center += worldOffsetToOrigin;
            _showcaseBaseRotation = avatar.rotation;
            avatar.SetPositionAndRotation(_showcaseBasePosition, _showcaseBaseRotation);
            _framedBounds = bounds;
            _portraitTarget = portraitTarget.HasValue ? portraitTarget.Value + worldOffsetToOrigin : UniVrmAvatarLoader.MeasurePortraitTarget(avatar, bounds);
            _hasFramedBounds = true;
            ApplyFraming(bounds, resetAvatar: true);
            if (_immersive) SetPresentationModeAfterFraming();
            if (_floor != null)
            {
                _floor.SetActive(!InWorld);
                _floor.transform.position = new Vector3(0f, _roomMotor != null ? 0f : bounds.min.y - 0.006f, 0f);
                _floor.transform.localScale = Vector3.one * Mathf.Max(0.8f, bounds.size.y * 0.7f);
            }
        }

        internal void ClearFraming()
        {
            StopThirdPerson();
            _hasFramedBounds = false;
            _showcaseAvatar = null;
            _roomMotor = null;
            _hasRoomHeading = false;
            ReleaseOrbitCursor();
            ClearRemoteMoveInput();
            EndShowcaseDrag(preserveInertia: false);
            if (_floor != null) _floor.SetActive(false);
        }

        internal static void ConfigurePhysicalProjection(
            Camera camera,
            float aspect,
            float viewportCenterX = 0.5f)
        {
            if (camera == null) throw new ArgumentNullException(nameof(camera));
            aspect = Mathf.Max(0.1f, aspect);
            camera.aspect = aspect;
            camera.usePhysicalProperties = true;
            camera.gateFit = Camera.GateFitMode.None;
            camera.sensorSize = new Vector2(PhysicalSensorHeightMillimeters * aspect, PhysicalSensorHeightMillimeters);
            camera.lensShift = new Vector2(0.5f - Mathf.Clamp01(viewportCenterX), 0f);
        }

        // Developer package authoring. Render the evaluated pose offscreen
        // so desktop position, window visibility and DPI cannot crop it.
        internal void CapturePackageImages(string path)
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(path));
            Directory.CreateDirectory(folder);
            var camera = new GameObject("Portrait Camera").AddComponent<Camera>();
            var floorActive = _floor && _floor.activeSelf;
            try
            {
                if (_floor) _floor.SetActive(false);
                camera.CopyFrom(_camera);
                camera.enabled = false;
                camera.usePhysicalProperties = false;
                camera.lensShift = Vector2.zero;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.orthographic = true;
                void Render(string output, int width, int height, Vector3 center, float size)
                {
                    camera.aspect = (float)width / height;
                    camera.orthographicSize = size;
                    camera.transform.SetPositionAndRotation(center + Vector3.forward * 3f, Quaternion.Euler(0, 180, 0));
                    var texture = AvatarSpeechCapture.RenderCamera(camera, width, height, true);
                    try { File.WriteAllBytes(output, texture.EncodeToPNG()); }
                    finally { Destroy(texture); }
                }
                var bounds = _framedBounds;
                Render(path, 768, 1024, bounds.center, bounds.size.y * .57f);
                Render(Path.Combine(folder, "thumbnail.png"), 384, 384,
                    _portraitTarget + Vector3.up * bounds.size.y * .015f, bounds.size.y * .225f);
            }
            finally
            {
                if (_floor) _floor.SetActive(floorActive);
                Destroy(camera.gameObject);
            }
        }

        public void Capture(string path)
        {
            var fullPath = Path.GetFullPath(path);
            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            ScreenCapture.CaptureScreenshot(fullPath);
        }

        private void Update()
        {
            if (!_hasFramedBounds || _camera == null || _showcaseAvatar == null)
            {
                ReleaseOrbitCursor();
                EndShowcaseDrag(preserveInertia: false);
                return;
            }

            if (CharacterShowcaseControlEnabled) ReadShowcaseInput();
            if (_immersive && _immersiveControlEnabled && !LiveOutputActive && !DancePresentationActive)
                ReadImmersiveOrbitInput();
            else
                ReleaseOrbitCursor();
            AdvanceShowcaseMotion(Time.unscaledDeltaTime);
        }

        internal bool KazeRequested { get; set; } = Array.IndexOf(Environment.GetCommandLineArgs(), "--kaze") >= 0;
        private PrefabPoseDriver _renderDriver;
        internal AvatarVideoSettings Video { get; private set; } = new();

        internal void ApplyVideo(AvatarVideoSettings video)
        {
            Video = video;
            if (_camera) _camera.allowHDR = PostProcessingActive;
            SyncMaterialMode();
        }

        internal bool PostProcessingActive => isActiveAndEnabled && Video.postProcessing;

        private void OnEnable()
        {
            if (_camera) _camera.allowHDR = PostProcessingActive;
        }

        // Materials can opt out of their local tone curve when the camera grades the frame.
        private void SyncMaterialMode()
        {
            PrefabPoseDriver driver = null;
            if (isActiveAndEnabled && _hasFramedBounds && _showcaseAvatar)
                _showcaseAvatar.TryGetComponent(out driver);
            if (_renderDriver && _renderDriver != driver)
            {
                _renderDriver.KazeBaseline = false;
                _renderDriver.CameraPostProcessing = false;
            }
            _renderDriver = driver;

            if (driver)
            {
                driver.KazeBaseline = KazeRequested && _immersive && !LiveOutputActive && driver.SupportsKaze;
                driver.CameraPostProcessing = PostProcessingActive;
            }
        }

        private Light _studioSun;
        private float _previousIntensity;
        private Quaternion _previousRotation;
        private Color _previousAmbient;

        // The neutral studio used to compare the original character materials.
        // Leave an installed world's own lighting and other avatar types alone.
        private void UpdateStudioLight(bool enabled)
        {
            if (enabled && _studioSun) return;
            if (_studioSun)
            {
                _studioSun.intensity = _previousIntensity;
                _studioSun.transform.rotation = _previousRotation;
                RenderSettings.ambientLight = _previousAmbient;
                _studioSun = null;
            }
            if (!enabled || !RenderSettings.sun) return;
            _studioSun = RenderSettings.sun;
            _previousIntensity = _studioSun.intensity;
            _previousRotation = _studioSun.transform.rotation;
            _previousAmbient = RenderSettings.ambientLight;
            _studioSun.intensity = .78f;
            _studioSun.transform.rotation = Quaternion.Euler(37f, 202f, 0f);
            RenderSettings.ambientLight = Color.white * .48f;
        }

        private void LateUpdate()
        {
            UpdateStudioLight(_hasFramedBounds && _showcaseAvatar &&
                (!_immersiveBackdrop || !_immersiveBackdrop.HasActiveWorld) &&
                _showcaseAvatar.TryGetComponent<OriginalAvatarBinding>(out _));
            SyncMaterialMode();
            if (!_hasFramedBounds || _camera == null) return;
            var screenSize = new Vector2Int(Screen.width, Screen.height);
            if (screenSize != _lastScreenSize)
            {
                if (!LiveOutputActive)
                {
                    if (_desktopWindow != null) ApplyDesktopProjection();
                    else ApplyFixedCompositionAndCameraPose();
                }
                _lastScreenSize = screenSize;
            }
            var canSimulateControl = !LiveOutputActive && !DancePresentationActive;
            if (!canSimulateControl) _roomMotor?.PausePhysics();
            var steer = _immersive && _immersiveControlEnabled && canSimulateControl;
            var moveCommand = steer
                ? BuildMoveCommand(Time.unscaledDeltaTime)
                : default;
            if (InWorld && _roomMotor != null && _immersiveBackdrop.HasActiveWorld && canSimulateControl)
            {
                var local = moveCommand.Active && (_desktopWindow != null
                    ? _desktopWindow.IsForegroundWindowActive() : Application.isFocused);
                Vector3? destination = null;
                if (local && Controls.WalkTo.WasPressedThisFrame() && _camera != null &&
                    Physics.Raycast(_camera.ViewportPointToRay(new Vector3(.5f, .5f, 0f)), out var hit,
                        30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                    hit.normal.y >= .707f && hit.transform.IsChildOf(_immersiveBackdrop.ActiveWorld))
                    destination = hit.point;
                moveCommand = _roomMotor.Navigate(_immersiveBackdrop.ActiveWorld, moveCommand,
                    local && Controls.Roam.WasPressedThisFrame(), destination, Time.deltaTime);
                _roomMotor.Submit(moveCommand);
                _roomMotor.Present(Time.deltaTime);
                if (moveCommand.Active && (moveCommand.WorldDirection.sqrMagnitude > 1e-4f || _roomMotor.Sprinting || _roomMotor.Turning))
                    RecordAvatarHeading();
            }
            else if (_immersive && _roomMotor != null && canSimulateControl)
            {
                _roomMotor.ApplyInPlaceControl(Time.deltaTime, moveCommand);
                if (moveCommand.Active && moveCommand.WorldDirection.sqrMagnitude > 1e-4f)
                    RecordAvatarHeading();
            }
            AdvancePresentation(Time.unscaledDeltaTime, steer);
        }

        private void RecordAvatarHeading()
        {
            if (_showcaseAvatar == null) return;
            var relative = _showcaseAvatar.rotation * Quaternion.Inverse(_showcaseBaseRotation);
            var forward = Vector3.ProjectOnPlane(relative * Vector3.forward, Vector3.up);
            if (forward.sqrMagnitude <= 1e-6f) return;
            _roomHeadingYaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            _hasRoomHeading = true;
        }

        private void ReleaseOrbitCursor()
        {
            if (!_cursorCaptured) return;
            _cursorCaptured = false;
            var reset = new InputAxis();
            _mouseYaw.ProcessInput(ref reset, 0f, -1f);
            _mousePitch.ProcessInput(ref reset, 0f, -1f);
            Cursor.lockState = CursorLockMode.None;
        }

        private void OnDisable()
        {
            UpdateStudioLight(false);
            if (_camera) _camera.allowHDR = false;
            SyncMaterialMode();
            StopThirdPerson();
            ReleaseOrbitCursor();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) ReleaseOrbitCursor();
        }

#if UNITY_EDITOR
        internal bool PracticePaused;
#endif
        private void ReadImmersiveOrbitInput()
        {
#if UNITY_EDITOR
            if (PracticePaused) { ReleaseOrbitCursor(); return; }
#endif
            // The locked cursor stays centered. Use relative motion, including at screen edges.
            if (!Application.isFocused || (_desktopWindow != null && !_desktopWindow.IsForegroundWindowActive()))
            {
                ReleaseOrbitCursor();
                return;
            }
            if (!_cursorCaptured || Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked;
                _cursorCaptured = true;
                return; // Ignore the recentering delta.
            }
            var delta = Controls.Look.ReadValue<Vector2>();
            var yaw = delta.x * OrbitYawSensitivity;
            var pitch = -delta.y * OrbitPitchSensitivity;
            if (InWorld)
            {
                var dt = Time.unscaledDeltaTime;
                if (dt <= 0f) return;
                (yaw, pitch) = DriveRoomOrbit(yaw, pitch, dt);
            }
            var scroll = Controls.Scroll.ReadValue<float>();
            if (yaw != 0f || pitch != 0f || scroll != 0f) ApplyOrbitDelta(yaw, pitch, scroll);
        }

        internal (float yaw, float pitch) DriveRoomOrbit(float yaw, float pitch, float dt)
        {
            // Mouse deltas are displacement per frame. Cinemachine 3 drivers consume rates.
            var x = new InputAxis { Range = new Vector2(-180f, 180f), Wrap = true };
            var y = new InputAxis { Range = new Vector2(MinimumOrbitPitchDegrees, MaximumOrbitPitchDegrees), Value = _targetOrbitPitch };
            _mouseYaw.ProcessInput(ref x, yaw / dt, dt);
            _mousePitch.ProcessInput(ref y, pitch / dt, dt);
            return (x.Value, y.Value - _targetOrbitPitch);
        }

        private AvatarMoveCommand BuildMoveCommand(float dt)
        {
            var focused = _desktopWindow != null ? _desktopWindow.IsForegroundWindowActive() : Application.isFocused;
#if UNITY_EDITOR
            if (PracticePaused) focused = false;
#endif
            var input = Controls;
            var localMove = focused ? input.Move.ReadValue<Vector2>() : Vector2.zero;
            if (focused && input.WalkToggle.WasPerformedThisFrame()) _walkToggled = !_walkToggled;
            var localCtrl = focused && input.Walk.IsPressed();
            var localJump = focused && input.Jump.WasPressedThisFrame();
            var localSprint = focused && (input.Sprint.IsPressed() || input.Sprint.WasPressedThisFrame());
            var moveInput = localMove.sqrMagnitude > 1e-4f ? localMove : _remoteMove;
            if (moveInput.sqrMagnitude > .0001f && Vector2.Dot(_movementInput.normalized, moveInput.normalized) < .94f)
                _recenterYaw.CancelRecentering();
            _movementInput = moveInput;
            // Sample the same orbit that FollowAvatar will render, before the next physics tick.
            AdvanceOrbit(dt);
            var worldDirection = ResolveCameraRelativeDirection(Quaternion.Euler(0f, _orbitYaw + 180f, 0f), moveInput);
            var sprint = localSprint || _remoteSprint || _pendingSprint;
            _pendingSprint = false;
            var slowWalk = !sprint && (localCtrl || _remoteWalkHeld || _walkToggled);
            var jump = localJump || _pendingRemoteJump;
            _pendingRemoteJump = false;
            return new AvatarMoveCommand(worldDirection, sprint, slowWalk, jump, active: true, localDirection: moveInput);
        }

        private void SetPresentationModeAfterFraming()
        {
            // A replacement model owns new bounds; keep the selected view.
            _cameraTransition = false;
            AdvancePresentation(0f);
        }

        // Wafflus Player.asset / PlayerCameraRecenteringUtility. The first matching
        // inclusive pitch range wins, including the shared boundary at 80 degrees.
        internal static float RecenterTime(Vector2 input, float pitch, bool walking, float speedRatio)
        {
            if (input == Vector2.zero || input == Vector2.up) return 0f;
            var angle = Mathf.Abs(pitch);
            if (input == Vector2.down && angle < 80f) return 0f;
            var seconds = input == Vector2.down ? (walking ? 4f : .5f) : angle <= 80f ? 4f : .3f;
            return seconds / (speedRatio > 0f ? speedRatio : 1f);
        }

        private void RecenterRoomCamera(float dt)
        {
            var time = RecenterTime(_movementInput, _orbitPitch, _roomMotor?.CameraWalking == true,
                _roomMotor?.CameraSpeedRatio ?? 1f);
            _recenterYaw.Value = Mathf.Repeat(_targetOrbitYaw, 360f);
            _recenterYaw.Recentering.Enabled = time > 0f;
            _recenterYaw.Recentering.Time = time;
            _recenterYaw.UpdateRecentering(dt, _orbitInput || time <= 0f, Mathf.Repeat(CurrentAvatarYaw + 180f, 360f));
            _targetOrbitYaw += Mathf.DeltaAngle(_targetOrbitYaw, _recenterYaw.Value);
            _orbitInput = false;
        }

        private void StopThirdPerson()
        {
            if (_brain == null || !_brain.enabled) return;
            _brain.enabled = false;
            // The target is a separate scene root and may already be gone on shutdown.
            if (_cameraTarget != null) _cameraTarget.gameObject.SetActive(false);
        }

        private void FollowAvatar(Vector3 target, float distance, float fov, float dt)
        {
            if (_brain == null)
            {
                _brain = gameObject.AddComponent<CinemachineBrain>();
                _brain.UpdateMethod = CinemachineBrain.UpdateMethods.ManualUpdate;
                _cameraTarget = new GameObject("Third person target").transform;
                var rig = new GameObject("Third person camera");
                rig.SetActive(false);
                rig.transform.SetParent(_cameraTarget, false);
                _thirdPerson = rig.AddComponent<CinemachineCamera>();
                _thirdPerson.Follow = _cameraTarget;
                _follow = rig.AddComponent<CinemachineThirdPersonFollow>();
                _follow.ShoulderOffset = Vector3.zero;
                _follow.VerticalArmLength = 0f;
                _follow.Damping = new Vector3(.2f, .4f, 1f);
                _follow.AvoidObstacles = new CinemachineThirdPersonFollow.ObstacleSettings
                {
                    CollisionFilter = AvatarImmersiveBackdrop.VisibleSurfaceMask,
                    CameraRadius = .1f,
                    IgnoreTag = string.Empty,
                    DampingIntoCollision = 0f,
                    DampingFromCollision = 0f
                };
                rig.SetActive(true);
            }
            _cameraTarget.SetPositionAndRotation(target, Quaternion.Euler(_orbitPitch, _orbitYaw + 180f, 0f));
            _cameraTarget.gameObject.SetActive(true);
            _brain.enabled = true;
            _follow.AvoidObstacles.Enabled = InWorld;
            _follow.CameraDistance = distance;
            _camera.lensShift = Vector2.zero;
            _thirdPerson.Lens = LensSettings.FromCamera(_camera);
            _thirdPerson.Lens.FieldOfView = fov;
            // The scene rig has already advanced the character this frame.
            _brain.ManualUpdate(++_cameraFrame, dt);
        }

        private void AdvanceOrbit(float dt)
        {
            if (InWorld)
            {
                RecenterRoomCamera(dt);
                _orbitYaw = _targetOrbitYaw;
                _orbitPitch = _targetOrbitPitch;
                _orbitDistanceScale = Mathf.Lerp(_orbitDistanceScale, _targetOrbitDistanceScale, 4f * dt);
                return;
            }
            _orbitYaw = Mathf.SmoothDamp(_orbitYaw, _targetOrbitYaw, ref _orbitYawVelocity, OrbitSmoothTimeSeconds, Mathf.Infinity, dt);
            _orbitPitch = Mathf.SmoothDamp(_orbitPitch, _targetOrbitPitch, ref _orbitPitchVelocity, OrbitSmoothTimeSeconds, Mathf.Infinity, dt);
            _orbitDistanceScale = Mathf.SmoothDamp(_orbitDistanceScale, _targetOrbitDistanceScale, ref _orbitDistanceVelocity, OrbitSmoothTimeSeconds, Mathf.Infinity, dt);
        }

        internal void AdvancePresentation(float deltaTime, bool orbitAdvanced = false)
        {
            if (_camera == null || !_hasFramedBounds) return;
            UpdateSceneMode();
            if (!_immersive || !_immersiveControlEnabled || LiveOutputActive || DancePresentationActive ||
                _danceCameraTrack != null || _danceCameraRestoring || _danceCameraView != null)
                StopThirdPerson();
            if (_danceCameraTrack != null)
            {
                ApplyDanceCameraTrack(); return;
            }
            if (_danceCameraRestoring)
            {
                _transitionElapsed += Mathf.Max(0f, deltaTime);
                var restoring = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_transitionElapsed / .9f));
                _camera.transform.SetPositionAndRotation(Vector3.Lerp(_transitionPosition, _danceRestoreTarget.CameraPosition, restoring),
                    Quaternion.Slerp(_transitionRotation, _danceRestoreTarget.CameraRotation, restoring));
                _camera.lensShift = Vector2.Lerp(_transitionLensShift, _danceRestoreTarget.CameraLensShift, restoring);
                _camera.fieldOfView = Mathf.Lerp(_transitionFieldOfView, _danceRestoreTarget.CameraFieldOfView, restoring);
                if (_transitionElapsed >= .9f) _danceCameraRestoring = false;
                return;
            }
            if (!_immersive && _danceCameraView == null && !_cameraTransition) return;
            var offset = Quaternion.AngleAxis(-_showcasePitch, Vector3.right) * (_fixedCameraPosition - _framingTarget);
            var position = _framingTarget + offset;
            var rotation = Quaternion.LookRotation(-offset, Vector3.up);
            var lensShift = _fixedLensShift;
            var fieldOfView = _desktopFieldOfView;
            var focus = _framingTarget;
            if (_immersive || _danceCameraView != null)
            {
                var height = Mathf.Max(0.1f, _framedBounds.size.y);
                var controlling = _immersive && _immersiveControlEnabled && _danceCameraView == null && !LiveOutputActive && !DancePresentationActive;
                if (controlling)
                {
                    var dt = Mathf.Max(0f, deltaTime);
                    if (!orbitAdvanced) AdvanceOrbit(dt);
                    var preset = CameraPreset("fullbody");
                    var targetHeight = InBedroom ? Mathf.Clamp(height * .72f, .85f, 1.45f)
                        : InWorld ? 1.4f : height * preset.TargetHeight;
                    var target = new Vector3(_framedBounds.center.x, _framedBounds.min.y + targetHeight, _framedBounds.center.z) + RoomOffset;
                    fieldOfView = InBedroom ? 50f : InWorld ? RoomFov : preset.FieldOfView;
                    var baseDistance = InWorld ? RoomDistance : Mathf.Max(height * preset.VisibleHeight * .5f,
                        _framedBounds.size.x * .6f / _camera.aspect) / Mathf.Tan(fieldOfView * .5f * Mathf.Deg2Rad);
                    _cameraTransition = false;
                    FollowAvatar(target, baseDistance * _orbitDistanceScale, fieldOfView, dt);
                    return;
                }
                else
                {
                    var view = _danceCameraView ?? _cameraView;
                    var preset = CameraPreset(view);
                    var facingYaw = CurrentAvatarYaw;
                    var target = preset.PortraitWidth > 0f
                        ? _showcaseBasePosition + Quaternion.AngleAxis(facingYaw, Vector3.up) * (_portraitTarget - _showcaseBasePosition)
                        : new Vector3(_framedBounds.center.x, _framedBounds.min.y + height * preset.TargetHeight, _framedBounds.center.z);
                    target += RoomOffset;
                    focus = target;
                    var pitch = preset.Pitch;
                    fieldOfView = preset.FieldOfView;
                    var visibleHeight = height * preset.VisibleHeight;
                    var distance = visibleHeight * .5f / Mathf.Tan(fieldOfView * .5f * Mathf.Deg2Rad);
                    // Portrait shots frame the upper body, rather than fitting outstretched arms or long hair.
                    var width = preset.PortraitWidth > 0f ? Mathf.Min(_framedBounds.size.x, height * preset.PortraitWidth) : _framedBounds.size.x;
                    distance = Mathf.Max(distance, width * .6f /
                        (Mathf.Tan(fieldOfView * .5f * Mathf.Deg2Rad) * _camera.aspect));
                    var front = Quaternion.AngleAxis(facingYaw + preset.Yaw, Vector3.up) * Vector3.forward;
                    position = target + (front * Mathf.Cos(pitch * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(pitch * Mathf.Deg2Rad)) * distance;
                    rotation = Quaternion.LookRotation(target - position, Vector3.up);
                    lensShift = Vector2.zero;
                }
            }
            _transitionElapsed += Mathf.Max(0f, deltaTime);
            var duration = Mathf.Max(.05f, _transitionDuration);
            var t = _cameraTransition ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_transitionElapsed / duration)) : 1f;
            _camera.lensShift = Vector2.Lerp(_transitionLensShift, lensShift, t);
            _camera.fieldOfView = Mathf.Lerp(_transitionFieldOfView, fieldOfView, t);
            if (InBedroom && _immersiveBackdrop.HasActiveWorld)
                FrameBedroom(focus, position, rotation, t);
            else
                _camera.transform.SetPositionAndRotation(Vector3.Lerp(_transitionPosition, position, t),
                    Quaternion.Slerp(_transitionRotation, rotation, t));
            if (_transitionElapsed >= duration) _cameraTransition = false;
        }

        private void FrameBedroom(Vector3 focus, Vector3 position, Quaternion rotation, float t)
        {
            // Return from the follow camera on an arc, without flying through the actor.
            float distance = Vector3.Distance(position, focus);
            if (t < 1f)
            {
                rotation = Quaternion.Slerp(_transitionRotation, rotation, t);
                distance = Mathf.Lerp(Vector3.Distance(_transitionPosition, focus), distance, t);
            }
            var requested = rotation * Vector3.back;
            var direction = requested;
            var clearance = BedroomClearance(focus, direction, distance);
            if (clearance < distance)
            {
                // At a wall, favour a nearby unobstructed angle over a close-up of the actor's back.
                float minimum = Mathf.Min(distance, Mathf.Max(1f, distance * .72f));
                float inward = Vector3.Cross(requested, -focus).y < 0f ? -1f : 1f;
                for (int degrees = 15; clearance < minimum && degrees <= 180; degrees += 15)
                {
                    // Try the side facing open floor first, then the opposite side.
                    for (int sign = 1; sign >= -1; sign -= 2)
                    {
                        var candidate = Quaternion.AngleAxis(degrees * inward * sign, Vector3.up) * requested;
                        var room = BedroomClearance(focus, candidate, distance);
                        if (room <= clearance) continue;
                        direction = candidate;
                        clearance = room;
                        if (room >= minimum) break;
                    }
                }
                var halfHeight = distance * Mathf.Tan(.5f * Mathf.Deg2Rad * _camera.fieldOfView);
                _camera.fieldOfView = Mathf.Min(76f, 2f * Mathf.Rad2Deg * Mathf.Atan2(halfHeight, clearance));
                rotation = Quaternion.LookRotation(-direction, Vector3.up);
            }
            _camera.transform.SetPositionAndRotation(focus + direction * clearance, rotation);
        }

        private static float BedroomClearance(Vector3 focus, Vector3 direction, float distance)
        {
            return Physics.SphereCast(focus, .16f, direction, out var hit, distance,
                AvatarImmersiveBackdrop.VisibleSurfaceMask, QueryTriggerInteraction.Ignore)
                ? hit.distance : distance;
        }

        private void ReadShowcaseInput()
        {
            if (LiveOutputActive) return;
            var mousePosition = Controls.Pointer.ReadValue<Vector2>();
            if (_isDragging)
            {
                if (!Controls.Primary.IsPressed())
                {
                    EndShowcaseDrag(preserveInertia: true);
                }
                else
                {
                    var delta = mousePosition - _previousPointerPosition;
                    _previousPointerPosition = mousePosition;
                    ApplyRotationDelta(-delta.x * RotationDegreesPerPixel, Time.unscaledDeltaTime);
                    ApplyPitchDelta(GetPitchDeltaFromPointerDelta(delta.y));
                }
            }
            else if (Controls.Primary.WasPressedThisFrame()) BeginShowcaseDrag(mousePosition);
        }

        private void ApplyFraming(Bounds bounds, bool resetAvatar)
        {
            _framingTarget = new Vector3(0f, bounds.center.y + bounds.size.y * 0.015f, 0f);
            var halfHeight = Mathf.Max(bounds.extents.y, 0.5f);
            var distance = halfHeight /
                Mathf.Tan(_baseVerticalFieldOfViewDegrees * 0.5f * Mathf.Deg2Rad) *
                Mathf.Max(1f, framingDistancePadding);
            _fixedCameraPosition = _framingTarget + Vector3.forward * distance;
            _fixedCameraRotation = Quaternion.LookRotation(
                _framingTarget - _fixedCameraPosition,
                Vector3.up);
            if (resetAvatar)
            {
                _hasRoomHeading = false;
                _showcaseYaw = 0f;
                _targetShowcaseYaw = 0f;
                _showcaseYawVelocity = 0f;
                _inertialYawVelocity = 0f;
                _filteredDragVelocity = 0f;
                _showcasePitch = 0f;
                _targetShowcasePitch = 0f;
                _showcasePitchVelocity = 0f;
                ApplyShowcaseRotation();
            }
            ApplyFixedCompositionAndCameraPose();
            EndShowcaseDrag(preserveInertia: false);
            _lastScreenSize = new Vector2Int(Screen.width, Screen.height);
        }

        private void ApplyFixedCompositionAndCameraPose()
        {
            if (_desktopWindow != null)
            {
                ApplyDesktopProjection();
                ApplyShowcaseCameraPose();
                return;
            }
            var preserveView = _immersive || _cameraTransition;
            var position = _camera.transform.position;
            var rotation = _camera.transform.rotation;
            var lensShift = _camera.lensShift;
            var fov = _camera.fieldOfView;
            var screenHeight = Mathf.Max(1f, Screen.height);
            var aspect = Mathf.Max(0.1f, Screen.width / screenHeight);
            ConfigurePhysicalProjection(_camera, aspect);
            ApplyShowcaseCameraPose(force: true);
            _camera.fieldOfView = GetFieldOfViewForMagnification(
                _baseVerticalFieldOfViewDegrees,
                InitialZoomMagnification);
            var projectedBounds = GetViewportBounds(_camera, _framedBounds);
            var viewportDelta = new Vector2(1f - RightViewportMargin - projectedBounds.xMax, BottomViewportMargin - projectedBounds.yMin);
            _camera.lensShift = -viewportDelta;
            _fixedLensShift = _camera.lensShift;
            _desktopFieldOfView = _camera.fieldOfView;
            if (preserveView)
            {
                _camera.transform.SetPositionAndRotation(position, rotation);
                _camera.lensShift = lensShift;
                _camera.fieldOfView = fov;
            }
        }

        private void ApplyDesktopProjection()
        {
            var preserveView = _immersive || _cameraTransition;
            var position = _camera.transform.position;
            var rotation = _camera.transform.rotation;
            var lensShift = _camera.lensShift;
            var fov = _camera.fieldOfView;
            // The HWND covers one display. Only the camera composition changes during pan/zoom.
            ConfigurePhysicalProjection(_camera, Screen.width / Mathf.Max(1f, Screen.height));
            _camera.fieldOfView = _baseVerticalFieldOfViewDegrees;
            ApplyShowcaseCameraPose(force: true);
            var baseBounds = GetViewportBounds(_camera, _framedBounds);
            // Stop only at the camera's valid 1-degree FOV, not at a full-body
            // or screen-width fit. This also keeps a reverse scroll responsive.
            var minimumFovMagnification = Mathf.Tan(_baseVerticalFieldOfViewDegrees * .5f * Mathf.Deg2Rad)
                / Mathf.Tan(.5f * Mathf.Deg2Rad);
            _desktopHeight = Mathf.Min(_desktopHeight,
                Mathf.Max(0.05f, baseBounds.height * minimumFovMagnification));
            var magnification = _desktopHeight / Mathf.Max(0.01f, baseBounds.height);
            _camera.fieldOfView = Mathf.Max(1f,
                GetFieldOfViewForMagnification(_baseVerticalFieldOfViewDegrees, magnification));
            var projected = GetViewportBounds(_camera, _framedBounds);
            _desktopCenter = ClampDesktopCenter(_desktopCenter, projected,
                new Vector2(Screen.width, Screen.height));
            _camera.lensShift = -(new Vector2(_desktopCenter.x - projected.center.x,
                _desktopCenter.y - projected.center.y));
            _fixedLensShift = _camera.lensShift;
            _desktopFieldOfView = _camera.fieldOfView;
            if (preserveView)
            {
                _camera.transform.SetPositionAndRotation(position, rotation);
                _camera.lensShift = lensShift;
                _camera.fieldOfView = fov;
            }
        }

        internal static Vector2 ClampDesktopCenter(Vector2 center, Rect projected, Vector2 screenSize)
        {
            // Leave enough of the projected model on screen to start another drag.
            // A smaller model stays fully visible instead of being reduced to a sliver.
            var visibleX = Mathf.Min(projected.width,
                MinimumVisibleDesktopPixels / Mathf.Max(1f, screenSize.x));
            var visibleY = Mathf.Min(projected.height,
                MinimumVisibleDesktopPixels / Mathf.Max(1f, screenSize.y));
            return new Vector2(
                Mathf.Clamp(center.x,
                    visibleX - (projected.xMax - projected.center.x),
                    1f - visibleX - (projected.xMin - projected.center.x)),
                Mathf.Clamp(center.y,
                    visibleY - (projected.yMax - projected.center.y),
                    1f - visibleY - (projected.yMin - projected.center.y)));
        }

        internal static float GetFieldOfViewForMagnification(float baseFieldOfViewDegrees, float magnification)
        {
            var baseHalfAngle = Mathf.Clamp(baseFieldOfViewDegrees, 1f, 179f) * 0.5f * Mathf.Deg2Rad;
            var safeMagnification = Mathf.Max(0.0001f, magnification);
            return Mathf.Atan(Mathf.Tan(baseHalfAngle) / safeMagnification) * 2f * Mathf.Rad2Deg;
        }

        internal static Rect GetViewportBounds(Camera camera, Bounds bounds)
        {
            if (camera == null) throw new ArgumentNullException(nameof(camera));
            var minimum = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var maximum = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (var x = -1; x <= 1; x += 2)
            for (var y = -1; y <= 1; y += 2)
            for (var z = -1; z <= 1; z += 2)
            {
                var world = bounds.center + Vector3.Scale(
                    bounds.extents,
                    new Vector3(x, y, z));
                var viewport = camera.WorldToViewportPoint(world);
                minimum = Vector2.Min(minimum, viewport);
                maximum = Vector2.Max(maximum, viewport);
            }
            return Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
        }

        private float InitialZoomMagnification => Mathf.Clamp(
            initialZoomMagnification,
            MinimumZoomMagnification,
            MaximumZoomMagnification);

        private float RightViewportMargin => Mathf.Clamp01(rightViewportMargin);
        private float BottomViewportMargin => Mathf.Clamp01(bottomViewportMargin);

        internal void BeginShowcaseDragForTests()
        {
            if (!_hasFramedBounds || _showcaseAvatar == null) return;
            _isDragging = true;
            _filteredDragVelocity = 0f;
            _inertialYawVelocity = 0f;
        }

        internal void ApplyRotationDelta(float yawDegrees, float deltaTime)
        {
            if (!_hasFramedBounds || _showcaseAvatar == null) return;
            _hasRoomHeading = false;
            deltaTime = Mathf.Max(0.0001f, deltaTime);
            _targetShowcaseYaw += yawDegrees;
            var instantaneousVelocity = Mathf.Clamp(
                yawDegrees / deltaTime,
                -MaximumRotationSpeedDegreesPerSecond,
                MaximumRotationSpeedDegreesPerSecond);
            var response = 1f - Mathf.Exp(-DragVelocityResponse * deltaTime);
            _filteredDragVelocity = Mathf.Lerp(_filteredDragVelocity, instantaneousVelocity, response);
        }

        internal void ReleaseShowcaseDragForTests()
        {
            EndShowcaseDrag(preserveInertia: true);
        }

        internal void ApplyPitchDelta(float pitchDegrees)
        {
            if (!_hasFramedBounds || _camera == null) return;
            _targetShowcasePitch = Mathf.Clamp(
                _targetShowcasePitch + pitchDegrees,
                MinimumShowcasePitchDegrees,
                MaximumShowcasePitchDegrees);
        }

        internal static float GetPitchDeltaFromPointerDelta(float pointerDeltaY)
        {
            return -pointerDeltaY * VerticalRotationDegreesPerPixel;
        }

        internal void AdvanceShowcaseMotion(float deltaTime)
        {
            if (!_hasFramedBounds || _camera == null || _showcaseAvatar == null || deltaTime <= 0f) return;

            if (!_isDragging && Mathf.Abs(_inertialYawVelocity) > 0f)
            {
                var decay = Mathf.Exp(-InertiaDamping * deltaTime);
                _targetShowcaseYaw +=
                    _inertialYawVelocity * (1f - decay) / InertiaDamping;
                _inertialYawVelocity *= decay;
                if (Mathf.Abs(_inertialYawVelocity) < InertiaStopSpeedDegreesPerSecond)
                {
                    _inertialYawVelocity = 0f;
                }
            }

            _showcaseYaw = Mathf.SmoothDamp(
                _showcaseYaw,
                _targetShowcaseYaw,
                ref _showcaseYawVelocity,
                RotationSmoothTimeSeconds,
                MaximumRotationSpeedDegreesPerSecond,
                deltaTime);
            _showcasePitch = Mathf.SmoothDamp(
                _showcasePitch,
                _targetShowcasePitch,
                ref _showcasePitchVelocity,
                VerticalRotationSmoothTimeSeconds,
                Mathf.Infinity,
                deltaTime);
            ApplyShowcaseRotation();
            ApplyShowcaseCameraPose();
        }

        private void ApplyShowcaseRotation()
        {
            if (_showcaseAvatar == null) return;
            if (_immersive && _hasRoomHeading) return;
            var rotation = Quaternion.AngleAxis(_showcaseYaw, Vector3.up);
            _showcaseAvatar.rotation = rotation * _showcaseBaseRotation;
        }

        private void ApplyShowcaseCameraPose(bool force = false)
        {
            if (_camera == null) return;
            if (_danceCameraTrack != null || _danceCameraRestoring) return;
            if (!force && (_immersive || _cameraTransition)) return;
            var baseOffset = _fixedCameraPosition - _framingTarget;
            var pitchedOffset = Quaternion.AngleAxis(-_showcasePitch, Vector3.right) * baseOffset;
            var cameraPosition = _framingTarget + pitchedOffset;
            var cameraRotation = Quaternion.LookRotation(
                _framingTarget - cameraPosition,
                Vector3.up);
            _camera.transform.SetPositionAndRotation(cameraPosition, cameraRotation);
        }

        private void BeginShowcaseDrag(Vector2 mousePosition)
        {
            _isDragging = true;
            _previousPointerPosition = mousePosition;
            _filteredDragVelocity = 0f;
            _inertialYawVelocity = 0f;
        }

        private void EndShowcaseDrag(bool preserveInertia)
        {
            if (preserveInertia && _isDragging)
            {
                _inertialYawVelocity = Mathf.Clamp(
                    _filteredDragVelocity * InertiaReleaseVelocityScale,
                    -MaximumInertiaSpeedDegreesPerSecond,
                    MaximumInertiaSpeedDegreesPerSecond);
            }
            else if (!preserveInertia)
            {
                _inertialYawVelocity = 0f;
            }
            _isDragging = false;
            _filteredDragVelocity = 0f;
        }

        private void ApplyOpaqueBackdrop()
        {
            if (_transparent) return;
            if (_camera != null) _camera.backgroundColor = GetBackgroundColor();
            if (_floorMaterial != null) _floorMaterial.color = GetFloorColor();
        }

        private void EnsureOpaqueFloor()
        {
            if (_transparent || _floor != null) return;
            _floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            _floor.name = "Avatar Floor";
            var collider = _floor.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            var shader = Shader.Find("Universal Render Pipeline/Lit")
                ?? throw new InvalidOperationException("URP Lit shader was not found.");
            _floorMaterial = new Material(shader) { color = GetFloorColor() };
            _floor.GetComponent<Renderer>().sharedMaterial = _floorMaterial;
            _floor.SetActive(false);
        }

        private static Color GetBackgroundColor() => new Color(0.91f, 0.915f, 0.96f, 1f);

        private static Color GetFloorColor() => new Color(0.78f, 0.79f, 0.86f);

        private void OnDestroy()
        {
            _controls?.Dispose();
            if (_cameraTarget != null)
            {
                if (Application.isPlaying) Destroy(_cameraTarget.gameObject);
                else DestroyImmediate(_cameraTarget.gameObject);
            }
            if (_floorMaterial != null) Destroy(_floorMaterial);
            if (_floor != null) Destroy(_floor);
        }

        internal readonly struct AvatarFramingState
        {
            public AvatarFramingState(
                bool hasBounds,
                Bounds bounds,
                Vector3 cameraPosition,
                Quaternion cameraRotation,
                Vector2 cameraLensShift,
                bool characterShowcaseControlEnabled,
                Transform showcaseAvatar,
                Vector3 showcasePosition,
                Quaternion showcaseRotation,
                Vector3 showcaseBasePosition,
                Quaternion showcaseBaseRotation,
                Vector3 framingTarget,
                Vector3 fixedCameraPosition,
                Quaternion fixedCameraRotation,
                Vector2 fixedLensShift,
                float showcaseYaw,
                float targetShowcaseYaw,
                float showcaseYawVelocity,
                float inertialYawVelocity,
                float showcasePitch,
                float targetShowcasePitch,
                float showcasePitchVelocity,
                float desktopFieldOfView,
                float cameraFieldOfView,
                Vector2 referenceWindowSize,
                bool floorActive,
                Vector3 floorPosition,
                Vector3 floorScale,
                bool cameraOrthographic = false,
                float cameraOrthographicSize = 5f,
                float cameraNearClip = .1f,
                float cameraFarClip = 1000f,
                Vector3 portraitTarget = default)
            {
                HasBounds = hasBounds;
                Bounds = bounds;
                CameraPosition = cameraPosition;
                CameraRotation = cameraRotation;
                CameraLensShift = cameraLensShift;
                CharacterShowcaseControlEnabled = characterShowcaseControlEnabled;
                ShowcaseAvatar = showcaseAvatar;
                ShowcasePosition = showcasePosition;
                ShowcaseRotation = showcaseRotation;
                ShowcaseBasePosition = showcaseBasePosition;
                ShowcaseBaseRotation = showcaseBaseRotation;
                FramingTarget = framingTarget;
                FixedCameraPosition = fixedCameraPosition;
                FixedCameraRotation = fixedCameraRotation;
                FixedLensShift = fixedLensShift;
                ShowcaseYaw = showcaseYaw;
                TargetShowcaseYaw = targetShowcaseYaw;
                ShowcaseYawVelocity = showcaseYawVelocity;
                InertialYawVelocity = inertialYawVelocity;
                ShowcasePitch = showcasePitch;
                TargetShowcasePitch = targetShowcasePitch;
                ShowcasePitchVelocity = showcasePitchVelocity;
                DesktopFieldOfView = desktopFieldOfView;
                CameraFieldOfView = cameraFieldOfView;
                ReferenceWindowSize = referenceWindowSize;
                FloorActive = floorActive;
                FloorPosition = floorPosition;
                FloorScale = floorScale;
                CameraOrthographic = cameraOrthographic; CameraOrthographicSize = cameraOrthographicSize;
                CameraNearClip = cameraNearClip; CameraFarClip = cameraFarClip;
                PortraitTarget = portraitTarget;
            }

            public bool HasBounds { get; }
            public Bounds Bounds { get; }
            public Vector3 CameraPosition { get; }
            public Quaternion CameraRotation { get; }
            public Vector2 CameraLensShift { get; }
            public bool CharacterShowcaseControlEnabled { get; }
            public Transform ShowcaseAvatar { get; }
            public Vector3 ShowcasePosition { get; }
            public Quaternion ShowcaseRotation { get; }
            public Vector3 ShowcaseBasePosition { get; }
            public Quaternion ShowcaseBaseRotation { get; }
            public Vector3 FramingTarget { get; }
            public Vector3 FixedCameraPosition { get; }
            public Quaternion FixedCameraRotation { get; }
            public Vector2 FixedLensShift { get; }
            public float ShowcaseYaw { get; }
            public float TargetShowcaseYaw { get; }
            public float ShowcaseYawVelocity { get; }
            public float InertialYawVelocity { get; }
            public float ShowcasePitch { get; }
            public float TargetShowcasePitch { get; }
            public float ShowcasePitchVelocity { get; }
            public float CameraFieldOfView { get; }
            public float DesktopFieldOfView { get; }
            public Vector2 ReferenceWindowSize { get; }
            public bool FloorActive { get; }
            public Vector3 FloorPosition { get; }
            public Vector3 FloorScale { get; }
            public bool CameraOrthographic { get; }
            public float CameraOrthographicSize { get; }
            public float CameraNearClip { get; }
            public float CameraFarClip { get; }
            public Vector3 PortraitTarget { get; }
        }
    }
}
