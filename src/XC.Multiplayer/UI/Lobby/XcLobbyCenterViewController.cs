#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using SiraUtil.Logging;
using TMPro;
using UnityEngine;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Lobby;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Theme;
using Zenject;

namespace XC.Multiplayer.UI.Lobby
{
    /// <summary>
    /// Real Center Screen of the redesigned BSML-free XC Multiplayer Lobby:
    /// - Top Header Bar (Public/Private/QuickPlay badge, copyable/hideable room code, player count + ping, Lock/Eye/Mic/Room controls)
    /// - Primary Action Bar (START/CANCEL/STOP for Host or READY/JOIN for Guest, Spectate toggle with Missing-Mods crash guard, Search [BSS], Select [SongCore])
    /// - Quick Controls Card (Personal My Arena [Front default], Song Choice, Own Difficulty, Own Modifiers)
    /// - Compact Song Info + Difficulty Card (real SongCore/BeatSaver cover, BL/SS ranked badges, 7 native-icon stats with tooltips, Difficulty Bar, Requirement Warning, Download/Map-Share progress bar, non-host Suggestion strip with [x])
    /// - Toggleable Room Settings Stage (Leaderboard upload ON by default, Public, My Arena, Song Choice, Own Diff/Mods, Countdown, Skip Results, Results Wait, Blocked Mods via Beat-Saber-style keyboard, Reroll Code, Save as Defaults)
    /// - Bottom Bar (XC Settings, live status/countdown line, role pill).
    /// </summary>
    internal sealed class XcLobbyCenterViewController : XcViewController
    {
        private const float PageWidth = 108f;
        private const float StatusRefreshSec = 0.5f;

        private static readonly PlayerLayout[] ArenaLayouts = { PlayerLayout.Front, PlayerLayout.Lanes, PlayerLayout.Gallery };
        private static readonly string[] ArenaLabels = { "Front", "Lanes", "Gallery" };

        private static readonly SongPickMode[] PickModes = { SongPickMode.HostPicks, SongPickMode.Vote, SongPickMode.RoundRobin, SongPickMode.RandomPlayer };
        private static readonly string[] PickModeLabels = { "Host picks", "Vote", "Round robin", "Random" };

        private static readonly Difficulty[] AllDifficulties =
        {
            Difficulty.Easy,
            Difficulty.Normal,
            Difficulty.Hard,
            Difficulty.Expert,
            Difficulty.ExpertPlus,
        };

        private static readonly string[] DifficultyLabels = { "Easy", "Normal", "Hard", "Expert", "Expert+" };

        private MultiplayerSession _session = null!;
        private ILevelInfoSource _levels = null!;
        private ISongBrowserMod _songSearch = null!;
        private IXcVoiceControl? _voice;
        private SiraLog _log = null!;

        private bool _built;
        private bool _suppressCallbacks;
        private bool _codeVisible;
        private bool _showRoomSettings;
        private float _nextStatusTick;
        private string? _loadedCoverLevelId;
        private string? _loadedMetaLevelId;
        private int _coverRequestId;
        private int _metaRequestId;

        // Header controls
        private XcBadge? _visibilityBadge;
        private XcButton? _codeBtn;
        private XcText? _playersPingText;
        private XcButton? _lockBtn;
        private XcButton? _eyeBtn;
        private XcButton? _micBtn;
        private XcButton? _settingsBtn;

        // Primary Action Bar
        private XcButton? _primaryActionBtn;
        private XcToggle? _spectateToggle;
        private XcHStack? _spectateBox;
        private XcButton? _searchBtn;
        private XcButton? _selectBtn;

        // Quick Controls Card
        private XcCard? _quickRoomCard;
        private XcChoice? _quickLayout;
        private XcChoice? _quickSongPick;
        private XcToggle? _quickFreeDiff;
        private XcToggle? _quickFreeMods;

        // Beatmap Stage
        private XcCard? _beatmapStage;
        private XcImage? _coverImage;
        private XcText? _songTitleText;
        private XcBadge? _blBadge;
        private XcBadge? _ssBadge;
        private XcBadge? _charBadge;
        private XcText? _songAuthorText;
        private XcText? _statLengthVal;
        private XcText? _statBpmVal;
        private XcText? _statNjsVal;
        private XcText? _statNpsVal;
        private XcText? _statNotesVal;
        private XcText? _statBombsVal;
        private XcText? _statWallsVal;
        private XcSegmentedTabs? _diffTabs;
        private XcCard? _reqWarningBox;
        private XcText? _reqWarningLabel;
        private XcCard? _downloadBox;
        private XcText? _downloadLabel;
        private XcProgressBar? _downloadBar;
        private XcCard? _suggestionBox;
        private XcText? _suggestionLabel;

        // Room Settings Stage
        private XcCard? _roomSettingsStage;
        private XcButton? _saveDefaultsBtn;
        private XcText? _guestBanner;
        private XcToggle? _rsScoreSub;
        private XcToggle? _rsPublic;
        private XcChoice? _rsLayout;
        private XcChoice? _rsSongPick;
        private XcToggle? _rsFreeDiff;
        private XcToggle? _rsFreeMods;
        private XcSlider? _rsCountdown;
        private XcToggle? _rsSkipResults;
        private XcSlider? _rsResultsWait;
        private XcTextInput? _rsBlockedMods;
        private XcButton? _rsRerollBtn;

        // Bottom Bar
        private XcText? _statusText;
        private XcBadge? _roleBadge;

        [Inject]
        public void Construct(
            MultiplayerSession session,
            ILevelInfoSource levels,
            ISongBrowserMod songSearch,
            SiraLog log,
            [InjectOptional] IXcVoiceControl? voice = null)
        {
            _session = session;
            _levels = levels;
            _songSearch = songSearch;
            _log = log;
            _voice = voice;
        }

        /// <summary>Raised when the player presses Select to open SongCore song selection.</summary>
        public event Action? SelectLevelRequested;

        /// <summary>Raised when the player presses XC Settings in the bottom bar.</summary>
        public event Action? OpenXcSettingsRequested;

        /// <summary>Raised when the room code visibility toggle changes (top title bar mirrors it).</summary>
        public event Action? CodeVisibilityChanged;

        /// <summary>Raised when the player clicks a difficulty tab in the Beatmap card.</summary>
        public event Action<Difficulty>? DifficultySelected;

        /// <summary>Raised when a non-host clicks the [x] clear button on their suggested map.</summary>
        public event Action? ClearSuggestedBeatmapRequested;

        /// <summary>True while the room code is unmasked (streamer toggle).</summary>
        public bool CodeVisible => _codeVisible;

        /// <summary>Resets per-room UI toggles (hidden code, beatmap stage) when entering a room.</summary>
        public void ResetForRoom()
        {
            _codeVisible = false;
            _showRoomSettings = false;
            _loadedCoverLevelId = null;
            _loadedMetaLevelId = null;
            if (_built)
            {
                Refresh();
            }
        }

        /// <summary>Closes Room Settings stage back to the Lobby stage if currently open.</summary>
        public bool TryCloseRoomSettings()
        {
            if (!_showRoomSettings)
            {
                return false;
            }

            _showRoomSettings = false;
            if (_built)
            {
                Refresh();
            }

            return true;
        }

        /// <summary>Re-reads all live state from <see cref="MultiplayerSession"/> and refreshes visuals.</summary>
        public void Refresh()
        {
            if (!_built)
            {
                return;
            }

            RoomModel? room = _session.Room;
            if (room == null)
            {
                return;
            }

            _suppressCallbacks = true;
            try
            {
                SyncHeader(room);
                SyncActionBar(room);
                SyncQuickControls(room);
                SyncBeatmapStage(room);
                SyncRoomSettingsStage(room);
                SyncBottomBar(room);
            }
            finally
            {
                _suppressCallbacks = false;
            }

            RebuildAllLayouts();
        }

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

            _visibilityBadge = new XcBadge("PRIVATE", XcBadgeVariant.Warning, showDot: true);

            _codeBtn = new XcButton("*****", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Copy)
                .OnClick(OnCopyCodeClicked);
            _codeBtn.Width(19f);
            _codeBtn.Tooltip("Copy room code to clipboard");

            _playersPingText = new XcText("1 / 12", XcTextStyle.Body).Color(p => p.TextSecondary);

            _lockBtn = new XcButton(string.Empty, XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Lock)
                .OnClick(OnTogglePublicClicked);

            _eyeBtn = new XcButton(string.Empty, XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Eye)
                .OnClick(OnToggleCodeVisibilityClicked);
            _eyeBtn.Tooltip("Show or hide room code (streamer mode)");

            _micBtn = new XcButton(string.Empty, XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Mic)
                .OnClick(OnToggleVoiceMuteClicked);
            _micBtn.Tooltip("Mute or unmute XC Voice microphone");

            _settingsBtn = new XcButton("Room", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Gear)
                .OnClick(() =>
                {
                    _showRoomSettings = !_showRoomSettings;
                    Refresh();
                });
            _settingsBtn.Width(16f);
            _settingsBtn.Tooltip("Open or close Room Settings");

            topBar.Add(
                _visibilityBadge,
                _codeBtn,
                _playersPingText,
                new XcSpacer(),
                _lockBtn,
                _eyeBtn,
                _micBtn,
                _settingsBtn);

            // 2. PRIMARY ACTION BAR (START/READY | Spectate | Search + Select)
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
                .OnClick(OnPrimaryActionClicked);
            _primaryActionBtn.Size(23f, 8.8f);
            _primaryActionBtn.Layout.minWidth = 23f;
            _primaryActionBtn.Layout.minHeight = 8.8f;
            _primaryActionBtn.Layout.flexibleWidth = 0f;

            _spectateToggle = new XcToggle(false).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _session.SetWantsSpectate(v);
            });
            _spectateBox = new XcHStack()
                .Spacing(1.6f)
                .Padding(2, 0, 0, 0)
                .Align(TextAnchor.MiddleLeft)
                .ExpandChildren(width: false, height: false);
            _spectateBox.Add(
                new XcIcon(XcIconId.Eye, 3.6f).Color(p => p.AccentSecondary),
                new XcText("Spectate", XcTextStyle.Label).Bold().Color(p => p.TextPrimary),
                _spectateToggle);

            _searchBtn = new XcButton("Search", XcButtonVariant.Secondary, XcButtonSize.Md, XcIconId.Download)
                .OnClick(() =>
                {
                    if (_songSearch.IsAvailable)
                    {
                        _songSearch.Open();
                    }
                    else
                    {
                        ShowToast("BetterSongSearch is not installed", XcBadgeVariant.Warning, 1.8f);
                    }
                });
            _searchBtn.Size(21.5f, 8.8f);
            _searchBtn.Layout.minWidth = 21.5f;
            _searchBtn.Layout.minHeight = 8.8f;
            _searchBtn.Layout.flexibleWidth = 0f;
            _searchBtn.Tooltip("Search & download songs via BetterSongSearch");

            _selectBtn = new XcButton("Select", XcButtonVariant.Primary, XcButtonSize.Md, XcIconId.Search)
                .OnClick(() => SelectLevelRequested?.Invoke());
            _selectBtn.Size(21.5f, 8.8f);
            _selectBtn.Layout.minWidth = 21.5f;
            _selectBtn.Layout.minHeight = 8.8f;
            _selectBtn.Layout.flexibleWidth = 0f;
            _selectBtn.Tooltip("Pick an installed song (SongCore)");

            actionRow.Add(_primaryActionBtn, _spectateBox, new XcSpacer(), _searchBtn, _selectBtn);
            actionBar.Add(actionRow);

            // 3. QUICK ROOM CONTROLS CARD (My Arena [personal!] | Song Choice | Own Difficulty | Own Modifiers)
            _quickRoomCard = new XcCard(XcCardVariant.Default, XcRadius.Md, name: "QuickRoomControlsCard")
                .Padding(3, 1)
                .Spacing(1.2f)
                .FitVertical();
            _quickRoomCard.Width(PageWidth);

            var quickGridRow1 = new XcHStack().Spacing(4.0f).ExpandChildren(width: true, height: false);
            quickGridRow1.Height(6.0f);
            quickGridRow1.ExpandWidth();

            _quickLayout = new XcChoice(ArenaLabels, 0).OnChange((idx, _) =>
            {
                if (_suppressCallbacks || idx < 0 || idx >= ArenaLayouts.Length) return;
                _session.SetArenaLayout(ArenaLayouts[idx]);
            });
            _quickLayout.Size(22f, 5.6f);
            _quickLayout.Tooltip("Your personal arena view (Front = default, Lanes, or Gallery)");

            _quickSongPick = new XcChoice(PickModeLabels, 0).OnChange((idx, _) =>
            {
                if (_suppressCallbacks || idx < 0 || idx >= PickModes.Length) return;
                _session.ChangeSettings(s => s.SongSelection = PickModes[idx]);
            });
            _quickSongPick.Size(24f, 5.6f);
            _quickSongPick.Tooltip("Host setting: how the next map is chosen");

            quickGridRow1.Add(
                BuildQuickRow("My Arena", _quickLayout),
                BuildQuickRow("Song Choice", _quickSongPick));

            var quickGridRow2 = new XcHStack().Spacing(4.0f).ExpandChildren(width: true, height: false);
            quickGridRow2.Height(5.8f);
            quickGridRow2.ExpandWidth();

            _quickFreeDiff = new XcToggle(false).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _session.ChangeSettings(s => s.PerPlayerDifficulty = v);
            });
            _quickFreeMods = new XcToggle(false).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _session.ChangeSettings(s => s.PerPlayerModifiers = v);
            });

            quickGridRow2.Add(
                BuildQuickRow("Own Difficulty", _quickFreeDiff),
                BuildQuickRow("Own Modifiers", _quickFreeMods));

            _quickRoomCard.Add(quickGridRow1, quickGridRow2);

            // 4A. BEATMAP STAGE
            _beatmapStage = BuildBeatmapStage();

            // 4B. ROOM SETTINGS STAGE
            _roomSettingsStage = BuildRoomSettingsStage();

            // 5. BOTTOM BAR
            var bottomBar = new XcHStack(name: "LobbyBottomBar")
                .Spacing(1.6f)
                .Align(TextAnchor.MiddleLeft);
            bottomBar.Size(PageWidth, 6.2f);
            bottomBar.Layout.minHeight = 6.2f;
            bottomBar.Layout.flexibleHeight = 0f;

            var xcSettingsBtn = new XcButton("XC Settings", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Sliders)
                .OnClick(() => OpenXcSettingsRequested?.Invoke());
            xcSettingsBtn.Width(21f);
            xcSettingsBtn.Tooltip("Open XC Multiplayer client settings");

            _statusText = new XcText(string.Empty, XcTextStyle.Body)
                .Align(TextAlignmentOptions.Midline)
                .Color(p => p.Success);
            _statusText.ExpandWidth();

            _roleBadge = new XcBadge("HOST", XcBadgeVariant.Warning, icon: XcIconId.Crown);

            bottomBar.Add(xcSettingsBtn, _statusText, _roleBadge);

            root.Add(topBar, actionBar, _quickRoomCard, _beatmapStage, _roomSettingsStage, bottomBar);

            if (_voice != null)
            {
                _voice.Changed += OnVoiceChanged;
            }

            _built = true;
            Refresh();
        }

        private void Update()
        {
            if (!_built || !isActiveAndEnabled || _session.Room == null)
            {
                return;
            }

            if (Time.unscaledTime >= _nextStatusTick)
            {
                _nextStatusTick = Time.unscaledTime + StatusRefreshSec;
                RoomModel? room = _session.Room;
                if (room != null)
                {
                    SyncHeader(room);
                    SyncBottomBar(room);
                }
            }
        }

        /// <inheritdoc />
        protected override void OnDestroy()
        {
            if (_voice != null)
            {
                _voice.Changed -= OnVoiceChanged;
            }

            base.OnDestroy();
        }

        private void OnVoiceChanged()
        {
            if (_built && _session.Room != null)
            {
                SyncHeader(_session.Room);
            }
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

            var songRow = new XcHStack().Spacing(2.5f).Align(TextAnchor.MiddleLeft);
            songRow.ExpandWidth();

            _coverImage = new XcImage(15f, 15f, null, XcIconId.Play);

            var infoCol = new XcVStack().Spacing(0.4f).Align(TextAnchor.MiddleLeft).ExpandChildren(width: true, height: false);
            infoCol.ExpandWidth();

            var titleRow = new XcHStack().Spacing(1.2f).Align(TextAnchor.MiddleLeft);
            titleRow.ExpandWidth();
            _songTitleText = new XcText("No beatmap selected", XcTextStyle.Title).Bold().Wrap(false);
            _songTitleText.ExpandWidth();
            _blBadge = new XcBadge("BL", XcBadgeVariant.Accent, icon: XcIconId.Star)
                .CustomColor(XcPalette.Hex("#D946EFFF"));
            _ssBadge = new XcBadge("SS", XcBadgeVariant.Warning, icon: XcIconId.Star)
                .CustomColor(XcPalette.Hex("#F5B700FF"));
            _charBadge = new XcBadge("STANDARD", XcBadgeVariant.Accent);
            titleRow.Add(_songTitleText, _blBadge, _ssBadge, _charBadge);

            _songAuthorText = new XcText("Press Select or Search to pick a song", XcTextStyle.Body)
                .Wrap(false)
                .Color(p => p.TextSecondary);
            _songAuthorText.ExpandWidth();

            var statsRow = new XcHStack()
                .Spacing(2.2f)
                .Align(TextAnchor.MiddleLeft)
                .ExpandChildren(width: false, height: false);
            statsRow.Height(4.8f);
            statsRow.ExpandWidth();

            statsRow.Add(
                BuildStatItem(XcIconId.StatDuration, "—", "Song Length", out _statLengthVal),
                BuildStatItem(XcIconId.StatBpm, "—", "Beats Per Minute (BPM)", out _statBpmVal),
                BuildStatItem(XcIconId.StatNjs, "—", "Note Jump Speed (NJS)", out _statNjsVal),
                BuildStatItem(XcIconId.StatNps, "—", "Notes Per Second (NPS)", out _statNpsVal),
                BuildStatItem(XcIconId.StatNotes, "—", "Total Notes", out _statNotesVal),
                BuildStatItem(XcIconId.StatBombs, "—", "Bombs", out _statBombsVal),
                BuildStatItem(XcIconId.StatObstacles, "—", "Obstacles / Walls", out _statWallsVal));

            infoCol.Add(titleRow, _songAuthorText, statsRow);
            songRow.Add(_coverImage, infoCol);

            _diffTabs = new XcSegmentedTabs(DifficultyLabels, 4, XcTabVariant.Underline)
                .OnSelect(idx =>
                {
                    if (_suppressCallbacks || idx < 0 || idx >= AllDifficulties.Length) return;
                    DifficultySelected?.Invoke(AllDifficulties[idx]);
                });
            _diffTabs.Height(6.0f);
            _diffTabs.ExpandWidth();

            // Requirement warning strip (Missing Noodle / Chroma / ME -> Spectate disabled!)
            _reqWarningBox = new XcCard(XcCardVariant.Danger, XcRadius.Sm).Padding(2, 1).FitVertical();
            _reqWarningBox.ExpandWidth();
            var reqRow = new XcHStack().Spacing(1.5f).Align(TextAnchor.MiddleLeft);
            reqRow.Height(4.8f);
            reqRow.ExpandWidth();
            _reqWarningLabel = new XcText(string.Empty, XcTextStyle.Caption).Bold().Wrap(false).Color(p => p.Danger);
            _reqWarningLabel.ExpandWidth();
            reqRow.Add(new XcIcon(XcIconId.Warning, 3.2f).Color(p => p.Danger), _reqWarningLabel);
            _reqWarningBox.Add(reqRow);

            // Download / Map Share progress strip
            _downloadBox = new XcCard(XcCardVariant.Elevated, XcRadius.Sm).Padding(2, 1).Spacing(0.5f).FitVertical();
            _downloadBox.ExpandWidth();
            var dlRow = new XcHStack().Spacing(2f).Align(TextAnchor.MiddleLeft);
            dlRow.ExpandWidth();
            _downloadLabel = new XcText("Downloading map...", XcTextStyle.Body).Color(p => p.TextSecondary);
            _downloadLabel.Width(28f);
            _downloadBar = new XcProgressBar(0f, XcBadgeVariant.Accent, showPercent: true);
            dlRow.Add(_downloadLabel, _downloadBar);
            _downloadBox.Add(dlRow);

            // Non-host YOUR SUGGESTION strip with [x] clear button
            _suggestionBox = new XcCard(XcCardVariant.Outlined, XcRadius.Sm).Padding(2, 1).FitVertical();
            _suggestionBox.ExpandWidth();
            var sugRow = new XcHStack().Spacing(1.5f).Align(TextAnchor.MiddleLeft);
            sugRow.Height(5.4f);
            sugRow.ExpandWidth();
            _suggestionLabel = new XcText(string.Empty, XcTextStyle.Body).Wrap(false).Color(p => p.TextSecondary);
            _suggestionLabel.ExpandWidth();
            var clearSugBtn = new XcButton(string.Empty, XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.Close)
                .OnClick(() =>
                {
                    ClearSuggestedBeatmapRequested?.Invoke();
                    ShowToast("Removed your song suggestion", XcBadgeVariant.Neutral, 1.4f);
                });
            clearSugBtn.Size(5.2f, 5.2f);
            clearSugBtn.Tooltip("Remove your suggested song");
            sugRow.Add(new XcBadge("YOUR SUGGESTION", XcBadgeVariant.Info), _suggestionLabel, clearSugBtn);
            _suggestionBox.Add(sugRow);

            card.Add(songRow, new XcDivider(), _diffTabs, _reqWarningBox, _downloadBox, _suggestionBox);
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
            _saveDefaultsBtn = new XcButton("Save as Defaults", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Check)
                .OnClick(() =>
                {
                    _session.SaveCurrentRoomAsDefaults();
                    ShowToast("Saved as your default host room settings", XcBadgeVariant.Success, 1.8f);
                });
            _saveDefaultsBtn.Width(26f);

            var backLobbyBtn = new XcButton("Back to Lobby", XcButtonVariant.Primary, XcButtonSize.Sm)
                .OnClick(() =>
                {
                    _showRoomSettings = false;
                    Refresh();
                });
            backLobbyBtn.Width(22f);
            headerActions.Add(_saveDefaultsBtn, backLobbyBtn);

            card.Header("Room Settings", XcIconId.Gear, headerActions);

            _guestBanner = new XcText("Host-only room settings (read-only as Guest)", XcTextStyle.Body)
                .Align(TextAlignmentOptions.Midline)
                .Color(p => p.Warning);
            _guestBanner.ExpandWidth();

            var scroll = new XcScrollArea(height: 39f, showBackground: false);

            _rsScoreSub = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _session.ChangeSettings(s => s.AllowScoreSubmission = v);
            });
            _rsPublic = new XcToggle(false).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _session.ChangeSettings(s => s.IsPublic = v);
            });
            _rsLayout = new XcChoice(ArenaLabels, 0).OnChange((idx, _) =>
            {
                if (_suppressCallbacks || idx < 0 || idx >= ArenaLayouts.Length) return;
                _session.SetArenaLayout(ArenaLayouts[idx]);
            });
            _rsLayout.Width(30f);

            _rsSongPick = new XcChoice(PickModeLabels, 0).OnChange((idx, _) =>
            {
                if (_suppressCallbacks || idx < 0 || idx >= PickModes.Length) return;
                _session.ChangeSettings(s => s.SongSelection = PickModes[idx]);
            });
            _rsSongPick.Width(30f);

            _rsFreeDiff = new XcToggle(false).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _session.ChangeSettings(s => s.PerPlayerDifficulty = v);
            });
            _rsFreeMods = new XcToggle(false).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _session.ChangeSettings(s => s.PerPlayerModifiers = v);
            });
            _rsCountdown = new XcSlider(0f, RoomSettings.MaxCountdownSec, RoomSettings.DefaultCountdownSec, step: 1f, integerOnly: true, v => $"{v:0} s")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _session.ChangeSettings(s => s.CountdownSec = (byte)Mathf.RoundToInt(v));
                });
            _rsSkipResults = new XcToggle(false).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _session.ChangeSettings(s => s.SkipResults = v);
            });
            _rsResultsWait = new XcSlider(RoomSettings.MinResultsTimeoutSec, RoomSettings.MaxResultsTimeoutSec, RoomSettings.DefaultResultsTimeoutSec, step: 5f, integerOnly: true, v => $"{v:0} s")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _session.ChangeSettings(s => s.ResultsTimeoutSec = (ushort)Mathf.RoundToInt(v));
                });
            _rsBlockedMods = new XcTextInput(string.Empty, "e.g. IntroSkip", "Blocked Mod IDs", 96, XcIconId.Shield)
                .WithKeyboardHost((t, v, max, cb) => ShowKeyboard(t, v, max, cb))
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _session.UpdateRules((v ?? string.Empty).Split(',').Select(s => s.Trim()).Where(s => s.Length > 0));
                });

            _rsRerollBtn = new XcButton("Generate New Code", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Copy)
                .OnClick(() =>
                {
                    _session.RerollCode();
                    ShowToast("Requested new room code", XcBadgeVariant.Info, 1.5f);
                });
            _rsRerollBtn.Width(30f);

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
                new XcSettingRow("Blocked mods", _rsBlockedMods, "Comma-separated BSIPA mod IDs"),
                new XcSettingRow("Room code", _rsRerollBtn, "Replace the current lobby code with a fresh random code"));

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

        private void SyncHeader(RoomModel room)
        {
            bool hostCustom = room.IsHost && !room.IsQuickPlay;

            if (room.IsQuickPlay)
            {
                _visibilityBadge?.Set("QUICK PLAY", XcBadgeVariant.Info);
            }
            else if (room.Settings.IsPublic)
            {
                _visibilityBadge?.Set("PUBLIC", XcBadgeVariant.Success);
            }
            else
            {
                _visibilityBadge?.Set("PRIVATE", XcBadgeVariant.Warning);
            }

            _codeBtn?.Visible(!room.IsQuickPlay);
            _codeBtn?.SetText(_codeVisible ? room.Code : "*****");

            int pingMs = room.RoundTripsMs.TryGetValue(room.LocalPlayerId, out int rtt) ? rtt : 0;
            if (_playersPingText != null)
            {
                _playersPingText.Text = pingMs > 0
                    ? $"{room.PlayerCount} / {room.Settings.MaxPlayers}  -  {pingMs} ms"
                    : $"{room.PlayerCount} / {room.Settings.MaxPlayers}";
            }

            _lockBtn?.Visible(!room.IsQuickPlay);
            _lockBtn?.SetIcon(room.Settings.IsPublic ? XcIconId.Unlock : XcIconId.Lock);
            _lockBtn?.Interactable(hostCustom);
            _lockBtn?.Tooltip(room.Settings.IsPublic
                ? "Public room (click to make Private)"
                : "Private room (click to list in Server Browser)");

            _eyeBtn?.Visible(!room.IsQuickPlay);
            _eyeBtn?.Variant(_codeVisible ? XcButtonVariant.Primary : XcButtonVariant.Secondary);

            bool voiceAvail = _voice?.IsAvailable == true;
            _micBtn?.Visible(voiceAvail);
            if (voiceAvail)
            {
                bool muted = _voice!.IsMuted;
                _micBtn?.SetIcon(muted ? XcIconId.MicOff : XcIconId.Mic);
                _micBtn?.Variant(muted ? XcButtonVariant.Danger : XcButtonVariant.Secondary);
            }

            _settingsBtn?.Variant(_showRoomSettings ? XcButtonVariant.Primary : XcButtonVariant.Secondary);
        }

        private void SyncActionBar(RoomModel room)
        {
            RoomPlayer? local = room.LocalPlayer;
            MapAvailability avail = local?.MapAvailability ?? MapAvailability.Unknown;
            bool isReady = local?.IsReady == true;
            bool violatesRules = room.ViolatesRules(room.LocalPlayerId);
            IReadOnlyList<string> missingReqs = ComputeMissingCapabilities(room);
            bool missingMods = avail == MapAvailability.MissingMods || missingReqs.Count > 0;
            bool lockedForStart = room.Phase != RoomPhase.Lobby || room.StartStage != StartStage.None;

            if (_primaryActionBtn != null)
            {
                if (room.IsHost)
                {
                    if ((room.Phase == RoomPhase.Playing || room.Phase == RoomPhase.Loading) && !_session.IsInLevel)
                    {
                        _primaryActionBtn.SetText("STOP").SetIcon(XcIconId.Close).Variant(XcButtonVariant.Danger).Interactable(true);
                    }
                    else if (room.Phase == RoomPhase.Lobby && room.StartStage != StartStage.None)
                    {
                        _primaryActionBtn.SetText("CANCEL").SetIcon(XcIconId.Close).Variant(XcButtonVariant.Secondary).Interactable(true);
                    }
                    else
                    {
                        bool canStart = room.Selection != null
                            && room.Phase == RoomPhase.Lobby
                            && room.Players.Any(p => p.MapAvailability != MapAvailability.Unavailable
                                && p.MapAvailability != MapAvailability.MissingMods
                                && !room.ViolatesRules(p.Info.PlayerId));
                        _primaryActionBtn.SetText("START").SetIcon(XcIconId.Play).Variant(XcButtonVariant.Primary).Interactable(canStart);
                    }
                }
                else
                {
                    if (room.Phase == RoomPhase.Playing && !_session.IsInLevel && _session.Round == null)
                    {
                        bool canJoin = avail == MapAvailability.Ready && !violatesRules && !missingMods;
                        _primaryActionBtn
                            .SetText(canJoin ? "JOIN" : "PLAYING")
                            .SetIcon(XcIconId.Play)
                            .Variant(canJoin ? XcButtonVariant.Primary : XcButtonVariant.Secondary)
                            .Interactable(canJoin);
                    }
                    else if (room.IsCountingDown)
                    {
                        _primaryActionBtn.SetText("STARTING").SetIcon(XcIconId.Play).Variant(XcButtonVariant.Success).Interactable(false);
                    }
                    else
                    {
                        bool canReady = !violatesRules && (!room.IsQuickPlay || (!missingMods && avail != MapAvailability.Unavailable));
                        _primaryActionBtn
                            .SetText(isReady ? "READY" : "NOT READY")
                            .SetIcon(isReady ? XcIconId.Check : XcIconId.Play)
                            .Variant(isReady ? XcButtonVariant.Success : XcButtonVariant.Secondary)
                            .Interactable(isReady || canReady);
                    }
                }
            }

            // Spectate toggle: ALWAYS blocked when missing map requirements (prevents Beat Saber crashes!)
            bool spectateAllowed = !missingMods && !room.IsCountingDown
                && (room.Phase == RoomPhase.Lobby || (room.Phase == RoomPhase.Playing && avail == MapAvailability.Ready && room.CurrentParticipants.Any(id => id != room.LocalPlayerId)));
            _spectateToggle?.SetValue(_session.WantsSpectate && !missingMods, notify: false);
            _spectateToggle?.Interactable(spectateAllowed);
            _spectateBox?.Tooltip(missingMods
                ? $"Spectate disabled: missing {string.Join(", ", missingReqs)}"
                : "Watch the round as a spectator (disabled if missing map requirements)");

            _searchBtn?.Visible(_songSearch.IsAvailable);
            _searchBtn?.Interactable(!lockedForStart);
            _selectBtn?.Interactable(!lockedForStart);
        }

        private void SyncQuickControls(RoomModel room)
        {
            bool hostCustom = room.IsHost && !room.IsQuickPlay && room.Phase == RoomPhase.Lobby;

            int arenaIdx = Array.IndexOf(ArenaLayouts, _session.Config.ArenaLayout);
            _quickLayout?.Select(arenaIdx >= 0 ? arenaIdx : 0, notify: false);
            _quickLayout?.Interactable(true);

            int pickIdx = Array.IndexOf(PickModes, room.Settings.SongSelection);
            _quickSongPick?.Select(pickIdx >= 0 ? pickIdx : 0, notify: false);
            _quickSongPick?.Interactable(hostCustom);

            _quickFreeDiff?.SetValue(room.Settings.PerPlayerDifficulty, notify: false);
            _quickFreeDiff?.Interactable(hostCustom);

            _quickFreeMods?.SetValue(room.Settings.PerPlayerModifiers, notify: false);
            _quickFreeMods?.Interactable(hostCustom);

            _quickRoomCard?.Visible(!_showRoomSettings);
        }

        private void SyncBeatmapStage(RoomModel room)
        {
            _beatmapStage?.Visible(!_showRoomSettings);

            LevelSelection? baseSel = room.Selection;
            LevelSelection? effective = room.SelectionFor(room.LocalPlayerId, baseSel) ?? baseSel;

            if (effective == null)
            {
                _loadedCoverLevelId = null;
                _loadedMetaLevelId = null;
                _coverImage?.SetSprite(null);
                if (_songTitleText != null) _songTitleText.Text = "No beatmap selected";
                if (_songAuthorText != null) _songAuthorText.Text = "Press Select or Search to pick a song";
                _blBadge?.Visible(false);
                _ssBadge?.Visible(false);
                _charBadge?.Visible(false);
                SetStats("—", "—", "—", "—", "—", "—", "—");
                _diffTabs?.Interactable(false);
                _reqWarningBox?.Visible(false);
                _downloadBox?.Visible(false);
                SyncOwnSuggestionStrip(room);
                return;
            }

            string levelId = effective.Level.LevelId;
            string characteristic = string.IsNullOrEmpty(effective.Level.Characteristic) ? "Standard" : effective.Level.Characteristic;

            // Cover & BeatSaver metadata async fetch (deduplicated per levelId)
            EnsureCoverLoaded(levelId);
            EnsureBeatSaverMetaLoaded(levelId);

            BeatSaverCoverCache.TryGetMapInfo(levelId, out BeatSaverMapInfo? bsInfo);
            BeatSaverDiffInfo? bsDiff = bsInfo?.FindDiff(characteristic, effective.Level.Difficulty);
            LevelDetails? localDetails = _levels.Get(effective.Level);

            if (_songTitleText != null)
            {
                _songTitleText.Text = string.IsNullOrEmpty(effective.SongName) ? levelId : effective.SongName;
            }

            if (_songAuthorText != null)
            {
                string author = !string.IsNullOrEmpty(localDetails?.Author) ? localDetails!.Author : effective.SongAuthor;
                string mapper = !string.IsNullOrEmpty(localDetails?.Mappers) ? localDetails!.Mappers : effective.Mapper;
                _songAuthorText.Text = string.IsNullOrEmpty(mapper)
                    ? (string.IsNullOrEmpty(author) ? "Beatmap" : author)
                    : (string.IsNullOrEmpty(author) ? mapper : $"{author} - {mapper}");
            }

            // Ranked pills (BL magenta + SS gold)
            bool hasBl = bsDiff?.BlStars != null && bsDiff.BlStars.Value > 0f;
            bool hasSs = bsDiff?.SsStars != null && bsDiff.SsStars.Value > 0f;
            _blBadge?.Visible(hasBl);
            if (hasBl && _blBadge != null)
            {
                string stars = bsDiff!.BlStars!.Value.ToString("0.00", CultureInfo.InvariantCulture);
                _blBadge.Set($"BL {stars}");
                _blBadge.Tooltip($"BeatLeader Ranked ({stars} Stars)");
            }

            _ssBadge?.Visible(hasSs);
            if (hasSs && _ssBadge != null)
            {
                string stars = bsDiff!.SsStars!.Value.ToString("0.00", CultureInfo.InvariantCulture);
                _ssBadge.Set($"SS {stars}");
                _ssBadge.Tooltip($"ScoreSaber Ranked ({stars} Stars)");
            }

            _charBadge?.Visible(true);
            _charBadge?.Set(FormatCharacteristic(characteristic));

            // 7 native-icon stats (local first, BeatSaver fallback)
            float duration = localDetails != null && localDetails.DurationSec > 0f ? localDetails.DurationSec : (bsInfo?.DurationSec ?? 0f);
            float bpm = localDetails != null && localDetails.Bpm > 0f ? localDetails.Bpm : (bsInfo?.Bpm ?? 0f);
            float njs = localDetails != null && localDetails.Njs > 0f ? localDetails.Njs : (bsDiff?.Njs ?? 0f);
            int notes = localDetails != null && localDetails.Notes > 0 ? localDetails.Notes : (bsDiff?.Notes ?? 0);
            int bombs = localDetails != null ? localDetails.Bombs : (bsDiff?.Bombs ?? 0);
            int walls = localDetails != null ? localDetails.Walls : (bsDiff?.Obstacles ?? 0);
            float nps = bsDiff != null && bsDiff.Nps > 0f
                ? bsDiff.Nps
                : (duration > 0.5f && notes > 0 ? notes / duration : 0f);

            bool hasAnyStats = localDetails != null || bsDiff != null;
            SetStats(
                duration > 0f ? FormatDuration(duration) : "—",
                bpm > 0f ? bpm.ToString("0", CultureInfo.InvariantCulture) : "—",
                njs > 0f ? njs.ToString("0.#", CultureInfo.InvariantCulture) : "—",
                nps > 0f ? nps.ToString("0.0", CultureInfo.InvariantCulture) : "—",
                hasAnyStats ? notes.ToString("N0", CultureInfo.InvariantCulture) : "—",
                hasAnyStats ? bombs.ToString("N0", CultureInfo.InvariantCulture) : "—",
                hasAnyStats ? walls.ToString("N0", CultureInfo.InvariantCulture) : "—");

            // Difficulty Bar (locked during start/countdown/round; unavailable difficulties dimmed)
            IReadOnlyList<Difficulty> availableDiffs = _levels.Difficulties(levelId, characteristic);
            if (availableDiffs.Count == 0 && bsInfo != null)
            {
                availableDiffs = bsInfo.DifficultiesFor(characteristic);
            }

            bool canChangeDiff = room.Phase == RoomPhase.Lobby
                && room.StartStage == StartStage.None
                && (room.CanPick || room.Settings.PerPlayerDifficulty);
            if (_diffTabs != null)
            {
                int diffIdx = Array.IndexOf(AllDifficulties, effective.Level.Difficulty);
                _diffTabs.Select(diffIdx >= 0 ? diffIdx : 4, notify: false);
                _diffTabs.Interactable(canChangeDiff);
                for (int i = 0; i < AllDifficulties.Length; i++)
                {
                    bool exists = availableDiffs.Count == 0 || availableDiffs.Contains(AllDifficulties[i]);
                    _diffTabs.SetItemInteractable(i, exists);
                }
            }

            // Missing requirements warning strip
            IReadOnlyList<string> missingReqs = ComputeMissingCapabilities(room);
            bool showReqWarn = missingReqs.Count > 0 || room.LocalPlayer?.MapAvailability == MapAvailability.MissingMods;
            _reqWarningBox?.Visible(showReqWarn);
            if (showReqWarn && _reqWarningLabel != null)
            {
                _reqWarningLabel.Text = missingReqs.Count > 0
                    ? $"Missing: {string.Join(", ", missingReqs)} - Spectate disabled"
                    : "Missing required mods for this beatmap - Spectate disabled";
            }

            // Download / Map-Share progress strip
            bool downloading = room.LocalPlayer?.MapAvailability == MapAvailability.Downloading;
            _downloadBox?.Visible(downloading);
            if (downloading)
            {
                int pct = room.DownloadPercent.TryGetValue(room.LocalPlayerId, out int p) ? p : 0;
                _downloadBar?.SetProgress(pct / 100f);
                if (_downloadLabel != null)
                {
                    _downloadLabel.Text = "Downloading map...";
                }
            }

            SyncOwnSuggestionStrip(room);
        }

        private void SyncOwnSuggestionStrip(RoomModel room)
        {
            // Non-host suggestion strip ONLY shown when the non-host actually suggested their own map!
            bool hasOwnSuggestion = !room.IsHost
                && room.Suggestions.TryGetValue(room.LocalPlayerId, out Suggestion? own)
                && own.Level != null;
            _suggestionBox?.Visible(hasOwnSuggestion);
            if (hasOwnSuggestion && _suggestionLabel != null && room.Suggestions.TryGetValue(room.LocalPlayerId, out Suggestion? s) && s.Level != null)
            {
                _suggestionLabel.Text = $"{s.Level.SongName} ({FormatDifficultyShort(s.Level.Level.Difficulty)})";
            }
        }

        private void SyncRoomSettingsStage(RoomModel room)
        {
            _roomSettingsStage?.Visible(_showRoomSettings);

            bool hostCustom = room.IsHost && !room.IsQuickPlay;
            bool editable = hostCustom && room.Phase == RoomPhase.Lobby;

            _saveDefaultsBtn?.Visible(hostCustom);
            _saveDefaultsBtn?.Interactable(editable);

            if (_guestBanner != null)
            {
                _guestBanner.Visible(!hostCustom);
                _guestBanner.Text = room.IsQuickPlay
                    ? "Quick Play room settings are server-managed"
                    : "Host-only room settings (read-only as Guest)";
            }

            _rsScoreSub?.SetValue(room.Settings.AllowScoreSubmission, notify: false);
            _rsScoreSub?.Interactable(editable);

            _rsPublic?.SetValue(room.Settings.IsPublic, notify: false);
            _rsPublic?.Interactable(editable);

            int arenaIdx = Array.IndexOf(ArenaLayouts, _session.Config.ArenaLayout);
            _rsLayout?.Select(arenaIdx >= 0 ? arenaIdx : 0, notify: false);
            _rsLayout?.Interactable(true);

            int pickIdx = Array.IndexOf(PickModes, room.Settings.SongSelection);
            _rsSongPick?.Select(pickIdx >= 0 ? pickIdx : 0, notify: false);
            _rsSongPick?.Interactable(editable);

            _rsFreeDiff?.SetValue(room.Settings.PerPlayerDifficulty, notify: false);
            _rsFreeDiff?.Interactable(editable);

            _rsFreeMods?.SetValue(room.Settings.PerPlayerModifiers, notify: false);
            _rsFreeMods?.Interactable(editable);

            _rsCountdown?.SetValue(room.Settings.CountdownSec, notify: false);
            _rsCountdown?.Interactable(editable);

            _rsSkipResults?.SetValue(room.Settings.SkipResults, notify: false);
            _rsSkipResults?.Interactable(editable);

            _rsResultsWait?.SetValue(room.Settings.ResultsTimeoutSec, notify: false);
            _rsResultsWait?.Interactable(editable);

            _rsBlockedMods?.SetValue(string.Join(", ", room.ForbiddenModIds), notify: false);
            _rsBlockedMods?.Interactable(editable);

            _rsRerollBtn?.Interactable(editable);
        }

        private void SyncBottomBar(RoomModel room)
        {
            if (_roleBadge != null)
            {
                if (room.IsQuickPlay)
                {
                    _roleBadge.Set("QUICK PLAY", XcBadgeVariant.Info);
                }
                else if (room.IsHost)
                {
                    _roleBadge.Set("HOST", XcBadgeVariant.Warning);
                }
                else
                {
                    _roleBadge.Set("GUEST", XcBadgeVariant.Neutral);
                }
            }

            if (_statusText == null)
            {
                return;
            }

            (string msg, Func<XcPalette, Color> color) = ComputeStatusMessage(room);
            _statusText.Text = msg;
            _statusText.Color(color);
        }

        private (string Text, Func<XcPalette, Color> Color) ComputeStatusMessage(RoomModel room)
        {
            long secondsLeft = Math.Max(0, (room.CountdownEndServerMs - _session.ServerTimeMs + 999) / 1000);
            if (room.StartStage == StartStage.WaitingForMaps)
            {
                return ($"Waiting for downloads ({secondsLeft} s)...", p => p.Warning);
            }

            if (room.StartStage == StartStage.Countdown)
            {
                return ($"Starting round in {secondsLeft} s...", p => p.Warning);
            }

            if (room.Phase == RoomPhase.Playing && !_session.IsInLevel)
            {
                return ("Round in progress - join, spectate, or listen in lobby", p => p.Info);
            }

            if (room.Phase == RoomPhase.Loading && !_session.IsInLevel)
            {
                return ("Players loading level...", p => p.Warning);
            }

            if (room.ViolatesRules(room.LocalPlayerId))
            {
                return ("Disable blocked mod(s) to participate", p => p.Danger);
            }

            if (room.LocalPlayer?.MapAvailability == MapAvailability.MissingMods)
            {
                return ("Missing required mods - lobby music plays during round", p => p.Danger);
            }

            if (room.LocalPlayer?.MapAvailability == MapAvailability.Unavailable)
            {
                return ("Map unavailable locally or on BeatSaver", p => p.Warning);
            }

            if (room.IsQuickPlay)
            {
                return ("Suggest a song and press Ready", p => p.TextSecondary);
            }

            if (room.PickerPlayerId == room.LocalPlayerId && !room.IsHost)
            {
                return ("Your turn: pick the next song!", p => p.Info);
            }

            if (room.PickerPlayerId != room.HostPlayerId && room.PickerPlayerId != 0)
            {
                return ($"{room.NameOf(room.PickerPlayerId)} picks the next song", p => p.TextSecondary);
            }

            if (room.Settings.SongSelection == SongPickMode.Vote)
            {
                return ("Vote mode: suggest a song to vote", p => p.TextSecondary);
            }

            if (room.Selection == null)
            {
                return (room.CanPick ? "Pick a beatmap to begin" : "Waiting for host to select a song...", p => p.TextSecondary);
            }

            int readyCount = room.Players.Count(p => p.IsReady || p.Info.PlayerId == room.HostPlayerId);
            return readyCount == room.PlayerCount
                ? ("All players ready", p => p.Success)
                : ($"{readyCount} / {room.PlayerCount} players ready", p => p.TextSecondary);
        }

        private IReadOnlyList<string> ComputeMissingCapabilities(RoomModel room)
        {
            LevelSelection? sel = room.SelectionFor(room.LocalPlayerId, room.Selection) ?? room.Selection;
            if (sel == null)
            {
                return Array.Empty<string>();
            }

            IReadOnlyList<string> required = sel.RequiredCapabilities.Count > 0
                ? sel.RequiredCapabilities
                : _levels.RequiredCapabilities(sel.Level);
            return _levels.MissingCapabilities(required);
        }

        private void EnsureCoverLoaded(string levelId)
        {
            if (string.Equals(_loadedCoverLevelId, levelId, StringComparison.Ordinal))
            {
                return;
            }

            _loadedCoverLevelId = levelId;
            _coverImage?.SetSprite(null);
            int requestId = ++_coverRequestId;
            _ = LoadCoverAsync(levelId, requestId);
        }

        private async Task LoadCoverAsync(string levelId, int requestId)
        {
            try
            {
                Sprite? sprite = await _levels.GetCoverAsync(levelId);
                if (this == null || requestId != _coverRequestId || !string.Equals(_loadedCoverLevelId, levelId, StringComparison.Ordinal))
                {
                    return;
                }

                _coverImage?.SetSprite(sprite);
            }
            catch (Exception ex)
            {
                _log.Debug($"Lobby cover load failed for {levelId}: {ex.Message}");
            }
        }

        private void EnsureBeatSaverMetaLoaded(string levelId)
        {
            if (string.Equals(_loadedMetaLevelId, levelId, StringComparison.Ordinal))
            {
                return;
            }

            _loadedMetaLevelId = levelId;
            if (!levelId.StartsWith(LevelRef.CustomLevelPrefix, StringComparison.Ordinal))
            {
                return;
            }

            if (BeatSaverCoverCache.TryGetMapInfo(levelId, out _))
            {
                return;
            }

            int requestId = ++_metaRequestId;
            _ = LoadBeatSaverMetaAsync(levelId, requestId);
        }

        private async Task LoadBeatSaverMetaAsync(string levelId, int requestId)
        {
            try
            {
                BeatSaverMapInfo? info = await BeatSaverCoverCache.GetMapInfoAsync(levelId, fetchCover: false);
                if (this == null || requestId != _metaRequestId || info == null)
                {
                    return;
                }

                if (_built && _session.Room != null)
                {
                    Refresh();
                }
            }
            catch (Exception ex)
            {
                _log.Debug($"BeatSaver metadata load failed for {levelId}: {ex.Message}");
            }
        }

        private void SetStats(string len, string bpm, string njs, string nps, string notes, string bombs, string walls)
        {
            if (_statLengthVal != null) _statLengthVal.Text = len;
            if (_statBpmVal != null) _statBpmVal.Text = bpm;
            if (_statNjsVal != null) _statNjsVal.Text = njs;
            if (_statNpsVal != null) _statNpsVal.Text = nps;
            if (_statNotesVal != null) _statNotesVal.Text = notes;
            if (_statBombsVal != null) _statBombsVal.Text = bombs;
            if (_statWallsVal != null) _statWallsVal.Text = walls;
        }

        private void OnCopyCodeClicked()
        {
            RoomModel? room = _session.Room;
            if (room == null || room.IsQuickPlay)
            {
                return;
            }

            GUIUtility.systemCopyBuffer = room.Code;
            ShowToast(_codeVisible ? $"Room code {room.Code} copied" : "Hidden room code copied", XcBadgeVariant.Info, 1.5f);
        }

        private void OnTogglePublicClicked()
        {
            RoomModel? room = _session.Room;
            if (room == null || !room.IsHost || room.IsQuickPlay)
            {
                ShowToast("Host only", XcBadgeVariant.Warning, 1.3f);
                return;
            }

            bool next = !room.Settings.IsPublic;
            _session.ChangeSettings(s => s.IsPublic = next);
            ShowToast(next ? "Room is now Public" : "Room is now Private", XcBadgeVariant.Info, 1.5f);
        }

        private void OnToggleCodeVisibilityClicked()
        {
            _codeVisible = !_codeVisible;
            Refresh();
            CodeVisibilityChanged?.Invoke();
        }

        private void OnToggleVoiceMuteClicked()
        {
            if (_voice == null || !_voice.IsAvailable)
            {
                return;
            }

            _voice.ToggleMute();
            ShowToast(_voice.IsMuted ? "Microphone muted" : "Microphone active",
                _voice.IsMuted ? XcBadgeVariant.Warning : XcBadgeVariant.Success, 1.4f);
            if (_session.Room != null)
            {
                SyncHeader(_session.Room);
            }
        }

        private void OnPrimaryActionClicked()
        {
            RoomModel? room = _session.Room;
            if (room == null)
            {
                return;
            }

            if (room.IsHost)
            {
                if ((room.Phase == RoomPhase.Playing || room.Phase == RoomPhase.Loading) && !_session.IsInLevel)
                {
                    _session.StopRound();
                }
                else if (room.Phase == RoomPhase.Lobby && room.StartStage != StartStage.None)
                {
                    _session.CancelStart();
                }
                else if (room.Phase == RoomPhase.Lobby && room.Selection != null)
                {
                    _session.StartRound(force: true);
                }
            }
            else
            {
                if (room.Phase == RoomPhase.Playing && !_session.IsInLevel && _session.Round == null)
                {
                    _session.JoinRound();
                }
                else if (room.Phase == RoomPhase.Lobby && !room.IsCountingDown)
                {
                    bool nextReady = room.LocalPlayer?.IsReady != true;
                    if (nextReady && _session.WantsSpectate)
                    {
                        _session.SetWantsSpectate(false);
                    }

                    _session.SetReady(nextReady);
                }
            }
        }

        private static string FormatDuration(float seconds)
        {
            int total = Mathf.Max(0, Mathf.RoundToInt(seconds));
            return $"{total / 60}:{total % 60:00}";
        }

        private static string FormatCharacteristic(string characteristic) => characteristic switch
        {
            "Standard" => "STANDARD",
            "OneSaber" => "ONE SABER",
            "NoArrows" => "NO ARROWS",
            "360Degree" => "360°",
            "90Degree" => "90°",
            "Lawless" => "LAWLESS",
            "Lightshow" => "LIGHTSHOW",
            _ => characteristic.ToUpperInvariant(),
        };

        private static string FormatDifficultyShort(Difficulty difficulty) => difficulty switch
        {
            Difficulty.Easy => "Easy",
            Difficulty.Normal => "Normal",
            Difficulty.Hard => "Hard",
            Difficulty.Expert => "Expert",
            Difficulty.ExpertPlus => "Expert+",
            _ => difficulty.ToString(),
        };
    }
}
