#nullable enable
using System.Collections.Generic;
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Server → client: Full snapshot of a room. Sent to a player right after joining.</summary>
    /// <remarks>
    /// Id: RoomState · Version: 6 · Channel: ReliableOrdered · Docs: docs/protocol.md#roomstate
    /// v2: appended ForbiddenModIds and RuleViolatorIds (#5).
    /// v5: appended VoiceToken for multiplayer-only voice chat (docs/features/voice-chat.md).
    /// v6: appended Selection.RequiredCapabilities when Selection != null.
    /// </remarks>
    public sealed class RoomStatePacket : IXcPacket
    {
        /// <summary>Maximum length of <see cref="VoiceToken"/> in characters.</summary>
        public const int MaxVoiceTokenLength = 48;

        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 2 + ProtocolInfo.RoomCodeLength * 3 + 1 + 4 + RoomSettings.SizeBytes + 1 + LevelSelection.MaxSizeBytes + 2 + ProtocolInfo.MaxPlayersPerRoom * RoomPlayer.MaxSizeBytes + 8 /* v3: */ + RoomSettings.ExtrasSizeBytes + 1 + 1 + 1 + 8 /* v4: */ + RoomSettings.Extras2SizeBytes + 4
            + 2 + ProtocolInfo.MaxForbiddenMods * (2 + ProtocolInfo.MaxModIdLength * 3) + 2 + ProtocolInfo.MaxPlayersPerRoom * 4
            /* v5: */ + 2 + MaxVoiceTokenLength * 3
            /* v6: */ + LevelSelection.MaxRequiredCapabilitiesBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.RoomState;

        /// <inheritdoc />
        public byte Version => 6;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Room code.</summary>
        public string RoomCode { get; set; } = string.Empty;

        /// <summary>Current phase.</summary>
        public RoomPhase Phase { get; set; }

        /// <summary>Player id of the host.</summary>
        public int HostPlayerId { get; set; }

        /// <summary>Room settings.</summary>
        public RoomSettings Settings { get; set; } = new RoomSettings();

        /// <summary>Selected level, or null if the host has not picked one.</summary>
        public LevelSelection? Selection { get; set; }

        /// <summary>Everybody in the room, including the receiver.</summary>
        public List<RoomPlayer> Players { get; } = new List<RoomPlayer>();

        /// <summary>Start time of the running round (Playing phase), otherwise 0. Needed later for jump-in (#6) and lobby music (#4).</summary>
        public long RoundStartTimeServerMs { get; set; }

        /// <summary>v2: mods forbidden by the room rules.</summary>
        public List<string> ForbiddenModIds { get; } = new List<string>();

        /// <summary>v2: players that currently have a forbidden mod enabled.</summary>
        public List<int> RuleViolatorIds { get; } = new List<int>();

        /// <summary>v3: who runs the room.</summary>
        public RoomKind Kind { get; set; }

        /// <summary>v3: allowed difficulties (Quick Play), <see cref="DifficultyMask.All"/> otherwise.</summary>
        public DifficultyMask Difficulties { get; set; } = DifficultyMask.All;

        /// <summary>v3: start progress (waiting for maps / countdown).</summary>
        public StartStage StartStage { get; set; }

        /// <summary>v3: server time the current start stage ends, 0 if none runs.</summary>
        public long CountdownEndServerMs { get; set; }

        /// <summary>v4: player who may choose the level (host, or the picker of RoundRobin/RandomPlayer).</summary>
        public int PickerPlayerId { get; set; }

        /// <summary>v5: server-issued token for this room's private voice channel (empty if none).</summary>
        public string VoiceToken { get; set; } = string.Empty;

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteString(RoomCode, ProtocolInfo.RoomCodeLength);
            writer.WriteByte((byte)Phase);
            writer.WriteInt(HostPlayerId);
            Settings.Write(writer);
            writer.WriteBool(Selection != null);
            Selection?.Write(writer);
            writer.WriteCount(Players.Count, ProtocolInfo.MaxPlayersPerRoom);
            foreach (RoomPlayer item in Players)
            {
                item.Write(writer);
            }
            writer.WriteLong(RoundStartTimeServerMs);
            writer.WriteCount(ForbiddenModIds.Count, ProtocolInfo.MaxForbiddenMods);
            foreach (string id in ForbiddenModIds)
            {
                writer.WriteString(id, ProtocolInfo.MaxModIdLength);
            }

            writer.WriteCount(RuleViolatorIds.Count, ProtocolInfo.MaxPlayersPerRoom);
            foreach (int id in RuleViolatorIds)
            {
                writer.WriteInt(id);
            }

            Settings.WriteExtras(writer);
            writer.WriteByte((byte)Kind);
            writer.WriteByte((byte)Difficulties);
            writer.WriteByte((byte)StartStage);
            writer.WriteLong(CountdownEndServerMs);
            Settings.WriteExtras2(writer);
            writer.WriteInt(PickerPlayerId);
            writer.WriteString(VoiceToken, MaxVoiceTokenLength);
            Selection?.WriteRequirements(writer);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            RoomCode = reader.ReadString(ProtocolInfo.RoomCodeLength);
            Phase = reader.ReadEnum<RoomPhase>();
            HostPlayerId = reader.ReadInt();
            Settings = RoomSettings.Read(reader);
            Selection = reader.ReadBool() ? LevelSelection.Read(reader) : null;
            Players.Clear();
            int playersCount = reader.ReadCount(ProtocolInfo.MaxPlayersPerRoom);
            for (int i = 0; i < playersCount; i++)
            {
                Players.Add(RoomPlayer.Read(reader));
            }
            RoundStartTimeServerMs = reader.ReadLong();
            ForbiddenModIds.Clear();
            RuleViolatorIds.Clear();
            if (version < 2)
            {
                return;   // v1 senders know no rules
            }

            int forbiddenCount = reader.ReadCount(ProtocolInfo.MaxForbiddenMods);
            for (int i = 0; i < forbiddenCount; i++)
            {
                ForbiddenModIds.Add(reader.ReadString(ProtocolInfo.MaxModIdLength));
            }

            int violatorCount = reader.ReadCount(ProtocolInfo.MaxPlayersPerRoom);
            for (int i = 0; i < violatorCount; i++)
            {
                RuleViolatorIds.Add(reader.ReadInt());
            }

            if (version < 3)
            {
                return;   // v2 senders: custom room, private, lanes
            }

            Settings.ReadExtras(reader);
            Kind = reader.ReadEnum<RoomKind>();
            Difficulties = (DifficultyMask)reader.ReadByte() & DifficultyMask.All;
            StartStage = reader.ReadEnum<StartStage>();
            CountdownEndServerMs = reader.ReadLong();
            if (version < 4)
            {
                return;   // v3 senders: host picks, defaults
            }

            Settings.ReadExtras2(reader);
            PickerPlayerId = reader.ReadInt();
            VoiceToken = string.Empty;
            if (version < 5)
            {
                return;   // v4 senders know no voice token
            }

            VoiceToken = reader.ReadString(MaxVoiceTokenLength);
            if (version < 6)
            {
                return;   // v5 senders do not carry selection requirements
            }

            Selection?.ReadRequirements(reader);
        }
    }
}
