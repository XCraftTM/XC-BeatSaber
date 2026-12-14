#nullable enable
using IPA;
using SiraUtil.Zenject;
using IPALogger = IPA.Logging.Logger;

namespace XC.Gamepad
{
    /// <summary>BSIPA entry point for XC.Gamepad. Module registration happens in <see cref="GamepadModule"/>.</summary>
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed class Plugin
    {
        /// <summary>Called by BSIPA during plugin initialization.</summary>
        [Init]
        public Plugin(IPALogger logger, Zenjector zenjector) => zenjector.UseLogger(logger);
    }
}
