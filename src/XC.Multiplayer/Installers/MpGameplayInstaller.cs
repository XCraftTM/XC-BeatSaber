#nullable enable
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Game.V1_40_8;
using XC.Multiplayer.Game.V1_40_8.Patches;
using XC.Multiplayer.Gameplay;
using Zenject;

namespace XC.Multiplayer.Installers
{
    /// <summary>Solo level bindings (also used for multiplayer rounds).</summary>
    internal sealed class MpGameplayInstaller : Installer
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesAndSelfTo<SongStartGate>().AsSingle();
            Container.BindInterfacesTo<SongStartPatch>().AsSingle();
            Container.BindInterfacesTo<ScoreSource>().AsSingle();
            Container.Bind<IScoreSubmissionBlocker>().To<ScoreSubmissionBlocker>().AsSingle();
            Container.BindInterfacesTo<IntroCountdown>().AsSingle();
            Container.BindInterfacesTo<PausePatch>().AsSingle();
            Container.BindInterfacesTo<MultiplayerPauseMenu>().AsSingle();
            Container.Bind<SpectatorSyncCalibrator>().AsSingle();
            Container.BindInterfacesTo<RoundGameplayController>().AsSingle();
            Container.BindInterfacesTo<NoteEventSource>().AsSingle();
            Container.BindInterfacesTo<LaneNoteSource>().AsSingle();
            Container.BindInterfacesTo<NoteReplay>().AsSingle();
            Container.BindInterfacesTo<NoteEventStreamer>().AsSingle();
            Container.BindInterfacesTo<SpectatorReplay>().AsSingle();
            Container.BindInterfacesTo<LiveScoreboard>().AsSingle();
            Container.Bind<Game.Abstractions.ISaberModels>().To<Game.V1_40_8.SaberModels>().AsSingle();
            Container.BindInterfacesTo<Avatars.AvatarRenderer>().AsSingle().WithArguments(true);
            Container.Bind<UI.SpectatorControlsViewController>().FromNewComponentAsViewController().AsSingle();
            Container.BindInterfacesTo<SpectatorView>().AsSingle();
        }
    }
}
