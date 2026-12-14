#nullable enable
using System;
using SiraUtil.Tools.FPFC;
using UnityEngine;
using XC.Gamepad.CameraControl;
using XC.Gamepad.Core;
using XC.Gamepad.Input;
using Zenject;

namespace XC.Gamepad.Menu
{
    /// <summary>
    /// Drives the main-menu desktop camera and virtual right-hand UI laser pointer when running
    /// without a VR headset. Cooperates cleanly with SiraUtil's FPFC when launched with <c>fpfc</c>.
    /// </summary>
    internal sealed class GamepadMenuController : IInitializable, ITickable, IDisposable
    {
        private const float MaxYawDegrees = 65f;
        private const float MaxPitchDegrees = 45f;
        private const float BaseStickDegPerSec = 95f;
        private const float BaseMouseDegPerUnit = 2.4f;
        private const float ScrollSensitivity = 1.6f;

        private readonly GamepadRuntime _runtime;
        private readonly MainCamera _mainCamera;
        private readonly IFPFCSettings? _fpfcSettings;
        private readonly GamepadCameraBridge _cameraBridge = new GamepadCameraBridge();

        private float _yaw;
        private float _pitch;
        private bool _drivingMenu;

        public GamepadMenuController(
            GamepadRuntime runtime,
            MainCamera mainCamera,
            [InjectOptional] IFPFCSettings? fpfcSettings)
        {
            _runtime = runtime;
            _mainCamera = mainCamera;
            _fpfcSettings = fpfcSettings;
        }

        public void Initialize()
        {
            _runtime.IsInGameplay = false;
            _runtime.IsGameplayPaused = false;
        }

        public void Tick()
        {
            if (!_runtime.IsActive)
            {
                ReleaseMenuControl();
                return;
            }

            GamepadSnapshot input = _runtime.Snapshot;
            bool fpfcActive = _fpfcSettings != null && _fpfcSettings.Enabled;

            // If launched with SiraUtil FPFC and no gamepad is connected (and Mouse Mode isn't explicitly forced),
            // let SiraUtil FPFC handle desktop menu navigation untouched.
            bool shouldTakeOverFpfc = input.IsControllerConnected || _runtime.Config.UseMouseMode;
            if (fpfcActive && !shouldTakeOverFpfc)
            {
                if (_drivingMenu)
                {
                    ReleaseMenuControl();
                }

                return;
            }

            if (fpfcActive && shouldTakeOverFpfc)
            {
                _cameraBridge.SuspendFpfcAndEnableControllers(_mainCamera);
            }
            else if (!shouldTakeOverFpfc && _drivingMenu)
            {
                ReleaseMenuControl();
                return;
            }

            _drivingMenu = true;
            _runtime.OverridePoses = true;
            _cameraBridge.EnsureControllersEnabled();

            float dt = Time.unscaledDeltaTime;

            // Aim with left or right stick (whichever is deflected more) plus optional mouse delta.
            Vector2 aimStick = input.LeftStick.sqrMagnitude >= input.RightStick.sqrMagnitude
                ? input.LeftStick
                : input.RightStick;

            _yaw += aimStick.x * BaseStickDegPerSec * _runtime.Config.JoystickLookSpeed * dt;
            _pitch -= aimStick.y * BaseStickDegPerSec * _runtime.Config.JoystickLookSpeed * dt;

            if (_runtime.Config.UseMouseMode || !input.IsControllerConnected)
            {
                _yaw += input.MouseDelta.x * BaseMouseDegPerUnit * _runtime.Config.MouseLookSpeed;
                _pitch -= input.MouseDelta.y * BaseMouseDegPerUnit * _runtime.Config.MouseLookSpeed;
            }

            // Pressing B or R3 re-centers the menu camera quickly.
            if (input.WasPressed(XInputButtons.B))
            {
                _yaw = 0f;
                _pitch = 0f;
            }

            _yaw = Mathf.Clamp(_yaw, -MaxYawDegrees, MaxYawDegrees);
            _pitch = Mathf.Clamp(_pitch, -MaxPitchDegrees, MaxPitchDegrees);

            Quaternion lookRot = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 headPos = new Vector3(0f, _runtime.Config.CameraHeight, 0f);

            _runtime.HeadPosition = headPos;
            _runtime.HeadRotation = lookRot;

            // Right hand acts as the menu laser pointer anchored cleanly below eye level.
            _runtime.RightHandPosition = headPos + new Vector3(0.08f, -0.14f, 0.25f);
            _runtime.RightHandRotation = lookRot;
            _runtime.LeftHandPosition = headPos + new Vector3(-0.35f, -0.45f, 0.20f);
            _runtime.LeftHandRotation = Quaternion.Euler(25f, 0f, 0f);

            bool selectHeld = input.MenuSelectHeld || input.MouseLeftHeld;
            _runtime.RightTriggerValue = selectHeld ? 1f : 0f;
            _runtime.LeftTriggerValue = 0f;

            // Scroll lists using D-pad up/down, secondary stick when both are used, or mouse wheel.
            float scrollY = input.MouseScroll * 6f;
            if (input.IsHeld(XInputButtons.DPadUp))
            {
                scrollY += ScrollSensitivity;
            }

            if (input.IsHeld(XInputButtons.DPadDown))
            {
                scrollY -= ScrollSensitivity;
            }

            if (input.LeftStick.sqrMagnitude > 0.04f && input.RightStick.sqrMagnitude > 0.04f)
            {
                scrollY += input.RightStick.y * ScrollSensitivity;
            }

            _runtime.MenuScrollValue = new Vector2(0f, Mathf.Clamp(scrollY, -1f, 1f));
            _runtime.PauseButtonHeld = false;
            _runtime.PauseButtonDown = false;

            ApplyDesktopCamera(headPos, lookRot);
        }

        public void Dispose() => ReleaseMenuControl();

        private void ApplyDesktopCamera(Vector3 headPos, Quaternion lookRot) =>
            _cameraBridge.ApplyCamera(_mainCamera, headPos, lookRot, _runtime.Config, settingsManager: null, isGameplay: false);

        private void ReleaseMenuControl()
        {
            if (!_drivingMenu)
            {
                return;
            }

            _drivingMenu = false;
            _runtime.OverridePoses = false;
            _cameraBridge.Dispose();
        }
    }
}
