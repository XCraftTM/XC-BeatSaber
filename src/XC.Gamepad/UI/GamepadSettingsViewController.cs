#nullable enable
using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using XC.Gamepad.Config;
using XC.Gamepad.Core;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Theme;
using Zenject;

namespace XC.Gamepad.UI
{
    /// <summary>
    /// BSML-free XC.UI tabbed settings screen for XC.Gamepad (General | Gameplay | Camera | Leaderboard).
    /// Changes persist immediately to <c>UserData/XC/XC.Gamepad.json</c>.
    /// </summary>
    internal sealed class GamepadSettingsViewController : XcViewController
    {
        private const float PageWidth = 104f;
        private static readonly string[] TabLabels = { "General", "Gameplay", "Camera", "Leaderboard" };

        private GamepadRuntime _runtime = null!;
        private GamepadStatus _status = null!;
        private bool _built;
        private bool _suppressCallbacks;
        private int _activeTab;

        // Status banner
        private XcText? _statusLineText;
        private XcText? _detailLineText;

        // Tabs & panels
        private XcSegmentedTabs? _tabs;
        private XcScrollArea? _generalScroll;
        private XcScrollArea? _gameplayScroll;
        private XcScrollArea? _cameraScroll;
        private XcScrollArea? _leaderboardCard;

        // General controls
        private XcSlider? _controllerIndex;
        private XcToggle? _useMouseMode;
        private XcToggle? _enableTouchControls;
        private XcChoice? _touchMode;
        private XcSlider? _touchSensitivity;
        private XcToggle? _touchAutoAim;
        private XcToggle? _touchDisableWalls;
        private XcSlider? _deadzone;
        private XcSlider? _lookSpeed;
        private XcToggle? _enableRumble;
        private XcSlider? _rumbleStrength;

        // Gameplay controls
        private XcToggle? _autoMoveSabers;
        private XcToggle? _onlyMoveOnInput;
        private XcToggle? _moveWithTriggers;
        private XcToggle? _avoidHazards;
        private XcToggle? _holdSwingDirection;
        private XcSlider? _saberSpeed;
        private XcSlider? _saberRotationSpeed;
        private XcSlider? _addedSaberMovement;
        private XcSlider? _noteAimOffset;
        private XcSlider? _saberZOffset;

        // Camera controls
        private XcToggle? _useSmoothCamera;
        private XcSlider? _cameraFov;
        private XcSlider? _cameraHeight;
        private XcSlider? _cameraZOffset;
        private XcToggle? _subtleCameraMotion;

        // Leaderboard controls
        private XcToggle? _useCustomChar;
        private XcToggle? _useTimingScoring;
        private XcToggle? _allowCustomUpload;
        private XcCard? _noteCard;
        private XcText? _noteText;

        [Inject]
        public void Construct(GamepadRuntime runtime, GamepadStatus status)
        {
            _runtime = runtime;
            _status = status;
        }

        /// <inheritdoc />
        protected override void BuildUi(XcVStack root)
        {
            root.Spacing(1.5f).Padding(0, 0, 1, 0);

            // 1. LIVE STATUS CARD
            var statusCard = new XcCard(XcCardVariant.Default, XcRadius.Md, name: "GamepadStatusCard")
                .Padding(3, 2)
                .Spacing(0f)
                .FitVertical();
            statusCard.Width(PageWidth);

            var statusRow = new XcHStack()
                .Spacing(2.0f)
                .Align(TextAnchor.MiddleLeft)
                .ExpandChildren(width: false, height: false);
            statusRow.ExpandWidth();

            var icon = new XcIcon(XcIconId.Gamepad, 4.4f).Color(p => p.AccentSecondary);
            var statusCol = new XcVStack().Spacing(0.2f).Align(TextAnchor.MiddleLeft).ExpandChildren(width: true, height: false);
            statusCol.ExpandWidth();
            _statusLineText = new XcText(string.Empty, XcTextStyle.Label).Bold().Wrap(false);
            _statusLineText.ExpandWidth();
            _detailLineText = new XcText(string.Empty, XcTextStyle.Caption).Wrap(false).Color(p => p.TextSecondary);
            _detailLineText.ExpandWidth();
            statusCol.Add(_statusLineText, _detailLineText);

            statusRow.Add(icon, statusCol);
            statusCard.Add(statusRow);

            // 2. TAB BAR
            _tabs = new XcSegmentedTabs(TabLabels, _activeTab, XcTabVariant.Pill)
                .OnSelect(idx =>
                {
                    _activeTab = idx;
                    ApplyActiveTab();
                });
            _tabs.Size(PageWidth, 6.2f);
            _tabs.Layout.minHeight = 6.2f;
            _tabs.Layout.flexibleHeight = 0f;

            // TAB 0: GENERAL
            _generalScroll = new XcScrollArea(height: 50f, showBackground: true, autoHeight: true);
            _generalScroll.Width(PageWidth);

            _controllerIndex = new XcSlider(1f, 4f, 1f, step: 1f, integerOnly: true, v => $"Slot {v:0}")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _runtime.Config.ControllerIndex = Mathf.RoundToInt(v);
                    _runtime.SaveConfig();
                });
            _useMouseMode = new XcToggle(false).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _runtime.Config.UseMouseMode = v;
                _runtime.SaveConfig();
            });
            _enableTouchControls = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _runtime.Config.EnableTouchControls = v;
                _runtime.SaveConfig();
            });
            _touchMode = new XcChoice(new[] { "Direct (2 Fingers)", "Swipe (Auto-Aim)" }, 0).OnChange((idx, _) =>
            {
                if (_suppressCallbacks) return;
                _runtime.Config.TouchMode = idx == 1 ? TouchGameplayMode.Swipe : TouchGameplayMode.Direct;
                _runtime.SaveConfig();
            });
            _touchSensitivity = new XcSlider(0.4f, 2.5f, GamepadConfig.DefaultTouchSensitivity, step: 0.1f, integerOnly: false, v => $"{v.ToString("0.0", CultureInfo.InvariantCulture)}x")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _runtime.Config.TouchSensitivity = v;
                    _runtime.SaveConfig();
                });
            _touchAutoAim = new XcToggle(false).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _runtime.Config.TouchAutoAim = v;
                _runtime.SaveConfig();
            });
            _touchDisableWalls = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _runtime.Config.TouchDisableWalls = v;
                _runtime.SaveConfig();
            });
            _deadzone = new XcSlider(5f, 50f, 15f, step: 1f, integerOnly: true, v => $"{v:0} %")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _runtime.Config.Deadzone = v / 100f;
                    _runtime.SaveConfig();
                });
            _lookSpeed = new XcSlider(0.2f, 3.0f, 1.0f, step: 0.1f, integerOnly: false, v => $"{v.ToString("0.0", CultureInfo.InvariantCulture)}x")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _runtime.Config.JoystickLookSpeed = v;
                    _runtime.SaveConfig();
                });
            _enableRumble = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _runtime.Config.EnableRumble = v;
                _runtime.SaveConfig();
            });
            _rumbleStrength = new XcSlider(0f, 100f, 75f, step: 5f, integerOnly: true, v => v <= 0.1f ? "Off" : $"{v:0} %")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _runtime.Config.RumbleStrength = v / 100f;
                    _runtime.SaveConfig();
                });

            _generalScroll.Add(
                new XcSettingRow("Touchscreen controls", _enableTouchControls, "Native Windows multi-touch: 2 fingers = 2 sabers, direct menu tap & 3-finger pause"),
                new XcSettingRow("Touch gameplay mode", _touchMode, "Direct tracks each finger on the cut plane; Swipe glides to notes and slashes on swipe"),
                new XcSettingRow("Touch sensitivity", _touchSensitivity, "Swipe slash rotation speed and menu drag speed"),
                new XcSettingRow("Touch note assist", _touchAutoAim, "Gently magnetize sabers toward nearby notes in Direct touch mode"),
                new XcSettingRow("Touch disable wall hits", _touchDisableWalls, "Disable head-in-wall hits while playing on a touchscreen (no crouch triggers needed)"),
                new XcSettingRow("Controller slot", _controllerIndex, "XInput controller index (1-4)"),
                new XcSettingRow("Mouse & keyboard mode", _useMouseMode, "Control sabers and menus without an XInput gamepad"),
                new XcSettingRow("Stick deadzone", _deadzone),
                new XcSettingRow("Menu look speed", _lookSpeed),
                new XcSettingRow("Controller rumble", _enableRumble),
                new XcSettingRow("Rumble strength", _rumbleStrength));

            // TAB 1: GAMEPLAY
            _gameplayScroll = new XcScrollArea(height: 50f, showBackground: true, autoHeight: true);
            _gameplayScroll.Width(PageWidth);

            _autoMoveSabers = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _runtime.Config.AutoMoveSabers = v;
                _runtime.SaveConfig();
            });
            _onlyMoveOnInput = new XcToggle(false).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _runtime.Config.OnlyMoveOnInput = v;
                _runtime.SaveConfig();
            });
            _moveWithTriggers = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _runtime.Config.MovePlayerWithTriggers = v;
                _runtime.SaveConfig();
            });
            _avoidHazards = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _runtime.Config.AvoidHazards = v;
                _runtime.SaveConfig();
            });
            _holdSwingDirection = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _runtime.Config.HoldSwingDirection = v;
                _runtime.SaveConfig();
            });
            _saberSpeed = new XcSlider(0.2f, 2.5f, GamepadConfig.DefaultSaberMovementSpeed, step: 0.1f, integerOnly: false, v => $"{v.ToString("0.0", CultureInfo.InvariantCulture)}x")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _runtime.Config.SaberMovementSpeed = v;
                    _runtime.SaveConfig();
                });
            _saberRotationSpeed = new XcSlider(5f, 45f, GamepadConfig.DefaultSaberRotationSpeed, step: 1f, integerOnly: true, v => $"{v:0}")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _runtime.Config.SaberRotationSpeed = v;
                    _runtime.SaveConfig();
                });
            _addedSaberMovement = new XcSlider(0.12f, 0.55f, GamepadConfig.DefaultAddedSaberMovement, step: 0.02f, integerOnly: false, v => $"{v.ToString("0.00", CultureInfo.InvariantCulture)} m")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _runtime.Config.AddedSaberMovement = v;
                    _runtime.SaveConfig();
                });
            _noteAimOffset = new XcSlider(0.00f, 0.60f, GamepadConfig.DefaultNoteAimOffset, step: 0.02f, integerOnly: false, v => $"{v.ToString("0.00", CultureInfo.InvariantCulture)} m")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _runtime.Config.NoteAimOffset = v;
                    _runtime.SaveConfig();
                });
            _saberZOffset = new XcSlider(-0.40f, 0.40f, GamepadConfig.DefaultSaberZOffset, step: 0.02f, integerOnly: false, v => $"{v.ToString("0.00", CultureInfo.InvariantCulture)} m")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _runtime.Config.SaberZOffset = v;
                    _runtime.SaveConfig();
                });

            var resetMovementBtn = new XcButton("Reset Movement", XcButtonVariant.Secondary, XcButtonSize.Sm)
                .OnClick(() =>
                {
                    _runtime.Config.AutoMoveSabers = true;
                    _runtime.Config.OnlyMoveOnInput = false;
                    _runtime.Config.AvoidHazards = true;
                    _runtime.Config.HoldSwingDirection = true;
                    _runtime.Config.SaberMovementSpeed = GamepadConfig.DefaultSaberMovementSpeed;
                    _runtime.Config.SaberRotationSpeed = GamepadConfig.DefaultSaberRotationSpeed;
                    _runtime.Config.AddedSaberMovement = GamepadConfig.DefaultAddedSaberMovement;
                    _runtime.Config.NoteAimOffset = GamepadConfig.DefaultNoteAimOffset;
                    _runtime.Config.SaberZOffset = GamepadConfig.DefaultSaberZOffset;
                    _runtime.SaveConfig();
                    RefreshVisuals();
                    ShowToast("Reset saber movement to smooth defaults", XcBadgeVariant.Info, 1.5f);
                });
            resetMovementBtn.Width(28f);

            _gameplayScroll.Add(
                new XcSettingRow("Auto-aim sabers", _autoMoveSabers, "Smoothly glide sabers toward upcoming notes"),
                new XcSettingRow("Aim only on stick input", _onlyMoveOnInput, "Glide toward notes only while a stick is deflected"),
                new XcSettingRow("Dodge walls with triggers", _moveWithTriggers, "LT/RT lean, both crouch (off disables head-wall hits)"),
                new XcSettingRow("Dodge bombs & wrong notes", _avoidHazards, "Actively evade bombs, wrong-color notes, and idle saber overlap"),
                new XcSettingRow("Hold swing angle", _holdSwingDirection, "Keep saber at its rim angle after a swing instead of snapping back to center"),
                new XcSettingRow("Saber glide speed", _saberSpeed, "Smooth approach speed toward upcoming notes"),
                new XcSettingRow("Saber rotation speed", _saberRotationSpeed, "Smooth S-curve swing speed on the rotation axis (lower = smoother 100°/60° arc, higher = faster)"),
                new XcSettingRow("Arm pivot radius", _addedSaberMovement, "Pendulum circle radius behind the handle (0.34 m default)"),
                new XcSettingRow("Pre-cut note offset", _noteAimOffset, "Optional extra offset opposite the cut arrow"),
                new XcSettingRow("Saber Z offset", _saberZOffset),
                new XcSettingRow("Movement defaults", resetMovementBtn));

            // TAB 2: CAMERA
            _cameraScroll = new XcScrollArea(height: 50f, showBackground: true, autoHeight: true);
            _cameraScroll.Width(PageWidth);

            _useSmoothCamera = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _runtime.Config.UseSmoothCamera = v;
                _runtime.SaveConfig();
            });
            _cameraFov = new XcSlider(60f, 120f, 90f, step: 5f, integerOnly: true, v => $"{v:0}°")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _runtime.Config.CameraFov = v;
                    _runtime.SaveConfig();
                });
            _cameraHeight = new XcSlider(1.20f, 2.10f, GamepadConfig.DefaultCameraHeight, step: 0.05f, integerOnly: false, v => $"{v.ToString("0.00", CultureInfo.InvariantCulture)} m")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _runtime.Config.CameraHeight = v;
                    _runtime.SaveConfig();
                });
            _cameraZOffset = new XcSlider(-1.50f, 0.40f, GamepadConfig.DefaultCameraZOffset, step: 0.05f, integerOnly: false, v => $"{v.ToString("0.00", CultureInfo.InvariantCulture)} m")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _runtime.Config.CameraZOffset = v;
                    _runtime.SaveConfig();
                });
            _subtleCameraMotion = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _runtime.Config.SubtleCameraMotion = v;
                _runtime.SaveConfig();
            });

            var resetCamBtn = new XcButton("Reset Camera", XcButtonVariant.Secondary, XcButtonSize.Sm)
                .OnClick(() =>
                {
                    _runtime.Config.UseSmoothCamera = true;
                    _runtime.Config.CameraHeight = GamepadConfig.DefaultCameraHeight;
                    _runtime.Config.CameraZOffset = GamepadConfig.DefaultCameraZOffset;
                    _runtime.Config.CameraFov = GamepadConfig.DefaultCameraFov;
                    _runtime.Config.SubtleCameraMotion = true;
                    _runtime.SaveConfig();
                    RefreshVisuals();
                    ShowToast("Reset camera settings to defaults", XcBadgeVariant.Info, 1.5f);
                });
            resetCamBtn.Width(26f);

            _cameraScroll.Add(
                new XcSettingRow("Use Smooth Camera", _useSmoothCamera, "Automatically yields viewport control to Camera2 when installed"),
                new XcSettingRow("Camera FOV", _cameraFov, "Vertical field of view (90° default)"),
                new XcSettingRow("Camera height", _cameraHeight),
                new XcSettingRow("Camera Z offset", _cameraZOffset),
                new XcSettingRow("Subtle camera motion", _subtleCameraMotion),
                new XcSettingRow("Camera defaults", resetCamBtn));

            // TAB 3: LEADERBOARD
            _leaderboardCard = new XcScrollArea(height: 50f, showBackground: true, autoHeight: true);
            _leaderboardCard.Content.Spacing(1.4f);
            _leaderboardCard.Width(PageWidth);

            _useCustomChar = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _runtime.Config.UseCustomCharacteristic = v;
                _runtime.SaveConfig();
                RefreshVisuals();
            });
            _useTimingScoring = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _runtime.Config.UseTimingScoring = v;
                _runtime.SaveConfig();
            });
            _allowCustomUpload = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _runtime.Config.AllowCustomLeaderboardUpload = v;
                _runtime.SaveConfig();
                RefreshVisuals();
            });

            _noteCard = new XcCard(XcCardVariant.Outlined, XcRadius.Sm).Padding(3, 2).FitVertical();
            _noteCard.ExpandWidth();
            _noteText = new XcText(string.Empty, XcTextStyle.Caption).Wrap().Color(p => p.TextSecondary);
            _noteText.ExpandWidth();
            _noteCard.Add(_noteText);

            _leaderboardCard.Add(
                new XcSettingRow("Use -XC_Gamepad mode", _useCustomChar, "Expose dedicated -XC_Gamepad characteristic on custom songs"),
                new XcSettingRow("Timing-based scoring", _useTimingScoring, "Fair timing accuracy and full swing scoring in gamepad mode"),
                new XcSettingRow("Submit to XC Gamepad Leaderboard", _allowCustomUpload, "Upload scores on -XC_Gamepad custom leaderboards; standard VR leaderboards stay strictly blocked"),
                _noteCard);

            root.Add(statusCard, _tabs, _generalScroll, _gameplayScroll, _cameraScroll, _leaderboardCard);

            _built = true;
            RefreshVisuals();
        }

        /// <inheritdoc />
        protected override void OnActivated(bool firstActivation)
        {
            _runtime.Changed -= OnRuntimeChanged;
            _runtime.Changed += OnRuntimeChanged;
            if (_built)
            {
                RefreshVisuals();
            }
        }

        /// <inheritdoc />
        protected override void OnDeactivated()
        {
            _runtime.Changed -= OnRuntimeChanged;
        }

        /// <inheritdoc />
        protected override void OnDestroy()
        {
            if (_runtime != null)
            {
                _runtime.Changed -= OnRuntimeChanged;
            }

            base.OnDestroy();
        }

        private void OnRuntimeChanged()
        {
            if (_built)
            {
                RefreshVisuals();
            }
        }

        private void ApplyActiveTab()
        {
            _generalScroll?.Visible(_activeTab == 0);
            _gameplayScroll?.Visible(_activeTab == 1);
            _cameraScroll?.Visible(_activeTab == 2);
            _leaderboardCard?.Visible(_activeTab == 3);
            RebuildAllLayouts();
        }

        private void RefreshVisuals()
        {
            if (!_built)
            {
                return;
            }

            _suppressCallbacks = true;
            try
            {
                if (_statusLineText != null) _statusLineText.Text = _status.StatusText;
                if (_detailLineText != null) _detailLineText.Text = BuildDetailLine();

                _tabs?.Select(_activeTab, notify: false);

                // General
                _enableTouchControls?.SetValue(_runtime.Config.EnableTouchControls, notify: false);
                _touchMode?.Select(_runtime.Config.TouchMode == TouchGameplayMode.Swipe ? 1 : 0, notify: false);
                _touchSensitivity?.SetValue(_runtime.Config.TouchSensitivity, notify: false);
                _touchAutoAim?.SetValue(_runtime.Config.TouchAutoAim, notify: false);
                _touchDisableWalls?.SetValue(_runtime.Config.TouchDisableWalls, notify: false);
                _controllerIndex?.SetValue(_runtime.Config.ControllerIndex, notify: false);
                _useMouseMode?.SetValue(_runtime.Config.UseMouseMode, notify: false);
                _deadzone?.SetValue(Mathf.Round(_runtime.Config.Deadzone * 100f), notify: false);
                _lookSpeed?.SetValue(_runtime.Config.JoystickLookSpeed, notify: false);
                _enableRumble?.SetValue(_runtime.Config.EnableRumble, notify: false);
                _rumbleStrength?.SetValue(Mathf.Round(_runtime.Config.RumbleStrength * 100f), notify: false);

                // Gameplay
                _autoMoveSabers?.SetValue(_runtime.Config.AutoMoveSabers, notify: false);
                _onlyMoveOnInput?.SetValue(_runtime.Config.OnlyMoveOnInput, notify: false);
                _moveWithTriggers?.SetValue(_runtime.Config.MovePlayerWithTriggers, notify: false);
                _avoidHazards?.SetValue(_runtime.Config.AvoidHazards, notify: false);
                _holdSwingDirection?.SetValue(_runtime.Config.HoldSwingDirection, notify: false);
                _saberSpeed?.SetValue(_runtime.Config.SaberMovementSpeed, notify: false);
                _saberRotationSpeed?.SetValue(Mathf.Round(_runtime.Config.SaberRotationSpeed), notify: false);
                _addedSaberMovement?.SetValue(_runtime.Config.AddedSaberMovement, notify: false);
                _noteAimOffset?.SetValue(_runtime.Config.NoteAimOffset, notify: false);
                _saberZOffset?.SetValue(_runtime.Config.SaberZOffset, notify: false);

                // Camera
                _useSmoothCamera?.SetValue(_runtime.Config.UseSmoothCamera, notify: false);
                _cameraFov?.SetValue(Mathf.Round(_runtime.Config.CameraFov), notify: false);
                _cameraHeight?.SetValue(_runtime.Config.CameraHeight, notify: false);
                _cameraZOffset?.SetValue(_runtime.Config.CameraZOffset, notify: false);
                _subtleCameraMotion?.SetValue(_runtime.Config.SubtleCameraMotion, notify: false);

                // Leaderboard
                _useCustomChar?.SetValue(_runtime.Config.UseCustomCharacteristic, notify: false);
                _useTimingScoring?.SetValue(_runtime.Config.UseTimingScoring, notify: false);
                _allowCustomUpload?.SetValue(_runtime.Config.AllowCustomLeaderboardUpload, notify: false);
                if (_noteText != null)
                {
                    bool upload = _runtime.Config.AllowCustomLeaderboardUpload;
                    _noteText.Text = upload
                        ? "BeatLeader upload enabled on -XC_Gamepad custom leaderboards. Standard VR leaderboards stay strictly blocked."
                        : "Score submission is disabled on all characteristics while XC Gamepad is active.";
                    _noteText.Color(upload ? (Func<XcPalette, Color>)(p => p.Success) : (p => p.TextSecondary));
                }
            }
            finally
            {
                _suppressCallbacks = false;
            }

            ApplyActiveTab();
        }

        private string BuildDetailLine()
        {
            if (!_runtime.IsDeviceless)
            {
                return "Automatically activates when launching Beat Saber without a VR headset.";
            }

            string mode = _runtime.Config.UseCustomCharacteristic
                ? "-XC_Gamepad characteristic enabled"
                : "Standard characteristic (scores blocked)";
            string upload = _runtime.Config.AllowCustomLeaderboardUpload
                ? " - BeatLeader -XC_Gamepad upload ON"
                : " - Score submission disabled";
            return mode + upload;
        }
    }
}
