#nullable enable
using XC.Voice.Session;
using XC.Voice.UI;
using Zenject;

namespace XC.Voice.Installers
{
    /// <summary>App-wide bindings: the voice session survives all scene changes.</summary>
    internal sealed class VoiceAppInstaller : Installer
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesAndSelfTo<VoiceServerApi>().AsSingle();
            Container.BindInterfacesAndSelfTo<VoiceSession>().AsSingle();
            Container.BindInterfacesAndSelfTo<VoiceStatus>().AsSingle();
        }
    }
}
