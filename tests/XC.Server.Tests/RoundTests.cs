#nullable enable
using System.Linq;
using XC.Protocol.Models;
using XC.Protocol.Packets.Gameplay;
using XC.Protocol.Packets.Lobby;
using Xunit;

namespace XC.Server.Tests
{
    public sealed class RoundTests
    {
        private static HubFixture ReadyRoom(int players)
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(players);
            f.SelectDemoLevel();
            f.MakeReady(Enumerable.Range(1, players).ToArray());
            return f;
        }

        private static PlayerResult Cleared(int score) =>
            new PlayerResult { EndReason = LevelEndReason.Cleared, Score = score, AccuracyBasisPoints = 9000 };

        [Fact]
        public void Start_RequiresEverybodyReady()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);
            f.SelectDemoLevel();
            f.MakeReady(1);

            f.Send(1, new StartRequestPacket());

            Assert.Equal(new[] { ErrorCode.NotAllReady }, f.ErrorsTo(1));
            Assert.Empty(f.Sink.To<LoadLevelPacket>(1));
        }

        [Fact]
        public void Start_WithoutSelection_IsRejected()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(1);
            f.Send(1, new StartRequestPacket { Force = true });
            Assert.Equal(new[] { ErrorCode.NoLevelSelected }, f.ErrorsTo(1));
        }

        [Fact]
        public void ForceStart_UsesOnlyPlayersWithTheMap()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(3);
            f.SelectDemoLevel();
            f.Send(1, new SetPlayerStatePacket { IsReady = false, MapAvailability = MapAvailability.Ready });
            f.Send(2, new SetPlayerStatePacket { IsReady = false, MapAvailability = MapAvailability.Downloading });
            f.MakeReady(3);

            f.Send(1, new StartRequestPacket { Force = true });

            LoadLevelPacket load = f.Sink.LastTo<LoadLevelPacket>(2);
            Assert.Equal(new[] { 1, 3 }, load.ParticipantIds);
        }

        [Fact]
        public void FullRound_StartsSynchronouslyAndReturnsToLobby()
        {
            var f = ReadyRoom(2);
            f.Send(1, new StartRequestPacket());
            LoadLevelPacket load = f.Sink.LastTo<LoadLevelPacket>(1);
            Assert.Equal(f.Clock.NowMs + f.Options.LoadTimeoutSec * 1000, load.LoadDeadlineServerMs);

            f.Send(1, new LevelLoadedPacket { Success = true });
            Assert.Empty(f.Sink.To<LevelStartPacket>(1));
            f.Clock.Advance(700);
            f.Send(2, new LevelLoadedPacket { Success = true });

            LevelStartPacket start1 = f.Sink.LastTo<LevelStartPacket>(1);
            LevelStartPacket start2 = f.Sink.LastTo<LevelStartPacket>(2);
            Assert.Equal(f.Clock.NowMs + f.Options.StartLeadMs, start1.StartTimeServerMs);
            Assert.Equal(start1.StartTimeServerMs, start2.StartTimeServerMs);

            f.Send(1, new LevelFinishedPacket { Result = Cleared(500) });
            Assert.Empty(f.Sink.To<ResultsPacket>(1));
            f.Send(2, new LevelFinishedPacket { Result = Cleared(900) });

            // Everybody finished → results immediately, no waiting (#2).
            ResultsPacket results = f.Sink.LastTo<ResultsPacket>(1);
            Assert.Equal(new[] { 2, 1 }, results.Results.Select(r => r.PlayerId));
            Assert.Equal("P2", results.Results[0].PlayerName);

            // Back in the lobby: custom-room players stay ready between rounds, so a new round can start directly.
            Assert.True(f.Sink.To<PlayerStateChangedPacket>(1).Last(p => p.PlayerId == 2).IsReady);
            f.Send(1, new StartRequestPacket());
            Assert.Equal(2, f.Sink.To<LoadLevelPacket>(1).Count());
        }

        [Fact]
        public void ResultIdentity_ComesFromServerNotPacket()
        {
            var f = ReadyRoom(2);
            f.Send(1, new StartRequestPacket());
            f.Send(1, new LevelLoadedPacket { Success = true });
            f.Send(2, new LevelLoadedPacket { Success = true });

            var spoofed = Cleared(1);
            spoofed.PlayerId = 1;
            spoofed.PlayerName = "Fake";
            f.Send(2, new LevelFinishedPacket { Result = spoofed });
            f.Send(1, new LevelFinishedPacket { Result = Cleared(2) });

            PlayerResult entry = f.Sink.LastTo<ResultsPacket>(1).Results.Single(r => r.Score == 1);
            Assert.Equal(2, entry.PlayerId);
            Assert.Equal("P2", entry.PlayerName);
        }

        [Fact]
        public void LoadTimeout_DropsSlowPlayers()
        {
            var f = ReadyRoom(2);
            f.Send(1, new StartRequestPacket());
            f.Send(1, new LevelLoadedPacket { Success = true });

            f.AdvanceWithHeartbeats(f.Options.LoadTimeoutSec * 1000, 1, 2);
            f.Hub.Tick();

            Assert.Equal(new[] { 1 }, f.Sink.LastTo<LevelStartPacket>(2).ParticipantIds);
        }

        [Fact]
        public void NobodyLoads_CancelsRound()
        {
            var f = ReadyRoom(2);
            f.Send(1, new StartRequestPacket());
            f.Send(1, new LevelLoadedPacket { Success = false });
            f.Send(2, new LevelLoadedPacket { Success = false });

            Assert.Contains(ErrorCode.RoundCancelled, f.ErrorsTo(1));
            Assert.Empty(f.Sink.LastTo<ResultsPacket>(1).Results);

            // Lobby again: settings may change.
            f.Send(1, new RoomSettingsPacket { Settings = new RoomSettings() });
            Assert.Single(f.Sink.To<RoomSettingsPacket>(2));
        }

        [Fact]
        public void ResultsTimeout_EndsRoundWithDidNotFinish()
        {
            var f = ReadyRoom(2);
            f.Send(1, new RoomSettingsPacket { Settings = new RoomSettings { ResultsTimeoutSec = 5, CountdownSec = 0 } });
            f.Send(1, new StartRequestPacket());
            f.Send(1, new LevelLoadedPacket { Success = true });
            f.Send(2, new LevelLoadedPacket { Success = true });
            f.Send(1, new LevelFinishedPacket { Result = Cleared(100) });

            f.Clock.Advance(4_999);
            f.Hub.Tick();
            Assert.Empty(f.Sink.To<ResultsPacket>(1));

            f.Clock.Advance(1);
            f.Hub.Tick();
            ResultsPacket results = f.Sink.LastTo<ResultsPacket>(1);
            Assert.Equal(LevelEndReason.DidNotFinish, results.Results.Single(r => r.PlayerId == 2).EndReason);
        }

        [Fact]
        public void DisconnectWhilePlaying_KeepsPlayerAsDidNotFinish()
        {
            var f = ReadyRoom(2);
            f.Send(1, new StartRequestPacket());
            f.Send(1, new LevelLoadedPacket { Success = true });
            f.Send(2, new LevelLoadedPacket { Success = true });

            f.Hub.OnDisconnected(2);
            f.Send(1, new LevelFinishedPacket { Result = Cleared(100) });

            ResultsPacket results = f.Sink.LastTo<ResultsPacket>(1);
            Assert.Equal(2, results.Results.Count);
            Assert.Equal(LevelEndReason.DidNotFinish, results.Results[1].EndReason);
            Assert.Equal("P2", results.Results[1].PlayerName);
        }

        [Fact]
        public void LiveScores_AreRelayedToOthersOnly()
        {
            var f = ReadyRoom(3);
            f.Send(1, new StartRequestPacket());
            for (int id = 1; id <= 3; id++)
            {
                f.Send(id, new LevelLoadedPacket { Success = true });
            }

            f.Send(2, new ScoreUpdatePacket { Score = new ScoreSnapshot { Score = 1234 } });

            Assert.Equal(1234, f.Sink.LastTo<PlayerScorePacket>(1).Score.Score);
            Assert.Equal(2, f.Sink.LastTo<PlayerScorePacket>(3).PlayerId);
            Assert.Empty(f.Sink.To<PlayerScorePacket>(2));
        }

        [Fact]
        public void InvalidScore_IsDropped()
        {
            var f = ReadyRoom(2);
            f.Send(1, new StartRequestPacket());
            f.Send(1, new LevelLoadedPacket { Success = true });
            f.Send(2, new LevelLoadedPacket { Success = true });

            f.Send(2, new ScoreUpdatePacket { Score = new ScoreSnapshot { AccuracyBasisPoints = 20_000 } });
            Assert.Empty(f.Sink.To<PlayerScorePacket>(1));
        }

        [Fact]
        public void LobbyChanges_AreBlockedDuringRound()
        {
            var f = ReadyRoom(2);
            f.Send(1, new StartRequestPacket());

            f.SelectDemoLevel();
            f.Send(1, new StartRequestPacket());
            Assert.Equal(new[] { ErrorCode.InvalidState, ErrorCode.InvalidState }, f.ErrorsTo(1));
        }

        [Fact]
        public void LateJoiner_SeesRunningRoundButIsNoParticipant()
        {
            var f = ReadyRoom(2);
            f.Send(1, new StartRequestPacket());
            f.Send(1, new LevelLoadedPacket { Success = true });
            f.Send(2, new LevelLoadedPacket { Success = true });
            long startTime = f.Sink.LastTo<LevelStartPacket>(1).StartTimeServerMs;

            string code = f.Sink.LastTo<RoomStatePacket>(1).RoomCode;
            f.Connect(3);
            f.Send(3, new JoinRoomPacket { RoomCode = code });

            RoomStatePacket state = f.Sink.LastTo<RoomStatePacket>(3);
            Assert.Equal(RoomPhase.Playing, state.Phase);
            Assert.Equal(startTime, state.RoundStartTimeServerMs);

            f.Send(3, new LevelFinishedPacket { Result = Cleared(1) });
            Assert.Equal(new[] { ErrorCode.InvalidState }, f.ErrorsTo(3));
        }

        [Fact]
        public void LateJoiner_LoadsAndGetsTheSameStartTime()
        {
            var f = ReadyRoom(2);
            f.Send(1, new StartRequestPacket());
            f.Send(1, new LevelLoadedPacket { Success = true });
            f.Send(2, new LevelLoadedPacket { Success = true });
            long startTime = f.Sink.LastTo<LevelStartPacket>(1).StartTimeServerMs;
            string code = f.Sink.LastTo<RoomStatePacket>(1).RoomCode;
            f.Connect(3);
            f.Send(3, new JoinRoomPacket { RoomCode = code });
            f.Clock.Advance(20_000);

            f.Send(3, new JoinRoundPacket());

            LoadLevelPacket load = f.Sink.LastTo<LoadLevelPacket>(3);
            Assert.Equal("Demo", load.Selection.SongName);
            Assert.False(load.AllowScoreSubmission);
            Assert.Empty(f.Sink.To<LoadLevelPacket>(1).Skip(1));

            f.Send(3, new LevelLoadedPacket { Success = true });
            LevelStartPacket start = f.Sink.LastTo<LevelStartPacket>(3);
            Assert.Equal(startTime, start.StartTimeServerMs);
            Assert.Equal(new[] { 1, 2, 3 }, start.ParticipantIds);
            Assert.Equal(new[] { 1, 2, 3 }, f.Sink.LastTo<LevelStartPacket>(1).ParticipantIds);

            // The late joiner is part of the results like everybody else.
            f.Send(1, new LevelFinishedPacket { Result = Cleared(10) });
            f.Send(2, new LevelFinishedPacket { Result = Cleared(20) });
            f.Send(3, new LevelFinishedPacket { Result = Cleared(5) });
            Assert.Equal(3, f.Sink.LastTo<ResultsPacket>(1).Results.Count);
        }

        [Fact]
        public void JoinRound_OutsidePlaying_IsRejected()
        {
            var f = ReadyRoom(2);
            f.Send(2, new JoinRoundPacket());
            Assert.Equal(ErrorCode.InvalidState, f.ErrorsTo(2).Last());

            f.Send(1, new StartRequestPacket());
            f.Send(1, new LevelLoadedPacket { Success = true });
            f.Send(2, new LevelLoadedPacket { Success = true });
            f.Send(2, new JoinRoundPacket());   // already playing
            Assert.Equal(ErrorCode.InvalidState, f.ErrorsTo(2).Last());
        }

        [Fact]
        public void MaxRoundDuration_EndsStuckRound()
        {
            var f = ReadyRoom(1);
            f.Send(1, new StartRequestPacket());
            f.Send(1, new LevelLoadedPacket { Success = true });

            f.AdvanceWithHeartbeats(f.Options.StartLeadMs + f.Options.MaxRoundDurationMin * 60_000L, 1);

            Assert.Single(f.Sink.To<ResultsPacket>(1));
        }
    
        [Fact]
        public void NoteEvents_AreRelayedToTheOthers_OnlyWhilePlaying()
        {
            var f = ReadyRoom(2);
            var batch = new NoteEventsPacket();
            batch.Events.Add(new NoteEvent { NoteTimeSec = 3.25f, LineIndex = 1, LineLayer = 0, Color = 0, Result = NoteResult.GoodCut, Score = 110 });
            f.Send(1, batch);
            Assert.Empty(f.Sink.To<PlayerNoteEventsPacket>(2));   // lobby: ignored

            f.Send(1, new StartRequestPacket());
            f.Send(1, new LevelLoadedPacket { Success = true });
            f.Send(2, new LevelLoadedPacket { Success = true });
            f.Send(1, batch);

            PlayerNoteEventsPacket relayed = f.Sink.LastTo<PlayerNoteEventsPacket>(2);
            Assert.Equal(1, relayed.PlayerId);
            Assert.Equal(110, relayed.Events.Single().Score);
            Assert.Empty(f.Sink.To<PlayerNoteEventsPacket>(1));
        }

        [Fact]
        public void EarlyFailOrQuit_DoesNotStartResultsTimeoutForOtherPlayers()
        {
            var f = ReadyRoom(2);
            f.Send(1, new RoomSettingsPacket { Settings = new RoomSettings { ResultsTimeoutSec = 5, CountdownSec = 0 } });
            f.Send(1, new StartRequestPacket());
            f.Send(1, new LevelLoadedPacket { Success = true });
            f.Send(2, new LevelLoadedPacket { Success = true });

            f.Send(1, new LevelFinishedPacket { Result = new PlayerResult { EndReason = LevelEndReason.Failed, Score = 10 } });
            f.AdvanceWithHeartbeats(60_000, 1, 2);
            Assert.Empty(f.Sink.To<ResultsPacket>(2));

            f.Send(2, new LevelFinishedPacket { Result = Cleared(500) });
            ResultsPacket results = f.Sink.LastTo<ResultsPacket>(2);
            Assert.Equal(2, results.Results.Count);
            Assert.Equal(2, results.Results[0].PlayerId);
        }

        [Fact]
        public void LateJoiner_CannotScoreBeforeLoaded_AndFailureFinishesRound()
        {
            var f = ReadyRoom(1);
            f.Send(1, new StartRequestPacket());
            f.Send(1, new LevelLoadedPacket { Success = true });
            string code = f.Sink.LastTo<RoomStatePacket>(1).RoomCode;
            f.Connect(2);
            f.Send(2, new JoinRoomPacket { RoomCode = code });
            f.Send(2, new JoinRoundPacket());

            // Not loaded yet: score and finish must be rejected.
            f.Send(2, new ScoreUpdatePacket { Score = new ScoreSnapshot { Score = 42 } });
            Assert.Empty(f.Sink.To<PlayerScorePacket>(1));
            f.Send(2, new LevelFinishedPacket { Result = Cleared(42) });
            Assert.Equal(ErrorCode.InvalidState, f.ErrorsTo(2).Last());

            // Original player finishes; late joiner then fails to load → round finishes at once.
            f.Send(1, new LevelFinishedPacket { Result = Cleared(100) });
            Assert.Empty(f.Sink.To<ResultsPacket>(1));
            f.Send(2, new LevelLoadedPacket { Success = false });
            Assert.Single(f.Sink.To<ResultsPacket>(1));
            Assert.Single(f.Sink.LastTo<ResultsPacket>(1).Results);
        }

        [Fact]
        public void LateJoiner_LoadTimeout_DropsStuckJoiner()
        {
            var f = ReadyRoom(1);
            f.Send(1, new StartRequestPacket());
            f.Send(1, new LevelLoadedPacket { Success = true });
            string code = f.Sink.LastTo<RoomStatePacket>(1).RoomCode;
            f.Connect(2);
            f.Send(2, new JoinRoomPacket { RoomCode = code });
            f.Send(2, new JoinRoundPacket());

            f.Send(1, new LevelFinishedPacket { Result = Cleared(100) });
            f.AdvanceWithHeartbeats(f.Options.LoadTimeoutSec * 1000L, 1, 2);
            f.Hub.Tick();

            Assert.Single(f.Sink.To<ResultsPacket>(1));
            Assert.Single(f.Sink.LastTo<ResultsPacket>(1).Results);
        }
    }
}
