#nullable enable
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using XC.Gamepad.Core;
using XC.Gamepad.Math;

namespace XC.Gamepad.Patches
{
    /// <summary>
    /// Controllable-compatible timing-based scoring for XC.Gamepad:
    /// - Aligns <c>GameNoteController</c> cut point during <c>HandleCut</c> so <c>NoteCutInfo.cutDistanceToCenter</c>
    ///   is recorded consistently by both Beat Saber and BeatLeader's <c>.bsor</c> replay recorder.
    /// - Writes the timing-based swing rating directly to <see cref="SaberSwingRatingCounter"/> before
    ///   <see cref="CutScoreBuffer"/> refreshes scores, ensuring 100% score consistency with BeatLeader's
    ///   server-side replay verification on <c>-XC_Gamepad</c> custom leaderboards.
    /// Completely inert when running in VR or when timing scoring is disabled.
    /// </summary>
    internal static class ScoringPatches
    {
        private static readonly FieldInfo? BeforeCutRatingField =
            AccessTools.Field(typeof(SaberSwingRatingCounter), "_beforeCutRating");
        private static readonly FieldInfo? AfterCutRatingField =
            AccessTools.Field(typeof(SaberSwingRatingCounter), "_afterCutRating");

        [HarmonyPatch(typeof(GameNoteController), "HandleCut")]
        internal static class HandleCutPatch
        {
            private static void Prefix(GameNoteController __instance, Vector3 cutPoint, out Vector3 __state)
            {
                __state = __instance.noteTransform != null ? __instance.noteTransform.position : Vector3.zero;
                GamepadRuntime? runtime = GamepadRuntime.Current;
                if (runtime == null
                    || !runtime.IsActive
                    || !runtime.IsInGameplay
                    || !runtime.Config.UseTimingScoring
                    || __instance.noteTransform == null)
                {
                    return;
                }

                __instance.noteTransform.position = cutPoint;
            }

            private static void Postfix(GameNoteController __instance, Vector3 __state)
            {
                GamepadRuntime? runtime = GamepadRuntime.Current;
                if (runtime == null
                    || !runtime.IsActive
                    || !runtime.IsInGameplay
                    || !runtime.Config.UseTimingScoring
                    || __instance.noteTransform == null)
                {
                    return;
                }

                __instance.noteTransform.position = __state;
            }
        }

        [HarmonyPatch(typeof(CutScoreBuffer), "RefreshScores")]
        internal static class RefreshScoresPatch
        {
            private static void Prefix(
                SaberSwingRatingCounter ____saberSwingRatingCounter,
                in NoteCutInfo ____noteCutInfo)
            {
                GamepadRuntime? runtime = GamepadRuntime.Current;
                if (runtime == null
                    || !runtime.IsActive
                    || !runtime.IsInGameplay
                    || !runtime.Config.UseTimingScoring)
                {
                    return;
                }

                if (!____noteCutInfo.allIsOK || ____saberSwingRatingCounter == null || ____noteCutInfo.noteData == null)
                {
                    return;
                }

                NoteCutDirection dir = ____noteCutInfo.noteData.cutDirection;
                bool isAnyDir = dir == NoteCutDirection.Any || dir == NoteCutDirection.None;
                float rating = GamepadMath.ComputeTimingSwingRating(
                    ____noteCutInfo.timeDeviation,
                    isAnyDirectionNote: isAnyDir,
                    triggersEnabled: runtime.Config.MovePlayerWithTriggers);

                BeforeCutRatingField?.SetValue(____saberSwingRatingCounter, rating);
                AfterCutRatingField?.SetValue(____saberSwingRatingCounter, rating);
            }
        }
    }
}
