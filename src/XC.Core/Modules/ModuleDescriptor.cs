#nullable enable
using System;
using System.Collections.Generic;
using XC.Core.Api;

namespace XC.Core.Modules
{
    /// <summary>A discovered module, its declared installers and its state.</summary>
    public sealed class ModuleDescriptor
    {
        private readonly List<(InstallLocation Location, Type InstallerType)> _installers =
            new List<(InstallLocation, Type)>();

        internal ModuleDescriptor(IXcModule module, string version)
        {
            Module = module;
            Version = version;
        }

        /// <summary>The module instance.</summary>
        public IXcModule Module { get; }

        /// <summary>Plugin version from the BSIPA manifest.</summary>
        public string Version { get; }

        /// <summary>Current state.</summary>
        public ModuleState State { get; internal set; }

        /// <summary>Raised when the effective enabled state changes (true = enabled).</summary>
        internal event Action<bool>? EnabledChanged;

        /// <summary>Error message when <see cref="State"/> is Failed.</summary>
        public string? FailureReason { get; internal set; }

        internal IReadOnlyList<(InstallLocation Location, Type InstallerType)> Installers => _installers;

        /// <summary>Pages this module adds to the XC menu (title, flow coordinator type).</summary>
        internal List<(string Title, Type FlowCoordinatorType)> MenuPages { get; } = new List<(string, Type)>();

        /// <summary>Settings views shown from the module's gear button in the XC menu.</summary>
        internal List<(string Title, Type ViewControllerType)> SettingsViews { get; } = new List<(string, Type)>();

        /// <summary>Type of the module's status provider (<see cref="Api.IXcModuleStatus"/>), or null.</summary>
        internal Type? StatusProviderType { get; set; }

        internal void RaiseEnabledChanged(Action<Exception>? onError = null)
        {
            Action<bool>? handlers = EnabledChanged;
            if (handlers == null)
            {
                return;
            }

            bool isEnabled = State == ModuleState.Enabled;
            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<bool>)handler)(isEnabled);
                }
                catch (Exception ex)
                {
                    onError?.Invoke(ex);
                }
            }
        }

        internal void AddInstaller(InstallLocation location, Type installerType) =>
            _installers.Add((location, installerType));
    }
}
