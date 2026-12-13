#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using XC.Protocol.Models;
using XC.Protocol.Packets;
using XC.Protocol.Serialization;
using Xunit;

namespace XC.Protocol.Tests
{
    /// <summary>
    /// Generates and verifies deterministic binary protocol vectors shared with
    /// the native C++20 Quest implementation (<c>protocol/vectors/vectors.bin</c>).
    /// Set <c>XC_UPDATE_VECTORS=1</c> to regenerate the golden file.
    /// </summary>
    public sealed class GoldenVectorTests
    {
        private const byte KindRoundtrip = 0;
        private const byte KindOldVersion = 1;
        private const byte KindVoiceKey = 2;

        private const ushort VoiceKeyLobbyCode = 0;
        private const ushort VoiceKeyRoomToken = 1;

        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("XCV1");

        private readonly PacketSerializer _serializer = new PacketSerializer();

        [Fact]
        public void GoldenVectors_MatchCommittedBinary()
        {
            byte[] generated = BuildVectorFile(_serializer);
            string vectorPath = ResolveVectorPath();

            if (string.Equals(Environment.GetEnvironmentVariable("XC_UPDATE_VECTORS"), "1", StringComparison.Ordinal))
            {
                string? directory = Path.GetDirectoryName(vectorPath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllBytes(vectorPath, generated);
            }

            Assert.True(
                File.Exists(vectorPath),
                $"Golden vector file not found at '{vectorPath}'. Run with XC_UPDATE_VECTORS=1 to generate it.");

            byte[] committed = File.ReadAllBytes(vectorPath);
            Assert.Equal(committed, generated);
        }

        [Fact]
        public void GoldenVectors_AllEntriesAreValid()
        {
            List<VectorEntry> entries = BuildEntries(_serializer);
            int expectedPacketCount = _serializer.RegisteredIds.Count();

            Assert.Equal(expectedPacketCount * 2, entries.Count(e => e.Kind == KindRoundtrip));
            Assert.Equal(7, entries.Count(e => e.Kind == KindOldVersion));
            Assert.Equal(3, entries.Count(e => e.Kind == KindVoiceKey));

            foreach (VectorEntry entry in entries)
            {
                if (entry.Kind == KindRoundtrip)
                {
                    IXcPacket decoded = _serializer.Decode(entry.Payload);
                    Assert.Equal((PacketId)entry.Id, decoded.Id);
                    Assert.Equal(entry.Payload, _serializer.Encode(decoded));
                }
                else if (entry.Kind == KindOldVersion)
                {
                    IXcPacket decoded = _serializer.Decode(entry.Payload);
                    Assert.Equal((PacketId)entry.Id, decoded.Id);
                }
                else if (entry.Kind == KindVoiceKey)
                {
                    Assert.Equal(VoiceChannelKey.KeyLengthBytes, entry.Payload.Length);
                }
            }
        }

        private static byte[] BuildVectorFile(PacketSerializer serializer)
        {
            List<VectorEntry> entries = BuildEntries(serializer);
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);

            writer.Write(Magic);
            writer.Write((uint)entries.Count);

            foreach (VectorEntry entry in entries)
            {
                byte[] nameBytes = Encoding.UTF8.GetBytes(entry.Name);
                if (nameBytes.Length > ushort.MaxValue)
                {
                    throw new InvalidOperationException($"Vector name too long: {entry.Name}");
                }

                writer.Write(entry.Kind);
                writer.Write(entry.Id);
                writer.Write((ushort)nameBytes.Length);
                writer.Write(nameBytes);
                writer.Write((uint)entry.Payload.Length);
                writer.Write(entry.Payload);
            }

            writer.Flush();
            return stream.ToArray();
        }

        private static List<VectorEntry> BuildEntries(PacketSerializer serializer)
        {
            var entries = new List<VectorEntry>();

            // 1. All registered packets in PacketId ascending order (typical + max).
            foreach (PacketId id in serializer.RegisteredIds.OrderBy(p => (ushort)p))
            {
                IXcPacket typical = PacketSamples.Create(id, max: false);
                entries.Add(new VectorEntry(KindRoundtrip, (ushort)id, $"{id}.typical", serializer.Encode(typical)));

                IXcPacket max = PacketSamples.Create(id, max: true);
                entries.Add(new VectorEntry(KindRoundtrip, (ushort)id, $"{id}.max", serializer.Encode(max)));
            }

            // 2. Old-version frames matching OldVersionTests.cs.
            entries.Add(new VectorEntry(KindOldVersion, (ushort)PacketId.RoomState, "RoomState.v1", BuildRoomStateV1()));
            entries.Add(new VectorEntry(KindOldVersion, (ushort)PacketId.PlayerStateChanged, "PlayerStateChanged.v1", BuildPlayerStateChangedV1()));
            entries.Add(new VectorEntry(KindOldVersion, (ushort)PacketId.RoomSettings, "RoomSettings.v1", BuildRoomSettingsV1()));
            entries.Add(new VectorEntry(KindOldVersion, (ushort)PacketId.RoomSettings, "RoomSettings.v2", BuildRoomSettingsV2()));
            entries.Add(new VectorEntry(KindOldVersion, (ushort)PacketId.RoomState, "RoomState.v4", BuildRoomStateV4()));

            foreach (var id in new[] { PacketId.Suggest, PacketId.PlayerSuggestion })
            {
                var writer = new XcWriter();
                writer.WriteUShort((ushort)id);
                writer.WriteByte(1);
                if (id == PacketId.PlayerSuggestion)
                {
                    writer.WriteInt(7);
                }

                new Suggestion { Level = new LevelSelection { SongName = "Legacy" } }.Write(writer);
                entries.Add(new VectorEntry(KindOldVersion, (ushort)id, $"{id}.v1", writer.ToArray()));
            }

            // 3. VoiceChannelKey vectors.
            entries.Add(new VectorEntry(KindVoiceKey, VoiceKeyLobbyCode, "  MyLobby-42 ", VoiceChannelKey.FromLobbyCode("  MyLobby-42 ")));
            entries.Add(new VectorEntry(KindVoiceKey, VoiceKeyLobbyCode, "xc-test-lobby", VoiceChannelKey.FromLobbyCode("xc-test-lobby")));
            entries.Add(new VectorEntry(KindVoiceKey, VoiceKeyRoomToken, "mylobby-42", VoiceChannelKey.FromRoomToken("mylobby-42")));

            return entries;
        }

        private static byte[] BuildRoomStateV1()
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
            return writer.ToArray();
        }

        private static byte[] BuildPlayerStateChangedV1()
        {
            var writer = new XcWriter();
            writer.WriteUShort((ushort)PacketId.PlayerStateChanged);
            writer.WriteByte(1);
            writer.WriteInt(3);
            writer.WriteBool(true);
            writer.WriteByte((byte)MapAvailability.Ready);
            return writer.ToArray();
        }

        private static byte[] BuildRoomSettingsV1()
        {
            var writer = new XcWriter();
            writer.WriteUShort((ushort)PacketId.RoomSettings);
            writer.WriteByte(1);
            new RoomSettings { MaxPlayers = 6, ResultsTimeoutSec = 12, AllowScoreSubmission = true }.Write(writer);
            return writer.ToArray();
        }

        private static byte[] BuildRoomSettingsV2()
        {
            var writer = new XcWriter();
            writer.WriteUShort((ushort)PacketId.RoomSettings);
            writer.WriteByte(2);
            new RoomSettings { MaxPlayers = 8, IsPublic = true, Layout = PlayerLayout.Gallery }.Write(writer);
            writer.WriteBool(true);
            writer.WriteByte((byte)PlayerLayout.Gallery);
            return writer.ToArray();
        }

        private static byte[] BuildRoomStateV4()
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
            return writer.ToArray();
        }

        private static string ResolveVectorPath()
        {
            string? dir = AppContext.BaseDirectory;
            while (!string.IsNullOrEmpty(dir))
            {
                if (File.Exists(Path.Combine(dir, "XC.NoGame.slnf")) || File.Exists(Path.Combine(dir, "XC.sln")))
                {
                    return Path.Combine(dir, "protocol", "vectors", "vectors.bin");
                }

                dir = Directory.GetParent(dir)?.FullName;
            }

            throw new InvalidOperationException("Could not locate repository root from " + AppContext.BaseDirectory);
        }

        private readonly struct VectorEntry
        {
            public VectorEntry(byte kind, ushort id, string name, byte[] payload)
            {
                Kind = kind;
                Id = id;
                Name = name;
                Payload = payload;
            }

            public byte Kind { get; }

            public ushort Id { get; }

            public string Name { get; }

            public byte[] Payload { get; }
        }
    }
}
