#nullable enable
using XC.Protocol.Models;
using XC.Server.Hub;

namespace XC.Server.Rooms
{
    /// <summary>A session inside a room plus its lobby state.</summary>
    internal sealed class RoomMember
    {
        public RoomMember(PlayerSession session)
        {
            Session = session;
        }

        /// <summary>The underlying connection.</summary>
        public PlayerSession Session { get; }

        /// <summary>Shortcut for the player id.</summary>
        public int PlayerId => Session.SessionId;

        /// <summary>Ready state (server-authoritative).</summary>
        public bool IsReady { get; set; }

        /// <summary>Availability of the selected level on this player's PC.</summary>
        public MapAvailability MapAvailability { get; set; }

        /// <summary>The player's level/modifier suggestion for the host.</summary>
        public Suggestion Suggestion { get; set; } = new Suggestion();

        /// <summary>Own difficulty/modifiers (per-player options), empty = the room's.</summary>
        public PlayerOptions Options { get; set; } = new PlayerOptions();

        /// <summary>Server time the current level suggestion was made (Quick Play vote tie-break).</summary>
        public long SuggestedAtMs { get; set; }

        /// <summary>Converts to the wire model.</summary>
        public RoomPlayer ToRoomPlayer() => new RoomPlayer
        {
            Info = Session.Info,
            IsReady = IsReady,
            MapAvailability = MapAvailability,
        };
    }
}
