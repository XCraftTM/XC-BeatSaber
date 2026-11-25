#nullable enable
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;
using XC.Protocol.Models;

namespace XC.Multiplayer.Lobby
{
    /// <summary>
    /// Tells the server whether the selected level is installed here.
    /// TODO(lobby): Download missing custom levels from BeatSaver (Phase 3).
    /// </summary>
    internal sealed class MapAvailabilityReporter : XcModuleBehaviour<MultiplayerModule>
    {
        private readonly MultiplayerSession _session;
        private readonly ILevelCatalog _catalog;
        private string? _reportedKey;
        private bool _awaitingEcho;

        public MapAvailabilityReporter(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, ILevelCatalog catalog)
            : base(state)
        {
            _session = session;
            _catalog = catalog;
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

            // The selection may have changed while the ownership check ran.
            if (key == _reportedKey)
            {
                _session.ReportMapAvailability(available ? MapAvailability.Ready : MapAvailability.Unavailable);
            }
        }
    }
}
