#nullable enable
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Game.V1_40_8;
using XC.Multiplayer.Lobby;
using XC.Multiplayer.UI;
using Zenject;

namespace XC.Multiplayer.Installers
{
    /// <summary>Main menu bindings: UI, level catalog/launcher, round start.</summary>
    internal sealed class MpMenuInstaller : Installer
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesAndSelfTo<LevelCatalog>().AsSingle();
            Container.Bind<ISongLibrary>().To<SongCoreLibrary>().AsSingle();
            Container.Bind<ILevelLauncher>().To<LevelLauncher>().AsSingle();
            Container.BindInterfacesTo<RoundLauncher>().AsSingle();
            Container.BindInterfacesTo<MapAvailabilityReporter>().AsSingle();
            Container.Bind<ILobbyMusic>().To<LobbyMusic>().AsSingle();
            Container.BindInterfacesTo<LobbyMusicController>().AsSingle();

            Container.Bind<MultiplayerViewController>().FromNewComponentAsViewController().AsSingle();
            Container.Bind<LevelPickerViewController>().FromNewComponentAsViewController().AsSingle();
            Container.Bind<RoundResultsViewController>().FromNewComponentAsViewController().AsSingle();
            Container.Bind<MultiplayerFlowCoordinator>().FromNewComponentOnNewGameObject().AsSingle();
        }
    }
}
