#nullable enable
using XC.Multiplayer.Session;
using Zenject;

namespace XC.Multiplayer.Installers
{
    /// <summary>App-wide bindings: the session survives scene changes.</summary>
    internal sealed class MpAppInstaller : Installer
    {
        public override void InstallBindings() =>
            Container.BindInterfacesAndSelfTo<MultiplayerSession>().AsSingle();
    }
}
