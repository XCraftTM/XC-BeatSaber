#nullable enable
using System;
using System.Linq;
using System.Globalization;
using HMUI;
using IPA.Utilities;
using SiraUtil.Logging;
using UnityEngine;
using UnityEngine.UI;
using XC.Core.Api;
using XC.Multiplayer.Session;
using XC.Multiplayer.UI;
using XC.Protocol.Models;
using XC.Protocol.Packets.Gameplay;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8.Ui
{
    /// <summary>
    /// XC menu page "Multiplayer", built from the game's own multiplayer screens:
    /// mode selection → code entry → lobby (LobbySetupViewController in the middle,
    /// player settings left with the game's "Multiplayer" tab first, player list right,
    /// room icons next to the title) → results.
    /// </summary>
    /// <remarks>
    /// Imitates the screen layout of the vanilla GameServerLobbyFlowCoordinator, which
    /// itself cannot be reused (it needs the vanilla session). Verified: 1.40.8.
    /// </remarks>
    internal sealed class XcLobbyFlowCoordinator : XcPageFlowCoordinator
    {
        private const string PageTitle = "<color=#00E5FF>XC</color> Multiplayer";

        private MultiplayerSession _session = null!;
        private VanillaViews _views = null!;
        private LobbyPresenter _presenter = null!;
        private VanillaUiGuard _guard = null!;
        private LobbyControlsPanel _controls = null!;
        private RoomOptionsTab _tab = null!;
        private TitleIcons _titleIcons = null!;
        private RightScreenSwitcher _switcher = null!;
        private LobbyViewState _view = null!;
        private StatusViewController _status = null!;
        private MultiplayerSettingsViewController _settings = null!;
        private XcLevelSelectionFlowCoordinator _levelSelection = null!;
        private Multiplayer.Game.V1_40_8.LevelCatalog _catalog = null!;
        private Game.Abstractions.ISongBrowserMod _songSearch = null!;
        private SongCard _songCard = null!;
        private DifficultyPicker _difficulties = null!;
        private SiraLog _log = null!;

        private MultiplayerModeSelectionViewController _modeSelection = null!;
        private ServerCodeEntryViewController _codeEntry = null!;
        private LobbySetupViewController _lobbySetup = null!;
        private GameplaySetupViewController _gameplaySetup = null!;
        private ServerPlayerListViewController _playerList = null!;
        private SelectModifiersViewController _modifiers = null!;
        private MultiplayerResultsViewController _results = null!;
        private JoinQuickPlayViewController _quickPlay = null!;
        private PlatformLeaderboardViewController _leaderboard = null!;
        private ServerBrowserPresenter? _browser;
        private SimpleDialogPromptViewController _dialog = null!;
        private MultiplayerSettingsPanelController _multiplayerTab = null!;
        private TMPro.TextMeshProUGUI _titleText = null!;

        private ResultsPacket? _pendingResults;
        private SessionStatus _lastStatus;

        [Inject]
        public void Construct(MultiplayerSession session, VanillaViews views, LobbyPresenter presenter, VanillaUiGuard guard,
            LobbyControlsPanel controls, RoomOptionsTab tab, TitleIcons titleIcons, RightScreenSwitcher switcher, LobbyViewState view,
            StatusViewController status, MultiplayerSettingsViewController settings, XcLevelSelectionFlowCoordinator levelSelection,
            Multiplayer.Game.V1_40_8.LevelCatalog catalog, Game.Abstractions.ISongBrowserMod songSearch, SongCard songCard, DifficultyPicker difficulties, SiraLog log)
        {
            _session = session;
            _views = views;
            _presenter = presenter;
            _guard = guard;
            _controls = controls;
            _tab = tab;
            _titleIcons = titleIcons;
            _switcher = switcher;
            _view = view;
            _status = status;
            _settings = settings;
            _levelSelection = levelSelection;
            _catalog = catalog;
            _songSearch = songSearch;
            _songCard = songCard;
            _difficulties = difficulties;
            _log = log;
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            if (firstActivation)
            {
                ResolveVanillaViews();
                SetTitle(PageTitle);
                showBackButton = true;
                ViewController root = RootForStatus();
                ProvideInitialViewControllers(root, root == _modeSelection ? _settings : null);
            }

            if (addedToHierarchy)
            {
                Subscribe(true);
                SetVanillaOnlyButtonsVisible(false);
                _lastStatus = _session.Status;
                if (!firstActivation)
                {
                    SyncScreens();
                }
            }
        }

        protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling)
        {
            if (removedFromHierarchy)
            {
                Subscribe(false);
                SetVanillaOnlyButtonsVisible(true);
                UseMultiplayerTab(false);
                _titleIcons.SetVisible(false);
                _switcher.SetVisible(false);
                LiftLeaderboard(false);
                _guard.XcLobbyActive = false;
            }
        }

        protected override void TopViewControllerWillChange(ViewController oldViewController, ViewController newViewController, ViewController.AnimationType animationType)
        {
            if (newViewController == _lobbySetup)
            {
                // Same arrangement as the vanilla lobby: settings left, players right. The
                // game's own "Multiplayer" tab comes first and is selected (the tab bar
                // selects its first tab whenever it is rebuilt). Environments stay available:
                // every player starts a solo level, which uses his environment override.
                _guard.XcLobbyActive = true;
                _gameplaySetup.Setup(false, true, true, true, PlayerSettingsPanelController.PlayerSettingsPanelLayout.Multiplayer);
                UseMultiplayerTab(true);
                SetLeftScreenViewController(_gameplaySetup, animationType);
                _view.ShowPlayers();
                SetRightScreenViewController(_playerList, animationType);
                SetBottomScreenViewController(null, animationType);
                _controls.SetVisible(true);
                _presenter.Invalidate();
                RefreshLobby();
                SetTitle(LobbyTitle(), animationType);
                _shownLobbyTitle = LobbyTitle();
                UpdateTitleIcons(newViewController);
            }
            else if (newViewController == _modeSelection)
            {
                // XC settings on the left of the mode selection (empty in vanilla).
                SetLeftScreenViewController(_settings, animationType);
                SetRightScreenViewController(null, animationType);
                SetBottomScreenViewController(null, animationType);
                _controls.SetVisible(false);
                _guard.XcLobbyActive = false;
                SetTitle(TitleFor(newViewController), animationType);
                UpdateTitleIcons(newViewController);
            }
            else
            {
                SetLeftScreenViewController(null, animationType);
                SetRightScreenViewController(null, animationType);
                SetBottomScreenViewController(null, animationType);
                _controls.SetVisible(false);
                _guard.XcLobbyActive = false;
                SetTitle(TitleFor(newViewController), animationType);
                UpdateTitleIcons(newViewController);
            }
        }

        /// <summary>Screen changes are skipped during animations, so check again afterwards.</summary>
        protected override void TransitionDidFinish()
        {
            base.TransitionDidFinish();
            if (isActivated)
            {
                SyncScreens();
                UpdateTitleIcons(topViewController);
            }
        }

        /// <summary>
        /// The game's "Multiplayer" tab shows the vanilla server code and spectate toggle; in the
        /// XC lobby it shows our room options instead. Restored for the rest of the game.
        /// </summary>
        private void UseMultiplayerTab(bool xcContent)
        {
            _multiplayerTab.HideConnectionSettings(xcContent);
            _multiplayerTab.HideSpectateSettings(xcContent);
            _tab.SetVisible(xcContent);
            if (xcContent)
            {
                _tab.Refresh();
            }
        }

        /// <summary>
        /// Room icons next to the title: in the lobby and in the song browser opened from it.
        /// The title view is shared with the whole game, so they are hidden everywhere else.
        /// </summary>
        private void UpdateTitleIcons(ViewController top)
        {
            // While a child flow is shown, HMUI deactivates this one: the song browser counts on its own.
            bool inSongBrowser = childFlowCoordinator == _levelSelection && _levelSelection.isActivated;
            bool inLobby = isActivated && top == _lobbySetup && childFlowCoordinator == null;
            bool visible = _session.Room != null && (inLobby || inSongBrowser);
            _titleIcons.SetVisible(visible);
            _switcher.SetVisible(inLobby && _session.Room?.Selection != null);
            if (!visible)
            {
                return;
            }

            _titleIcons.Refresh();
            _titleIcons.PlaceRightOf(TitleRightEdgeWithCode());
        }

        /// <summary>
        /// Where the title text ends while the code is shown. The icons always sit there, so they
        /// do not jump when the code is shown or hidden (the title is centred and grows both ways).
        /// </summary>
        private Vector3 TitleRightEdgeWithCode()
        {
            _titleText.ForceMeshUpdate();
            Bounds bounds = _titleText.textBounds;
            float right = bounds.max.x;
            int horizontal = (int)_titleText.alignment & HorizontalAlignmentMask;
            if (horizontal != (int)TMPro.HorizontalAlignmentOptions.Right)
            {
                float widthWithCode = _titleText.GetPreferredValues(LobbyTitle(withCode: true)).x;
                float left = horizontal == (int)TMPro.HorizontalAlignmentOptions.Left ? bounds.min.x : bounds.center.x - widthWithCode / 2f;
                right = Math.Max(right, left + widthWithCode);
            }

            return _titleText.rectTransform.TransformPoint(new Vector3(right, bounds.center.y, 0f));
        }

        /// <summary>TextAlignmentOptions keeps the horizontal part in the low byte.</summary>
        private const int HorizontalAlignmentMask = 0xFF;

        /// <summary>
        /// The room options tab scrolls like the "Player Options" tab next to it. BSML's scroll view
        /// copies the EULA's settings, which moved a whole page per joystick push (straight to the end).
        /// </summary>
        private void MatchPlayerOptionsScrolling()
        {
            ScrollView? ours = _tab.Root != null ? _tab.Root.GetComponentInChildren<ScrollView>(true) : null;
            ScrollView? template = FieldAccessor<GameplaySetupViewController, PlayerSettingsPanelController>.Get(_gameplaySetup, "_playerSettingsPanelController").GetComponent<ScrollView>();
            if (ours == null || template == null)
            {
                _log.Warn("Room options scrolling left as it is: scroll view not found.");
                return;
            }

            ours._scrollType = template._scrollType;
            ours._fixedCellSize = template._fixedCellSize;
            ours._scrollItemRelativeThresholdPosition = template._scrollItemRelativeThresholdPosition;
            ours._pageStepNormalizedSize = template._pageStepNormalizedSize;
            foreach (string field in new[] { "_smooth", "_joystickScrollSpeed", "_joystickQuickSnapMaxTime" })
            {
                FieldAccessor<ScrollView, float>.Set(ours, field, FieldAccessor<ScrollView, float>.Get(template, field));
            }

            _log.Info($"Room options scroll like Player Options: {template._scrollType}, joystick {FieldAccessor<ScrollView, float>.Get(template, "_joystickScrollSpeed")}, cell {template._fixedCellSize}.");
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            if (topViewController == _lobbySetup && _session.Room?.IsCountingDown == true)
            {
                return;   // the match starts in a few seconds; leaving is blocked like in vanilla
            }

            if (topViewController == _modifiers)
            {
                CommitModifiers();
            }
            else if (topViewController == _codeEntry || topViewController == _results || topViewController == _dialog
                || topViewController == _quickPlay || (_browser != null && topViewController == _browser.View))
            {
                DismissViewController(topViewController);
            }
            else if (topViewController == _lobbySetup)
            {
                AskToLeave();
            }
            else if (topViewController == _status)
            {
                _session.Leave();
            }
            else
            {
                Close();
            }
        }

        private void ResolveVanillaViews()
        {
            _modeSelection = _views.Get<MultiplayerModeSelectionViewController>();
            _codeEntry = _views.Get<ServerCodeEntryViewController>();
            _lobbySetup = _views.Get<LobbySetupViewController>();
            _gameplaySetup = _views.Get<GameplaySetupViewController>();
            _playerList = _views.Get<ServerPlayerListViewController>();
            _modifiers = _views.Get<SelectModifiersViewController>();
            _results = _views.Get<MultiplayerResultsViewController>();
            _dialog = _views.Get<SimpleDialogPromptViewController>();
            _quickPlay = _views.Get<JoinQuickPlayViewController>();
            _leaderboard = _views.Get<PlatformLeaderboardViewController>();
            _browser = ServerBrowserPresenter.TryCreate(_views, _session, _log);
            _multiplayerTab = FieldAccessor<GameplaySetupViewController, MultiplayerSettingsPanelController>.Get(_gameplaySetup, "_multiplayerSettingsPanelController");
            _tab.AttachTo((RectTransform)_multiplayerTab.transform);
            MatchPlayerOptionsScrolling();
            FlowCoordinator self = this;
            ScreenSystem screens = FieldAccessor<FlowCoordinator, ScreenSystem>.Get(self, "_screenSystem");
            _switcher.AttachTo((RectTransform)screens.rightScreen.transform);
            TitleViewController title = screens.titleViewController;
            _titleText = FieldAccessor<TitleViewController, TMPro.TextMeshProUGUI>.Get(title, "_text");
            _titleIcons.AttachTo(title.rectTransform);
            _controls.AttachTo(_lobbySetup.rectTransform, FieldAccessor<LobbySetupViewController, Button>.Get(_lobbySetup, "_startGameReadyButton").GetComponent<UnityEngine.RectTransform>());
            _controls.SetVisible(false);
            _songCard.AttachTo(_lobbySetup.rectTransform);
            _difficulties.Attach(_lobbySetup.rectTransform,
                (UnityEngine.RectTransform)FieldAccessor<LobbySetupViewController, EditableModifiersSelectionView>.Get(_lobbySetup, "_modifiersSelectionView").transform,
                FieldAccessor<LobbySetupViewController, Button>.Get(_lobbySetup, "_startGameReadyButton").GetComponent<UnityEngine.RectTransform>());
        }

        private void Subscribe(bool on)
        {
            if (on)
            {
                _session.Changed += SyncScreens;
                _session.ResultsReceived += OnResults;
                _session.LevelEnded += ShowPendingResults;
                _modeSelection.didFinishEvent += OnModeSelected;
                _codeEntry.didFinishEvent += OnCodeEntered;
                _lobbySetup.selectBeatmapEvent += OpenLevelSelection;
                _lobbySetup.selectModifiersEvent += OpenModifiers;
                _lobbySetup.startGameOrReadyEvent += OnStartOrReady;
                _lobbySetup.cancelGameOrUnreadyEvent += OnUnready;
                _results.backToLobbyPressedEvent += OnResultsBackToLobby;
                _results.backToMenuPressedEvent += OnResultsBackToMenu;
                _levelSelection.LevelChosen += OnLevelChosen;
                _levelSelection.Cancelled += CloseLevelSelection;
                _view.CodeVisibilityChanged += OnCodeVisibilityChanged;
                _view.RightScreenChanged += OnRightScreenChanged;
                _songSearch.LevelChosen += OnSongSearchChosen;
                _quickPlay.didFinishEvent += OnQuickPlayFinished;
                if (_browser != null)
                {
                    _browser.Finished += OnBrowserFinished;
                }
                PlayerTable().kickPlayerEvent += OnKick;
                PlayerTable().selectSuggestedLevelEvent += UseSuggestedLevel;
                PlayerTable().selectSuggestedGameplayModifiersEvent += UseSuggestedModifiers;
            }
            else
            {
                _session.Changed -= SyncScreens;
                _session.ResultsReceived -= OnResults;
                _session.LevelEnded -= ShowPendingResults;
                _modeSelection.didFinishEvent -= OnModeSelected;
                _codeEntry.didFinishEvent -= OnCodeEntered;
                _lobbySetup.selectBeatmapEvent -= OpenLevelSelection;
                _lobbySetup.selectModifiersEvent -= OpenModifiers;
                _lobbySetup.startGameOrReadyEvent -= OnStartOrReady;
                _lobbySetup.cancelGameOrUnreadyEvent -= OnUnready;
                _results.backToLobbyPressedEvent -= OnResultsBackToLobby;
                _results.backToMenuPressedEvent -= OnResultsBackToMenu;
                _levelSelection.LevelChosen -= OnLevelChosen;
                _levelSelection.Cancelled -= CloseLevelSelection;
                _view.CodeVisibilityChanged -= OnCodeVisibilityChanged;
                _view.RightScreenChanged -= OnRightScreenChanged;
                _songSearch.LevelChosen -= OnSongSearchChosen;
                _quickPlay.didFinishEvent -= OnQuickPlayFinished;
                if (_browser != null)
                {
                    _browser.Finished -= OnBrowserFinished;
                }
                PlayerTable().kickPlayerEvent -= OnKick;
                PlayerTable().selectSuggestedLevelEvent -= UseSuggestedLevel;
                PlayerTable().selectSuggestedGameplayModifiersEvent -= UseSuggestedModifiers;
            }
        }

        /// <summary>Puts the root screen (mode selection / status / lobby) in line with the session.</summary>
        private void SyncScreens()
        {
            SessionStatus previous = _lastStatus;
            _lastStatus = _session.Status;
            if (previous != SessionStatus.InRoom && _session.Status == SessionStatus.InRoom)
            {
                _view.HideCode();   // every room starts with its code hidden (streams)
            }

            ApplyHostModifiersWithoutSong();

            ViewController wanted = RootForStatus();
            if (wanted == _status)
            {
                ShowStatus(previous);
            }

            bool rootIsShown = topViewController == _modeSelection || topViewController == _status || topViewController == _lobbySetup;
            if (rootIsShown && topViewController != wanted && !isInTransition)
            {
                ReplaceTopViewController(wanted, null, ViewController.AnimationType.In, ViewController.AnimationDirection.Vertical);
            }

            if (topViewController == _lobbySetup)
            {
                RefreshLobby();
                ShowPendingResults();
            }
            else if (childFlowCoordinator == _levelSelection)
            {
                UpdateLobbyTitle();   // the song browser shows the lobby title and icons
            }
        }

        private ViewController RootForStatus()
        {
            if (_session.Status == SessionStatus.InRoom)
            {
                return _lobbySetup;
            }

            bool hasError = !string.IsNullOrEmpty(_session.LastError) && _lastStatus != SessionStatus.Offline;
            return _session.Status == SessionStatus.Connecting || hasError || _status.isActivated ? _status : _modeSelection;
        }

        private void ShowStatus(SessionStatus previous)
        {
            if (_session.Status == SessionStatus.Connecting)
            {
                _status.Show("Connecting", $"Connecting to {_session.Config.ServerUrl} …", true, "Cancel", () => _session.Leave());
                return;
            }

            _status.Show("Disconnected", _session.LastError ?? "The connection ended.", false, "Back", BackToModeSelection);
        }

        private void BackToModeSelection()
        {
            if (topViewController == _status && !isInTransition)
            {
                ReplaceTopViewController(_modeSelection, null, ViewController.AnimationType.Out, ViewController.AnimationDirection.Vertical);
            }
        }

        private void RefreshLobby()
        {
            if (_session.Room != null)
            {
                _presenter.Refresh(_session.Room);
            }

            _controls.Refresh();
            _tab.Refresh();
            _difficulties.Refresh();
            _songCard.Show(_session.Room?.Selection, topViewController == _lobbySetup);
            UpdateLobbyTitle();
            if (_view.ShowsLeaderboard)
            {
                ShowRightScreen();   // follows level changes
            }
        }

        private void OnCodeVisibilityChanged()
        {
            _tab.Refresh();
            UpdateLobbyTitle();
        }

        private void OnRightScreenChanged() => ShowRightScreen();

        /// <summary>Right screen: the player list, or the leaderboard of the selected level.</summary>
        private void ShowRightScreen()
        {
            LevelSelection? selection = _session.Room?.Selection;
            if (topViewController != _lobbySetup || isInTransition)
            {
                return;
            }

            if (_view.ShowsLeaderboard && selection != null && _presenter.ToBeatmapKey(selection.Level) is BeatmapKey key)
            {
                // SetData loads scores from the leaderboard services, so only when the level changed.
                string shown = $"{selection.Level.LevelId}|{selection.Level.Characteristic}|{selection.Level.Difficulty}";
                if (shown != _leaderboardLevel || rightScreenViewController != _leaderboard)
                {
                    _leaderboardLevel = shown;
                    _leaderboard.SetData(key);
                    SetRightScreenViewController(_leaderboard, ViewController.AnimationType.None);
                    LiftLeaderboard(true);
                    _log.Info($"Leaderboard shown for {selection.SongName}.");
                }
            }
            else if (rightScreenViewController != _playerList)
            {
                _leaderboardLevel = string.Empty;
                LiftLeaderboard(false);
                SetRightScreenViewController(_playerList, ViewController.AnimationType.None);
                _presenter.Invalidate();
                RefreshLobby();
            }
        }

        private Vector2? _leaderboardHomePosition;

        /// <summary>
        /// The Lobby/Global tabs sit at the bottom of the right screen, where leaderboards like
        /// BeatLeader show their stats row; in the XC lobby the leaderboard moves up by their height.
        /// The game's song browser uses the same view, so the old position comes back afterwards.
        /// </summary>
        private void LiftLeaderboard(bool lift)
        {
            RectTransform rect = _leaderboard.rectTransform;
            if (lift && _leaderboardHomePosition == null)
            {
                _leaderboardHomePosition = rect.anchoredPosition;
                rect.anchoredPosition += new Vector2(0f, RightScreenSwitcher.ReservedHeightUnits);
            }
            else if (!lift && _leaderboardHomePosition is Vector2 home)
            {
                rect.anchoredPosition = home;
                _leaderboardHomePosition = null;
            }
        }

        private string _leaderboardLevel = string.Empty;

        private string LobbyTitle(bool withCode = false)
        {
            RoomModel? room = _session.Room;
            if (room == null)
            {
                return PageTitle;
            }

            // Status lives in the title bar; the code only while the player chose to show it.
            string code = !room.IsQuickPlay && (withCode || _view.CodeVisible) ? $" · {room.Code}" : string.Empty;
            return $"{PageTitle}{code} · {_controls.RoomStatus}";
        }

        private string _shownLobbyTitle = string.Empty;

        /// <summary>
        /// The code is only in the title while the player chose to show it (streamers). The song
        /// browser opened from the lobby keeps the lobby title, like MP+.
        /// </summary>
        private void UpdateLobbyTitle()
        {
            string title = LobbyTitle();
            if (childFlowCoordinator == _levelSelection && _levelSelection.isActivated)
            {
                _levelSelection.ShowTitle(title);
            }
            else if (topViewController == _lobbySetup && childFlowCoordinator == null && title != _shownLobbyTitle)
            {
                _shownLobbyTitle = title;
                SetTitle(title, ViewController.AnimationType.None);
            }

            UpdateTitleIcons(topViewController);
        }

        private void OnModeSelected(MultiplayerModeSelectionViewController controller, MultiplayerModeSelectionViewController.MenuButton button)
        {
            switch (button)
            {
                case MultiplayerModeSelectionViewController.MenuButton.CreateServer:
                    _session.CreateRoom();
                    break;
                case MultiplayerModeSelectionViewController.MenuButton.JoinWithCode:
                    PresentViewController(_codeEntry, null, ViewController.AnimationDirection.Vertical);
                    break;
                case MultiplayerModeSelectionViewController.MenuButton.QuickPlay:
                    PrepareQuickPlayView();
                    _quickPlay.Setup(new QuickPlaySetupData(), new MultiplayerModeSettings
                    {
                        quickPlayBeatmapDifficulty = _session.Config.QuickPlayDifficulties == 0 ? BeatmapDifficultyMask.All : (BeatmapDifficultyMask)_session.Config.QuickPlayDifficulties,
                        quickPlaySongPackMaskSerializedName = string.Empty,
                        quickPlayEnableLevelSelection = true,
                    });
                    SelectAllDifficultiesIfWanted();
                    PresentViewController(_quickPlay, null, ViewController.AnimationDirection.Vertical);
                    break;
                case MultiplayerModeSelectionViewController.MenuButton.GameBrowser when _browser != null:
                    _browser.Prepare();
                    PresentViewController(_browser.View, null, ViewController.AnimationDirection.Vertical);
                    break;
                default:
                    ShowDialog("Not available", "The server browser could not be loaded.", "OK", null);
                    break;
            }
        }

        /// <summary>
        /// XC Quick Play picks from the players' suggestions (also custom songs), so the vanilla
        /// music pack filter is hidden; "All" difficulties is a built-in option of the dropdown.
        /// </summary>
        private void PrepareQuickPlayView()
        {
            FieldAccessor<JoinQuickPlayViewController, BeatmapDifficultyDropdown>.Get(_quickPlay, "_beatmapDifficultyDropdown").includeAllDifficulties = true;
            QuickPlaySongPacksDropdown packs = FieldAccessor<JoinQuickPlayViewController, QuickPlaySongPacksDropdown>.Get(_quickPlay, "_songPacksDropdown");
            packs.gameObject.SetActive(false);   // the row "MusicPacksDropdown" (label + dropdown)
            FieldAccessor<JoinQuickPlayViewController, Toggle>.Get(_quickPlay, "_levelSelectionToggle").transform.parent.gameObject.SetActive(false);
        }

                /// <summary>
        /// The dropdown maps the mask "All" to its first matching entry (Easy, since All
        /// contains Easy); "All" is entry 0 once includeAllDifficulties is on.
        /// </summary>
        private void SelectAllDifficultiesIfWanted()
        {
            if (_session.Config.QuickPlayDifficulties == 0 || _session.Config.QuickPlayDifficulties == (byte)BeatmapDifficultyMask.All)
            {
                BeatmapDifficultyDropdown dropdown = FieldAccessor<JoinQuickPlayViewController, BeatmapDifficultyDropdown>.Get(_quickPlay, "_beatmapDifficultyDropdown");
                FieldAccessor<BeatmapDifficultyDropdown, SimpleTextDropdown>.Get(dropdown, "_simpleTextDropdown").SelectCellWithIdx(0);
            }
        }

                private void OnQuickPlayFinished(bool join)
        {
            BeatmapDifficultyMask mask = _quickPlay.multiplayerModeSettings.quickPlayBeatmapDifficulty;
            DismissViewController(_quickPlay, ViewController.AnimationDirection.Vertical, () =>
            {
                if (join)
                {
                    _session.Config.QuickPlayDifficulties = (byte)mask;
                    _session.QuickPlay((DifficultyMask)(byte)mask);
                }
            });
        }

        /// <summary>Server browser: join the chosen room, or create one.</summary>
        private void OnBrowserFinished(string? code)
        {
            if (_browser == null)
            {
                return;
            }

            DismissViewController(_browser.View, ViewController.AnimationDirection.Vertical, () =>
            {
                if (code == null)
                {
                    _session.CreateRoom();
                }
                else
                {
                    _session.JoinRoom(code);
                }
            });
        }

        private void OnCodeEntered(bool join, string code)
        {
            DismissViewController(_codeEntry, ViewController.AnimationDirection.Vertical, () =>
            {
                if (join && !string.IsNullOrWhiteSpace(code))
                {
                    _session.JoinRoom(code);
                }
            });
        }

        /// <summary>Host: choose the level. Others: suggest one (vanilla behaviour).</summary>
        private void OpenLevelSelection() => OpenLevelSelection(null);

        private void OpenLevelSelection(BeatmapLevel? preselected)
        {
            if (_session.Room == null || _session.Room.Phase != RoomPhase.Lobby)
            {
                return;
            }

            BeatmapLevel? current = preselected ?? (_session.Room.Selection == null ? null : _catalog.Find(_session.Room.Selection.Level.LevelId));
            _levelSelection.Open(current);
            _levelSelection.Title = LobbyTitle();
            PresentFlowCoordinator(_levelSelection);
            UpdateTitleIcons(topViewController);
        }

        /// <summary>"Select" in BetterSongSearch: our song browser opens on that song (difficulty is picked there).</summary>
        private void OnSongSearchChosen(string levelId)
        {
            StartCoroutine(OpenWhenLobbyIsBack(levelId));
        }

        private System.Collections.IEnumerator OpenWhenLobbyIsBack(string levelId)
        {
            // BSS dismisses itself first; presenting during that transition would be ignored.
            float giveUpAt = UnityEngine.Time.unscaledTime + 3f;
            while ((isInTransition || topViewController != _lobbySetup || childFlowCoordinator != null) && UnityEngine.Time.unscaledTime < giveUpAt)
            {
                yield return null;
            }

            BeatmapLevel? level = _catalog.Find(levelId);
            _log.Info($"Song from BetterSongSearch: {levelId} ({(level == null ? "not loaded" : level.songName)}).");
            OpenLevelSelection(level);
        }

        private void OnLevelChosen(BeatmapKey key, BeatmapLevel level)
        {
            RoomModel? room = _session.Room;
            LevelSelection chosen = ToSelection(key, level, room?.Selection);
            if (room?.IsHost == true && room.Selection == null && _hostModifiersWithoutSong is { } pending)
            {
                chosen = WithModifiers(chosen, pending.Flags, pending.Speed);
                _hostModifiersWithoutSong = null;
            }

            if (room?.CanPick == true)
            {
                _session.SelectLevel(chosen);
            }
            else if (room != null)
            {
                Suggestion own = OwnSuggestion(room);
                _session.Suggest(new Suggestion { Level = chosen, HasModifiers = own.HasModifiers, Modifiers = own.Modifiers, SongSpeed = own.SongSpeed });
            }

            CloseLevelSelection();
        }

        /// <summary>Host pressed "use" on a player's suggested level.</summary>
        private void UseSuggestedLevel(BeatmapKey key)
        {
            RoomModel? room = _session.Room;
            if (room?.IsHost != true)
            {
                return;
            }

            // The suggestion carries the display texts, even if the host lacks the map (it downloads).
            LevelSelection? suggested = room.Suggestions.Values.Select(s => s.Level)
                .FirstOrDefault(l => l != null && l.Level.LevelId == key.levelId && (int)l.Level.Difficulty == (int)key.difficulty);
            if (suggested != null)
            {
                _session.SelectLevel(new LevelSelection
                {
                    Level = suggested.Level,
                    SongName = suggested.SongName,
                    SongAuthor = suggested.SongAuthor,
                    Mapper = suggested.Mapper,
                    Modifiers = room.Selection?.Modifiers ?? ModifierFlags.None,
                    SongSpeed = room.Selection?.SongSpeed ?? SongSpeed.Normal,
                });
            }
        }

        /// <summary>Host pressed "use" on a player's suggested modifiers.</summary>
        private void UseSuggestedModifiers(GameplayModifiers modifiers)
        {
            LevelSelection? selection = _session.Room?.Selection;
            if (_session.Room?.IsHost != true || selection == null)
            {
                return;
            }

            (ModifierFlags flags, SongSpeed speed) = ModifierMapper.FromGame(modifiers);
            _session.SelectLevel(WithModifiers(selection, flags, speed));
        }

        private Suggestion OwnSuggestion(RoomModel room) =>
            room.Suggestions.TryGetValue(room.LocalPlayerId, out Suggestion? own) ? own : new Suggestion();

        private static LevelSelection ToSelection(BeatmapKey key, BeatmapLevel level, LevelSelection? previous) => new LevelSelection
        {
            Level = new LevelRef { LevelId = level.levelID, Characteristic = key.beatmapCharacteristic.serializedName, Difficulty = (Difficulty)(int)key.difficulty },
            SongName = Truncate(level.songName),
            SongAuthor = Truncate(level.songAuthorName),
            Mapper = Truncate(string.Join(", ", level.allMappers)),
            Modifiers = previous?.Modifiers ?? ModifierFlags.None,
            SongSpeed = previous?.SongSpeed ?? SongSpeed.Normal,
        };

        private static LevelSelection WithModifiers(LevelSelection selection, ModifierFlags flags, SongSpeed speed) => new LevelSelection
        {
            Level = selection.Level,
            SongName = selection.SongName,
            SongAuthor = selection.SongAuthor,
            Mapper = selection.Mapper,
            Modifiers = flags,
            SongSpeed = speed,
        };

        private void CloseLevelSelection()
        {
            DismissFlowCoordinator(_levelSelection);
            UpdateTitleIcons(topViewController);
        }

        /// <summary>
        /// Modifiers the host chose before any song was selected. The server keeps modifiers in
        /// the level selection, so they are held here and sent with the first song.
        /// </summary>
        private (ModifierFlags Flags, SongSpeed Speed)? _hostModifiersWithoutSong;

        /// <summary>
        /// Sends the host's early modifiers once a song is selected by somebody else (round
        /// robin, vote); forgets them when the room is left.
        /// </summary>
        private void ApplyHostModifiersWithoutSong()
        {
            RoomModel? room = _session.Room;
            if (_hostModifiersWithoutSong is not { } pending)
            {
                return;
            }

            if (room == null || !room.IsHost)
            {
                _hostModifiersWithoutSong = null;
                _presenter.ShowModifiersWithoutSong(null);   // room left or host handed over
            }
            else if (room.Selection != null && room.Phase == RoomPhase.Lobby)
            {
                _hostModifiersWithoutSong = null;
                _presenter.ShowModifiersWithoutSong(null);
                _session.SelectLevel(WithModifiers(room.Selection, pending.Flags, pending.Speed));
            }
        }

        /// <summary>Host: set the room modifiers (also before a song is chosen). Others: suggest modifiers.</summary>
        private void OpenModifiers()
        {
            RoomModel? room = _session.Room;
            if (room == null || room.Phase != RoomPhase.Lobby)
            {
                return;
            }

            Suggestion own = OwnSuggestion(room);
            GameplayModifiers start = room.IsHost && room.Selection == null && _hostModifiersWithoutSong is { } pending
                ? ModifierMapper.ToGame(pending.Flags, pending.Speed)
                : room.IsHost || !own.HasModifiers
                ? ModifierMapper.ToGame(room.Selection?.Modifiers ?? ModifierFlags.None, room.Selection?.SongSpeed ?? SongSpeed.Normal)
                : ModifierMapper.ToGame(own.Modifiers, own.SongSpeed);
            _modifiers.Setup(start);
            PresentViewController(_modifiers);
        }

        private void CommitModifiers()
        {
            RoomModel? room = _session.Room;
            (ModifierFlags flags, SongSpeed speed) = ModifierMapper.FromGame(_modifiers.gameplayModifiers);
            if (room?.IsHost == true && room.Selection == null)
            {
                _hostModifiersWithoutSong = (flags, speed);
                _presenter.ShowModifiersWithoutSong(ModifierMapper.ToGame(flags, speed));
                RefreshLobby();
            }
            else if (room?.IsHost == true && room.Selection != null)
            {
                _session.SelectLevel(WithModifiers(room.Selection, flags, speed));
            }
            else if (room != null && room.Settings.PerPlayerModifiers && room.Selection != null)
            {
                // Own modifiers for this room's level; song speed stays the room's.
                PlayerOptions own = room.Options.TryGetValue(room.LocalPlayerId, out PlayerOptions? o) ? o : new PlayerOptions();
                _session.SetOwnOptions(new PlayerOptions { HasDifficulty = own.HasDifficulty, Difficulty = own.Difficulty, HasModifiers = true, Modifiers = flags });
            }
            else if (room != null)
            {
                Suggestion own = OwnSuggestion(room);
                _session.Suggest(new Suggestion { Level = own.Level, HasModifiers = true, Modifiers = flags, SongSpeed = speed });
            }

            DismissViewController(_modifiers);
        }

        /// <summary>
        /// Vanilla semantics: the host's "Start" starts with everybody who has the level
        /// (force start, #1); a client's button toggles ready.
        /// </summary>
        private void OnStartOrReady()
        {
            if (_session.Room?.IsHost == true)
            {
                _session.StartRound(force: true);
            }
            else
            {
                _session.SetReady(true);
            }
        }

        private void OnUnready() => _session.SetReady(false);

        private void OnKick(string userId)
        {
            if (int.TryParse(userId, NumberStyles.Integer, CultureInfo.InvariantCulture, out int playerId))
            {
                _session.Kick(playerId);
            }
        }

        private void OnResults(ResultsPacket results)
        {
            if (_session.Room?.Settings.SkipResults == true)
            {
                _log.Info("Results skipped (room setting).");
                return;
            }

            if (results.Results.Count > 0)
            {
                _pendingResults = results;
                ShowPendingResults();
            }
        }

        private void ShowPendingResults()
        {
            ResultsPacket? results = _pendingResults;
            RoomModel? room = _session.Room;
            if (results == null || room == null || _session.IsInLevel || topViewController != _lobbySetup || isInTransition)
            {
                return;   // shown later, once the player is back in the lobby screen
            }

            _pendingResults = null;
            BeatmapKey key = room.Selection != null && _presenter.ToBeatmapKey(room.Selection.Level) is BeatmapKey k ? k : default;
            _results.Init(ResultsDataBuilder.Build(results, room.LocalPlayerId), key, true, true);
            PresentViewController(_results, null, ViewController.AnimationDirection.Horizontal, true);
        }

        private void OnResultsBackToLobby(MultiplayerResultsViewController controller) => DismissViewController(_results);

        private void OnResultsBackToMenu(MultiplayerResultsViewController controller)
        {
            DismissViewController(_results, ViewController.AnimationDirection.Horizontal, () =>
            {
                _session.Leave();
                Close();
            }, true);
        }

        /// <summary>
        /// "Leave" closes the dialog without its animation: the lobby then changes straight to
        /// the mode selection (one transition instead of two in a row).
        /// </summary>
        private void AskToLeave() => ShowDialog("Leave room", "Do you want to leave the room?", "Leave", () => _session.Leave(), "Stay", closeInstantlyOnConfirm: true);

        private void ShowDialog(string title, string message, string confirmText, Action? onConfirm, string? cancelText = null, bool closeInstantlyOnConfirm = false)
        {
            void Finished(int button)
            {
                bool confirmed = button == 0;
                DismissViewController(_dialog, ViewController.AnimationDirection.Horizontal, () =>
                {
                    if (confirmed)
                    {
                        onConfirm?.Invoke();
                    }
                }, confirmed && closeInstantlyOnConfirm);
            }

            if (cancelText == null)
            {
                _dialog.Init(title, message, confirmText, Finished);
            }
            else
            {
                _dialog.Init(title, message, confirmText, cancelText, Finished);
            }

            PresentViewController(_dialog);
        }

        /// <summary>Hides vanilla-only parts (restored for vanilla multiplayer).</summary>
        private void SetVanillaOnlyButtonsVisible(bool visible)
        {
            FieldAccessor<MultiplayerModeSelectionViewController, Button>.Get(_modeSelection, "_gameBrowserButton").gameObject.SetActive(visible || _browser != null);
            FieldAccessor<MultiplayerModeSelectionViewController, TMPro.TextMeshProUGUI>.Get(_modeSelection, "_maintenanceMessageText").gameObject.SetActive(visible);

            // Platform invites (Steam/Oculus) belong to vanilla multiplayer.
            FieldAccessor<ServerPlayerListViewController, Button>.Get(_playerList, "_invitePlayerButton").gameObject.SetActive(visible);
        }

        private GameServerPlayersTableView PlayerTable() =>
            FieldAccessor<ServerPlayerListViewController, GameServerPlayersTableView>.Get(_playerList, "_gameServerPlayersTableView");

        private string TitleFor(ViewController viewController) =>
            viewController == _codeEntry ? "Join with code"
            : viewController == _modifiers ? "Modifiers"
            : viewController == _quickPlay ? "Quick Play"
            : _browser != null && viewController == _browser.View ? "Server Browser"
            // The vanilla results screen has its own "Results" header; repeating it in the
            // title bar showed it twice (reported in VR screenshot).
            : viewController == _results && _session.Room != null ? $"{PageTitle} · {_session.Room.Code}"
            : PageTitle;

        private static string Truncate(string text) =>
            text.Length <= LevelSelection.MaxDisplayTextLength ? text : text.Substring(0, LevelSelection.MaxDisplayTextLength);
    }
}
