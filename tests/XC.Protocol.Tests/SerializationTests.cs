#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Lobby;
using XC.Protocol.Serialization;
using Xunit;

namespace XC.Protocol.Tests
{
    /// <summary>Tests for <see cref="XcWriter"/> / <see cref="XcReader"/> and value validation.</summary>
    public sealed class SerializationTests
    {
        [Fact]
        public void PrimitiveValues_Roundtrip()
        {
            var writer = new XcWriter(1);
            writer.WriteByte(250);
            writer.WriteBool(true);
            writer.WriteUShort(65_000);
            writer.WriteInt(-123_456);
            writer.WriteUInt(4_000_000_000);
            writer.WriteLong(long.MinValue);
            writer.WriteFloat(1.5f);
            writer.WriteString("Grüße €", 16);

            var reader = new XcReader(writer.ToArray());

            Assert.Equal(250, reader.ReadByte());
            Assert.True(reader.ReadBool());
            Assert.Equal(65_000, reader.ReadUShort());
            Assert.Equal(-123_456, reader.ReadInt());
            Assert.Equal(4_000_000_000u, reader.ReadUInt());
            Assert.Equal(long.MinValue, reader.ReadLong());
            Assert.Equal(1.5f, reader.ReadFloat());
            Assert.Equal("Grüße €", reader.ReadString(16));
            Assert.Equal(0, reader.Remaining);
        }

        [Fact]
        public void WriteString_OverLimit_Throws()
        {
            var writer = new XcWriter();
            Assert.Throws<XcProtocolException>(() => writer.WriteString("123456", 5));
        }

        [Fact]
        public void ReadString_OverLimit_Throws()
        {
            var writer = new XcWriter();
            writer.WriteString("123456", 6);
            Assert.Throws<XcProtocolException>(() => new XcReader(writer.ToArray()).ReadString(5));
        }

        [Fact]
        public void ReadString_InvalidUtf8_Throws()
        {
            byte[] data = { 2, 0, 0xC3, 0x28 };
            Assert.Throws<XcProtocolException>(() => new XcReader(data).ReadString(10));
        }

        [Fact]
        public void ReadBool_ValueTwo_Throws()
        {
            Assert.Throws<XcProtocolException>(() => new XcReader(new byte[] { 2 }).ReadBool());
        }

        [Fact]
        public void ReadEnum_UndefinedValue_Throws()
        {
            Assert.Throws<XcProtocolException>(() => new XcReader(new byte[] { 200 }).ReadEnum<RoomPhase>());
        }

        [Fact]
        public void ReadFloat_NaN_Throws()
        {
            var writer = new XcWriter();
            writer.WriteFloat(float.NaN);
            Assert.Throws<XcProtocolException>(() => new XcReader(writer.ToArray()).ReadFloat());
        }

        [Fact]
        public void ListCount_OverLimit_IsRejected()
        {
            // A RoomState claiming 11 players must be dropped before allocating anything.
            var writer = new XcWriter();
            writer.WriteUShort((ushort)PacketId.RoomState);
            writer.WriteByte(1);
            writer.WriteString("ABCDE", ProtocolInfo.RoomCodeLength);
            writer.WriteByte((byte)RoomPhase.Lobby);
            writer.WriteInt(1);
            new RoomSettings().Write(writer);
            writer.WriteBool(false);
            writer.WriteUShort(ProtocolInfo.MaxPlayersPerRoom + 1);

            Assert.Throws<XcProtocolException>(() => new PacketSerializer().Decode(writer.ToArray()));
        }

        [Fact]
        public void Encode_ListOverLimit_Throws()
        {
            var packet = new RoomStatePacket { RoomCode = "ABCDE" };
            for (int i = 0; i <= ProtocolInfo.MaxPlayersPerRoom; i++)
            {
                packet.Players.Add(new RoomPlayer());
            }

            Assert.Throws<XcProtocolException>(() => new PacketSerializer().Encode(packet));
        }

        [Fact]
        public void LevelRef_CustomLevelHash_IsExtracted()
        {
            const string hash = "abcdef0123456789abcdef0123456789abcdef01";
            var level = new LevelRef { LevelId = "custom_level_" + hash };
            Assert.Equal(hash.ToUpperInvariant(), level.CustomLevelHash);
            Assert.Null(new LevelRef { LevelId = "100Bills" }.CustomLevelHash);
            Assert.Null(new LevelRef { LevelId = "custom_level_abcdef0123" }.CustomLevelHash);
            Assert.Null(new LevelRef { LevelId = "custom_level_/../../UserData" }.CustomLevelHash);
            Assert.Null(new LevelRef { LevelId = "custom_level_" + new string('G', 40) }.CustomLevelHash);
        }

        [Fact]
        public void RoomSettings_Clamped_ForcesRanges()
        {
            var settings = new RoomSettings { MaxPlayers = 200, ResultsTimeoutSec = 9999 }.Clamped(serverMaxPlayers: 6);
            Assert.Equal(6, settings.MaxPlayers);
            Assert.Equal(RoomSettings.MaxResultsTimeoutSec, settings.ResultsTimeoutSec);

            Assert.Equal(RoomSettings.MinMaxPlayers, new RoomSettings { MaxPlayers = 0 }.Clamped(10).MaxPlayers);
        }

        [Fact]
        public void ScoreSnapshot_Validation()
        {
            Assert.True(new ScoreSnapshot { AccuracyBasisPoints = 10_000, EnergyPercent = 100 }.IsValid());
            Assert.False(new ScoreSnapshot { AccuracyBasisPoints = 10_001 }.IsValid());
            Assert.False(new ScoreSnapshot { Score = -1 }.IsValid());
            Assert.False(new ScoreSnapshot { EnergyPercent = 101 }.IsValid());
        }
    }
}
