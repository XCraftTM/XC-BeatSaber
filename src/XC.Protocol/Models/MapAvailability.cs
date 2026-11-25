#nullable enable
namespace XC.Protocol.Models
{
    /// <summary>Whether a player has the selected level available locally.</summary>
    /// <remarks>Serialized as one byte. Never renumber existing values.</remarks>
    public enum MapAvailability : byte
    {
        /// <summary>The client has not reported anything for the current selection yet.</summary>
        Unknown = 0,

        /// <summary>The client is downloading the level (e.g. from BeatSaver).</summary>
        Downloading = 1,

        /// <summary>The level is installed and playable.</summary>
        Ready = 2,

        /// <summary>The level cannot be obtained (not on BeatSaver, DLC not owned, download failed).</summary>
        Unavailable = 3
    }
}
