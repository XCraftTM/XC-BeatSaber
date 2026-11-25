#nullable enable
using System;
using System.Linq;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Parser;
using BeatSaberMarkupLanguage.ViewControllers;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// Bottom bar of the lobby (the vanilla lobby has no place for these): room code,
    /// connection, jump in (#6), room settings and rules (#5, host), leave.
    /// </summary>
    [ViewDefinition("XC.Multiplayer.UI.LobbyInfoView.bsml")]
    internal sealed class LobbyInfoViewController : BSMLAutomaticViewController
    {
        private static readonly string[] BoundProperties =
        {
            nameof(CodeText), nameof(StatusText), nameof(CanJoinRound), nameof(IsHost),
            nameof(ResultsTimeout), nameof(AllowSubmission), nameof(ForbiddenMods),
        };

        private MultiplayerSession _session = null!;

        [UIParams]
        private BSMLParserParams _parserParams = null!;

        /// <summary>Raised when the player pressed "Leave".</summary>
        public event Action? LeaveRequested;

        [Inject]
        public void Construct(MultiplayerSession session) => _session = session;

        [UIValue("code-text")]
        public string CodeText => _session.Room == null ? string.Empty : $"<color=#00E5FF>{_session.Room.Code}</color>";

        [UIValue("status-text")]
        public string StatusText => _session.Connection == null ? string.Empty
            : $"Room code · ping {_session.Connection.PingMs} ms · clock ±{_session.Connection.Clock.SpreadMs} ms";

        [UIValue("can-join-round")]
        public bool CanJoinRound => _session.Room?.Phase == RoomPhase.Playing && _session.Round == null;

        [UIValue("is-host")]
        public bool IsHost => _session.Room?.IsHost == true;

        [UIValue("results-timeout")]
        public int ResultsTimeout
        {
            get => _session.Room?.Settings.ResultsTimeoutSec ?? RoomSettings.DefaultResultsTimeoutSec;
            set => ChangeSettings(s => s.ResultsTimeoutSec = (ushort)value);
        }

        [UIValue("allow-submission")]
        public bool AllowSubmission
        {
            get => _session.Room?.Settings.AllowScoreSubmission ?? false;
            set => ChangeSettings(s => s.AllowScoreSubmission = value);
        }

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

        /// <summary>Re-reads all bound values (call on room changes).</summary>
        public void Refresh()
        {
            foreach (string property in BoundProperties)
            {
                NotifyPropertyChanged(property);
            }
        }

        [UIAction("join-round")]
        private void JoinRound() => _session.JoinRound();

        [UIAction("spectate")]
        private void Spectate() => _session.Spectate();

        [UIAction("open-settings")]
        private void OpenSettings() => _parserParams.EmitEvent("show-settings");

        [UIAction("leave")]
        private void Leave() => LeaveRequested?.Invoke();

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
    }
}
