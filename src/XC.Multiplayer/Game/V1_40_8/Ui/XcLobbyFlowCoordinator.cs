#nullable enable
using System;
using System.Linq;
using System.Globalization;
using HMUI;
using IPA.Utilities;
using SiraUtil.Logging;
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
        private LobbyInfoViewController _info = null!;
        private StatusViewController _status = null!;
        private XcLevelSelectionFlowCoordinator _levelSelection = null!;
        private Multiplayer.Game.V1_40_8.LevelCatalog _catalog = null!;
        private SiraLog _log = null!;

        private MultiplayerModeSelectionViewController _modeSelection = null!;
        private ServerCodeEntryViewController _codeEntry = null!;
        private LobbySetupViewController _lobbySetup = null!;
        private GameplaySetupViewController _gameplaySetup = null!;
        private ServerPlayerListViewController _playerList = null!;
        private SelectModifiersViewController _modifiers = null!;
        private MultiplayerResultsViewController _results = null!;
        private SimpleDialogPromptViewController _dialog = null!;

        private ResultsPacket? _pendingResults;
        private SessionStatus _lastStatus;

        [Inject]
        public void Construct(MultiplayerSession session, VanillaViews views, LobbyPresenter presenter, VanillaUiGuard guard,
            LobbyInfoViewController info, StatusViewController status, XcLevelSelectionFlowCoordinator levelSelection,
            Multiplayer.Game.V1_40_8.LevelCatalog catalog, SiraLog log)
        {
            _session = session;
            _views = views;
            _presenter = presenter;
            _guard = guard;
            _info = info;
            _status = status;
            _levelSelection = levelSelection;
            _catalog = catalog;
            _log = log;
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            if (firstActivation)
            {
                ResolveVanillaViews();
                SetTitle(PageTitle);
                showBackButton = true;
                ProvideInitialViewControllers(RootForStatus());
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
                _guard.XcLobbyActive = false;
            }
        }

        protected override void TopViewControllerWillChange(ViewController oldViewController, ViewController newViewController, ViewController.AnimationType animationType)
        {
            if (newViewController == _lobbySetup)
            {
                // Same arrangement as the vanilla lobby: settings left, players right.
                _guard.XcLobbyActive = true;
                _gameplaySetup.Setup(false, false, true, false, PlayerSettingsPanelController.PlayerSettingsPanelLayout.Multiplayer);
                SetLeftScreenViewController(_gameplaySetup, animationType);
                SetRightScreenViewController(_playerList, animationType);
                SetBottomScreenViewController(_info, animationType);
                _presenter.Invalidate();
                RefreshLobby();
                SetTitle(_session.Room != null ? $"{PageTitle} · {_session.Room.Code}" : PageTitle, animationType);
            }
            else
            {
                SetLeftScreenViewController(null, animationType);
                SetRightScreenViewController(null, animationType);
                SetBottomScreenViewController(null, animationType);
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
            }
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            if (topViewController == _modifiers)
            {
                CommitModifiers();
            }
            else if (topViewController == _codeEntry || topViewController == _results || topViewController == _dialog)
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
                _info.LeaveRequested += AskToLeave;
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
                _info.LeaveRequested -= AskToLeave;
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

            _info.Refresh();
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
                default:
                    ShowDialog("Not available", "Quick Play and the server browser are not available on XC servers yet.", "OK", null);
                    break;
            }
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
        private void OpenLevelSelection()
        {
            if (_session.Room == null || _session.Room.Phase != RoomPhase.Lobby)
            {
                return;
            }

            BeatmapLevel? current = _session.Room.Selection == null ? null : _catalog.Find(_session.Room.Selection.Level.LevelId);
            _levelSelection.Open(current);
            PresentFlowCoordinator(_levelSelection);
        }

        private void OnLevelChosen(BeatmapKey key, BeatmapLevel level)
        {
            RoomModel? room = _session.Room;
            LevelSelection chosen = ToSelection(key, level, room?.Selection);
            if (room?.IsHost == true)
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

        private void CloseLevelSelection() => DismissFlowCoordinator(_levelSelection);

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

        /// <summary>Hides Quick Play and the server browser, which XC does not offer (restored for vanilla).</summary>
        private void SetVanillaOnlyButtonsVisible(bool visible)
        {
            FieldAccessor<MultiplayerModeSelectionViewController, Button>.Get(_modeSelection, "_quickPlayButton").gameObject.SetActive(visible);
            FieldAccessor<MultiplayerModeSelectionViewController, Button>.Get(_modeSelection, "_gameBrowserButton").gameObject.SetActive(visible);
            FieldAccessor<MultiplayerModeSelectionViewController, TMPro.TextMeshProUGUI>.Get(_modeSelection, "_maintenanceMessageText").gameObject.SetActive(visible);

            // Platform invites (Steam/Oculus) belong to vanilla multiplayer.
            FieldAccessor<ServerPlayerListViewController, Button>.Get(_playerList, "_invitePlayerButton").gameObject.SetActive(visible);
        }

        private GameServerPlayersTableView PlayerTable() =>
            FieldAccessor<ServerPlayerListViewController, GameServerPlayersTableView>.Get(_playerList, "_gameServerPlayersTableView");

        private string TitleFor(ViewController viewController) =>
            viewController == _codeEntry ? "Join with code"
            : viewController == _modifiers ? "Modifiers"
            // The vanilla results screen has its own "Results" header; repeating it in the
            // title bar showed it twice (reported in VR screenshot).
            : viewController == _results && _session.Room != null ? $"{PageTitle} · {_session.Room.Code}"
            : PageTitle;

        private static string Truncate(string text) =>
            text.Length <= LevelSelection.MaxDisplayTextLength ? text : text.Substring(0, LevelSelection.MaxDisplayTextLength);
    }
}
