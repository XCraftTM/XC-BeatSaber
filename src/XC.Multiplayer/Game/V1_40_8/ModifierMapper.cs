#nullable enable
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>Maps our <see cref="ModifierFlags"/> to the game's GameplayModifiers (game-hooks H2).</summary>
    internal static class ModifierMapper
    {
        /// <summary>Maps the game's modifiers back to our flags (vanilla modifier screen → room).</summary>
        public static (ModifierFlags Flags, SongSpeed Speed) FromGame(GameplayModifiers m)
        {
            ModifierFlags flags = ModifierFlags.None;
            void Set(bool on, ModifierFlags f) => flags |= on ? f : ModifierFlags.None;
            Set(m.noFailOn0Energy, ModifierFlags.NoFail);
            Set(m.instaFail, ModifierFlags.InstaFail);
            Set(m.energyType == GameplayModifiers.EnergyType.Battery, ModifierFlags.BatteryEnergy);
            Set(m.noBombs, ModifierFlags.NoBombs);
            Set(m.enabledObstacleType == GameplayModifiers.EnabledObstacleType.NoObstacles, ModifierFlags.NoWalls);
            Set(m.noArrows, ModifierFlags.NoArrows);
            Set(m.ghostNotes, ModifierFlags.GhostNotes);
            Set(m.disappearingArrows, ModifierFlags.DisappearingArrows);
            Set(m.smallCubes, ModifierFlags.SmallNotes);
            Set(m.proMode, ModifierFlags.ProMode);
            Set(m.strictAngles, ModifierFlags.StrictAngles);
            Set(m.zenMode, ModifierFlags.ZenMode);
            SongSpeed speed = m.songSpeed switch
            {
                GameplayModifiers.SongSpeed.Faster => SongSpeed.Faster,
                GameplayModifiers.SongSpeed.Slower => SongSpeed.Slower,
                GameplayModifiers.SongSpeed.SuperFast => SongSpeed.SuperFast,
                _ => SongSpeed.Normal,
            };
            return (flags, speed);
        }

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
