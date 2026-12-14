#nullable enable
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Overlays;
using XC.UI.Theme;

namespace XC.UI.Showcase
{
    /// <summary>
    /// Interactive 5-tab in-game playground demonstrating every XC.UI component, variant,
    /// layout primitive, live theme preset, modal, confirm dialog, VR keyboard, and toast.
    /// 100% BSML-free.
    /// </summary>
    public sealed class XcUiShowcaseViewController : XcViewController
    {
        private const float PageWidth = 112f;

        private readonly XcState<int> _activeTab = new XcState<int>(0);
        private readonly XcState<bool> _leaderboardUpload = new XcState<bool>(true);
        private readonly XcState<float> _fovValue = new XcState<float>(90f);
        private readonly XcState<int> _presetIndex = new XcState<int>(1);
        private readonly XcState<string> _roomName = new XcState<string>("XC Neon Lobby");
        private readonly XcState<float> _downloadProgress = new XcState<float>(0.68f);
        private readonly XcState<string> _lastKeyboardText = new XcState<string>("No keyboard input yet.");
        private readonly XcState<bool> _lobbyOptionsOpen = new XcState<bool>(false);
        private readonly XcState<bool> _lobbyReady = new XcState<bool>(true);

        private XcBadge? _themeBadge;
        private XcChoice? _themeChoice;
        private readonly List<XcElement> _tabPages = new List<XcElement>();
        private XcVStack? _contentHost;

        /// <inheritdoc />
        protected override void BuildUi(XcVStack root)
        {
            root.Spacing(1.6f).Padding(0, 0, 1, 0);

            // 1. Top XC brand header bar
            var header = new XcCard(XcCardVariant.Accent, XcRadius.Md)
                .Padding(3, 1);
            header.Size(PageWidth, 7.0f);
            header.Layout.minHeight = 7.0f;
            header.Layout.flexibleHeight = 0f;

            var headerRow = new XcHStack(header.Rect, "HeaderRow")
                .Spacing(2f)
                .Align(TextAnchor.MiddleLeft);
            headerRow.ExpandWidth();

            _themeBadge = new XcBadge($"Theme: {XcThemeManager.Current.Name}", XcBadgeVariant.Accent, showDot: true);

            var cycleBtn = new XcButton("Next Theme", XcButtonVariant.Outline, XcButtonSize.Sm, XcIconId.Palette)
                .OnClick(CycleTheme);
            cycleBtn.Width(22f);

            headerRow.Add(
                new XcIcon(XcIconId.Palette, 4.2f).Color(p => p.AccentSecondary),
                new XcText("XC.UI Kit Showcase", XcTextStyle.Subtitle).Bold(),
                new XcBadge("BSML-FREE", XcBadgeVariant.Info),
                new XcSpacer(),
                _themeBadge,
                cycleBtn);

            // 2. Top segmented tab bar (5 sections)
            var tabs = new XcSegmentedTabs(
                    new[] { "Themes", "Buttons", "Inputs", "Lobby UI", "Overlays" },
                    initialIndex: 0,
                    variant: XcTabVariant.Pill,
                    icons: new[]
                    {
                        XcIconId.Palette,
                        XcIconId.Play,
                        XcIconId.Sliders,
                        XcIconId.Crown,
                        XcIconId.Keyboard,
                    })
                .Bind(_activeTab);
            tabs.Size(PageWidth, 6.4f);

            // 3. Active tab content container
            _contentHost = new XcVStack(name: "TabHost")
                .Spacing(1.6f)
                .Align(TextAnchor.UpperCenter)
                .ExpandChildren(width: true, height: false);
            _contentHost.Width(PageWidth);

            _tabPages.Clear();
            _tabPages.Add(BuildThemesTab());
            _tabPages.Add(BuildButtonsTab());
            _tabPages.Add(BuildInputsTab());
            _tabPages.Add(BuildLobbyPreviewTab());
            _tabPages.Add(BuildOverlaysTab());

            foreach (XcElement page in _tabPages)
            {
                _contentHost.Add(page);
            }

            root.Add(header, tabs, _contentHost);

            _activeTab.Changed += SwitchTab;
            XcThemeManager.ThemeChanged += OnThemeChanged;
            SwitchTab(_activeTab.Value);
        }

        /// <inheritdoc />
        protected override void OnDestroy()
        {
            _activeTab.Changed -= SwitchTab;
            XcThemeManager.ThemeChanged -= OnThemeChanged;
            base.OnDestroy();
        }

        private void SwitchTab(int index)
        {
            for (int i = 0; i < _tabPages.Count; i++)
            {
                _tabPages[i].Visible(i == index);
            }

            RebuildAllLayouts();
        }

        private void CycleTheme()
        {
            IReadOnlyList<XcPalette> all = XcThemePresets.All;
            int idx = 0;
            for (int i = 0; i < all.Count; i++)
            {
                if (ReferenceEquals(all[i], XcThemeManager.Current))
                {
                    idx = i;
                    break;
                }
            }

            int next = (idx + 1) % all.Count;
            XcThemeManager.SetTheme(all[next]);
            ShowToast($"Switched theme to {all[next].Name}", XcBadgeVariant.Accent, 1.8f);
        }

        private void OnThemeChanged(XcPalette palette)
        {
            _themeBadge?.Set($"Theme: {palette.Name}");
            if (_themeChoice != null)
            {
                for (int i = 0; i < XcThemePresets.All.Count; i++)
                {
                    if (ReferenceEquals(XcThemePresets.All[i], palette))
                    {
                        _themeChoice.Select(i, notify: false);
                        break;
                    }
                }
            }
        }

        private XcElement BuildThemesTab()
        {
            var stack = new XcVStack(name: "Tab_Themes")
                .Spacing(1.0f)
                .ExpandChildren(width: true, height: false);

            // Live theme preset bar
            var themeCard = new XcCard(XcCardVariant.Default, XcRadius.Md).Padding(3, 1).Spacing(1.0f).FitVertical();
            _themeChoice = new XcChoice(XcThemePresets.All.Select(t => t.Name).ToList(), 0)
                .OnChange((idx, name) =>
                {
                    XcThemeManager.SetTheme(XcThemePresets.All[idx]);
                    ShowToast($"Theme: {name}", XcBadgeVariant.Accent, 1.6f);
                });
            _themeChoice.Width(34f);

            var presetBtns = new XcHStack().Spacing(1.4f).ExpandChildren(width: true, height: false);
            presetBtns.Height(6.2f);
            foreach (XcPalette preset in XcThemePresets.All)
            {
                XcPalette captured = preset;
                var b = new XcButton(captured.Name, XcButtonVariant.Secondary, XcButtonSize.Sm)
                    .OnClick(() =>
                    {
                        XcThemeManager.SetTheme(captured);
                        ShowToast($"Theme: {captured.Name}", XcBadgeVariant.Accent, 1.6f);
                    });
                presetBtns.Add(b);
            }

            themeCard.Header("Live Brand Themes", XcIconId.Palette, _themeChoice);
            themeCard.Add(presetBtns);

            // Split row: Typography & Badges | KPI Tiles & Progress
            var split = new XcHStack().Spacing(2f).ExpandChildren(width: true, height: false);

            var leftCard = new XcCard(XcCardVariant.Elevated, XcRadius.Md).Padding(3, 1).Spacing(0.8f).FitVertical();
            leftCard.Header("Typography & Badges", XcIconId.Info);

            var badgeRow1 = new XcHStack().Spacing(1.2f).Align(TextAnchor.MiddleLeft);
            badgeRow1.Height(4.8f);
            badgeRow1.Add(
                new XcBadge("READY", XcBadgeVariant.Success, showDot: true),
                new XcBadge("HOST", XcBadgeVariant.Warning, showDot: true),
                new XcBadge("PC", XcBadgeVariant.Info),
                new XcBadge("QUEST", XcBadgeVariant.Accent),
                new XcBadge("MUTED", XcBadgeVariant.Danger));

            leftCard.Add(
                new XcText("Title Heading — XC.UI", XcTextStyle.Title),
                new XcText("Subtitle & clean readable body copy for VR screens.", XcTextStyle.Body),
                new XcText("Caption metadata · 140 BPM · Standard · No BSML", XcTextStyle.Caption),
                new XcDivider("STATUS PILLS"),
                badgeRow1);

            var rightCard = new XcCard(XcCardVariant.Elevated, XcRadius.Md).Padding(3, 1).Spacing(1.0f).FitVertical();
            rightCard.Header("Stats & Progress", XcIconId.Sliders);

            var tiles = new XcHStack().Spacing(1.4f).ExpandChildren(width: true, height: false);
            tiles.Add(
                new XcStatTile("ACCURACY", "98.4%", p => p.Success),
                new XcStatTile("COMBO", "1,248", p => p.AccentSecondary),
                new XcStatTile("PING", "22 ms", p => p.Info));

            var dlBar = new XcProgressBar(0.68f, XcBadgeVariant.Accent, showPercent: true).Bind(_downloadProgress);
            var bumpBtn = new XcButton("+15% Progress", XcButtonVariant.Outline, XcButtonSize.Sm)
                .OnClick(() => _downloadProgress.Value = _downloadProgress.Value >= 0.99f ? 0.10f : Mathf.Clamp01(_downloadProgress.Value + 0.15f));
            bumpBtn.Width(26f);

            var dlRow = new XcHStack().Spacing(1.5f).Align(TextAnchor.MiddleCenter);
            dlRow.Add(dlBar, bumpBtn);

            rightCard.Add(
                tiles,
                new XcText("Map Download Progress", XcTextStyle.Caption),
                dlRow);

            split.Add(leftCard, rightCard);

            // Vector icon strip
            var iconCard = new XcCard(XcCardVariant.Glass, XcRadius.Md).Padding(3, 1).Spacing(0.6f).FitVertical();
            var iconRow = new XcHStack().Spacing(2.2f).Align(TextAnchor.MiddleCenter);
            iconRow.Height(4.6f);
            XcIconId[] showcaseIcons =
            {
                XcIconId.Check, XcIconId.Close, XcIconId.Gear, XcIconId.Play,
                XcIconId.Search, XcIconId.Lock, XcIconId.Crown, XcIconId.User,
                XcIconId.Mic, XcIconId.MicOff, XcIconId.Gamepad, XcIconId.Palette,
                XcIconId.Keyboard, XcIconId.Sliders, XcIconId.Shield, XcIconId.Warning,
            };
            foreach (XcIconId ic in showcaseIcons)
            {
                iconRow.Add(new XcIcon(ic, 3.6f).Color(p => p.TextPrimary));
            }

            iconCard.Add(new XcDivider("PROCEDURAL SDF ICON SET"), iconRow);

            stack.Add(themeCard, split, iconCard);
            return stack;
        }

        private XcElement BuildButtonsTab()
        {
            var stack = new XcVStack(name: "Tab_Buttons")
                .Spacing(1.2f)
                .ExpandChildren(width: true, height: false);

            var btnCard = new XcCard(XcCardVariant.Default, XcRadius.Md).Padding(3, 1).Spacing(1.2f).FitVertical();
            btnCard.Header("Button Variants & Sizes", XcIconId.Play);

            var rowVariants = new XcHStack().Spacing(1.6f).ExpandChildren(width: true, height: false);
            rowVariants.Add(
                new XcButton("Primary", XcButtonVariant.Primary, XcButtonSize.Md, XcIconId.Play)
                    .OnClick(() => ShowToast("Primary button clicked!", XcBadgeVariant.Accent)),
                new XcButton("Secondary", XcButtonVariant.Secondary, XcButtonSize.Md, XcIconId.Gear)
                    .OnClick(() => ShowToast("Secondary button clicked!", XcBadgeVariant.Info)),
                new XcButton("Outline", XcButtonVariant.Outline, XcButtonSize.Md, XcIconId.Copy)
                    .OnClick(() => ShowToast("Outline button clicked!", XcBadgeVariant.Info)),
                new XcButton("Ghost", XcButtonVariant.Ghost, XcButtonSize.Md)
                    .OnClick(() => ShowToast("Ghost button clicked!", XcBadgeVariant.Neutral)),
                new XcButton("Success", XcButtonVariant.Success, XcButtonSize.Md, XcIconId.Check)
                    .OnClick(() => ShowToast("Success action!", XcBadgeVariant.Success)),
                new XcButton("Danger", XcButtonVariant.Danger, XcButtonSize.Md, XcIconId.Trash)
                    .OnClick(() => ShowToast("Danger action!", XcBadgeVariant.Danger)));

            var rowSizes = new XcHStack().Spacing(1.8f).Align(TextAnchor.MiddleLeft);
            rowSizes.Add(
                new XcButton("Small", XcButtonVariant.Secondary, XcButtonSize.Sm).Width(18f),
                new XcButton("Medium", XcButtonVariant.Secondary, XcButtonSize.Md).Width(22f),
                new XcButton("Large Action", XcButtonVariant.Primary, XcButtonSize.Lg, XcIconId.Play).Width(30f),
                new XcButton("Disabled", XcButtonVariant.Primary, XcButtonSize.Md).Interactable(false).Width(20f),
                new XcSpacer(),
                new XcButton(string.Empty, XcButtonVariant.Outline, XcButtonSize.Md, XcIconId.Gear).Radius(XcRadius.Pill)
                    .OnClick(() => ShowToast("Icon button clicked!", XcBadgeVariant.Info)),
                new XcButton(string.Empty, XcButtonVariant.Danger, XcButtonSize.Md, XcIconId.MicOff).Radius(XcRadius.Pill)
                    .OnClick(() => ShowToast("Mic mute toggled!", XcBadgeVariant.Warning)));

            btnCard.Add(rowVariants, rowSizes);

            // Card variants grid
            var cardSection = new XcCard(XcCardVariant.Default, XcRadius.Md).Padding(3, 1).Spacing(1.0f).FitVertical();
            cardSection.Header("Card Surface Variants", XcIconId.Palette);

            var grid = new XcGrid(columns: 3, cellWidth: 33.5f, cellHeight: 9.0f).Spacing(1.8f, 1.2f).FitVertical();
            (string Name, XcCardVariant Variant, string Desc)[] cardSamples =
            {
                ("Default", XcCardVariant.Default, "Standard panel"),
                ("Elevated", XcCardVariant.Elevated, "Nested & modals"),
                ("Outlined", XcCardVariant.Outlined, "Subtle border"),
                ("Accent", XcCardVariant.Accent, "Highlighted focus"),
                ("Success", XcCardVariant.Success, "Ready / OK state"),
                ("Danger", XcCardVariant.Danger, "Alerts & bans"),
            };
            foreach ((string name, XcCardVariant variant, string desc) in cardSamples)
            {
                var c = new XcCard(variant, XcRadius.Md).Padding(2, 1).Spacing(0.4f);
                c.Add(
                    new XcText(name, XcTextStyle.Label).Bold(),
                    new XcText(desc, XcTextStyle.Caption));
                grid.Add(c);
            }

            cardSection.Add(grid);
            stack.Add(btnCard, cardSection);
            return stack;
        }

        private XcElement BuildInputsTab()
        {
            var card = new XcCard(XcCardVariant.Default, XcRadius.Md, name: "Tab_Inputs")
                .Padding(3, 2)
                .Spacing(1.2f)
                .FitVertical();
            card.Header("Interactive Controls & Setting Rows", XcIconId.Sliders, new XcBadge("TWO-WAY BOUND", XcBadgeVariant.Success));

            var toggleUpload = new XcToggle(true).Bind(_leaderboardUpload);
            var fovSlider = new XcSlider(60f, 120f, 90f, step: 2f, integerOnly: true, v => $"{v:0}°")
                .Bind(_fovValue);
            var presetChoice = new XcChoice(new[] { "Casual", "Ranked", "Tournament", "Custom" }, 1)
                .BindIndex(_presetIndex);
            var nameInput = new XcTextInput(_roomName.Value, "Enter lobby name...", "Lobby Name", 28, XcIconId.Search)
                .WithKeyboardHost((t, v, max, cb) => ShowKeyboard(t, v, max, cb))
                .Bind(_roomName);
            var swatches = new XcColorSwatchRow(new[]
            {
                XcPalette.Hex("#7C5CFF"),
                XcPalette.Hex("#00D4FF"),
                XcPalette.Hex("#FF2E63"),
                XcPalette.Hex("#00E699"),
                XcPalette.Hex("#FFC857"),
                XcPalette.Hex("#E2E8F0"),
            }).OnChange((idx, _) => ShowToast($"Selected swatch #{idx + 1}", XcBadgeVariant.Accent, 1.5f));

            var lockedToggle = new XcToggle(false).Interactable(false);

            card.Add(
                new XcSettingRow("Leaderboard upload", toggleUpload, "Enabled by default on supported maps"),
                new XcSettingRow("Desktop camera FOV", fovSlider),
                new XcSettingRow("Default room preset", presetChoice),
                new XcSettingRow("Room title (VR keyboard)", nameInput),
                new XcSettingRow("Accent swatch preview", swatches),
                new XcSettingRow("Host-only moderation", lockedToggle, "Locked when you are not the room host", locked: true));

            return card;
        }

        private XcElement BuildLobbyPreviewTab()
        {
            var split = new XcHStack(name: "Tab_LobbyPreview")
                .Spacing(2f)
                .Align(TextAnchor.UpperCenter)
                .ExpandChildren(width: false, height: false);

            // Left: New Center Lobby Preview (63 units)
            var centerCard = new XcCard(XcCardVariant.Default, XcRadius.Md)
                .Padding(3, 2)
                .Spacing(1.5f)
                .FitVertical();
            centerCard.Width(63f);

            var topBar = new XcHStack().Spacing(1.5f).Align(TextAnchor.MiddleLeft);
            topBar.Height(6.0f);
            topBar.Add(
                new XcBadge("CODE: XK94M", XcBadgeVariant.Accent, showDot: true),
                new XcBadge("EU-WEST · 19 ms", XcBadgeVariant.Success),
                new XcSpacer(),
                new XcButton("Room Options", XcButtonVariant.Outline, XcButtonSize.Sm, XcIconId.Sliders)
                    .OnClick(() => _lobbyOptionsOpen.Value = !_lobbyOptionsOpen.Value)
                    .Width(24f));

            // Song card preview
            var songCard = new XcCard(XcCardVariant.Elevated, XcRadius.Md)
                .Padding(3, 2)
                .Spacing(1.0f)
                .FitVertical();

            var songTop = new XcHStack().Spacing(2f).Align(TextAnchor.MiddleLeft);
            var coverMock = new XcCard(XcCardVariant.Accent, XcRadius.Sm).Align(TextAnchor.MiddleCenter);
            coverMock.Size(12f, 12f);
            coverMock.Add(new XcIcon(XcIconId.Play, 5.5f).Color(p => p.TextPrimary));

            var songMeta = new XcVStack().Spacing(0.4f).Align(TextAnchor.MiddleLeft).ExpandChildren(width: true, height: false);
            songMeta.ExpandWidth();
            var diffRow = new XcHStack().Spacing(1.2f).Align(TextAnchor.MiddleLeft);
            diffRow.Height(4.6f);
            diffRow.Add(
                new XcBadge("EXPERT+", XcBadgeVariant.Danger),
                new XcBadge("STANDARD", XcBadgeVariant.Info),
                new XcBadge("184 BPM", XcBadgeVariant.Neutral));
            songMeta.Add(
                new XcText("As The World Caves In", XcTextStyle.Subtitle).Bold(),
                new XcText("Mapped by Mawntee & Fatalution", XcTextStyle.Caption),
                diffRow);
            songTop.Add(coverMock, songMeta);

            var songBtns = new XcHStack().Spacing(1.5f).ExpandChildren(width: true, height: false);
            songBtns.Add(
                new XcButton("Select Song (SongCore / BSS)", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Search)
                    .OnClick(() => ShowToast("Opens native SongCore / Better Song Search!", XcBadgeVariant.Info)),
                new XcButton("Clear", XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.Close)
                    .Width(15f));

            songCard.Add(songTop, new XcProgressBar(1.0f, XcBadgeVariant.Success, showPercent: false), songBtns);

            // Toggleable Room Options drawer inside Center!
            var optionsDrawer = new XcCard(XcCardVariant.Glass, XcRadius.Sm)
                .Padding(2, 1.5f > 0 ? 1 : 1)
                .Spacing(0.8f)
                .FitVertical();
            optionsDrawer.BindVisible(_lobbyOptionsOpen);
            optionsDrawer.Add(
                new XcSettingRow("Leaderboard upload", new XcToggle(true)),
                new XcSettingRow("Public room", new XcToggle(true)));

            // Primary Ready / Start bar
            var readyBtn = new XcButton("READY", XcButtonVariant.Success, XcButtonSize.Lg, XcIconId.Check)
                .OnClick(() =>
                {
                    _lobbyReady.Value = !_lobbyReady.Value;
                    ShowToast(_lobbyReady.Value ? "Marked as Ready!" : "Marked as Not Ready", _lobbyReady.Value ? XcBadgeVariant.Success : XcBadgeVariant.Warning);
                });
            var startBtn = new XcButton("START ROUND", XcButtonVariant.Primary, XcButtonSize.Lg, XcIconId.Play)
                .OnClick(() => ShowToast("Countdown starting...", XcBadgeVariant.Accent));

            var actionRow = new XcHStack().Spacing(1.8f).ExpandChildren(width: true, height: false);
            actionRow.Add(readyBtn, startBtn);

            centerCard.Add(topBar, songCard, optionsDrawer, actionRow);

            // Right: Scrollable Player Roster Preview (47 units)
            var rosterCard = new XcCard(XcCardVariant.Default, XcRadius.Md)
                .Padding(2, 2)
                .Spacing(1.2f)
                .FitVertical();
            rosterCard.Width(47f);
            rosterCard.Header("Players (5)", XcIconId.User, new XcBadge("CLICK TO MANAGE", XcBadgeVariant.Neutral));

            var scroll = new XcScrollArea(height: 36f, showBackground: false);
            (string Name, string Platform, string Status, XcBadgeVariant StatusVar, bool Host)[] players =
            {
                ("XCraftTM", "PC", "READY", XcBadgeVariant.Success, true),
                ("NovaVR", "QUEST", "READY", XcBadgeVariant.Success, false),
                ("Lumi", "PC", "DL 64%", XcBadgeVariant.Info, false),
                ("Kairo", "QUEST", "SPECTATE", XcBadgeVariant.Accent, false),
                ("Mira", "PC", "MUTED", XcBadgeVariant.Warning, false),
            };
            foreach ((string name, string platform, string status, XcBadgeVariant sv, bool isHost) in players)
            {
                string pName = name;
                string pPlatform = platform;
                var rowCard = new XcCard(XcCardVariant.Elevated, XcRadius.Sm).Padding(2, 1);
                rowCard.Height(7.4f);

                var row = new XcHStack(rowCard.Rect).Spacing(1.2f).Align(TextAnchor.MiddleLeft);
                row.Add(
                    new XcIcon(isHost ? XcIconId.Crown : XcIconId.User, 3.2f).Color(p => isHost ? p.Warning : p.TextSecondary),
                    new XcText(pName, XcTextStyle.Label).Bold().ExpandWidth(),
                    new XcBadge(pPlatform, pPlatform == "PC" ? XcBadgeVariant.Info : XcBadgeVariant.Accent),
                    new XcBadge(status, sv),
                    new XcButton(string.Empty, XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.Shield)
                        .OnClick(() => OpenMockPlayerModal(pName, pPlatform))
                        .Size(5.2f, 5.2f));
                scroll.Add(rowCard);
            }

            rosterCard.Add(scroll);
            split.Add(centerCard, rosterCard);
            return split;
        }

        private void OpenMockPlayerModal(string playerName, string platform)
        {
            XcModal modal = ShowModal($"Manage {playerName}", width: 68f, icon: XcIconId.Shield);
            var infoRow = new XcHStack().Spacing(1.5f).Align(TextAnchor.MiddleLeft);
            infoRow.Height(5.2f);
            infoRow.Add(
                new XcBadge(platform, platform == "PC" ? XcBadgeVariant.Info : XcBadgeVariant.Accent),
                new XcBadge("PING 21 ms", XcBadgeVariant.Success),
                new XcBadge("VERIFIED", XcBadgeVariant.Neutral));

            var actions = new XcHStack().Spacing(1.5f).ExpandChildren(width: true, height: false);
            actions.Add(
                new XcButton("Make Host", XcButtonVariant.Outline, XcButtonSize.Md, XcIconId.Crown)
                    .OnClick(() =>
                    {
                        modal.Close();
                        ShowToast($"{playerName} is now Host!", XcBadgeVariant.Warning);
                    }),
                new XcButton("Kick", XcButtonVariant.Secondary, XcButtonSize.Md)
                    .OnClick(() =>
                    {
                        modal.Close();
                        ShowToast($"Kicked {playerName}", XcBadgeVariant.Warning);
                    }),
                new XcButton("Ban", XcButtonVariant.Danger, XcButtonSize.Md, XcIconId.Warning)
                    .OnClick(() =>
                    {
                        modal.Close();
                        ShowConfirm("Ban Player?", $"Permanently ban {playerName} from this room?", "Ban",
                            () => ShowToast($"Banned {playerName}", XcBadgeVariant.Danger), destructive: true);
                    }));

            modal.AddBody(infoRow, new XcText("Demo moderation modal built 100% with XC.UI.", XcTextStyle.Body), actions);
            modal.AddFooter(new XcSpacer(), new XcButton("Close", XcButtonVariant.Secondary, XcButtonSize.Md).OnClick(modal.Close).Width(20f));
        }

        private XcElement BuildOverlaysTab()
        {
            var card = new XcCard(XcCardVariant.Default, XcRadius.Md, name: "Tab_Overlays")
                .Padding(3, 2)
                .Spacing(2f)
                .FitVertical();
            card.Header("Modals, VR Keyboard & Toast Notifications", XcIconId.Keyboard);

            var modalRow = new XcHStack().Spacing(1.6f).ExpandChildren(width: true, height: false);
            modalRow.Add(
                new XcButton("Open Custom Modal", XcButtonVariant.Primary, XcButtonSize.Md, XcIconId.Info)
                    .OnClick(() => OpenMockPlayerModal("NovaVR", "QUEST")),
                new XcButton("Confirm (Info)", XcButtonVariant.Outline, XcButtonSize.Md, XcIconId.Check)
                    .OnClick(() => ShowConfirm("Save Default Preset?", "Save current lobby settings as your default for every new room?", "Save Defaults",
                        () => ShowToast("Default preset saved!", XcBadgeVariant.Success), destructive: false)),
                new XcButton("Confirm (Danger)", XcButtonVariant.Danger, XcButtonSize.Md, XcIconId.Warning)
                    .OnClick(() => ShowConfirm("Reset All Defaults?", "This restores XC factory defaults for all modules.", "Reset",
                        () => ShowToast("Factory defaults restored.", XcBadgeVariant.Warning), destructive: true)),
                new XcButton("Open VR Keyboard", XcButtonVariant.Secondary, XcButtonSize.Md, XcIconId.Keyboard)
                    .OnClick(() => ShowKeyboard("XC.UI VR Keyboard", "Hello XC", 32, value =>
                    {
                        _lastKeyboardText.Value = $"Submitted: {value}";
                        ShowToast($"Typed: {value}", XcBadgeVariant.Success);
                    })));

            var toastRow = new XcHStack().Spacing(1.6f).ExpandChildren(width: true, height: false);
            toastRow.Add(
                new XcButton("Toast: Success", XcButtonVariant.Success, XcButtonSize.Sm, XcIconId.Check)
                    .OnClick(() => ShowToast("Connected to XC Server (18 ms)", XcBadgeVariant.Success)),
                new XcButton("Toast: Info", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Info)
                    .OnClick(() => ShowToast("Host changed song to Magic [Expert+]", XcBadgeVariant.Info)),
                new XcButton("Toast: Warning", XcButtonVariant.Outline, XcButtonSize.Sm, XcIconId.Warning)
                    .OnClick(() => ShowToast("2 players still downloading map...", XcBadgeVariant.Warning)),
                new XcButton("Toast: Danger", XcButtonVariant.Danger, XcButtonSize.Sm, XcIconId.Warning)
                    .OnClick(() => ShowToast("You were kicked by the room host.", XcBadgeVariant.Danger)));

            var resultCard = new XcCard(XcCardVariant.Glass, XcRadius.Sm).Padding(3, 1.5f > 0 ? 1 : 1);
            resultCard.Add(new XcText(string.Empty, XcTextStyle.Body).Bind(_lastKeyboardText));

            card.Add(
                modalRow,
                new XcDivider("TOAST NOTIFICATIONS"),
                toastRow,
                resultCard);

            return card;
        }
    }
}
