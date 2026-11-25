#nullable enable
using System;
using XC.Core.Api;

namespace XC.Core.Modules
{
    /// <summary>
    /// <see cref="IXcModuleState{TModule}"/> implementation, created per module via
    /// reflection (the module type is only known at runtime).
    /// </summary>
    internal sealed class ModuleStateHandle<TModule> : IXcModuleState<TModule> where TModule : IXcModule
    {
        private readonly ModuleDescriptor _descriptor;
        private readonly ModuleRegistry _registry;

        public ModuleStateHandle(ModuleDescriptor descriptor, ModuleRegistry registry)
        {
            _descriptor = descriptor;
            _registry = registry;
        }

        public string ModuleId => _descriptor.Module.Id;

        public bool IsEnabled => _descriptor.State == ModuleState.Enabled;

        public event Action<bool>? EnabledChanged
        {
            add => _descriptor.EnabledChanged += value;
            remove => _descriptor.EnabledChanged -= value;
        }

        public void ReportFailure(string where, Exception exception) =>
            _registry.ReportFailure(_descriptor, where, exception);
    }
}
