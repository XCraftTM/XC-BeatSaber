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

        /// <summary>Icon of the characteristic (Standard, One Saber, …), as in the game's song browser.</summary>
        public Sprite? CharacteristicIcon { get; set; }

        /// <summary>Notes per second over the whole song.</summary>
        public float Nps => DurationSec > 0f ? Notes / DurationSec : 0f;

        /// <summary>
        /// False when notes/walls/bombs are not known yet: custom levels only have them after
        /// the difficulty file was read (<see cref="ILevelCountsSource"/>).
        /// </summary>
        public bool HasCounts => Notes > 0 || Walls > 0 || Bombs > 0;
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
    }
}
