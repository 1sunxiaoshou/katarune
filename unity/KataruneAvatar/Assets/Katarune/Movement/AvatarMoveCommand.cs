using UnityEngine;

namespace Katarune.Avatar
{
    internal readonly struct AvatarMoveCommand
    {
        internal readonly Vector3 WorldDirection;
        internal readonly bool Sprint;
        internal readonly bool SlowWalk;
        internal readonly bool Jump;
        internal readonly bool Active;
        internal readonly bool Navigation;
        internal readonly Vector2 LocalDirection;

        internal AvatarMoveCommand(Vector3 worldDirection, bool sprint, bool slowWalk, bool jump, bool active = true, bool navigation = false, Vector2 localDirection = default)
        {
            WorldDirection = worldDirection;
            Sprint = sprint;
            SlowWalk = slowWalk;
            Jump = jump;
            Active = active;
            Navigation = navigation;
            LocalDirection = localDirection.normalized;
        }
    }

    // Physics-time intent, independent of render frequency. Never replay edge actions.
    internal struct GroundMoveIntent
    {
        private AvatarMoveCommand _last;
        private float _gap;

        internal AvatarMoveCommand Resolve(AvatarMoveCommand raw, bool moving, bool dash, float dt, float grace)
        {
            if (!raw.Active || raw.Navigation || raw.Jump || dash)
            {
                this = default;
                return raw;
            }
            if (raw.WorldDirection.sqrMagnitude > .0001f)
            {
                this = default;
                _last = raw;
                return raw;
            }
            _gap += dt;
            if (moving && _last.Active && _gap <= grace + .000001f)
            {
                return _last;
            }
            this = default;
            return raw;
        }
    }
}
