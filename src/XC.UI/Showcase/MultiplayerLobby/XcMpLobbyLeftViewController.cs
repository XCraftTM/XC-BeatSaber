#nullable enable
using UnityEngine;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Theme;

namespace XC.UI.Showcase.MultiplayerLobby
{
    /// <summary>
    /// Left screen of the Multiplayer Lobby UI preview:
    /// represents Beat Saber's native Solo Modifiers (<c>GameplaySetupViewController</c>) slot on the left,
    /// plus live preview switches (Host vs Guest role, Download bar simulation, Own Suggestion simulation)
    /// so Erik can evaluate every lobby state interactively in VR.
    /// </summary>
    public sealed class XcMpLobbyLeftViewController : XcViewController
    {
        private XcMpLobbyPreviewState _state = new XcMpLobbyPreviewState();

        /// <summary>Binds the shared 3-screen lobby preview state.</summary>
        public void BindState(XcMpLobbyPreviewState state) => _state = state;

        /// <inheritdoc />
        protected override void BuildUi(XcVStack root)
        {
            float contentWidth = Mathf.Min(SafeContentWidth, 92f);
            root.Spacing(1.0f).Padding(0, 0, 1, 0);

            var header = new XcHStack(name: "MpLeftHeader")
                .Spacing(1.4f)
                .Align(TextAnchor.MiddleLeft);
            header.Size(contentWidth, 5.4f);
            header.Layout.minHeight = 5.4f;
            header.Layout.flexibleHeight = 0f;
            header.Add(
                new XcIcon(XcIconId.Sliders, 3.6f).Color(p => p.AccentSecondary),
                new XcText("Solo Modifiers & Preview", XcTextStyle.Subtitle).Bold());

            // Card 1: Native Solo Modifiers slot preview
            var modsCard = new XcCard(XcCardVariant.Default, XcRadius.Md)
                .Padding(3, 1)
                .Spacing(0.8f)
                .FitVertical();
            modsCard.Width(contentWidth);
            modsCard.Header("Left Screen: Native Solo Modifiers", XcIconId.Play);

            modsCard.Add(
                new XcText("Native Solo Modifiers & Player Options (no cramped MP tab).", XcTextStyle.Caption)
                    .Color(p => p.TextSecondary),
                new XcSettingRow("No Fail", new XcToggle(true)),
                new XcSettingRow("Faster Song", new XcToggle(false)),
                new XcSettingRow("Disappearing Arrows", new XcToggle(false)));

            // Card 2: Interactive Preview State Controls
            var simCard = new XcCard(XcCardVariant.Outlined, XcRadius.Md)
                .Padding(3, 1)
                .Spacing(0.8f)
                .FitVertical();
            simCard.Width(contentWidth);
            simCard.Header("Test Lobby States Live", XcIconId.Gear);

            var hostToggle = new XcToggle(_state.IsHost.Value).Bind(_state.IsHost);
            var dlToggle = new XcToggle(_state.IsDownloading.Value).Bind(_state.IsDownloading);

            var sugToggle = new XcToggle(!string.IsNullOrEmpty(_state.OwnSuggestion.Value))
                .OnChange(on => _state.OwnSuggestion.Value = on ? "Ghost (Camellia) [Expert+]" : string.Empty);

            var accentRow = new XcHStack().Spacing(1.0f).ExpandChildren(width: true, height: false);
            accentRow.Height(5.0f);
            foreach (XcPalette preset in XcThemePresets.All)
            {
                XcPalette captured = preset;
                string shortName = captured.Name.Replace("Beat Saber ", string.Empty);
                accentRow.Add(new XcButton(shortName, XcButtonVariant.Secondary, XcButtonSize.Sm)
                    .FontSize(2.45f)
                    .OnClick(() => XcThemeManager.SetTheme(captured)));
            }

            simCard.Add(
                new XcSettingRow("View as Host", hostToggle, "Toggle OFF to inspect Guest locks"),
                new XcSettingRow("Show Download Bar", dlToggle, "Shows live BeatSaver progress on Center"),
                new XcSettingRow("Show Own Suggestion", sugToggle, "Shows removable suggestion bar on Center"),
                accentRow);

            root.Add(header, modsCard, simCard);
        }
    }
}
