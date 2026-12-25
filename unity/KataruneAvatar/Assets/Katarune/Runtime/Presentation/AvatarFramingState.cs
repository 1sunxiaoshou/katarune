using UnityEngine;

namespace Katarune.Avatar
{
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
