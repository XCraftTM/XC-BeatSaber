#nullable enable
namespace XC.Protocol.Models
{
    /// <summary>Lifecycle phase of a room, decided by the server.</summary>
    /// <remarks>Serialized as one byte. Never renumber existing values.</remarks>
    public enum RoomPhase : byte
    {
        /// <summary>Players are in the lobby; level selection and ready state can change.</summary>
        Lobby = 0,

        /// <summary>LoadLevel was sent; the server waits for participants to report LevelLoaded.</summary>
        Loading = 1,

        /// <summary>LevelStart was sent; the round is running.</summary>
        Playing = 2
    }
}
