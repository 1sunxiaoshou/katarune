using System;
using UnityEngine;

namespace Katarune.Avatar
{
    public sealed partial class AvatarSceneRig
    {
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
            _portraitTarget = portraitTarget.HasValue ? portraitTarget.Value + worldOffsetToOrigin : AvatarModelGeometry.MeasurePortraitTarget(avatar, bounds);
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
            _orbit.Stop();
            _hasFramedBounds = false;
            _showcaseAvatar = null;
            _roomMotor = null;
            _hasRoomHeading = false;
            ReleaseOrbitCursor();
            ClearRemoteMoveInput();
            EndShowcaseDrag(preserveInertia: false);
            if (_floor != null) _floor.SetActive(false);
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
            _desktop.Project(_camera, _framedBounds, _baseVerticalFieldOfViewDegrees);
            _fixedLensShift = _camera.lensShift;
            _desktopFieldOfView = _camera.fieldOfView;
            if (preserveView)
            {
                _camera.transform.SetPositionAndRotation(position, rotation);
                _camera.lensShift = lensShift;
                _camera.fieldOfView = fov;
            }
        }
    }
}
