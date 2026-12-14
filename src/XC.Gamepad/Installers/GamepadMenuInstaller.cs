#nullable enable
using XC.Gamepad.Menu;
using XC.Gamepad.UI;
using Zenject;

namespace XC.Gamepad.Installers
{
    /// <summary>Main-menu bindings for XC.Gamepad (settings view controller and menu pointer/camera driver).</summary>
    internal sealed class GamepadMenuInstaller : Installer
    {
        public override void InstallBindings()
        {
            Container.Bind<GamepadSettingsViewController>().FromNewComponentAsViewController().AsSingle();
            Container.BindInterfacesTo<GamepadMenuController>().AsSingle();
        }
    }
}
