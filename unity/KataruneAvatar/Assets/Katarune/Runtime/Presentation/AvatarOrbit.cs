using System;
using UnityEngine;
using Unity.Cinemachine;

namespace Katarune.Avatar
{
    internal sealed class AvatarOrbit : IDisposable
    {
        // Keep a horizontal component for camera-relative movement at the poles.
        private const float MinimumOrbitPitchDegrees = -89f;
        private const float MaximumOrbitPitchDegrees = 89f;
        private const float MinimumOrbitDistanceScale = 0.25f;
        private const float MaximumOrbitDistanceScale = 2.6f;
        private const float OrbitSmoothTimeSeconds = 0.045f;

        private float _orbitYaw, _targetOrbitYaw, _orbitYawVelocity;
        private float _orbitPitch, _targetOrbitPitch, _orbitPitchVelocity;
        private float _orbitDistanceScale = 1f, _targetOrbitDistanceScale = 1f, _orbitDistanceVelocity;
        private CinemachineBrain _brain;
        private CinemachineCamera _thirdPerson;
        private CinemachineThirdPersonFollow _follow;
        private Transform _cameraTarget;
        private int _cameraFrame;
        private DefaultInputAxisDriver _mouseYaw = new() { AccelTime = .8f, DecelTime = .25f };
        private DefaultInputAxisDriver _mousePitch = new() { AccelTime = .8f, DecelTime = .05f };
        private InputAxis _recenterYaw = new() { Range = new Vector2(0f, 360f), Wrap = true };
        private bool _orbitInput;

        internal float Yaw => _orbitYaw;
        internal void SetDistance(float scale) => _orbitDistanceScale = _targetOrbitDistanceScale = scale;
        internal void CancelRecentering() => _recenterYaw.CancelRecentering();

        internal void Reset(float yaw, float pitch, float scale)
        {
            _orbitYaw = _targetOrbitYaw = yaw;
            _orbitPitch = _targetOrbitPitch = pitch;
            SetDistance(scale);
            _orbitYawVelocity = _orbitPitchVelocity = _orbitDistanceVelocity = 0f;
        }

        internal void Aim(float yaw, float pitch, float scale)
        {
            _targetOrbitYaw = _orbitYaw + Mathf.DeltaAngle(_orbitYaw, yaw);
            _targetOrbitPitch = pitch;
            _targetOrbitDistanceScale = scale;
        }

        internal void Apply(float yawDeltaDegrees, float pitchDeltaDegrees, float scrollDelta, bool world, float roomDistance)
        {
            _orbitInput |= yawDeltaDegrees != 0f || pitchDeltaDegrees != 0f;
            _targetOrbitYaw += yawDeltaDegrees;
            _targetOrbitPitch = Mathf.Clamp(_targetOrbitPitch + pitchDeltaDegrees, MinimumOrbitPitchDegrees, MaximumOrbitPitchDegrees);
            if (Mathf.Abs(scrollDelta) > 1e-4f)
            {
                _targetOrbitDistanceScale = world
                    ? Mathf.Clamp(_targetOrbitDistanceScale - scrollDelta / roomDistance, 1f / roomDistance, 1f)
                    : Mathf.Clamp(
                    _targetOrbitDistanceScale * Mathf.Pow(0.88f, scrollDelta),
                    MinimumOrbitDistanceScale,
                    MaximumOrbitDistanceScale);
            }
        }

        internal void ResetInput()
        {
            var reset = new InputAxis();
            _mouseYaw.ProcessInput(ref reset, 0f, -1f);
            _mousePitch.ProcessInput(ref reset, 0f, -1f);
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

        private void RecenterRoomCamera(float dt, Vector2 input, float avatarYaw, bool walking, float speedRatio)
        {
            var time = RecenterTime(input, _orbitPitch, walking, speedRatio);
            _recenterYaw.Value = Mathf.Repeat(_targetOrbitYaw, 360f);
            _recenterYaw.Recentering.Enabled = time > 0f;
            _recenterYaw.Recentering.Time = time;
            _recenterYaw.UpdateRecentering(dt, _orbitInput || time <= 0f, Mathf.Repeat(avatarYaw + 180f, 360f));
            _targetOrbitYaw += Mathf.DeltaAngle(_targetOrbitYaw, _recenterYaw.Value);
            _orbitInput = false;
        }

        internal void Stop()
        {
            if (_brain == null || !_brain.enabled) return;
            _brain.enabled = false;
            // The target is a separate scene root and may already be gone on shutdown.
            if (_cameraTarget != null) _cameraTarget.gameObject.SetActive(false);
        }

        internal void Follow(Camera camera, Vector3 target, float distance, float fov, float dt, bool world)
        {
            if (_brain == null)
            {
                _brain = camera.gameObject.AddComponent<CinemachineBrain>();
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
            _follow.AvoidObstacles.Enabled = world;
            _follow.CameraDistance = distance * _orbitDistanceScale;
            camera.lensShift = Vector2.zero;
            _thirdPerson.Lens = LensSettings.FromCamera(camera);
            _thirdPerson.Lens.FieldOfView = fov;
            // The scene rig has already advanced the character this frame.
            _brain.ManualUpdate(++_cameraFrame, dt);
        }

        internal void Advance(float dt, bool world, Vector2 input, float avatarYaw, bool walking, float speedRatio)
        {
            if (world)
            {
                RecenterRoomCamera(dt, input, avatarYaw, walking, speedRatio);
                _orbitYaw = _targetOrbitYaw;
                _orbitPitch = _targetOrbitPitch;
                _orbitDistanceScale = Mathf.Lerp(_orbitDistanceScale, _targetOrbitDistanceScale, 4f * dt);
                return;
            }
            _orbitYaw = Mathf.SmoothDamp(_orbitYaw, _targetOrbitYaw, ref _orbitYawVelocity, OrbitSmoothTimeSeconds, Mathf.Infinity, dt);
            _orbitPitch = Mathf.SmoothDamp(_orbitPitch, _targetOrbitPitch, ref _orbitPitchVelocity, OrbitSmoothTimeSeconds, Mathf.Infinity, dt);
            _orbitDistanceScale = Mathf.SmoothDamp(_orbitDistanceScale, _targetOrbitDistanceScale, ref _orbitDistanceVelocity, OrbitSmoothTimeSeconds, Mathf.Infinity, dt);
        }

        public void Dispose()
        {
            if (_cameraTarget != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_cameraTarget.gameObject);
                else UnityEngine.Object.DestroyImmediate(_cameraTarget.gameObject);
            }
        }
    }
}
