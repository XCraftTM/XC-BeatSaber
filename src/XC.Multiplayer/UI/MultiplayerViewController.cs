#nullable enable
using System;
using System.Linq;
using System.Text;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>Connect panel (offline) and lobby panel (in a room).</summary>
    [ViewDefinition("XC.Multiplayer.UI.MultiplayerView.bsml")]
    internal sealed class MultiplayerViewController : BSMLAutomaticViewController
    {
        private static readonly string[] BoundProperties =
        {
            nameof(StatusText), nameof(ErrorText), nameof(HasError), nameof(IsOffline), nameof(InRoom), nameof(ServerText),
            nameof(RoomText), nameof(PlayersText), nameof(SelectionText), nameof(IsHost), nameof(ReadyText), nameof(ResultsText),
        };

        private MultiplayerSession _session = null!;

        public event Action? PickLevelRequested;

        [Inject]
        public void Construct(MultiplayerSession session)
        {
            _session = session;
            _session.Changed += Refresh;
        }

        [UIValue("join-code")]
        public string JoinCode { get; set; } = string.Empty;

        [UIValue("status-text")]
        public string StatusText => _session.Status switch
        {
            SessionStatus.Offline => "Offline",
            SessionStatus.Connecting => "Connecting ...",
            _ => $"Connected · ping {_session.Connection?.PingMs ?? 0} ms · clock ±{_session.Connection?.Clock.SpreadMs ?? 0} ms",
        };

        [UIValue("error-text")]
        public string ErrorText => $"<color=#FF5A5A>{_session.LastError}</color>";

        [UIValue("has-error")]
        public bool HasError => !string.IsNullOrEmpty(_session.LastError);

        [UIValue("is-offline")]
        public bool IsOffline => _session.Status != SessionStatus.InRoom;

        [UIValue("in-room")]
        public bool InRoom => _session.Status == SessionStatus.InRoom;

        [UIValue("server-text")]
        public string ServerText => $"Server: {_session.Config.ServerUrl}";

        [UIValue("room-text")]
        public string RoomText => _session.Room == null ? string.Empty
            : $"Room <color=#00E5FF>{_session.Room.Code}</color> · {_session.Room.Phase}{(_session.Room.IsHost ? " · you are host" : string.Empty)}";

        [UIValue("players-text")]
        public string PlayersText => _session.Room == null ? string.Empty : BuildPlayerList(_session.Room);

        [UIValue("selection-text")]
        public string SelectionText => _session.Room?.Selection is LevelSelection s
            ? $"Song: {s.SongName} – {s.SongAuthor} [{s.Level.Difficulty}]{(s.Modifiers == ModifierFlags.None ? string.Empty : " · " + s.Modifiers)}"
            : "No song selected";

        [UIValue("is-host")]
        public bool IsHost => _session.Room?.IsHost == true;

        [UIValue("ready-text")]
        public string ReadyText => _session.Room?.LocalPlayer?.IsReady == true ? "Unready" : "Ready";

        [UIValue("results-text")]
        public string ResultsText => _session.Room?.LastResults is { } results && results.Results.Count > 0
            ? "Results:\n" + string.Join("\n", results.Results.Select((r, i) =>
                $"{i + 1}. {r.PlayerName}  {r.Score}  {r.AccuracyBasisPoints / 100f:F2}%  {r.Misses} miss  ({r.EndReason})"))
            : string.Empty;

        [UIAction("create-room")]
        private void CreateRoom() => _session.CreateRoom();

        [UIAction("join-room")]
        private void JoinRoom() => _session.JoinRoom(JoinCode);

        [UIAction("select-song")]
        private void SelectSong() => PickLevelRequested?.Invoke();

        [UIAction("toggle-ready")]
        private void ToggleReady() => _session.SetReady(_session.Room?.LocalPlayer?.IsReady != true);

        [UIAction("start")]
        private void StartRound() => _session.StartRound(force: false);

        [UIAction("force-start")]
        private void ForceStartRound() => _session.StartRound(force: true);

        [UIAction("leave")]
        private void Leave() => _session.Leave();

        private void Refresh()
        {
            foreach (string property in BoundProperties)
            {
                NotifyPropertyChanged(property);
            }
        }

        private static string BuildPlayerList(RoomModel room)
        {
            var text = new StringBuilder();
            foreach (RoomPlayer player in room.Players)
            {
                string host = player.Info.PlayerId == room.HostPlayerId ? " ★" : string.Empty;
                string ready = player.IsReady ? "<color=#00E5FF>ready</color>" : "not ready";
                string score = room.LiveScores.TryGetValue(player.Info.PlayerId, out ScoreSnapshot? s)
                    ? $" · {s.Score} ({s.AccuracyBasisPoints / 100f:F1}%)" : string.Empty;
                text.AppendLine($"{player.Info.Name}{host} · {ready} · map {player.MapAvailability}{score}");
            }

            return text.ToString();
        }
    }
}
