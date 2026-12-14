#nullable enable
using System;
using UnityEngine;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Theme;

namespace XC.UI.Showcase
{
    /// <summary>
    /// Left-screen demo for <see cref="XcUiShowcaseFlowCoordinator"/>: proves effortless Left-Screen
    /// placement (<see cref="XcScreenSlot.Left"/>), live Right-Screen visibility/mode controls,
    /// and synchronized multi-screen theming across Left, Center, and Right screens.
    /// </summary>
    public sealed class XcUiShowcaseLeftViewController : XcViewController
    {
        private XcState<int> _rightTableMode = new XcState<int>(0);
        private XcState<bool> _showRightScreen = new XcState<bool>(true);

        /// <summary>Raised when the user toggles visibility of the Right Screen live.</summary>
        public event Action<bool>? RightScreenVisibilityChanged;

        /// <summary>Binds shared multi-screen states controlled from both Left and Right screens.</summary>
        public void BindSharedState(XcState<int> rightTableMode, XcState<bool> showRightScreen)
        {
            _rightTableMode = rightTableMode;
            _showRightScreen = showRightScreen;
        }

        /// <inheritdoc />
        protected override void BuildUi(XcVStack root)
        {
            float contentWidth = Mathf.Min(SafeContentWidth, 92f);
            root.Spacing(1.2f).Padding(0, 0, 1, 0);

            var header = new XcHStack(name: "LeftScreenHeader")
                .Spacing(1.5f)
                .Align(TextAnchor.MiddleLeft);
            header.Size(contentWidth, 5.4f);
            header.Layout.minHeight = 5.4f;
            header.Layout.flexibleHeight = 0f;
            header.Add(
                new XcIcon(XcIconId.Sliders, 3.6f).Color(p => p.AccentSecondary),
                new XcText("Multi-Screen Controls", XcTextStyle.Subtitle).Bold());

            // Card 1: Live multi-screen controls
            var screenCard = new XcCard(XcCardVariant.Default, XcRadius.Md)
                .Padding(3, 1)
                .Spacing(1.0f)
                .FitVertical();
            screenCard.Width(contentWidth);
            screenCard.Header("Screen Slots", XcIconId.Gear);

            var rightToggle = new XcToggle(_showRightScreen.Value).Bind(_showRightScreen);
            _showRightScreen.Changed += OnRightVisibilityChanged;

            var rightModeChoice = new XcChoice(new[] { "Lobby Roster", "Last Results" }, _rightTableMode.Value)
                .BindIndex(_rightTableMode);
            rightModeChoice.Width(30f);

            screenCard.Add(
                new XcSettingRow("Show Right Scoreboard", rightToggle, "Mounts or hides the Right Screen live"),
                new XcSettingRow("Right Table View", rightModeChoice, "Synced live with the Right Screen"));

            // Card 2: Synced theme switcher across all 3 screens (3-col = 2 compact rows)
            var themeCard = new XcCard(XcCardVariant.Default, XcRadius.Md)
                .Padding(3, 1)
                .Spacing(0.8f)
                .FitVertical();
            themeCard.Width(contentWidth);
            themeCard.Header("Live 3-Screen Accent", XcIconId.Palette);

            var grid = new XcGrid(columns: 3, cellWidth: (contentWidth - 8.4f) / 3f, cellHeight: 5.2f)
                .Spacing(1.2f, 1.0f)
                .FitVertical();
            foreach (XcPalette preset in XcThemePresets.All)
            {
                XcPalette captured = preset;
                grid.Add(new XcButton(captured.Name, XcButtonVariant.Secondary, XcButtonSize.Sm)
                    .OnClick(() =>
                    {
                        XcThemeManager.SetTheme(captured);
                        ShowToast($"All 3 screens: {captured.Name}", XcBadgeVariant.Info, 1.5f);
                    }));
            }

            themeCard.Add(grid);

            // Card 3: Multiplayer layout overview
            var noteCard = new XcCard(XcCardVariant.Outlined, XcRadius.Md)
                .Padding(3, 1)
                .Spacing(0.5f)
                .FitVertical();
            noteCard.Width(contentWidth);
            noteCard.Header("Multiplayer Screen Plan", XcIconId.Info);
            noteCard.Add(
                new XcText("Left: Native Solo Modifiers (GameplaySetup)", XcTextStyle.Caption).Color(p => p.TextSecondary),
                new XcText("Center: XC Lobby, Room Settings, SongCore & BSS", XcTextStyle.Caption).Color(p => p.TextSecondary),
                new XcText("Right: Large XcTable Lobby Scoreboard & Results", XcTextStyle.Caption).Color(p => p.TextSecondary));

            root.Add(header, screenCard, themeCard, noteCard);
        }

        /// <inheritdoc />
        protected override void OnDestroy()
        {
            _showRightScreen.Changed -= OnRightVisibilityChanged;
            base.OnDestroy();
        }

        private void OnRightVisibilityChanged(bool visible) =>
            RightScreenVisibilityChanged?.Invoke(visible);
    }
}
