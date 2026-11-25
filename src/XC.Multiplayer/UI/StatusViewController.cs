#nullable enable
using System;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;

namespace XC.Multiplayer.UI
{
    /// <summary>"Connecting …" spinner or an error message with one button.</summary>
    [ViewDefinition("XC.Multiplayer.UI.StatusView.bsml")]
    internal sealed class StatusViewController : BSMLAutomaticViewController
    {
        private Action? _onButton;

        [UIValue("title")]
        public string Title { get; private set; } = string.Empty;

        [UIValue("message")]
        public string Message { get; private set; } = string.Empty;

        [UIValue("busy")]
        public bool Busy { get; private set; }

        [UIValue("button-text")]
        public string ButtonText { get; private set; } = "Cancel";

        public void Show(string title, string message, bool busy, string buttonText, Action onButton)
        {
            Title = title;
            Message = message;
            Busy = busy;
            ButtonText = buttonText;
            _onButton = onButton;
            NotifyPropertyChanged(nameof(Title));
            NotifyPropertyChanged(nameof(Message));
            NotifyPropertyChanged(nameof(Busy));
            NotifyPropertyChanged(nameof(ButtonText));
        }

        [UIAction("button")]
        private void ButtonPressed() => _onButton?.Invoke();
    }
}
