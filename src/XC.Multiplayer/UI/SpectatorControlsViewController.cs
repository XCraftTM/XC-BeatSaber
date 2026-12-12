#nullable enable
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;
using XC.Multiplayer.Config;
using XC.Multiplayer.Session;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>Floating panel in a spectated level: who is watched, view angle, avatars toggle, previous/next player (#3).</summary>
    [ViewDefinition("XC.Multiplayer.UI.SpectatorControlsView.bsml")]
    internal sealed class SpectatorControlsViewController : BSMLAutomaticViewController
    {
        private MultiplayerSession _session = null!;

        [Inject]
        public void Construct(MultiplayerSession session) => _session = session;

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            _session.Changed -= OnSessionChanged;
            _session.Changed += OnSessionChanged;
            NotifyPropertyChanged(nameof(TargetText));
            NotifyPropertyChanged(nameof(ViewText));
            NotifyPropertyChanged(nameof(AvatarsText));
        }

        protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling)
        {
            if (_session != null)
            {
                _session.Changed -= OnSessionChanged;
            }

            base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
        }

        protected override void OnDestroy()
        {
            if (_session != null)
            {
                _session.Changed -= OnSessionChanged;
            }

            base.OnDestroy();
        }

        private void OnSessionChanged()
        {
            NotifyPropertyChanged(nameof(TargetText));
            NotifyPropertyChanged(nameof(ViewText));
            NotifyPropertyChanged(nameof(AvatarsText));
        }

        [UIValue("target-text")]
        public string TargetText => _session.Round?.IsSpectating == true && _session.Room != null
            ? $"Spectating <color=#00E5FF>{TextSanitizer.EscapeRichText(_session.Room.NameOf(_session.Round.SpectateTargetId))}</color>"
            : string.Empty;

        [UIValue("view-text")]
        public string ViewText => _session.Config.SpectateView switch
        {
            SpectateViewMode.FromLeft => "View: Left",
            SpectateViewMode.Behind => "View: Back",
            SpectateViewMode.Pov => "View: POV",
            _ => "View: Right",
        };

        [UIValue("avatars-text")]
        public string AvatarsText => _session.Config.HideSpectateAvatars ? "Avatars: Off" : "Avatars: On";

        [UIAction("previous")]
        private void Previous() => _session.CycleSpectateTarget(-1);

        [UIAction("next")]
        private void Next() => _session.CycleSpectateTarget(1);

        [UIAction("cycle-view")]
        private void CycleView()
        {
            _session.Config.SpectateView = _session.Config.SpectateView switch
            {
                SpectateViewMode.FromRight => SpectateViewMode.FromLeft,
                SpectateViewMode.FromLeft => SpectateViewMode.Behind,
                SpectateViewMode.Behind => SpectateViewMode.Pov,
                _ => SpectateViewMode.FromRight,
            };
            _session.SaveConfig();
            NotifyPropertyChanged(nameof(ViewText));
        }

        [UIAction("toggle-avatars")]
        private void ToggleAvatars()
        {
            _session.Config.HideSpectateAvatars = !_session.Config.HideSpectateAvatars;
            _session.SaveConfig();
            NotifyPropertyChanged(nameof(AvatarsText));
        }
    }
}
