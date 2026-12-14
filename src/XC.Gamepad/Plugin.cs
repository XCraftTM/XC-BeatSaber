#nullable enable
using HarmonyLib;
using IPA;
using SiraUtil.Zenject;
using XC.Gamepad.Characteristics;
using XC.Gamepad.Patches;
using IPALogger = IPA.Logging.Logger;

namespace XC.Gamepad
{
    /// <summary>BSIPA entry point for XC.Gamepad. Module registration happens in <see cref="GamepadModule"/>.</summary>
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed class Plugin
    {
        private const string BootstrapHarmonyId = "com.xc.beatsaber.gamepad.bootstrap";

        private readonly IPALogger _logger;
        private Harmony? _bootstrapHarmony;

        /// <summary>Called by BSIPA during plugin initialization (before PCAppInit / MainSystemInit).</summary>
        [Init]
        public Plugin(IPALogger logger, Zenjector zenjector)
        {
            _logger = logger;
            zenjector.UseLogger(logger);

            _bootstrapHarmony = new Harmony(BootstrapHarmonyId);
            PlayerDataSafeLoadPatch.TryApply(_bootstrapHarmony, logger);
        }

        /// <summary>
        /// Runs after SongCore's <c>[OnStart]</c> and before <c>PCAppInit</c> / <c>PlayerDataFileModel</c>
        /// loads <c>PlayerData.dat</c>, ensuring <c>-XC_Gamepad</c> characteristics are already registered.
        /// </summary>
        [OnStart]
        public void OnApplicationStart()
        {
            GamepadCharacteristicRegistry.PreRegisterStandardCharacteristics(_logger);
        }

        /// <summary>Cleans up early bootstrap Harmony patches on application exit.</summary>
        [OnExit]
        public void OnApplicationExit()
        {
            _bootstrapHarmony?.UnpatchSelf();
            _bootstrapHarmony = null;
        }
    }
}
