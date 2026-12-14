#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using HMUI;
using IPA.Utilities;
using SiraUtil.Logging;
using UnityEngine.UI;
using XC.Core.Api;
using XC.Core.UI;
using XC.Multiplayer.Session;
using XC.Multiplayer.UI;
using XC.Multiplayer.UI.Lobby;
using XC.Protocol.Models;
using XC.Protocol.Packets.Gameplay;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8.Ui
{
    /// <summary>
    /// XC menu page "Multiplayer", built from the game's own multiplayer screens:
    /// mode selection → code entry → lobby (LobbySetupViewController in the middle,
    /// player settings left, player list right, XC bar below) → results.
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
        private LobbyMultiplayerTab _multiplayerTab = null!;
        private LobbyRightTabBar _rightTabBar = null!;
        private StatusViewController _status = null!;
        private MultiplayerSettingsViewController _settings = null!;
        private RoomSettingsViewController _roomSettings = null!;
        private XcLobbyCenterViewController _xcLobbyCenter = null!;
        private XcLobbyRightViewController _xcLobbyRight = null!;
        private XcLevelSelectionFlowCoordinator _levelSelection = null!;
        private Multiplayer.Game.V1_40_8.LevelCatalog _catalog = null!;
        private Game.Abstractions.ILevelInfoSource _levels = null!;
        private Game.Abstractions.ISongBrowserMod _songSearch = null!;
        private SongCard _songCard = null!;
        private DifficultyPicker _difficulties = null!;
        private PlayerInfoModal _playerInfoModal = null!;
        private SiraLog _log = null!;

        private MultiplayerModeSelectionViewController _modeSelection = null!;
        private ServerCodeEntryViewController _codeEntry = null!;
        private LobbySetupViewController _lobbySetup = null!;
        private GameplaySetupViewController _gameplaySetup = null!;
        private GameplayModifiersPanelController? _gameplayModifiersPanel;
        private ServerPlayerListViewController _playerList = null!;
        private SelectModifiersViewController _modifiers = null!;
        private MultiplayerResultsViewController _results = null!;
        private JoinQuickPlayViewController _quickPlay = null!;
        private PlatformLeaderboardViewController _leaderboard = null!;
        private ServerBrowserPresenter? _browser;
        private SimpleDialogPromptViewController _dialog = null!;
        private ResultsPacket? _pendingResults;
        private SessionStatus _lastStatus;
        private bool _syncPending;
        private bool _pendingRightScreenRestore;

        [Inject]
        public void Construct(MultiplayerSession session, VanillaViews views, LobbyPresenter presenter, VanillaUiGuard guard,
            LobbyControlsPanel controls, LobbyMultiplayerTab multiplayerTab, LobbyRightTabBar rightTabBar, StatusViewController status, MultiplayerSettingsViewController settings, RoomSettingsViewController roomSettings, XcLobbyCenterViewController xcLobbyCenter, XcLobbyRightViewController xcLobbyRight, XcLevelSelectionFlowCoordinator levelSelection,
            Multiplayer.Game.V1_40_8.LevelCatalog catalog, Game.Abstractions.ILevelInfoSource levels, Game.Abstractions.ISongBrowserMod songSearch, SongCard songCard, DifficultyPicker difficulties, PlayerInfoModal playerInfoModal, SiraLog log)
        {
            _session = session;
            _views = views;
            _presenter = presenter;
            _guard = guard;
            _controls = controls;
            _multiplayerTab = multiplayerTab;
            _rightTabBar = rightTabBar;
            _status = status;
            _settings = settings;
            _roomSettings = roomSettings;
            _xcLobbyCenter = xcLobbyCenter;
            _xcLobbyRight = xcLobbyRight;
            _levelSelection = levelSelection;
            _catalog = catalog;
            _levels = levels;
            _songSearch = songSearch;
            _songCard = songCard;
            _difficulties = difficulties;
            _playerInfoModal = playerInfoModal;
            _log = log;
        }

        private const float CompactScaleFactor = 0.70f;
        private const float CompactDownOffset = 0.22f;
        private const float CompactCloserOffset = 0.95f;

        private UnityEngine.Transform? _compactRoot;
        private UnityEngine.Vector3 _originalScale;
        private UnityEngine.Vector3 _originalPosition;
        private float? _originalPlayerTableScrollSpeed;

        private void UpdateMenuLayout()
        {
            if (!_session.Config.CompactMenus)
            {
                RestoreMenuLayout();
                return;
            }

            if (_compactRoot != null) return;
            var system = FieldAccessor<FlowCoordinator, ScreenSystem>.Get(this, "_screenSystem");
            if (system == null || system.mainScreen == null) return;
            var center = system.mainScreen.transform;
            // Keep the entire curved screen rig together, including the back button and modals.
            var controller = center.GetComponentInParent<ScreenModeController>();
            var root = controller != null ? controller.transform : system.transform;
            if (!center.IsChildOf(root)) return;
            _originalPosition = root.localPosition;
            _originalScale = root.localScale;
            _compactRoot = root;
            // Shrink the screen rig and pull it closer and lower toward the player so the smaller UI stays
            // comfortable, legible, and aligned with the curved arc around the player's head.
            var target = center.position
                + UnityEngine.Vector3.down * CompactDownOffset
                + UnityEngine.Vector3.back * CompactCloserOffset;
            root.localScale = _originalScale * CompactScaleFactor;
            root.position += target - center.position;
            _log.Info($"Compact menus applied on {root.name}, center {center.position}, scale {root.localScale}.");
        }

        private void RestoreMenuLayout()
        {
            if (_compactRoot == null) return;
            _compactRoot.localScale = _originalScale;
            _compactRoot.localPosition = _originalPosition;
            _compactRoot = null;
            _log.Info("Original menu layout restored.");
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

            UpdateMenuLayout();
            if (addedToHierarchy)
            {
                _settings.LayoutChanged += UpdateMenuLayout;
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
            if (removedFromHierarchy || screenSystemDisabling) RestoreMenuLayout();
            if (removedFromHierarchy)
            {
                _settings.LayoutChanged -= UpdateMenuLayout;
                Subscribe(false);
                _controls.SetVisible(false);
                _multiplayerTab.SetXcActive(false);
                _rightTabBar.SetVisible(false);
                _songCard.Show(null, false);
                _difficulties.Hide();
                _playerInfoModal.Hide(immediate: true);
                _browser?.SetXcActive(false);
                RestoreQuickPlayView();
                SetVanillaOnlyButtonsVisible(true);
                _guard.XcLobbyActive = false;
            }
        }

        private void OnDestroy()
        {
            RestoreMenuLayout();
            _browser?.Dispose();
        }

        protected override void TopViewControllerWillChange(ViewController oldViewController, ViewController newViewController, ViewController.AnimationType animationType)
        {
            if (newViewController == _xcLobbyCenter)
            {
                _guard.XcLobbyActive = true;

                // Mount Beat Saber's native Solo GameplaySetupViewController on the Left Screen
                // (Modifiers, Environments, Color Schemes, Player Options, and compatible GameplaySetup mods).
                _multiplayerTab.SetXcActive(false);
                _gameplaySetup.Setup(true, true, true, false, PlayerSettingsPanelController.PlayerSettingsPanelLayout.Singleplayer);
                SetLeftScreenViewController(_gameplaySetup, animationType);

                SetRightScreenViewController(_xcLobbyRight, animationType);
                SetBottomScreenViewController(null, animationType);

                _controls.SetVisible(false);
                _rightTabBar.SetVisible(false);
                _songCard.Show(null, false);
                _difficulties.Hide();
                _playerInfoModal.Hide(immediate: true);

                RefreshLobby();
                SetTitle(LobbyTitle(), animationType);
            }
            else if (newViewController == _modeSelection)
            {
                // XC settings on the left of the mode selection (empty in vanilla).
                _playerInfoModal.Hide(immediate: true);
                _multiplayerTab.SetXcActive(false);
                _rightTabBar.SetVisible(false);
                SetLeftScreenViewController(_settings, animationType);
                SetRightScreenViewController(null, animationType);
                SetBottomScreenViewController(null, animationType);
                _controls.SetVisible(false);
                _guard.XcLobbyActive = false;
                SetTitle(TitleFor(newViewController), animationType);
            }
            else
            {
                _playerInfoModal.Hide(immediate: true);
                _multiplayerTab.SetXcActive(false);
                _rightTabBar.SetVisible(false);
                SetLeftScreenViewController(null, animationType);
                SetRightScreenViewController(null, animationType);
                SetBottomScreenViewController(null, animationType);
                _controls.SetVisible(false);
                _guard.XcLobbyActive = false;
                SetTitle(TitleFor(newViewController), animationType);
            }
        }

        /// <summary>Screen changes are skipped during animations, so check again afterwards.</summary>
        protected override void TransitionDidFinish()
        {
            base.TransitionDidFinish();
            if (isActivated)
            {
                SyncScreens();
                if ((_pendingRightScreenRestore || rightScreenViewController == null) && topViewController == _xcLobbyCenter && childFlowCoordinator == null)
                {
                    _pendingRightScreenRestore = false;
                    ShowRightScreen();
                }
            }
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            if (topViewController == _xcLobbyCenter && _xcLobbyCenter.TryCloseRoomSettings())
            {
                return;
            }

            if (topViewController == _xcLobbyCenter && _session.Room?.IsCountingDown == true)
            {
                return;   // the match starts in a few seconds; leaving is blocked like in vanilla
            }

            if (topViewController == _modifiers)
            {
                CommitModifiers();
            }
            else if (topViewController == _codeEntry || topViewController == _results || topViewController == _dialog
                || topViewController == _quickPlay || topViewController == _settings
                || (_browser != null && topViewController == _browser.View))
            {
                DismissViewController(topViewController);
            }
            else if (topViewController == _xcLobbyCenter)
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
            _gameplayModifiersPanel = FieldAccessor<GameplaySetupViewController, GameplayModifiersPanelController>.Get(_gameplaySetup, "_gameplayModifiersPanelController");
            _playerList = _views.Get<ServerPlayerListViewController>();
            _modifiers = _views.Get<SelectModifiersViewController>();
            _results = _views.Get<MultiplayerResultsViewController>();
            _dialog = _views.Get<SimpleDialogPromptViewController>();
            _quickPlay = _views.Get<JoinQuickPlayViewController>();
            _leaderboard = _views.Get<PlatformLeaderboardViewController>();
            _browser = ServerBrowserPresenter.TryCreate(_views, _session, _log);
            ScreenSystem? screenSystem = FieldAccessor<FlowCoordinator, ScreenSystem>.Get(this, "_screenSystem");
            UnityEngine.RectTransform? titleBar = screenSystem?.titleViewController?.rectTransform;
            _controls.AttachTo(
                _lobbySetup.rectTransform,
                FieldAccessor<LobbySetupViewController, Button>.Get(_lobbySetup, "_startGameReadyButton").GetComponent<UnityEngine.RectTransform>(),
                titleBar,
                FieldAccessor<LobbySetupViewController, Button>.Get(_lobbySetup, "_cancelGameUnreadyButton").GetComponent<UnityEngine.RectTransform>());
            _controls.SetVisible(false);
            TextSegmentedControl? tabTemplate = FieldAccessor<GameplaySetupViewController, TextSegmentedControl>.Get(_gameplaySetup, "_selectionSegmentedControl");
            _rightTabBar.AttachTo(_playerList.rectTransform, _leaderboard, _lobbySetup.gameObject, tabTemplate);

            _multiplayerTab.AttachTo(_gameplaySetup);
            _multiplayerTab.ModSettingsRequested -= OpenModSettings;
            _multiplayerTab.ModSettingsRequested += OpenModSettings;
            _songCard.AttachTo(_lobbySetup.rectTransform);
            _difficulties.Attach(_lobbySetup.rectTransform,
                (UnityEngine.RectTransform)FieldAccessor<LobbySetupViewController, EditableModifiersSelectionView>.Get(_lobbySetup, "_modifiersSelectionView").transform,
                FieldAccessor<LobbySetupViewController, Button>.Get(_lobbySetup, "_startGameReadyButton").GetComponent<UnityEngine.RectTransform>(),
                FieldAccessor<LobbySetupViewController, Button>.Get(_lobbySetup, "_cancelGameUnreadyButton").GetComponent<UnityEngine.RectTransform>());
            _playerInfoModal.AttachTo(_lobbySetup.rectTransform);
        }

        private void Subscribe(bool on)
        {
            if (on)
            {
                _session.Changed += SyncScreens;
                _session.ResultsReceived += OnResults;
                _session.LevelEnded += OnLevelEnded;
                _modeSelection.didFinishEvent += OnModeSelected;
                _codeEntry.didFinishEvent += OnCodeEntered;
                _lobbySetup.selectBeatmapEvent += OpenLevelSelection;
                _lobbySetup.selectModifiersEvent += OpenModifiers;
                _lobbySetup.clearSuggestedBeatmapEvent += OnClearSuggestedBeatmap;
                _lobbySetup.clearSuggestedModifiersEvent += OnClearSuggestedModifiers;
                _lobbySetup.startGameOrReadyEvent += OnStartOrReady;
                _lobbySetup.cancelGameOrUnreadyEvent += OnUnready;
                _results.backToLobbyPressedEvent += OnResultsBackToLobby;
                _results.backToMenuPressedEvent += OnResultsBackToMenu;
                _levelSelection.LevelChosen += OnLevelChosen;
                _levelSelection.Cancelled += CloseLevelSelection;
                _controls.LeaveRequested += AskToLeave;
                _controls.CodeVisibilityChanged += UpdateLobbyTitle;
                _controls.BoardToggled += ShowRightScreen;
                _xcLobbyCenter.SelectLevelRequested += OpenLevelSelection;
                _xcLobbyCenter.OpenXcSettingsRequested += OpenModSettings;
                _xcLobbyCenter.CodeVisibilityChanged += UpdateLobbyTitle;
                _xcLobbyCenter.DifficultySelected += OnLobbyDifficultySelected;
                _xcLobbyCenter.ClearSuggestedBeatmapRequested += OnClearSuggestedBeatmap;
                _xcLobbyRight.PickSuggestedLevelRequested += UseSuggestedSelection;
                if (_gameplayModifiersPanel != null)
                {
                    _gameplayModifiersPanel.didChangeGameplayModifiersEvent += OnSoloGameplayModifiersChanged;
                }
                _songSearch.LevelChosen += OnSongSearchChosen;
                _quickPlay.didFinishEvent += OnQuickPlayFinished;
                if (_browser != null)
                {
                    _browser.Finished += OnBrowserFinished;
                }
                PlayerTable().kickPlayerEvent += OnKick;
                PlayerTable().selectSuggestedLevelEvent += UseSuggestedLevel;
                PlayerTable().selectSuggestedGameplayModifiersEvent += UseSuggestedModifiers;
                TableView? playerTableView = PlayerTableView();
                if (playerTableView != null)
                {
                    playerTableView.selectionType = _session.Room?.IsHost == true ? TableViewSelectionType.Single : TableViewSelectionType.None;
                    playerTableView.didSelectCellWithIdxEvent += OnPlayerRowSelected;
                    float? prev = XcUiHelpers.ApplyCalmTableScrolling(playerTableView);
                    if (_originalPlayerTableScrollSpeed == null && prev.HasValue)
                    {
                        _originalPlayerTableScrollSpeed = prev.Value;
                    }
                }
            }
            else
            {
                _session.Changed -= SyncScreens;
                _session.ResultsReceived -= OnResults;
                _session.LevelEnded -= OnLevelEnded;
                _modeSelection.didFinishEvent -= OnModeSelected;
                _codeEntry.didFinishEvent -= OnCodeEntered;
                _lobbySetup.selectBeatmapEvent -= OpenLevelSelection;
                _lobbySetup.selectModifiersEvent -= OpenModifiers;
                _lobbySetup.clearSuggestedBeatmapEvent -= OnClearSuggestedBeatmap;
                _lobbySetup.clearSuggestedModifiersEvent -= OnClearSuggestedModifiers;
                _lobbySetup.startGameOrReadyEvent -= OnStartOrReady;
                _lobbySetup.cancelGameOrUnreadyEvent -= OnUnready;
                _results.backToLobbyPressedEvent -= OnResultsBackToLobby;
                _results.backToMenuPressedEvent -= OnResultsBackToMenu;
                _levelSelection.LevelChosen -= OnLevelChosen;
                _levelSelection.Cancelled -= CloseLevelSelection;
                _controls.LeaveRequested -= AskToLeave;
                _controls.CodeVisibilityChanged -= UpdateLobbyTitle;
                _controls.BoardToggled -= ShowRightScreen;
                _xcLobbyCenter.SelectLevelRequested -= OpenLevelSelection;
                _xcLobbyCenter.OpenXcSettingsRequested -= OpenModSettings;
                _xcLobbyCenter.CodeVisibilityChanged -= UpdateLobbyTitle;
                _xcLobbyCenter.DifficultySelected -= OnLobbyDifficultySelected;
                _xcLobbyCenter.ClearSuggestedBeatmapRequested -= OnClearSuggestedBeatmap;
                _xcLobbyRight.PickSuggestedLevelRequested -= UseSuggestedSelection;
                if (_gameplayModifiersPanel != null)
                {
                    _gameplayModifiersPanel.didChangeGameplayModifiersEvent -= OnSoloGameplayModifiersChanged;
                }
                _songSearch.LevelChosen -= OnSongSearchChosen;
                _quickPlay.didFinishEvent -= OnQuickPlayFinished;
                if (_browser != null)
                {
                    _browser.Finished -= OnBrowserFinished;
                }
                PlayerTable().kickPlayerEvent -= OnKick;
                PlayerTable().selectSuggestedLevelEvent -= UseSuggestedLevel;
                PlayerTable().selectSuggestedGameplayModifiersEvent -= UseSuggestedModifiers;
                TableView? playerTableView = PlayerTableView();
                if (playerTableView != null)
                {
                    playerTableView.didSelectCellWithIdxEvent -= OnPlayerRowSelected;
                    if (_originalPlayerTableScrollSpeed.HasValue)
                    {
                        XcUiHelpers.ApplyCalmTableScrolling(playerTableView, _originalPlayerTableScrollSpeed.Value);
                        _originalPlayerTableScrollSpeed = null;
                    }
                }
            }
        }

        private void Update()
        {
            if (!_syncPending || _session.IsInLevel || !gameObject.activeInHierarchy)
            {
                return;
            }

            if (childFlowCoordinator == _levelSelection)
            {
                if (!isInTransition && !_levelSelection.isInTransition)
                {
                    SyncScreens();
                }

                return;
            }

            if (isActivated && !isInTransition && (topViewController == null || topViewController.gameObject.activeInHierarchy))
            {
                SyncScreens();
            }
        }

        private void OnLevelEnded()
        {
            _presenter.Invalidate();
            SyncScreens();
        }

        /// <summary>Puts the root screen (mode selection / status / lobby) in line with the session.</summary>
        private void SyncScreens()
        {
            // While a gameplay scene is active, the menu screens are inactive; calling
            // ReplaceTopViewController / SetLeftScreenViewController then fails to start Unity
            // coroutines and leaves the FlowCoordinator stuck in a broken transition state.
            // Defer until the menu scene is active again (Update / OnLevelEnded).
            if (_session.IsInLevel || !gameObject.activeInHierarchy)
            {
                _syncPending = true;
                return;
            }

            ViewController wanted = RootForStatus();

            // When _levelSelection is presented as a child flow coordinator, this coordinator's
            // isActivated is false — handle leaving/disconnecting BEFORE the !isActivated check.
            if (childFlowCoordinator == _levelSelection)
            {
                if (wanted == _xcLobbyCenter)
                {
                    return;
                }

                if (isInTransition || _levelSelection.isInTransition)
                {
                    _syncPending = true;
                    return;
                }

                _syncPending = false;
                _playerInfoModal.Hide(immediate: true);
                if (wanted == _status)
                {
                    ShowStatus(_lastStatus);
                }

                _lastStatus = _session.Status;
                _leaderboardLevel = string.Empty;
                _levelSelection.ClearRightScreen();
                DismissFlowCoordinator(_levelSelection);
                return;
            }

            if (!isActivated || (topViewController != null && !topViewController.gameObject.activeInHierarchy))
            {
                _syncPending = true;
                return;
            }

            _syncPending = false;
            SessionStatus previous = _lastStatus;
            _lastStatus = _session.Status;
            if (wanted == _status)
            {
                _playerInfoModal.Hide(immediate: true);
                ShowStatus(previous);
            }

            bool rootIsShown = topViewController == _modeSelection || topViewController == _status || topViewController == _xcLobbyCenter;
            if (wanted == _status && !rootIsShown)
            {
                if (isInTransition)
                {
                    _syncPending = true;
                    return;
                }

                if (topViewController != null)
                {
                    if (topViewController == _quickPlay)
                    {
                        RestoreQuickPlayView();
                    }
                    else if (_browser != null && topViewController == _browser.View)
                    {
                        _browser.SetXcActive(false);
                    }

                    DismissViewController(topViewController);
                    return;
                }
            }

            if (rootIsShown && topViewController != wanted)
            {
                if (isInTransition)
                {
                    _syncPending = true;
                    return;
                }

                if (wanted == _xcLobbyCenter && previous != SessionStatus.InRoom)
                {
                    _xcLobbyCenter.ResetForRoom();
                    _xcLobbyRight.ResetForRoom();
                }

                ReplaceTopViewController(wanted, null, ViewController.AnimationType.In, ViewController.AnimationDirection.Vertical);
            }

            if (topViewController == _xcLobbyCenter)
            {
                RefreshLobby();
                ShowPendingResults();
            }
        }

        private ViewController RootForStatus()
        {
            if (_session.Status == SessionStatus.InRoom)
            {
                return _xcLobbyCenter;
            }

            return _session.Status == SessionStatus.Connecting || !string.IsNullOrEmpty(_session.LastError)
                ? _status
                : _modeSelection;
        }

        private void ShowStatus(SessionStatus previous)
        {
            if (_session.Status == SessionStatus.Connecting)
            {
                _status.Show("Connecting", $"Connecting to {_session.Config.ServerUrl} …", true, "Cancel", () => _session.Leave(), "#00E5FF");
                return;
            }

            string title = string.IsNullOrWhiteSpace(_session.LastDisconnectTitle) ? "Disconnected" : _session.LastDisconnectTitle!;
            _status.Show(title, _session.LastError ?? "The connection ended.", false, "Back", BackToModeSelection, "#FF6B6B");
        }

        private void BackToModeSelection()
        {
            _session.ClearLastError();
            if (topViewController == _status && !isInTransition)
            {
                ReplaceTopViewController(_modeSelection, null, ViewController.AnimationType.Out, ViewController.AnimationDirection.Vertical);
            }
        }

        private void RefreshLobby()
        {
            _xcLobbyCenter.Refresh();
            _xcLobbyRight.Refresh();
            UpdateLobbyTitle();
        }

        /// <summary>Right screen: the XC.UI player list &amp; last results screen.</summary>
        private void ShowRightScreen()
        {
            if (topViewController != _xcLobbyCenter || isInTransition)
            {
                return;
            }

            if (rightScreenViewController != _xcLobbyRight)
            {
                _leaderboardLevel = string.Empty;
                SetRightScreenViewController(_xcLobbyRight, ViewController.AnimationType.None);
            }

            _xcLobbyRight.Refresh();
        }

        private string _leaderboardLevel = string.Empty;

        private string LobbyTitle()
        {
            RoomModel? room = _session.Room;
            if (room == null)
            {
                return PageTitle;
            }

            string status = room.IsQuickPlay ? "Quick Play" : (room.Settings.IsPublic ? "Public" : "Private");
            string code = !room.IsQuickPlay && _xcLobbyCenter.CodeVisible ? $" - {room.Code}" : string.Empty;
            return $"{PageTitle}{code} - {status}";
        }

        private string _shownLobbyTitle = string.Empty;

        /// <summary>The code is only in the title while the player chose to show it (streamers).</summary>
        private void UpdateLobbyTitle()
        {
            string title = LobbyTitle();
            if (topViewController == _xcLobbyCenter && title != _shownLobbyTitle)
            {
                _shownLobbyTitle = title;
                SetTitle(title, ViewController.AnimationType.None);
            }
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
            SetQuickPlayXcOverrides(active: true);
        }

        private void RestoreQuickPlayView()
        {
            if (_quickPlay != null)
            {
                SetQuickPlayXcOverrides(active: false);
            }
        }

        private void SetQuickPlayXcOverrides(bool active)
        {
            FieldAccessor<JoinQuickPlayViewController, BeatmapDifficultyDropdown>.Get(_quickPlay, "_beatmapDifficultyDropdown").includeAllDifficulties = active;
            QuickPlaySongPacksDropdown packs = FieldAccessor<JoinQuickPlayViewController, QuickPlaySongPacksDropdown>.Get(_quickPlay, "_songPacksDropdown");
            packs.gameObject.SetActive(!active);   // the row "MusicPacksDropdown" (label + dropdown)
            FieldAccessor<JoinQuickPlayViewController, Toggle>.Get(_quickPlay, "_levelSelectionToggle").transform.parent.gameObject.SetActive(!active);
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
                RestoreQuickPlayView();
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

            _browser.SetXcActive(false);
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

            // Synchronously clear the right screen before presenting the child flow coordinator:
            // otherwise HMUI.Screen's animated fade-out of the right lobby view can overlap BeatLeader/ScoreSaber.
            _playerInfoModal.Hide(immediate: true);
            _rightTabBar.SetVisible(false);
            SetRightScreenViewController(null, ViewController.AnimationType.None);
            if (_xcLobbyRight != null && _xcLobbyRight.gameObject.activeSelf)
            {
                _xcLobbyRight.gameObject.SetActive(false);
            }

            if (_playerList != null && _playerList.gameObject.activeSelf)
            {
                _playerList.gameObject.SetActive(false);
            }

            if (_roomSettings != null && _roomSettings.gameObject.activeSelf)
            {
                _roomSettings.gameObject.SetActive(false);
            }

            BeatmapLevel? current = preselected ?? (_session.Room.Selection == null ? null : _catalog.Find(_session.Room.Selection.Level.LevelId));
            _levelSelection.Open(current);
            PresentFlowCoordinator(_levelSelection);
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
            while ((isInTransition || topViewController != _xcLobbyCenter || childFlowCoordinator != null) && UnityEngine.Time.unscaledTime < giveUpAt)
            {
                yield return null;
            }

            if (isInTransition || topViewController != _xcLobbyCenter || childFlowCoordinator != null || _session.Room == null)
            {
                yield break;
            }

            BeatmapLevel? level = _catalog.Find(levelId);
            _log.Info($"Song from BetterSongSearch: {levelId} ({(level == null ? "not loaded" : level.songName)}).");
            OpenLevelSelection(level);
        }

        private void OnLevelChosen(BeatmapKey key, BeatmapLevel level)
        {
            RoomModel? room = _session.Room;
            LevelSelection chosen = ToSelection(key, level, room?.Selection);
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

        /// <summary>Player pressed "use" on another player's song in the right player list.</summary>
        private void UseSuggestedLevel(BeatmapKey key)
        {
            RoomModel? room = _session.Room;
            if (room == null || room.Phase != RoomPhase.Lobby || room.StartStage != StartStage.None)
            {
                return;
            }

            // Look up network metadata from suggestions or the room's active selection (works even if not installed locally).
            string characteristic = key.beatmapCharacteristic != null ? key.beatmapCharacteristic.serializedName : string.Empty;
            LevelSelection? matched = room.Suggestions.Values.Select(s => s.Level)
                .FirstOrDefault(l => l != null && l.Level.LevelId == key.levelId
                    && (int)l.Level.Difficulty == (int)key.difficulty
                    && (characteristic.Length == 0 || string.Equals(l.Level.Characteristic, characteristic, StringComparison.Ordinal)));
            if (matched == null && room.Selection != null
                && room.Selection.Level.LevelId == key.levelId
                && (int)room.Selection.Level.Difficulty == (int)key.difficulty
                && (characteristic.Length == 0 || string.Equals(room.Selection.Level.Characteristic, characteristic, StringComparison.Ordinal)))
            {
                matched = room.Selection;
            }

            if (matched == null && !string.IsNullOrEmpty(key.levelId))
            {
                BeatmapLevel? local = _catalog.Find(key.levelId);
                if (local != null)
                {
                    matched = ToSelection(key, local, room.Selection);
                }
            }

            if (matched == null)
            {
                return;
            }

            var chosen = new LevelSelection
            {
                Level = matched.Level,
                SongName = matched.SongName,
                SongAuthor = matched.SongAuthor,
                Mapper = matched.Mapper,
                Modifiers = room.Selection?.Modifiers ?? ModifierFlags.None,
                SongSpeed = room.Selection?.SongSpeed ?? SongSpeed.Normal,
                RequiredCapabilities = matched.RequiredCapabilities.Count > 0
                    ? matched.RequiredCapabilities.ToList()
                    : _levels.RequiredCapabilities(matched.Level).ToList(),
            };

            if (room.CanPick)
            {
                _session.SelectLevel(chosen);
            }
            else
            {
                Suggestion own = OwnSuggestion(room);
                _session.Suggest(new Suggestion { Level = chosen, HasModifiers = own.HasModifiers, Modifiers = own.Modifiers, SongSpeed = own.SongSpeed });
            }
        }

        /// <summary>Player pressed "use" on another player's modifiers in the right player list.</summary>
        private void UseSuggestedModifiers(GameplayModifiers modifiers)
        {
            RoomModel? room = _session.Room;
            if (room == null || room.Phase != RoomPhase.Lobby || room.StartStage != StartStage.None)
            {
                return;
            }

            (ModifierFlags flags, SongSpeed speed) = ModifierMapper.FromGame(modifiers);
            if (room.IsHost && room.Selection != null)
            {
                _session.SelectLevel(WithModifiers(room.Selection, flags, speed));
            }
            else if (!room.IsHost && room.Settings.PerPlayerModifiers && room.Selection != null)
            {
                PlayerOptions own = room.Options.TryGetValue(room.LocalPlayerId, out PlayerOptions? o) ? o : new PlayerOptions();
                _session.SetOwnOptions(new PlayerOptions { HasDifficulty = own.HasDifficulty, Difficulty = own.Difficulty, HasModifiers = true, Modifiers = flags });
            }
            else if (!room.IsHost)
            {
                Suggestion own = OwnSuggestion(room);
                _session.Suggest(new Suggestion { Level = own.Level, HasModifiers = true, Modifiers = flags, SongSpeed = speed });
            }
        }

        /// <summary>Non-host pressed the X button on the lower beatmap picker to clear their suggested song.</summary>
        private void OnClearSuggestedBeatmap()
        {
            RoomModel? room = _session.Room;
            if (room == null || room.IsHost || room.Phase != RoomPhase.Lobby || room.StartStage != StartStage.None)
            {
                return;
            }

            Suggestion own = OwnSuggestion(room);
            _session.Suggest(new Suggestion { Level = null, HasModifiers = own.HasModifiers, Modifiers = own.Modifiers, SongSpeed = own.SongSpeed });
        }

        /// <summary>Non-host pressed the X button on the lower modifiers picker to clear their suggested modifiers.</summary>
        private void OnClearSuggestedModifiers()
        {
            RoomModel? room = _session.Room;
            if (room == null || room.IsHost || room.Phase != RoomPhase.Lobby || room.StartStage != StartStage.None)
            {
                return;
            }

            if (room.Settings.PerPlayerModifiers)
            {
                PlayerOptions own = room.Options.TryGetValue(room.LocalPlayerId, out PlayerOptions? o) ? o : new PlayerOptions();
                _session.SetOwnOptions(new PlayerOptions { HasDifficulty = own.HasDifficulty, Difficulty = own.Difficulty, HasModifiers = false, Modifiers = ModifierFlags.None });
            }
            else
            {
                Suggestion own = OwnSuggestion(room);
                _session.Suggest(new Suggestion { Level = own.Level, HasModifiers = false, Modifiers = ModifierFlags.None, SongSpeed = SongSpeed.Normal });
            }
        }

        private Suggestion OwnSuggestion(RoomModel room) =>
            room.Suggestions.TryGetValue(room.LocalPlayerId, out Suggestion? own) ? own : new Suggestion();

        /// <summary>Player clicked a difficulty tab directly in the XC.UI Center beatmap card.</summary>
        private void OnLobbyDifficultySelected(Difficulty difficulty)
        {
            RoomModel? room = _session.Room;
            if (room?.Selection == null || room.Phase != RoomPhase.Lobby || room.StartStage != StartStage.None)
            {
                return;
            }

            if (room.CanPick)
            {
                var updatedLevel = new LevelRef
                {
                    LevelId = room.Selection.Level.LevelId,
                    Characteristic = room.Selection.Level.Characteristic,
                    Difficulty = difficulty,
                };
                var updated = new LevelSelection
                {
                    Level = updatedLevel,
                    SongName = room.Selection.SongName,
                    SongAuthor = room.Selection.SongAuthor,
                    Mapper = room.Selection.Mapper,
                    Modifiers = room.Selection.Modifiers,
                    SongSpeed = room.Selection.SongSpeed,
                    RequiredCapabilities = _levels.RequiredCapabilities(updatedLevel).ToList(),
                };
                _session.SelectLevel(updated);
            }
            else if (room.Settings.PerPlayerDifficulty)
            {
                PlayerOptions own = room.Options.TryGetValue(room.LocalPlayerId, out PlayerOptions? o) ? o : new PlayerOptions();
                _session.SetOwnOptions(new PlayerOptions
                {
                    HasDifficulty = true,
                    Difficulty = difficulty,
                    HasModifiers = own.HasModifiers,
                    Modifiers = own.Modifiers,
                });
            }
        }

        /// <summary>Syncs modifiers toggled on the native Solo Left Screen into the room or personal options.</summary>
        private void OnSoloGameplayModifiersChanged()
        {
            RoomModel? room = _session.Room;
            if (room == null || topViewController != _xcLobbyCenter || room.Phase != RoomPhase.Lobby || room.StartStage != StartStage.None)
            {
                return;
            }

            (ModifierFlags flags, SongSpeed speed) = ModifierMapper.FromGame(_gameplaySetup.gameplayModifiers);
            if (room.IsHost && room.Selection != null)
            {
                if (room.Settings.PerPlayerModifiers)
                {
                    PlayerOptions own = room.Options.TryGetValue(room.LocalPlayerId, out PlayerOptions? o) ? o : new PlayerOptions();
                    _session.SetOwnOptions(new PlayerOptions
                    {
                        HasDifficulty = own.HasDifficulty,
                        Difficulty = own.Difficulty,
                        HasModifiers = true,
                        Modifiers = flags,
                    });
                    if (room.Selection.SongSpeed != speed)
                    {
                        _session.SelectLevel(WithModifiers(room.Selection, room.Selection.Modifiers, speed));
                    }
                }
                else
                {
                    _session.SelectLevel(WithModifiers(room.Selection, flags, speed));
                }
            }
            else if (!room.IsHost && room.Settings.PerPlayerModifiers && room.Selection != null)
            {
                PlayerOptions own = room.Options.TryGetValue(room.LocalPlayerId, out PlayerOptions? o) ? o : new PlayerOptions();
                _session.SetOwnOptions(new PlayerOptions
                {
                    HasDifficulty = own.HasDifficulty,
                    Difficulty = own.Difficulty,
                    HasModifiers = true,
                    Modifiers = flags,
                });
            }
            else if (!room.IsHost)
            {
                Suggestion own = OwnSuggestion(room);
                _session.Suggest(new Suggestion
                {
                    Level = own.Level,
                    HasModifiers = true,
                    Modifiers = flags,
                    SongSpeed = speed,
                });
            }
        }

        /// <summary>Player clicked "Pick Map" inside a player's info modal on the right screen.</summary>
        private void UseSuggestedSelection(LevelSelection matched)
        {
            RoomModel? room = _session.Room;
            if (room == null || room.Phase != RoomPhase.Lobby || room.StartStage != StartStage.None)
            {
                return;
            }

            (ModifierFlags defaultMods, SongSpeed defaultSpeed) = room.Selection != null
                ? (room.Selection.Modifiers, room.Selection.SongSpeed)
                : ModifierMapper.FromGame(_gameplaySetup.gameplayModifiers);

            var chosen = new LevelSelection
            {
                Level = matched.Level,
                SongName = matched.SongName,
                SongAuthor = matched.SongAuthor,
                Mapper = matched.Mapper,
                Modifiers = defaultMods,
                SongSpeed = defaultSpeed,
                RequiredCapabilities = matched.RequiredCapabilities.Count > 0
                    ? matched.RequiredCapabilities.ToList()
                    : _levels.RequiredCapabilities(matched.Level).ToList(),
            };

            if (room.CanPick)
            {
                _session.SelectLevel(chosen);
            }
            else
            {
                Suggestion own = OwnSuggestion(room);
                _session.Suggest(new Suggestion { Level = chosen, HasModifiers = own.HasModifiers, Modifiers = own.Modifiers, SongSpeed = own.SongSpeed });
            }
        }

        private LevelSelection ToSelection(BeatmapKey key, BeatmapLevel level, LevelSelection? previous)
        {
            var levelRef = new LevelRef { LevelId = level.levelID, Characteristic = key.beatmapCharacteristic.serializedName, Difficulty = (Difficulty)(int)key.difficulty };
            (ModifierFlags initMods, SongSpeed initSpeed) = previous != null
                ? (previous.Modifiers, previous.SongSpeed)
                : (_gameplaySetup != null ? ModifierMapper.FromGame(_gameplaySetup.gameplayModifiers) : (ModifierFlags.None, SongSpeed.Normal));
            return new LevelSelection
            {
                Level = levelRef,
                SongName = Truncate(level.songName),
                SongAuthor = Truncate(level.songAuthorName),
                Mapper = Truncate(string.Join(", ", level.allMappers)),
                Modifiers = initMods,
                SongSpeed = initSpeed,
                RequiredCapabilities = _levels.RequiredCapabilities(levelRef).ToList(),
            };
        }

        private static LevelSelection WithModifiers(LevelSelection selection, ModifierFlags flags, SongSpeed speed) => new LevelSelection
        {
            Level = selection.Level,
            SongName = selection.SongName,
            SongAuthor = selection.SongAuthor,
            Mapper = selection.Mapper,
            Modifiers = flags,
            SongSpeed = speed,
            RequiredCapabilities = selection.RequiredCapabilities.ToList(),
        };

        private void CloseLevelSelection()
        {
            _leaderboardLevel = string.Empty;
            _pendingRightScreenRestore = true;
            _levelSelection.ClearRightScreen();
            DismissFlowCoordinator(_levelSelection, ViewController.AnimationDirection.Horizontal, RestoreRightScreenAfterLevelSelection);
        }

        private void RestoreRightScreenAfterLevelSelection()
        {
            if (topViewController != _xcLobbyCenter)
            {
                return;
            }

            _pendingRightScreenRestore = false;
            if (_leaderboard != null && _leaderboard.gameObject.activeSelf)
            {
                _leaderboard.gameObject.SetActive(false);
            }

            SetRightScreenViewController(_xcLobbyRight, ViewController.AnimationType.None);
            RefreshLobby();
        }

        /// <summary>Host: set the room modifiers. Others: suggest modifiers.</summary>
        private void OpenModifiers()
        {
            RoomModel? room = _session.Room;
            if (room == null || room.Phase != RoomPhase.Lobby || (room.IsHost && room.Selection == null))
            {
                return;
            }

            Suggestion own = OwnSuggestion(room);
            GameplayModifiers start = room.IsHost || !own.HasModifiers
                ? ModifierMapper.ToGame(room.Selection?.Modifiers ?? ModifierFlags.None, room.Selection?.SongSpeed ?? SongSpeed.Normal)
                : ModifierMapper.ToGame(own.Modifiers, own.SongSpeed);
            _modifiers.Setup(start);
            PresentViewController(_modifiers);
        }

        private void CommitModifiers()
        {
            RoomModel? room = _session.Room;
            (ModifierFlags flags, SongSpeed speed) = ModifierMapper.FromGame(_modifiers.gameplayModifiers);
            if (room?.IsHost == true && room.Selection != null)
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

        private void OnUnready()
        {
            if (_session.Room?.IsHost == true
                && (_session.Room.Phase == RoomPhase.Playing || _session.Room.Phase == RoomPhase.Loading))
            {
                _session.StopRound();
            }
            else if (_session.Room?.IsHost == true && _session.Room.StartStage != StartStage.None)
            {
                _session.CancelStart();
            }
            else
            {
                _session.SetReady(false);
            }
        }

        private void OnKick(string userId)
        {
            if (_session.Room is { IsHost: true } room
                && int.TryParse(userId, NumberStyles.Integer, CultureInfo.InvariantCulture, out int playerId)
                && playerId != room.LocalPlayerId)
            {
                _playerInfoModal.Show(playerId);
            }
        }

        private void OnPlayerRowSelected(TableView tableView, int idx)
        {
            tableView.ClearSelection();
            RoomModel? room = _session.Room;
            if (room == null || !room.IsHost)
            {
                return;
            }

            // LobbyPresenter passes RoomModel.Players in order to both versions of SetData.
            var sorted = room.Players;
            if (idx < 0 || idx >= sorted.Count)
            {
                return;
            }

            int playerId = sorted[idx].Info.PlayerId;
            if (playerId != room.LocalPlayerId)
            {
                _playerInfoModal.Show(playerId);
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
            if (results == null || room == null || _session.IsInLevel || topViewController != _xcLobbyCenter || isInTransition)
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

        private void AskToLeave() => ShowDialog("Leave room", "Do you want to leave the room?", "Leave", () => _session.Leave(), "Stay");

        private void ShowDialog(string title, string message, string confirmText, Action? onConfirm, string? cancelText = null)
        {
            void Finished(int button)
            {
                DismissViewController(_dialog, ViewController.AnimationDirection.Horizontal, () =>
                {
                    if (button == 0)
                    {
                        onConfirm?.Invoke();
                    }
                });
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

        private TableView? PlayerTableView()
        {
            GameServerPlayersTableView? table = PlayerTable();
            return table != null ? FieldAccessor<GameServerPlayersTableView, TableView>.Get(table, "_tableView") : null;
        }

        private void OpenModSettings()
        {
            if (isInTransition || topViewController == _settings)
            {
                return;
            }

            PresentViewController(_settings);
        }

        private string TitleFor(ViewController viewController) =>
            viewController == _codeEntry ? "Join with code"
            : viewController == _modifiers ? "Modifiers"
            : viewController == _quickPlay ? "Quick Play"
            : viewController == _settings ? $"{PageTitle} · SETTINGS"
            : _browser != null && viewController == _browser.View ? "Server Browser"
            // The vanilla results screen has its own "Results" header; repeating it in the
            // title bar showed it twice (reported in VR screenshot).
            : viewController == _results && _session.Room != null ? $"{PageTitle} · {_session.Room.Code}"
            : PageTitle;

        private static string Truncate(string text) =>
            text.Length <= LevelSelection.MaxDisplayTextLength ? text : text.Substring(0, LevelSelection.MaxDisplayTextLength);
    }
}
