#nullable enable
using System;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;

namespace XC.Voice.UI
{
    /// <summary>
    /// Minimal floating Voice HUD card in menu/lobby with live mic/PTT status,
    /// a single clickable Mute/Unmute button, and active speakers.
    /// </summary>
    [ViewDefinition("XC.Voice.UI.VoiceHudView.bsml")]
    internal sealed class VoiceHudViewController : BSMLAutomaticViewController
    {
        private string _headerText = string.Empty;
        private string _muteText = "Mute";
        private string _speakersText = string.Empty;

        public event Action? MuteClicked;

        [UIValue("header-text")]
        public string HeaderText => _headerText;

        [UIValue("mute-text")]
        public string MuteText => _muteText;

        [UIValue("speakers-text")]
        public string SpeakersText => _speakersText;

        [UIValue("has-speakers")]
        public bool HasSpeakers => !string.IsNullOrEmpty(_speakersText);

        public void SetState(string header, string muteText, string speakers)
        {
            if (_headerText != header)
            {
                _headerText = header;
                NotifyPropertyChanged(nameof(HeaderText));
            }

            if (_muteText != muteText)
            {
                _muteText = muteText;
                NotifyPropertyChanged(nameof(MuteText));
            }

            if (_speakersText != speakers)
            {
                _speakersText = speakers;
                NotifyPropertyChanged(nameof(SpeakersText));
                NotifyPropertyChanged(nameof(HasSpeakers));
            }
        }

        [UIAction("toggle-mute")]
        private void OnToggleMute() => MuteClicked?.Invoke();
    }
}
