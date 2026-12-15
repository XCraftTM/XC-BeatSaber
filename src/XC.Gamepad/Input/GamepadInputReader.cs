#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using XC.Gamepad.Config;
using XC.Gamepad.Math;

namespace XC.Gamepad.Input
{
    /// <summary>
    /// Polls XInput controllers plus keyboard/mouse fallbacks once per frame and manages controller vibration decay.
    /// </summary>
    internal sealed class GamepadInputReader : IDisposable
    {
        private readonly Win32TouchInput _touchInput = new Win32TouchInput();
        private readonly TouchHandTracker _touchHands = new TouchHandTracker();
        private XInputButtons _previousButtons;
        private int _lastActiveSlot = -1;
        private bool _lastConnected;
        private float _lastTouchTime = -100f;
        private float _lastNonTouchTime = -100f;

        private float _leftMotorStrength;
        private float _leftMotorEndTime;
        private float _rightMotorStrength;
        private float _rightMotorEndTime;
        private ushort _appliedLeftMotor;
        private ushort _appliedRightMotor;
        private bool _legacyMouseAxesFailed;
        private bool _legacyScrollAxisFailed;

        /// <summary>Most recently polled input snapshot.</summary>
        public GamepadSnapshot Current { get; private set; }

        /// <summary>Bitmask of connected XInput slots (bits 0..3).</summary>
        public int ConnectedSlotMask { get; private set; }

        /// <summary>True when Windows reports touchscreen hardware or Unity exposes a Touchscreen device.</summary>
        public bool IsTouchscreenPresent => _touchInput.IsTouchscreenPresent;

        /// <summary>Maximum simultaneous touch contacts supported by the Windows touchscreen.</summary>
        public int MaxTouchContacts => _touchInput.MaxTouchContacts;

        /// <summary>True if touch was the most recently used input device (or a touch is active right now).</summary>
        public bool IsTouchPrimary => _lastTouchTime >= _lastNonTouchTime && (Time.unscaledTime - _lastTouchTime) < 30f;

        /// <summary>True if a touch contact was active within the last <paramref name="windowSeconds"/>.</summary>
        public bool WasTouchActiveRecently(float windowSeconds = 0.5f) => (Time.unscaledTime - _lastTouchTime) <= windowSeconds;

        /// <summary>Resets per-hand touch locks (call on gameplay start/pause transitions).</summary>
        public void ResetTouchHands() => _touchHands.Reset();

        /// <summary>Polls the configured XInput controller plus keyboard/mouse state.</summary>
        public GamepadSnapshot Poll(GamepadConfig config)
        {
            int desiredSlot = System.Math.Max(0, System.Math.Min(3, config.ControllerIndex - 1));
            int mask = 0;
            XInputStateRaw selectedState = default;
            bool connected = false;

            for (uint slot = 0; slot < 4; slot++)
            {
                if (XInputNative.TryGetState(slot, out XInputStateRaw state))
                {
                    mask |= 1 << (int)slot;
                    if (slot == (uint)desiredSlot)
                    {
                        selectedState = state;
                        connected = true;
                    }
                }
            }

            ConnectedSlotMask = mask;

            if (_lastActiveSlot != desiredSlot && _lastActiveSlot >= 0)
            {
                StopAllRumbleInternal(_lastActiveSlot);
                _previousButtons = XInputButtons.None;
            }

            _lastActiveSlot = desiredSlot;
            _lastConnected = connected;

            Vector2 leftStick = Vector2.zero;
            Vector2 rightStick = Vector2.zero;
            float leftTrigger = 0f;
            float rightTrigger = 0f;
            XInputButtons buttons = XInputButtons.None;

            if (connected)
            {
                (float lx, float ly) = GamepadMath.ApplyRadialDeadzone(
                    GamepadMath.NormalizeThumbAxis(selectedState.Gamepad.ThumbLX),
                    GamepadMath.NormalizeThumbAxis(selectedState.Gamepad.ThumbLY),
                    config.Deadzone);
                (float rx, float ry) = GamepadMath.ApplyRadialDeadzone(
                    GamepadMath.NormalizeThumbAxis(selectedState.Gamepad.ThumbRX),
                    GamepadMath.NormalizeThumbAxis(selectedState.Gamepad.ThumbRY),
                    config.Deadzone);

                leftStick = new Vector2(lx, ly);
                rightStick = new Vector2(rx, ry);
                leftTrigger = GamepadMath.NormalizeTrigger(selectedState.Gamepad.LeftTrigger);
                rightTrigger = GamepadMath.NormalizeTrigger(selectedState.Gamepad.RightTrigger);
                buttons = (XInputButtons)selectedState.Gamepad.Buttons;
            }

            Keyboard? kb = Keyboard.current;
            Mouse? mouse = Mouse.current;

            bool escapeDown = (kb != null && kb.escapeKey.wasPressedThisFrame)
                || TryLegacyKeyDown(KeyCode.Escape);
            bool pauseHeld = (kb != null && (kb.pKey.isPressed || kb.escapeKey.isPressed))
                || TryLegacyKey(KeyCode.P) || TryLegacyKey(KeyCode.Escape);
            bool pauseDown = (kb != null && (kb.pKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame))
                || TryLegacyKeyDown(KeyCode.P) || escapeDown;
            bool leanLeft = (kb != null && kb.qKey.isPressed) || TryLegacyKey(KeyCode.Q);
            bool leanRight = (kb != null && kb.eKey.isPressed) || TryLegacyKey(KeyCode.E);
            bool crouch = (kb != null && (kb.cKey.isPressed || kb.leftCtrlKey.isPressed))
                || TryLegacyKey(KeyCode.C) || TryLegacyKey(KeyCode.LeftControl);

            bool mouseLeft = (mouse != null && mouse.leftButton.isPressed) || TryLegacyMouseButton(0);
            bool mouseLeftDown = (mouse != null && mouse.leftButton.wasPressedThisFrame) || TryLegacyMouseButtonDown(0);
            bool mouseRight = (mouse != null && mouse.rightButton.isPressed) || TryLegacyMouseButton(1);

            // Beat Saber natively uses UnityEngine.InputSystem (Mouse.current.delta in pixels) and its legacy
            // InputManager defines "MouseX" / "MouseY" (without spaces). Support both seamlessly.
            Vector2 mouseDelta = mouse != null ? mouse.delta.ReadValue() : Vector2.zero;
            if (mouseDelta.sqrMagnitude < 1e-6f)
            {
                Vector2 legacyDelta = TryReadLegacyMouseDelta();
                if (legacyDelta.sqrMagnitude > 0f)
                {
                    mouseDelta = legacyDelta * 15f;
                }
            }

            float mouseScroll = 0f;
            if (mouse != null)
            {
                float rawScroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(rawScroll) > 1e-4f)
                {
                    // Windows InputSystem reports ±120 per wheel notch; newer profiles may report ±1.
                    mouseScroll = Mathf.Abs(rawScroll) > 5f ? rawScroll / 120f : rawScroll;
                }
            }

            if (Mathf.Abs(mouseScroll) < 1e-4f)
            {
                mouseScroll = TryReadLegacyMouseScroll();
            }

            // Native Windows multi-touch (WM_POINTER + InputSystem Touchscreen fallback).
            IReadOnlyList<TouchContact> contacts = _touchInput.Poll(config.EnableTouchControls);
            _touchHands.Update(
                contacts,
                out bool hasLeftTouch,
                out TouchContact leftTouch,
                out bool hasRightTouch,
                out TouchContact rightTouch,
                out bool touchPauseDown);

            int activeTouchCount = 0;
            bool hasPrimaryTouch = false;
            TouchContact primaryTouch = default;
            for (int i = 0; i < contacts.Count; i++)
            {
                TouchContact c = contacts[i];
                if (c.IsActive)
                {
                    activeTouchCount++;
                }

                if (!hasPrimaryTouch)
                {
                    hasPrimaryTouch = true;
                    primaryTouch = c;
                }
            }

            float now = Time.unscaledTime;
            if (contacts.Count > 0)
            {
                _lastTouchTime = now;
            }

            bool hasRealControllerInput = connected
                && (leftStick.sqrMagnitude > 0.01f
                    || rightStick.sqrMagnitude > 0.01f
                    || leftTrigger > 0.05f
                    || rightTrigger > 0.05f
                    || buttons != XInputButtons.None);
            bool hasRealMouseInput = (now - _lastTouchTime) > 0.45f
                && (mouseDelta.sqrMagnitude > 4f || mouseLeftDown || Mathf.Abs(mouseScroll) > 0.01f);
            if (hasRealControllerInput || hasRealMouseInput)
            {
                _lastNonTouchTime = now;
            }

            var snapshot = new GamepadSnapshot(
                connected,
                desiredSlot,
                leftStick,
                rightStick,
                leftTrigger,
                rightTrigger,
                buttons,
                _previousButtons,
                pauseHeld,
                pauseDown,
                escapeDown,
                leanLeft,
                leanRight,
                crouch,
                mouseLeft,
                mouseLeftDown,
                mouseRight,
                mouseDelta,
                mouseScroll,
                _touchInput.IsTouchscreenPresent,
                _touchInput.MaxTouchContacts,
                activeTouchCount,
                hasLeftTouch,
                leftTouch,
                hasRightTouch,
                rightTouch,
                hasPrimaryTouch,
                primaryTouch,
                touchPauseDown);

            _previousButtons = buttons;
            Current = snapshot;

            UpdateRumble(config);
            return snapshot;
        }

        /// <summary>Schedules a vibration pulse for the left or right XR hand.</summary>
        public void TriggerHaptic(XRNode node, float duration, float strength, GamepadConfig config)
        {
            if (!_lastConnected || !config.EnableRumble || config.RumbleStrength <= 0f)
            {
                return;
            }

            float clampedDuration = GamepadMath.Clamp(duration, 0.02f, 0.5f);
            float clampedStrength = GamepadMath.Clamp(strength, 0f, 1f);
            float endTime = Time.unscaledTime + clampedDuration;

            if (node == XRNode.LeftHand)
            {
                _leftMotorStrength = System.Math.Max(_leftMotorStrength, clampedStrength);
                _leftMotorEndTime = System.Math.Max(_leftMotorEndTime, endTime);
            }
            else if (node == XRNode.RightHand)
            {
                _rightMotorStrength = System.Math.Max(_rightMotorStrength, clampedStrength);
                _rightMotorEndTime = System.Math.Max(_rightMotorEndTime, endTime);
            }
        }

        /// <summary>Stops vibration for a specific hand.</summary>
        public void StopHaptic(XRNode node)
        {
            if (node == XRNode.LeftHand)
            {
                _leftMotorStrength = 0f;
                _leftMotorEndTime = 0f;
            }
            else if (node == XRNode.RightHand)
            {
                _rightMotorStrength = 0f;
                _rightMotorEndTime = 0f;
            }
        }

        /// <summary>Immediately stops both vibration motors.</summary>
        public void StopAllRumble()
        {
            _leftMotorStrength = 0f;
            _leftMotorEndTime = 0f;
            _rightMotorStrength = 0f;
            _rightMotorEndTime = 0f;
            if (_lastActiveSlot >= 0)
            {
                StopAllRumbleInternal(_lastActiveSlot);
            }
        }

        public void Dispose()
        {
            StopAllRumble();
            _touchInput.Dispose();
        }

        private void UpdateRumble(GamepadConfig config)
        {
            float now = Time.unscaledTime;
            if (now >= _leftMotorEndTime)
            {
                _leftMotorStrength = 0f;
            }

            if (now >= _rightMotorEndTime)
            {
                _rightMotorStrength = 0f;
            }

            ushort targetLeft = (_lastConnected && config.EnableRumble)
                ? GamepadMath.ToXInputMotorSpeed(_leftMotorStrength, config.RumbleStrength)
                : (ushort)0;
            ushort targetRight = (_lastConnected && config.EnableRumble)
                ? GamepadMath.ToXInputMotorSpeed(_rightMotorStrength, config.RumbleStrength)
                : (ushort)0;

            if (targetLeft != _appliedLeftMotor || targetRight != _appliedRightMotor)
            {
                _appliedLeftMotor = targetLeft;
                _appliedRightMotor = targetRight;
                if (_lastActiveSlot >= 0)
                {
                    XInputNative.SetVibration((uint)_lastActiveSlot, targetLeft, targetRight);
                }
            }
        }

        private void StopAllRumbleInternal(int slot)
        {
            if (_appliedLeftMotor != 0 || _appliedRightMotor != 0)
            {
                _appliedLeftMotor = 0;
                _appliedRightMotor = 0;
                XInputNative.SetVibration((uint)slot, 0, 0);
            }
        }

        private static bool TryLegacyKey(KeyCode key)
        {
            try
            {
                return UnityEngine.Input.GetKey(key);
            }
            catch
            {
                return false;
            }
        }

        private static bool TryLegacyKeyDown(KeyCode key)
        {
            try
            {
                return UnityEngine.Input.GetKeyDown(key);
            }
            catch
            {
                return false;
            }
        }

        private static bool TryLegacyMouseButton(int button)
        {
            try
            {
                return UnityEngine.Input.GetMouseButton(button);
            }
            catch
            {
                return false;
            }
        }

        private static bool TryLegacyMouseButtonDown(int button)
        {
            try
            {
                return UnityEngine.Input.GetMouseButtonDown(button);
            }
            catch
            {
                return false;
            }
        }

        private Vector2 TryReadLegacyMouseDelta()
        {
            if (_legacyMouseAxesFailed)
            {
                return Vector2.zero;
            }

            try
            {
                // Beat Saber's InputManager defines "MouseX" and "MouseY" (without spaces).
                return new Vector2(
                    UnityEngine.Input.GetAxisRaw("MouseX"),
                    UnityEngine.Input.GetAxisRaw("MouseY"));
            }
            catch
            {
                _legacyMouseAxesFailed = true;
                return Vector2.zero;
            }
        }

        private float TryReadLegacyMouseScroll()
        {
            if (_legacyScrollAxisFailed)
            {
                return 0f;
            }

            try
            {
                return UnityEngine.Input.GetAxis("Mouse ScrollWheel");
            }
            catch
            {
                _legacyScrollAxisFailed = true;
                return 0f;
            }
        }
    }
}
