#nullable enable
using System.Collections.Generic;
using BeatSaberMarkupLanguage;
using HMUI;
using XC.Core.Api;
using Zenject;

namespace XC.Core.UI
{
    /// <summary>
    /// Presents module pages and remembers who opened each one, so "Close" returns to the
    /// XC menu or to the main menu, whichever opened it.
    /// </summary>
    internal sealed class XcPageNavigator : IXcPages
    {
        private readonly DiContainer _container;
        private readonly Dictionary<XcPageFlowCoordinator, FlowCoordinator> _openers = new Dictionary<XcPageFlowCoordinator, FlowCoordinator>();

        public XcPageNavigator(DiContainer container) => _container = container;

        public void OpenFromMainMenu<TPage>() where TPage : XcPageFlowCoordinator =>
            Open(_container.Resolve<TPage>(), BeatSaberUI.MainFlowCoordinator);

        /// <summary>Presents <paramref name="page"/> from <paramref name="opener"/>.</summary>
        public void Open(XcPageFlowCoordinator page, FlowCoordinator opener)
        {
            if (opener.isInTransition)
            {
                return;
            }

            _openers[page] = opener;
            page.CloseRequested -= Close;
            page.CloseRequested += Close;
            opener.PresentFlowCoordinator(page);
        }

        private void Close(XcPageFlowCoordinator page)
        {
            if (_openers.TryGetValue(page, out FlowCoordinator? opener) && !opener.isInTransition)
            {
                _openers.Remove(page);
                page.CloseRequested -= Close;
                opener.DismissFlowCoordinator(page);
            }
        }
    }
}
