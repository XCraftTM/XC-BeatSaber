#include "xc/protocol/models.hpp"

#include <algorithm>
#include <cmath>

namespace xc::protocol {

namespace {

bool IsValidTransform(const std::array<float, 7>& t) noexcept {
    for (size_t i = 0; i < 3; ++i) {
        // Inverted check rejects NaN and Infinity too.
        if (!(std::fabs(t[i]) <= PlayerPose::kMaxPositionMetres)) {
            return false;
        }
    }
    const float lenSq = t[3] * t[3] + t[4] * t[4] + t[5] * t[5] + t[6] * t[6];
    return lenSq > 0.8f && lenSq < 1.2f;
}

void WriteTransform(XcWriter& writer, const std::array<float, 7>& t) {
    for (float v : t) {
        writer.WriteFloat(v);
    }
}

Status ReadTransform(XcReader& reader, std::array<float, 7>& out) {
    for (float& v : out) {
        Status s = reader.ReadFloat(v);
        if (!s) {
            return s;
        }
    }
    return Status::Ok();
}

}  // namespace

// ---------------- AvatarLook ----------------

Status AvatarLook::Write(XcWriter& writer) const {
    Status s = writer.WriteCount(entries.size(), kMaxEntries);
    if (!s) return s;
    for (const auto& entry : entries) {
        writer.WriteUInt(entry.typeHash);
        s = writer.WriteBytes(entry.data, kMaxEntryBytes);
        if (!s) return s;
    }
    return Status::Ok();
}

Result<AvatarLook> AvatarLook::Read(XcReader& reader) {
    AvatarLook look;
    size_t count = 0;
    Status s = reader.ReadCount(kMaxEntries, count);
    if (!s) return Result<AvatarLook>::Error(std::move(s.error));

    look.entries.reserve(count);
    for (size_t i = 0; i < count; ++i) {
        AvatarLookEntry entry;
        s = reader.ReadUInt(entry.typeHash);
        if (!s) return Result<AvatarLook>::Error(std::move(s.error));
        s = reader.ReadBytes(kMaxEntryBytes, entry.data);
        if (!s) return Result<AvatarLook>::Error(std::move(s.error));
        look.entries.push_back(std::move(entry));
    }
    return Result<AvatarLook>::Ok(std::move(look));
}

// ---------------- LevelRef ----------------

bool LevelRef::IsValidCustomHash(std::string_view hash) noexcept {
    if (hash.size() != kCustomHashLength) {
        return false;
    }
    for (char c : hash) {
        const bool isHex =
            (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
        if (!isHex) {
            return false;
        }
    }
    return true;
}

std::optional<std::string> LevelRef::CustomLevelHash() const {
    if (!levelId.starts_with(kCustomLevelPrefix)) {
        return std::nullopt;
    }
    std::string_view hash = std::string_view(levelId).substr(kCustomLevelPrefix.size());
    if (!IsValidCustomHash(hash)) {
        return std::nullopt;
    }
    std::string upper(hash);
    for (char& c : upper) {
        if (c >= 'a' && c <= 'f') {
            c = static_cast<char>(c - ('a' - 'A'));
        }
    }
    return upper;
}

Status LevelRef::Write(XcWriter& writer) const {
    Status s = writer.WriteString(levelId, kMaxLevelIdLength);
    if (!s) return s;
    s = writer.WriteString(characteristic, kMaxCharacteristicLength);
    if (!s) return s;
    writer.WriteByte(static_cast<uint8_t>(difficulty));
    return Status::Ok();
}

Result<LevelRef> LevelRef::Read(XcReader& reader) {
    LevelRef ref;
    Status s = reader.ReadString(kMaxLevelIdLength, ref.levelId);
    if (!s) return Result<LevelRef>::Error(std::move(s.error));
    s = reader.ReadString(kMaxCharacteristicLength, ref.characteristic);
    if (!s) return Result<LevelRef>::Error(std::move(s.error));
    s = reader.ReadEnum(ref.difficulty);
    if (!s) return Result<LevelRef>::Error(std::move(s.error));
    return Result<LevelRef>::Ok(std::move(ref));
}

// ---------------- LevelSelection ----------------

Status LevelSelection::Write(XcWriter& writer) const {
    Status s = level.Write(writer);
    if (!s) return s;
    s = writer.WriteString(songName, kMaxDisplayTextLength);
    if (!s) return s;
    s = writer.WriteString(songAuthor, kMaxDisplayTextLength);
    if (!s) return s;
    s = writer.WriteString(mapper, kMaxDisplayTextLength);
    if (!s) return s;
    writer.WriteUInt(static_cast<uint32_t>(modifiers));
    writer.WriteByte(static_cast<uint8_t>(songSpeed));
    return Status::Ok();
}

Status LevelSelection::WriteRequirements(XcWriter& writer) const {
    const size_t count = std::min(requiredCapabilities.size(), kMaxRequiredCapabilities);
    Status s = writer.WriteCount(count, kMaxRequiredCapabilities);
    if (!s) return s;
    for (size_t i = 0; i < count; ++i) {
        s = writer.WriteString(requiredCapabilities[i], kMaxCapabilityLength);
        if (!s) return s;
    }
    return Status::Ok();
}

Result<LevelSelection> LevelSelection::Read(XcReader& reader) {
    LevelSelection sel;
    Result<LevelRef> levelRes = LevelRef::Read(reader);
    if (!levelRes) return Result<LevelSelection>::Error(std::move(levelRes.error));
    sel.level = std::move(levelRes.value);

    Status s = reader.ReadString(kMaxDisplayTextLength, sel.songName);
    if (!s) return Result<LevelSelection>::Error(std::move(s.error));
    s = reader.ReadString(kMaxDisplayTextLength, sel.songAuthor);
    if (!s) return Result<LevelSelection>::Error(std::move(s.error));
    s = reader.ReadString(kMaxDisplayTextLength, sel.mapper);
    if (!s) return Result<LevelSelection>::Error(std::move(s.error));

    uint32_t rawModifiers = 0;
    s = reader.ReadUInt(rawModifiers);
    if (!s) return Result<LevelSelection>::Error(std::move(s.error));
    sel.modifiers = static_cast<ModifierFlags>(rawModifiers);

    s = reader.ReadEnum(sel.songSpeed);
    if (!s) return Result<LevelSelection>::Error(std::move(s.error));
    return Result<LevelSelection>::Ok(std::move(sel));
}

Status LevelSelection::ReadRequirements(XcReader& reader) {
    requiredCapabilities.clear();
    size_t count = 0;
    Status s = reader.ReadCount(kMaxRequiredCapabilities, count);
    if (!s) return s;

    requiredCapabilities.reserve(count);
    for (size_t i = 0; i < count; ++i) {
        std::string cap;
        s = reader.ReadString(kMaxCapabilityLength, cap);
        if (!s) return s;
        if (!cap.empty()) {
            requiredCapabilities.push_back(std::move(cap));
        }
    }
    return Status::Ok();
}

// ---------------- NoteEvent ----------------

Status NoteEvent::Write(XcWriter& writer) const {
    writer.WriteFloat(noteTimeSec);
    writer.WriteByte(lineIndex);
    writer.WriteByte(lineLayer);
    writer.WriteByte(color);
    writer.WriteByte(static_cast<uint8_t>(result));
    writer.WriteUShort(score);
    return Status::Ok();
}

Result<NoteEvent> NoteEvent::Read(XcReader& reader) {
    NoteEvent ev;
    Status s = reader.ReadFloat(ev.noteTimeSec);
    if (!s) return Result<NoteEvent>::Error(std::move(s.error));
    s = reader.ReadByte(ev.lineIndex);
    if (!s) return Result<NoteEvent>::Error(std::move(s.error));
    s = reader.ReadByte(ev.lineLayer);
    if (!s) return Result<NoteEvent>::Error(std::move(s.error));
    s = reader.ReadByte(ev.color);
    if (!s) return Result<NoteEvent>::Error(std::move(s.error));
    s = reader.ReadEnum(ev.result);
    if (!s) return Result<NoteEvent>::Error(std::move(s.error));
    s = reader.ReadUShort(ev.score);
    if (!s) return Result<NoteEvent>::Error(std::move(s.error));
    return Result<NoteEvent>::Ok(ev);
}

// ---------------- PlayerInfo ----------------

Status PlayerInfo::Write(XcWriter& writer) const {
    writer.WriteInt(playerId);
    Status s = writer.WriteString(userId, ProtocolInfo::kMaxUserIdLength);
    if (!s) return s;
    s = writer.WriteString(name, ProtocolInfo::kMaxPlayerNameLength);
    if (!s) return s;
    writer.WriteByte(static_cast<uint8_t>(platform));
    return Status::Ok();
}

Result<PlayerInfo> PlayerInfo::Read(XcReader& reader) {
    PlayerInfo info;
    Status s = reader.ReadInt(info.playerId);
    if (!s) return Result<PlayerInfo>::Error(std::move(s.error));
    s = reader.ReadString(ProtocolInfo::kMaxUserIdLength, info.userId);
    if (!s) return Result<PlayerInfo>::Error(std::move(s.error));
    s = reader.ReadString(ProtocolInfo::kMaxPlayerNameLength, info.name);
    if (!s) return Result<PlayerInfo>::Error(std::move(s.error));
    s = reader.ReadEnum(info.platform);
    if (!s) return Result<PlayerInfo>::Error(std::move(s.error));
    return Result<PlayerInfo>::Ok(std::move(info));
}

// ---------------- PlayerOptions ----------------

Status PlayerOptions::Write(XcWriter& writer) const {
    writer.WriteBool(hasDifficulty);
    writer.WriteByte(static_cast<uint8_t>(difficulty));
    writer.WriteBool(hasModifiers);
    writer.WriteUInt(static_cast<uint32_t>(modifiers));
    return Status::Ok();
}

Result<PlayerOptions> PlayerOptions::Read(XcReader& reader) {
    PlayerOptions opts;
    Status s = reader.ReadBool(opts.hasDifficulty);
    if (!s) return Result<PlayerOptions>::Error(std::move(s.error));
    s = reader.ReadEnum(opts.difficulty);
    if (!s) return Result<PlayerOptions>::Error(std::move(s.error));
    s = reader.ReadBool(opts.hasModifiers);
    if (!s) return Result<PlayerOptions>::Error(std::move(s.error));
    uint32_t rawModifiers = 0;
    s = reader.ReadUInt(rawModifiers);
    if (!s) return Result<PlayerOptions>::Error(std::move(s.error));
    opts.modifiers = static_cast<ModifierFlags>(rawModifiers);
    return Result<PlayerOptions>::Ok(opts);
}

// ---------------- PlayerPose ----------------

bool PlayerPose::IsValid() const noexcept {
    return IsValidTransform(head) && IsValidTransform(leftHand) && IsValidTransform(rightHand);
}

Status PlayerPose::Write(XcWriter& writer) const {
    WriteTransform(writer, head);
    WriteTransform(writer, leftHand);
    WriteTransform(writer, rightHand);
    return Status::Ok();
}

Result<PlayerPose> PlayerPose::Read(XcReader& reader) {
    PlayerPose pose;
    Status s = ReadTransform(reader, pose.head);
    if (!s) return Result<PlayerPose>::Error(std::move(s.error));
    s = ReadTransform(reader, pose.leftHand);
    if (!s) return Result<PlayerPose>::Error(std::move(s.error));
    s = ReadTransform(reader, pose.rightHand);
    if (!s) return Result<PlayerPose>::Error(std::move(s.error));
    return Result<PlayerPose>::Ok(pose);
}

// ---------------- ScoreSnapshot ----------------

Status ScoreSnapshot::Write(XcWriter& writer) const {
    writer.WriteInt(score);
    writer.WriteUShort(accuracyBasisPoints);
    writer.WriteInt(combo);
    writer.WriteInt(misses);
    writer.WriteInt(songTimeMs);
    writer.WriteByte(energyPercent);
    return Status::Ok();
}

Result<ScoreSnapshot> ScoreSnapshot::Read(XcReader& reader) {
    ScoreSnapshot snap;
    Status s = reader.ReadInt(snap.score);
    if (!s) return Result<ScoreSnapshot>::Error(std::move(s.error));
    s = reader.ReadUShort(snap.accuracyBasisPoints);
    if (!s) return Result<ScoreSnapshot>::Error(std::move(s.error));
    s = reader.ReadInt(snap.combo);
    if (!s) return Result<ScoreSnapshot>::Error(std::move(s.error));
    s = reader.ReadInt(snap.misses);
    if (!s) return Result<ScoreSnapshot>::Error(std::move(s.error));
    s = reader.ReadInt(snap.songTimeMs);
    if (!s) return Result<ScoreSnapshot>::Error(std::move(s.error));
    s = reader.ReadByte(snap.energyPercent);
    if (!s) return Result<ScoreSnapshot>::Error(std::move(s.error));
    return Result<ScoreSnapshot>::Ok(snap);
}

// ---------------- PlayerResult ----------------

Status PlayerResult::Write(XcWriter& writer) const {
    writer.WriteInt(playerId);
    Status s = writer.WriteString(playerName, ProtocolInfo::kMaxPlayerNameLength);
    if (!s) return s;
    writer.WriteByte(static_cast<uint8_t>(endReason));
    writer.WriteInt(score);
    writer.WriteUShort(accuracyBasisPoints);
    writer.WriteInt(misses);
    writer.WriteInt(maxCombo);
    return Status::Ok();
}

Result<PlayerResult> PlayerResult::Read(XcReader& reader) {
    PlayerResult res;
    Status s = reader.ReadInt(res.playerId);
    if (!s) return Result<PlayerResult>::Error(std::move(s.error));
    s = reader.ReadString(ProtocolInfo::kMaxPlayerNameLength, res.playerName);
    if (!s) return Result<PlayerResult>::Error(std::move(s.error));
    s = reader.ReadEnum(res.endReason);
    if (!s) return Result<PlayerResult>::Error(std::move(s.error));
    s = reader.ReadInt(res.score);
    if (!s) return Result<PlayerResult>::Error(std::move(s.error));
    s = reader.ReadUShort(res.accuracyBasisPoints);
    if (!s) return Result<PlayerResult>::Error(std::move(s.error));
    s = reader.ReadInt(res.misses);
    if (!s) return Result<PlayerResult>::Error(std::move(s.error));
    s = reader.ReadInt(res.maxCombo);
    if (!s) return Result<PlayerResult>::Error(std::move(s.error));
    return Result<PlayerResult>::Ok(std::move(res));
}

// ---------------- RoomPlayer ----------------

Status RoomPlayer::Write(XcWriter& writer) const {
    Status s = info.Write(writer);
    if (!s) return s;
    writer.WriteBool(isReady);
    writer.WriteByte(static_cast<uint8_t>(mapAvailability));
    return Status::Ok();
}

Result<RoomPlayer> RoomPlayer::Read(XcReader& reader) {
    RoomPlayer player;
    Result<PlayerInfo> infoRes = PlayerInfo::Read(reader);
    if (!infoRes) return Result<RoomPlayer>::Error(std::move(infoRes.error));
    player.info = std::move(infoRes.value);
    Status s = reader.ReadBool(player.isReady);
    if (!s) return Result<RoomPlayer>::Error(std::move(s.error));
    s = reader.ReadEnum(player.mapAvailability);
    if (!s) return Result<RoomPlayer>::Error(std::move(s.error));
    return Result<RoomPlayer>::Ok(std::move(player));
}

// ---------------- RoomSettings ----------------

RoomSettings RoomSettings::Clamped(int serverMaxPlayers) const noexcept {
    const int cappedServerMax =
        std::min(serverMaxPlayers, static_cast<int>(ProtocolInfo::kMaxPlayersPerRoom));
    const int clampedPlayers = std::max(
        static_cast<int>(kMinMaxPlayers),
        std::min(static_cast<int>(maxPlayers), cappedServerMax));
    const int clampedTimeout = std::max(
        static_cast<int>(kMinResultsTimeoutSec),
        std::min(static_cast<int>(resultsTimeoutSec), static_cast<int>(kMaxResultsTimeoutSec)));

    RoomSettings copy;
    copy.maxPlayers = static_cast<uint8_t>(clampedPlayers);
    copy.resultsTimeoutSec = static_cast<uint16_t>(clampedTimeout);
    copy.allowScoreSubmission = allowScoreSubmission;
    copy.isPublic = isPublic;
    copy.layout = EnumValidator<PlayerLayout>::IsValid(static_cast<uint8_t>(layout))
                      ? layout
                      : PlayerLayout::Lanes;
    copy.countdownSec = std::min(countdownSec, kMaxCountdownSec);
    copy.skipResults = skipResults;
    copy.songSelection = EnumValidator<SongPickMode>::IsValid(static_cast<uint8_t>(songSelection))
                             ? songSelection
                             : SongPickMode::HostPicks;
    copy.perPlayerDifficulty = perPlayerDifficulty;
    copy.perPlayerModifiers = perPlayerModifiers;
    return copy;
}

Status RoomSettings::Write(XcWriter& writer) const {
    writer.WriteByte(maxPlayers);
    writer.WriteUShort(resultsTimeoutSec);
    writer.WriteBool(allowScoreSubmission);
    return Status::Ok();
}

Status RoomSettings::WriteExtras(XcWriter& writer) const {
    writer.WriteBool(isPublic);
    writer.WriteByte(static_cast<uint8_t>(layout));
    return Status::Ok();
}

Status RoomSettings::WriteExtras2(XcWriter& writer) const {
    writer.WriteByte(countdownSec);
    writer.WriteBool(skipResults);
    writer.WriteByte(static_cast<uint8_t>(songSelection));
    writer.WriteBool(perPlayerDifficulty);
    writer.WriteBool(perPlayerModifiers);
    return Status::Ok();
}

Result<RoomSettings> RoomSettings::Read(XcReader& reader) {
    RoomSettings settings;
    Status s = reader.ReadByte(settings.maxPlayers);
    if (!s) return Result<RoomSettings>::Error(std::move(s.error));
    s = reader.ReadUShort(settings.resultsTimeoutSec);
    if (!s) return Result<RoomSettings>::Error(std::move(s.error));
    s = reader.ReadBool(settings.allowScoreSubmission);
    if (!s) return Result<RoomSettings>::Error(std::move(s.error));
    return Result<RoomSettings>::Ok(settings);
}

Status RoomSettings::ReadExtras(XcReader& reader) {
    Status s = reader.ReadBool(isPublic);
    if (!s) return s;
    return reader.ReadEnum(layout);
}

Status RoomSettings::ReadExtras2(XcReader& reader) {
    Status s = reader.ReadByte(countdownSec);
    if (!s) return s;
    s = reader.ReadBool(skipResults);
    if (!s) return s;
    s = reader.ReadEnum(songSelection);
    if (!s) return s;
    s = reader.ReadBool(perPlayerDifficulty);
    if (!s) return s;
    return reader.ReadBool(perPlayerModifiers);
}

// ---------------- Suggestion ----------------

Status Suggestion::Write(XcWriter& writer) const {
    writer.WriteBool(level.has_value());
    if (level.has_value()) {
        Status s = level->Write(writer);
        if (!s) return s;
    }
    writer.WriteBool(hasModifiers);
    writer.WriteUInt(static_cast<uint32_t>(modifiers));
    writer.WriteByte(static_cast<uint8_t>(songSpeed));
    return Status::Ok();
}

Result<Suggestion> Suggestion::Read(XcReader& reader) {
    Suggestion sug;
    bool hasLevel = false;
    Status s = reader.ReadBool(hasLevel);
    if (!s) return Result<Suggestion>::Error(std::move(s.error));
    if (hasLevel) {
        Result<LevelSelection> levelRes = LevelSelection::Read(reader);
        if (!levelRes) return Result<Suggestion>::Error(std::move(levelRes.error));
        sug.level = std::move(levelRes.value);
    }
    s = reader.ReadBool(sug.hasModifiers);
    if (!s) return Result<Suggestion>::Error(std::move(s.error));
    uint32_t rawModifiers = 0;
    s = reader.ReadUInt(rawModifiers);
    if (!s) return Result<Suggestion>::Error(std::move(s.error));
    sug.modifiers = static_cast<ModifierFlags>(rawModifiers);
    s = reader.ReadEnum(sug.songSpeed);
    if (!s) return Result<Suggestion>::Error(std::move(s.error));
    return Result<Suggestion>::Ok(std::move(sug));
}

// ---------------- VoicePeer ----------------

Status VoicePeer::Write(XcWriter& writer) const {
    writer.WriteInt(peerId);
    Status s = writer.WriteString(displayName, ProtocolInfo::kMaxPlayerNameLength);
    if (!s) return s;
    writer.WriteBool(isMuted);
    return Status::Ok();
}

Result<VoicePeer> VoicePeer::Read(XcReader& reader) {
    VoicePeer peer;
    Status s = reader.ReadInt(peer.peerId);
    if (!s) return Result<VoicePeer>::Error(std::move(s.error));
    s = reader.ReadString(ProtocolInfo::kMaxPlayerNameLength, peer.displayName);
    if (!s) return Result<VoicePeer>::Error(std::move(s.error));
    s = reader.ReadBool(peer.isMuted);
    if (!s) return Result<VoicePeer>::Error(std::move(s.error));
    return Result<VoicePeer>::Ok(std::move(peer));
}

}  // namespace xc::protocol
