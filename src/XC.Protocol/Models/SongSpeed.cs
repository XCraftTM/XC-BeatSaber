#nullable enable
namespace XC.Protocol.Models
{
    /// <summary>Song speed modifier.</summary>
    /// <remarks>Serialized as one byte. Never renumber existing values.</remarks>
    public enum SongSpeed : byte
    {
        /// <summary>Normal speed.</summary>
        Normal = 0,

        /// <summary>Faster song.</summary>
        Faster = 1,

        /// <summary>Slower song.</summary>
        Slower = 2,

        /// <summary>Super fast song.</summary>
        SuperFast = 3
    }
}
