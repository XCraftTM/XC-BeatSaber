#nullable enable
using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.XR;
using XC.Core.Api;
using XC.Core.Config;
using XC.Gamepad.Config;
using XC.Gamepad.Input;
using XC.Gamepad.Patches;
using Zenject;
using IPALogger = IPA.Logging.Logger;

namespace XC.Gamepad.Core
{
    /// <summary>
    /// App-scoped runtime coordinator for XC.Gamepad.
    /// Owns configuration persistence, XInput polling, Harmony patch lifecycle, and virtual VR poses.
    /// Completely inert when a real VR headset is active (<see cref="IVRPlatformHelper.vrPlatformSDK"/> != Unknown).
    /// </summary>
    internal sealed class GamepadRuntime : IInitializable, ITickable, IDisposable
    {
        private const string ConfigName = "XC.Gamepad";
        private const string HarmonyId = "com.xc.beatsaber.gamepad";

        private readonly JsonConfigStore _store;
        private readonly IXcModuleState<GamepadModule> _moduleState;
        private readonly IVRPlatformHelper _vrPlatformHelper;
        private readonly IPALogger _logger;
        private readonly GamepadInputReader _inputReader = new GamepadInputReader();

        private Harmony? _harmony;
        private bool _lastActive;
        private bool _lastConnected;
        private int _lastSlotMask;
        private bool _disposed;

        /// <summary>Current app-wide runtime instance used by Harmony patch gates.</summary>
        public static GamepadRuntime? Current { get; private set; }

        public GamepadRuntime(
            JsonConfigStore store,
            IXcModuleState<GamepadModule> moduleState,
            IVRPlatformHelper vrPlatformHelper,
            IPALogger logger)
        {
            _store = store;
            _moduleState = moduleState;
            _vrPlatformHelper = vrPlatformHelper;
            _logger = logger;

            Config = _store.Load<GamepadConfig>(ConfigName);
            if (Config.TuningVersion < 5)
            {
                if (Config.TuningVersion < 4)
                {
                    Config.NoteAimOffset = GamepadConfig.DefaultNoteAimOffset;
                    Config.AddedSaberMovement = GamepadConfig.DefaultAddedSaberMovement;
                    Config.SaberZOffset = GamepadConfig.DefaultSaberZOffset;
                    Config.AvoidHazards = true;
                    Config.HoldSwingDirection = true;
                }

                Config.SaberRotationSpeed = GamepadConfig.DefaultSaberRotationSpeed;
                Config.TuningVersion = 5;
                Config.Clamp();
                _store.Save(ConfigName, Config);
            }
            else
            {
                Config.Clamp();
            }

            if (_store.LastError != null)
            {
                _logger.Warn(_store.LastError);
            }
        }

        /// <summary>Raised when config, module enable state, or controller connection state changes.</summary>
        public event Action? Changed;

        /// <summary>Persisted configuration.</summary>
        public GamepadConfig Config { get; }

        /// <summary>True when Beat Saber is running without a VR headset (<see cref="VRPlatformSDK.Unknown"/>).</summary>
        public bool IsDeviceless => _vrPlatformHelper.vrPlatformSDK == VRPlatformSDK.Unknown;

        /// <summary>True when the XC.Gamepad module is enabled in XC.Core.</summary>
        public bool IsModuleEnabled => _moduleState.IsEnabled;

        /// <summary>True when XC.Gamepad is allowed to operate (enabled AND running without a VR headset).</summary>
        public bool IsActive => !_disposed && IsModuleEnabled && IsDeviceless;

        /// <summary>True when the selected XInput controller slot is currently connected.</summary>
        public bool IsControllerConnected => _inputReader.Current.IsControllerConnected;

        /// <summary>Bitmask of connected XInput controller slots (bits 0..3).</summary>
        public int ConnectedSlotMask => _inputReader.ConnectedSlotMask;

        /// <summary>Latest per-frame input snapshot.</summary>
        public GamepadSnapshot Snapshot => _inputReader.Current;

        /// <summary>True when Windows reports touchscreen hardware or Unity exposes a Touchscreen device.</summary>
        public bool IsTouchscreenPresent => _inputReader.IsTouchscreenPresent;

        /// <summary>Maximum simultaneous touch contacts supported by the Windows touchscreen.</summary>
        public int MaxTouchContacts => _inputReader.MaxTouchContacts;

        /// <summary>True when touch controls are enabled and touch was the most recently used input device.</summary>
        public bool IsUsingTouch => Config.EnableTouchControls && _inputReader.IsTouchPrimary;

        /// <summary>True if touch controls are enabled and a touch contact occurred within <paramref name="windowSeconds"/>.</summary>
        public bool WasTouchActiveRecently(float windowSeconds = 0.5f) =>
            Config.EnableTouchControls && _inputReader.WasTouchActiveRecently(windowSeconds);

        /// <summary>Clears per-hand touch pointer locks (call on gameplay start/pause).</summary>
        public void ResetTouchHands() => _inputReader.ResetTouchHands();

        /// <summary>Human-readable device label for BeatLeader replay metadata.</summary>
        public string ActiveControllerLabel => IsUsingTouch
            ? "Touchscreen"
            : (IsControllerConnected ? "Gamepad" : "Mouse + Keyboard");

        /// <summary>True when a gameplay scene is active and driving gameplay poses.</summary>
        public bool IsInGameplay { get; set; }

        /// <summary>True when the active gameplay scene is paused.</summary>
        public bool IsGameplayPaused { get; set; }

        /// <summary>True when DevicelessVRHelper pose &amp; input overrides should return our virtual poses.</summary>
        public bool OverridePoses { get; set; }

        /// <summary>Virtual head position (local to VR origin).</summary>
        public Vector3 HeadPosition { get; set; } = new Vector3(0f, GamepadConfig.DefaultCameraHeight, 0f);

        /// <summary>Virtual head rotation (local to VR origin).</summary>
        public Quaternion HeadRotation { get; set; } = Quaternion.identity;

        /// <summary>Virtual left controller position.</summary>
        public Vector3 LeftHandPosition { get; set; } = new Vector3(-0.35f, 1.05f, 0.35f);

        /// <summary>Virtual left controller rotation.</summary>
        public Quaternion LeftHandRotation { get; set; } = Quaternion.identity;

        /// <summary>Virtual right controller position.</summary>
        public Vector3 RightHandPosition { get; set; } = new Vector3(0.35f, 1.05f, 0.35f);

        /// <summary>Virtual right controller rotation.</summary>
        public Quaternion RightHandRotation { get; set; } = Quaternion.identity;

        /// <summary>Virtual left trigger value returned to DevicelessVRHelper when <see cref="OverridePoses"/> is true.</summary>
        public float LeftTriggerValue { get; set; }

        /// <summary>Virtual right trigger value returned to DevicelessVRHelper when <see cref="OverridePoses"/> is true.</summary>
        public float RightTriggerValue { get; set; }

        /// <summary>Virtual thumbstick scroll vector returned to DevicelessVRHelper when <see cref="OverridePoses"/> is true.</summary>
        public Vector2 MenuScrollValue { get; set; }

        /// <summary>True when the virtual menu/pause button is held.</summary>
        public bool PauseButtonHeld { get; set; }

        /// <summary>True on the frame the virtual menu/pause button was pressed.</summary>
        public bool PauseButtonDown { get; set; }

        public void Initialize()
        {
            Current = this;
            _moduleState.EnabledChanged += OnModuleEnabledChanged;

            try
            {
                _harmony = new Harmony(HarmonyId);
                _harmony.PatchAll(Assembly.GetExecutingAssembly());
                OpenXrStartupBypassPatch.TryApply(_harmony, _logger);
                BeatLeaderCompatPatch.TryApply(_harmony, _logger);
                _logger.Info($"XC.Gamepad initialized (vrPlatformSDK={_vrPlatformHelper.vrPlatformSDK}, active={IsActive}).");
            }
            catch (Exception ex)
            {
                _logger.Error($"XC.Gamepad Harmony patching failed: {ex}");
                _moduleState.ReportFailure("Harmony patching", ex);
            }

            _lastActive = IsActive;
            NotifyChanged();
        }

        public void Tick()
        {
            if (_disposed)
            {
                return;
            }

            bool active = IsActive;
            if (!active)
            {
                OverridePoses = false;
                PauseButtonHeld = false;
                PauseButtonDown = false;
                _inputReader.StopAllRumble();
                if (_lastActive)
                {
                    _lastActive = false;
                    NotifyChanged();
                }

                return;
            }

            GamepadSnapshot snapshot = _inputReader.Poll(Config);
            if (_lastActive != active
                || _lastConnected != snapshot.IsControllerConnected
                || _lastSlotMask != _inputReader.ConnectedSlotMask)
            {
                _lastActive = active;
                _lastConnected = snapshot.IsControllerConnected;
                _lastSlotMask = _inputReader.ConnectedSlotMask;
                NotifyChanged();
            }
        }

        /// <summary>Persists config changes immediately and notifies subscribers.</summary>
        public void SaveConfig()
        {
            Config.Clamp();
            if (!_store.Save(ConfigName, Config))
            {
                _logger.Warn(_store.LastError ?? "Saving XC.Gamepad config failed.");
            }

            if (!Config.EnableRumble)
            {
                _inputReader.StopAllRumble();
            }

            NotifyChanged();
        }

        /// <summary>Routes a Beat Saber haptic pulse to the active XInput controller.</summary>
        public void TriggerHaptic(XRNode node, float duration, float strength)
        {
            if (!IsActive)
            {
                return;
            }

            _inputReader.TriggerHaptic(node, duration, strength, Config);
        }

        /// <summary>Stops vibration for the given hand.</summary>
        public void StopHaptic(XRNode node) => _inputReader.StopHaptic(node);

        /// <summary>Stops all controller vibration immediately.</summary>
        public void StopAllHaptics() => _inputReader.StopAllRumble();

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _moduleState.EnabledChanged -= OnModuleEnabledChanged;
            _inputReader.Dispose();
            OverridePoses = false;

            if (_harmony != null)
            {
                try
                {
                    _harmony.UnpatchSelf();
                }
                catch (Exception ex)
                {
                    _logger.Warn($"XC.Gamepad unpatch error: {ex.Message}");
                }

                _harmony = null;
            }

            if (ReferenceEquals(Current, this))
            {
                Current = null;
            }
        }

        private void OnModuleEnabledChanged(bool enabled)
        {
            if (!enabled)
            {
                OverridePoses = false;
                _inputReader.StopAllRumble();
            }

            _lastActive = IsActive;
            NotifyChanged();
        }

        private void NotifyChanged() => Changed?.Invoke();
    }
}
