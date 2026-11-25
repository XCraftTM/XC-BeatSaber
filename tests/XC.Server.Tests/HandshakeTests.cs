#nullable enable
using System.Linq;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Lobby;
using XC.Server.Configuration;
using Xunit;

namespace XC.Server.Tests
{
    public sealed class HandshakeTests
    {
        [Fact]
        public void ValidHello_IsAnsweredWithWelcome()
        {
            var f = new HubFixture();
            f.Connect(1);

            WelcomePacket welcome = f.Sink.LastTo<WelcomePacket>(1);
            Assert.Equal(1, welcome.PlayerId);
            Assert.Equal(f.Clock.NowMs, welcome.ServerTimeMs);
        }

        [Fact]
        public void WrongProtocolVersion_DisconnectsWithClearReason()
        {
            var f = new HubFixture();
            f.Hub.OnConnected(1);
            f.Send(1, new HelloPacket { ProtocolVersion = ProtocolInfo.ProtocolVersion + 1, UserName = "Old" });

            (int id, ErrorPacket reason) = Assert.Single(f.Sink.Disconnects);
            Assert.Equal(1, id);
            Assert.Equal(ErrorCode.IncompatibleProtocol, reason.Code);
            Assert.True(reason.IsFatal);
        }

        [Fact]
        public void PacketBeforeHello_Disconnects()
        {
            var f = new HubFixture();
            f.Hub.OnConnected(1);
            f.Send(1, new JoinRoomPacket { RoomCode = "ABCDE" });

            Assert.Equal(ErrorCode.HandshakeRequired, Assert.Single(f.Sink.Disconnects).Reason.Code);
        }

        [Fact]
        public void MissingHello_TimesOut()
        {
            var f = new HubFixture();
            f.Hub.OnConnected(1);
            f.Clock.Advance(f.Options.HandshakeTimeoutSec * 1000 - 1);
            f.Hub.Tick();
            Assert.Empty(f.Sink.Disconnects);

            f.Clock.Advance(1);
            f.Hub.Tick();
            Assert.Equal(ErrorCode.HandshakeRequired, Assert.Single(f.Sink.Disconnects).Reason.Code);
        }

        [Fact]
        public void Ping_IsAnsweredWithServerTime()
        {
            var f = new HubFixture();
            f.Connect(1);
            f.Send(1, new PingPacket { ClientTimeMs = 42 });

            PongPacket pong = f.Sink.LastTo<PongPacket>(1);
            Assert.Equal(42, pong.ClientTimeMs);
            Assert.Equal(f.Clock.NowMs, pong.ServerTimeMs);
        }

        [Fact]
        public void ControlCharactersInName_AreRemoved()
        {
            var f = new HubFixture();
            string code = f.CreateRoomWithPlayers(0);
            f.Connect(1, "\u0007\n  ");
            f.Send(1, new JoinRoomPacket { RoomCode = code });

            Assert.Equal("Player", f.Sink.LastTo<RoomStatePacket>(1).Players.Single().Info.Name);
        }

        [Fact]
        public void PacketFlood_IsRateLimited()
        {
            var f = new HubFixture(new XcServerOptions { PacketBurst = 10, PacketsPerSecond = 10 });
            f.Connect(1); // Hello uses one token.

            for (int i = 0; i < 20; i++)
            {
                f.Send(1, new PingPacket { ClientTimeMs = i });
            }

            Assert.Equal(9, f.Sink.To<PongPacket>(1).Count());
            Assert.Single(f.ErrorsTo(1), ErrorCode.RateLimited);

            // Tokens refill over time.
            f.Clock.Advance(1000);
            f.Send(1, new PingPacket());
            Assert.Equal(10, f.Sink.To<PongPacket>(1).Count());
        }

        [Fact]
        public void ManyInvalidPackets_Disconnect()
        {
            var f = new HubFixture();
            f.Connect(1);
            for (int i = 0; i < 20; i++)
            {
                f.Hub.OnInvalidPacket(1, "garbage");
            }

            Assert.Equal(ErrorCode.InvalidPacket, Assert.Single(f.Sink.Disconnects).Reason.Code);
        }
    }
}
