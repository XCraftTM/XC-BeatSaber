#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using BeatSaber.Settings;
using HarmonyLib;
using IPA.Loader;
using UnityEngine;
using UnityEngine.XR;
using XC.Gamepad.Config;

namespace XC.Gamepad.CameraControl
{
    /// <summary>
    /// Integrates XC.Gamepad cleanly with Beat Saber's native <see cref="SmoothCamera"/>,
    /// <c>Camera2</c> (when installed), and SiraUtil's FPFC camera controller without triggering
    /// XR loader errors or shrinking the field of view.
    /// </summary>
    internal sealed class GamepadCameraBridge : IDisposable
    {
        private static readonly FieldInfo? SmoothCameraComponentField =
            AccessTools.Field(typeof(SmoothCamera), "_camera");

        private static bool? _camera2Installed;

        private readonly List<(Behaviour Component, bool WasEnabled)> _suspendedFpfc =
            new List<(Behaviour, bool)>();
        private readonly List<(VRController Controller, bool WasEnabled, bool WasMouseMode, bool WasActive)> _restorableControllers =
            new List<(VRController, bool, bool, bool)>();

        private SmoothCamera? _smoothCamera;
        private Camera? _smoothCameraCamera;
        private bool _hadSmoothCameraState;
        private bool _smoothCameraWasEnabled;
        private float _appliedFov = -1f;
        private bool _appliedUseSmooth;
        private bool _suspended;
        private bool _hideLeftController;

        /// <summary>True when the Camera2 plugin is loaded in BSIPA.</summary>
        public static bool IsCamera2Installed
        {
            get
            {
                if (!_camera2Installed.HasValue)
                {
                    _camera2Installed = PluginManager.GetPluginFromId("Camera2") != null;
                }

                return _camera2Installed.Value;
            }
        }

        /// <summary>Human-readable summary of the active desktop camera pipeline.</summary>
        public static string DescribeCameraPipeline(GamepadConfig config)
        {
            if (IsCamera2Installed)
            {
                return "Camera2 detected (tracks XC.Gamepad head pose)";
            }

            return config.UseSmoothCamera
                ? $"Original Smooth Camera ({config.CameraFov:0}° vertical FOV)"
                : $"Direct Main Camera ({config.CameraFov:0}° vertical FOV)";
        }

        /// <summary>
        /// Suspends SiraUtil's <c>SimpleCameraController</c> / vanilla <c>FirstPersonFlyingController</c>
        /// without toggling <c>IFPFCSettings.Enabled</c> (which would trigger an XR loader error),
        /// and configures <see cref="VRController"/> components for Deviceless pose updates.
        /// When <paramref name="hideLeftController"/> is <c>true</c> (used in menus), the left-hand
        /// controller/pointer is cleanly hidden and restored on <see cref="Dispose"/>.
        /// </summary>
        public void SuspendFpfcAndEnableControllers(MainCamera? mainCamera, bool hideLeftController = false)
        {
            _hideLeftController = hideLeftController;

            if (_suspended)
            {
                EnsureControllersEnabled();
                return;
            }

            _suspended = true;
            _suspendedFpfc.Clear();
            _restorableControllers.Clear();

            if (mainCamera != null && mainCamera.camera != null)
            {
                foreach (MonoBehaviour mb in mainCamera.camera.GetComponents<MonoBehaviour>())
                {
                    if (mb == null)
                    {
                        continue;
                    }

                    string name = mb.GetType().Name;
                    if (name == "SimpleCameraController" || name == "FirstPersonFlyingController")
                    {
                        _suspendedFpfc.Add((mb, mb.enabled));
                        mb.enabled = false;
                    }
                }
            }

            FirstPersonFlyingController? vanillaFpfc = UnityEngine.Object.FindObjectOfType<FirstPersonFlyingController>();
            if (vanillaFpfc != null && vanillaFpfc.enabled)
            {
                _suspendedFpfc.Add((vanillaFpfc, true));
                vanillaFpfc.enabled = false;
            }

            CaptureAndConfigureControllers();
        }

        /// <summary>Keeps VRControllers in the desired enabled/hidden state in case another script toggled them mid-scene.</summary>
        public void EnsureControllersEnabled()
        {
            if (_restorableControllers.Count == 0)
            {
                CaptureAndConfigureControllers();
                return;
            }

            foreach ((VRController controller, _, _, _) in _restorableControllers)
            {
                if (controller != null)
                {
                    ApplyControllerState(controller);
                }
            }
        }

        private void CaptureAndConfigureControllers()
        {
            foreach (VRController controller in UnityEngine.Object.FindObjectsOfType<VRController>(includeInactive: true))
            {
                if (controller == null)
                {
                    continue;
                }

                _restorableControllers.Add((controller, controller.enabled, controller.mouseMode, controller.gameObject.activeSelf));
                ApplyControllerState(controller);
            }
        }

        private void ApplyControllerState(VRController controller)
        {
            if (controller.mouseMode)
            {
                controller.mouseMode = false;
            }

            bool shouldHide = _hideLeftController && controller.node == XRNode.LeftHand;
            if (shouldHide)
            {
                if (controller.enabled)
                {
                    controller.enabled = false;
                }

                if (controller.gameObject.activeSelf)
                {
                    controller.gameObject.SetActive(false);
                }
            }
            else
            {
                if (!controller.gameObject.activeSelf)
                {
                    controller.gameObject.SetActive(true);
                }

                if (!controller.enabled)
                {
                    controller.enabled = true;
                }
            }
        }

        /// <summary>
        /// Updates <see cref="MainCamera"/> pose/FOV and syncs Beat Saber's native <see cref="SmoothCamera"/>
        /// (or yields cleanly to <c>Camera2</c> when installed).
        /// </summary>
        public void ApplyCamera(
            MainCamera? mainCamera,
            Vector3 headLocalPos,
            Quaternion headLocalRot,
            GamepadConfig config,
            SettingsManager? settingsManager,
            bool isGameplay)
        {
            Camera? cam = mainCamera != null ? mainCamera.camera : null;
            if (cam == null)
            {
                return;
            }

            if (cam.stereoTargetEye != StereoTargetEyeMask.None)
            {
                cam.stereoTargetEye = StereoTargetEyeMask.None;
                cam.ResetAspect();
            }

            if (Mathf.Abs(cam.fieldOfView - config.CameraFov) > 0.2f)
            {
                cam.fieldOfView = config.CameraFov;
                cam.ResetAspect();
            }

            cam.transform.localPosition = headLocalPos;
            cam.transform.localRotation = headLocalRot;

            if (!isGameplay)
            {
                return;
            }

            // When Camera2 is installed, Camera2 owns the desktop viewport and follows MainCamera.transform.
            // Never fight Camera2 by activating vanilla SmoothCamera on top of it.
            if (IsCamera2Installed)
            {
                return;
            }

            SyncOriginalSmoothCamera(config, settingsManager);
        }

        public void Dispose()
        {
            if (_hadSmoothCameraState && _smoothCamera != null)
            {
                _smoothCamera.enabled = _smoothCameraWasEnabled;
                _hadSmoothCameraState = false;
            }

            foreach ((VRController controller, bool wasEnabled, bool wasMouseMode, bool wasActive) in _restorableControllers)
            {
                if (controller != null)
                {
                    controller.gameObject.SetActive(wasActive);
                    controller.mouseMode = wasMouseMode;
                    controller.enabled = wasEnabled;
                }
            }

            _restorableControllers.Clear();
            _hideLeftController = false;

            foreach ((Behaviour component, bool wasEnabled) in _suspendedFpfc)
            {
                if (component != null)
                {
                    component.enabled = wasEnabled;
                }
            }

            _suspendedFpfc.Clear();
            _suspended = false;
            _smoothCamera = null;
            _smoothCameraCamera = null;
            _appliedFov = -1f;
        }

        private void SyncOriginalSmoothCamera(GamepadConfig config, SettingsManager? settingsManager)
        {
            if (_smoothCamera == null)
            {
                _smoothCamera = UnityEngine.Object.FindObjectOfType<SmoothCamera>(includeInactive: true);
                if (_smoothCamera == null)
                {
                    return;
                }

                _smoothCameraCamera = SmoothCameraComponentField?.GetValue(_smoothCamera) as Camera;
                _smoothCameraWasEnabled = _smoothCamera.enabled;
                _hadSmoothCameraState = true;
            }

            if (!config.UseSmoothCamera)
            {
                if (_smoothCamera.enabled)
                {
                    _smoothCamera.enabled = false;
                }

                _appliedUseSmooth = false;
                return;
            }

            bool needsReinit = !_smoothCamera.enabled
                || !_appliedUseSmooth
                || Mathf.Abs(_appliedFov - config.CameraFov) > 0.2f;

            if (needsReinit)
            {
                float posSmooth = 10f;
                float rotSmooth = 12f;
                bool thirdPerson = false;
                Vector3 thirdPersonPos = Vector3.zero;
                Vector3 thirdPersonRot = Vector3.zero;

                if (settingsManager != null)
                {
                    SmoothCameraSettings sc = settingsManager.settings.smoothCamera;
                    if (sc.smoothPosition > 0.1f)
                    {
                        posSmooth = sc.smoothPosition;
                    }

                    if (sc.smoothRotation > 0.1f)
                    {
                        rotSmooth = sc.smoothRotation;
                    }

                    thirdPerson = sc.thirdPersonEnabled;
                    thirdPersonPos = sc.thirdPersonPosition;
                    thirdPersonRot = sc.thirdPersonRotation;
                }

                _smoothCamera.enabled = true;
                float aspect = _smoothCameraCamera != null && _smoothCameraCamera.aspect > 0.1f
                    ? _smoothCameraCamera.aspect
                    : (float)Screen.width / Mathf.Max(1, Screen.height);

                // SmoothCamera.Init divides fieldOfView by _camera.aspect, so multiplying by aspect
                // produces the exact requested vertical FOV (e.g. 90° vertical ≈ 121° horizontal on 16:9).
                _smoothCamera.Init(
                    config.CameraFov * aspect,
                    posSmooth,
                    rotSmooth,
                    thirdPerson,
                    thirdPersonPos,
                    thirdPersonRot);

                if (_smoothCameraCamera != null)
                {
                    _smoothCameraCamera.stereoTargetEye = StereoTargetEyeMask.None;
                    _smoothCameraCamera.ResetAspect();
                    _smoothCameraCamera.fieldOfView = config.CameraFov;
                }

                _appliedFov = config.CameraFov;
                _appliedUseSmooth = true;
            }
            else if (_smoothCameraCamera != null && Mathf.Abs(_smoothCameraCamera.fieldOfView - config.CameraFov) > 0.2f)
            {
                // Re-assert high vertical FOV if SmoothCameraController re-ran Init with default 70° horizontal.
                _smoothCameraCamera.ResetAspect();
                _smoothCameraCamera.fieldOfView = config.CameraFov;
            }
        }
    }
}
