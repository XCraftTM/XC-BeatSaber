#nullable enable
using XC.Voice.UI;
using Zenject;

namespace XC.Voice.Installers
{
    /// <summary>Gameplay bindings: head-locked microphone HUD overlay active during solo and multiplayer songs.</summary>
    internal sealed class VoiceGameplayInstaller : Installer
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesTo<VoiceHudIndicator>().AsSingle();
        }
    }
}
