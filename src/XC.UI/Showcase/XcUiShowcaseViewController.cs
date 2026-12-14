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
    /// Interactive 5-tab in-game playground for testing every XC.UI component, consistent Beat-Saber-aligned
    /// theme presets, square QWERTZ/Symbols VR keyboard, modals, toasts, and the redesigned Multiplayer Lobby layout.
    /// 100% BSML-free.
    /// </summary>
    public sealed class XcUiShowcaseViewController : XcViewController
    {
        private const float PageWidth = 108f;

        private readonly XcState<int> _activeTab = new XcState<int>(0);
        private readonly XcState<bool> _leaderboardUpload = new XcState<bool>(true);
        private readonly XcState<float> _fovValue = new XcState<float>(90f);
        private readonly XcState<int> _presetIndex = new XcState<int>(0);
        private readonly XcState<string> _roomName = new XcState<string>("XC Main Lobby");
        private readonly XcState<float> _downloadProgress = new XcState<float>(0.68f);
        private readonly XcState<string> _lastKeyboardText = new XcState<string>("No keyboard input yet.");
        private readonly XcState<int> _lobbySubView = new XcState<int>(0); // 0 = Lobby, 1 = Room Settings
        private readonly XcState<int> _selectedDiff = new XcState<int>(4); // Expert+
        private readonly XcState<bool> _lobbyReady = new XcState<bool>(true);

        private XcText? _themeLabel;
        private XcChoice? _themeChoice;
        private readonly List<XcElement> _tabPages = new List<XcElement>();
        private XcVStack? _contentHost;

        /// <inheritdoc />
        protected override void BuildUi(XcVStack root)
        {
            root.Spacing(1.5f).Padding(0, 0, 1, 0);

            // 1. Clean top navigation bar (no heavy boxed banner)
            var topBar = new XcHStack(name: "ShowcaseHeader")
                .Spacing(2f)
                .Align(TextAnchor.MiddleLeft);
            topBar.Size(PageWidth, 6.2f);
            topBar.Layout.minHeight = 6.2f;
            topBar.Layout.flexibleHeight = 0f;

            _themeLabel = new XcText($"Accent: {XcThemeManager.Current.Name}", XcTextStyle.Caption)
                .Color(p => p.TextSecondary);

            var nextThemeBtn = new XcButton("Switch Accent", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Palette)
                .OnClick(CycleTheme);
            nextThemeBtn.Width(24f);

            topBar.Add(
                new XcText("XC.UI", XcTextStyle.Subtitle).Bold().Color(p => p.AccentSecondary),
                new XcText("Component & Lobby Preview", XcTextStyle.Body).Color(p => p.TextSecondary),
                new XcSpacer(),
                _themeLabel,
                nextThemeBtn);

            // 2. Clean segmented tab bar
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
                .Spacing(1.4f)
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

            root.Add(topBar, tabs, _contentHost);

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
            ShowToast($"Accent: {all[next].Name}", XcBadgeVariant.Info, 1.6f);
        }

        private void OnThemeChanged(XcPalette palette)
        {
            if (_themeLabel != null)
            {
                _themeLabel.Text = $"Accent: {palette.Name}";
            }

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
                .Spacing(1.2f)
                .ExpandChildren(width: true, height: false);

            var themeCard = new XcCard(XcCardVariant.Default, XcRadius.Md).Padding(3, 1).Spacing(1.2f).FitVertical();
            _themeChoice = new XcChoice(XcThemePresets.All.Select(t => t.Name).ToList(), 0)
                .OnChange((idx, name) =>
                {
                    XcThemeManager.SetTheme(XcThemePresets.All[idx]);
                    ShowToast($"Accent: {name}", XcBadgeVariant.Info, 1.5f);
                });
            _themeChoice.Width(34f);

            var presetBtns = new XcHStack().Spacing(1.2f).ExpandChildren(width: true, height: false);
            presetBtns.Height(6.0f);
            foreach (XcPalette preset in XcThemePresets.All)
            {
                XcPalette captured = preset;
                presetBtns.Add(new XcButton(captured.Name, XcButtonVariant.Secondary, XcButtonSize.Sm)
                    .OnClick(() =>
                    {
                        XcThemeManager.SetTheme(captured);
                        ShowToast($"Accent: {captured.Name}", XcBadgeVariant.Info, 1.5f);
                    }));
            }

            themeCard.Header("Consistent Accent Themes", XcIconId.Palette, _themeChoice);
            themeCard.Add(presetBtns);

            var split = new XcHStack().Spacing(2f).ExpandChildren(width: false, height: false);

            var leftCard = new XcCard(XcCardVariant.Default, XcRadius.Md).Padding(3, 1).Spacing(1.0f).FitVertical();
            leftCard.Width(53f);
            leftCard.Header("Typography & Status", XcIconId.Info);

            var badgeRow = new XcHStack().Spacing(1.2f).Align(TextAnchor.MiddleLeft);
            badgeRow.Height(4.6f);
            badgeRow.Add(
                new XcBadge("READY", XcBadgeVariant.Success, showDot: true),
                new XcBadge("HOST", XcBadgeVariant.Warning, showDot: true),
                new XcBadge("PC", XcBadgeVariant.Neutral),
                new XcBadge("QUEST", XcBadgeVariant.Neutral),
                new XcBadge("MUTED", XcBadgeVariant.Danger));

            leftCard.Add(
                new XcText("Section Title — XC.UI", XcTextStyle.Title),
                new XcText("Neutral dark surfaces with one solid accent.", XcTextStyle.Body),
                new XcText("140 BPM · Standard · Expert+ · 22 ms", XcTextStyle.Caption),
                new XcDivider(),
                badgeRow);

            var rightCard = new XcCard(XcCardVariant.Default, XcRadius.Md).Padding(3, 1).Spacing(1.2f).FitVertical();
            rightCard.Width(53f);
            rightCard.Header("Metrics & Progress", XcIconId.Sliders);

            var tiles = new XcHStack().Spacing(1.4f).ExpandChildren(width: true, height: false);
            tiles.Add(
                new XcStatTile("ACCURACY", "98.4%", p => p.TextPrimary),
                new XcStatTile("COMBO", "1,248", p => p.AccentSecondary),
                new XcStatTile("PING", "22 ms", p => p.Success));

            var dlBar = new XcProgressBar(0.68f, XcBadgeVariant.Accent, showPercent: true).Bind(_downloadProgress);
            var bumpBtn = new XcButton("+15%", XcButtonVariant.Secondary, XcButtonSize.Sm)
                .OnClick(() => _downloadProgress.Value = _downloadProgress.Value >= 0.99f ? 0.10f : Mathf.Clamp01(_downloadProgress.Value + 0.15f));
            bumpBtn.Width(14f);

            var dlRow = new XcHStack().Spacing(1.5f).Align(TextAnchor.MiddleCenter);
            dlRow.Add(dlBar, bumpBtn);

            rightCard.Add(
                tiles,
                new XcText("Map Download", XcTextStyle.Caption),
                dlRow);

            split.Add(leftCard, rightCard);

            var iconCard = new XcCard(XcCardVariant.Default, XcRadius.Md).Padding(3, 1).Spacing(0.6f).FitVertical();
            var iconRow = new XcHStack().Spacing(2.4f).Align(TextAnchor.MiddleCenter);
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
                iconRow.Add(new XcIcon(ic, 3.4f).Color(p => p.TextSecondary));
            }

            iconCard.Add(iconRow);
            stack.Add(themeCard, split, iconCard);
            return stack;
        }

        private XcElement BuildButtonsTab()
        {
            var stack = new XcVStack(name: "Tab_Buttons")
                .Spacing(1.4f)
                .ExpandChildren(width: true, height: false);

            var btnCard = new XcCard(XcCardVariant.Default, XcRadius.Md).Padding(3, 2).Spacing(1.4f).FitVertical();
            btnCard.Header("Buttons — Solid & Consistent", XcIconId.Play);

            var rowVariants = new XcHStack().Spacing(1.5f).ExpandChildren(width: true, height: false);
            rowVariants.Add(
                new XcButton("Primary", XcButtonVariant.Primary, XcButtonSize.Md, XcIconId.Play)
                    .OnClick(() => ShowToast("Primary clicked", XcBadgeVariant.Info)),
                new XcButton("Secondary", XcButtonVariant.Secondary, XcButtonSize.Md, XcIconId.Gear)
                    .OnClick(() => ShowToast("Secondary clicked", XcBadgeVariant.Info)),
                new XcButton("Outline", XcButtonVariant.Outline, XcButtonSize.Md, XcIconId.Copy)
                    .OnClick(() => ShowToast("Outline clicked", XcBadgeVariant.Info)),
                new XcButton("Ghost", XcButtonVariant.Ghost, XcButtonSize.Md)
                    .OnClick(() => ShowToast("Ghost clicked", XcBadgeVariant.Neutral)),
                new XcButton("Success", XcButtonVariant.Success, XcButtonSize.Md, XcIconId.Check)
                    .OnClick(() => ShowToast("Success clicked", XcBadgeVariant.Success)),
                new XcButton("Danger", XcButtonVariant.Danger, XcButtonSize.Md, XcIconId.Trash)
                    .OnClick(() => ShowToast("Danger clicked", XcBadgeVariant.Danger)));

            var rowSizes = new XcHStack().Spacing(1.6f).Align(TextAnchor.MiddleLeft);
            rowSizes.Add(
                new XcButton("Small", XcButtonVariant.Secondary, XcButtonSize.Sm).Width(18f),
                new XcButton("Medium", XcButtonVariant.Secondary, XcButtonSize.Md).Width(22f),
                new XcButton("Large Action", XcButtonVariant.Primary, XcButtonSize.Lg, XcIconId.Play).Width(28f),
                new XcButton("Disabled", XcButtonVariant.Primary, XcButtonSize.Md).Interactable(false).Width(20f),
                new XcSpacer(),
                new XcButton(string.Empty, XcButtonVariant.Secondary, XcButtonSize.Md, XcIconId.Gear)
                    .OnClick(() => ShowToast("Icon button clicked", XcBadgeVariant.Info)),
                new XcButton(string.Empty, XcButtonVariant.Danger, XcButtonSize.Md, XcIconId.MicOff)
                    .OnClick(() => ShowToast("Mic muted", XcBadgeVariant.Warning)));

            btnCard.Add(rowVariants, rowSizes);

            var cardSection = new XcCard(XcCardVariant.Default, XcRadius.Md).Padding(3, 2).Spacing(1.2f).FitVertical();
            cardSection.Header("Surface Hierarchy", XcIconId.Palette);

            var grid = new XcGrid(columns: 3, cellWidth: 32.5f, cellHeight: 9.0f).Spacing(1.6f, 1.2f).FitVertical();
            (string Name, XcCardVariant Variant, string Desc)[] cardSamples =
            {
                ("Default", XcCardVariant.Default, "Main panel"),
                ("Elevated", XcCardVariant.Elevated, "Cards & modals"),
                ("Outlined", XcCardVariant.Outlined, "Subtle frame"),
                ("Accent", XcCardVariant.Accent, "Active selection"),
                ("Success", XcCardVariant.Success, "Ready / OK"),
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
            card.Header("Settings & Controls", XcIconId.Sliders);

            var toggleUpload = new XcToggle(true).Bind(_leaderboardUpload);
            var fovSlider = new XcSlider(60f, 120f, 90f, step: 2f, integerOnly: true, v => $"{v:0}°")
                .Bind(_fovValue);
            var presetChoice = new XcChoice(new[] { "Standard (Best Defaults)", "Casual", "Competitive", "Custom" }, 0)
                .BindIndex(_presetIndex);
            var nameInput = new XcTextInput(_roomName.Value, "Enter lobby name...", "Lobby Name", 28, XcIconId.Search)
                .WithKeyboardHost((t, v, max, cb) => ShowKeyboard(t, v, max, cb))
                .Bind(_roomName);
            var swatches = new XcColorSwatchRow(new[]
            {
                XcPalette.Hex("#0099F5"),
                XcPalette.Hex("#00B4CC"),
                XcPalette.Hex("#E0384E"),
                XcPalette.Hex("#1FB878"),
                XcPalette.Hex("#EAB338"),
                XcPalette.Hex("#D8E0EC"),
            }).OnChange((idx, _) => ShowToast($"Selected swatch #{idx + 1}", XcBadgeVariant.Info, 1.5f));

            var lockedToggle = new XcToggle(false).Interactable(false);

            card.Add(
                new XcSettingRow("Leaderboard upload", toggleUpload, "On by default — plays submit automatically"),
                new XcSettingRow("Desktop camera FOV", fovSlider),
                new XcSettingRow("Default room preset", presetChoice),
                new XcSettingRow("Room title (QWERTZ keyboard)", nameInput),
                new XcSettingRow("Accent color", swatches),
                new XcSettingRow("Host-only moderation", lockedToggle, "Disabled when you are not the host", locked: true));

            return card;
        }

        private XcElement BuildLobbyPreviewTab()
        {
            var split = new XcHStack(name: "Tab_LobbyPreview")
                .Spacing(2f)
                .Align(TextAnchor.UpperCenter)
                .ExpandChildren(width: false, height: false);

            // LEFT/CENTER (66 units): Clean Beat-Saber-style Multiplayer Center Screen
            var centerCard = new XcCard(XcCardVariant.Default, XcRadius.Md)
                .Padding(3, 2)
                .Spacing(1.6f)
                .FitVertical();
            centerCard.Width(64f);

            // Clean header row: Code + Ping on left, Lobby / Room Settings toggle on right
            var lobbyHeader = new XcHStack().Spacing(1.4f).Align(TextAnchor.MiddleLeft);
            lobbyHeader.Height(5.8f);

            var subTabs = new XcSegmentedTabs(new[] { "Lobby", "Room Settings" }, 0, XcTabVariant.Pill)
                .Bind(_lobbySubView);
            subTabs.Size(30f, 5.4f);

            var copyCodeBtn = new XcButton("XK94M", XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.Copy)
                .OnClick(() => ShowToast("Room code XK94M copied", XcBadgeVariant.Info, 1.5f));
            copyCodeBtn.Width(17f);

            lobbyHeader.Add(
                copyCodeBtn,
                new XcText("·  19 ms", XcTextStyle.Caption).Color(p => p.TextMuted),
                new XcSpacer(),
                subTabs);

            // View 0: Main Lobby Stage (Song + Difficulty + Ready/Start)
            var lobbyStage = new XcVStack(name: "LobbyStage")
                .Spacing(1.6f)
                .ExpandChildren(width: true, height: false);

            var songRow = new XcHStack().Spacing(2.5f).Align(TextAnchor.MiddleLeft);
            var cover = new XcCard(XcCardVariant.Elevated, XcRadius.Sm).Align(TextAnchor.MiddleCenter);
            cover.Size(14f, 14f);
            cover.Add(new XcIcon(XcIconId.Play, 5.5f).Color(p => p.AccentSecondary));

            var songInfo = new XcVStack().Spacing(0.5f).Align(TextAnchor.MiddleLeft).ExpandChildren(width: true, height: false);
            songInfo.ExpandWidth();
            songInfo.Add(
                new XcText("As The World Caves In", XcTextStyle.Title),
                new XcText("Mawntee & Fatalution", XcTextStyle.Body).Color(p => p.TextSecondary),
                new XcText("Standard  ·  184 BPM  ·  7.4 NPS  ·  Ready", XcTextStyle.Caption).Color(p => p.TextMuted));
            songRow.Add(cover, songInfo);

            // Clean difficulty picker bar
            var diffTabs = new XcSegmentedTabs(new[] { "Easy", "Normal", "Hard", "Expert", "Expert+" }, 4, XcTabVariant.Underline)
                .Bind(_selectedDiff);
            diffTabs.Height(5.4f);

            // Song selection action row (keeps SongCore & Better Song Search!)
            var songActions = new XcHStack().Spacing(1.5f).ExpandChildren(width: false, height: false);
            songActions.Height(6.4f);
            var selectSongBtn = new XcButton("Select Song (SongCore / BSS)", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Search)
                .OnClick(() => ShowToast("Opens SongCore / Better Song Search", XcBadgeVariant.Info));
            selectSongBtn.ExpandWidth();
            var clearSongBtn = new XcButton(string.Empty, XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.Close)
                .OnClick(() => ShowToast("Cleared suggested song", XcBadgeVariant.Neutral));
            clearSongBtn.Size(6.0f, 5.8f);
            songActions.Add(selectSongBtn, clearSongBtn);

            // Primary Ready + Start buttons
            var readyBtn = new XcButton("READY", XcButtonVariant.Success, XcButtonSize.Lg, XcIconId.Check)
                .OnClick(() =>
                {
                    _lobbyReady.Value = !_lobbyReady.Value;
                    ShowToast(_lobbyReady.Value ? "Ready" : "Not Ready", _lobbyReady.Value ? XcBadgeVariant.Success : XcBadgeVariant.Neutral, 1.5f);
                });
            var startBtn = new XcButton("START", XcButtonVariant.Primary, XcButtonSize.Lg, XcIconId.Play)
                .OnClick(() => ShowToast("Starting round...", XcBadgeVariant.Info, 1.5f));
            var primaryBar = new XcHStack().Spacing(1.6f).ExpandChildren(width: true, height: false);
            primaryBar.Add(readyBtn, startBtn);

            lobbyStage.Add(songRow, diffTabs, songActions, new XcDivider(), primaryBar);

            // View 1: Clean Room Settings right inside the Center Panel (replaces cramped left MP tab!)
            var roomSettingsStage = new XcVStack(name: "RoomSettingsStage")
                .Spacing(1.0f)
                .ExpandChildren(width: true, height: false);
            roomSettingsStage.Add(
                new XcSettingRow("Leaderboard upload", new XcToggle(true)),
                new XcSettingRow("Public room", new XcToggle(true)),
                new XcSettingRow("Layout", new XcChoice(new[] { "Lanes", "Circle", "Solo" }, 0).Width(26f)),
                new XcSettingRow("Song choice", new XcChoice(new[] { "Host picks", "Queue", "Vote" }, 0).Width(26f)),
                new XcHStack().Spacing(1.5f).Add(
                    new XcSpacer(),
                    new XcButton("Save as my defaults", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Check)
                        .OnClick(() => ShowToast("Saved as default room settings!", XcBadgeVariant.Success))
                        .Width(28f)));

            void SyncLobbySubView(int viewIdx)
            {
                lobbyStage.Visible(viewIdx == 0);
                roomSettingsStage.Visible(viewIdx == 1);
                RebuildAllLayouts();
            }

            _lobbySubView.Changed += SyncLobbySubView;
            SyncLobbySubView(_lobbySubView.Value);

            centerCard.Add(lobbyHeader, new XcDivider(), lobbyStage, roomSettingsStage);

            // RIGHT (44 units): Calm, flat Player Roster with subtle dividers (no pill soup!)
            var rosterCard = new XcCard(XcCardVariant.Default, XcRadius.Md)
                .Padding(2, 2)
                .Spacing(1.0f)
                .FitVertical();
            rosterCard.Width(42f);
            rosterCard.Header("Players (5)", XcIconId.User);

            var scroll = new XcScrollArea(height: 36f, showBackground: false);
            (string Name, string Meta, string Ping, bool Ready, bool Host)[] players =
            {
                ("XCraftTM", "PC · Host", "18 ms", true, true),
                ("NovaVR", "Quest · Ready", "24 ms", true, false),
                ("Lumi", "PC · Downloading 64%", "31 ms", false, false),
                ("Kairo", "Quest · Spectating", "29 ms", true, false),
                ("Mira", "PC · Ready", "22 ms", true, false),
            };
            for (int i = 0; i < players.Length; i++)
            {
                (string name, string meta, string ping, bool ready, bool isHost) = players[i];
                string pName = name;
                string pMeta = meta;

                var row = new XcHStack().Spacing(1.6f).Padding(1, 1).Align(TextAnchor.MiddleLeft);
                row.Height(6.8f);
                row.ExpandWidth();

                var leftInfo = new XcVStack().Spacing(0.1f).Align(TextAnchor.MiddleLeft).ExpandChildren(width: true, height: false);
                leftInfo.ExpandWidth();
                leftInfo.Add(
                    new XcText(pName, XcTextStyle.Label).Bold(),
                    new XcText(pMeta, XcTextStyle.Caption).Color(p => ready ? p.TextSecondary : p.Warning));

                var manageBtn = new XcButton(string.Empty, XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.Gear)
                    .OnClick(() => OpenMockPlayerModal(pName, pMeta));
                manageBtn.Size(5.4f, 5.4f);

                row.Add(
                    new XcIcon(isHost ? XcIconId.Crown : (ready ? XcIconId.Check : XcIconId.User), 3.2f)
                        .Color(p => isHost ? p.Warning : (ready ? p.Success : p.TextMuted)),
                    leftInfo,
                    new XcText(ping, XcTextStyle.Caption).Color(p => p.TextMuted),
                    manageBtn);

                scroll.Add(row);
                if (i < players.Length - 1)
                {
                    scroll.Add(new XcDivider());
                }
            }

            rosterCard.Add(scroll);
            split.Add(centerCard, rosterCard);
            return split;
        }

        private void OpenMockPlayerModal(string playerName, string meta)
        {
            XcModal modal = ShowModal(playerName, width: 64f, icon: XcIconId.User);

            var actions = new XcHStack().Spacing(1.5f).ExpandChildren(width: true, height: false);
            actions.Add(
                new XcButton("Make Host", XcButtonVariant.Secondary, XcButtonSize.Md, XcIconId.Crown)
                    .OnClick(() =>
                    {
                        modal.Close();
                        ShowToast($"{playerName} is now Host", XcBadgeVariant.Info);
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

            modal.AddBody(new XcText(meta, XcTextStyle.Body), actions);
            modal.AddFooter(new XcSpacer(), new XcButton("Close", XcButtonVariant.Secondary, XcButtonSize.Md).OnClick(modal.Close).Width(20f));
        }

        private XcElement BuildOverlaysTab()
        {
            var card = new XcCard(XcCardVariant.Default, XcRadius.Md, name: "Tab_Overlays")
                .Padding(3, 2)
                .Spacing(1.8f)
                .FitVertical();
            card.Header("Modals, QWERTZ Keyboard & Toasts", XcIconId.Keyboard);

            var modalRow = new XcHStack().Spacing(1.5f).ExpandChildren(width: true, height: false);
            modalRow.Add(
                new XcButton("Player Modal", XcButtonVariant.Primary, XcButtonSize.Md, XcIconId.User)
                    .OnClick(() => OpenMockPlayerModal("NovaVR", "Quest · Ready · 24 ms")),
                new XcButton("Confirm (Info)", XcButtonVariant.Secondary, XcButtonSize.Md, XcIconId.Check)
                    .OnClick(() => ShowConfirm("Save Default Preset?", "Use these settings for every new room you host?", "Save Defaults",
                        () => ShowToast("Default preset saved", XcBadgeVariant.Success), destructive: false)),
                new XcButton("Confirm (Danger)", XcButtonVariant.Danger, XcButtonSize.Md, XcIconId.Warning)
                    .OnClick(() => ShowConfirm("Reset Defaults?", "Restore XC factory defaults for all modules?", "Reset",
                        () => ShowToast("Factory defaults restored", XcBadgeVariant.Warning), destructive: true)),
                new XcButton("VR Keyboard (QWERTZ)", XcButtonVariant.Outline, XcButtonSize.Md, XcIconId.Keyboard)
                    .OnClick(() => ShowKeyboard("XC VR Keyboard", "https://xcbsmp", 48, value =>
                    {
                        _lastKeyboardText.Value = $"Typed: {value}";
                        ShowToast($"Submitted: {value}", XcBadgeVariant.Success);
                    })));

            var toastRow = new XcHStack().Spacing(1.5f).ExpandChildren(width: true, height: false);
            toastRow.Add(
                new XcButton("Toast: Success", XcButtonVariant.Success, XcButtonSize.Sm, XcIconId.Check)
                    .OnClick(() => ShowToast("Connected to XC Server (18 ms)", XcBadgeVariant.Success)),
                new XcButton("Toast: Info", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Info)
                    .OnClick(() => ShowToast("Host changed song to Magic [Expert+]", XcBadgeVariant.Info)),
                new XcButton("Toast: Warning", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Warning)
                    .OnClick(() => ShowToast("2 players still downloading map...", XcBadgeVariant.Warning)),
                new XcButton("Toast: Danger", XcButtonVariant.Danger, XcButtonSize.Sm, XcIconId.Warning)
                    .OnClick(() => ShowToast("You were kicked by the room host.", XcBadgeVariant.Danger)));

            var resultCard = new XcCard(XcCardVariant.Elevated, XcRadius.Sm).Padding(3, 1);
            resultCard.Add(new XcText(string.Empty, XcTextStyle.Body).Bind(_lastKeyboardText));

            card.Add(modalRow, new XcDivider("TOASTS"), toastRow, resultCard);
            return card;
        }
    }
}
