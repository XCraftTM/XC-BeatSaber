#nullable enable
using XC.Voice.UI;
using Zenject;

namespace XC.Voice.Installers
{
    /// <summary>Main-menu bindings: settings view controller and head-locked microphone HUD overlay.</summary>
    internal sealed class VoiceMenuInstaller : Installer
    {
        public override void InstallBindings()
        {
            Container.Bind<VoiceSettingsViewController>().FromNewComponentAsViewController().AsSingle();
            Container.BindInterfacesTo<VoiceHudIndicator>().AsSingle();
        }
    }
}
