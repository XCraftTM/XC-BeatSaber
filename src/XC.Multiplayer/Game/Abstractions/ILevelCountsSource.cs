#nullable enable
using System.Threading.Tasks;
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>
    /// Counts notes, walls and bombs by reading the difficulty file, like the game's song browser
    /// (game-version specific, menu only: needs the game's level loaders).
    /// </summary>
    internal interface ILevelCountsSource
    {
        /// <summary>Counts of the difficulty, or null if the level is not installed or cannot be read.</summary>
        Task<LevelCounts?> LoadAsync(LevelRef level);
    }
}