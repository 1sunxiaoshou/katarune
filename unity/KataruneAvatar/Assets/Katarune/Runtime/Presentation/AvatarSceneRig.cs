using System;
using UnityEngine;

namespace Katarune.Avatar
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed partial class AvatarSceneRig : MonoBehaviour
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
        private readonly AvatarDesktopProjection _desktop = new();
        private const float OrbitYawSensitivity = .16f;
        private const float OrbitPitchSensitivity = .1f;
        private bool _immersive, _cameraTransition;
        private float _transitionDuration = .9f;
        private bool _immersiveControlEnabled;
        private bool _cursorCaptured;
        private readonly AvatarOrbit _orbit = new();
        private bool _hasRoomHeading;
        private float _roomHeadingYaw;
        private readonly AvatarMovementInput _movement = new();
        private AvatarInput _controls;
        internal AvatarInput Controls => _controls ??= new AvatarInput();
        private Vector2 _movementInput;
        internal bool ImmersiveControlEnabled => _immersiveControlEnabled;
        internal bool CursorCaptured => _cursorCaptured;
        internal bool WalkToggled => _movement.WalkToggled;
        private float CurrentAvatarYaw => _immersive && _hasRoomHeading ? _roomHeadingYaw : _showcaseYaw;
        private bool CanCaptureScenePointer => _desktopWindow == null || !_desktopWindow.IsClickThrough;
        private string _cameraView = "center";
        private readonly AvatarDanceCamera _danceCamera = new();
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
                _orbit.SetDistance(DefaultOrbitScale);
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
        private bool _liveOutputActive;
        internal bool LiveOutputActive
        {
            get => _liveOutputActive;
            set { _liveOutputActive = value; if (value) _movement.Suspend(); }
        }
        internal string CameraView => _cameraView;
        internal string EffectiveCameraView => _danceCamera.Track != null ? "track" : _danceCamera.View ?? _cameraView;
        private bool _dancePresentationActive;
        internal bool DancePresentationActive
        {
            get => _dancePresentationActive;
            set { _dancePresentationActive = value; if (value) _movement.Suspend(); }
        }
        internal bool DanceCameraRestoring => _danceCamera.Restoring;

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
            _orbit.Stop();
            ReleaseOrbitCursor();
            Controls.EnablePlayer(next);
            if (!next) _roomMotor?.StopNavigation();
            ClearRemoteMoveInput();
            if (next)
            {
                var preset = CameraPreset(_cameraView);
                _orbit.Reset(CurrentAvatarYaw + 180f, Mathf.Max(preset.Pitch, 10f), DefaultOrbitScale);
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
            _movement.Receive(JsonUtility.FromJson<AvatarMovementInput.Remote>(json),
                _immersive && _immersiveControlEnabled && !LiveOutputActive && !DancePresentationActive);
        }

        private void ClearRemoteMoveInput()
        {
            _movement.Clear();
            _orbit.CancelRecentering();
            _movementInput = Vector2.zero;
        }

        internal void ApplyOrbitDelta(float yawDeltaDegrees, float pitchDeltaDegrees, float scrollDelta = 0f)
        {
            if (!_immersive || !_immersiveControlEnabled) return;
            _cameraTransition = false;
            _orbit.Apply(yawDeltaDegrees, pitchDeltaDegrees, scrollDelta, InWorld, RoomDistance);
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
                _movement.ResetWalk();
                Controls.EnablePlayer(false);
                ClearRemoteMoveInput();
                _roomMotor?.StopManualMotion();
                ApplyShowcaseRotation();
            }
            else if (immersive && changedView && _immersiveControlEnabled)
            {
                var preset = CameraPreset(cameraView);
                _orbit.Aim(CurrentAvatarYaw + 180f, Mathf.Max(preset.Pitch, 4f), DefaultOrbitScale);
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
            if (_danceCamera.View == view) return;
            _danceCamera.View = view;
            if (_camera == null || !_hasFramedBounds) return;
            _transitionPosition = _camera.transform.position; _transitionRotation = _camera.transform.rotation;
            _transitionLensShift = _camera.lensShift; _transitionFieldOfView = _camera.fieldOfView;
            _transitionElapsed = 0f; _cameraTransition = true;
        }
        internal void RestoreDanceCamera(AvatarFramingState framing)
        {
            _danceCamera.Clear();
            _cameraTransition = false;
            // Releasing the old dance after a commit must not attach its retired
            // model or room motor to the newly active camera.
            if (framing.ShowcaseAvatar == _showcaseAvatar) RestoreFraming(framing);
            else if (_hasFramedBounds) AdvancePresentation(0f);
        }
        internal void SetDanceCameraTrack(AvatarDanceCameraTrack track, float seconds)
        {
            _danceCamera.Track = track; _danceCamera.Time = seconds; _cameraTransition = false;
            ApplyDanceCameraTrack();
        }
        private void ApplyDanceCameraTrack()
        {
            if (_danceCamera.Track == null || _camera == null || !_hasFramedBounds) return;
            _danceCamera.ApplyTrack(_camera, _framedBounds, _showcaseBasePosition, RoomOffset, CurrentAvatarYaw);
        }

        internal void BeginDanceCameraRestore(AvatarFramingState framing)
        {
            _danceCamera.Track = null;
            if (_camera == null || !_hasFramedBounds) { RestoreDanceCamera(framing); return; }
            _danceCamera.BeginRestore(_camera, framing);
            RestoreFraming(framing);
            SetCharacterShowcaseControlEnabled(false);
            _danceCamera.Advance(_camera, 0f);
            _cameraTransition = false;
        }

        private AvatarWindow _desktopWindow;
        public Vector2 ReferenceWindowSize { get; private set; } = new Vector2(0.3f, 0.8f);
        internal float DesktopYaw => _targetShowcaseYaw;
        internal float DesktopPitch => _targetShowcasePitch;
        internal Vector2 DesktopCenter => _desktop.Center;
        internal float DesktopHeight => _desktop.Height;
        internal void SetDesktopPlacement(float x, float y, float height)
        {
            if (DancePresentationActive) return;
            if (!_desktop.Place(x, y, height)) return;
            if (_hasFramedBounds && _camera != null) ApplyDesktopProjection();
        }
        internal void MoveDesktopByPixels(float deltaX, float deltaY)
        {
            SetDesktopPlacement(_desktop.Center.x + deltaX / Mathf.Max(1, Screen.width),
                _desktop.Center.y - deltaY / Mathf.Max(1, Screen.height), _desktop.Height);
        }
        internal void ZoomDesktop(float scroll)
        {
            SetDesktopPlacement(_desktop.Center.x, _desktop.Center.y,
                _desktop.Height * Mathf.Pow(1.08f, scroll));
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
        internal void CapturePackageImages(string path) =>
            AvatarSceneCapture.Portrait(path, _camera, _floor, _framedBounds, _portraitTarget);

        public void Capture(string path) => AvatarSceneCapture.Screen(path);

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
        // Only the native transparent swap chain is composited by DWM. Captures and live textures
        // keep their existing alpha convention, even when rendered by this same camera.
        internal bool DesktopOutput => Application.platform == RuntimePlatform.WindowsPlayer &&
            isActiveAndEnabled && _transparent && !_immersive && !LiveOutputActive && _camera && !_camera.targetTexture;
        internal bool NeedsDistortionVectors => isActiveAndEnabled && _renderDriver && _renderDriver.NeedsDistortionVectors;
        internal bool NeedsCharacterMaterialID => isActiveAndEnabled && _renderDriver && _renderDriver.NeedsCharacterMaterialID;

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
                _renderDriver.OriginalStudioActive = false;
            }
            _renderDriver = driver;

            if (driver)
            {
                driver.KazeBaseline = KazeRequested && _immersive && !LiveOutputActive && driver.SupportsKaze;
                driver.CameraPostProcessing = PostProcessingActive;
                driver.OriginalStudioActive = OriginalStudioActive;
            }
        }

        private readonly AvatarStudioLight _studioLight = new();
        internal bool OriginalStudioActive => _studioLight.Active;

        private void LateUpdate()
        {
            _studioLight.SetEnabled(_hasFramedBounds && _showcaseAvatar &&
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
            _orbit.ResetInput();
            Cursor.lockState = CursorLockMode.None;
        }

        private void OnDisable()
        {
            _studioLight.SetEnabled(false);
            if (_camera) _camera.allowHDR = false;
            SyncMaterialMode();
            _orbit.Stop();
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
            => _orbit.DriveRoomOrbit(yaw, pitch, dt);

        private AvatarMoveCommand BuildMoveCommand(float dt)
        {
            var focused = _desktopWindow != null ? _desktopWindow.IsForegroundWindowActive() : Application.isFocused;
#if UNITY_EDITOR
            if (PracticePaused) focused = false;
#endif
            var input = Controls;
            var frame = _movement.Sample(focused ? input.Move.ReadValue<Vector2>() : Vector2.zero,
                focused && (input.Sprint.IsPressed() || input.Sprint.WasPressedThisFrame()),
                focused && input.Walk.IsPressed(), focused && input.WalkToggle.WasPerformedThisFrame(),
                focused && input.Jump.WasPressedThisFrame());
            var moveInput = frame.direction;
            if (moveInput.sqrMagnitude > .0001f && Vector2.Dot(_movementInput.normalized, moveInput.normalized) < .94f)
                _orbit.CancelRecentering();
            _movementInput = moveInput;
            // Sample the same orbit that FollowAvatar will render, before the next physics tick.
            AdvanceOrbit(dt);
            var worldDirection = ResolveCameraRelativeDirection(Quaternion.Euler(0f, _orbit.Yaw + 180f, 0f), moveInput);
            return new AvatarMoveCommand(worldDirection, frame.sprint, frame.walk, frame.jump, active: true, localDirection: moveInput);
        }

        private void SetPresentationModeAfterFraming()
        {
            // A replacement model owns new bounds; keep the selected view.
            _cameraTransition = false;
            AdvancePresentation(0f);
        }

        internal static float RecenterTime(Vector2 input, float pitch, bool walking, float speedRatio)
            => AvatarOrbit.RecenterTime(input, pitch, walking, speedRatio);

        private void AdvanceOrbit(float dt) =>
            _orbit.Advance(dt, InWorld, _movementInput, CurrentAvatarYaw,
                _roomMotor?.CameraWalking == true, _roomMotor?.CameraSpeedRatio ?? 1f);

        internal void AdvancePresentation(float deltaTime, bool orbitAdvanced = false)
        {
            if (_camera == null || !_hasFramedBounds) return;
            UpdateSceneMode();
            if (!_immersive || !_immersiveControlEnabled || LiveOutputActive || DancePresentationActive ||
                _danceCamera.Track != null || _danceCamera.Restoring || _danceCamera.View != null)
                _orbit.Stop();
            if (_danceCamera.Track != null)
            {
                ApplyDanceCameraTrack(); return;
            }
            if (_danceCamera.Advance(_camera, deltaTime)) return;
            if (!_immersive && _danceCamera.View == null && !_cameraTransition) return;
            var offset = Quaternion.AngleAxis(-_showcasePitch, Vector3.right) * (_fixedCameraPosition - _framingTarget);
            var position = _framingTarget + offset;
            var rotation = Quaternion.LookRotation(-offset, Vector3.up);
            var lensShift = _fixedLensShift;
            var fieldOfView = _desktopFieldOfView;
            var focus = _framingTarget;
            if (_immersive || _danceCamera.View != null)
            {
                var height = Mathf.Max(0.1f, _framedBounds.size.y);
                var controlling = _immersive && _immersiveControlEnabled && _danceCamera.View == null && !LiveOutputActive && !DancePresentationActive;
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
                    _orbit.Follow(_camera, target, baseDistance, fieldOfView, dt, InWorld);
                    return;
                }
                else
                {
                    var view = _danceCamera.View ?? _cameraView;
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

        internal static Vector2 ClampDesktopCenter(Vector2 center, Rect projected, Vector2 screenSize) =>
            AvatarDesktopProjection.ClampDesktopCenter(center, projected, screenSize);
        internal static float GetFieldOfViewForMagnification(float fieldOfView, float magnification) =>
            AvatarDesktopProjection.GetFieldOfViewForMagnification(fieldOfView, magnification);
        internal static Rect GetViewportBounds(Camera camera, Bounds bounds) =>
            AvatarDesktopProjection.GetViewportBounds(camera, bounds);

        private float InitialZoomMagnification => Mathf.Clamp(
            initialZoomMagnification,
            MinimumZoomMagnification,
            MaximumZoomMagnification);

        private float RightViewportMargin => Mathf.Clamp01(rightViewportMargin);
        private float BottomViewportMargin => Mathf.Clamp01(bottomViewportMargin);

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
            _orbit.Dispose();
            if (_floorMaterial != null) Destroy(_floorMaterial);
            if (_floor != null) Destroy(_floor);
        }
    }
}
