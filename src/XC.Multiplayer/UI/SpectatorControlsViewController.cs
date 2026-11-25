#nullable enable
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;
using XC.Multiplayer.Session;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>Floating panel in a spectated level: who is watched, previous/next player (#3).</summary>
    [ViewDefinition("XC.Multiplayer.UI.SpectatorControlsView.bsml")]
    internal sealed class SpectatorControlsViewController : BSMLAutomaticViewController
    {
        private MultiplayerSession _session = null!;

        [Inject]
        public void Construct(MultiplayerSession session)
        {
            _session = session;
            _session.Changed += () => NotifyPropertyChanged(nameof(TargetText));
        }

        [UIValue("target-text")]
        public string TargetText => _session.Round?.IsSpectating == true && _session.Room != null
            ? $"Spectating <color=#00E5FF>{_session.Room.NameOf(_session.Round.SpectateTargetId)}</color>"
            : string.Empty;

        [UIAction("previous")]
        private void Previous() => _session.CycleSpectateTarget(-1);

        [UIAction("next")]
        private void Next() => _session.CycleSpectateTarget(1);
    }
}
