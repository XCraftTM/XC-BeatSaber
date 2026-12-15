#nullable enable
using System;
using System.Globalization;
using UnityEngine;
using XC.Multiplayer.Config;
using XC.Multiplayer.Gameplay;
using XC.Multiplayer.Session;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Theme;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>Dock side for the in-stage scoreboard editor so it never blocks the spot you are inspecting.</summary>
    internal enum ScoreboardPreviewDock
    {
        Left = 0,
        Bottom = 1,
        Right = 2,
    }

    /// <summary>
    /// Compact editor panel displayed inside Beat Saber's Solo environment during
    /// <see cref="XcScoreboardPreviewFlowCoordinator"/> so players can tune presets, relative
    /// X/Y/Z offsets, tilt, and scale while standing on the real Solo stage.
    /// </summary>
    internal sealed class XcScoreboardPreviewViewController : XcViewController
    {
        private MultiplayerSession _session = null!;

        private XcSegmentedTabs? _dockTabs;
        private XcChoice? _presetChoice;
        private XcSlider? _offsetX;
        private XcSlider? _offsetY;
        private XcSlider? _offsetZ;
        private XcSlider? _tiltDeg;
        private XcSlider? _scale;
        private XcToggle? _hudGuidesToggle;
        private bool _suppressCallbacks;
        private ScoreboardPreviewDock _dock = ScoreboardPreviewDock.Left;
        private bool _showHudGuides = true;

        public event Action? PoseChanged;
        public event Action<ScoreboardPreviewDock>? DockChanged;
        public event Action<bool>? HudGuidesChanged;
        public event Action? DoneRequested;

        public ScoreboardPreviewDock CurrentDock => _dock;
        public bool ShowHudGuides => _showHudGuides;

        [Inject]
        public void Construct(MultiplayerSession session)
        {
            _session = session;
        }

        protected override void BuildUi(XcVStack root)
        {
            float panelWidth = Mathf.Min(SafeContentWidth, 96f);
            float innerWidth = panelWidth - 6f;
            root.Spacing(0f).Padding(0, 0, 1, 1);

            // Solid opaque Elevated card so the live 3D scoreboard (sortingOrder = -500) never bleeds through behind the UI.
            var frame = new XcCard(XcCardVariant.Elevated, XcRadius.Md, name: "ScoreboardPreviewFrame")
                .Padding(3, 3, 2, 2)
                .Spacing(1.4f);
            frame.Width(panelWidth);

            var header = new XcHStack(name: "ScoreboardPreviewHeader")
                .Spacing(2f)
                .Align(TextAnchor.MiddleLeft);
            header.Size(innerWidth, 7.5f);
            header.Layout.minHeight = 7.5f;
            header.Layout.flexibleHeight = 0f;

            var title = new XcText("Scoreboard Preview", XcTextStyle.Subtitle).Bold().Wrap(false);
            title.ExpandWidth();

            var doneBtn = new XcButton("Done", XcButtonVariant.Primary, XcButtonSize.Sm)
                .OnClick(() => DoneRequested?.Invoke());
            doneBtn.Size(22f, 6.8f);

            header.Add(
                new XcIcon(XcIconId.Sliders, 3.8f).Color(p => p.AccentSecondary),
                title,
                doneBtn);
            frame.Add(header);

            var dockRow = new XcHStack(name: "ScoreboardPreviewDock")
                .Spacing(2f)
                .Align(TextAnchor.MiddleLeft);
            dockRow.Size(innerWidth, 7.2f);
            dockRow.Layout.minHeight = 7.2f;
            dockRow.Layout.flexibleHeight = 0f;

            var dockLabel = new XcText("Panel dock", XcTextStyle.Caption).Wrap(false);
            dockLabel.Width(20f);

            _dockTabs = new XcSegmentedTabs(new[] { "Left", "Bottom", "Right" }, (int)_dock, XcTabVariant.Pill)
                .OnSelect(idx =>
                {
                    if (_suppressCallbacks) return;
                    _dock = idx switch
                    {
                        1 => ScoreboardPreviewDock.Bottom,
                        2 => ScoreboardPreviewDock.Right,
                        _ => ScoreboardPreviewDock.Left,
                    };
                    DockChanged?.Invoke(_dock);
                });
            _dockTabs.Size(innerWidth - 22f, 6.8f);
            dockRow.Add(dockLabel, _dockTabs);
            frame.Add(dockRow);

            var scroll = new XcScrollArea(height: 45f, showBackground: false, autoHeight: true);
            scroll.Content.Spacing(1.0f);
            scroll.Width(innerWidth);

            _presetChoice = new XcChoice(LiveRankingPlacement.PresetLabels, 0).OnChange((idx, _) =>
            {
                if (_suppressCallbacks || idx < 0 || idx >= LiveRankingPlacement.OrderedPresets.Length) return;
                Change(() => _session.Config.LiveRankingPosition = LiveRankingPlacement.OrderedPresets[idx]);
                PoseChanged?.Invoke();
            });
            _presetChoice.Width(32f);

            static string FormatMeters(float v) => (v >= 0f ? "+" : string.Empty) + v.ToString("0.00", CultureInfo.InvariantCulture) + " m";

            _offsetX = new XcSlider(LiveRankingPlacement.MinOffsetX, LiveRankingPlacement.MaxOffsetX, 0f, step: 0.05f, integerOnly: false, FormatMeters)
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    Change(() => _session.Config.LiveRankingOffsetX = v);
                    PoseChanged?.Invoke();
                });
            _offsetY = new XcSlider(LiveRankingPlacement.MinOffsetY, LiveRankingPlacement.MaxOffsetY, 0f, step: 0.05f, integerOnly: false, FormatMeters)
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    Change(() => _session.Config.LiveRankingOffsetY = v);
                    PoseChanged?.Invoke();
                });
            _offsetZ = new XcSlider(LiveRankingPlacement.MinOffsetZ, LiveRankingPlacement.MaxOffsetZ, 0f, step: 0.05f, integerOnly: false, FormatMeters)
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    Change(() => _session.Config.LiveRankingOffsetZ = v);
                    PoseChanged?.Invoke();
                });
            _tiltDeg = new XcSlider(LiveRankingPlacement.MinTiltDeg, LiveRankingPlacement.MaxTiltDeg, 0f, step: 3f, integerOnly: true, v => (v >= 0f ? "+" : string.Empty) + $"{v:0}°")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    Change(() => _session.Config.LiveRankingTiltDeg = v);
                    PoseChanged?.Invoke();
                });
            _scale = new XcSlider(LiveRankingPlacement.MinScale * 100f, LiveRankingPlacement.MaxScale * 100f, 100f, step: 5f, integerOnly: true, v => $"{v:0} %")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    Change(() => _session.Config.LiveRankingScale = v / 100f);
                    PoseChanged?.Invoke();
                });
            _hudGuidesToggle = new XcToggle(_showHudGuides).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _showHudGuides = v;
                HudGuidesChanged?.Invoke(v);
            });

            var resetBtn = new XcButton("Reset Offsets", XcButtonVariant.Secondary, XcButtonSize.Sm)
                .OnClick(() =>
                {
                    Change(() =>
                    {
                        _session.Config.LiveRankingOffsetX = 0f;
                        _session.Config.LiveRankingOffsetY = 0f;
                        _session.Config.LiveRankingOffsetZ = 0f;
                        _session.Config.LiveRankingTiltDeg = 0f;
                        _session.Config.LiveRankingScale = 1.0f;
                    });
                    RefreshFromConfig();
                    PoseChanged?.Invoke();
                });
            resetBtn.Width(26f);

            scroll.Add(
                new XcSettingRow("Preset position", _presetChoice, "Anchor position (sides, top, bottom, floor, or hidden)"),
                new XcSettingRow("Left / Right", _offsetX, "Relative horizontal shift from the selected preset"),
                new XcSettingRow("Up / Down", _offsetY, "Relative height shift (floor presets stay above the floor)"),
                new XcSettingRow("Forward / Back", _offsetZ, "Move closer or further away (slides Floor presets along the track)"),
                new XcSettingRow("Tilt angle", _tiltDeg, "Adjust upward/downward pitch tilt relative to the preset"),
                new XcSettingRow("Size", _scale, "Uniform scale of the live scoreboard"),
                new XcSettingRow("HUD guides", _hudGuidesToggle, "Show Beat Saber Combo, Multiplier, and Energy reference markers"),
                new XcSettingRow("Reset relative offsets", resetBtn));

            frame.Add(scroll);
            root.Add(frame);
            RefreshFromConfig();
        }

        protected override void OnActivated(bool firstActivation)
        {
            RefreshFromConfig();
        }

        public void SetDockSilent(ScoreboardPreviewDock dock)
        {
            _dock = dock;
            _suppressCallbacks = true;
            try
            {
                _dockTabs?.Select((int)dock, notify: false);
            }
            finally
            {
                _suppressCallbacks = false;
            }
        }

        public void RefreshFromConfig()
        {
            if (_session == null) return;
            _suppressCallbacks = true;
            try
            {
                int presetIdx = Array.IndexOf(LiveRankingPlacement.OrderedPresets, _session.Config.LiveRankingPosition);
                _presetChoice?.Select(presetIdx >= 0 ? presetIdx : 0, notify: false);
                _offsetX?.SetValue(_session.Config.LiveRankingOffsetX, notify: false);
                _offsetY?.SetValue(_session.Config.LiveRankingOffsetY, notify: false);
                _offsetZ?.SetValue(_session.Config.LiveRankingOffsetZ, notify: false);
                _tiltDeg?.SetValue(_session.Config.LiveRankingTiltDeg, notify: false);
                _scale?.SetValue(_session.Config.LiveRankingScale * 100f, notify: false);
                _hudGuidesToggle?.SetValue(_showHudGuides, notify: false);
                _dockTabs?.Select((int)_dock, notify: false);
            }
            finally
            {
                _suppressCallbacks = false;
            }
        }

        private void Change(Action apply)
        {
            apply();
            _session.SaveConfig();
        }
    }
}
