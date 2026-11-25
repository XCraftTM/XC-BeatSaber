#nullable enable
namespace XC.Protocol.Models
{
    /// <summary>Where a room is on its way from "Start" to loading the level.</summary>
    /// <remarks>Serialized as one byte. Never renumber existing values.</remarks>
    public enum StartStage : byte
    {
        /// <summary>No start pending.</summary>
        None = 0,

        /// <summary>Players without the map download it; the server waits (with a deadline).</summary>
        WaitingForMaps = 1,

        /// <summary>Final lobby countdown: leaving and unready are blocked.</summary>
        Countdown = 2,
    }
}
