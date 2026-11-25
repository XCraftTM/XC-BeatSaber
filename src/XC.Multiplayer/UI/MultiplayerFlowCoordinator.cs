#nullable enable
using HMUI;
using XC.Core.Api;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>XC menu page "Multiplayer": connect/lobby view plus the level picker.</summary>
    internal sealed class MultiplayerFlowCoordinator : XcPageFlowCoordinator
    {
        private const string Title = "<color=#00E5FF>XC</color> Multiplayer";

        private MultiplayerViewController _main = null!;
        private LevelPickerViewController _picker = null!;
        private RoundResultsViewController _results = null!;
        private XC.Multiplayer.Session.MultiplayerSession _session = null!;
        private XC.Protocol.Packets.Gameplay.ResultsPacket? _pendingResults;

        private SiraUtil.Logging.SiraLog _log = null!;

        [Inject]
        public void Construct(MultiplayerViewController main, LevelPickerViewController picker, RoundResultsViewController results,
            XC.Multiplayer.Session.MultiplayerSession session, SiraUtil.Logging.SiraLog log)
        {
            _log = log;
            _results = results;
            _session = session;
            _session.ResultsReceived += OnResults;
            _session.LevelEnded += ShowPendingResults;
            _results.BackRequested += CloseResults;
            _main = main;
            _picker = picker;
            _main.PickLevelRequested += () => PresentViewController(_picker);
            _picker.Finished += () => DismissViewController(_picker);
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            _log.Debug($"DidActivate first={firstActivation} added={addedToHierarchy} main={(_main != null ? _main.name : "null")}");
            if (firstActivation)
            {
                SetTitle(Title);
                showBackButton = true;
                ProvideInitialViewControllers(_main);
            }
        }

        private void OnResults(XC.Protocol.Packets.Gameplay.ResultsPacket results)
        {
            // An empty result list means the round was cancelled; nothing to show.
            if (results.Results.Count == 0 || _session.Room == null)
            {
                return;
            }

            if (_session.IsInLevel || !isActivated)
            {
                _pendingResults = results;   // shown when the player is back in the menu
                return;
            }

            _results.Show(results, _session.Room.Selection?.SongName ?? string.Empty, _session.Room.LocalPlayerId);
            if (topViewController != _results)
            {
                PresentViewController(_results, immediately: true);
            }
        }

        private void ShowPendingResults()
        {
            XC.Protocol.Packets.Gameplay.ResultsPacket? pending = _pendingResults;
            _pendingResults = null;
            if (pending != null)
            {
                OnResults(pending);
            }
        }

        private void CloseResults()
        {
            if (topViewController == _results)
            {
                DismissViewController(_results);
            }
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            if (topViewController == _picker || topViewController == _results)
            {
                DismissViewController(topViewController);
                return;
            }

            base.BackButtonWasPressed(topViewController);
        }
    }
}
