#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Lobby;
using XC.Protocol.Serialization;
using Xunit;

namespace XC.Protocol.Tests
{
    /// <summary>
    /// "Read accepts every older version" (AGENTS.md §5.6): frames written by v1
    /// senders must decode with today's packet classes.
    /// </summary>
    public sealed class OldVersionTests
    {
        private readonly PacketSerializer _serializer = new PacketSerializer();

        [Fact]
        public void RoomStateV1_IsReadWithoutRules()
        {
            var writer = new XcWriter();
            writer.WriteUShort((ushort)PacketId.RoomState);
            writer.WriteByte(1);
            writer.WriteString("ABCDE", ProtocolInfo.RoomCodeLength);
            writer.WriteByte((byte)RoomPhase.Lobby);
            writer.WriteInt(7);
            new RoomSettings().Write(writer);
            writer.WriteBool(false);
            writer.WriteUShort(0);
            writer.WriteLong(0);

            var state = Assert.IsType<RoomStatePacket>(_serializer.Decode(writer.ToArray()));

            Assert.Equal("ABCDE", state.RoomCode);
            Assert.Equal(7, state.HostPlayerId);
            Assert.Empty(state.ForbiddenModIds);
            Assert.Empty(state.RuleViolatorIds);
        }

        [Fact]
        public void PlayerStateChangedV1_DefaultsToNoViolation()
        {
            var writer = new XcWriter();
            writer.WriteUShort((ushort)PacketId.PlayerStateChanged);
            writer.WriteByte(1);
            writer.WriteInt(3);
            writer.WriteBool(true);
            writer.WriteByte((byte)MapAvailability.Ready);

            var state = Assert.IsType<PlayerStateChangedPacket>(_serializer.Decode(writer.ToArray()));

            Assert.Equal(3, state.PlayerId);
            Assert.True(state.IsReady);
            Assert.False(state.ViolatesRules);
        }
    }
}
