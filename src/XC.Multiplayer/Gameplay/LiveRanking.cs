#nullable enable
using System.Linq;
using System.Text;
using XC.Multiplayer.Session;
using XC.Multiplayer.UI;
using XC.Protocol.Models;

namespace XC.Multiplayer.Gameplay
{
    /// <summary>
    /// Text of the live ranking (rank, name, score, accuracy, combo) shown on the built-in
    /// floating scoreboard and its in-menu placement preview.
    /// </summary>
    internal static class LiveRanking
    {
        private const int MaxPlayerNameChars = 16;

        /// <summary>Sample preview text shown while placing the scoreboard in Settings.</summary>
        public const string PreviewSampleText =
            "<color=#00E5FF>XC</color> Live <color=#8892A6>(Preview)</color>\n" +
            "1. <color=#00E5FF>You</color>  482910  96.4%  142x\n" +
            "2. Player2  461200  94.1%  98x\n" +
            "3. Player3  438540  91.8%  64x";

        public static string Build(MultiplayerSession session, bool withHeader)
        {
            RoomModel? room = session.Room;
            ActiveRound? round = session.Round;
            if (room == null || round == null)
            {
                return string.Empty;
            }

            var text = new StringBuilder(withHeader ? "<color=#00E5FF>XC</color> Live\n" : string.Empty);
            var rows = round.Participants
                .Select(id => (Id: id, Score: id == room.LocalPlayerId ? round.LastScore : room.LiveScores.TryGetValue(id, out ScoreSnapshot? s) ? s : null))
                .OrderByDescending(r => r.Score?.Score ?? -1)
                .Select((r, index) => (Rank: index + 1, r.Id, r.Score));
            foreach ((int rank, int id, ScoreSnapshot? score) in rows)
            {
                bool highlight = id == room.LocalPlayerId || (round.IsSpectating && id == round.SpectateTargetId);
                string rawName = room.NameOf(id);
                if (rawName.Length > MaxPlayerNameChars)
                {
                    rawName = rawName.Substring(0, MaxPlayerNameChars - 1) + "…";
                }

                string safeName = TextSanitizer.EscapeRichText(rawName);
                string name = highlight ? $"<color=#00E5FF>{safeName}</color>" : safeName;
                string values = score == null ? "–" : $"{score.Score}  {score.AccuracyBasisPoints / 100f:F1}%  {score.Combo}x";
                text.AppendLine($"{rank}. {name}  {values}");
            }

            return text.ToString();
        }
    }
}
