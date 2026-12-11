#nullable enable
using XC.Voice.Input;
using XC.Voice.Session;
using XC.Voice.UI;
using Zenject;

namespace XC.Voice.Installers
{
    /// <summary>App-wide bindings: voice session and XR/keyboard PTT controller survive all scene changes.</summary>
    internal sealed class VoiceAppInstaller : Installer
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesAndSelfTo<VoiceServerApi>().AsSingle();
            Container.BindInterfacesAndSelfTo<VoiceSession>().AsSingle();
            Container.BindInterfacesAndSelfTo<VoiceInputController>().AsSingle();
            Container.BindInterfacesAndSelfTo<VoiceStatus>().AsSingle();
        }
    }
}
