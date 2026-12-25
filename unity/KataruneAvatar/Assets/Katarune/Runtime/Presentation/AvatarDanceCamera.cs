using UnityEngine;

namespace Katarune.Avatar
{
    internal sealed class AvatarDanceCamera
    {
        internal AvatarDanceCameraTrack Track;
        internal string View;
        internal float Time;
        internal bool Restoring { get; private set; }
        private AvatarFramingState _target;
        private Vector3 _position;
        private Quaternion _rotation;
        private Vector2 _shift;
        private float _fieldOfView, _elapsed;

        internal void Clear()
        {
            Track = null;
            View = null;
            Restoring = false;
            _target = default;
        }

        internal void BeginRestore(Camera camera, AvatarFramingState target)
        {
            Clear();
            _position = camera.transform.position;
            _rotation = camera.transform.rotation;
            _shift = camera.lensShift;
            _fieldOfView = camera.fieldOfView;
            _target = target;
            _elapsed = 0;
            Restoring = true;
        }

        internal bool Advance(Camera camera, float deltaTime)
        {
            if (!Restoring) return false;
            _elapsed += Mathf.Max(0f, deltaTime);
            var t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_elapsed / .9f));
            camera.transform.SetPositionAndRotation(Vector3.Lerp(_position, _target.CameraPosition, t),
                Quaternion.Slerp(_rotation, _target.CameraRotation, t));
            camera.lensShift = Vector2.Lerp(_shift, _target.CameraLensShift, t);
            camera.fieldOfView = Mathf.Lerp(_fieldOfView, _target.CameraFieldOfView, t);
            if (_elapsed >= .9f) Restoring = false;
            return true;
        }

        internal void ApplyTrack(Camera camera, Bounds bounds, Vector3 position, Vector3 roomOffset, float avatarYaw)
        {
            var sample = Track.SampleAt(Time);
            var scale = Track.ReferenceHeight > 0 ? bounds.size.y / Track.ReferenceHeight : 1f;
            var origin = new Vector3(position.x, bounds.min.y, position.z) + roomOffset;
            var yaw = Quaternion.AngleAxis(avatarYaw, Vector3.up);
            camera.transform.SetPositionAndRotation(origin + yaw * (sample.Position * scale), yaw * sample.Rotation);
            camera.lensShift = Vector2.zero; camera.fieldOfView = sample.FieldOfView;
            camera.orthographic = sample.Orthographic; camera.orthographicSize = sample.OrthographicSize * scale;
            camera.nearClipPlane = sample.NearClip * scale; camera.farClipPlane = sample.FarClip * scale;
        }
    }
}
