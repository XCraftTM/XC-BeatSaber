#nullable enable
using XC.Multiplayer.Session;
using Zenject;

namespace XC.Multiplayer.Installers
{
    /// <summary>App-wide bindings: the session survives scene changes.</summary>
    internal sealed class MpAppInstaller : Installer
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesAndSelfTo<MultiplayerSession>().AsSingle();
            Container.Bind<Gameplay.LiveRankingDisplays>().AsSingle();
            Container.BindInterfacesAndSelfTo<UI.MultiplayerStatus>().AsSingle();
            // App context so levels (pause menu: switch difficulty) can read level data too.
            Container.BindInterfacesAndSelfTo<Game.V1_40_8.LevelCatalog>().AsSingle();
            Container.Bind<Game.Abstractions.ILevelInfoSource>().To<Game.V1_40_8.LevelInfoSource>().AsSingle();
            Container.Bind<Game.Abstractions.IPoseSource>().To<Game.V1_40_8.PoseSource>().AsSingle();
            Container.BindInterfacesAndSelfTo<Game.V1_40_8.VanillaAvatars>().AsSingle();
            Container.BindInterfacesTo<Avatars.PoseSender>().AsSingle();
            Container.Bind<Game.Abstractions.ISoftDisableAdapter>().To<Game.V1_40_8.ModAdapters.IntroSkipAdapter>().AsSingle();
            Container.BindInterfacesTo<Lobby.SoftDisableController>().AsSingle();
        }
    }
}
