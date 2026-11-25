#nullable enable
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;
using XC.Multiplayer.Session;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// XC Multiplayer settings, shown left of the multiplayer mode selection (where the
    /// vanilla game has no panel). Every change is saved right away.
    /// </summary>
    [ViewDefinition("XC.Multiplayer.UI.MultiplayerSettingsView.bsml")]
    internal sealed class MultiplayerSettingsViewController : BSMLAutomaticViewController
    {
        private const float PercentPerUnit = 100f;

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

        [UIValue("server-url")]
        public string ServerUrl
        {
            get => _session.Config.ServerUrl;
            set => Change(() => _session.Config.ServerUrl = value.Trim());
        }

        [UIAction("format-percent")]
        private string FormatPercent(int percent) => percent == 0 ? "Off" : $"{percent} %";

        private void Change(System.Action change)
        {
            change();
            _session.SaveConfig();
        }
    }
}
