#nullable enable
using UnityEngine;
using UnityEngine.XR;
using XC.Core.Api;
using XC.Voice.Config;
using XC.Voice.Session;
using Zenject;

namespace XC.Voice.Input
{
    /// <summary>
    /// Polls VR controllers (via UnityEngine.XR.InputDevices, modeled after BeatSaberMultiplayerChat's InputManager)
    /// plus desktop keyboard 'V' fallback to drive Push-to-Talk (Hold) and Push-to-Toggle (Toggle).
    /// </summary>
    internal sealed class VoiceInputController : XcModuleBehaviour<VoiceModule>, ITickable
    {
        private const float TriggerThreshold = 0.85f;

        private readonly VoiceSession _session;
        private InputDevice _leftController;
        private InputDevice _rightController;
        private bool _wasActive;

        public VoiceInputController(IXcModuleState<VoiceModule> state, VoiceSession session)
            : base(state)
        {
            _session = session;
        }

        public void Tick()
        {
            if (!State.IsEnabled || _session.Status != VoiceConnectionStatus.Connected)
            {
                ResetInput();
                return;
            }

            VoiceActivationMode mode = _session.Config.ActivationMode;
            if (mode == VoiceActivationMode.VoiceActivity)
            {
                ResetInput();
                return;
            }

            bool isActive = CheckTriggerCondition();
            if (isActive && !_wasActive)
            {
                _wasActive = true;
                HandleKeybindDown(mode);
            }
            else if (!isActive && _wasActive)
            {
                _wasActive = false;
                HandleKeybindUp(mode);
            }
        }

        /// <summary>Human-readable summary shown in Settings (modeled after BeatSaberMultiplayerChat).</summary>
        public static string DescribeKeybind(VoiceConfig config)
        {
            if (config.ActivationMode == VoiceActivationMode.VoiceActivity)
            {
                return "Automatic microphone activation using the noise gate";
            }

            string verb = config.ActivationMode == VoiceActivationMode.Hold ? "Hold" : "Press";
            string action = config.ActivationMode == VoiceActivationMode.Hold ? "to speak" : "to mute / unmute";

            if (config.Keybind == VoiceKeybind.KeyboardV)
            {
                return $"{verb} V on your keyboard {action}";
            }

            string button = config.Keybind switch
            {
                VoiceKeybind.PrimaryButton => "the primary button (A / X)",
                VoiceKeybind.SecondaryButton => "the secondary button (B / Y)",
                VoiceKeybind.Trigger => "the trigger",
                VoiceKeybind.StickPress => "the thumbstick down",
                _ => "the activation button",
            };

            string hand = config.KeybindController switch
            {
                VoiceKeybindController.Left => "on the left controller",
                VoiceKeybindController.Right => "on the right controller",
                _ => "on either controller",
            };

            return $"{verb} {button} {hand} {action} (or keyboard V)";
        }

        protected override void OnModuleEnabled()
        {
            _leftController = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            _rightController = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            InputDevices.deviceConnected += OnDeviceConnected;
            InputDevices.deviceDisconnected += OnDeviceDisconnected;
            _wasActive = false;
        }

        protected override void OnModuleDisabled()
        {
            InputDevices.deviceConnected -= OnDeviceConnected;
            InputDevices.deviceDisconnected -= OnDeviceDisconnected;
            ResetInput();
        }

        private void OnDeviceConnected(InputDevice device)
        {
            if (!device.isValid)
            {
                return;
            }

            if ((device.characteristics & InputDeviceCharacteristics.HeldInHand) == 0
                || (device.characteristics & InputDeviceCharacteristics.Controller) == 0)
            {
                return;
            }

            if ((device.characteristics & InputDeviceCharacteristics.Left) != 0)
            {
                _leftController = device;
            }

            if ((device.characteristics & InputDeviceCharacteristics.Right) != 0)
            {
                _rightController = device;
            }
        }

        private void OnDeviceDisconnected(InputDevice device)
        {
            if (device == _leftController)
            {
                _leftController = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            }

            if (device == _rightController)
            {
                _rightController = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            }
        }

        private void HandleKeybindDown(VoiceActivationMode mode)
        {
            if (mode == VoiceActivationMode.Hold)
            {
                _session.SetPushToTalkHeld(true);
            }
            else if (mode == VoiceActivationMode.Toggle)
            {
                _session.ToggleMute();
            }
        }

        private void HandleKeybindUp(VoiceActivationMode mode)
        {
            if (mode == VoiceActivationMode.Hold)
            {
                _session.SetPushToTalkHeld(false);
            }
        }

        private void ResetInput()
        {
            if (_wasActive)
            {
                _wasActive = false;
            }

            _session.SetPushToTalkHeld(false);
        }

        private bool CheckTriggerCondition()
        {
            if (UnityEngine.Input.GetKey(KeyCode.V))
            {
                return true;
            }

            VoiceKeybind keybind = _session.Config.Keybind;
            if (keybind == VoiceKeybind.KeyboardV)
            {
                return false;
            }

            switch (_session.Config.KeybindController)
            {
                case VoiceKeybindController.Left:
                    return IsPressed(ref _leftController, XRNode.LeftHand, keybind);
                case VoiceKeybindController.Right:
                    return IsPressed(ref _rightController, XRNode.RightHand, keybind);
                case VoiceKeybindController.Either:
                default:
                    return IsPressed(ref _leftController, XRNode.LeftHand, keybind)
                        || IsPressed(ref _rightController, XRNode.RightHand, keybind);
            }
        }

        private static bool IsPressed(ref InputDevice device, XRNode node, VoiceKeybind keybind)
        {
            if (!device.isValid)
            {
                device = InputDevices.GetDeviceAtXRNode(node);
                if (!device.isValid)
                {
                    return false;
                }
            }

            switch (keybind)
            {
                case VoiceKeybind.PrimaryButton:
                    return device.TryGetFeatureValue(CommonUsages.primaryButton, out bool primary) && primary;
                case VoiceKeybind.SecondaryButton:
                    return device.TryGetFeatureValue(CommonUsages.secondaryButton, out bool secondary) && secondary;
                case VoiceKeybind.StickPress:
                    return device.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out bool stick) && stick;
                case VoiceKeybind.Trigger:
                    return device.TryGetFeatureValue(CommonUsages.trigger, out float trigger) && trigger >= TriggerThreshold;
                default:
                    return false;
            }
        }
    }
}
