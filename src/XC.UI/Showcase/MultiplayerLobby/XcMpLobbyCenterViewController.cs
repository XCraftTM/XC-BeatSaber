#nullable enable
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Theme;

namespace XC.UI.Showcase.MultiplayerLobby
{
    /// <summary>
    /// Center screen of the redesigned XC Multiplayer Lobby UI:
    /// inspired by BeatSaberPlus Multiplayer+ (header + prominent START/READY, compact 3-column Quick Controls,
    /// and Select Level / BetterSongSearch on top) with the entire lower stage freed up for the active Beatmap
    /// card, Difficulty selector, optional Download progress / Own Suggestion strip, and toggleable Room Settings
    /// (because the Player List lives in full size on the Right Screen).
    /// </summary>
    public sealed class XcMpLobbyCenterViewController : XcViewController
    {
        private const float PageWidth = 108f;

        private XcMpLobbyPreviewState _state = new XcMpLobbyPreviewState();

        // Dynamic controls updated by state changes
        private XcBadge? _visibilityBadge;
        private XcButton? _codeBtn;
        private XcButton? _lockBtn;
        private XcButton? _eyeBtn;
        private XcButton? _micBtn;
        private XcButton? _settingsBtn;

        private XcButton? _startBtn;
        private XcButton? _readyBtn;

        private XcChoice? _quickLayout;
        private XcChoice? _quickSongPick;
        private XcToggle? _quickFreeDiff;
        private XcToggle? _quickFreeMods;
        private XcToggle? _quickScoreSub;

        private XcCard? _beatmapStage;
        private XcCard? _roomSettingsStage;
        private XcCard? _downloadBox;
        private XcCard? _suggestionBox;
        private XcText? _suggestionLabel;
        private XcText? _guestBanner;

        // Room settings host-only rows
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

        private XcStatTile? _bpmTile;
        private XcStatTile? _lenTile;
        private XcStatTile? _npsTile;
        private XcStatTile? _notesTile;

        /// <summary>Binds the shared 3-screen lobby preview state.</summary>
        public void BindState(XcMpLobbyPreviewState state) => _state = state;

        /// <inheritdoc />
        protected override void BuildUi(XcVStack root)
        {
            root.Spacing(1.3f).Padding(0, 0, 1, 0);

            // 1. TOP HEADER BAR (Room visibility, code, count, ping + MP+-style icon actions)
            var topBar = new XcHStack(name: "LobbyTopBar")
                .Spacing(1.4f)
                .Align(TextAnchor.MiddleLeft);
            topBar.Size(PageWidth, 5.8f);
            topBar.Layout.minHeight = 5.8f;
            topBar.Layout.flexibleHeight = 0f;

            _visibilityBadge = new XcBadge("PUBLIC", XcBadgeVariant.Success, showDot: true);

            _codeBtn = new XcButton("XK94M", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Copy)
                .OnClick(() => ShowToast(_state.CodeHidden.Value ? "Hidden room code copied" : "Room code XK94M copied", XcBadgeVariant.Info, 1.5f));
            _codeBtn.Width(18f);

            var playersText = new XcText("8 / 12  -  18 ms", XcTextStyle.Caption).Color(p => p.TextSecondary);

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
            _settingsBtn.Width(15f);

            topBar.Add(
                _visibilityBadge,
                _codeBtn,
                playersText,
                new XcSpacer(),
                _lockBtn,
                _eyeBtn,
                _micBtn,
                _settingsBtn);

            // 2. MP+-STYLE QUICK CONTROLS BAR (Start/Ready left | 3x2 Quick Toggles center | Select Level / BSS right)
            var quickBar = new XcCard(XcCardVariant.Default, XcRadius.Md, name: "QuickControlsCard")
                .Padding(2, 1)
                .Spacing(0f)
                .FitVertical();
            quickBar.Width(PageWidth);

            var quickRow = new XcHStack()
                .Spacing(2.0f)
                .Align(TextAnchor.MiddleCenter)
                .ExpandChildren(width: false, height: false);
            quickRow.Height(13.2f);
            quickRow.ExpandWidth();

            // Left primary action column (START + READY)
            var leftActions = new XcVStack()
                .Spacing(1.0f)
                .Align(TextAnchor.MiddleCenter)
                .ExpandChildren(width: true, height: false);
            leftActions.Width(17.5f);
            leftActions.Layout.minWidth = 17.5f;
            leftActions.Layout.flexibleWidth = 0f;

            _startBtn = new XcButton("START", XcButtonVariant.Primary, XcButtonSize.Sm, XcIconId.Play)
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
                    }
                });
            _startBtn.Height(6.8f);
            _startBtn.Layout.minHeight = 6.8f;

            _readyBtn = new XcButton("READY", XcButtonVariant.Success, XcButtonSize.Sm, XcIconId.Check)
                .OnClick(() =>
                {
                    _state.IsReady.Value = !_state.IsReady.Value;
                    ShowToast(_state.IsReady.Value ? "Marked Ready" : "Marked Not Ready",
                        _state.IsReady.Value ? XcBadgeVariant.Success : XcBadgeVariant.Neutral, 1.3f);
                });
            _readyBtn.Height(5.4f);
            _readyBtn.Layout.minHeight = 5.4f;

            leftActions.Add(_startBtn, _readyBtn);

            // Center 3x2 quick controls grid (clean, airy, zero cramped text)
            var quickCols = new XcHStack()
                .Spacing(2.0f)
                .Align(TextAnchor.MiddleCenter)
                .ExpandChildren(width: true, height: false);
            quickCols.ExpandWidth();

            // Col 1: Player toggles (Spectate + Score Sub.)
            var col1 = new XcVStack().Spacing(1.2f).ExpandChildren(width: true, height: false);
            var spectateToggle = new XcToggle(_state.IsSpectating.Value).Bind(_state.IsSpectating);
            _quickScoreSub = new XcToggle(_state.LeaderboardUpload.Value).Bind(_state.LeaderboardUpload);
            col1.Add(
                BuildQuickToggleRow("Spectate", spectateToggle),
                BuildQuickToggleRow("Score Sub.", _quickScoreSub));

            // Col 2: Layout + Free Diff (host-only)
            var col2 = new XcVStack().Spacing(1.2f).ExpandChildren(width: true, height: false);
            _quickLayout = new XcChoice(new[] { "Lanes", "Front", "Gallery" }, _state.LayoutIndex.Value)
                .BindIndex(_state.LayoutIndex);
            _quickLayout.Size(15.5f, 5.2f);
            _quickFreeDiff = new XcToggle(_state.FreeDiff.Value).Bind(_state.FreeDiff);
            col2.Add(
                BuildQuickControlRow("Layout", _quickLayout),
                BuildQuickToggleRow("Free Diff", _quickFreeDiff));

            // Col 3: Song Pick + Free Mods (host-only)
            var col3 = new XcVStack().Spacing(1.2f).ExpandChildren(width: true, height: false);
            _quickSongPick = new XcChoice(new[] { "Host", "Vote", "Queue", "Rand" }, _state.SongPickIndex.Value)
                .BindIndex(_state.SongPickIndex);
            _quickSongPick.Size(15.5f, 5.2f);
            _quickFreeMods = new XcToggle(_state.FreeMods.Value).Bind(_state.FreeMods);
            col3.Add(
                BuildQuickControlRow("Song Pick", _quickSongPick),
                BuildQuickToggleRow("Free Mods", _quickFreeMods));

            quickCols.Add(col1, col2, col3);

            // Right action column (Select Level + BetterSongSearch)
            var rightActions = new XcVStack()
                .Spacing(1.0f)
                .Align(TextAnchor.MiddleCenter)
                .ExpandChildren(width: true, height: false);
            rightActions.Width(19.5f);
            rightActions.Layout.minWidth = 19.5f;
            rightActions.Layout.flexibleWidth = 0f;

            var selectLevelBtn = new XcButton("Select Level", XcButtonVariant.Primary, XcButtonSize.Sm, XcIconId.Search)
                .OnClick(() => ShowToast("Opens native SongCore Song Selector", XcBadgeVariant.Info, 1.8f));
            selectLevelBtn.Height(6.8f);
            selectLevelBtn.Layout.minHeight = 6.8f;

            var bssBtn = new XcButton("BetterSongSearch", XcButtonVariant.Outline, XcButtonSize.Sm)
                .FontSize(2.45f)
                .OnClick(() => ShowToast("Opens BetterSongSearch directly", XcBadgeVariant.Info, 1.8f));
            bssBtn.Height(5.4f);
            bssBtn.Layout.minHeight = 5.4f;

            rightActions.Add(selectLevelBtn, bssBtn);

            quickRow.Add(leftActions, quickCols, rightActions);
            quickBar.Add(quickRow);

            // 3A. MAIN STAGE: SELECTED BEATMAP (uses all the freed space because Player List is on the Right!)
            _beatmapStage = BuildBeatmapStage();

            // 3B. ALTERNATE STAGE: FULL ROOM SETTINGS (toggled via Gear button)
            _roomSettingsStage = BuildRoomSettingsStage();

            // 4. BOTTOM STATUS BAR (clean single strip like MP+'s bottom bar)
            var bottomBar = new XcHStack(name: "LobbyBottomBar")
                .Spacing(2f)
                .Align(TextAnchor.MiddleLeft);
            bottomBar.Size(PageWidth, 5.4f);
            bottomBar.Layout.minHeight = 5.4f;
            bottomBar.Layout.flexibleHeight = 0f;

            var xcSettingsBtn = new XcButton("XC Settings", XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.Sliders)
                .OnClick(() => ShowToast("Opens XC Multiplayer & Voice Settings", XcBadgeVariant.Info, 1.6f));
            xcSettingsBtn.Width(21f);

            var statusText = new XcText(string.Empty, XcTextStyle.Caption)
                .Align(TextAlignmentOptions.Midline)
                .Color(p => p.Success)
                .Bind(_state.StatusMessage);
            statusText.ExpandWidth();

            var rightHint = new XcText("Player List -> Right Screen", XcTextStyle.Caption)
                .Align(TextAlignmentOptions.MidlineRight)
                .Color(p => p.TextMuted);
            rightHint.Width(24f);

            bottomBar.Add(xcSettingsBtn, statusText, rightHint);

            root.Add(topBar, quickBar, _beatmapStage, _roomSettingsStage, bottomBar);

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
            _state.SongNps.Changed += OnStatsChanged;
            _state.SongNotes.Changed += OnStatsChanged;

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
            _state.SongNps.Changed -= OnStatsChanged;
            _state.SongNotes.Changed -= OnStatsChanged;
            base.OnDestroy();
        }

        private static XcHStack BuildQuickToggleRow(string label, XcToggle toggle)
        {
            var row = new XcHStack().Spacing(1.2f).Align(TextAnchor.MiddleLeft);
            row.Height(5.4f);
            row.ExpandWidth();
            var lbl = new XcText(label, XcTextStyle.Caption).Bold().Wrap(false).Color(p => p.TextSecondary);
            lbl.ExpandWidth();
            row.Add(lbl, toggle);
            return row;
        }

        private static XcHStack BuildQuickControlRow(string label, XcElement control)
        {
            var row = new XcHStack().Spacing(1.0f).Align(TextAnchor.MiddleLeft);
            row.Height(5.4f);
            row.ExpandWidth();
            var lbl = new XcText(label, XcTextStyle.Caption).Bold().Wrap(false).Color(p => p.TextSecondary);
            lbl.ExpandWidth();
            row.Add(lbl, control);
            return row;
        }

        private XcCard BuildBeatmapStage()
        {
            var card = new XcCard(XcCardVariant.Default, XcRadius.Md, name: "BeatmapStage")
                .Padding(3, 2)
                .Spacing(1.6f)
                .FitVertical();
            card.Width(PageWidth);

            // Top section: Large cover art + Song title / artist + 4 crisp metric tiles
            var heroRow = new XcHStack().Spacing(3.0f).Align(TextAnchor.MiddleLeft);
            heroRow.ExpandWidth();

            var cover = new XcCard(XcCardVariant.Elevated, XcRadius.Md).Align(TextAnchor.MiddleCenter);
            cover.Size(18f, 18f);
            cover.Layout.minWidth = 18f;
            cover.Layout.minHeight = 18f;
            cover.Layout.flexibleWidth = 0f;
            cover.Add(new XcIcon(XcIconId.Play, 7.0f).Color(p => p.AccentSecondary));

            var infoCol = new XcVStack().Spacing(0.8f).Align(TextAnchor.MiddleLeft).ExpandChildren(width: true, height: false);
            infoCol.ExpandWidth();

            var titleRow = new XcHStack().Spacing(1.5f).Align(TextAnchor.MiddleLeft);
            titleRow.ExpandWidth();
            var titleText = new XcText(string.Empty, XcTextStyle.Hero).FontSize(4.6f).Bold().Bind(_state.SongTitle);
            titleText.ExpandWidth();
            var charBadge = new XcBadge("STANDARD", XcBadgeVariant.Accent);
            titleRow.Add(titleText, charBadge);

            var authorText = new XcText(string.Empty, XcTextStyle.Body)
                .Color(p => p.TextSecondary)
                .Bind(_state.SongAuthor);
            authorText.ExpandWidth();

            var tiles = new XcHStack().Spacing(1.5f).ExpandChildren(width: true, height: false);
            tiles.ExpandWidth();
            _bpmTile = new XcStatTile("BPM", _state.SongBpm.Value, p => p.TextPrimary);
            _lenTile = new XcStatTile("LENGTH", _state.SongLength.Value, p => p.TextPrimary);
            _npsTile = new XcStatTile("NPS", _state.SongNps.Value, p => p.AccentSecondary);
            _notesTile = new XcStatTile("NOTES", _state.SongNotes.Value, p => p.TextSecondary);
            tiles.Add(_bpmTile, _lenTile, _npsTile, _notesTile);

            infoCol.Add(titleRow, authorText, tiles);
            heroRow.Add(cover, infoCol);

            // Full-width Difficulty Picker Bar
            var diffTabs = new XcSegmentedTabs(
                    new[] { "Easy", "Normal", "Hard", "Expert", "Expert+" },
                    _state.SelectedDiffIndex.Value,
                    XcTabVariant.Underline)
                .Bind(_state.SelectedDiffIndex);
            diffTabs.Height(5.8f);
            diffTabs.ExpandWidth();

            // Optional Download Progress Strip (visible during BeatSaver download)
            _downloadBox = new XcCard(XcCardVariant.Elevated, XcRadius.Sm).Padding(2, 1).Spacing(0.6f).FitVertical();
            _downloadBox.ExpandWidth();
            var dlRow = new XcHStack().Spacing(2f).Align(TextAnchor.MiddleLeft);
            dlRow.ExpandWidth();
            var dlLbl = new XcText("Downloading map from BeatSaver...", XcTextStyle.Caption).Color(p => p.TextSecondary);
            dlLbl.Width(34f);
            var dlBar = new XcProgressBar(_state.DownloadProgress.Value, XcBadgeVariant.Accent, showPercent: true)
                .Bind(_state.DownloadProgress);
            dlRow.Add(dlLbl, dlBar);
            _downloadBox.Add(dlRow);

            // Optional "Your Suggestion" Strip (ONLY visible when the player actually suggested their own map!)
            _suggestionBox = new XcCard(XcCardVariant.Outlined, XcRadius.Sm).Padding(2, 1).FitVertical();
            _suggestionBox.ExpandWidth();
            var sugRow = new XcHStack().Spacing(1.5f).Align(TextAnchor.MiddleLeft);
            sugRow.Height(5.4f);
            sugRow.ExpandWidth();
            _suggestionLabel = new XcText(string.Empty, XcTextStyle.Caption).Color(p => p.TextSecondary);
            _suggestionLabel.ExpandWidth();
            var clearSugBtn = new XcButton(string.Empty, XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.Close)
                .OnClick(() =>
                {
                    _state.OwnSuggestion.Value = string.Empty;
                    ShowToast("Removed your song suggestion", XcBadgeVariant.Neutral, 1.4f);
                });
            clearSugBtn.Size(5.0f, 5.0f);
            sugRow.Add(new XcBadge("YOUR SUGGESTION", XcBadgeVariant.Info), _suggestionLabel, clearSugBtn);
            _suggestionBox.Add(sugRow);

            card.Add(heroRow, new XcDivider(), diffTabs, _downloadBox, _suggestionBox);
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
            saveDefaultsBtn.Width(24f);
            var backLobbyBtn = new XcButton("Back to Lobby", XcButtonVariant.Primary, XcButtonSize.Sm)
                .OnClick(() => _state.ShowRoomSettings.Value = false);
            backLobbyBtn.Width(19f);
            headerActions.Add(saveDefaultsBtn, backLobbyBtn);

            card.Header("Room Settings", XcIconId.Gear, headerActions);

            _guestBanner = new XcText("Host-only room settings (read-only as Guest)", XcTextStyle.Caption)
                .Align(TextAlignmentOptions.Midline)
                .Color(p => p.Warning);
            _guestBanner.ExpandWidth();

            var scroll = new XcScrollArea(height: 35f, showBackground: false);

            _rsPublic = new XcToggle(_state.IsPublic.Value).Bind(_state.IsPublic);
            _rsLayout = new XcChoice(new[] { "Lanes", "Front", "Gallery" }, _state.LayoutIndex.Value).BindIndex(_state.LayoutIndex);
            _rsLayout.Width(28f);
            _rsSongPick = new XcChoice(new[] { "Host picks", "Vote", "Round robin", "Random" }, _state.SongPickIndex.Value).BindIndex(_state.SongPickIndex);
            _rsSongPick.Width(28f);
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
                new XcSettingRow("Players in the song", _rsLayout, "Lanes, Front (50:50), or Gallery"),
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

        private void OnRoleOrRoomChanged(bool _) => SyncAllVisuals();
        private void OnCodeHiddenChanged(bool _) => SyncAllVisuals();
        private void OnReadyChanged(bool _) => SyncAllVisuals();
        private void OnVoiceMutedChanged(bool _) => SyncAllVisuals();
        private void OnShowRoomSettingsChanged(bool _) => SyncAllVisuals();
        private void OnDownloadVisibleChanged(bool _) => SyncAllVisuals();
        private void OnSuggestionChanged(string _) => SyncAllVisuals();
        private void OnStatsChanged(string _)
        {
            _bpmTile?.SetValue(_state.SongBpm.Value);
            _lenTile?.SetValue(_state.SongLength.Value);
            _npsTile?.SetValue(_state.SongNps.Value);
            _notesTile?.SetValue(_state.SongNotes.Value);
        }

        private void SyncAllVisuals()
        {
            bool host = _state.IsHost.Value;
            bool pub = _state.IsPublic.Value;

            _visibilityBadge?.Set(pub ? "PUBLIC" : "PRIVATE", pub ? XcBadgeVariant.Success : XcBadgeVariant.Warning);
            _codeBtn?.SetText(_state.CodeHidden.Value ? "*****" : "XK94M");
            _lockBtn?.Interactable(host);
            _eyeBtn?.Variant(_state.CodeHidden.Value ? XcButtonVariant.Primary : XcButtonVariant.Secondary);
            _micBtn?.Variant(_state.VoiceMuted.Value ? XcButtonVariant.Danger : XcButtonVariant.Secondary);
            _settingsBtn?.Variant(_state.ShowRoomSettings.Value ? XcButtonVariant.Primary : XcButtonVariant.Secondary);

            if (_startBtn != null)
            {
                _startBtn.SetText(host ? "START" : (_state.IsReady.Value ? "READY" : "NOT READY"));
                _startBtn.Variant(host ? XcButtonVariant.Primary : (_state.IsReady.Value ? XcButtonVariant.Success : XcButtonVariant.Secondary));
            }

            if (_readyBtn != null)
            {
                _readyBtn.Visible(host);
                _readyBtn.SetText(_state.IsReady.Value ? "READY" : "NOT READY");
                _readyBtn.Variant(_state.IsReady.Value ? XcButtonVariant.Success : XcButtonVariant.Secondary);
            }

            // Lock host-only controls cleanly when viewing as Guest
            _quickLayout?.Interactable(host);
            _quickSongPick?.Interactable(host);
            _quickFreeDiff?.Interactable(host);
            _quickFreeMods?.Interactable(host);
            _quickScoreSub?.Interactable(host);

            _rsPublic?.Interactable(host);
            _rsLayout?.Interactable(host);
            _rsSongPick?.Interactable(host);
            _rsFreeDiff?.Interactable(host);
            _rsFreeMods?.Interactable(host);
            _rsScoreSub?.Interactable(host);
            _rsCountdown?.Interactable(host);
            _rsSkipResults?.Interactable(host);
            _rsResultsWait?.Interactable(host);
            _rsBlockedMods?.Interactable(host);
            _guestBanner?.Visible(!host);

            _beatmapStage?.Visible(!_state.ShowRoomSettings.Value);
            _roomSettingsStage?.Visible(_state.ShowRoomSettings.Value);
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
