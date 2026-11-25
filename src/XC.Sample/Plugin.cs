#nullable enable
using IPA;

namespace XC.Sample
{
    /// <summary>
    /// BSIPA entry point. Intentionally empty: everything is declared in
    /// <see cref="SampleModule"/>, which XC Core discovers on its own.
    /// </summary>
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed class Plugin
    {
        /// <summary>Called by BSIPA.</summary>
        [Init]
        public Plugin()
        {
        }
    }
}
