using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Katarune.Avatar
{
    // The desktop window and the scene rig read the same input frame.
    internal sealed class AvatarInput : IDisposable
    {
        private readonly InputActionMap _window = new("Window");
        private readonly InputActionMap _player = new("ThirdPerson");
        internal readonly InputAction Primary, Middle, Escape, Scroll, Pointer;
        internal readonly InputAction Move, Look, Sprint, Walk, WalkToggle, Jump, Roam, WalkTo;

        internal AvatarInput()
        {
            Primary = _window.AddAction("Rotate", InputActionType.Button, "<Mouse>/leftButton");
            Middle = _window.AddAction("Pan", InputActionType.Button, "<Mouse>/middleButton");
            Escape = _window.AddAction("Exit", InputActionType.Button, "<Keyboard>/escape");
            Pointer = _window.AddAction("Pointer", InputActionType.Value, "<Mouse>/position");
            Scroll = _window.AddAction("Zoom", InputActionType.PassThrough, "<Mouse>/scroll/y");
            Look = _player.AddAction("Look", InputActionType.PassThrough, "<Mouse>/delta");
            Sprint = _player.AddAction("Sprint", InputActionType.Button, "<Keyboard>/shift");
            Walk = _player.AddAction("Walk", InputActionType.Button, "<Keyboard>/ctrl");
            WalkToggle = _player.AddAction("ToggleWalk", InputActionType.Button, "<Keyboard>/ctrl",
                interactions: "tap(duration=0.25)");
            Jump = _player.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
            Roam = _player.AddAction("Roam", InputActionType.Button, "<Keyboard>/g");
            WalkTo = _player.AddAction("WalkTo", InputActionType.Button, "<Mouse>/rightButton");
            Move = _player.AddAction("Move", InputActionType.Value);
            Move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Up", "<Keyboard>/upArrow")
                .With("Down", "<Keyboard>/s").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/a").With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/d").With("Right", "<Keyboard>/rightArrow");
            _window.Enable();
        }

        internal void EnablePlayer(bool active)
        {
            if (active) _player.Enable();
            else _player.Disable();
        }

        public void Dispose()
        {
            _player.Disable();
            _window.Disable();
            _player.Dispose();
            _window.Dispose();
        }
    }
}
