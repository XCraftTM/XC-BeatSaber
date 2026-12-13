#nullable enable
using IPA;
using SiraUtil.Zenject;
using IPALogger = IPA.Logging.Logger;

namespace XC.Multiplayer
{
    /// <summary>BSIPA entry point; sets up the logger. The module itself is <see cref="MultiplayerModule"/>.</summary>
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed class Plugin
    {
        /// <summary>Called by BSIPA.</summary>
        [Init]
        public Plugin(IPALogger logger, Zenjector zenjector)
        {
            zenjector.UseLogger(logger);
            logger.Info($"XC.Multiplayer build {typeof(Plugin).Module.ModuleVersionId} (player management with confirmation).");
        }
    }
}
