#nullable enable
namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>Object counts of one difficulty, read from its beatmap file.</summary>
    internal sealed class LevelCounts
    {
        public int Notes { get; set; }
        public int Walls { get; set; }
        public int Bombs { get; set; }
    }
}