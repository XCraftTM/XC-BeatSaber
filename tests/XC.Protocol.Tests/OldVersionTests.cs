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

        [Fact]
        public void RoomSettingsV1_DefaultsNewerFields()
        {
            var writer = new XcWriter();
            writer.WriteUShort((ushort)PacketId.RoomSettings);
            writer.WriteByte(1);
            new RoomSettings { MaxPlayers = 6, ResultsTimeoutSec = 12, AllowScoreSubmission = true }.Write(writer);

            var packet = Assert.IsType<RoomSettingsPacket>(_serializer.Decode(writer.ToArray()));

            Assert.Equal(6, packet.Settings.MaxPlayers);
            Assert.Equal(12, packet.Settings.ResultsTimeoutSec);
            Assert.True(packet.Settings.AllowScoreSubmission);
            Assert.False(packet.Settings.IsPublic);
            Assert.Equal(PlayerLayout.Lanes, packet.Settings.Layout);
            Assert.Equal(SongPickMode.HostPicks, packet.Settings.SongSelection);
        }

        [Fact]
        public void RoomSettingsV2_ReadsLayoutAndDefaultsV3Fields()
        {
            var writer = new XcWriter();
            writer.WriteUShort((ushort)PacketId.RoomSettings);
            writer.WriteByte(2);
            new RoomSettings { MaxPlayers = 8, IsPublic = true, Layout = PlayerLayout.Gallery }.Write(writer);
            writer.WriteBool(true);
            writer.WriteByte((byte)PlayerLayout.Gallery);

            var packet = Assert.IsType<RoomSettingsPacket>(_serializer.Decode(writer.ToArray()));

            Assert.Equal(8, packet.Settings.MaxPlayers);
            Assert.True(packet.Settings.IsPublic);
            Assert.Equal(PlayerLayout.Gallery, packet.Settings.Layout);
            Assert.Equal(SongPickMode.HostPicks, packet.Settings.SongSelection);
            Assert.False(packet.Settings.PerPlayerDifficulty);
            Assert.False(packet.Settings.PerPlayerModifiers);
        }

        [Fact]
        public void RoomStateV4_DefaultsEmptyVoiceToken()
        {
            var writer = new XcWriter();
            writer.WriteUShort((ushort)PacketId.RoomState);
            writer.WriteByte(4);
            writer.WriteString("ABCDE", ProtocolInfo.RoomCodeLength);
            writer.WriteByte((byte)RoomPhase.Lobby);
            writer.WriteInt(1);
            var settings = new RoomSettings();
            settings.Write(writer);
            writer.WriteBool(false);
            writer.WriteUShort(0);
            writer.WriteLong(0);
            writer.WriteUShort(0);
            writer.WriteUShort(0);
            settings.WriteExtras(writer);
            writer.WriteByte((byte)RoomKind.Custom);
            writer.WriteByte((byte)DifficultyMask.All);
            writer.WriteByte((byte)StartStage.None);
            writer.WriteLong(0);
            settings.WriteExtras2(writer);
            writer.WriteInt(1);

            var state = Assert.IsType<RoomStatePacket>(_serializer.Decode(writer.ToArray()));
            Assert.Equal("ABCDE", state.RoomCode);
            Assert.Equal(string.Empty, state.VoiceToken);
        }

        [Fact]
        public void VoiceChannelKey_NormalizesLobbyCode_AndSeparatesDomains()
        {
            byte[] a = VoiceChannelKey.FromLobbyCode("  MyLobby-42 ");
            byte[] b = VoiceChannelKey.FromLobbyCode("mylobby-42");
            byte[] room = VoiceChannelKey.FromRoomToken("mylobby-42");

            Assert.Equal(VoiceChannelKey.KeyLengthBytes, a.Length);
            Assert.Equal(a, b);
            Assert.NotEqual(a, room);
            Assert.Throws<System.ArgumentException>(() => VoiceChannelKey.FromLobbyCode("ab"));
        }
    }
}
