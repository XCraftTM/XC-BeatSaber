#nullable enable
namespace XC.Protocol.Models
{
    /// <summary>Who chooses the next level in a custom room.</summary>
    /// <remarks>Serialized as one byte. Never renumber existing values.</remarks>
    public enum SongPickMode : byte
    {
        /// <summary>The host picks (default).</summary>
        HostPicks = 0,

        /// <summary>The most suggested level wins when the host starts (host's choice counts as one vote).</summary>
        Vote = 1,

        /// <summary>Players take turns in join order, one round each.</summary>
        RoundRobin = 2,

        /// <summary>A random player picks each round.</summary>
        RandomPlayer = 3,
    }
}
