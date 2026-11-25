#nullable enable
namespace XC.Protocol.Models
{
    /// <summary>Platform the player's user id belongs to.</summary>
    /// <remarks>Serialized as one byte. Never renumber existing values.</remarks>
    public enum Platform : byte
    {
        /// <summary>Unknown or not reported.</summary>
        Unknown = 0,

        /// <summary>Steam (user id = SteamID64).</summary>
        Steam = 1,

        /// <summary>Oculus / Meta PC store.</summary>
        Oculus = 2
    }
}
