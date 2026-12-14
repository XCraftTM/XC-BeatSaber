#nullable enable
using HarmonyLib;
using XC.Gamepad.Core;
using XC.Gamepad.Math;

namespace XC.Gamepad.Patches
{
    /// <summary>
    /// Awards timing-based accuracy (0..15) and full pre/post swing score on good cuts
    /// when <see cref="Config.GamepadConfig.UseTimingScoring"/> is enabled in gamepad mode.
    /// Bad cuts, wrong colors, and bombs are unaffected; completely inert in VR.
    /// </summary>
    [HarmonyPatch(typeof(CutScoreBuffer))]
    internal static class ScoringPatches
    {
        [HarmonyPatch(nameof(CutScoreBuffer.Init))]
        [HarmonyPostfix]
        private static void InitPostfix(
            in NoteCutInfo noteCutInfo,
            ScoreModel.NoteScoreDefinition ____noteScoreDefinition,
            ref int ____centerDistanceCutScore,
            ref int ____beforeCutScore,
            ref int ____afterCutScore)
        {
            GamepadRuntime? runtime = GamepadRuntime.Current;
            if (runtime == null || !runtime.IsActive || !runtime.IsInGameplay || !runtime.Config.UseTimingScoring)
            {
                return;
            }

            if (!noteCutInfo.allIsOK || ____noteScoreDefinition == null)
            {
                return;
            }

            if (____noteScoreDefinition.maxCenterDistanceCutScore > 0)
            {
                ____centerDistanceCutScore = GamepadMath.ComputeTimingAccuracyScore(
                    noteCutInfo.timeDeviation,
                    ____noteScoreDefinition.maxCenterDistanceCutScore);
            }

            if (____noteScoreDefinition.maxBeforeCutScore > 0)
            {
                ____beforeCutScore = ____noteScoreDefinition.maxBeforeCutScore;
            }

            if (____noteScoreDefinition.maxAfterCutScore > 0)
            {
                ____afterCutScore = ____noteScoreDefinition.maxAfterCutScore;
            }
        }

        [HarmonyPatch("RefreshScores")]
        [HarmonyPostfix]
        private static void RefreshScoresPostfix(
            in NoteCutInfo ____noteCutInfo,
            ScoreModel.NoteScoreDefinition ____noteScoreDefinition,
            ref int ____beforeCutScore,
            ref int ____afterCutScore)
        {
            GamepadRuntime? runtime = GamepadRuntime.Current;
            if (runtime == null || !runtime.IsActive || !runtime.IsInGameplay || !runtime.Config.UseTimingScoring)
            {
                return;
            }

            if (!____noteCutInfo.allIsOK || ____noteScoreDefinition == null)
            {
                return;
            }

            if (____noteScoreDefinition.maxBeforeCutScore > 0)
            {
                ____beforeCutScore = ____noteScoreDefinition.maxBeforeCutScore;
            }

            if (____noteScoreDefinition.maxAfterCutScore > 0)
            {
                ____afterCutScore = ____noteScoreDefinition.maxAfterCutScore;
            }
        }
    }
}
