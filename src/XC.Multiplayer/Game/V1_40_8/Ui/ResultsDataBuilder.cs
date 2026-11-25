#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using XC.Protocol.Models;
using XC.Protocol.Packets.Gameplay;

namespace XC.Multiplayer.Game.V1_40_8.Ui
{
    /// <summary>
    /// Turns our ResultsPacket into the game's MultiplayerResultsData so the vanilla
    /// results screen can show it.
    /// </summary>
    /// <remarks>
    /// The public constructor needs the vanilla IMultiplayerSessionManager, so the object
    /// is created uninitialized and its four private fields are set by reflection.
    /// Verified: 1.40.8 (DataModels/MultiplayerResultsData: _gameId, _localPlayerResultData,
    /// _otherPlayersData, _allPlayersSortedData). On update: check these field names.
    /// </remarks>
    internal static class ResultsDataBuilder
    {
        private const int BasisPointsPerPercent = 100;

        public static MultiplayerResultsData Build(ResultsPacket results, int localPlayerId)
        {
            List<MultiplayerPlayerResultsData> all = results.Results.Select((r, index) =>
                new MultiplayerPlayerResultsData(
                    new XcConnectedPlayer(r.PlayerId, r.PlayerName, r.PlayerId == localPlayerId, false, index),
                    ToCompletion(r))).ToList();

            var data = (MultiplayerResultsData)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(MultiplayerResultsData));
            SetField(data, "_gameId", "xc");
            SetField(data, "_localPlayerResultData", all.FirstOrDefault(p => p.connectedPlayer.isMe) ?? all.First());
            SetField(data, "_otherPlayersData", (IReadOnlyList<MultiplayerPlayerResultsData>)all.Where(p => !p.connectedPlayer.isMe).ToList());
            SetField(data, "_allPlayersSortedData", (IReadOnlyList<MultiplayerPlayerResultsData>)all);
            return data;
        }

        private static MultiplayerLevelCompletionResults ToCompletion(PlayerResult r)
        {
            bool finished = r.EndReason != LevelEndReason.DidNotFinish;
            var endState = r.EndReason switch
            {
                LevelEndReason.Cleared => LevelCompletionResults.LevelEndStateType.Cleared,
                LevelEndReason.Failed => LevelCompletionResults.LevelEndStateType.Failed,
                _ => LevelCompletionResults.LevelEndStateType.Incomplete,
            };
            var endAction = r.EndReason == LevelEndReason.Quit ? LevelCompletionResults.LevelEndAction.Quit : LevelCompletionResults.LevelEndAction.None;
            var completion = new LevelCompletionResults(
                new GameplayModifiers(), r.Score, r.Score, RankFor(r.AccuracyBasisPoints / (float)BasisPointsPerPercent), r.Misses == 0 && finished,
                0f, 0f, 0f, 0f, endState, endAction, finished ? 1f : 0f,
                0, 0, r.Misses, 0, 0, 0, 0, 0, 0f, 0f, r.MaxCombo, 0f, false);

            MultiplayerLevelCompletionResults.MultiplayerPlayerLevelEndReason reason = r.EndReason switch
            {
                LevelEndReason.Cleared => MultiplayerLevelCompletionResults.MultiplayerPlayerLevelEndReason.Cleared,
                LevelEndReason.Failed => MultiplayerLevelCompletionResults.MultiplayerPlayerLevelEndReason.Failed,
                LevelEndReason.Quit => MultiplayerLevelCompletionResults.MultiplayerPlayerLevelEndReason.Quit,
                _ => MultiplayerLevelCompletionResults.MultiplayerPlayerLevelEndReason.WasInactive,
            };
            return new MultiplayerLevelCompletionResults(
                finished ? MultiplayerLevelCompletionResults.MultiplayerPlayerLevelEndState.SongFinished
                         : MultiplayerLevelCompletionResults.MultiplayerPlayerLevelEndState.NotFinished,
                reason, completion);
        }

        /// <summary>Rank thresholds as in the game's results (percent of max score).</summary>
        private static RankModel.Rank RankFor(float accuracyPercent) => accuracyPercent switch
        {
            >= 90f => RankModel.Rank.SS,
            >= 80f => RankModel.Rank.S,
            >= 65f => RankModel.Rank.A,
            >= 50f => RankModel.Rank.B,
            >= 35f => RankModel.Rank.C,
            >= 20f => RankModel.Rank.D,
            _ => RankModel.Rank.E,
        };

        private static void SetField(object target, string name, object value)
        {
            FieldInfo field = typeof(MultiplayerResultsData).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new System.MissingFieldException($"MultiplayerResultsData.{name} not found (game update?)");
            field.SetValue(target, value);
        }
    }
}
