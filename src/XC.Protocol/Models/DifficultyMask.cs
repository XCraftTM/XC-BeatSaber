#nullable enable
using System;

namespace XC.Protocol.Models
{
    /// <summary>Set of difficulties (Quick Play filter). Serialized as one byte.</summary>
    [Flags]
    public enum DifficultyMask : byte
    {
        /// <summary>No difficulty.</summary>
        None = 0,

        /// <summary>Easy.</summary>
        Easy = 1 << 0,

        /// <summary>Normal.</summary>
        Normal = 1 << 1,

        /// <summary>Hard.</summary>
        Hard = 1 << 2,

        /// <summary>Expert.</summary>
        Expert = 1 << 3,

        /// <summary>Expert+.</summary>
        ExpertPlus = 1 << 4,

        /// <summary>Every difficulty.</summary>
        All = Easy | Normal | Hard | Expert | ExpertPlus,
    }

    /// <summary>Helpers for <see cref="DifficultyMask"/>.</summary>
    public static class DifficultyMaskExtensions
    {
        /// <summary>True if <paramref name="difficulty"/> is part of the mask.</summary>
        public static bool Contains(this DifficultyMask mask, Difficulty difficulty) =>
            (mask & (DifficultyMask)(1 << (int)difficulty)) != 0;
    }
}
