#nullable enable
using UnityEngine;

namespace XC.Gamepad.Input
{
    /// <summary>Per-frame normalized snapshot of gamepad, keyboard, and mouse inputs.</summary>
    internal readonly struct GamepadSnapshot
    {
        public GamepadSnapshot(
            bool isControllerConnected,
            int controllerSlot,
            Vector2 leftStick,
            Vector2 rightStick,
            float leftTrigger,
            float rightTrigger,
            XInputButtons buttons,
            XInputButtons previousButtons,
            bool keyboardPauseHeld,
            bool keyboardPauseDown,
            bool keyboardEscapeDown,
            bool keyboardLeanLeft,
            bool keyboardLeanRight,
            bool keyboardCrouch,
            bool mouseLeftHeld,
            bool mouseLeftDown,
            bool mouseRightHeld,
            Vector2 mouseDelta,
            float mouseScroll)
        {
            IsControllerConnected = isControllerConnected;
            ControllerSlot = controllerSlot;
            LeftStick = leftStick;
            RightStick = rightStick;
            LeftTrigger = leftTrigger;
            RightTrigger = rightTrigger;
            Buttons = buttons;
            PreviousButtons = previousButtons;
            KeyboardPauseHeld = keyboardPauseHeld;
            KeyboardPauseDown = keyboardPauseDown;
            KeyboardEscapeDown = keyboardEscapeDown;
            KeyboardLeanLeft = keyboardLeanLeft;
            KeyboardLeanRight = keyboardLeanRight;
            KeyboardCrouch = keyboardCrouch;
            MouseLeftHeld = mouseLeftHeld;
            MouseLeftDown = mouseLeftDown;
            MouseRightHeld = mouseRightHeld;
            MouseDelta = mouseDelta;
            MouseScroll = mouseScroll;
        }

        public bool IsControllerConnected { get; }

        public int ControllerSlot { get; }

        public Vector2 LeftStick { get; }

        public Vector2 RightStick { get; }

        public float LeftTrigger { get; }

        public float RightTrigger { get; }

        public XInputButtons Buttons { get; }

        public XInputButtons PreviousButtons { get; }

        public bool KeyboardPauseHeld { get; }

        public bool KeyboardPauseDown { get; }

        public bool KeyboardEscapeDown { get; }

        public bool KeyboardLeanLeft { get; }

        public bool KeyboardLeanRight { get; }

        public bool KeyboardCrouch { get; }

        public bool MouseLeftHeld { get; }

        public bool MouseLeftDown { get; }

        public bool MouseRightHeld { get; }

        public Vector2 MouseDelta { get; }

        public float MouseScroll { get; }

        public bool IsHeld(XInputButtons button) => (Buttons & button) != 0;

        public bool WasPressed(XInputButtons button) => (Buttons & button) != 0 && (PreviousButtons & button) == 0;

        public bool PauseHeld =>
            KeyboardPauseHeld || IsHeld(XInputButtons.Start) || IsHeld(XInputButtons.Back);

        public bool PauseDown =>
            KeyboardPauseDown || WasPressed(XInputButtons.Start) || WasPressed(XInputButtons.Back);

        public bool MenuSelectHeld =>
            RightTrigger > 0.35f
            || LeftTrigger > 0.35f
            || IsHeld(XInputButtons.A)
            || IsHeld(XInputButtons.RightThumb)
            || IsHeld(XInputButtons.LeftThumb);
    }
}
