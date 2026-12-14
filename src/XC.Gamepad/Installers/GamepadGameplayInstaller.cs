#nullable enable
using XC.Gamepad.Gameplay;
using Zenject;

namespace XC.Gamepad.Installers
{
    /// <summary>Gameplay bindings for XC.Gamepad (note tracking, saber/camera driving, submission guard).</summary>
    internal sealed class GamepadGameplayInstaller : Installer
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesAndSelfTo<NoteTracker>().AsSingle();
            Container.BindInterfacesTo<GamepadGameplayController>().AsSingle();
        }
    }
}
