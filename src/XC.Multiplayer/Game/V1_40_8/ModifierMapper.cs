#nullable enable
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>Maps our <see cref="ModifierFlags"/> to the game's GameplayModifiers (game-hooks H2).</summary>
    internal static class ModifierMapper
    {
        public static GameplayModifiers ToGame(ModifierFlags flags, SongSpeed speed)
        {
            bool Has(ModifierFlags f) => (flags & f) != 0;
            return new GameplayModifiers(
                Has(ModifierFlags.BatteryEnergy) ? GameplayModifiers.EnergyType.Battery : GameplayModifiers.EnergyType.Bar,
                Has(ModifierFlags.NoFail),
                Has(ModifierFlags.InstaFail),
                false,
                Has(ModifierFlags.NoWalls) ? GameplayModifiers.EnabledObstacleType.NoObstacles : GameplayModifiers.EnabledObstacleType.All,
                Has(ModifierFlags.NoBombs),
                false,
                Has(ModifierFlags.StrictAngles),
                Has(ModifierFlags.DisappearingArrows),
                speed switch
                {
                    SongSpeed.Faster => GameplayModifiers.SongSpeed.Faster,
                    SongSpeed.Slower => GameplayModifiers.SongSpeed.Slower,
                    SongSpeed.SuperFast => GameplayModifiers.SongSpeed.SuperFast,
                    _ => GameplayModifiers.SongSpeed.Normal,
                },
                Has(ModifierFlags.NoArrows),
                Has(ModifierFlags.GhostNotes),
                Has(ModifierFlags.ProMode),
                Has(ModifierFlags.ZenMode),
                Has(ModifierFlags.SmallNotes));
        }
    }
}
