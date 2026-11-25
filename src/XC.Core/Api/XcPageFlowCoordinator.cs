#nullable enable
using System;
using HMUI;

namespace XC.Core.Api
{
    /// <summary>
    /// Base class for module pages opened from the XC menu
    /// (<see cref="IXcModuleBuilder.AddMenuPage{TFlowCoordinator}"/>). Call
    /// <see cref="Close"/> (e.g. from the back button) to return to the XC menu.
    /// </summary>
    public abstract class XcPageFlowCoordinator : FlowCoordinator
    {
        /// <summary>Raised by <see cref="Close"/>; XC Core dismisses the page.</summary>
        public event Action<XcPageFlowCoordinator>? CloseRequested;

        /// <summary>Returns to the XC menu.</summary>
        protected void Close() => CloseRequested?.Invoke(this);

        /// <inheritdoc />
        protected override void BackButtonWasPressed(ViewController topViewController) => Close();
    }
}
