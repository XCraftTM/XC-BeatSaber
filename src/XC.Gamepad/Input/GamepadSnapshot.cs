#nullable enable
using UnityEngine;
using XC.Gamepad.Math;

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
            float mouseScroll,
            bool isTouchscreenPresent = false,
            int maxTouchContacts = 0,
            int activeTouchCount = 0,
            bool hasLeftTouch = false,
            TouchContact leftTouch = default,
            bool hasRightTouch = false,
            TouchContact rightTouch = default,
            bool hasPrimaryTouch = false,
            TouchContact primaryTouch = default,
            bool touchPauseDown = false)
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
            IsTouchscreenPresent = isTouchscreenPresent;
            MaxTouchContacts = maxTouchContacts;
            ActiveTouchCount = activeTouchCount;
            HasLeftTouch = hasLeftTouch;
            LeftTouch = leftTouch;
            HasRightTouch = hasRightTouch;
            RightTouch = rightTouch;
            HasPrimaryTouch = hasPrimaryTouch;
            PrimaryTouch = primaryTouch;
            TouchPauseDown = touchPauseDown;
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

        public bool IsTouchscreenPresent { get; }

        public int MaxTouchContacts { get; }

        public int ActiveTouchCount { get; }

        public bool HasLeftTouch { get; }

        public TouchContact LeftTouch { get; }

        public bool HasRightTouch { get; }

        public TouchContact RightTouch { get; }

        public bool HasPrimaryTouch { get; }

        public TouchContact PrimaryTouch { get; }

        public bool TouchPauseDown { get; }

        public bool HasAnyTouch => ActiveTouchCount > 0 || HasPrimaryTouch;

        public bool IsHeld(XInputButtons button) => (Buttons & button) != 0;

        public bool WasPressed(XInputButtons button) => (Buttons & button) != 0 && (PreviousButtons & button) == 0;

        public bool PauseHeld =>
            KeyboardPauseHeld || IsHeld(XInputButtons.Start) || IsHeld(XInputButtons.Back);

        public bool PauseDown =>
            KeyboardPauseDown || TouchPauseDown || WasPressed(XInputButtons.Start) || WasPressed(XInputButtons.Back);

        public bool MenuSelectHeld =>
            RightTrigger > 0.35f
            || LeftTrigger > 0.35f
            || IsHeld(XInputButtons.A)
            || IsHeld(XInputButtons.RightThumb)
            || IsHeld(XInputButtons.LeftThumb);
    }
}
