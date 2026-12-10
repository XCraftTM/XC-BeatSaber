#nullable enable
using System.Linq;
using System.Text;
using XC.Multiplayer.Session;
using XC.Multiplayer.UI;
using XC.Protocol.Models;

namespace XC.Multiplayer.Gameplay
{
    /// <summary>
    /// Text of the live ranking (rank, name, score, accuracy, combo), shared by the floating
    /// scoreboard and the Counters+ counter.
    /// </summary>
    internal static class LiveRanking
    {
        private const int MaxPlayerNameChars = 16;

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

    /// <summary>
    /// Whether another display (the Counters+ counter) shows the live ranking in this level,
    /// so the floating scoreboard stays hidden.
    /// </summary>
    internal sealed class LiveRankingDisplays
    {
        public bool CounterActive { get; set; }
    }
}
