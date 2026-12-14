#nullable enable
using System;
using TMPro;
using UnityEngine;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Theme;

namespace XC.UI.Showcase.MultiplayerLobby
{
    /// <summary>
    /// Center screen of the redesigned XC Multiplayer Lobby UI:
    /// - Top header bar (Public/Private badge, copyable/hideable room code, player count/ping, quick icon actions)
    /// - Main Action Bar: single large START button (Host) or READY button (Guest) on the left,
    ///   Spectate &amp; Score Sub. quick toggles in the middle, and large Select Level on the right
    /// - Spacious 2-column Quick Room Controls panel below the action bar and above the compact Song Info card
    /// - Compact, crisp Song Info + Difficulty selector card below (toggles cleanly into full Room Settings)
    /// - Clean bottom bar with BetterSongSearch, XC Settings, live status, and Host/Guest preview switcher.
    /// </summary>
    public sealed class XcMpLobbyCenterViewController : XcViewController
    {
        private const float PageWidth = 108f;

        private XcMpLobbyPreviewState _state = new XcMpLobbyPreviewState();

        // Header controls
        private XcBadge? _visibilityBadge;
        private XcButton? _codeBtn;
        private XcButton? _lockBtn;
        private XcButton? _eyeBtn;
        private XcButton? _micBtn;
        private XcButton? _settingsBtn;

        // Primary action button (Host = START only; Guest = READY toggle)
        private XcButton? _primaryActionBtn;
        private XcButton? _rolePreviewBtn;

        // Quick controls (Score Submission lives cleanly in Room Settings, not in the top bar!)
        private XcChoice? _quickLayout;
        private XcChoice? _quickSongPick;
        private XcToggle? _quickFreeDiff;
        private XcToggle? _quickFreeMods;

        // Main stages
        private XcCard? _quickRoomCard;
        private XcCard? _beatmapStage;
        private XcCard? _roomSettingsStage;
        private XcCard? _downloadBox;
        private XcCard? _suggestionBox;
        private XcText? _suggestionLabel;
        private XcCard? _reqWarningBox;
        private XcText? _reqWarningLabel;
        private XcText? _guestBanner;
        private XcBadge? _blBadge;
        private XcBadge? _ssBadge;
        private XcText? _statLengthVal;
        private XcText? _statBpmVal;
        private XcText? _statNjsVal;
        private XcText? _statNpsVal;
        private XcText? _statNotesVal;
        private XcText? _statBombsVal;
        private XcText? _statWallsVal;

        // Full room settings controls
        private XcToggle? _rsPublic;
        private XcChoice? _rsLayout;
        private XcChoice? _rsSongPick;
        private XcToggle? _rsFreeDiff;
        private XcToggle? _rsFreeMods;
        private XcToggle? _rsScoreSub;
        private XcSlider? _rsCountdown;
        private XcToggle? _rsSkipResults;
        private XcSlider? _rsResultsWait;
        private XcTextInput? _rsBlockedMods;

        /// <summary>Binds the shared 3-screen lobby preview state.</summary>
        public void BindState(XcMpLobbyPreviewState state) => _state = state;

        /// <inheritdoc />
        protected override void BuildUi(XcVStack root)
        {
            root.Spacing(1.3f).Padding(0, 0, 1, 0);

            // 1. TOP HEADER BAR
            var topBar = new XcHStack(name: "LobbyTopBar")
                .Spacing(1.5f)
                .Align(TextAnchor.MiddleLeft);
            topBar.Size(PageWidth, 6.2f);
            topBar.Layout.minHeight = 6.2f;
            topBar.Layout.flexibleHeight = 0f;

            _visibilityBadge = new XcBadge("PUBLIC", XcBadgeVariant.Success, showDot: true);

            _codeBtn = new XcButton("XK94M", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Copy)
                .OnClick(() => ShowToast(_state.CodeHidden.Value ? "Hidden room code copied" : "Room code XK94M copied", XcBadgeVariant.Info, 1.5f));
            _codeBtn.Width(19f);

            var playersText = new XcText("8 / 12  -  18 ms", XcTextStyle.Body).Color(p => p.TextSecondary);

            _lockBtn = new XcButton(string.Empty, XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Unlock)
                .OnClick(() =>
                {
                    if (!_state.IsHost.Value)
                    {
                        ShowToast("Host only", XcBadgeVariant.Warning, 1.3f);
                        return;
                    }

                    _state.IsPublic.Value = !_state.IsPublic.Value;
                    ShowToast(_state.IsPublic.Value ? "Room is now Public" : "Room is now Private", XcBadgeVariant.Info, 1.5f);
                });

            _eyeBtn = new XcButton(string.Empty, XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Eye)
                .OnClick(() => _state.CodeHidden.Value = !_state.CodeHidden.Value);

            _micBtn = new XcButton(string.Empty, XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Mic)
                .OnClick(() =>
                {
                    _state.VoiceMuted.Value = !_state.VoiceMuted.Value;
                    ShowToast(_state.VoiceMuted.Value ? "Microphone muted" : "Microphone active",
                        _state.VoiceMuted.Value ? XcBadgeVariant.Warning : XcBadgeVariant.Success, 1.4f);
                });

            _settingsBtn = new XcButton("Room", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Gear)
                .OnClick(() => _state.ShowRoomSettings.Value = !_state.ShowRoomSettings.Value);
            _settingsBtn.Width(16f);

            topBar.Add(
                _visibilityBadge,
                _codeBtn,
                playersText,
                new XcSpacer(),
                _lockBtn,
                _eyeBtn,
                _micBtn,
                _settingsBtn);

            // 2. PRIMARY ACTION BAR (START/READY | Spectate | Select Level + BetterSongSearch)
            var actionBar = new XcCard(XcCardVariant.Default, XcRadius.Md, name: "PrimaryActionBar")
                .Padding(2, 1)
                .Spacing(0f)
                .FitVertical();
            actionBar.Width(PageWidth);

            var actionRow = new XcHStack()
                .Spacing(2.2f)
                .Align(TextAnchor.MiddleCenter)
                .ExpandChildren(width: false, height: false);
            actionRow.Height(9.6f);
            actionRow.ExpandWidth();

            _primaryActionBtn = new XcButton("START", XcButtonVariant.Primary, XcButtonSize.Lg, XcIconId.Play)
                .OnClick(() =>
                {
                    if (_state.IsHost.Value)
                    {
                        _state.StatusMessage.Value = "Starting round in 5s...";
                        ShowToast("Starting multiplayer round...", XcBadgeVariant.Info, 1.8f);
                    }
                    else
                    {
                        _state.IsReady.Value = !_state.IsReady.Value;
                        ShowToast(_state.IsReady.Value ? "Marked Ready" : "Marked Not Ready",
                            _state.IsReady.Value ? XcBadgeVariant.Success : XcBadgeVariant.Neutral, 1.3f);
                    }
                });
            _primaryActionBtn.Size(23f, 8.8f);
            _primaryActionBtn.Layout.minWidth = 23f;
            _primaryActionBtn.Layout.minHeight = 8.8f;
            _primaryActionBtn.Layout.flexibleWidth = 0f;

            // Spectate toggle tucked neatly next to START/READY on the left
            var spectateToggle = new XcToggle(_state.IsSpectating.Value).Bind(_state.IsSpectating);
            var spectateBox = new XcHStack()
                .Spacing(1.6f)
                .Padding(2, 0, 0, 0)
                .Align(TextAnchor.MiddleLeft)
                .ExpandChildren(width: false, height: false);
            spectateBox.Add(
                new XcIcon(XcIconId.Eye, 3.6f).Color(p => p.AccentSecondary),
                new XcText("Spectate", XcTextStyle.Label).Bold().Color(p => p.TextPrimary),
                spectateToggle);

            // Swapped & shortened per Erik's feedback: Search (BSS) then Select (SongCore) on the right!
            var searchBtn = new XcButton("Search", XcButtonVariant.Secondary, XcButtonSize.Md, XcIconId.Download)
                .OnClick(() => ShowToast("Opens BetterSongSearch directly", XcBadgeVariant.Info, 1.8f));
            searchBtn.Size(21.5f, 8.8f);
            searchBtn.Layout.minWidth = 21.5f;
            searchBtn.Layout.minHeight = 8.8f;
            searchBtn.Layout.flexibleWidth = 0f;
            searchBtn.Tooltip("Search & download maps via BetterSongSearch");

            var selectBtn = new XcButton("Select", XcButtonVariant.Primary, XcButtonSize.Md, XcIconId.Search)
                .OnClick(() => ShowToast("Opens native SongCore Song Selector", XcBadgeVariant.Info, 1.8f));
            selectBtn.Size(21.5f, 8.8f);
            selectBtn.Layout.minWidth = 21.5f;
            selectBtn.Layout.minHeight = 8.8f;
            selectBtn.Layout.flexibleWidth = 0f;
            selectBtn.Tooltip("Choose an installed song (SongCore)");

            actionRow.Add(_primaryActionBtn, spectateBox, new XcSpacer(), searchBtn, selectBtn);
            actionBar.Add(actionRow);

            // 3. QUICK ROOM CONTROLS CARD (distributed across full width BELOW the Action Bar & ABOVE Song Info!)
            _quickRoomCard = new XcCard(XcCardVariant.Default, XcRadius.Md, name: "QuickRoomControlsCard")
                .Padding(3, 1)
                .Spacing(1.2f)
                .FitVertical();
            _quickRoomCard.Width(PageWidth);

            var quickGridRow1 = new XcHStack().Spacing(4.0f).ExpandChildren(width: true, height: false);
            quickGridRow1.Height(6.0f);
            quickGridRow1.ExpandWidth();

            _quickLayout = new XcChoice(new[] { "Front", "Lanes", "Gallery" }, _state.LayoutIndex.Value)
                .BindIndex(_state.LayoutIndex);
            _quickLayout.Size(22f, 5.6f);
            _quickLayout.Tooltip("Your personal arena view (Front = default, Lanes, or Gallery)");

            _quickSongPick = new XcChoice(new[] { "Host picks", "Vote", "Round robin", "Random" }, _state.SongPickIndex.Value)
                .BindIndex(_state.SongPickIndex);
            _quickSongPick.Size(24f, 5.6f);

            quickGridRow1.Add(
                BuildQuickRow("My Arena", _quickLayout),
                BuildQuickRow("Song Choice", _quickSongPick));

            var quickGridRow2 = new XcHStack().Spacing(4.0f).ExpandChildren(width: true, height: false);
            quickGridRow2.Height(5.8f);
            quickGridRow2.ExpandWidth();

            _quickFreeDiff = new XcToggle(_state.FreeDiff.Value).Bind(_state.FreeDiff);
            _quickFreeMods = new XcToggle(_state.FreeMods.Value).Bind(_state.FreeMods);

            quickGridRow2.Add(
                BuildQuickRow("Own Difficulty", _quickFreeDiff),
                BuildQuickRow("Own Modifiers", _quickFreeMods));

            _quickRoomCard.Add(quickGridRow1, quickGridRow2);

            // 4A. COMPACT, HIGH-LEGIBILITY SONG INFO + DIFFICULTY CARD
            _beatmapStage = BuildBeatmapStage();

            // 4B. ALTERNATE STAGE: FULL ROOM SETTINGS (toggled via Gear button)
            _roomSettingsStage = BuildRoomSettingsStage();

            // 5. BOTTOM BAR (XC Settings | Live Status | Host/Guest Preview Toggle)
            var bottomBar = new XcHStack(name: "LobbyBottomBar")
                .Spacing(1.6f)
                .Align(TextAnchor.MiddleLeft);
            bottomBar.Size(PageWidth, 6.2f);
            bottomBar.Layout.minHeight = 6.2f;
            bottomBar.Layout.flexibleHeight = 0f;

            var xcSettingsBtn = new XcButton("XC Settings", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Sliders)
                .OnClick(() => ShowToast("Opens XC Multiplayer & Voice Settings", XcBadgeVariant.Info, 1.6f));
            xcSettingsBtn.Width(21f);

            var statusText = new XcText(string.Empty, XcTextStyle.Body)
                .Align(TextAlignmentOptions.Midline)
                .Color(p => p.Success)
                .Bind(_state.StatusMessage);
            statusText.ExpandWidth();

            _rolePreviewBtn = new XcButton("Role: Host", XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.User)
                .OnClick(() => _state.IsHost.Value = !_state.IsHost.Value);
            _rolePreviewBtn.Width(20f);

            bottomBar.Add(xcSettingsBtn, statusText, _rolePreviewBtn);

            root.Add(topBar, actionBar, _quickRoomCard, _beatmapStage, _roomSettingsStage, bottomBar);

            // Subscribe reactive updates
            _state.IsHost.Changed += OnRoleOrRoomChanged;
            _state.IsPublic.Changed += OnRoleOrRoomChanged;
            _state.CodeHidden.Changed += OnCodeHiddenChanged;
            _state.IsReady.Changed += OnReadyChanged;
            _state.VoiceMuted.Changed += OnVoiceMutedChanged;
            _state.ShowRoomSettings.Changed += OnShowRoomSettingsChanged;
            _state.IsDownloading.Changed += OnDownloadVisibleChanged;
            _state.OwnSuggestion.Changed += OnSuggestionChanged;
            _state.SongBpm.Changed += OnStatsChanged;
            _state.SongLength.Changed += OnStatsChanged;
            _state.SongNjs.Changed += OnStatsChanged;
            _state.SongNps.Changed += OnStatsChanged;
            _state.SongNotes.Changed += OnStatsChanged;
            _state.BlStars.Changed += OnRankedOrReqChanged;
            _state.SsStars.Changed += OnRankedOrReqChanged;
            _state.RequirementWarning.Changed += OnRankedOrReqChanged;

            SyncAllVisuals();
        }

        /// <inheritdoc />
        protected override void OnDestroy()
        {
            _state.IsHost.Changed -= OnRoleOrRoomChanged;
            _state.IsPublic.Changed -= OnRoleOrRoomChanged;
            _state.CodeHidden.Changed -= OnCodeHiddenChanged;
            _state.IsReady.Changed -= OnReadyChanged;
            _state.VoiceMuted.Changed -= OnVoiceMutedChanged;
            _state.ShowRoomSettings.Changed -= OnShowRoomSettingsChanged;
            _state.IsDownloading.Changed -= OnDownloadVisibleChanged;
            _state.OwnSuggestion.Changed -= OnSuggestionChanged;
            _state.SongBpm.Changed -= OnStatsChanged;
            _state.SongLength.Changed -= OnStatsChanged;
            _state.SongNjs.Changed -= OnStatsChanged;
            _state.SongNps.Changed -= OnStatsChanged;
            _state.SongNotes.Changed -= OnStatsChanged;
            _state.BlStars.Changed -= OnRankedOrReqChanged;
            _state.SsStars.Changed -= OnRankedOrReqChanged;
            _state.RequirementWarning.Changed -= OnRankedOrReqChanged;
            base.OnDestroy();
        }

        private static XcHStack BuildQuickRow(string label, XcElement control)
        {
            var row = new XcHStack().Spacing(1.5f).Align(TextAnchor.MiddleLeft);
            row.Height(5.8f);
            row.ExpandWidth();
            var lbl = new XcText(label, XcTextStyle.Label).Bold().Wrap(false).Color(p => p.TextPrimary);
            lbl.ExpandWidth();
            row.Add(lbl, control);
            return row;
        }

        private XcCard BuildBeatmapStage()
        {
            var card = new XcCard(XcCardVariant.Default, XcRadius.Md, name: "BeatmapStage")
                .Padding(3, 2)
                .Spacing(1.4f)
                .FitVertical();
            card.Width(PageWidth);

            // Compact, crisp Song Info row (cover + title/artist + inline stats)
            var songRow = new XcHStack().Spacing(2.5f).Align(TextAnchor.MiddleLeft);
            songRow.ExpandWidth();

            var cover = new XcImage(15f, 15f, XcUiAssets.TryGetSampleCoverSprite(), XcIconId.Play);

            var infoCol = new XcVStack().Spacing(0.4f).Align(TextAnchor.MiddleLeft).ExpandChildren(width: true, height: false);
            infoCol.ExpandWidth();

            var titleRow = new XcHStack().Spacing(1.2f).Align(TextAnchor.MiddleLeft);
            titleRow.ExpandWidth();
            var titleText = new XcText(string.Empty, XcTextStyle.Title).Bold().Wrap(false).Bind(_state.SongTitle);
            titleText.ExpandWidth();
            var charBadge = new XcBadge("STANDARD", XcBadgeVariant.Accent);
            _blBadge = new XcBadge("BL 9.42", XcBadgeVariant.Accent, icon: XcIconId.Star)
                .CustomColor(XcPalette.Hex("#D946EFFF"));
            _blBadge.Tooltip("BeatLeader Ranked");
            _ssBadge = new XcBadge("SS 8.85", XcBadgeVariant.Warning, icon: XcIconId.Star)
                .CustomColor(XcPalette.Hex("#F5B700FF"));
            _ssBadge.Tooltip("ScoreSaber Ranked");
            titleRow.Add(titleText, _blBadge, _ssBadge, charBadge);

            var authorText = new XcText(string.Empty, XcTextStyle.Body)
                .Color(p => p.TextSecondary)
                .Bind(_state.SongAuthor);
            authorText.ExpandWidth();

            var statsRow = new XcHStack()
                .Spacing(2.2f)
                .Align(TextAnchor.MiddleLeft)
                .ExpandChildren(width: false, height: false);
            statsRow.Height(4.8f);
            statsRow.ExpandWidth();

            statsRow.Add(
                BuildStatItem(XcIconId.StatDuration, _state.SongLength.Value, "Song Length", out _statLengthVal),
                BuildStatItem(XcIconId.StatBpm, _state.SongBpm.Value, "Beats Per Minute (BPM)", out _statBpmVal),
                BuildStatItem(XcIconId.StatNjs, _state.SongNjs.Value, "Note Jump Speed (NJS)", out _statNjsVal),
                BuildStatItem(XcIconId.StatNps, _state.SongNps.Value, "Notes Per Second (NPS)", out _statNpsVal),
                BuildStatItem(XcIconId.StatNotes, _state.SongNotes.Value, "Total Notes", out _statNotesVal),
                BuildStatItem(XcIconId.StatBombs, _state.SongBombs.Value, "Bombs", out _statBombsVal),
                BuildStatItem(XcIconId.StatObstacles, _state.SongWalls.Value, "Obstacles / Walls", out _statWallsVal));

            infoCol.Add(titleRow, authorText, statsRow);
            songRow.Add(cover, infoCol);

            // Full-width Difficulty Picker Bar
            var diffTabs = new XcSegmentedTabs(
                    new[] { "Easy", "Normal", "Hard", "Expert", "Expert+" },
                    _state.SelectedDiffIndex.Value,
                    XcTabVariant.Underline)
                .Bind(_state.SelectedDiffIndex);
            diffTabs.Height(6.0f);
            diffTabs.ExpandWidth();

            // Optional Download Progress Strip (visible during BeatSaver download)
            _downloadBox = new XcCard(XcCardVariant.Elevated, XcRadius.Sm).Padding(2, 1).Spacing(0.5f).FitVertical();
            _downloadBox.ExpandWidth();
            var dlRow = new XcHStack().Spacing(2f).Align(TextAnchor.MiddleLeft);
            dlRow.ExpandWidth();
            var dlLbl = new XcText("Downloading map...", XcTextStyle.Body).Color(p => p.TextSecondary);
            dlLbl.Width(28f);
            var dlBar = new XcProgressBar(_state.DownloadProgress.Value, XcBadgeVariant.Accent, showPercent: true)
                .Bind(_state.DownloadProgress);
            dlRow.Add(dlLbl, dlBar);
            _downloadBox.Add(dlRow);

            // Optional "Your Suggestion" Strip (ONLY visible when the player actually suggested their own map)
            _suggestionBox = new XcCard(XcCardVariant.Outlined, XcRadius.Sm).Padding(2, 1).FitVertical();
            _suggestionBox.ExpandWidth();
            var sugRow = new XcHStack().Spacing(1.5f).Align(TextAnchor.MiddleLeft);
            sugRow.Height(5.4f);
            sugRow.ExpandWidth();
            _suggestionLabel = new XcText(string.Empty, XcTextStyle.Body).Color(p => p.TextSecondary);
            _suggestionLabel.ExpandWidth();
            var clearSugBtn = new XcButton(string.Empty, XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.Close)
                .OnClick(() =>
                {
                    _state.OwnSuggestion.Value = string.Empty;
                    ShowToast("Removed your song suggestion", XcBadgeVariant.Neutral, 1.4f);
                });
            clearSugBtn.Size(5.2f, 5.2f);
            sugRow.Add(new XcBadge("YOUR SUGGESTION", XcBadgeVariant.Info), _suggestionLabel, clearSugBtn);
            _suggestionBox.Add(sugRow);

            // Optional Requirement Warning Strip (if missing NoodleExtensions / Chroma / ME etc.)
            _reqWarningBox = new XcCard(XcCardVariant.Danger, XcRadius.Sm).Padding(2, 1).FitVertical();
            _reqWarningBox.ExpandWidth();
            var reqRow = new XcHStack().Spacing(1.5f).Align(TextAnchor.MiddleLeft);
            reqRow.Height(4.8f);
            reqRow.ExpandWidth();
            _reqWarningLabel = new XcText(string.Empty, XcTextStyle.Caption).Bold().Color(p => p.Danger);
            _reqWarningLabel.ExpandWidth();
            reqRow.Add(new XcIcon(XcIconId.Warning, 3.2f).Color(p => p.Danger), _reqWarningLabel);
            _reqWarningBox.Add(reqRow);

            card.Add(songRow, new XcDivider(), diffTabs, _reqWarningBox, _downloadBox, _suggestionBox);
            return card;
        }

        private XcCard BuildRoomSettingsStage()
        {
            var card = new XcCard(XcCardVariant.Default, XcRadius.Md, name: "RoomSettingsStage")
                .Padding(3, 2)
                .Spacing(1.2f)
                .FitVertical();
            card.Width(PageWidth);

            var headerActions = new XcHStack().Spacing(1.2f).Align(TextAnchor.MiddleRight);
            var saveDefaultsBtn = new XcButton("Save as Defaults", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Check)
                .OnClick(() => ShowToast("Saved as your default host room settings!", XcBadgeVariant.Success, 1.8f));
            saveDefaultsBtn.Width(26f);
            var backLobbyBtn = new XcButton("Back to Lobby", XcButtonVariant.Primary, XcButtonSize.Sm)
                .OnClick(() => _state.ShowRoomSettings.Value = false);
            backLobbyBtn.Width(22f);
            headerActions.Add(saveDefaultsBtn, backLobbyBtn);

            card.Header("Room Settings", XcIconId.Gear, headerActions);

            _guestBanner = new XcText("Host-only room settings (read-only as Guest)", XcTextStyle.Body)
                .Align(TextAlignmentOptions.Midline)
                .Color(p => p.Warning);
            _guestBanner.ExpandWidth();

            var scroll = new XcScrollArea(height: 39f, showBackground: false);

            _rsPublic = new XcToggle(_state.IsPublic.Value).Bind(_state.IsPublic);
            _rsLayout = new XcChoice(new[] { "Front", "Lanes", "Gallery" }, _state.LayoutIndex.Value).BindIndex(_state.LayoutIndex);
            _rsLayout.Width(30f);
            _rsSongPick = new XcChoice(new[] { "Host picks", "Vote", "Round robin", "Random" }, _state.SongPickIndex.Value).BindIndex(_state.SongPickIndex);
            _rsSongPick.Width(30f);
            _rsFreeDiff = new XcToggle(_state.FreeDiff.Value).Bind(_state.FreeDiff);
            _rsFreeMods = new XcToggle(_state.FreeMods.Value).Bind(_state.FreeMods);
            _rsScoreSub = new XcToggle(_state.LeaderboardUpload.Value).Bind(_state.LeaderboardUpload);
            _rsCountdown = new XcSlider(0f, 30f, _state.CountdownSeconds.Value, step: 1f, integerOnly: true, v => $"{v:0} s")
                .Bind(_state.CountdownSeconds);
            _rsSkipResults = new XcToggle(_state.SkipResults.Value).Bind(_state.SkipResults);
            _rsResultsWait = new XcSlider(0f, 120f, _state.ResultsWaitSeconds.Value, step: 5f, integerOnly: true, v => $"{v:0} s")
                .Bind(_state.ResultsWaitSeconds);
            _rsBlockedMods = new XcTextInput(_state.BlockedMods.Value, "e.g. IntroSkip", "Blocked Mod IDs", 64, XcIconId.Shield)
                .WithKeyboardHost((t, v, max, cb) => ShowKeyboard(t, v, max, cb))
                .Bind(_state.BlockedMods);

            scroll.Add(
                new XcSettingRow("Leaderboard upload", _rsScoreSub, "On by default - submits normal rounds to BeatLeader / ScoreSaber"),
                new XcSettingRow("Public room", _rsPublic, "Listed in the server browser"),
                new XcSettingRow("My arena view", _rsLayout, "Personal preference: Front (default), Lanes, or Gallery"),
                new XcSettingRow("Song choice", _rsSongPick, "Who decides the next beatmap"),
                new XcSettingRow("Own difficulty per player", _rsFreeDiff, "Everyone can pick their own difficulty"),
                new XcSettingRow("Own modifiers per player", _rsFreeMods, "Personal modifiers (song speed stays synced)"),
                new XcSettingRow("Start countdown", _rsCountdown),
                new XcSettingRow("Skip results screen", _rsSkipResults),
                new XcSettingRow("Results wait timeout", _rsResultsWait),
                new XcSettingRow("Blocked mods", _rsBlockedMods, "Comma-separated BSIPA mod IDs"));

            card.Add(_guestBanner, scroll);
            return card;
        }

        private static XcHStack BuildStatItem(XcIconId icon, string value, string tooltip, out XcText valueLabel)
        {
            var item = new XcHStack()
                .Spacing(0.9f)
                .Align(TextAnchor.MiddleLeft)
                .ExpandChildren(width: false, height: false);
            item.Height(4.6f);
            item.Tooltip(tooltip);

            var ic = new XcIcon(icon, 3.1f).Color(p => p.AccentSecondary);
            valueLabel = new XcText(value, XcTextStyle.Body).Bold().Color(p => p.TextPrimary);
            item.Add(ic, valueLabel);
            return item;
        }

        private void OnRoleOrRoomChanged(bool _) => SyncAllVisuals();
        private void OnCodeHiddenChanged(bool _) => SyncAllVisuals();
        private void OnReadyChanged(bool _) => SyncAllVisuals();
        private void OnVoiceMutedChanged(bool _) => SyncAllVisuals();
        private void OnShowRoomSettingsChanged(bool _) => SyncAllVisuals();
        private void OnDownloadVisibleChanged(bool _) => SyncAllVisuals();
        private void OnSuggestionChanged(string _) => SyncAllVisuals();

        private void OnRankedOrReqChanged(string _) => SyncAllVisuals();

        private void OnStatsChanged(string _)
        {
            if (_statLengthVal != null)
            {
                _statLengthVal.Text = _state.SongLength.Value;
            }

            if (_statBpmVal != null)
            {
                _statBpmVal.Text = _state.SongBpm.Value;
            }

            if (_statNjsVal != null)
            {
                _statNjsVal.Text = _state.SongNjs.Value;
            }

            if (_statNpsVal != null)
            {
                _statNpsVal.Text = _state.SongNps.Value;
            }

            if (_statNotesVal != null)
            {
                _statNotesVal.Text = _state.SongNotes.Value;
            }

            if (_statBombsVal != null)
            {
                _statBombsVal.Text = _state.SongBombs.Value;
            }

            if (_statWallsVal != null)
            {
                _statWallsVal.Text = _state.SongWalls.Value;
            }
        }

        private void SyncAllVisuals()
        {
            bool host = _state.IsHost.Value;
            bool pub = _state.IsPublic.Value;
            bool showSettings = _state.ShowRoomSettings.Value;

            _rolePreviewBtn?.SetText(host ? "Role: Host" : "Role: Guest");
            _visibilityBadge?.Set(pub ? "PUBLIC" : "PRIVATE", pub ? XcBadgeVariant.Success : XcBadgeVariant.Warning);
            _codeBtn?.SetText(_state.CodeHidden.Value ? "*****" : "XK94M");
            _lockBtn?.Interactable(host);
            _eyeBtn?.Variant(_state.CodeHidden.Value ? XcButtonVariant.Primary : XcButtonVariant.Secondary);
            _micBtn?.Variant(_state.VoiceMuted.Value ? XcButtonVariant.Danger : XcButtonVariant.Secondary);
            _settingsBtn?.Variant(showSettings ? XcButtonVariant.Primary : XcButtonVariant.Secondary);

            // Host = START only (no pointless Ready button); Guest = READY toggle
            if (_primaryActionBtn != null)
            {
                _primaryActionBtn.SetText(host ? "START" : (_state.IsReady.Value ? "READY" : "NOT READY"));
                _primaryActionBtn.Variant(host
                    ? XcButtonVariant.Primary
                    : (_state.IsReady.Value ? XcButtonVariant.Success : XcButtonVariant.Secondary));
            }

            // Lock host-only controls cleanly when viewing as Guest (My Arena stays editable for EVERY player!)
            _quickLayout?.Interactable(true);
            _quickSongPick?.Interactable(host);
            _quickFreeDiff?.Interactable(host);
            _quickFreeMods?.Interactable(host);

            _rsPublic?.Interactable(host);
            _rsLayout?.Interactable(true);
            _rsSongPick?.Interactable(host);
            _rsFreeDiff?.Interactable(host);
            _rsFreeMods?.Interactable(host);
            _rsScoreSub?.Interactable(host);
            _rsCountdown?.Interactable(host);
            _rsSkipResults?.Interactable(host);
            _rsResultsWait?.Interactable(host);
            _rsBlockedMods?.Interactable(host);
            _guestBanner?.Visible(!host);

            // Ranked badges (BL / SS / Both, SongRankedBadge style)
            bool hasBl = !string.IsNullOrEmpty(_state.BlStars.Value);
            bool hasSs = !string.IsNullOrEmpty(_state.SsStars.Value);
            _blBadge?.Visible(hasBl);
            if (hasBl && _blBadge != null)
            {
                _blBadge.Set($"BL {_state.BlStars.Value}");
                _blBadge.Tooltip($"BeatLeader Ranked ({_state.BlStars.Value} Stars)");
            }

            _ssBadge?.Visible(hasSs);
            if (hasSs && _ssBadge != null)
            {
                _ssBadge.Set($"SS {_state.SsStars.Value}");
                _ssBadge.Tooltip($"ScoreSaber Ranked ({_state.SsStars.Value} Stars)");
            }

            bool hasReqWarn = !string.IsNullOrEmpty(_state.RequirementWarning.Value);
            _reqWarningBox?.Visible(hasReqWarn);
            if (_reqWarningLabel != null)
            {
                _reqWarningLabel.Text = _state.RequirementWarning.Value;
            }

            _quickRoomCard?.Visible(!showSettings);
            _beatmapStage?.Visible(!showSettings);
            _roomSettingsStage?.Visible(showSettings);
            _downloadBox?.Visible(_state.IsDownloading.Value);

            bool hasSuggestion = !string.IsNullOrEmpty(_state.OwnSuggestion.Value);
            _suggestionBox?.Visible(hasSuggestion);
            if (_suggestionLabel != null)
            {
                _suggestionLabel.Text = _state.OwnSuggestion.Value;
            }

            RebuildAllLayouts();
        }
    }
}
