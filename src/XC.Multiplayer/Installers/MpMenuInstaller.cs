#nullable enable
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Game.V1_40_8;
using XC.Multiplayer.Game.V1_40_8.Patches;
using XC.Multiplayer.Game.V1_40_8.Ui;
using XC.Multiplayer.Lobby;
using XC.Multiplayer.UI;
using Zenject;

namespace XC.Multiplayer.Installers
{
    /// <summary>Main menu bindings: vanilla-style lobby UI, level catalog/launcher, round start.</summary>
    internal sealed class MpMenuInstaller : Installer
    {
        public override void InstallBindings()
        {
            Container.Bind<ISongLibrary>().To<SongCoreLibrary>().AsSingle();
            Container.Bind<ILevelLauncher>().To<LevelLauncher>().AsSingle();
            Container.Bind<ILevelCountsSource>().To<LevelCountsSource>().AsSingle();
            Container.BindInterfacesTo<RoundLauncher>().AsSingle();
            Container.BindInterfacesTo<MapAvailabilityReporter>().AsSingle();
            Container.BindInterfacesTo<MapShareUploader>().AsSingle();
            Container.Bind<ILobbyMusic>().To<LobbyMusic>().AsSingle();
            Container.BindInterfacesTo<LobbyMusicController>().AsSingle();
            Container.BindInterfacesTo<LobbySounds>().AsSingle();
            Container.BindInterfacesTo<StartGongController>().AsSingle();
            Container.BindInterfacesTo<MenuAvatarCapture>().AsSingle();
            Container.Bind<Game.Abstractions.ISaberModels>().To<Game.V1_40_8.SaberModels>().AsSingle();
            Container.BindInterfacesTo<Avatars.AvatarRenderer>().AsSingle().WithArguments(false);

            // Lobby UI built from the game's own multiplayer screens (Game/V1_40_8/Ui).
            Container.Bind<VanillaUiGuard>().AsSingle();
            Container.BindInterfacesTo<ServerPlayerListPatch>().AsSingle();
            Container.BindInterfacesTo<OnlineButtonPatch>().AsSingle();
            Container.BindInterfacesTo<Game.V1_40_8.ModAdapters.BetterSongSearchAdapter>().AsSingle();
            Container.Bind<VanillaViews>().AsSingle();
            Container.Bind<LobbyPresenter>().AsSingle();
            Container.BindInterfacesAndSelfTo<LobbyControlsPanel>().AsSingle();
            Container.Bind<LobbyViewState>().AsSingle();
            Container.Bind<RoomOptionsTab>().AsSingle();
            Container.Bind<TitleIcons>().AsSingle();
            Container.Bind<RightScreenSwitcher>().AsSingle();
            Container.Bind<SongCard>().AsSingle();
            Container.Bind<DifficultyPicker>().AsSingle();
            Container.Bind<StatusViewController>().FromNewComponentAsViewController().AsSingle();
            Container.Bind<MultiplayerSettingsViewController>().FromNewComponentAsViewController().AsSingle();
            Container.Bind<XcLevelSelectionFlowCoordinator>().FromNewComponentOnNewGameObject().AsSingle();
            Container.Bind<XcLobbyFlowCoordinator>().FromNewComponentOnNewGameObject().AsSingle();
        }
    }
}
