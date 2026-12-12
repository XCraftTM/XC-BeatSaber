#nullable enable
using System;
using System.Collections.Generic;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Gameplay;
using XC.Protocol.Packets.Lobby;
using XC.Protocol.Packets.Voice;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets
{
    /// <summary>
    /// Turns packets into frames and back. Frame = ushort id + byte version + payload.
    /// </summary>
    /// <remarks>
    /// The same instance is used by client and server so both always know the
    /// same packet set. Not thread-safe for <see cref="Encode"/> (shared writer);
    /// create one serializer per thread that sends.
    /// </remarks>
    public sealed class PacketSerializer
    {
        private readonly Dictionary<PacketId, Func<IXcPacket>> _factories = new Dictionary<PacketId, Func<IXcPacket>>();
        private readonly XcWriter _writer = new XcWriter(512);

        /// <summary>Creates a serializer that knows every packet of this protocol build.</summary>
        public PacketSerializer()
        {
            RegisterAll();
        }

        /// <summary>All registered packet ids (used by tests).</summary>
        public IEnumerable<PacketId> RegisteredIds => _factories.Keys;

        /// <summary>Creates an empty packet instance for <paramref name="id"/>.</summary>
        public IXcPacket Create(PacketId id)
        {
            if (!_factories.TryGetValue(id, out Func<IXcPacket>? factory))
            {
                throw new XcProtocolException($"Unknown packet id {(ushort)id}.");
            }

            return factory();
        }

        /// <summary>Encodes a packet into a new frame byte array.</summary>
        public byte[] Encode(IXcPacket packet)
        {
            _writer.Clear();
            _writer.WriteUShort((ushort)packet.Id);
            _writer.WriteByte(packet.Version);
            packet.Write(_writer);
            if (_writer.Length > ProtocolInfo.MaxPacketSizeBytes)
            {
                throw new XcProtocolException($"{packet.Id} is {_writer.Length} bytes, limit is {ProtocolInfo.MaxPacketSizeBytes}.");
            }

            return _writer.ToArray();
        }

        /// <summary>Decodes one frame. Throws <see cref="XcProtocolException"/> on invalid data.</summary>
        public IXcPacket Decode(byte[] data, int offset, int count)
        {
            if (count > ProtocolInfo.MaxPacketSizeBytes)
            {
                throw new XcProtocolException($"Frame is {count} bytes, limit is {ProtocolInfo.MaxPacketSizeBytes}.");
            }

            var reader = new XcReader(data, offset, count);
            var id = (PacketId)reader.ReadUShort();
            byte version = reader.ReadByte();
            if (version == 0)
            {
                throw new XcProtocolException("Packet version 0 is invalid.");
            }

            IXcPacket packet = Create(id);

            // Newer versions are accepted on purpose: fields are only appended,
            // so reading the known prefix and ignoring the rest is correct.
            packet.Read(reader, version);
            return packet;
        }

        /// <summary>Decodes a whole array as one frame.</summary>
        public IXcPacket Decode(byte[] data) => Decode(data, 0, data.Length);

        private void RegisterAll()
        {
            Register(() => new HelloPacket());
            Register(() => new WelcomePacket());
            Register(() => new ErrorPacket());
            Register(() => new PingPacket());
            Register(() => new PongPacket());
            Register(() => new ClientModsPacket());
            Register(() => new SetAvatarLookPacket());

            Register(() => new JoinRoomPacket());
            Register(() => new RoomStatePacket());
            Register(() => new PlayerJoinedPacket());
            Register(() => new PlayerLeftPacket());
            Register(() => new LeaveRoomPacket());
            Register(() => new SetPlayerStatePacket());
            Register(() => new PlayerStateChangedPacket());
            Register(() => new SelectLevelPacket());
            Register(() => new RoomSettingsPacket());
            Register(() => new KickPlayerPacket());
            Register(() => new TransferHostPacket());
            Register(() => new HostChangedPacket());
            Register(() => new RoomRulesPacket());
            Register(() => new SuggestPacket());
            Register(() => new PlayerSuggestionPacket());
            Register(() => new PlayerAvatarLookPacket());
            Register(() => new RerollCodePacket());
            Register(() => new RoomCodeChangedPacket());
            Register(() => new RoomCountdownPacket());
            Register(() => new PlayerPingsPacket());
            Register(() => new PickerChangedPacket());
            Register(() => new SetPlayerOptionsPacket());
            Register(() => new PlayerOptionsPacket());
            Register(() => new MapProgressPacket());
            Register(() => new PlayerMapProgressPacket());
            Register(() => new RequestMapSharePacket());
            Register(() => new MapShareStatusPacket());
            Register(() => new UploadMapSharePacket());
            Register(() => new CancelStartPacket());
            Register(() => new BanPlayerPacket());

            Register(() => new StartRequestPacket());
            Register(() => new LoadLevelPacket());
            Register(() => new LevelLoadedPacket());
            Register(() => new LevelStartPacket());
            Register(() => new ScoreUpdatePacket());
            Register(() => new PlayerScorePacket());
            Register(() => new LevelFinishedPacket());
            Register(() => new ResultsPacket());
            Register(() => new JoinRoundPacket());
            Register(() => new PoseUpdatePacket());
            Register(() => new PlayerPosePacket());
            Register(() => new NoteEventsPacket());
            Register(() => new PlayerNoteEventsPacket());
            Register(() => new StopRoundPacket());

            Register(() => new JoinVoiceChannelPacket());
            Register(() => new LeaveVoiceChannelPacket());
            Register(() => new VoiceChannelStatePacket());
            Register(() => new VoicePeerJoinedPacket());
            Register(() => new VoicePeerLeftPacket());
            Register(() => new VoiceMuteStatePacket());
            Register(() => new VoiceAudioPacket());
        }

        private void Register(Func<IXcPacket> factory)
        {
            PacketId id = factory().Id;
            if (_factories.ContainsKey(id))
            {
                throw new InvalidOperationException($"Packet id {id} registered twice.");
            }

            _factories[id] = factory;
        }
    }
}
