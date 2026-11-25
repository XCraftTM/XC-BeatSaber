#nullable enable
namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>The "Ready, Set, Go" countdown shown in the level right before the synchronized start.</summary>
    internal interface IStartCountdown
    {
        /// <summary>Shows the countdown; "Go" appears after <paramref name="seconds"/>.</summary>
        void Show(float seconds);
    }
}
