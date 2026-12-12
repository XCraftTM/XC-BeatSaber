#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using XC.Protocol.Models;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Lobby;
using XC.Protocol.Serialization;
using Xunit;

namespace XC.Protocol.Tests
{
    /// <summary>
    /// Roundtrip, size and compatibility tests for every registered packet
    /// (AGENTS.md §6.2). New packets are picked up automatically via the serializer.
    /// </summary>
    public sealed class PacketRoundtripTests
    {
        private readonly PacketSerializer _serializer = new PacketSerializer();

        public static IEnumerable<object[]> AllPacketIds() =>
            new PacketSerializer().RegisteredIds.Select(id => new object[] { id });

        [Theory]
        [MemberData(nameof(AllPacketIds))]
        public void Roundtrip_ReproducesIdenticalBytes(PacketId id)
        {
            foreach (bool max in new[] { false, true })
            {
                IXcPacket original = PacketSamples.Create(id, max);
                byte[] encoded = _serializer.Encode(original);

                IXcPacket decoded = _serializer.Decode(encoded);

                Assert.IsType(original.GetType(), decoded);
                Assert.Equal(encoded, _serializer.Encode(decoded));
            }
        }

        [Theory]
        [MemberData(nameof(AllPacketIds))]
        public void MaxSample_FitsDeclaredPayloadSizeAndFrameLimit(PacketId id)
        {
            IXcPacket packet = PacketSamples.Create(id, max: true);
            int payloadBytes = _serializer.Encode(packet).Length - ProtocolInfo.FrameHeaderSizeBytes;

            int declaredMax = GetDeclaredMaxPayload(packet.GetType());

            Assert.True(payloadBytes <= declaredMax, $"{id}: {payloadBytes} bytes > declared {declaredMax}.");
            Assert.True(declaredMax + ProtocolInfo.FrameHeaderSizeBytes <= ProtocolInfo.MaxPacketSizeBytes,
                $"{id}: declared max {declaredMax} does not fit into one frame.");
        }

        [Theory]
        [MemberData(nameof(AllPacketIds))]
        public void NewerVersionWithAppendedFields_IsReadByThisBuild(PacketId id)
        {
            IXcPacket original = PacketSamples.Create(id, max: false);
            byte[] encoded = _serializer.Encode(original);

            // Simulate a future version: higher version byte and extra trailing bytes.
            byte[] future = encoded.Concat(new byte[] { 1, 2, 3, 4 }).ToArray();
            future[2] = (byte)(original.Version + 1);

            IXcPacket decoded = _serializer.Decode(future);

            Assert.Equal(encoded, _serializer.Encode(decoded));
        }

        [Theory]
        [MemberData(nameof(AllPacketIds))]
        public void TruncatedFrame_IsRejected(PacketId id)
        {
            byte[] encoded = _serializer.Encode(PacketSamples.Create(id, max: false));

            // Every packet field is mandatory, so any cut must fail cleanly.
            for (int length = 0; length < encoded.Length; length++)
            {
                Assert.Throws<XcProtocolException>(() => _serializer.Decode(encoded, 0, length));
            }
        }

        [Fact]
        public void EveryPacketId_IsRegistered()
        {
            PacketId[] all = (PacketId[])Enum.GetValues(typeof(PacketId));
            Assert.Equal(all.OrderBy(x => x), _serializer.RegisteredIds.OrderBy(x => x));
        }

        [Fact]
        public void UnknownPacketId_IsRejected()
        {
            byte[] frame = { 0xFF, 0xFF, 1 };
            Assert.Throws<XcProtocolException>(() => _serializer.Decode(frame));
        }

        [Fact]
        public void PacketVersionZero_IsRejected()
        {
            byte[] frame = _serializer.Encode(PacketSamples.Create(PacketId.Ping, max: false));
            frame[2] = 0;
            Assert.Throws<XcProtocolException>(() => _serializer.Decode(frame));
        }

        [Fact]
        public void OversizedFrame_IsRejected()
        {
            var frame = new byte[ProtocolInfo.MaxPacketSizeBytes + 1];
            Assert.Throws<XcProtocolException>(() => _serializer.Decode(frame));
        }

        private static int GetDeclaredMaxPayload(Type packetType)
        {
            FieldInfo? field = packetType.GetField("MaxPayloadSizeBytes", BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(field);
            return (int)field!.GetValue(null)!;
        }
    
        [Fact]
        public void RoomStateV3_WithoutV4Fields_ReadsDefaults()
        {
            var serializer = _serializer;
            var state = (RoomStatePacket)PacketSamples.Create(PacketId.RoomState, max: false);
            byte[] v4 = serializer.Encode(state);
            byte[] v3 = v4.Take(v4.Length - (RoomSettings.Extras2SizeBytes + 4)).ToArray();
            v3[2] = 3;
            var read = (RoomStatePacket)serializer.Decode(v3);

            Assert.Equal(SongPickMode.HostPicks, read.Settings.SongSelection);
            Assert.Equal(RoomSettings.DefaultCountdownSec, read.Settings.CountdownSec);
            Assert.Equal(0, read.PickerPlayerId);
            Assert.Equal(RoomKind.QuickPlay, read.Kind);
        }

        [Fact]
        public void RoomStateV2_WithoutV3Fields_ReadsDefaults()
        {
            var serializer = _serializer;
            var state = (RoomStatePacket)PacketSamples.Create(PacketId.RoomState, max: false);
            byte[] v3 = serializer.Encode(state);

            // v3 appended settings extras (2), kind (1), difficulties (1), start stage (1), countdown end (8); v4 more.
            byte[] v2 = v3.Take(v3.Length - (RoomSettings.ExtrasSizeBytes + 1 + 1 + 1 + 8 + RoomSettings.Extras2SizeBytes + 4)).ToArray();
            v2[2] = 2;
            var read = (RoomStatePacket)serializer.Decode(v2);

            Assert.Equal(RoomKind.Custom, read.Kind);
            Assert.False(read.Settings.IsPublic);
            Assert.Equal(PlayerLayout.Lanes, read.Settings.Layout);
            Assert.Equal(DifficultyMask.All, read.Difficulties);
        }

        [Fact]
        public void RoomSettings_FrontLayout_RoundtripsAndClamps()
        {
            var settings = new RoomSettings { Layout = PlayerLayout.Front };
            RoomSettings clamped = settings.Clamped(2);
            Assert.Equal(PlayerLayout.Front, clamped.Layout);

            var packet = new RoomSettingsPacket { Settings = clamped };
            var decoded = (RoomSettingsPacket)_serializer.Decode(_serializer.Encode(packet));
            Assert.Equal(PlayerLayout.Front, decoded.Settings.Layout);
        }

        [Fact]
        public void BanPlayerAndBanEnums_Roundtrip()
        {
            var ban = new BanPlayerPacket { PlayerId = 42 };
            var decodedBan = Assert.IsType<BanPlayerPacket>(_serializer.Decode(_serializer.Encode(ban)));
            Assert.Equal(PacketId.BanPlayer, decodedBan.Id);
            Assert.Equal(DeliveryChannel.ReliableOrdered, decodedBan.Channel);
            Assert.Equal(1, decodedBan.Version);
            Assert.Equal(42, decodedBan.PlayerId);

            var left = new PlayerLeftPacket { PlayerId = 42, Reason = PlayerLeftReason.Banned };
            var decodedLeft = Assert.IsType<PlayerLeftPacket>(_serializer.Decode(_serializer.Encode(left)));
            Assert.Equal(42, decodedLeft.PlayerId);
            Assert.Equal(PlayerLeftReason.Banned, decodedLeft.Reason);

            var bannedErr = new ErrorPacket { Code = ErrorCode.Banned, Message = "You were banned.", IsFatal = false };
            var decodedErr = Assert.IsType<ErrorPacket>(_serializer.Decode(_serializer.Encode(bannedErr)));
            Assert.Equal(ErrorCode.Banned, decodedErr.Code);
            Assert.Equal("You were banned.", decodedErr.Message);
            Assert.False(decodedErr.IsFatal);

            var timeoutErr = new ErrorPacket { Code = ErrorCode.Timeout, Message = "Heartbeat timeout.", IsFatal = true };
            var decodedTimeout = Assert.IsType<ErrorPacket>(_serializer.Decode(_serializer.Encode(timeoutErr)));
            Assert.Equal(ErrorCode.Timeout, decodedTimeout.Code);
            Assert.True(decodedTimeout.IsFatal);
        }
    }
}
