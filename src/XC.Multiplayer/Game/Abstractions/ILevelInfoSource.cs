#nullable enable
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>Details of one difficulty of an installed level, for the lobby's song card.</summary>
    internal sealed class LevelDetails
    {
        public string SongName { get; set; } = string.Empty;
        public string SongSubName { get; set; } = string.Empty;
        public string Author { get; set; } = string.Empty;
        public string Mappers { get; set; } = string.Empty;
        public float DurationSec { get; set; }
        public float Bpm { get; set; }
        public int Notes { get; set; }
        public int Walls { get; set; }
        public int Bombs { get; set; }
        public float Njs { get; set; }
        public float Offset { get; set; }

        /// <summary>Notes per second over the whole song.</summary>
        public float Nps => DurationSec > 0f ? Notes / DurationSec : 0f;
    }

    /// <summary>Reads level data without loading the beatmap (game-version specific).</summary>
    internal interface ILevelInfoSource
    {
        /// <summary>Details of the level's difficulty, or null if the level is not installed.</summary>
        LevelDetails? Get(LevelRef level);

        /// <summary>Difficulties the level has for this characteristic (empty if not installed).</summary>
        IReadOnlyList<Difficulty> Difficulties(string levelId, string characteristic);

        /// <summary>Cover image, or null.</summary>
        Task<Sprite?> GetCoverAsync(string levelId);

        /// <summary>SongCore mod capabilities required to play this difficulty (empty if none or not installed).</summary>
        IReadOnlyList<string> RequiredCapabilities(LevelRef level);

        /// <summary>Subset of <paramref name="required"/> that is not currently installed on this client.</summary>
        IReadOnlyList<string> MissingCapabilities(IReadOnlyList<string> required);
    }
}
