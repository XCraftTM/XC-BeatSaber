#nullable enable
using System.Linq;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Lobby;
using XC.Protocol.Packets.Voice;
using XC.Server.Configuration;
using Xunit;

namespace XC.Server.Tests
{
    public sealed class VoiceTests
    {
        [Fact]
        public void JoinChannel_StandaloneWithoutGameRoom_ReceivesStateAndNotifiesPeers()
        {
            var f = new HubFixture();
            f.Connect(1, "Erik");
            f.Connect(2, "Alex");

            byte[] key = VoiceChannelKey.FromLobbyCode("squad-1234");
            f.Send(1, new JoinVoiceChannelPacket { ChannelKey = key, DisplayName = "Erik", IsMuted = false });
            f.Send(2, new JoinVoiceChannelPacket { ChannelKey = key, DisplayName = "Alex", IsMuted = true });

            VoiceChannelStatePacket state1 = f.Sink.To<VoiceChannelStatePacket>(1).Single();
            Assert.Single(state1.Peers);
            Assert.Equal(1, state1.Peers[0].PeerId);
            Assert.Equal("Erik", state1.Peers[0].DisplayName);

            VoiceChannelStatePacket state2 = f.Sink.To<VoiceChannelStatePacket>(2).Single();
            Assert.Equal(2, state2.Peers.Count);
            Assert.Contains(state2.Peers, p => p.PeerId == 1 && !p.IsMuted);
            Assert.Contains(state2.Peers, p => p.PeerId == 2 && p.IsMuted);

            VoicePeerJoinedPacket joined = f.Sink.To<VoicePeerJoinedPacket>(1).Single();
            Assert.Equal(2, joined.Peer.PeerId);
            Assert.Equal("Alex", joined.Peer.DisplayName);
            Assert.True(joined.Peer.IsMuted);
            Assert.Empty(f.ErrorsTo(1));
            Assert.Empty(f.ErrorsTo(2));
        }

        [Fact]
        public void AudioRelay_RewritesSenderIdAndIsolatesChannels()
        {
            var f = new HubFixture();
            f.Connect(1, "A");
            f.Connect(2, "B");
            f.Connect(3, "Outsider");

            byte[] keyA = VoiceChannelKey.FromLobbyCode("room-alpha");
            byte[] keyB = VoiceChannelKey.FromLobbyCode("room-beta");
            f.Send(1, new JoinVoiceChannelPacket { ChannelKey = keyA, DisplayName = "A" });
            f.Send(2, new JoinVoiceChannelPacket { ChannelKey = keyA, DisplayName = "B" });
            f.Send(3, new JoinVoiceChannelPacket { ChannelKey = keyB, DisplayName = "Outsider" });

            byte[] opus = new byte[] { 0x11, 0x22, 0x33, 0x44 };
            // Spoofed SenderId must be overwritten by the server with session 1.
            f.Send(1, new VoiceAudioPacket { SenderId = 999, Sequence = 7, OpusFrame = opus });

            VoiceAudioPacket received = f.Sink.To<VoiceAudioPacket>(2).Single();
            Assert.Equal(1, received.SenderId);
            Assert.Equal((ushort)7, received.Sequence);
            Assert.Equal(opus, received.OpusFrame);

            // Neither sender nor peer in another channel receives the packet.
            Assert.Empty(f.Sink.To<VoiceAudioPacket>(1));
            Assert.Empty(f.Sink.To<VoiceAudioPacket>(3));
        }

        [Fact]
        public void MuteStateAndLeave_NotifyOtherPeers()
        {
            var f = new HubFixture();
            f.Connect(1, "A");
            f.Connect(2, "B");
            byte[] key = VoiceChannelKey.FromLobbyCode("mutetest");
            f.Send(1, new JoinVoiceChannelPacket { ChannelKey = key, DisplayName = "A" });
            f.Send(2, new JoinVoiceChannelPacket { ChannelKey = key, DisplayName = "B" });

            // Spoofed PeerId must be ignored; server broadcasts PeerId = 1.
            f.Send(1, new VoiceMuteStatePacket { PeerId = 99, IsMuted = true });
            VoiceMuteStatePacket mute = f.Sink.To<VoiceMuteStatePacket>(2).Single();
            Assert.Equal(1, mute.PeerId);
            Assert.True(mute.IsMuted);

            f.Send(1, new LeaveVoiceChannelPacket());
            VoicePeerLeftPacket left = f.Sink.To<VoicePeerLeftPacket>(2).Single();
            Assert.Equal(1, left.PeerId);
        }

        [Fact]
        public void SwitchingChannel_LeavesPreviousChannel()
        {
            var f = new HubFixture();
            f.Connect(1, "A");
            f.Connect(2, "B");
            byte[] key1 = VoiceChannelKey.FromLobbyCode("channel-one");
            byte[] key2 = VoiceChannelKey.FromLobbyCode("channel-two");

            f.Send(1, new JoinVoiceChannelPacket { ChannelKey = key1, DisplayName = "A" });
            f.Send(2, new JoinVoiceChannelPacket { ChannelKey = key1, DisplayName = "B" });
            f.Send(1, new JoinVoiceChannelPacket { ChannelKey = key2, DisplayName = "A" });

            Assert.Single(f.Sink.To<VoicePeerLeftPacket>(2), p => p.PeerId == 1);
            f.Send(1, new VoiceAudioPacket { Sequence = 1, OpusFrame = new byte[] { 1, 2 } });
            Assert.Empty(f.Sink.To<VoiceAudioPacket>(2));
        }

        [Fact]
        public void Disconnect_RemovesPeerFromVoiceChannel()
        {
            var f = new HubFixture();
            f.Connect(1, "A");
            f.Connect(2, "B");
            byte[] key = VoiceChannelKey.FromLobbyCode("disc-test");
            f.Send(1, new JoinVoiceChannelPacket { ChannelKey = key, DisplayName = "A" });
            f.Send(2, new JoinVoiceChannelPacket { ChannelKey = key, DisplayName = "B" });

            f.Hub.OnDisconnected(1);
            Assert.Single(f.Sink.To<VoicePeerLeftPacket>(2), p => p.PeerId == 1);
        }

        [Fact]
        public void MaxPeersPerChannel_EnforcedWithRoomFull()
        {
            var f = new HubFixture(new XcServerOptions { MaxVoicePeersPerChannel = 2 });
            f.Connect(1, "A");
            f.Connect(2, "B");
            f.Connect(3, "C");
            byte[] key = VoiceChannelKey.FromLobbyCode("full-test");

            f.Send(1, new JoinVoiceChannelPacket { ChannelKey = key, DisplayName = "A" });
            f.Send(2, new JoinVoiceChannelPacket { ChannelKey = key, DisplayName = "B" });
            f.Send(3, new JoinVoiceChannelPacket { ChannelKey = key, DisplayName = "C" });

            Assert.Equal(new[] { ErrorCode.RoomFull }, f.ErrorsTo(3));
        }

        [Fact]
        public void VoiceRateLimit_DropsExcessAudioWithoutTrippingGeneralLimiter()
        {
            var f = new HubFixture(new XcServerOptions { VoicePacketsPerSecond = 2, VoicePacketBurst = 2 });
            f.Connect(1, "A");
            f.Connect(2, "B");
            byte[] key = VoiceChannelKey.FromLobbyCode("rate-test");
            f.Send(1, new JoinVoiceChannelPacket { ChannelKey = key, DisplayName = "A" });
            f.Send(2, new JoinVoiceChannelPacket { ChannelKey = key, DisplayName = "B" });

            for (ushort i = 0; i < 5; i++)
            {
                f.Send(1, new VoiceAudioPacket { Sequence = i, OpusFrame = new byte[] { (byte)i } });
            }

            Assert.Equal(2, f.Sink.To<VoiceAudioPacket>(2).Count());
            Assert.Empty(f.ErrorsTo(1));
        }

        [Fact]
        public void VoiceOnlyAndMultiplayerSessions_SameUserId_Coexist()
        {
            var f = new HubFixture();
            f.Hub.OnConnected(1);
            var mpHello = new HelloPacket { ProtocolVersion = ProtocolInfo.ProtocolVersion, UserId = "same-user", UserName = "Erik" };
            mpHello.Capabilities.Add("XC.Multiplayer");
            f.Send(1, mpHello);

            f.Hub.OnConnected(2);
            var voiceHello = new HelloPacket { ProtocolVersion = ProtocolInfo.ProtocolVersion, UserId = "same-user", UserName = "Erik" };
            voiceHello.Capabilities.Add("XC.Voice");
            f.Send(2, voiceHello);

            // Neither session should have been replaced.
            Assert.DoesNotContain(f.Sink.Disconnects, d => d.SessionId == 1 || d.SessionId == 2);

            // A second voice-only session for the same user DOES replace session 2 (not session 1).
            f.Hub.OnConnected(3);
            f.Send(3, voiceHello);
            Assert.Contains(f.Sink.Disconnects, d => d.SessionId == 2 && d.Reason.Code == ErrorCode.Replaced);
            Assert.DoesNotContain(f.Sink.Disconnects, d => d.SessionId == 1);
        }

        [Fact]
        public void GameRoom_ProvidesNonEmptyVoiceTokenInRoomState()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);

            RoomStatePacket state1 = f.Sink.To<RoomStatePacket>(1).Single();
            RoomStatePacket state2 = f.Sink.To<RoomStatePacket>(2).Single();
            Assert.False(string.IsNullOrWhiteSpace(state1.VoiceToken));
            Assert.Equal(state1.VoiceToken, state2.VoiceToken);
        }
    }
}
