#nullable enable
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;
using XC.Protocol.Models;

namespace XC.Multiplayer.Lobby
{
    /// <summary>
    /// Tells the server whether the selected level is installed here and downloads
    /// missing custom levels from BeatSaver (Phase 3).
    /// </summary>
    internal sealed class MapAvailabilityReporter : XcModuleBehaviour<MultiplayerModule>
    {
        private readonly MultiplayerSession _session;
        private readonly ILevelCatalog _catalog;
        private readonly ISongLibrary _library;
        private readonly SiraUtil.Logging.SiraLog _log;
        private string? _reportedKey;
        private bool _awaitingEcho;

        public MapAvailabilityReporter(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, ILevelCatalog catalog,
            ISongLibrary library, SiraUtil.Logging.SiraLog log)
            : base(state)
        {
            _session = session;
            _catalog = catalog;
            _library = library;
            _log = log;
        }

        protected override void OnModuleEnabled()
        {
            _session.Changed += OnSessionChanged;
            OnSessionChanged();
        }

        protected override void OnModuleDisabled() => _session.Changed -= OnSessionChanged;

        private void OnSessionChanged()
        {
            RoomModel? room = _session.Room;
            LevelSelection? selection = room?.Selection;
            if (room == null || selection == null)
            {
                _reportedKey = null;
                return;
            }

            // The server resets everybody to Unknown on a new selection, so report again then.
            string key = $"{room.Code}/{selection.Level.LevelId}/{selection.Level.Characteristic}/{selection.Level.Difficulty}";
            bool serverForgot = room.LocalPlayer?.MapAvailability == MapAvailability.Unknown;
            if (!serverForgot)
            {
                _awaitingEcho = false;
            }

            if (key == _reportedKey && (!serverForgot || _awaitingEcho))
            {
                return;
            }

            _reportedKey = key;
            _awaitingEcho = true;
            _ = ReportAsync(selection.Level, key);
        }

        private async System.Threading.Tasks.Task ReportAsync(LevelRef level, string key)
        {
            bool available = await _catalog.IsAvailableAsync(level);
            if (!available && level.CustomLevelHash is string hash && key == _reportedKey)
            {
                _session.ReportMapAvailability(MapAvailability.Downloading);
                available = await TryDownloadAsync(hash, level);
            }

            // The selection may have changed while checking or downloading.
            if (key == _reportedKey)
            {
                _session.ReportMapAvailability(available ? MapAvailability.Ready : MapAvailability.Unavailable);
            }
        }

        private async System.Threading.Tasks.Task<bool> TryDownloadAsync(string hash, LevelRef level)
        {
            try
            {
                _log.Info($"Downloading missing map {hash} from BeatSaver.");
                using var beatSaver = new BeatSaverClient();
                string folder = await System.Threading.Tasks.Task.Run(() => beatSaver.DownloadAsync(hash, _library.CustomLevelsPath));
                await _library.RefreshAsync();
                bool available = await _catalog.IsAvailableAsync(level);
                _log.Info($"Map {hash} {(available ? "is ready" : "was downloaded but is still not playable")} ({folder}).");
                return available;
            }
            catch (System.Exception ex)
            {
                _log.Warn($"Download of {hash} failed: {ex.Message}");
                return false;
            }
        }
    }
}
