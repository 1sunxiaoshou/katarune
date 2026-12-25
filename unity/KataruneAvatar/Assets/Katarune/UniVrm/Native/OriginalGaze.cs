using UnityEngine;
using Channel = Katarune.Avatar.KataruneCharacter.Channel;

namespace Katarune.Avatar
{
    // Native clips write the original local bone axes. Convert the gaze layer
    // from avatar space once per joint without normalizing the skeleton itself.
    internal sealed class OriginalGaze
    {
        private sealed class Joint
        {
            internal readonly Transform Bone;
            internal readonly Quaternion InverseBind;
            private readonly Quaternion _bind;
            private Quaternion _animated, _applied;
            private bool _ownsRotation;

            internal Joint(Transform root, Transform bone)
            {
                Bone = bone;
                _bind = Quaternion.Inverse(root.rotation) * bone.rotation;
                InverseBind = Quaternion.Inverse(_bind);
            }

            internal void Rotate(Quaternion delta)
            {
                _animated = Bone.localRotation;
                Bone.localRotation = _animated * (InverseBind * delta * _bind);
                _applied = Bone.localRotation;
                _ownsRotation = true;
            }

            internal void Restore()
            {
                // Do not overwrite an animation or a new owner of the joint.
                if (_ownsRotation && Bone && Bone.localRotation.Equals(_applied))
                    Bone.localRotation = _animated;
                _ownsRotation = false;
            }
        }

        private static readonly UniVRM10.ExpressionKey Left = PrefabFace.Key(Channel.LookLeft);
        private static readonly UniVRM10.ExpressionKey Right = PrefabFace.Key(Channel.LookRight);
        private static readonly UniVRM10.ExpressionKey Up = PrefabFace.Key(Channel.LookUp);
        private static readonly UniVRM10.ExpressionKey Down = PrefabFace.Key(Channel.LookDown);
        private readonly Transform _root;
        private readonly Joint _head, _neck, _left, _right;
        private readonly Vector2 _range;

        internal OriginalGaze(Transform root, Transform head, Transform neck, KataruneCharacter config)
        {
            _root = root;
            _head = new Joint(root, head);
            if (neck) _neck = new Joint(root, neck);
            if (!config || !config.leftEyePivot || !config.rightEyePivot) return;
            _left = new Joint(root, config.leftEyePivot);
            _right = new Joint(root, config.rightEyePivot);
            _range = config.eyeRange;
        }

        internal Vector3 Origin => _left == null ? _head.Bone.position : (_left.Bone.position + _right.Bone.position) * .5f;

        internal void Restore()
        {
            _left?.Restore();
            _right?.Restore();
            _head.Restore();
            _neck?.Restore();
        }

        internal void Apply(AvatarPoseFrame frame, AvatarVrmAnimationTracks tracks, bool dance)
        {
            Restore();
            // Dedicated performances animate the pupil pivots themselves.
            if (tracks?.AuthoredGaze == true) return;
            if (!TryAuthoredEyes(tracks, out var eyes))
            {
                if (dance || !frame.TrackingActive) return;
                var headYaw = AvatarCoordinateSpace.ViewportYawToAvatarYaw(frame.HeadGaze.x);
                var headGaze = new Vector3(-frame.HeadGaze.y * .7f, headYaw * .65f, 0f);
                var neckGaze = new Vector3(-frame.HeadGaze.y * .3f, headYaw * .35f, 0f);
                var head = Quaternion.Euler(Vector3.Lerp(headGaze, frame.HeadEuler, frame.ProceduralBodyWeight));
                var neck = Quaternion.Euler(Vector3.Lerp(neckGaze, frame.NeckEuler, frame.ProceduralBodyWeight));
                _neck?.Rotate(neck);
                _head.Rotate(_neck == null ? neck * head : head);
                if (_left == null) return;

                // Subtract the actual animated head pose, including roll and
                // neck follow. The coordinator already split the target in two.
                var target = Quaternion.Euler(-frame.GazePitch - frame.HeadGaze.y,
                    AvatarCoordinateSpace.ViewportYawToAvatarYaw(frame.GazeYaw) + headYaw, 0f) * Vector3.forward;
                var face = Quaternion.Inverse(_root.rotation) * _head.Bone.rotation * _head.InverseBind;
                var local = Quaternion.Inverse(face) * target;
                eyes = new Vector2(Mathf.Atan2(local.x, local.z), Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f))) * Mathf.Rad2Deg;
            }
            if (_left == null) return;
            var delta = Quaternion.Euler(-Mathf.Clamp(eyes.y, -_range.y, _range.y),
                Mathf.Clamp(eyes.x, -_range.x, _range.x), 0f);
            _left.Rotate(delta);
            _right.Rotate(delta);
        }

        private bool TryAuthoredEyes(AvatarVrmAnimationTracks tracks, out Vector2 eyes)
        {
            eyes = Vector2.zero;
            if (tracks == null) return false;
            if (tracks.LookAt is Vector2 gaze) { eyes = gaze; return true; }
            var expressions = tracks.Expressions;
            var present = expressions.TryGetValue(Left, out var left) | expressions.TryGetValue(Right, out var right) |
                expressions.TryGetValue(Up, out var up) | expressions.TryGetValue(Down, out var down);
            eyes = new Vector2(right - left, up - down) * _range;
            return present;
        }
    }
}
