#nullable enable
using System.Collections.Generic;
using System.Linq;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;
using UnityEngine;
using UnityEngine.UI;
using XC.Core.UI;
using XC.Gamepad.Config;
using XC.Gamepad.Core;
using Zenject;

namespace XC.Gamepad.UI
{
    /// <summary>
    /// Tabbed settings screen for XC.Gamepad (opened via the gear button in the XC Hub).
    /// Changes persist immediately to <c>UserData/XC/XC.Gamepad.json</c>.
    /// </summary>
    [ViewDefinition("XC.Gamepad.UI.GamepadSettingsView.bsml")]
    internal sealed class GamepadSettingsViewController : BSMLAutomaticViewController
    {
        private const float RowWidth = 92f;
        private const float RowHeight = 7.0f;
        private static readonly string[] TabLabels = { "General", "Gameplay", "Camera", "Leaderboard" };

        private GamepadRuntime _runtime = null!;
        private GamepadStatus _status = null!;
        private int _activeTab;
        private bool _updatingTab;

        [UIComponent("tabs")]
        private TextSegmentedControl _tabs = null!;

        [UIObject("tab-content")]
        private GameObject _tabContent = null!;

        [Inject]
        public void Construct(GamepadRuntime runtime, GamepadStatus status)
        {
            _runtime = runtime;
            _status = status;
        }

        [UIValue("status-line")]
        public string StatusLine => _status.StatusText;

        [UIValue("detail-line")]
        public string DetailLine
        {
            get
            {
                if (!_runtime.IsDeviceless)
                {
                    return "Automatically activates when launching Beat Saber without a VR headset.";
                }

                string mode = _runtime.Config.UseCustomCharacteristic
                    ? "-XC_Gamepad characteristic enabled"
                    : "Standard characteristic (scores blocked)";
                string upload = _runtime.Config.AllowCustomLeaderboardUpload
                    ? " · BeatLeader custom upload ON"
                    : " · Score submission blocked";
                return mode + upload;
            }
        }

        [UIValue("leaderboard-note")]
        public string LeaderboardNote =>
            _runtime.Config.AllowCustomLeaderboardUpload
                ? "<color=#FFD54F>Test mode:</color> BeatLeader upload allowed on -XC_Gamepad only. Normal VR leaderboards stay strictly blocked."
                : "Safe default: score submission is disabled on all characteristics while XC Gamepad is active.";

        [UIValue("tab-names")]
        public List<object> TabNames => TabLabels.Cast<object>().ToList();

        [UIValue("tab-general")]
        public bool TabGeneral => _activeTab == 0;

        [UIValue("tab-gameplay")]
        public bool TabGameplay => _activeTab == 1;

        [UIValue("tab-camera")]
        public bool TabCamera => _activeTab == 2;

        [UIValue("tab-leaderboard")]
        public bool TabLeaderboard => _activeTab == 3;

        [UIAction("tab-selected")]
        private void OnTabSelected(SegmentedControl _, int index)
        {
            if (_updatingTab || index < 0 || index >= TabLabels.Length || _activeTab == index)
            {
                return;
            }

            _activeTab = index;
            NotifyTabProperties();
            RebuildTabLayout();
        }

        [UIValue("controller-index")]
        public int ControllerIndex
        {
            get => _runtime.Config.ControllerIndex;
            set
            {
                _runtime.Config.ControllerIndex = value;
                _runtime.SaveConfig();
            }
        }

        [UIValue("use-mouse-mode")]
        public bool UseMouseMode
        {
            get => _runtime.Config.UseMouseMode;
            set
            {
                _runtime.Config.UseMouseMode = value;
                _runtime.SaveConfig();
            }
        }

        [UIValue("deadzone")]
        public int Deadzone
        {
            get => (int)(_runtime.Config.Deadzone * 100f + 0.5f);
            set
            {
                _runtime.Config.Deadzone = value / 100f;
                _runtime.SaveConfig();
            }
        }

        [UIValue("joystick-look-speed")]
        public float JoystickLookSpeed
        {
            get => _runtime.Config.JoystickLookSpeed;
            set
            {
                _runtime.Config.JoystickLookSpeed = value;
                _runtime.SaveConfig();
            }
        }

        [UIValue("enable-rumble")]
        public bool EnableRumble
        {
            get => _runtime.Config.EnableRumble;
            set
            {
                _runtime.Config.EnableRumble = value;
                _runtime.SaveConfig();
            }
        }

        [UIValue("rumble-strength")]
        public int RumbleStrength
        {
            get => (int)(_runtime.Config.RumbleStrength * 100f + 0.5f);
            set
            {
                _runtime.Config.RumbleStrength = value / 100f;
                _runtime.SaveConfig();
            }
        }

        [UIValue("auto-move-sabers")]
        public bool AutoMoveSabers
        {
            get => _runtime.Config.AutoMoveSabers;
            set
            {
                _runtime.Config.AutoMoveSabers = value;
                _runtime.SaveConfig();
            }
        }

        [UIValue("only-move-on-input")]
        public bool OnlyMoveOnInput
        {
            get => _runtime.Config.OnlyMoveOnInput;
            set
            {
                _runtime.Config.OnlyMoveOnInput = value;
                _runtime.SaveConfig();
            }
        }

        [UIValue("move-with-triggers")]
        public bool MoveWithTriggers
        {
            get => _runtime.Config.MovePlayerWithTriggers;
            set
            {
                _runtime.Config.MovePlayerWithTriggers = value;
                _runtime.SaveConfig();
            }
        }

        [UIValue("saber-speed")]
        public float SaberSpeed
        {
            get => _runtime.Config.SaberMovementSpeed;
            set
            {
                _runtime.Config.SaberMovementSpeed = value;
                _runtime.SaveConfig();
            }
        }

        [UIValue("added-swing")]
        public int AddedSwing
        {
            get => (int)(_runtime.Config.AddedSaberSwing + 0.5f);
            set
            {
                _runtime.Config.AddedSaberSwing = value;
                _runtime.SaveConfig();
            }
        }

        [UIValue("saber-z-offset")]
        public float SaberZOffset
        {
            get => _runtime.Config.SaberZOffset;
            set
            {
                _runtime.Config.SaberZOffset = value;
                _runtime.SaveConfig();
            }
        }

        [UIValue("use-smooth-camera")]
        public bool UseSmoothCamera
        {
            get => _runtime.Config.UseSmoothCamera;
            set
            {
                _runtime.Config.UseSmoothCamera = value;
                _runtime.SaveConfig();
            }
        }

        [UIValue("camera-height")]
        public float CameraHeight
        {
            get => _runtime.Config.CameraHeight;
            set
            {
                _runtime.Config.CameraHeight = value;
                _runtime.SaveConfig();
            }
        }

        [UIValue("camera-z-offset")]
        public float CameraZOffset
        {
            get => _runtime.Config.CameraZOffset;
            set
            {
                _runtime.Config.CameraZOffset = value;
                _runtime.SaveConfig();
            }
        }

        [UIValue("camera-fov")]
        public int CameraFov
        {
            get => (int)(_runtime.Config.CameraFov + 0.5f);
            set
            {
                _runtime.Config.CameraFov = value;
                _runtime.SaveConfig();
            }
        }

        [UIValue("subtle-camera-motion")]
        public bool SubtleCameraMotion
        {
            get => _runtime.Config.SubtleCameraMotion;
            set
            {
                _runtime.Config.SubtleCameraMotion = value;
                _runtime.SaveConfig();
            }
        }

        [UIValue("use-custom-char")]
        public bool UseCustomChar
        {
            get => _runtime.Config.UseCustomCharacteristic;
            set
            {
                _runtime.Config.UseCustomCharacteristic = value;
                _runtime.SaveConfig();
            }
        }

        [UIValue("use-timing-scoring")]
        public bool UseTimingScoring
        {
            get => _runtime.Config.UseTimingScoring;
            set
            {
                _runtime.Config.UseTimingScoring = value;
                _runtime.SaveConfig();
            }
        }

        [UIValue("allow-custom-upload")]
        public bool AllowCustomUpload
        {
            get => _runtime.Config.AllowCustomLeaderboardUpload;
            set
            {
                _runtime.Config.AllowCustomLeaderboardUpload = value;
                _runtime.SaveConfig();
            }
        }

        [UIAction("reset-camera")]
        private void OnResetCamera()
        {
            _runtime.Config.UseSmoothCamera = true;
            _runtime.Config.CameraHeight = GamepadConfig.DefaultCameraHeight;
            _runtime.Config.CameraZOffset = GamepadConfig.DefaultCameraZOffset;
            _runtime.Config.CameraFov = GamepadConfig.DefaultCameraFov;
            _runtime.Config.SubtleCameraMotion = true;
            _runtime.SaveConfig();
        }

        [UIAction("format-percent")]
        private string FormatPercent(int percent) => percent == 0 ? "Off" : $"{percent} %";

        [UIAction("format-degrees")]
        private string FormatDegrees(int deg) => $"{deg}°";

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            if (firstActivation)
            {
                _updatingTab = true;
                XcUiHelpers.ApplyPillTabStyle(_tabs, TabLabels, _activeTab);
                _updatingTab = false;
                if (_tabContent != null)
                {
                    XcUiHelpers.FitSettingRowsToWidth(_tabContent.transform, RowWidth, RowHeight);
                }
            }
            else if (_tabs != null)
            {
                _updatingTab = true;
                _tabs.SelectCellWithNumber(_activeTab);
                _updatingTab = false;
            }

            _runtime.Changed += OnRuntimeChanged;
            RefreshBindings();
            RebuildTabLayout();
        }

        protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling)
        {
            _runtime.Changed -= OnRuntimeChanged;
            base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
        }

        private void OnRuntimeChanged() => RefreshBindings();

        private void NotifyTabProperties()
        {
            NotifyPropertyChanged(nameof(TabGeneral));
            NotifyPropertyChanged(nameof(TabGameplay));
            NotifyPropertyChanged(nameof(TabCamera));
            NotifyPropertyChanged(nameof(TabLeaderboard));
        }

        private void RebuildTabLayout()
        {
            if (_tabContent != null && _tabContent.transform is RectTransform panel)
            {
                LayoutRebuilder.MarkLayoutForRebuild(panel);
            }
        }

        private void RefreshBindings()
        {
            NotifyTabProperties();
            NotifyPropertyChanged(nameof(StatusLine));
            NotifyPropertyChanged(nameof(DetailLine));
            NotifyPropertyChanged(nameof(LeaderboardNote));
            NotifyPropertyChanged(nameof(ControllerIndex));
            NotifyPropertyChanged(nameof(UseMouseMode));
            NotifyPropertyChanged(nameof(Deadzone));
            NotifyPropertyChanged(nameof(JoystickLookSpeed));
            NotifyPropertyChanged(nameof(EnableRumble));
            NotifyPropertyChanged(nameof(RumbleStrength));
            NotifyPropertyChanged(nameof(AutoMoveSabers));
            NotifyPropertyChanged(nameof(OnlyMoveOnInput));
            NotifyPropertyChanged(nameof(MoveWithTriggers));
            NotifyPropertyChanged(nameof(SaberSpeed));
            NotifyPropertyChanged(nameof(AddedSwing));
            NotifyPropertyChanged(nameof(SaberZOffset));
            NotifyPropertyChanged(nameof(UseSmoothCamera));
            NotifyPropertyChanged(nameof(CameraHeight));
            NotifyPropertyChanged(nameof(CameraZOffset));
            NotifyPropertyChanged(nameof(CameraFov));
            NotifyPropertyChanged(nameof(SubtleCameraMotion));
            NotifyPropertyChanged(nameof(UseCustomChar));
            NotifyPropertyChanged(nameof(UseTimingScoring));
            NotifyPropertyChanged(nameof(AllowCustomUpload));
        }
    }
}
