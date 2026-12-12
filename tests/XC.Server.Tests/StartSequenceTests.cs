#nullable enable
using System.Linq;
using XC.Protocol.Models;
using XC.Protocol.Packets.Gameplay;
using XC.Protocol.Packets.Lobby;
using XC.Server.Configuration;
using Xunit;

namespace XC.Server.Tests
{
    /// <summary>"Start" → wait for map downloads (≤ 40 s) → 5 s lobby countdown → load.</summary>
    public sealed class StartSequenceTests
    {
        private static HubFixture RoomWithSelection(out XcServerOptions options)
        {
            options = new XcServerOptions();
            var f = new HubFixture(options);
            f.CreateRoomWithPlayers(2);
            f.SelectDemoLevel();
            f.Send(1, new SetPlayerStatePacket { MapAvailability = MapAvailability.Ready });
            return f;
        }

        [Fact]
        public void Start_WaitsForDownload_ThenCountsDown_ThenLoadsWithEverybody()
        {
            HubFixture f = RoomWithSelection(out XcServerOptions options);
            f.Send(2, new SetPlayerStatePacket { MapAvailability = MapAvailability.Downloading });
            f.Send(1, new StartRequestPacket { Force = true });
            Assert.Equal(StartStage.WaitingForMaps, f.Sink.LastTo<RoomCountdownPacket>(2).Stage);
            Assert.Empty(f.Sink.To<LoadLevelPacket>(1));

            f.Clock.Advance(10_000);
            f.Send(2, new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Ready });
            f.Hub.Tick();
            RoomCountdownPacket countdown = f.Sink.LastTo<RoomCountdownPacket>(2);
            Assert.Equal(StartStage.Countdown, countdown.Stage);
            Assert.Equal(f.Clock.NowMs + options.StartCountdownSec * 1000L, countdown.EndServerMs);

            f.Clock.NowMs = countdown.EndServerMs;
            f.Hub.Tick();
            Assert.Equal(new[] { 1, 2 }, f.Sink.LastTo<LoadLevelPacket>(1).ParticipantIds.OrderBy(id => id));
        }

        [Fact]
        public void Start_DownloadTooSlow_StartsWithoutThatPlayer()
        {
            HubFixture f = RoomWithSelection(out XcServerOptions options);
            f.Send(2, new SetPlayerStatePacket { MapAvailability = MapAvailability.Downloading });
            f.Send(1, new StartRequestPacket { Force = true });

            f.AdvanceWithHeartbeats(options.MapWaitSec * 1000L, 1, 2);
            f.Clock.Advance(options.StartCountdownSec * 1000L);
            f.Hub.Tick();

            Assert.Equal(new[] { 1 }, f.Sink.LastTo<LoadLevelPacket>(1).ParticipantIds);
        }

        [Fact]
        public void Start_UnavailableMap_DoesNotWait()
        {
            HubFixture f = RoomWithSelection(out _);
            f.Send(2, new SetPlayerStatePacket { MapAvailability = MapAvailability.Unavailable });
            f.Send(1, new StartRequestPacket { Force = true });

            Assert.Equal(StartStage.Countdown, f.Sink.LastTo<RoomCountdownPacket>(1).Stage);
        }

        [Fact]
        public void Countdown_BlocksUnready_AndLevelChange()
        {
            HubFixture f = RoomWithSelection(out _);
            f.Send(2, new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Ready });
            f.Send(1, new StartRequestPacket { Force = true });
            Assert.Equal(StartStage.Countdown, f.Sink.LastTo<RoomCountdownPacket>(2).Stage);

            f.Send(2, new SetPlayerStatePacket { IsReady = false, MapAvailability = MapAvailability.Ready });
            Assert.Equal(ErrorCode.InvalidState, f.ErrorsTo(2).Last());
            Assert.True(f.Sink.LastTo<PlayerStateChangedPacket>(1).IsReady);

            f.SelectDemoLevel();
            Assert.Equal(ErrorCode.InvalidState, f.ErrorsTo(1).Last());
        }

        [Fact]
        public void WaitingPlayerLeaves_StartContinuesWithTheOthers()
        {
            HubFixture f = RoomWithSelection(out _);
            f.Send(2, new SetPlayerStatePacket { MapAvailability = MapAvailability.Downloading });
            f.Send(1, new StartRequestPacket { Force = true });
            f.Send(2, new LeaveRoomPacket());
            f.Hub.Tick();

            Assert.Equal(StartStage.Countdown, f.Sink.LastTo<RoomCountdownPacket>(1).Stage);
        }

        [Fact]
        public void HostCancelsCountdown_ReturnsToNoneAndBlocksNonHost()
        {
            HubFixture f = RoomWithSelection(out _);
            f.Send(2, new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Ready });
            f.Send(1, new StartRequestPacket { Force = true });
            Assert.Equal(StartStage.Countdown, f.Sink.LastTo<RoomCountdownPacket>(1).Stage);

            // Guest cannot cancel.
            f.Send(2, new CancelStartPacket());
            Assert.Equal(ErrorCode.NotHost, f.ErrorsTo(2).Last());

            // Host cancels during countdown.
            f.Send(1, new CancelStartPacket());
            Assert.Equal(StartStage.None, f.Sink.LastTo<RoomCountdownPacket>(1).Stage);
            Assert.Equal(StartStage.None, f.Sink.LastTo<RoomCountdownPacket>(2).Stage);

            // Advancing time no longer starts the round.
            f.Clock.Advance(6_000);
            f.Hub.Tick();
            Assert.Empty(f.Sink.To<LoadLevelPacket>(1));
        }

        [Fact]
        public void HostStopsRunningRound_EndsForEveryoneAndReturnsToLobby()
        {
            HubFixture f = RoomWithSelection(out XcServerOptions options);
            f.Send(2, new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Ready });
            f.Send(1, new StartRequestPacket { Force = true });
            f.Clock.Advance(options.StartCountdownSec * 1000L);
            f.Hub.Tick();
            f.Send(1, new LevelLoadedPacket { Success = true });
            f.Send(2, new LevelLoadedPacket { Success = true });
            Assert.NotEmpty(f.Sink.To<LevelStartPacket>(1));

            // Guest cannot stop the round.
            f.Send(2, new StopRoundPacket());
            Assert.Equal(ErrorCode.NotHost, f.ErrorsTo(2).Last());

            // Host aborts the round for everyone.
            f.Send(1, new StopRoundPacket());
            ResultsPacket results = f.Sink.LastTo<ResultsPacket>(2);
            Assert.Equal(2, results.Results.Count);
            Assert.All(results.Results, r => Assert.Equal(LevelEndReason.DidNotFinish, r.EndReason));
        }

        [Fact]
        public void Start_DownloadFinishesUnder5SecondsLeft_KeepsRemainingTimeUnchanged()
        {
            HubFixture f = RoomWithSelection(out XcServerOptions options);
            Assert.Equal(30, options.MapWaitSec);
            f.Send(2, new SetPlayerStatePacket { MapAvailability = MapAvailability.NeedsDownload });
            f.Send(1, new StartRequestPacket { Force = true });
            RoomCountdownPacket wait = f.Sink.LastTo<RoomCountdownPacket>(2);
            Assert.Equal(StartStage.WaitingForMaps, wait.Stage);

            // Player 2 finishes downloading with only 3 seconds left on the 30 s wait timer.
            f.AdvanceWithHeartbeats((options.MapWaitSec - 3) * 1000L, 1, 2);
            f.Send(2, new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Ready });
            f.Hub.Tick();

            RoomCountdownPacket countdown = f.Sink.LastTo<RoomCountdownPacket>(2);
            Assert.Equal(StartStage.Countdown, countdown.Stage);
            Assert.Equal(f.Clock.NowMs + 3_000L, countdown.EndServerMs);
        }

        [Fact]
        public void CustomRoom_ReadyWithNeedsDownload_AllowedAndEntersWaitingForMaps()
        {
            HubFixture f = RoomWithSelection(out _);
            f.MakeReady(1);
            f.Send(2, new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.NeedsDownload });
            Assert.Empty(f.ErrorsTo(2));

            PlayerStateChangedPacket state = f.Sink.LastTo<PlayerStateChangedPacket>(1);
            Assert.Equal(2, state.PlayerId);
            Assert.True(state.IsReady);
            Assert.Equal(MapAvailability.NeedsDownload, state.MapAvailability);

            // Non-forced start now succeeds because every player is ready, and waits for player 2's download.
            f.Send(1, new StartRequestPacket { Force = false });
            Assert.Empty(f.ErrorsTo(1));
            Assert.Equal(StartStage.WaitingForMaps, f.Sink.LastTo<RoomCountdownPacket>(2).Stage);

            // Once player 2 downloads and reports Ready, the countdown begins.
            f.Send(2, new SetPlayerStatePacket { IsReady = false, MapAvailability = MapAvailability.Downloading });
            Assert.Empty(f.ErrorsTo(2));
            f.Send(2, new SetPlayerStatePacket { IsReady = false, MapAvailability = MapAvailability.Ready });
            f.Hub.Tick();

            Assert.Equal(StartStage.Countdown, f.Sink.LastTo<RoomCountdownPacket>(2).Stage);
        }

        [Fact]
        public void Start_MissingModsPlayer_NotWaitedOnAndExcluded()
        {
            HubFixture f = RoomWithSelection(out _);
            f.Send(2, new SetPlayerStatePacket { MapAvailability = MapAvailability.MissingMods });
            f.Send(1, new StartRequestPacket { Force = true });

            // Does not wait 30 s for a player who lacks required mods.
            RoomCountdownPacket countdown = f.Sink.LastTo<RoomCountdownPacket>(1);
            Assert.Equal(StartStage.Countdown, countdown.Stage);
            f.Clock.NowMs = countdown.EndServerMs;
            f.Hub.Tick();

            Assert.Equal(new[] { 1 }, f.Sink.LastTo<LoadLevelPacket>(1).ParticipantIds);
        }

        [Fact]
        public void Countdown_CancelsImmediately_WhenLastReadyPlayerLeavesAndOnlyUnavailableRemains()
        {
            HubFixture f = RoomWithSelection(out XcServerOptions options);
            f.Send(2, new SetPlayerStatePacket { MapAvailability = MapAvailability.Unavailable });
            f.Send(1, new StartRequestPacket { Force = true });

            RoomCountdownPacket countdown = f.Sink.LastTo<RoomCountdownPacket>(2);
            Assert.Equal(StartStage.Countdown, countdown.Stage);

            // Last Ready player (player 1) drops mid-countdown while only Unavailable player 2 remains.
            f.Clock.Advance(1_000);
            f.Hub.OnDisconnected(1);

            // Countdown must cancel immediately instead of fizzling out at EndServerMs.
            RoomCountdownPacket cancelled = f.Sink.LastTo<RoomCountdownPacket>(2);
            Assert.Equal(StartStage.None, cancelled.Stage);
            Assert.Equal(0, cancelled.EndServerMs);

            // Advancing past the original countdown end must not start a round.
            f.Clock.Advance(options.StartCountdownSec * 1000L + 1_000L);
            f.Hub.Tick();
            Assert.Empty(f.Sink.To<LoadLevelPacket>(2));
        }
    }
}
