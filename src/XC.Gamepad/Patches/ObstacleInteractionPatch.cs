#nullable enable
using HarmonyLib;
using XC.Gamepad.Core;

namespace XC.Gamepad.Patches
{
    /// <summary>
    /// Disables head-in-wall collision checks when trigger dodging is disabled in gamepad mode.
    /// Completely inert in VR or when <see cref="Config.GamepadConfig.MovePlayerWithTriggers"/> is enabled.
    /// </summary>
    [HarmonyPatch(typeof(PlayerHeadAndObstacleInteraction), "Update")]
    internal static class ObstacleInteractionPatch
    {
        private static bool Prefix()
        {
            GamepadRuntime? runtime = GamepadRuntime.Current;
            if (runtime != null && runtime.IsActive && runtime.IsInGameplay && !runtime.Config.MovePlayerWithTriggers)
            {
                return false;
            }

            return true;
        }
    }
}
