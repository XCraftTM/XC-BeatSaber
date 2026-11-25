#nullable enable
namespace XC.Protocol.Models
{
    /// <summary>Who runs a room.</summary>
    /// <remarks>Serialized as one byte. Never renumber existing values.</remarks>
    public enum RoomKind : byte
    {
        /// <summary>Created by a player, who is the host.</summary>
        Custom = 0,

        /// <summary>Quick Play: run by the server (no host), players suggest, the server picks and starts.</summary>
        QuickPlay = 1,
    }
}
