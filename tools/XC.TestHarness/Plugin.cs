#nullable enable
using IPA;
using SiraUtil.Zenject;
using IPALogger = IPA.Logging.Logger;

namespace XC.TestHarness
{
    /// <summary>
    /// BSIPA entry point of the test harness (development only).
    /// </summary>
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed class Plugin
    {
        /// <summary>Called by BSIPA.</summary>
        [Init]
        public Plugin(IPALogger logger, Zenjector zenjector)
        {
            zenjector.UseLogger(logger);
            zenjector.Install(Location.App, container => container.BindInterfacesAndSelfTo<HarnessHost>().AsSingle());
            zenjector.Install(Location.Menu, container =>
                container.BindInterfacesTo<ContextRegistration>().AsSingle().WithArguments(HarnessHost.MenuContext));
            zenjector.Install(Location.StandardPlayer, container =>
                container.BindInterfacesTo<ContextRegistration>().AsSingle().WithArguments(HarnessHost.GameplayContext));
            logger.Warn("XC Test Harness is installed. This is a development tool; remove it for normal play.");
        }
    }
}
