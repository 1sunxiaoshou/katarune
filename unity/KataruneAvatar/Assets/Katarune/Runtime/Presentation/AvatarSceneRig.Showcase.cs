using System;
using UnityEngine;

namespace Katarune.Avatar
{
    public sealed partial class AvatarSceneRig
    {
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
            if (_danceCamera.Track != null || _danceCamera.Restoring) return;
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
    }
}
