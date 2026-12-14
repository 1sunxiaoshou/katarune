using UnityEngine;

namespace Katarune.Avatar
{
    // Only the active package's declared walk loop can move the body.
    // The model owns the controller, so a failed switch can't leave a second collider behind.
    [DisallowMultipleComponent]
    internal sealed class AvatarRoomMotor : MonoBehaviour
    {
        private PackageMotionInstance _motion;
        private CharacterController _controller;
        internal float StandingRootY { get; private set; }

        internal void Configure(PackageMotionInstance motion, Bounds restBounds)
        {
            _motion = motion;
            // A legacy package can stand on the floor, but never opts into movement implicitly.
            StandingRootY = motion.Body?.standingRootY ?? (transform.position.y - restBounds.min.y);
            if (motion.WalkId == null) return;
            var body = motion.Body;
            _controller = gameObject.AddComponent<CharacterController>();
            _controller.enabled = false;
            _controller.height = body.height;
            _controller.radius = body.radius;
            _controller.center = Vector3.up * (body.height * .5f - StandingRootY);
            _controller.stepOffset = Mathf.Min(.08f, body.height * .15f);
            _controller.slopeLimit = 45f;
            _controller.skinWidth = .003f;
            _controller.minMoveDistance = 0f;
        }

        internal void LeaveRoom(Vector3 origin)
        {
            if (_controller == null || !_controller.enabled) return;
            _controller.enabled = false;
            transform.position = origin;
            if (_motion.CurrentActionId == _motion.WalkId) _motion.FinishAction(_motion.WalkId);
        }

        internal void Advance(float deltaTime)
        {
            if (_controller == null || _motion.CurrentActionId != _motion.WalkId || deltaTime <= 0f) return;
            _controller.enabled = true;
            var forward = transform.forward;
            var distance = _motion.Body.walk.metersPerSecond * Mathf.Min(deltaTime, .1f);
            var displacement = forward * distance;
            // Walk down the shallow edge of the rug without carrying the character through furniture.
            var flags = _controller.Move(displacement + Vector3.down * .06f);
            if ((flags & CollisionFlags.Sides) != 0) _motion.FinishAction(_motion.WalkId);
        }
    }
}
