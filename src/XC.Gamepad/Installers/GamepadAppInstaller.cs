#nullable enable
using XC.Gamepad.Characteristics;
using XC.Gamepad.Core;
using XC.Gamepad.UI;
using Zenject;

namespace XC.Gamepad.Installers
{
    /// <summary>App-wide bindings for XC.Gamepad (runtime, XInput polling, custom characteristics, status).</summary>
    internal sealed class GamepadAppInstaller : Installer
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesAndSelfTo<GamepadCharacteristicRegistry>().AsSingle();
            Container.BindInterfacesAndSelfTo<GamepadRuntime>().AsSingle();
            Container.BindInterfacesAndSelfTo<GamepadStatus>().AsSingle();
        }
    }
}
