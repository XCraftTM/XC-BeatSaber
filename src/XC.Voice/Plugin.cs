#nullable enable
using IPA;
using SiraUtil.Zenject;
using IPALogger = IPA.Logging.Logger;

namespace XC.Voice
{
    /// <summary>BSIPA entry point; sets up the logger. The module itself is <see cref="VoiceModule"/>.</summary>
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed class Plugin
    {
        /// <summary>Called by BSIPA.</summary>
        [Init]
        public Plugin(IPALogger logger, Zenjector zenjector) => zenjector.UseLogger(logger);
    }
}
