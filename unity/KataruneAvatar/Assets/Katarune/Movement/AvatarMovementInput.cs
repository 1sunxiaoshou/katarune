using System;
using UnityEngine;

namespace Katarune.Avatar
{
    // Input selection is independent of the orbit and the motor. Directions
    // are levels, while toggle and jump are consumed at most once per edge.
    internal sealed class AvatarMovementInput
    {
        [Serializable] internal sealed class Remote
        {
            public float x, z;
            public bool sprint, walkHeld;
            public int walkToggleSeq, jumpSeq;
        }

        private Vector2 _direction;
        private bool _sprint, _walkHeld, _pendingSprint, _pendingJump;
        private int _lastToggle, _lastJump;
        internal bool WalkToggled { get; private set; }

        internal void ResetWalk() => WalkToggled = false;

        internal void Clear()
        {
            Suspend();
            _lastToggle = _lastJump = 0;
        }

        internal void Suspend()
        {
            _direction = Vector2.zero;
            _sprint = _walkHeld = _pendingSprint = _pendingJump = false;
        }

        internal void Receive(Remote input, bool enabled)
        {
            if (input == null) { Clear(); return; }
            var toggle = input.walkToggleSeq != 0 && input.walkToggleSeq != _lastToggle;
            var jump = input.jumpSeq != 0 && input.jumpSeq != _lastJump;
            _lastToggle = input.walkToggleSeq;
            _lastJump = input.jumpSeq;
            if (!enabled) { Suspend(); return; }

            _direction = Vector2.ClampMagnitude(new Vector2(float.IsFinite(input.x) ? input.x : 0f,
                float.IsFinite(input.z) ? input.z : 0f), 1f);
            if (input.sprint && !_sprint) _pendingSprint = true;
            _sprint = input.sprint;
            _walkHeld = input.walkHeld;
            _pendingJump |= jump;
            if (toggle) WalkToggled = !WalkToggled;
        }

        internal (Vector2 direction, bool sprint, bool walk, bool jump) Sample(
            Vector2 local, bool sprint, bool walkHeld, bool toggle, bool jump)
        {
            if (toggle) WalkToggled = !WalkToggled;
            var direction = local.sqrMagnitude > 1e-4f ? local : _direction;
            sprint |= _sprint || _pendingSprint;
            jump |= _pendingJump;
            _pendingSprint = _pendingJump = false;
            return (direction, sprint, !sprint && (walkHeld || _walkHeld || WalkToggled), jump);
        }
    }
}
