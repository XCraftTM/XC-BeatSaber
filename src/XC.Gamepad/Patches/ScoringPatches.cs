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
        private const float DefaultSaberZ = 0.30f;
        private const float BladeMidLength = 0.55f;

        private static readonly FieldInfo? BeforeCutRatingField =
            AccessTools.Field(typeof(SaberSwingRatingCounter), "_beforeCutRating");
        private static readonly FieldInfo? AfterCutRatingField =
            AccessTools.Field(typeof(SaberSwingRatingCounter), "_afterCutRating");
        private static readonly FieldInfo? NoteJumpStartPosField =
            AccessTools.Field(typeof(NoteJump), "_startPos");
        private static readonly FieldInfo? NoteJumpEndPosField =
            AccessTools.Field(typeof(NoteJump), "_endPos");
        private static readonly FieldInfo? NoteJumpDurationField =
            AccessTools.Field(typeof(NoteJump), "_jumpDuration");

        private static float _lastNoteSpeedZ = 16f;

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

                NoteJump? jump = __instance.GetComponent<NoteJump>();
                if (jump != null
                    && NoteJumpStartPosField != null
                    && NoteJumpEndPosField != null
                    && NoteJumpDurationField != null)
                {
                    float duration = (float)NoteJumpDurationField.GetValue(jump);
                    if (duration > 0.01f)
                    {
                        Vector3 startPos = (Vector3)NoteJumpStartPosField.GetValue(jump);
                        Vector3 endPos = (Vector3)NoteJumpEndPosField.GetValue(jump);
                        float speed = Mathf.Abs(startPos.z - endPos.z) / duration;
                        if (speed > 1f && speed < 60f)
                        {
                            _lastNoteSpeedZ = speed;
                        }
                    }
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
                float idealCutZ = Mathf.Max(0.25f, DefaultSaberZ + runtime.Config.SaberZOffset + BladeMidLength);
                float adjustedDev = GamepadMath.CompensateCutTimeDeviation(
                    ____noteCutInfo.timeDeviation,
                    idealCutZ,
                    _lastNoteSpeedZ);
                float timingRating = GamepadMath.ComputeTimingSwingRating(
                    adjustedDev,
                    isAnyDirectionNote: isAnyDir,
                    triggersEnabled: runtime.Config.MovePlayerWithTriggers);

                // Never downgrade a player's real physical 100°/60° swing rating; boost with fair timing only when higher.
                float mergedBefore = Mathf.Clamp01(Mathf.Max(____saberSwingRatingCounter.beforeCutRating, timingRating));
                float mergedAfter = Mathf.Clamp01(Mathf.Max(____saberSwingRatingCounter.afterCutRating, timingRating));
                BeforeCutRatingField?.SetValue(____saberSwingRatingCounter, mergedBefore);
                AfterCutRatingField?.SetValue(____saberSwingRatingCounter, mergedAfter);
            }
        }
    }
}
