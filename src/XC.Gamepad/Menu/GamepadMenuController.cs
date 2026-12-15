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
        private const float MaxYawDegrees = 120f;
        private const float MaxPitchDegrees = 70f;
        private const float BaseStickDegPerSec = 115f;
        private const float BaseMouseDegPerPixel = 0.18f;
        private const float ScrollSensitivity = 1.6f;

        private readonly GamepadRuntime _runtime;
        private readonly MainCamera _mainCamera;
        private readonly IFPFCSettings? _fpfcSettings;
        private readonly GamepadCameraBridge _cameraBridge = new GamepadCameraBridge();

        private float _yaw;
        private float _pitch;
        private float _wheelScrollRemaining;
        private bool _drivingMenu;
        private bool _ownsCursorLock;
        private bool _cursorReleasedByUser;
        private bool _suppressMouseClickUntilRelease;
        private bool _wasFocused = true;
        private bool _touchMenuDragging;
        private float _touchMenuScrollAccum;
        private Vector3 _lastTouchAimDir = Vector3.forward;
        private bool _hasTouchAimDir;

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

            // If launched with SiraUtil FPFC and no gamepad is connected (and Mouse/Touch Mode isn't active),
            // let SiraUtil FPFC handle desktop menu navigation untouched.
            bool shouldTakeOverFpfc = input.IsControllerConnected
                || _runtime.Config.UseMouseMode
                || _runtime.WasTouchActiveRecently(1.0f);
            if (fpfcActive && !shouldTakeOverFpfc)
            {
                if (_drivingMenu)
                {
                    ReleaseMenuControl();
                }

                return;
            }

            // Always ensure FPFC camera scripts are suspended (if present), right VRController laser pointer is active,
            // and the unused red left-hand menu pointer is hidden.
            _cameraBridge.SuspendFpfcAndEnableControllers(_mainCamera, hideLeftController: true);

            _drivingMenu = true;
            _runtime.OverridePoses = true;
            _cameraBridge.EnsureControllersEnabled();

            bool touchActive = _runtime.Config.EnableTouchControls && input.HasPrimaryTouch;
            bool touchRecent = _runtime.WasTouchActiveRecently(0.55f);
            bool preferUnlockedTouch = _runtime.Config.EnableTouchControls
                && (_runtime.IsUsingTouch || touchRecent || (_runtime.IsTouchscreenPresent && !input.IsControllerConnected && !_runtime.Config.UseMouseMode));

            bool mouseCaptured = preferUnlockedTouch ? ReleaseCursorForTouch() : UpdateCursorCapture(input);
            float dt = Time.unscaledDeltaTime;

            // Aim with left or right stick (whichever is deflected more), plus captured mouse as an always-ready fallback.
            Vector2 aimStick = input.LeftStick.sqrMagnitude >= input.RightStick.sqrMagnitude
                ? input.LeftStick
                : input.RightStick;

            _yaw += aimStick.x * BaseStickDegPerSec * _runtime.Config.JoystickLookSpeed * dt;
            _pitch -= aimStick.y * BaseStickDegPerSec * _runtime.Config.JoystickLookSpeed * dt;

            if (mouseCaptured && !touchRecent)
            {
                _yaw += input.MouseDelta.x * BaseMouseDegPerPixel * _runtime.Config.MouseLookSpeed;
                _pitch -= input.MouseDelta.y * BaseMouseDegPerPixel * _runtime.Config.MouseLookSpeed;
            }

            // Native Windows touchscreen menu interaction:
            // - Direct tap/hold aims the right VR laser straight through the tapped screen pixel and clicks.
            // - Dragging past a small threshold smoothly pans camera horizontally and scrolls lists vertically.
            bool touchSelectHeld = false;
            float touchScrollY = 0f;
            if (touchActive)
            {
                var tc = input.PrimaryTouch;
                float dragDist = Mathf.Sqrt(
                    (tc.U - tc.StartU) * (tc.U - tc.StartU) +
                    (tc.V - tc.StartV) * (tc.V - tc.StartV));

                if (tc.BeganThisFrame)
                {
                    _touchMenuDragging = false;
                }

                if (input.ActiveTouchCount >= 2 || dragDist > 0.032f)
                {
                    _touchMenuDragging = true;
                }

                if (_touchMenuDragging)
                {
                    float sens = _runtime.Config.TouchSensitivity;
                    _yaw -= tc.DeltaU * 140f * sens;
                    if (input.ActiveTouchCount >= 2)
                    {
                        _pitch += tc.DeltaV * 90f * sens;
                    }
                    else
                    {
                        _touchMenuScrollAccum = Mathf.Clamp(_touchMenuScrollAccum + tc.DeltaV * 6.5f * sens, -1f, 1f);
                    }
                }
                else if (tc.IsActive)
                {
                    Camera? cam = _mainCamera != null ? _mainCamera.camera : Camera.main;
                    if (cam != null)
                    {
                        Ray ray = cam.ScreenPointToRay(new Vector3(tc.U * Screen.width, tc.V * Screen.height, 0f));
                        if (ray.direction.sqrMagnitude > 1e-4f)
                        {
                            _lastTouchAimDir = ray.direction.normalized;
                            _hasTouchAimDir = true;
                        }
                    }

                    touchSelectHeld = true;
                }
            }
            else
            {
                _touchMenuDragging = false;
                if (!touchRecent)
                {
                    _hasTouchAimDir = false;
                }
            }

            if (Mathf.Abs(_touchMenuScrollAccum) > 1e-4f)
            {
                touchScrollY = Mathf.Clamp(_touchMenuScrollAccum * 4f, -1f, 1f);
                _touchMenuScrollAccum = Mathf.MoveTowards(_touchMenuScrollAccum, 0f, dt * 5f);
            }

            // Pressing B or R3 re-centers the menu camera quickly.
            if (input.WasPressed(XInputButtons.B) || input.WasPressed(XInputButtons.RightThumb))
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

            // Right hand acts as the menu laser pointer. When tapping directly on a touchscreen, aim straight
            // through the tapped pixel ray so the VR laser hits the exact button under your finger.
            if (_hasTouchAimDir && (touchActive || touchRecent))
            {
                Quaternion touchRot = Quaternion.LookRotation(_lastTouchAimDir, Vector3.up);
                _runtime.RightHandPosition = headPos + (_lastTouchAimDir * 0.25f);
                _runtime.RightHandRotation = touchRot;
            }
            else
            {
                _runtime.RightHandPosition = headPos + (lookRot * new Vector3(0.08f, -0.14f, 0.25f));
                _runtime.RightHandRotation = lookRot;
            }

            _runtime.LeftHandPosition = new Vector3(0f, -100f, 0f);
            _runtime.LeftHandRotation = Quaternion.identity;

            bool mouseSelectHeld = mouseCaptured && !touchRecent && input.MouseLeftHeld && !_suppressMouseClickUntilRelease;
            bool selectHeld = input.MenuSelectHeld || mouseSelectHeld || touchSelectHeld;
            _runtime.RightTriggerValue = selectHeld ? 1f : 0f;
            _runtime.LeftTriggerValue = 0f;

            // Scroll lists using D-pad up/down, secondary stick when both are used, touch drag, or captured mouse wheel.
            // Smoothly spread single-frame mouse wheel notches over ~160 ms for vanilla HMUI.ScrollView feel.
            if (mouseCaptured && !touchRecent && Mathf.Abs(input.MouseScroll) > 1e-4f)
            {
                _wheelScrollRemaining = Mathf.Clamp(_wheelScrollRemaining + input.MouseScroll * 0.16f, -0.45f, 0.45f);
            }

            float scrollY = touchScrollY;
            if (Mathf.Abs(_wheelScrollRemaining) > 1e-4f)
            {
                scrollY += Mathf.Clamp(_wheelScrollRemaining * 10f, -1f, 1f);
                _wheelScrollRemaining = Mathf.MoveTowards(_wheelScrollRemaining, 0f, dt);
            }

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

        private bool UpdateCursorCapture(GamepadSnapshot input)
        {
            if (!input.MouseLeftHeld)
            {
                _suppressMouseClickUntilRelease = false;
            }

            bool focused = Application.isFocused;
            bool justRegainedFocus = focused && !_wasFocused;
            _wasFocused = focused;

            if (!focused)
            {
                if (_ownsCursorLock && (Cursor.lockState != CursorLockMode.None || !Cursor.visible))
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }

                return false;
            }

            if (input.KeyboardEscapeDown)
            {
                _cursorReleasedByUser = true;
                if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }

                return false;
            }

            if (_cursorReleasedByUser)
            {
                if (input.MouseLeftDown)
                {
                    _cursorReleasedByUser = false;
                    _suppressMouseClickUntilRelease = true;
                    LockCursor();
                }

                return false;
            }

            if (justRegainedFocus && input.MouseLeftHeld)
            {
                _suppressMouseClickUntilRelease = true;
            }

            bool wasLocked = Cursor.lockState == CursorLockMode.Locked;
            if (!wasLocked || Cursor.visible)
            {
                LockCursor();
            }

            // Skip only the single frame where we transitioned from unlocked -> locked to avoid OS warp spikes.
            return wasLocked;
        }

        private bool ReleaseCursorForTouch()
        {
            if (_ownsCursorLock || Cursor.lockState != CursorLockMode.None || !Cursor.visible)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                _ownsCursorLock = false;
            }

            return false;
        }

        private void LockCursor()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            _ownsCursorLock = true;
        }

        private void ReleaseMenuControl()
        {
            if (_ownsCursorLock)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                _ownsCursorLock = false;
            }

            _cursorReleasedByUser = false;
            _suppressMouseClickUntilRelease = false;
            _wheelScrollRemaining = 0f;
            _wasFocused = Application.isFocused;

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
