#nullable enable
namespace XC.Protocol.Models
{
    /// <summary>Beatmap difficulty. Values mirror the five vanilla difficulties but are our own type.</summary>
    /// <remarks>Serialized as one byte. Never renumber existing values.</remarks>
    public enum Difficulty : byte
    {
        /// <summary>Easy.</summary>
        Easy = 0,

        /// <summary>Normal.</summary>
        Normal = 1,

        /// <summary>Hard.</summary>
        Hard = 2,

        /// <summary>Expert.</summary>
        Expert = 3,

        /// <summary>Expert+.</summary>
        ExpertPlus = 4
    }
}
