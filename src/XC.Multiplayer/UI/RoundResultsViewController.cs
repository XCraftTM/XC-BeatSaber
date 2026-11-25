#nullable enable
using System;
using System.Linq;
using System.Text;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;
using XC.Protocol.Models;
using XC.Protocol.Packets.Gameplay;

namespace XC.Multiplayer.UI
{
    /// <summary>Ranking of the last round (feature #2: one click back to the lobby).</summary>
    [ViewDefinition("XC.Multiplayer.UI.RoundResultsView.bsml")]
    internal sealed class RoundResultsViewController : BSMLAutomaticViewController
    {
        private ResultsPacket? _results;
        private string _songName = string.Empty;
        private int _localPlayerId;

        public event Action? BackRequested;

        [UIValue("song-text")]
        public string SongText => _songName;

        [UIValue("ranking-text")]
        public string RankingText => _results == null ? string.Empty : BuildRanking(_results, _localPlayerId);

        /// <summary>Sets what to show; call before presenting.</summary>
        public void Show(ResultsPacket results, string songName, int localPlayerId)
        {
            _results = results;
            _songName = songName;
            _localPlayerId = localPlayerId;
            NotifyPropertyChanged(nameof(SongText));
            NotifyPropertyChanged(nameof(RankingText));
        }

        [UIAction("back")]
        private void Back() => BackRequested?.Invoke();

        private static string BuildRanking(ResultsPacket results, int localPlayerId)
        {
            var text = new StringBuilder();
            foreach ((PlayerResult r, int index) in results.Results.Select((r, i) => (r, i)))
            {
                string name = r.PlayerId == localPlayerId ? $"<color=#00E5FF>{r.PlayerName}</color>" : r.PlayerName;
                string status = r.EndReason == LevelEndReason.Cleared ? string.Empty : $"  <color=#9AA5AD>({r.EndReason})</color>";
                text.AppendLine($"{index + 1}.  {name}   {r.Score}   {r.AccuracyBasisPoints / 100f:F2}%   {r.Misses} miss   {r.MaxCombo}x{status}");
            }

            return text.ToString();
        }
    }
}
