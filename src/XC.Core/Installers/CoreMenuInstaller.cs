#nullable enable
using XC.Core.UI;
using XC.UI.Showcase;
using XC.UI.Showcase.MultiplayerLobby;
using Zenject;

namespace XC.Core.Installers
{
    /// <summary>Main menu bindings of XC Core: the "XC" button and the XC menu.</summary>
    internal sealed class CoreMenuInstaller : Installer
    {
        public override void InstallBindings()
        {
            Container.Bind<ModuleListViewController>().FromNewComponentAsViewController().AsSingle();
            Container.Bind<XcUiShowcaseViewController>().FromNewComponentAsViewController().AsSingle();
            Container.Bind<XcUiShowcaseLeftViewController>().FromNewComponentAsViewController().AsSingle();
            Container.Bind<XcUiShowcaseRightViewController>().FromNewComponentAsViewController().AsSingle();
            Container.Bind<XcUiShowcaseFlowCoordinator>().FromNewComponentOnNewGameObject().AsSingle();
            Container.Bind<XcMpLobbyCenterViewController>().FromNewComponentAsViewController().AsSingle();
            Container.Bind<XcMpLobbyLeftViewController>().FromNewComponentAsViewController().AsSingle();
            Container.Bind<XcMpLobbyRightViewController>().FromNewComponentAsViewController().AsSingle();
            Container.Bind<XcMpLobbyPreviewFlowCoordinator>().FromNewComponentOnNewGameObject().AsSingle();
            Container.BindInterfacesAndSelfTo<XcPageNavigator>().AsSingle();
            Container.Bind<XcFlowCoordinator>().FromNewComponentOnNewGameObject().AsSingle();
            Container.BindInterfacesTo<XcMenuButton>().AsSingle();
        }
    }
}
