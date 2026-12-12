#nullable enable
using System.Collections.Generic;
using System.Linq;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;
using XC.Core.Config;
using XC.Multiplayer.Config;
using XC.Multiplayer.Session;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// XC Multiplayer settings, shown left of the multiplayer mode selection or opened from
    /// the XC Settings menu button inside a lobby. Every change is saved right away.
    /// </summary>
    [ViewDefinition("XC.Multiplayer.UI.MultiplayerSettingsView.bsml")]
    internal sealed class MultiplayerSettingsViewController : BSMLAutomaticViewController
    {
        private const float PercentPerUnit = 100f;
        private static readonly string[] SpectateViewLabels = { "Right", "Left", "Back", "POV" };

        private MultiplayerSession _session = null!;

        [Inject]
        public void Construct(MultiplayerSession session) => _session = session;

        [UIValue("replace-online")]
        public bool ReplaceOnline
        {
            get => _session.Config.ReplaceOnlineButton;
            set => Change(() => _session.Config.ReplaceOnlineButton = value);
        }

        [UIValue("show-avatars")]
        public bool ShowAvatars
        {
            get => _session.Config.ShowAvatars;
            set => Change(() => _session.Config.ShowAvatars = value);
        }

        [UIValue("show-notes")]
        public bool ShowNotes
        {
            get => _session.Config.ShowOtherPlayersNotes;
            set => Change(() => _session.Config.ShowOtherPlayersNotes = value);
        }

        [UIValue("music-volume")]
        public int MusicVolume
        {
            get => (int)(_session.Config.LobbyMusicVolume * PercentPerUnit + 0.5f);
            set => Change(() => _session.Config.LobbyMusicVolume = value / PercentPerUnit);
        }

        [UIValue("spectate-view-options")]
        public List<object> SpectateViewOptions => SpectateViewLabels.Cast<object>().ToList();

        [UIValue("spectate-view")]
        public string SpectateView
        {
            get => _session.Config.SpectateView switch
            {
                SpectateViewMode.FromLeft => SpectateViewLabels[1],
                SpectateViewMode.Behind => SpectateViewLabels[2],
                SpectateViewMode.Pov => SpectateViewLabels[3],
                _ => SpectateViewLabels[0],
            };
            set => Change(() => _session.Config.SpectateView = value == SpectateViewLabels[1]
                ? SpectateViewMode.FromLeft
                : value == SpectateViewLabels[2]
                    ? SpectateViewMode.Behind
                    : value == SpectateViewLabels[3]
                        ? SpectateViewMode.Pov
                        : SpectateViewMode.FromRight);
        }

        [UIValue("hide-spectate-avatars")]
        public bool HideSpectateAvatars
        {
            get => _session.Config.HideSpectateAvatars;
            set => Change(() => _session.Config.HideSpectateAvatars = value);
        }

        [UIValue("protocol-options")]
        public List<object> ProtocolOptions => ServerUrlParts.Protocols.Cast<object>().ToList();

        [UIValue("server-protocol")]
        public string ServerProtocol
        {
            get => ServerUrlParts.Parse(_session.Config.ServerUrl).Protocol;
            set
            {
                (_, string host, string port) = ServerUrlParts.Parse(_session.Config.ServerUrl);
                UpdateServerUrl(value, host, port);
            }
        }

        [UIValue("server-host")]
        public string ServerHost
        {
            get => ServerUrlParts.Parse(_session.Config.ServerUrl).Host;
            set
            {
                (string protocol, _, string port) = ServerUrlParts.Parse(_session.Config.ServerUrl);
                UpdateServerUrl(protocol, value, port);
            }
        }

        [UIValue("server-port")]
        public string ServerPort
        {
            get => ServerUrlParts.Parse(_session.Config.ServerUrl).Port;
            set
            {
                (string protocol, string host, _) = ServerUrlParts.Parse(_session.Config.ServerUrl);
                UpdateServerUrl(protocol, host, value);
            }
        }

        [UIAction("format-percent")]
        private string FormatPercent(int percent) => percent == 0 ? "Off" : $"{percent} %";

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            RefreshBindings();
        }

        private void UpdateServerUrl(string protocol, string host, string port)
        {
            Change(() => _session.Config.ServerUrl = ServerUrlParts.Combine(protocol, host, port));
            NotifyPropertyChanged(nameof(ServerProtocol));
            NotifyPropertyChanged(nameof(ServerHost));
            NotifyPropertyChanged(nameof(ServerPort));
        }

        private void RefreshBindings()
        {
            NotifyPropertyChanged(nameof(ReplaceOnline));
            NotifyPropertyChanged(nameof(ShowAvatars));
            NotifyPropertyChanged(nameof(ShowNotes));
            NotifyPropertyChanged(nameof(MusicVolume));
            NotifyPropertyChanged(nameof(SpectateView));
            NotifyPropertyChanged(nameof(HideSpectateAvatars));
            NotifyPropertyChanged(nameof(ServerProtocol));
            NotifyPropertyChanged(nameof(ServerHost));
            NotifyPropertyChanged(nameof(ServerPort));
        }

        private void Change(System.Action change)
        {
            change();
            _session.SaveConfig();
        }
    }
}
