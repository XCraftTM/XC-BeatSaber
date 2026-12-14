#nullable enable
using System;
using UnityEngine;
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
        private XInputButtons _previousButtons;
        private int _lastActiveSlot = -1;
        private bool _lastConnected;

        private float _leftMotorStrength;
        private float _leftMotorEndTime;
        private float _rightMotorStrength;
        private float _rightMotorEndTime;
        private ushort _appliedLeftMotor;
        private ushort _appliedRightMotor;

        /// <summary>Most recently polled input snapshot.</summary>
        public GamepadSnapshot Current { get; private set; }

        /// <summary>Bitmask of connected XInput slots (bits 0..3).</summary>
        public int ConnectedSlotMask { get; private set; }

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

            bool pauseHeld = UnityEngine.Input.GetKey(KeyCode.P) || UnityEngine.Input.GetKey(KeyCode.Escape);
            bool pauseDown = UnityEngine.Input.GetKeyDown(KeyCode.P) || UnityEngine.Input.GetKeyDown(KeyCode.Escape);
            bool leanLeft = UnityEngine.Input.GetKey(KeyCode.Q);
            bool leanRight = UnityEngine.Input.GetKey(KeyCode.E);
            bool crouch = UnityEngine.Input.GetKey(KeyCode.C) || UnityEngine.Input.GetKey(KeyCode.LeftControl);

            bool mouseLeft = UnityEngine.Input.GetMouseButton(0);
            bool mouseRight = UnityEngine.Input.GetMouseButton(1);
            Vector2 mouseDelta = new Vector2(
                UnityEngine.Input.GetAxis("Mouse X"),
                UnityEngine.Input.GetAxis("Mouse Y"));
            float mouseScroll = UnityEngine.Input.GetAxis("Mouse ScrollWheel");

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
                leanLeft,
                leanRight,
                crouch,
                mouseLeft,
                mouseRight,
                mouseDelta,
                mouseScroll);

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

        public void Dispose() => StopAllRumble();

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
    }
}
