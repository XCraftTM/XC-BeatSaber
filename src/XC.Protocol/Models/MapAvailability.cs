#nullable enable
namespace XC.Protocol.Models
{
    /// <summary>Whether a player has the selected level available locally and meets its mod requirements.</summary>
    /// <remarks>Serialized as one byte. Never renumber existing values.</remarks>
    public enum MapAvailability : byte
    {
        /// <summary>The client has not reported anything for the current selection yet.</summary>
        Unknown = 0,

        /// <summary>The client is downloading the level (e.g. from BeatSaver or map sharing).</summary>
        Downloading = 1,

        /// <summary>The level is installed and all required mod capabilities are present.</summary>
        Ready = 2,

        /// <summary>The level cannot be obtained (not on BeatSaver, DLC not owned, download failed).</summary>
        Unavailable = 3,

        /// <summary>The client is missing one or more required mod capabilities (e.g. Vivify, Chroma, Noodle Extensions, Mapping Extensions).</summary>
        MissingMods = 4,

        /// <summary>The client meets all mod requirements and can download the map when the round starts.</summary>
        NeedsDownload = 5
    }
}
