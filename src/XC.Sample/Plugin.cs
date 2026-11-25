#nullable enable
using IPA;
using SiraUtil.Zenject;
using IPALogger = IPA.Logging.Logger;

namespace XC.Sample
{
    /// <summary>
    /// BSIPA entry point. Only sets up the module's own logger; everything else is
    /// declared in <see cref="SampleModule"/>, which XC Core discovers on its own.
    /// </summary>
    /// <remarks>
    /// UseLogger is required: SiraUtil assigns SiraLog per plugin assembly, and
    /// without it the module's log lines show up as "???" (seen in-game, 1.40.8).
    /// </remarks>
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed class Plugin
    {
        /// <summary>Called by BSIPA.</summary>
        [Init]
        public Plugin(IPALogger logger, Zenjector zenjector)
        {
            zenjector.UseLogger(logger);
        }
    }
}
