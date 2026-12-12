#include "xc/protocol/serializer.hpp"

#include "xc/protocol/protocol_info.hpp"
#include "xc/protocol/reader.hpp"

namespace xc::protocol {

namespace {

template <typename TPacket>
Result<Packet> DecodeTyped(XcReader& reader, uint8_t version) {
    TPacket packet;
    Status status = packet.Read(reader, version);
    if (!status) {
        return Result<Packet>::Error(std::move(status.error));
    }
    return Result<Packet>::Ok(Packet{std::move(packet)});
}

}  // namespace

PacketSerializer::PacketSerializer() : writer_(512) {}

const std::vector<PacketId>& PacketSerializer::RegisteredIds() {
    static const std::vector<PacketId> kIds = {
        PacketId::Hello,
        PacketId::Welcome,
        PacketId::Error,
        PacketId::Ping,
        PacketId::Pong,
        PacketId::ClientMods,
        PacketId::SetAvatarLook,

        PacketId::JoinRoom,
        PacketId::RoomState,
        PacketId::PlayerJoined,
        PacketId::PlayerLeft,
        PacketId::LeaveRoom,
        PacketId::SetPlayerState,
        PacketId::PlayerStateChanged,
        PacketId::SelectLevel,
        PacketId::RoomSettings,
        PacketId::KickPlayer,
        PacketId::TransferHost,
        PacketId::HostChanged,
        PacketId::RoomRules,
        PacketId::Suggest,
        PacketId::PlayerSuggestion,
        PacketId::PlayerAvatarLook,
        PacketId::RerollCode,
        PacketId::RoomCodeChanged,
        PacketId::RoomCountdown,
        PacketId::PlayerPings,
        PacketId::PickerChanged,
        PacketId::SetPlayerOptions,
        PacketId::PlayerOptions,
        PacketId::MapProgress,
        PacketId::PlayerMapProgress,
        PacketId::RequestMapShare,
        PacketId::MapShareStatus,
        PacketId::UploadMapShare,
        PacketId::CancelStart,
        PacketId::BanPlayer,

        PacketId::StartRequest,
        PacketId::LoadLevel,
        PacketId::LevelLoaded,
        PacketId::LevelStart,
        PacketId::ScoreUpdate,
        PacketId::PlayerScore,
        PacketId::LevelFinished,
        PacketId::Results,
        PacketId::JoinRound,
        PacketId::PoseUpdate,
        PacketId::PlayerPose,
        PacketId::NoteEvents,
        PacketId::PlayerNoteEvents,
        PacketId::StopRound,

        PacketId::JoinVoiceChannel,
        PacketId::LeaveVoiceChannel,
        PacketId::VoiceChannelState,
        PacketId::VoicePeerJoined,
        PacketId::VoicePeerLeft,
        PacketId::VoiceMuteState,
        PacketId::VoiceAudio,
    };
    return kIds;
}

Result<std::vector<uint8_t>> PacketSerializer::Encode(const Packet& packet) {
    return std::visit([this](const auto& p) { return this->Encode(p); }, packet);
}

Result<Packet> PacketSerializer::Decode(std::span<const uint8_t> data) const {
    if (data.size() > ProtocolInfo::kMaxPacketSizeBytes) {
        return Result<Packet>::Error(
            "Frame is " + std::to_string(data.size()) + " bytes, limit is " +
            std::to_string(ProtocolInfo::kMaxPacketSizeBytes) + ".");
    }

    XcReader reader(data);
    uint16_t rawId = 0;
    Status s = reader.ReadUShort(rawId);
    if (!s) {
        return Result<Packet>::Error(std::move(s.error));
    }

    uint8_t version = 0;
    s = reader.ReadByte(version);
    if (!s) {
        return Result<Packet>::Error(std::move(s.error));
    }
    if (version == 0) {
        return Result<Packet>::Error("Packet version 0 is invalid.");
    }

    switch (static_cast<PacketId>(rawId)) {
        case PacketId::Hello: return DecodeTyped<HelloPacket>(reader, version);
        case PacketId::Welcome: return DecodeTyped<WelcomePacket>(reader, version);
        case PacketId::Error: return DecodeTyped<ErrorPacket>(reader, version);
        case PacketId::Ping: return DecodeTyped<PingPacket>(reader, version);
        case PacketId::Pong: return DecodeTyped<PongPacket>(reader, version);
        case PacketId::ClientMods: return DecodeTyped<ClientModsPacket>(reader, version);
        case PacketId::SetAvatarLook: return DecodeTyped<SetAvatarLookPacket>(reader, version);

        case PacketId::JoinRoom: return DecodeTyped<JoinRoomPacket>(reader, version);
        case PacketId::RoomState: return DecodeTyped<RoomStatePacket>(reader, version);
        case PacketId::PlayerJoined: return DecodeTyped<PlayerJoinedPacket>(reader, version);
        case PacketId::PlayerLeft: return DecodeTyped<PlayerLeftPacket>(reader, version);
        case PacketId::LeaveRoom: return DecodeTyped<LeaveRoomPacket>(reader, version);
        case PacketId::SetPlayerState: return DecodeTyped<SetPlayerStatePacket>(reader, version);
        case PacketId::PlayerStateChanged: return DecodeTyped<PlayerStateChangedPacket>(reader, version);
        case PacketId::SelectLevel: return DecodeTyped<SelectLevelPacket>(reader, version);
        case PacketId::RoomSettings: return DecodeTyped<RoomSettingsPacket>(reader, version);
        case PacketId::KickPlayer: return DecodeTyped<KickPlayerPacket>(reader, version);
        case PacketId::TransferHost: return DecodeTyped<TransferHostPacket>(reader, version);
        case PacketId::HostChanged: return DecodeTyped<HostChangedPacket>(reader, version);
        case PacketId::RoomRules: return DecodeTyped<RoomRulesPacket>(reader, version);
        case PacketId::Suggest: return DecodeTyped<SuggestPacket>(reader, version);
        case PacketId::PlayerSuggestion: return DecodeTyped<PlayerSuggestionPacket>(reader, version);
        case PacketId::PlayerAvatarLook: return DecodeTyped<PlayerAvatarLookPacket>(reader, version);
        case PacketId::RerollCode: return DecodeTyped<RerollCodePacket>(reader, version);
        case PacketId::RoomCodeChanged: return DecodeTyped<RoomCodeChangedPacket>(reader, version);
        case PacketId::RoomCountdown: return DecodeTyped<RoomCountdownPacket>(reader, version);
        case PacketId::PlayerPings: return DecodeTyped<PlayerPingsPacket>(reader, version);
        case PacketId::PickerChanged: return DecodeTyped<PickerChangedPacket>(reader, version);
        case PacketId::SetPlayerOptions: return DecodeTyped<SetPlayerOptionsPacket>(reader, version);
        case PacketId::PlayerOptions: return DecodeTyped<PlayerOptionsPacket>(reader, version);
        case PacketId::MapProgress: return DecodeTyped<MapProgressPacket>(reader, version);
        case PacketId::PlayerMapProgress: return DecodeTyped<PlayerMapProgressPacket>(reader, version);
        case PacketId::RequestMapShare: return DecodeTyped<RequestMapSharePacket>(reader, version);
        case PacketId::MapShareStatus: return DecodeTyped<MapShareStatusPacket>(reader, version);
        case PacketId::UploadMapShare: return DecodeTyped<UploadMapSharePacket>(reader, version);
        case PacketId::CancelStart: return DecodeTyped<CancelStartPacket>(reader, version);
        case PacketId::BanPlayer: return DecodeTyped<BanPlayerPacket>(reader, version);

        case PacketId::StartRequest: return DecodeTyped<StartRequestPacket>(reader, version);
        case PacketId::LoadLevel: return DecodeTyped<LoadLevelPacket>(reader, version);
        case PacketId::LevelLoaded: return DecodeTyped<LevelLoadedPacket>(reader, version);
        case PacketId::LevelStart: return DecodeTyped<LevelStartPacket>(reader, version);
        case PacketId::ScoreUpdate: return DecodeTyped<ScoreUpdatePacket>(reader, version);
        case PacketId::PlayerScore: return DecodeTyped<PlayerScorePacket>(reader, version);
        case PacketId::LevelFinished: return DecodeTyped<LevelFinishedPacket>(reader, version);
        case PacketId::Results: return DecodeTyped<ResultsPacket>(reader, version);
        case PacketId::JoinRound: return DecodeTyped<JoinRoundPacket>(reader, version);
        case PacketId::PoseUpdate: return DecodeTyped<PoseUpdatePacket>(reader, version);
        case PacketId::PlayerPose: return DecodeTyped<PlayerPosePacket>(reader, version);
        case PacketId::NoteEvents: return DecodeTyped<NoteEventsPacket>(reader, version);
        case PacketId::PlayerNoteEvents: return DecodeTyped<PlayerNoteEventsPacket>(reader, version);
        case PacketId::StopRound: return DecodeTyped<StopRoundPacket>(reader, version);

        case PacketId::JoinVoiceChannel: return DecodeTyped<JoinVoiceChannelPacket>(reader, version);
        case PacketId::LeaveVoiceChannel: return DecodeTyped<LeaveVoiceChannelPacket>(reader, version);
        case PacketId::VoiceChannelState: return DecodeTyped<VoiceChannelStatePacket>(reader, version);
        case PacketId::VoicePeerJoined: return DecodeTyped<VoicePeerJoinedPacket>(reader, version);
        case PacketId::VoicePeerLeft: return DecodeTyped<VoicePeerLeftPacket>(reader, version);
        case PacketId::VoiceMuteState: return DecodeTyped<VoiceMuteStatePacket>(reader, version);
        case PacketId::VoiceAudio: return DecodeTyped<VoiceAudioPacket>(reader, version);
    }

    return Result<Packet>::Error("Unknown packet id " + std::to_string(rawId) + ".");
}

}  // namespace xc::protocol
