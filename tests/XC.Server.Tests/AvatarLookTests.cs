#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Lobby;
using Xunit;

namespace XC.Server.Tests
{
    /// <summary>Avatar looks (vanilla avatars) reach everybody in the room, in both join directions.</summary>
    public sealed class AvatarLookTests
    {
        private static SetAvatarLookPacket Look(byte marker)
        {
            var look = new AvatarLook();
            look.Entries.Add((42u, new[] { marker }));
            return new SetAvatarLookPacket { Look = look };
        }

        [Fact]
        public void Look_IsRelayedInsideTheRoom()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);
            f.Send(2, Look(7));
            Assert.Equal(7, f.Sink.LastTo<PlayerAvatarLookPacket>(1).Look.Entries[0].Data[0]);
        }

        [Fact]
        public void Join_ExchangesLooksBothWays()
        {
            var f = new HubFixture();
            string code = f.CreateRoomWithPlayers(1);
            f.Send(1, Look(1));
            f.Connect(2);
            f.Send(2, Look(2));   // set before joining
            f.Send(2, new JoinRoomPacket { RoomCode = code });

            Assert.Equal(1, f.Sink.LastTo<PlayerAvatarLookPacket>(2).PlayerId);
            Assert.Equal(2, f.Sink.LastTo<PlayerAvatarLookPacket>(1).PlayerId);
        }
    }
}
