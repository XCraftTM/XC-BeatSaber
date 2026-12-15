#nullable enable
using System;
using XC.Core.Api;
using XC.Gamepad.Core;

namespace XC.Gamepad.UI
{
    /// <summary>Live status line for XC Gamepad shown in the XC Hub and Settings header.</summary>
    internal sealed class GamepadStatus : IXcModuleStatus, IDisposable
    {
        private readonly GamepadRuntime _runtime;
        private string _last = string.Empty;

        public GamepadStatus(GamepadRuntime runtime)
        {
            _runtime = runtime;
            _runtime.Changed += OnChanged;
        }

        public event Action? StatusChanged;

        public string StatusText
        {
            get
            {
                if (!_runtime.IsModuleEnabled)
                {
                    return "<color=#9AA5AD>Disabled</color>";
                }

                if (!_runtime.IsDeviceless)
                {
                    return "<color=#9AA5AD>Dormant (VR headset active)</color>";
                }

                if (_runtime.IsUsingTouch)
                {
                    return _runtime.Config.TouchMode == Config.TouchGameplayMode.Direct
                        ? "<color=#7CFC8A>Active</color> - Touchscreen (2-Finger Direct)"
                        : "<color=#7CFC8A>Active</color> - Touchscreen (Swipe)";
                }

                if (_runtime.IsControllerConnected)
                {
                    return $"<color=#7CFC8A>Active</color> - Controller {_runtime.Config.ControllerIndex} connected";
                }

                if (_runtime.Config.EnableTouchControls && _runtime.IsTouchscreenPresent)
                {
                    int pts = _runtime.MaxTouchContacts;
                    return pts > 0
                        ? $"<color=#7CFC8A>Active</color> - Windows Touchscreen ({pts} pts)"
                        : "<color=#7CFC8A>Active</color> - Windows Touchscreen";
                }

                if (_runtime.Config.UseMouseMode)
                {
                    return "<color=#7CFC8A>Active</color> - Mouse + Keyboard mode";
                }

                return $"<color=#FFD54F>Ready (No VR)</color> - Waiting for Controller {_runtime.Config.ControllerIndex}";
            }
        }

        public void Dispose() => _runtime.Changed -= OnChanged;

        private void OnChanged()
        {
            string text = StatusText;
            if (text != _last)
            {
                _last = text;
                StatusChanged?.Invoke();
            }
        }
    }
}
