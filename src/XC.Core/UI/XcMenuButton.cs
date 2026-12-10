#nullable enable
using System;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.MenuButtons;
using Zenject;

namespace XC.Core.UI
{
    /// <summary>Adds the "XC" button to the main menu (game-hooks H1).</summary>
    /// <remarks>
    /// MenuButtons is injected instead of using MenuButtons.Instance, because the
    /// static instance throws while the menu container is still being installed.
    /// </remarks>
    internal sealed class XcMenuButton : IInitializable, IDisposable
    {
        private const string ButtonText = "XC";
        private const string ButtonHint = "XC modules and settings";

        private readonly MenuButtons _menuButtons;
        private readonly XcFlowCoordinator _flowCoordinator;
        private readonly MenuButton _button;

        public XcMenuButton(MenuButtons menuButtons, XcFlowCoordinator flowCoordinator)
        {
            _menuButtons = menuButtons;
            _flowCoordinator = flowCoordinator;
            _button = new MenuButton(ButtonText, ButtonHint, OnClick);
        }

        public void Initialize() => _menuButtons.RegisterButton(_button);

        public void Dispose() => _menuButtons.UnregisterButton(_button);

        private void OnClick()
        {
            if (!BeatSaberUI.MainFlowCoordinator.isInTransition)
            {
                BeatSaberUI.MainFlowCoordinator.PresentFlowCoordinator(_flowCoordinator);
            }
        }
    }
}
