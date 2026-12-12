#nullable enable
using System.Linq;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Gameplay;
using XC.Protocol.Packets.Lobby;
using XC.Protocol.Packets.Voice;
using XC.Server.Configuration;
using Xunit;

namespace XC.Server.Tests
{
    public sealed class HeartbeatTimeoutTests
    {
        [Fact]
        public void IdleHost_RemovedAfter20Seconds_TransfersHostToActivePlayer()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);

            // Player 2 stays active with 5 s pings; host (player 1) goes silent (sleeping headset).
            for (int i = 0; i < 3; i++)
            {
                f.Clock.Advance(5_000);
                f.Send(2, new PingPacket { ClientTimeMs = f.Clock.NowMs });
                f.Hub.Tick();
                Assert.Empty(f.Sink.Disconnects);
            }

            // At 19.999 s idle, player 1 is still connected.
            f.Clock.Advance(4_999);
            f.Hub.Tick();
            Assert.Empty(f.Sink.Disconnects);

            // At exactly 20.000 s idle, player 1 is disconnected with Timeout and host transfers to 2.
            f.Clock.Advance(1);
            f.Hub.Tick();

            (int disconnectedId, ErrorPacket reason) = Assert.Single(f.Sink.Disconnects);
            Assert.Equal(1, disconnectedId);
            Assert.Equal(ErrorCode.Timeout, reason.Code);
            Assert.True(reason.IsFatal);

            PlayerLeftPacket left = Assert.Single(f.Sink.To<PlayerLeftPacket>(2));
            Assert.Equal(1, left.PlayerId);
            Assert.Equal(PlayerLeftReason.Disconnected, left.Reason);
            Assert.Equal(2, f.Sink.LastTo<HostChangedPacket>(2).HostPlayerId);

            // A subsequent transport disconnect callback is safely ignored (no double removal).
            f.Hub.OnDisconnected(1);
            Assert.Single(f.Sink.To<PlayerLeftPacket>(2));
        }

        [Fact]
        public void IdlePlayer_DuringActiveRound_FinishesRoundWhenLastPlayingMemberTimesOut()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);
            f.Send(1, new RoomSettingsPacket { Settings = new RoomSettings { ResultsTimeoutSec = 120, CountdownSec = 0 } });
            f.SelectDemoLevel();
            f.MakeReady(1, 2);
            f.Send(1, new StartRequestPacket());
            f.Send(1, new LevelLoadedPacket { Success = true });
            f.Send(2, new LevelLoadedPacket { Success = true });

            // Player 1 finishes while player 2 freezes / sleeps without sending packets.
            f.Send(1, new LevelFinishedPacket { Result = new PlayerResult { EndReason = LevelEndReason.Cleared, Score = 850 } });
            Assert.Empty(f.Sink.To<ResultsPacket>(1));

            for (int i = 0; i < 4; i++)
            {
                f.Clock.Advance(5_000);
                f.Send(1, new PingPacket { ClientTimeMs = f.Clock.NowMs });
                f.Hub.Tick();
            }

            // Player 2 timed out at 20 s -> removed from room -> round finishes immediately for player 1.
            Assert.Contains(f.Sink.Disconnects, d => d.SessionId == 2 && d.Reason.Code == ErrorCode.Timeout);
            Assert.Equal(PlayerLeftReason.Disconnected, f.Sink.LastTo<PlayerLeftPacket>(1).Reason);

            ResultsPacket results = Assert.Single(f.Sink.To<ResultsPacket>(1));
            Assert.Equal(2, results.Results.Count);
            Assert.Equal(LevelEndReason.Cleared, results.Results.Single(r => r.PlayerId == 1).EndReason);
            Assert.Equal(LevelEndReason.DidNotFinish, results.Results.Single(r => r.PlayerId == 2).EndReason);
        }

        [Fact]
        public void ActivePlayer_SendingPingsEvery5Seconds_StaysConnected()
        {
            var f = new HubFixture();
            string code = f.CreateRoomWithPlayers(1);

            for (int sec = 1; sec <= 60; sec++)
            {
                f.Clock.Advance(1_000);
                if (sec % 5 == 0)
                {
                    f.Send(1, new PingPacket { ClientTimeMs = f.Clock.NowMs });
                }

                f.Hub.Tick();
            }

            Assert.Empty(f.Sink.Disconnects);
            Assert.Equal(12, f.Sink.To<PongPacket>(1).Count());
            Assert.Equal(1, f.Hub.GetRoomSummary(code)!.PlayerCount);
        }

        [Fact]
        public void VoiceOnlySession_UsesMinimum30SecondTimeout()
        {
            var f = new HubFixture();
            f.Connect(1, "ActivePeer");

            f.Hub.OnConnected(2);
            var voiceHello = new HelloPacket { ProtocolVersion = ProtocolInfo.ProtocolVersion, UserId = "voice-user", UserName = "SilentVoice" };
            voiceHello.Capabilities.Add("XC.Voice");
            f.Send(2, voiceHello);

            byte[] key = VoiceChannelKey.FromLobbyCode("voice-timeout-test");
            f.Send(1, new JoinVoiceChannelPacket { ChannelKey = key, DisplayName = "ActivePeer" });
            f.Send(2, new JoinVoiceChannelPacket { ChannelKey = key, DisplayName = "SilentVoice" });

            // After 25 s, voice-only session 2 is still alive (30 s minimum grace), while 1 pings.
            f.AdvanceWithHeartbeats(25_000, 1);
            Assert.Empty(f.Sink.Disconnects);

            // At 30 s, voice-only session 2 times out and leaves the voice channel.
            f.AdvanceWithHeartbeats(5_000, 1);
            Assert.Contains(f.Sink.Disconnects, d => d.SessionId == 2 && d.Reason.Code == ErrorCode.Timeout);
            Assert.Single(f.Sink.To<VoicePeerLeftPacket>(1), p => p.PeerId == 2);
        }

        [Fact]
        public void HeartbeatTimeoutOption_IsValidatedAndClamped()
        {
            Assert.Equal(20, new XcServerOptions().GetEffectiveHeartbeatTimeoutSec());
            Assert.Equal(20, new XcServerOptions { HeartbeatTimeoutSec = 0 }.GetEffectiveHeartbeatTimeoutSec());
            Assert.Equal(20, new XcServerOptions { HeartbeatTimeoutSec = -10 }.GetEffectiveHeartbeatTimeoutSec());
            Assert.Equal(XcServerOptions.MinHeartbeatTimeoutSec, new XcServerOptions { HeartbeatTimeoutSec = 1 }.GetEffectiveHeartbeatTimeoutSec());
            Assert.Equal(XcServerOptions.MaxHeartbeatTimeoutSec, new XcServerOptions { HeartbeatTimeoutSec = 999 }.GetEffectiveHeartbeatTimeoutSec());
            Assert.Equal(10, new XcServerOptions { HeartbeatTimeoutSec = 10 }.GetEffectiveHeartbeatTimeoutSec());
        }
    }
}
