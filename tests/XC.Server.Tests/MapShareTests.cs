#nullable enable
using System.Linq;
using XC.Protocol.Models;
using XC.Protocol.Packets.Lobby;
using Xunit;

namespace XC.Server.Tests
{
    /// <summary>Maps not on BeatSaver: passed from a player who has them through the server.</summary>
    public sealed class MapShareTests
    {
        private const string Hash = "0123456789ABCDEF0123456789ABCDEF01234567";

        private static HubFixture RoomWithCustomMap()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(3);
            LevelSelection selection = HubFixture.DemoSelection();
            selection.Level.LevelId = "custom_level_" + Hash;
            f.Send(1, new SelectLevelPacket { Selection = selection });
            f.Send(1, new SetPlayerStatePacket { MapAvailability = MapAvailability.Ready });   // host has it
            return f;
        }

        [Fact]
        public void Request_AsksAHolder_UploadIsStored_WaitingPlayersAreTold()
        {
            HubFixture f = RoomWithCustomMap();
            f.Send(2, new RequestMapSharePacket { Hash = Hash.ToLowerInvariant() });
            f.Send(3, new RequestMapSharePacket { Hash = Hash });

            UploadMapSharePacket ask = f.Sink.LastTo<UploadMapSharePacket>(1);
            Assert.Single(f.Sink.To<UploadMapSharePacket>(1));   // asked once for both
            Assert.False(f.Hub.AcceptSharedMap(Hash, "wrong", new byte[] { 1 }));
            Assert.True(f.Hub.AcceptSharedMap(Hash, ask.Token, new byte[] { 1, 2, 3 }));

            Assert.True(f.Sink.LastTo<MapShareStatusPacket>(2).Available);
            Assert.True(f.Sink.LastTo<MapShareStatusPacket>(3).Available);
            Assert.Equal(new byte[] { 1, 2, 3 }, f.Hub.GetSharedMap(Hash));
            Assert.False(f.Hub.AcceptSharedMap(Hash, ask.Token, new byte[] { 9 }));   // token used up
        }

        [Fact]
        public void LaterRequest_GetsTheCachedMapRightAway()
        {
            HubFixture f = RoomWithCustomMap();
            f.Send(2, new RequestMapSharePacket { Hash = Hash });
            f.Hub.AcceptSharedMap(Hash, f.Sink.LastTo<UploadMapSharePacket>(1).Token, new byte[] { 7 });

            f.Send(3, new RequestMapSharePacket { Hash = Hash });
            Assert.True(f.Sink.LastTo<MapShareStatusPacket>(3).Available);
            Assert.Single(f.Sink.To<UploadMapSharePacket>(1));
        }

        [Fact]
        public void NobodyHasTheMap_RequestFails()
        {
            HubFixture f = RoomWithCustomMap();
            f.Send(1, new SetPlayerStatePacket { MapAvailability = MapAvailability.Unavailable });
            f.Send(2, new RequestMapSharePacket { Hash = Hash });

            Assert.False(f.Sink.LastTo<MapShareStatusPacket>(2).Available);
        }

        [Fact]
        public void OnlyTheRoomsSelectionCanBeRequested()
        {
            HubFixture f = RoomWithCustomMap();
            f.Send(2, new RequestMapSharePacket { Hash = "FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF" });
            Assert.Equal(ErrorCode.InvalidState, f.ErrorsTo(2).Last());
            Assert.Empty(f.Sink.To<UploadMapSharePacket>(1));
        }

        [Fact]
        public void UploadTimeout_TellsTheWaitingPlayers()
        {
            HubFixture f = RoomWithCustomMap();
            f.Send(2, new RequestMapSharePacket { Hash = Hash });
            f.AdvanceWithHeartbeats(f.Options.MapShareUploadTimeoutSec * 1000L, 1, 2, 3);

            Assert.Empty(f.Sink.Disconnects);
            Assert.False(f.Sink.LastTo<MapShareStatusPacket>(2).Available);
        }

        [Fact]
        public void UploaderDisconnect_NotifiesWaitingPlayersAtOnce()
        {
            HubFixture f = RoomWithCustomMap();
            f.Send(2, new RequestMapSharePacket { Hash = Hash });
            Assert.True(f.Hub.IsValidSharedMapUpload(Hash, f.Sink.LastTo<UploadMapSharePacket>(1).Token));

            f.Hub.OnDisconnected(1);
            Assert.False(f.Sink.LastTo<MapShareStatusPacket>(2).Available);
        }
    }
}
