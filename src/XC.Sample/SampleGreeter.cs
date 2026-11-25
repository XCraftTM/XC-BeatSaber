#nullable enable
using SiraUtil.Logging;
using XC.Core.Api;

namespace XC.Sample
{
    /// <summary>
    /// Proves that the module works and can be switched live: logs when it becomes
    /// active or inactive in the current scene context.
    /// </summary>
    internal sealed class SampleGreeter : XcModuleBehaviour<SampleModule>
    {
        private readonly SiraLog _log;

        public SampleGreeter(IXcModuleState<SampleModule> state, SiraLog log) : base(state)
        {
            _log = log;
        }

        protected override void OnModuleEnabled() => _log.Info("XC.Sample is active in this scene context.");

        protected override void OnModuleDisabled() => _log.Info("XC.Sample is inactive in this scene context.");
    }
}
