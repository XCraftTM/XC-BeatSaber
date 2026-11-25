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
            nameof(RoomText), nameof(PlayersText), nameof(SelectionText), nameof(IsHost), nameof(ReadyText),
            nameof(ResultsTimeout), nameof(AllowSubmission), nameof(CanJoinRound), nameof(ForbiddenMods), nameof(RulesText),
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

        /// <summary>Host setting: how long the server waits for others after the first result.</summary>
        [UIValue("results-timeout")]
        public int ResultsTimeout
        {
            get => _session.Room?.Settings.ResultsTimeoutSec ?? RoomSettings.DefaultResultsTimeoutSec;
            set => ChangeSettings(s => s.ResultsTimeoutSec = (ushort)value);
        }

        /// <summary>Host setting (E4): whether leaderboard mods may upload scores of rounds.</summary>
        [UIValue("allow-submission")]
        public bool AllowSubmission
        {
            get => _session.Room?.Settings.AllowScoreSubmission ?? false;
            set => ChangeSettings(s => s.AllowScoreSubmission = value);
        }

        /// <summary>Host setting (#5): forbidden BSIPA plugin ids, comma separated.</summary>
        [UIValue("forbidden-mods")]
        public string ForbiddenMods
        {
            get => string.Join(", ", _session.Room?.ForbiddenModIds ?? Array.Empty<string>());
            set
            {
                if (IsHost)
                {
                    _session.UpdateRules(value.Split(',').Select(id => id.Trim()).Where(id => id.Length > 0));
                }
            }
        }

        [UIValue("rules-text")]
        public string RulesText => _session.Room?.ForbiddenModIds.Count > 0
            ? $"<color=#9AA5AD>Forbidden mods: {string.Join(", ", _session.Room.ForbiddenModIds)}</color>"
            : string.Empty;

        /// <summary>A round is running without us: offer to jump in (#6).</summary>
        [UIValue("can-join-round")]
        public bool CanJoinRound => _session.Room?.Phase == RoomPhase.Playing && _session.Round == null;

        [UIAction("join-round")]
        private void JoinRound() => _session.JoinRound();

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

        private void ChangeSettings(Action<RoomSettings> change)
        {
            RoomSettings? current = _session.Room?.Settings;
            if (current == null || !IsHost)
            {
                return;
            }

            var updated = new RoomSettings
            {
                MaxPlayers = current.MaxPlayers,
                ResultsTimeoutSec = current.ResultsTimeoutSec,
                AllowScoreSubmission = current.AllowScoreSubmission,
            };
            change(updated);
            if (updated.ResultsTimeoutSec != current.ResultsTimeoutSec || updated.AllowScoreSubmission != current.AllowScoreSubmission)
            {
                _session.UpdateSettings(updated);
            }
        }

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
                string rules = room.ViolatesRules(player.Info.PlayerId) ? " · <color=#FF5A5A>forbidden mods</color>" : string.Empty;
                string ready = player.IsReady ? "<color=#00E5FF>ready</color>" : "not ready";
                string score = room.LiveScores.TryGetValue(player.Info.PlayerId, out ScoreSnapshot? s)
                    ? $" · {s.Score} ({s.AccuracyBasisPoints / 100f:F1}%)" : string.Empty;
                text.AppendLine($"{player.Info.Name}{host} · {ready} · map {player.MapAvailability}{rules}{score}");
            }

            return text.ToString();
        }
    }
}
