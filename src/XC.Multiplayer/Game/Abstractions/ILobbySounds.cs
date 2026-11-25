#nullable enable
namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>Sounds of the vanilla multiplayer lobby.</summary>
    internal interface ILobbySounds
    {
        /// <summary>The gong that announces the start (final lobby countdown).</summary>
        void PlayStartGong();
    }
}
