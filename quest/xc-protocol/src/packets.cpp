#include "xc/protocol/packets.hpp"

namespace xc::protocol {

// ---------------- Connection (1-19) ----------------

Status HelloPacket::Write(XcWriter& writer) const {
    writer.WriteUShort(protocolVersion);
    Status s = writer.WriteString(modVersion, kMaxModVersionLength);
    if (!s) return s;
    s = writer.WriteString(userId, ProtocolInfo::kMaxUserIdLength);
    if (!s) return s;
    s = writer.WriteString(userName, ProtocolInfo::kMaxPlayerNameLength);
    if (!s) return s;
    writer.WriteByte(static_cast<uint8_t>(platform));
    s = writer.WriteCount(capabilities.size(), kMaxCapabilities);
    if (!s) return s;
    for (const std::string& cap : capabilities) {
        s = writer.WriteString(cap, kMaxCapabilityLength);
        if (!s) return s;
    }
    return Status::Ok();
}

Status HelloPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadUShort(protocolVersion);
    if (!s) return s;
    s = reader.ReadString(kMaxModVersionLength, modVersion);
    if (!s) return s;
    s = reader.ReadString(ProtocolInfo::kMaxUserIdLength, userId);
    if (!s) return s;
    s = reader.ReadString(ProtocolInfo::kMaxPlayerNameLength, userName);
    if (!s) return s;
    s = reader.ReadEnum(platform);
    if (!s) return s;
    capabilities.clear();
    size_t count = 0;
    s = reader.ReadCount(kMaxCapabilities, count);
    if (!s) return s;
    capabilities.reserve(count);
    for (size_t i = 0; i < count; ++i) {
        std::string cap;
        s = reader.ReadString(kMaxCapabilityLength, cap);
        if (!s) return s;
        capabilities.push_back(std::move(cap));
    }
    return Status::Ok();
}

Status WelcomePacket::Write(XcWriter& writer) const {
    writer.WriteInt(playerId);
    Status s = writer.WriteString(serverVersion, kMaxServerVersionLength);
    if (!s) return s;
    writer.WriteLong(serverTimeMs);
    return Status::Ok();
}

Status WelcomePacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadInt(playerId);
    if (!s) return s;
    s = reader.ReadString(kMaxServerVersionLength, serverVersion);
    if (!s) return s;
    return reader.ReadLong(serverTimeMs);
}

Status ErrorPacket::Write(XcWriter& writer) const {
    writer.WriteUShort(static_cast<uint16_t>(code));
    Status s = writer.WriteString(message, kMaxMessageLength);
    if (!s) return s;
    writer.WriteBool(isFatal);
    return Status::Ok();
}

Status ErrorPacket::Read(XcReader& reader, uint8_t /*version*/) {
    // Unknown codes are kept so newer servers can add codes.
    uint16_t rawCode = 0;
    Status s = reader.ReadUShort(rawCode);
    if (!s) return s;
    code = static_cast<ErrorCode>(rawCode);
    s = reader.ReadString(kMaxMessageLength, message);
    if (!s) return s;
    return reader.ReadBool(isFatal);
}

Status PingPacket::Write(XcWriter& writer) const {
    writer.WriteLong(clientTimeMs);
    return Status::Ok();
}

Status PingPacket::Read(XcReader& reader, uint8_t /*version*/) {
    return reader.ReadLong(clientTimeMs);
}

Status PongPacket::Write(XcWriter& writer) const {
    writer.WriteLong(clientTimeMs);
    writer.WriteLong(serverTimeMs);
    return Status::Ok();
}

Status PongPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadLong(clientTimeMs);
    if (!s) return s;
    return reader.ReadLong(serverTimeMs);
}

Status ClientModsPacket::Write(XcWriter& writer) const {
    Status s = writer.WriteCount(modIds.size(), kMaxMods);
    if (!s) return s;
    for (const std::string& id : modIds) {
        s = writer.WriteString(id, ProtocolInfo::kMaxModIdLength);
        if (!s) return s;
    }
    return Status::Ok();
}

Status ClientModsPacket::Read(XcReader& reader, uint8_t /*version*/) {
    modIds.clear();
    size_t count = 0;
    Status s = reader.ReadCount(kMaxMods, count);
    if (!s) return s;
    modIds.reserve(count);
    for (size_t i = 0; i < count; ++i) {
        std::string id;
        s = reader.ReadString(ProtocolInfo::kMaxModIdLength, id);
        if (!s) return s;
        modIds.push_back(std::move(id));
    }
    return Status::Ok();
}

Status SetAvatarLookPacket::Write(XcWriter& writer) const {
    return look.Write(writer);
}

Status SetAvatarLookPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Result<AvatarLook> res = AvatarLook::Read(reader);
    if (!res) return Status::Error(std::move(res.error));
    look = std::move(res.value);
    return Status::Ok();
}

// ---------------- Lobby (20-59) ----------------

Status JoinRoomPacket::Write(XcWriter& writer) const {
    Status s = writer.WriteString(roomCode, ProtocolInfo::kRoomCodeLength);
    if (!s) return s;
    return writer.WriteString(hostKey, kMaxHostKeyLength);
}

Status JoinRoomPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadString(ProtocolInfo::kRoomCodeLength, roomCode);
    if (!s) return s;
    return reader.ReadString(kMaxHostKeyLength, hostKey);
}

Status RoomStatePacket::Write(XcWriter& writer) const {
    Status s = writer.WriteString(roomCode, ProtocolInfo::kRoomCodeLength);
    if (!s) return s;
    writer.WriteByte(static_cast<uint8_t>(phase));
    writer.WriteInt(hostPlayerId);
    s = settings.Write(writer);
    if (!s) return s;
    writer.WriteBool(selection.has_value());
    if (selection.has_value()) {
        s = selection->Write(writer);
        if (!s) return s;
    }
    s = writer.WriteCount(players.size(), ProtocolInfo::kMaxPlayersPerRoom);
    if (!s) return s;
    for (const RoomPlayer& item : players) {
        s = item.Write(writer);
        if (!s) return s;
    }
    writer.WriteLong(roundStartTimeServerMs);
    s = writer.WriteCount(forbiddenModIds.size(), ProtocolInfo::kMaxForbiddenMods);
    if (!s) return s;
    for (const std::string& id : forbiddenModIds) {
        s = writer.WriteString(id, ProtocolInfo::kMaxModIdLength);
        if (!s) return s;
    }
    s = writer.WriteCount(ruleViolatorIds.size(), ProtocolInfo::kMaxPlayersPerRoom);
    if (!s) return s;
    for (int32_t id : ruleViolatorIds) {
        writer.WriteInt(id);
    }
    s = settings.WriteExtras(writer);
    if (!s) return s;
    writer.WriteByte(static_cast<uint8_t>(kind));
    writer.WriteByte(static_cast<uint8_t>(difficulties));
    writer.WriteByte(static_cast<uint8_t>(startStage));
    writer.WriteLong(countdownEndServerMs);
    s = settings.WriteExtras2(writer);
    if (!s) return s;
    writer.WriteInt(pickerPlayerId);
    s = writer.WriteString(voiceToken, kMaxVoiceTokenLength);
    if (!s) return s;
    if (selection.has_value()) {
        s = selection->WriteRequirements(writer);
        if (!s) return s;
    }
    return Status::Ok();
}

Status RoomStatePacket::Read(XcReader& reader, uint8_t version) {
    Status s = reader.ReadString(ProtocolInfo::kRoomCodeLength, roomCode);
    if (!s) return s;
    s = reader.ReadEnum(phase);
    if (!s) return s;
    s = reader.ReadInt(hostPlayerId);
    if (!s) return s;

    Result<RoomSettings> settingsRes = RoomSettings::Read(reader);
    if (!settingsRes) return Status::Error(std::move(settingsRes.error));
    settings = std::move(settingsRes.value);

    bool hasSelection = false;
    s = reader.ReadBool(hasSelection);
    if (!s) return s;
    if (hasSelection) {
        Result<LevelSelection> selRes = LevelSelection::Read(reader);
        if (!selRes) return Status::Error(std::move(selRes.error));
        selection = std::move(selRes.value);
    } else {
        selection.reset();
    }

    players.clear();
    size_t playersCount = 0;
    s = reader.ReadCount(ProtocolInfo::kMaxPlayersPerRoom, playersCount);
    if (!s) return s;
    players.reserve(playersCount);
    for (size_t i = 0; i < playersCount; ++i) {
        Result<RoomPlayer> playerRes = RoomPlayer::Read(reader);
        if (!playerRes) return Status::Error(std::move(playerRes.error));
        players.push_back(std::move(playerRes.value));
    }

    s = reader.ReadLong(roundStartTimeServerMs);
    if (!s) return s;

    forbiddenModIds.clear();
    ruleViolatorIds.clear();
    kind = RoomKind::Custom;
    difficulties = DifficultyMask::All;
    startStage = StartStage::None;
    countdownEndServerMs = 0;
    pickerPlayerId = 0;
    voiceToken.clear();

    if (version < 2) {
        return Status::Ok();
    }

    size_t forbiddenCount = 0;
    s = reader.ReadCount(ProtocolInfo::kMaxForbiddenMods, forbiddenCount);
    if (!s) return s;
    forbiddenModIds.reserve(forbiddenCount);
    for (size_t i = 0; i < forbiddenCount; ++i) {
        std::string id;
        s = reader.ReadString(ProtocolInfo::kMaxModIdLength, id);
        if (!s) return s;
        forbiddenModIds.push_back(std::move(id));
    }

    size_t violatorCount = 0;
    s = reader.ReadCount(ProtocolInfo::kMaxPlayersPerRoom, violatorCount);
    if (!s) return s;
    ruleViolatorIds.reserve(violatorCount);
    for (size_t i = 0; i < violatorCount; ++i) {
        int32_t id = 0;
        s = reader.ReadInt(id);
        if (!s) return s;
        ruleViolatorIds.push_back(id);
    }

    if (version < 3) {
        return Status::Ok();
    }

    s = settings.ReadExtras(reader);
    if (!s) return s;
    s = reader.ReadEnum(kind);
    if (!s) return s;
    uint8_t rawDiffs = 0;
    s = reader.ReadByte(rawDiffs);
    if (!s) return s;
    difficulties = static_cast<DifficultyMask>(rawDiffs) & DifficultyMask::All;
    s = reader.ReadEnum(startStage);
    if (!s) return s;
    s = reader.ReadLong(countdownEndServerMs);
    if (!s) return s;

    if (version < 4) {
        return Status::Ok();
    }

    s = settings.ReadExtras2(reader);
    if (!s) return s;
    s = reader.ReadInt(pickerPlayerId);
    if (!s) return s;

    if (version < 5) {
        return Status::Ok();
    }

    s = reader.ReadString(kMaxVoiceTokenLength, voiceToken);
    if (!s) return s;

    if (version < 6) {
        return Status::Ok();
    }

    if (selection.has_value()) {
        s = selection->ReadRequirements(reader);
        if (!s) return s;
    }
    return Status::Ok();
}

Status PlayerJoinedPacket::Write(XcWriter& writer) const {
    return player.Write(writer);
}

Status PlayerJoinedPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Result<RoomPlayer> res = RoomPlayer::Read(reader);
    if (!res) return Status::Error(std::move(res.error));
    player = std::move(res.value);
    return Status::Ok();
}

Status PlayerLeftPacket::Write(XcWriter& writer) const {
    writer.WriteInt(playerId);
    writer.WriteByte(static_cast<uint8_t>(reason));
    return Status::Ok();
}

Status PlayerLeftPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadInt(playerId);
    if (!s) return s;
    return reader.ReadEnum(reason);
}

Status LeaveRoomPacket::Write(XcWriter& /*writer*/) const {
    return Status::Ok();
}

Status LeaveRoomPacket::Read(XcReader& /*reader*/, uint8_t /*version*/) {
    return Status::Ok();
}

Status SetPlayerStatePacket::Write(XcWriter& writer) const {
    writer.WriteBool(isReady);
    writer.WriteByte(static_cast<uint8_t>(mapAvailability));
    return Status::Ok();
}

Status SetPlayerStatePacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadBool(isReady);
    if (!s) return s;
    return reader.ReadEnum(mapAvailability);
}

Status PlayerStateChangedPacket::Write(XcWriter& writer) const {
    writer.WriteInt(playerId);
    writer.WriteBool(isReady);
    writer.WriteByte(static_cast<uint8_t>(mapAvailability));
    writer.WriteBool(violatesRules);
    return Status::Ok();
}

Status PlayerStateChangedPacket::Read(XcReader& reader, uint8_t version) {
    Status s = reader.ReadInt(playerId);
    if (!s) return s;
    s = reader.ReadBool(isReady);
    if (!s) return s;
    s = reader.ReadEnum(mapAvailability);
    if (!s) return s;
    if (version >= 2) {
        return reader.ReadBool(violatesRules);
    }
    violatesRules = false;
    return Status::Ok();
}

Status SelectLevelPacket::Write(XcWriter& writer) const {
    Status s = selection.Write(writer);
    if (!s) return s;
    return selection.WriteRequirements(writer);
}

Status SelectLevelPacket::Read(XcReader& reader, uint8_t version) {
    Result<LevelSelection> res = LevelSelection::Read(reader);
    if (!res) return Status::Error(std::move(res.error));
    selection = std::move(res.value);
    if (version >= 2) {
        return selection.ReadRequirements(reader);
    }
    return Status::Ok();
}

Status RoomSettingsPacket::Write(XcWriter& writer) const {
    Status s = settings.Write(writer);
    if (!s) return s;
    s = settings.WriteExtras(writer);
    if (!s) return s;
    return settings.WriteExtras2(writer);
}

Status RoomSettingsPacket::Read(XcReader& reader, uint8_t version) {
    Result<RoomSettings> res = RoomSettings::Read(reader);
    if (!res) return Status::Error(std::move(res.error));
    settings = std::move(res.value);
    if (version >= 2) {
        Status s = settings.ReadExtras(reader);
        if (!s) return s;
    }
    if (version >= 3) {
        Status s = settings.ReadExtras2(reader);
        if (!s) return s;
    }
    return Status::Ok();
}

Status KickPlayerPacket::Write(XcWriter& writer) const {
    writer.WriteInt(playerId);
    return Status::Ok();
}

Status KickPlayerPacket::Read(XcReader& reader, uint8_t /*version*/) {
    return reader.ReadInt(playerId);
}

Status TransferHostPacket::Write(XcWriter& writer) const {
    writer.WriteInt(playerId);
    return Status::Ok();
}

Status TransferHostPacket::Read(XcReader& reader, uint8_t /*version*/) {
    return reader.ReadInt(playerId);
}

Status HostChangedPacket::Write(XcWriter& writer) const {
    writer.WriteInt(hostPlayerId);
    return Status::Ok();
}

Status HostChangedPacket::Read(XcReader& reader, uint8_t /*version*/) {
    return reader.ReadInt(hostPlayerId);
}

Status RoomRulesPacket::Write(XcWriter& writer) const {
    Status s = writer.WriteCount(forbiddenModIds.size(), ProtocolInfo::kMaxForbiddenMods);
    if (!s) return s;
    for (const std::string& id : forbiddenModIds) {
        s = writer.WriteString(id, ProtocolInfo::kMaxModIdLength);
        if (!s) return s;
    }
    return Status::Ok();
}

Status RoomRulesPacket::Read(XcReader& reader, uint8_t /*version*/) {
    forbiddenModIds.clear();
    size_t count = 0;
    Status s = reader.ReadCount(ProtocolInfo::kMaxForbiddenMods, count);
    if (!s) return s;
    forbiddenModIds.reserve(count);
    for (size_t i = 0; i < count; ++i) {
        std::string id;
        s = reader.ReadString(ProtocolInfo::kMaxModIdLength, id);
        if (!s) return s;
        forbiddenModIds.push_back(std::move(id));
    }
    return Status::Ok();
}

Status SuggestPacket::Write(XcWriter& writer) const {
    Status status = suggestion.Write(writer);
    if (!status || !suggestion.level) return status;
    return suggestion.level->WriteRequirements(writer);
}

Status SuggestPacket::Read(XcReader& reader, uint8_t version) {
    Result<Suggestion> res = Suggestion::Read(reader);
    if (!res) return Status::Error(std::move(res.error));
    suggestion = std::move(res.value);
    if (version >= 2 && suggestion.level) return suggestion.level->ReadRequirements(reader);
    return Status::Ok();
}

Status PlayerSuggestionPacket::Write(XcWriter& writer) const {
    writer.WriteInt(playerId);
    Status status = suggestion.Write(writer);
    if (!status || !suggestion.level) return status;
    return suggestion.level->WriteRequirements(writer);
}

Status PlayerSuggestionPacket::Read(XcReader& reader, uint8_t version) {
    Status s = reader.ReadInt(playerId);
    if (!s) return s;
    Result<Suggestion> res = Suggestion::Read(reader);
    if (!res) return Status::Error(std::move(res.error));
    suggestion = std::move(res.value);
    if (version >= 2 && suggestion.level) return suggestion.level->ReadRequirements(reader);
    return Status::Ok();
}

Status PlayerAvatarLookPacket::Write(XcWriter& writer) const {
    writer.WriteInt(playerId);
    return look.Write(writer);
}

Status PlayerAvatarLookPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadInt(playerId);
    if (!s) return s;
    Result<AvatarLook> res = AvatarLook::Read(reader);
    if (!res) return Status::Error(std::move(res.error));
    look = std::move(res.value);
    return Status::Ok();
}

Status RerollCodePacket::Write(XcWriter& /*writer*/) const {
    return Status::Ok();
}

Status RerollCodePacket::Read(XcReader& /*reader*/, uint8_t /*version*/) {
    return Status::Ok();
}

Status RoomCodeChangedPacket::Write(XcWriter& writer) const {
    return writer.WriteString(roomCode, ProtocolInfo::kRoomCodeLength);
}

Status RoomCodeChangedPacket::Read(XcReader& reader, uint8_t /*version*/) {
    return reader.ReadString(ProtocolInfo::kRoomCodeLength, roomCode);
}

Status RoomCountdownPacket::Write(XcWriter& writer) const {
    writer.WriteByte(static_cast<uint8_t>(stage));
    writer.WriteLong(endServerMs);
    return Status::Ok();
}

Status RoomCountdownPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadEnum(stage);
    if (!s) return s;
    return reader.ReadLong(endServerMs);
}

Status PlayerPingsPacket::Write(XcWriter& writer) const {
    Status s = writer.WriteCount(pings.size(), ProtocolInfo::kMaxPlayersPerRoom);
    if (!s) return s;
    for (const PlayerPingEntry& entry : pings) {
        writer.WriteInt(entry.playerId);
        writer.WriteUShort(entry.roundTripMs);
    }
    return Status::Ok();
}

Status PlayerPingsPacket::Read(XcReader& reader, uint8_t /*version*/) {
    pings.clear();
    size_t count = 0;
    Status s = reader.ReadCount(ProtocolInfo::kMaxPlayersPerRoom, count);
    if (!s) return s;
    pings.reserve(count);
    for (size_t i = 0; i < count; ++i) {
        PlayerPingEntry entry;
        s = reader.ReadInt(entry.playerId);
        if (!s) return s;
        s = reader.ReadUShort(entry.roundTripMs);
        if (!s) return s;
        pings.push_back(entry);
    }
    return Status::Ok();
}

Status PickerChangedPacket::Write(XcWriter& writer) const {
    writer.WriteInt(playerId);
    return Status::Ok();
}

Status PickerChangedPacket::Read(XcReader& reader, uint8_t /*version*/) {
    return reader.ReadInt(playerId);
}

Status SetPlayerOptionsPacket::Write(XcWriter& writer) const {
    return options.Write(writer);
}

Status SetPlayerOptionsPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Result<PlayerOptions> res = PlayerOptions::Read(reader);
    if (!res) return Status::Error(std::move(res.error));
    options = std::move(res.value);
    return Status::Ok();
}

Status PlayerOptionsPacket::Write(XcWriter& writer) const {
    writer.WriteInt(playerId);
    return options.Write(writer);
}

Status PlayerOptionsPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadInt(playerId);
    if (!s) return s;
    Result<PlayerOptions> res = PlayerOptions::Read(reader);
    if (!res) return Status::Error(std::move(res.error));
    options = std::move(res.value);
    return Status::Ok();
}

Status MapProgressPacket::Write(XcWriter& writer) const {
    writer.WriteByte(percent);
    return Status::Ok();
}

Status MapProgressPacket::Read(XcReader& reader, uint8_t /*version*/) {
    return reader.ReadByte(percent);
}

Status PlayerMapProgressPacket::Write(XcWriter& writer) const {
    writer.WriteInt(playerId);
    writer.WriteByte(percent);
    return Status::Ok();
}

Status PlayerMapProgressPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadInt(playerId);
    if (!s) return s;
    return reader.ReadByte(percent);
}

Status RequestMapSharePacket::Write(XcWriter& writer) const {
    return writer.WriteString(hash, kMaxHashLength);
}

Status RequestMapSharePacket::Read(XcReader& reader, uint8_t /*version*/) {
    return reader.ReadString(kMaxHashLength, hash);
}

Status MapShareStatusPacket::Write(XcWriter& writer) const {
    Status s = writer.WriteString(hash, RequestMapSharePacket::kMaxHashLength);
    if (!s) return s;
    writer.WriteBool(available);
    return Status::Ok();
}

Status MapShareStatusPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadString(RequestMapSharePacket::kMaxHashLength, hash);
    if (!s) return s;
    return reader.ReadBool(available);
}

Status UploadMapSharePacket::Write(XcWriter& writer) const {
    Status s = writer.WriteString(hash, kMaxHashLength);
    if (!s) return s;
    return writer.WriteString(token, kMaxTokenLength);
}

Status UploadMapSharePacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadString(kMaxHashLength, hash);
    if (!s) return s;
    return reader.ReadString(kMaxTokenLength, token);
}

Status CancelStartPacket::Write(XcWriter& /*writer*/) const {
    return Status::Ok();
}

Status CancelStartPacket::Read(XcReader& /*reader*/, uint8_t /*version*/) {
    return Status::Ok();
}

Status BanPlayerPacket::Write(XcWriter& writer) const {
    writer.WriteInt(playerId);
    return Status::Ok();
}

Status BanPlayerPacket::Read(XcReader& reader, uint8_t /*version*/) {
    return reader.ReadInt(playerId);
}

// ---------------- Gameplay (60-89) ----------------

Status StartRequestPacket::Write(XcWriter& writer) const {
    writer.WriteBool(force);
    return Status::Ok();
}

Status StartRequestPacket::Read(XcReader& reader, uint8_t /*version*/) {
    return reader.ReadBool(force);
}

Status LoadLevelPacket::Write(XcWriter& writer) const {
    Status s = selection.Write(writer);
    if (!s) return s;
    s = writer.WriteCount(participantIds.size(), ProtocolInfo::kMaxPlayersPerRoom);
    if (!s) return s;
    for (int32_t id : participantIds) {
        writer.WriteInt(id);
    }
    writer.WriteLong(loadDeadlineServerMs);
    writer.WriteBool(allowScoreSubmission);
    return Status::Ok();
}

Status LoadLevelPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Result<LevelSelection> selRes = LevelSelection::Read(reader);
    if (!selRes) return Status::Error(std::move(selRes.error));
    selection = std::move(selRes.value);

    participantIds.clear();
    size_t count = 0;
    Status s = reader.ReadCount(ProtocolInfo::kMaxPlayersPerRoom, count);
    if (!s) return s;
    participantIds.reserve(count);
    for (size_t i = 0; i < count; ++i) {
        int32_t id = 0;
        s = reader.ReadInt(id);
        if (!s) return s;
        participantIds.push_back(id);
    }
    s = reader.ReadLong(loadDeadlineServerMs);
    if (!s) return s;
    return reader.ReadBool(allowScoreSubmission);
}

Status LevelLoadedPacket::Write(XcWriter& writer) const {
    writer.WriteBool(success);
    return Status::Ok();
}

Status LevelLoadedPacket::Read(XcReader& reader, uint8_t /*version*/) {
    return reader.ReadBool(success);
}

Status LevelStartPacket::Write(XcWriter& writer) const {
    writer.WriteLong(startTimeServerMs);
    Status s = writer.WriteCount(participantIds.size(), ProtocolInfo::kMaxPlayersPerRoom);
    if (!s) return s;
    for (int32_t id : participantIds) {
        writer.WriteInt(id);
    }
    return Status::Ok();
}

Status LevelStartPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadLong(startTimeServerMs);
    if (!s) return s;
    participantIds.clear();
    size_t count = 0;
    s = reader.ReadCount(ProtocolInfo::kMaxPlayersPerRoom, count);
    if (!s) return s;
    participantIds.reserve(count);
    for (size_t i = 0; i < count; ++i) {
        int32_t id = 0;
        s = reader.ReadInt(id);
        if (!s) return s;
        participantIds.push_back(id);
    }
    return Status::Ok();
}

Status ScoreUpdatePacket::Write(XcWriter& writer) const {
    return score.Write(writer);
}

Status ScoreUpdatePacket::Read(XcReader& reader, uint8_t /*version*/) {
    Result<ScoreSnapshot> res = ScoreSnapshot::Read(reader);
    if (!res) return Status::Error(std::move(res.error));
    score = std::move(res.value);
    return Status::Ok();
}

Status PlayerScorePacket::Write(XcWriter& writer) const {
    writer.WriteInt(playerId);
    return score.Write(writer);
}

Status PlayerScorePacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadInt(playerId);
    if (!s) return s;
    Result<ScoreSnapshot> res = ScoreSnapshot::Read(reader);
    if (!res) return Status::Error(std::move(res.error));
    score = std::move(res.value);
    return Status::Ok();
}

Status LevelFinishedPacket::Write(XcWriter& writer) const {
    return result.Write(writer);
}

Status LevelFinishedPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Result<PlayerResult> res = PlayerResult::Read(reader);
    if (!res) return Status::Error(std::move(res.error));
    result = std::move(res.value);
    return Status::Ok();
}

Status ResultsPacket::Write(XcWriter& writer) const {
    Status s = writer.WriteCount(results.size(), ProtocolInfo::kMaxPlayersPerRoom);
    if (!s) return s;
    for (const PlayerResult& item : results) {
        s = item.Write(writer);
        if (!s) return s;
    }
    return Status::Ok();
}

Status ResultsPacket::Read(XcReader& reader, uint8_t /*version*/) {
    results.clear();
    size_t count = 0;
    Status s = reader.ReadCount(ProtocolInfo::kMaxPlayersPerRoom, count);
    if (!s) return s;
    results.reserve(count);
    for (size_t i = 0; i < count; ++i) {
        Result<PlayerResult> item = PlayerResult::Read(reader);
        if (!item) return Status::Error(std::move(item.error));
        results.push_back(std::move(item.value));
    }
    return Status::Ok();
}

Status JoinRoundPacket::Write(XcWriter& /*writer*/) const {
    return Status::Ok();
}

Status JoinRoundPacket::Read(XcReader& /*reader*/, uint8_t /*version*/) {
    return Status::Ok();
}

Status PoseUpdatePacket::Write(XcWriter& writer) const {
    return pose.Write(writer);
}

Status PoseUpdatePacket::Read(XcReader& reader, uint8_t /*version*/) {
    Result<PlayerPose> res = PlayerPose::Read(reader);
    if (!res) return Status::Error(std::move(res.error));
    pose = std::move(res.value);
    return Status::Ok();
}

Status PlayerPosePacket::Write(XcWriter& writer) const {
    writer.WriteInt(playerId);
    return pose.Write(writer);
}

Status PlayerPosePacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadInt(playerId);
    if (!s) return s;
    Result<PlayerPose> res = PlayerPose::Read(reader);
    if (!res) return Status::Error(std::move(res.error));
    pose = std::move(res.value);
    return Status::Ok();
}

Status NoteEventsPacket::Write(XcWriter& writer) const {
    Status s = writer.WriteCount(events.size(), kMaxEvents);
    if (!s) return s;
    for (const NoteEvent& ev : events) {
        s = ev.Write(writer);
        if (!s) return s;
    }
    return Status::Ok();
}

Status NoteEventsPacket::Read(XcReader& reader, uint8_t /*version*/) {
    events.clear();
    size_t count = 0;
    Status s = reader.ReadCount(kMaxEvents, count);
    if (!s) return s;
    events.reserve(count);
    for (size_t i = 0; i < count; ++i) {
        Result<NoteEvent> ev = NoteEvent::Read(reader);
        if (!ev) return Status::Error(std::move(ev.error));
        events.push_back(std::move(ev.value));
    }
    return Status::Ok();
}

Status PlayerNoteEventsPacket::Write(XcWriter& writer) const {
    writer.WriteInt(playerId);
    Status s = writer.WriteCount(events.size(), NoteEventsPacket::kMaxEvents);
    if (!s) return s;
    for (const NoteEvent& ev : events) {
        s = ev.Write(writer);
        if (!s) return s;
    }
    return Status::Ok();
}

Status PlayerNoteEventsPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadInt(playerId);
    if (!s) return s;
    events.clear();
    size_t count = 0;
    s = reader.ReadCount(NoteEventsPacket::kMaxEvents, count);
    if (!s) return s;
    events.reserve(count);
    for (size_t i = 0; i < count; ++i) {
        Result<NoteEvent> ev = NoteEvent::Read(reader);
        if (!ev) return Status::Error(std::move(ev.error));
        events.push_back(std::move(ev.value));
    }
    return Status::Ok();
}

Status StopRoundPacket::Write(XcWriter& /*writer*/) const {
    return Status::Ok();
}

Status StopRoundPacket::Read(XcReader& /*reader*/, uint8_t /*version*/) {
    return Status::Ok();
}

// ---------------- Voice (90-99) ----------------

Status JoinVoiceChannelPacket::Write(XcWriter& writer) const {
    Status s = writer.WriteBytes(channelKey, VoiceChannelKey::kKeyLengthBytes);
    if (!s) return s;
    s = writer.WriteString(displayName, ProtocolInfo::kMaxPlayerNameLength);
    if (!s) return s;
    writer.WriteBool(isMuted);
    return Status::Ok();
}

Status JoinVoiceChannelPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadBytes(VoiceChannelKey::kKeyLengthBytes, channelKey);
    if (!s) return s;
    s = reader.ReadString(ProtocolInfo::kMaxPlayerNameLength, displayName);
    if (!s) return s;
    return reader.ReadBool(isMuted);
}

Status LeaveVoiceChannelPacket::Write(XcWriter& /*writer*/) const {
    return Status::Ok();
}

Status LeaveVoiceChannelPacket::Read(XcReader& /*reader*/, uint8_t /*version*/) {
    return Status::Ok();
}

Status VoiceChannelStatePacket::Write(XcWriter& writer) const {
    Status s = writer.WriteCount(peers.size(), kMaxPeersPerChannel);
    if (!s) return s;
    for (const VoicePeer& peer : peers) {
        s = peer.Write(writer);
        if (!s) return s;
    }
    return Status::Ok();
}

Status VoiceChannelStatePacket::Read(XcReader& reader, uint8_t /*version*/) {
    peers.clear();
    size_t count = 0;
    Status s = reader.ReadCount(kMaxPeersPerChannel, count);
    if (!s) return s;
    peers.reserve(count);
    for (size_t i = 0; i < count; ++i) {
        Result<VoicePeer> peer = VoicePeer::Read(reader);
        if (!peer) return Status::Error(std::move(peer.error));
        peers.push_back(std::move(peer.value));
    }
    return Status::Ok();
}

Status VoicePeerJoinedPacket::Write(XcWriter& writer) const {
    return peer.Write(writer);
}

Status VoicePeerJoinedPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Result<VoicePeer> res = VoicePeer::Read(reader);
    if (!res) return Status::Error(std::move(res.error));
    peer = std::move(res.value);
    return Status::Ok();
}

Status VoicePeerLeftPacket::Write(XcWriter& writer) const {
    writer.WriteInt(peerId);
    return Status::Ok();
}

Status VoicePeerLeftPacket::Read(XcReader& reader, uint8_t /*version*/) {
    return reader.ReadInt(peerId);
}

Status VoiceMuteStatePacket::Write(XcWriter& writer) const {
    writer.WriteInt(peerId);
    writer.WriteBool(isMuted);
    return Status::Ok();
}

Status VoiceMuteStatePacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadInt(peerId);
    if (!s) return s;
    return reader.ReadBool(isMuted);
}

Status VoiceAudioPacket::Write(XcWriter& writer) const {
    writer.WriteInt(senderId);
    writer.WriteUShort(sequence);
    return writer.WriteBytes(opusFrame, kMaxOpusFrameBytes);
}

Status VoiceAudioPacket::Read(XcReader& reader, uint8_t /*version*/) {
    Status s = reader.ReadInt(senderId);
    if (!s) return s;
    s = reader.ReadUShort(sequence);
    if (!s) return s;
    return reader.ReadBytes(kMaxOpusFrameBytes, opusFrame);
}

}  // namespace xc::protocol
