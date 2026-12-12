#nullable enable
namespace XC.Protocol.Models
{
    /// <summary>Error codes sent in an ErrorPacket. Clients map them to localized messages.</summary>
    /// <remarks>Serialized as ushort. Never renumber existing values.</remarks>
    public enum ErrorCode : ushort
    {
        /// <summary>Unspecified error; see the message text.</summary>
        Unknown = 0,

        /// <summary>Client and server protocol versions differ. Fatal.</summary>
        IncompatibleProtocol = 1,

        /// <summary>The first packet must be Hello. Fatal.</summary>
        HandshakeRequired = 2,

        /// <summary>A packet could not be decoded or contained invalid values.</summary>
        InvalidPacket = 3,

        /// <summary>The client sends too many packets; some were dropped.</summary>
        RateLimited = 4,

        /// <summary>The server has no capacity for more connections or rooms.</summary>
        ServerFull = 5,

        /// <summary>No room with this code exists.</summary>
        RoomNotFound = 10,

        /// <summary>The room is full.</summary>
        RoomFull = 11,

        /// <summary>The action needs host rights.</summary>
        NotHost = 12,

        /// <summary>The action needs the player to be in a room.</summary>
        NotInRoom = 13,

        /// <summary>The player is already in a room.</summary>
        AlreadyInRoom = 14,

        /// <summary>The action is not allowed in the room's current phase.</summary>
        InvalidState = 15,

        /// <summary>Ready requires the selected level to be available locally.</summary>
        MapNotReady = 16,

        /// <summary>Start was requested but not every player is ready (use force start).</summary>
        NotAllReady = 17,

        /// <summary>The target player is not in the room.</summary>
        PlayerNotFound = 18,

        /// <summary>The host removed this player from the room.</summary>
        Kicked = 19,

        /// <summary>No level is selected.</summary>
        NoLevelSelected = 20,

        /// <summary>Nobody could load the level; the round was cancelled.</summary>
        RoundCancelled = 21,

        /// <summary>Ready refused: a mod forbidden by the room rules is enabled (#5).</summary>
        ForbiddenMods = 22,

        /// <summary>The same user connected again; this older connection was closed.</summary>
        Replaced = 23,

        /// <summary>The host banned this player from the room.</summary>
        Banned = 24,

        /// <summary>The connection timed out without heartbeat activity.</summary>
        Timeout = 25,
    }
}
