#nullable enable
namespace XC.Protocol.Models
{
    /// <summary>How a player's round ended.</summary>
    /// <remarks>Serialized as one byte. Never renumber existing values.</remarks>
    public enum LevelEndReason : byte
    {
        /// <summary>The level was completed.</summary>
        Cleared = 0,

        /// <summary>The player failed (energy reached zero).</summary>
        Failed = 1,

        /// <summary>The player quit the level.</summary>
        Quit = 2,

        /// <summary>No result arrived before the round ended (timeout or disconnect).</summary>
        DidNotFinish = 3
    }
}
