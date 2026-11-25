#nullable enable
using SiraUtil.Logging;
using Zenject;

namespace XC.Sample
{
    /// <summary>Proves that the module is installed: logs once per context build.</summary>
    internal sealed class SampleGreeter : IInitializable
    {
        private readonly SiraLog _log;

        public SampleGreeter(SiraLog log) => _log = log;

        public void Initialize() => _log.Info("XC.Sample is installed in this scene context.");
    }
}
