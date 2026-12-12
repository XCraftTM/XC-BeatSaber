#nullable enable
namespace XC.Protocol.Models
{
    /// <summary>Why a player left a room.</summary>
    /// <remarks>Serialized as one byte. Never renumber existing values.</remarks>
    public enum PlayerLeftReason : byte
    {
        /// <summary>The player left voluntarily.</summary>
        Left = 0,

        /// <summary>The host kicked the player.</summary>
        Kicked = 1,

        /// <summary>The connection was lost.</summary>
        Disconnected = 2,

        /// <summary>The host banned the player from the room.</summary>
        Banned = 3
    }
}
