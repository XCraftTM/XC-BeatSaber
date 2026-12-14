#nullable enable
using HMUI;
using XC.UI.Core;
using Zenject;

namespace XC.UI.Showcase
{
    /// <summary>
    /// BSML-free multi-screen <see cref="XcFlowCoordinatorBase"/> that mounts the 3-screen XC.UI Showcase:
    /// Left Screen (Multi-Screen &amp; Accent controls), Center Screen (5-tab Component &amp; Lobby Playground),
    /// and Right Screen (Full-width <see cref="Components.XcTable"/> Lobby Scoreboard &amp; Results).
    /// </summary>
    public sealed class XcUiShowcaseFlowCoordinator : XcFlowCoordinatorBase
    {
        private readonly XcState<int> _rightTableMode = new XcState<int>(0);
        private readonly XcState<bool> _showRightScreen = new XcState<bool>(true);

        private XcUiShowcaseViewController _center = null!;
        private XcUiShowcaseLeftViewController _left = null!;
        private XcUiShowcaseRightViewController _right = null!;

        /// <summary>Injects the Left, Center, and Right Showcase view controllers.</summary>
        [Inject]
        public void Construct(
            XcUiShowcaseViewController center,
            XcUiShowcaseLeftViewController left,
            XcUiShowcaseRightViewController right)
        {
            _center = center;
            _left = left;
            _right = right;

            _left.BindSharedState(_rightTableMode, _showRightScreen);
            _right.BindMode(_rightTableMode);
            _left.RightScreenVisibilityChanged += OnRightVisibilityChanged;
        }

        /// <inheritdoc />
        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            if (firstActivation)
            {
                SetTitle("XC.UI · Multi-Screen Showcase");
                showBackButton = true;
                MountScreens(center: _center, left: _left, right: _right);
            }
            else if (addedToHierarchy)
            {
                // Restore Right screen visibility if it was previously hidden before re-entering
                SetRightScreen(_showRightScreen.Value ? _right : null, ViewController.AnimationType.In);
            }
        }

        private void OnRightVisibilityChanged(bool visible)
        {
            if (!isActivated)
            {
                return;
            }

            SetRightScreen(
                visible ? _right : null,
                visible ? ViewController.AnimationType.In : ViewController.AnimationType.Out);
        }

        private void OnDestroy()
        {
            if (_left != null)
            {
                _left.RightScreenVisibilityChanged -= OnRightVisibilityChanged;
            }
        }
    }
}
