#nullable enable
using System;

namespace XC.Core.Api
{
    /// <summary>
    /// A short live status line a module shows in the XC menu (e.g. "Online · room ABCDE · 12 ms").
    /// Register the implementation with <see cref="IXcModuleBuilder.SetStatusProvider{TStatus}"/>
    /// and bind it (as itself) in the module's app installer.
    /// </summary>
    public interface IXcModuleStatus
    {
        /// <summary>The status text (rich text allowed), empty for none.</summary>
        string StatusText { get; }

        /// <summary>Raised when <see cref="StatusText"/> changed.</summary>
        event Action? StatusChanged;
    }
}
