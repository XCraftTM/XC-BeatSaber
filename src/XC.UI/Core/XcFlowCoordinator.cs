#nullable enable
using System;
using HMUI;
using UnityEngine;

namespace XC.UI.Core
{
    /// <summary>Identifies one of Beat Saber's native curved VR screen slots.</summary>
    public enum XcScreenSlot
    {
        /// <summary>Main center screen (~120 UI units wide).</summary>
        Center,

        /// <summary>Angled left screen (~100 UI units wide; e.g. Solo Modifiers or side tools).</summary>
        Left,

        /// <summary>Angled right screen (~100 UI units wide; e.g. large Lobby Scoreboard table).</summary>
        Right,

        /// <summary>Bottom screen below center.</summary>
        Bottom,

        /// <summary>Top screen above center.</summary>
        Top,
    }

    /// <summary>
    /// BSML-free multi-screen <see cref="HMUI.FlowCoordinator"/> base class for XC.UI pages.
    /// Makes placing, swapping, and clearing <see cref="ViewController"/>s on Beat Saber's Left,
    /// Center, Right, Top, and Bottom screens effortless.
    /// </summary>
    public abstract class XcFlowCoordinatorBase : FlowCoordinator
    {
        /// <summary>Raised when the user presses Beat Saber's back button at the root of this flow.</summary>
        public event Action? DismissRequested;

        /// <summary>Mounts the initial Left / Center / Right / Bottom / Top screens in one call.</summary>
        protected void MountScreens(
            ViewController center,
            ViewController? left = null,
            ViewController? right = null,
            ViewController? bottom = null,
            ViewController? top = null) =>
            ProvideInitialViewControllers(center, left, right, bottom, top);

        /// <summary>Replaces or hides the Left screen live while active.</summary>
        public void SetLeftScreen(ViewController? view, ViewController.AnimationType animation = ViewController.AnimationType.In)
        {
            if (!isInTransition)
            {
                SetLeftScreenViewController(view, animation);
            }
        }

        /// <summary>Replaces or hides the Right screen live while active.</summary>
        public void SetRightScreen(ViewController? view, ViewController.AnimationType animation = ViewController.AnimationType.In)
        {
            if (!isInTransition)
            {
                SetRightScreenViewController(view, animation);
            }
        }

        /// <summary>Replaces or hides the Bottom screen live while active.</summary>
        public void SetBottomScreen(ViewController? view, ViewController.AnimationType animation = ViewController.AnimationType.In)
        {
            if (!isInTransition)
            {
                SetBottomScreenViewController(view, animation);
            }
        }

        /// <summary>Replaces or hides the Top screen live while active.</summary>
        public void SetTopScreen(ViewController? view, ViewController.AnimationType animation = ViewController.AnimationType.In)
        {
            if (!isInTransition)
            {
                SetTopScreenViewController(view, animation);
            }
        }

        /// <summary>Pushes a child view controller onto the Center stack.</summary>
        public void PushCenter(ViewController view, Action? finished = null, ViewController.AnimationDirection direction = ViewController.AnimationDirection.Horizontal)
        {
            if (!isInTransition)
            {
                PresentViewController(view, finished, direction);
            }
        }

        /// <summary>Pops a pushed child view controller from the Center stack.</summary>
        public void PopCenter(ViewController view, Action? finished = null, ViewController.AnimationDirection direction = ViewController.AnimationDirection.Horizontal)
        {
            if (!isInTransition)
            {
                DismissViewController(view, direction, finished);
            }
        }

        /// <inheritdoc />
        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            if (!isInTransition)
            {
                DismissRequested?.Invoke();
            }
        }
    }
}
