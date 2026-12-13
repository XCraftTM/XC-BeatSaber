#include <cmath>
#include <cstdint>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <limits>
#include <random>
#include <set>
#include <span>
#include <string>
#include <vector>

#include "xc/protocol/clock_sync.hpp"
#include "xc/protocol/models.hpp"
#include "xc/protocol/packets.hpp"
#include "xc/protocol/protocol_info.hpp"
#include "xc/protocol/reader.hpp"
#include "xc/protocol/serializer.hpp"
#include "xc/protocol/voice_channel_key.hpp"
#include "xc/protocol/writer.hpp"

using namespace xc::protocol;

namespace {

int g_failures = 0;
int g_assertions = 0;

void Expect(bool condition, const std::string& message, int line) {
    ++g_assertions;
    if (!condition) {
        ++g_failures;
        std::cerr << "[FAIL] line " << line << ": " << message << "\n";
    }
}

#define EXPECT(cond, msg) Expect((cond), (msg), __LINE__)

struct VectorEntry {
    uint8_t kind = 0;
    uint16_t id = 0;
    std::string name;
    std::vector<uint8_t> payload;
};

uint16_t ReadLe16(const uint8_t* p) {
    return static_cast<uint16_t>(
        static_cast<uint16_t>(p[0]) | static_cast<uint16_t>(static_cast<uint16_t>(p[1]) << 8u));
}

uint32_t ReadLe32(const uint8_t* p) {
    return static_cast<uint32_t>(p[0]) |
           (static_cast<uint32_t>(p[1]) << 8u) |
           (static_cast<uint32_t>(p[2]) << 16u) |
           (static_cast<uint32_t>(p[3]) << 24u);
}

std::vector<VectorEntry> LoadVectors(const std::filesystem::path& path) {
    std::ifstream in(path, std::ios::binary);
    EXPECT(in.is_open(), "Failed to open vector file: " + path.string());
    if (!in.is_open()) {
        return {};
    }

    std::vector<uint8_t> bytes(
        (std::istreambuf_iterator<char>(in)), std::istreambuf_iterator<char>());
    EXPECT(bytes.size() >= 8, "Vector file too small");
    if (bytes.size() < 8) {
        return {};
    }

    EXPECT(std::memcmp(bytes.data(), "XCV1", 4) == 0, "Invalid vector file magic");
    const uint32_t count = ReadLe32(bytes.data() + 4);
    size_t pos = 8;

    std::vector<VectorEntry> entries;
    entries.reserve(count);

    for (uint32_t i = 0; i < count; ++i) {
        if (pos + 1 + 2 + 2 > bytes.size()) {
            EXPECT(false, "Truncated vector header at entry " + std::to_string(i));
            return {};
        }
        VectorEntry e;
        e.kind = bytes[pos];
        pos += 1;
        e.id = ReadLe16(bytes.data() + pos);
        pos += 2;
        const uint16_t nameLen = ReadLe16(bytes.data() + pos);
        pos += 2;

        if (pos + nameLen + 4 > bytes.size()) {
            EXPECT(false, "Truncated vector name at entry " + std::to_string(i));
            return {};
        }
        e.name.assign(reinterpret_cast<const char*>(bytes.data() + pos), nameLen);
        pos += nameLen;

        const uint32_t payloadLen = ReadLe32(bytes.data() + pos);
        pos += 4;
        if (pos + payloadLen > bytes.size()) {
            EXPECT(false, "Truncated vector payload at entry " + std::to_string(i));
            return {};
        }
        e.payload.assign(bytes.begin() + static_cast<std::ptrdiff_t>(pos),
                         bytes.begin() + static_cast<std::ptrdiff_t>(pos + payloadLen));
        pos += payloadLen;
        entries.push_back(std::move(e));
    }

    EXPECT(pos == bytes.size(), "Trailing bytes in vector file");
    return entries;
}

std::filesystem::path FindVectorsPath(int argc, char** argv) {
    if (argc >= 2) {
        return std::filesystem::path(argv[1]);
    }
    std::filesystem::path dir = std::filesystem::current_path();
    while (!dir.empty()) {
        std::filesystem::path candidate = dir / "protocol" / "vectors" / "vectors.bin";
        if (std::filesystem::exists(candidate)) {
            return candidate;
        }
        if (dir == dir.parent_path()) {
            break;
        }
        dir = dir.parent_path();
    }
    return "protocol/vectors/vectors.bin";
}

void TestGoldenVectors(const std::vector<VectorEntry>& entries) {
    PacketSerializer serializer;

    const auto& registered = PacketSerializer::RegisteredIds();
    EXPECT(registered.size() == 58, "Expected 58 registered packets");

    size_t roundtripCount = 0;
    size_t oldVersionCount = 0;
    size_t voiceKeyCount = 0;
    std::set<uint16_t> seenTypicalIds;
    std::set<uint16_t> seenMaxIds;

    for (const VectorEntry& e : entries) {
        if (e.kind == 0) {
            ++roundtripCount;
            Result<Packet> decoded = serializer.Decode(e.payload);
            EXPECT(decoded.ok, "Decode failed for " + e.name + ": " + decoded.error);
            if (!decoded.ok) {
                continue;
            }

            EXPECT(
                static_cast<uint16_t>(GetPacketId(decoded.value)) == e.id,
                "PacketId mismatch for " + e.name);

            Result<std::vector<uint8_t>> reencoded = serializer.Encode(decoded.value);
            EXPECT(reencoded.ok, "Re-encode failed for " + e.name + ": " + reencoded.error);
            EXPECT(
                reencoded.value == e.payload,
                "Byte-for-byte mismatch after roundtrip for " + e.name +
                    " (expected " + std::to_string(e.payload.size()) + " bytes, got " +
                    std::to_string(reencoded.value.size()) + ")");

            const size_t payloadBytes = e.payload.size() - ProtocolInfo::kFrameHeaderSizeBytes;
            const size_t declaredMax = GetPacketMaxPayloadSizeBytes(decoded.value);
            EXPECT(payloadBytes <= declaredMax, "Payload exceeds declared max for " + e.name);
            EXPECT(
                declaredMax + ProtocolInfo::kFrameHeaderSizeBytes <= ProtocolInfo::kMaxPacketSizeBytes,
                "Declared max exceeds frame limit for " + e.name);

            if (e.name.ends_with(".typical")) {
                seenTypicalIds.insert(e.id);

                // Forward compatibility: higher version + trailing bytes must decode identically.
                std::vector<uint8_t> future = e.payload;
                future[2] = static_cast<uint8_t>(GetPacketVersion(decoded.value) + 1);
                future.insert(future.end(), {1, 2, 3, 4});
                Result<Packet> futureDecoded = serializer.Decode(future);
                EXPECT(futureDecoded.ok, "Future version decode failed for " + e.name);
                if (futureDecoded.ok) {
                    Result<std::vector<uint8_t>> futureReencoded = serializer.Encode(futureDecoded.value);
                    EXPECT(
                        futureReencoded.ok && futureReencoded.value == e.payload,
                        "Future version re-encode mismatch for " + e.name);
                }

                // Every truncated prefix must be cleanly rejected.
                for (size_t cut = 0; cut < e.payload.size(); ++cut) {
                    Result<Packet> trunc = serializer.Decode(std::span<const uint8_t>(e.payload.data(), cut));
                    EXPECT(
                        !trunc.ok,
                        "Truncated frame at " + std::to_string(cut) + " bytes was not rejected for " + e.name);
                }
            } else if (e.name.ends_with(".max")) {
                seenMaxIds.insert(e.id);
            }
        } else if (e.kind == 1) {
            ++oldVersionCount;
            Result<Packet> decoded = serializer.Decode(e.payload);
            EXPECT(decoded.ok, "Old-version decode failed for " + e.name + ": " + decoded.error);
            if (!decoded.ok) {
                continue;
            }
            EXPECT(
                static_cast<uint16_t>(GetPacketId(decoded.value)) == e.id,
                "Old-version PacketId mismatch for " + e.name);

            if (e.name == "RoomState.v1") {
                const auto* p = std::get_if<RoomStatePacket>(&decoded.value);
                EXPECT(p != nullptr, "RoomState.v1 wrong type");
                if (p) {
                    EXPECT(p->roomCode == "ABCDE", "RoomState.v1 roomCode");
                    EXPECT(p->hostPlayerId == 7, "RoomState.v1 hostPlayerId");
                    EXPECT(p->forbiddenModIds.empty(), "RoomState.v1 forbiddenModIds");
                    EXPECT(p->ruleViolatorIds.empty(), "RoomState.v1 ruleViolatorIds");
                    EXPECT(p->kind == RoomKind::Custom, "RoomState.v1 default kind");
                    EXPECT(p->difficulties == DifficultyMask::All, "RoomState.v1 default difficulties");
                    EXPECT(p->voiceToken.empty(), "RoomState.v1 default voiceToken");
                }
            } else if (e.name == "PlayerStateChanged.v1") {
                const auto* p = std::get_if<PlayerStateChangedPacket>(&decoded.value);
                EXPECT(p != nullptr, "PlayerStateChanged.v1 wrong type");
                if (p) {
                    EXPECT(p->playerId == 3, "PlayerStateChanged.v1 playerId");
                    EXPECT(p->isReady, "PlayerStateChanged.v1 isReady");
                    EXPECT(p->mapAvailability == MapAvailability::Ready, "PlayerStateChanged.v1 mapAvailability");
                    EXPECT(!p->violatesRules, "PlayerStateChanged.v1 violatesRules default");
                }
            } else if (e.name == "RoomSettings.v1") {
                const auto* p = std::get_if<RoomSettingsPacket>(&decoded.value);
                EXPECT(p != nullptr, "RoomSettings.v1 wrong type");
                if (p) {
                    EXPECT(p->settings.maxPlayers == 6, "RoomSettings.v1 maxPlayers");
                    EXPECT(p->settings.resultsTimeoutSec == 12, "RoomSettings.v1 resultsTimeoutSec");
                    EXPECT(p->settings.allowScoreSubmission, "RoomSettings.v1 allowScoreSubmission");
                    EXPECT(!p->settings.isPublic, "RoomSettings.v1 default isPublic");
                    EXPECT(p->settings.layout == PlayerLayout::Lanes, "RoomSettings.v1 default layout");
                    EXPECT(p->settings.songSelection == SongPickMode::HostPicks, "RoomSettings.v1 default songSelection");
                }
            } else if (e.name == "RoomSettings.v2") {
                const auto* p = std::get_if<RoomSettingsPacket>(&decoded.value);
                EXPECT(p != nullptr, "RoomSettings.v2 wrong type");
                if (p) {
                    EXPECT(p->settings.maxPlayers == 8, "RoomSettings.v2 maxPlayers");
                    EXPECT(p->settings.isPublic, "RoomSettings.v2 isPublic");
                    EXPECT(p->settings.layout == PlayerLayout::Gallery, "RoomSettings.v2 layout");
                    EXPECT(p->settings.songSelection == SongPickMode::HostPicks, "RoomSettings.v2 default songSelection");
                    EXPECT(!p->settings.perPlayerDifficulty, "RoomSettings.v2 default perPlayerDifficulty");
                    EXPECT(!p->settings.perPlayerModifiers, "RoomSettings.v2 default perPlayerModifiers");
                }
            } else if (e.name == "RoomState.v4") {
                const auto* p = std::get_if<RoomStatePacket>(&decoded.value);
                EXPECT(p != nullptr, "RoomState.v4 wrong type");
                if (p) {
                    EXPECT(p->roomCode == "ABCDE", "RoomState.v4 roomCode");
                    EXPECT(p->pickerPlayerId == 1, "RoomState.v4 pickerPlayerId");
                    EXPECT(p->voiceToken.empty(), "RoomState.v4 default voiceToken");
                }
            } else if (e.name == "Suggest.v1" || e.name == "PlayerSuggestion.v1") {
                const auto* direct = std::get_if<SuggestPacket>(&decoded.value);
                const auto* relay = std::get_if<PlayerSuggestionPacket>(&decoded.value);
                const auto& level = direct ? direct->suggestion.level : relay->suggestion.level;
                EXPECT(level && level->songName == "Legacy" && level->requiredCapabilities.empty(), "Legacy requirements");
            } else {
                EXPECT(false, "Unexpected old-version vector name: " + e.name);
            }
        } else if (e.kind == 2) {
            ++voiceKeyCount;
            EXPECT(e.payload.size() == VoiceChannelKey::kKeyLengthBytes, "Voice key payload size");
            Result<VoiceChannelKey::KeyBytes> key =
                (e.id == 0) ? VoiceChannelKey::FromLobbyCode(e.name)
                            : VoiceChannelKey::FromRoomToken(e.name);
            EXPECT(key.ok, "VoiceChannelKey failed for '" + e.name + "': " + key.error);
            if (key.ok && e.payload.size() == VoiceChannelKey::kKeyLengthBytes) {
                EXPECT(
                    std::memcmp(key.value.data(), e.payload.data(), VoiceChannelKey::kKeyLengthBytes) == 0,
                    "VoiceChannelKey SHA-256 mismatch for '" + e.name + "'");
            }
        } else {
            EXPECT(false, "Unknown vector entry kind");
        }
    }

    EXPECT(roundtripCount == registered.size() * 2, "Expected typical+max for all registered packets");
    EXPECT(seenTypicalIds.size() == registered.size(), "All registered packet ids seen in typical");
    EXPECT(seenMaxIds.size() == registered.size(), "All registered packet ids seen in max");
    EXPECT(oldVersionCount == 7, "Expected 7 old-version vectors");
    EXPECT(voiceKeyCount == 3, "Expected 3 voice key vectors");

    std::cout << "[OK] Golden vectors verified: " << roundtripCount << " roundtrip frames ("
              << registered.size() << " packets x2), " << oldVersionCount
              << " old-version frames, " << voiceKeyCount << " voice keys\n";
}

void TestVoiceChannelKey() {
    // Standard SHA-256 known-answer tests (FIPS 180-4).
    const auto emptyHash = VoiceChannelKey::Sha256({});
    const auto emptyHex = VoiceChannelKey::ToHex(emptyHash);
    EXPECT(
        emptyHex.ok &&
            emptyHex.value == "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855",
        "SHA-256 empty string KAT");

    const std::string abc = "abc";
    const auto abcHash = VoiceChannelKey::Sha256(
        std::span<const uint8_t>(reinterpret_cast<const uint8_t*>(abc.data()), abc.size()));
    const auto abcHex = VoiceChannelKey::ToHex(abcHash);
    EXPECT(
        abcHex.ok &&
            abcHex.value == "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD",
        "SHA-256 'abc' KAT");

    auto a = VoiceChannelKey::FromLobbyCode("  MyLobby-42 ");
    auto b = VoiceChannelKey::FromLobbyCode("mylobby-42");
    auto room = VoiceChannelKey::FromRoomToken("mylobby-42");
    auto roomUpper = VoiceChannelKey::FromRoomToken("MyLobby-42");
    EXPECT(a.ok && b.ok && room.ok && roomUpper.ok, "Valid voice keys succeed");
    EXPECT(a.value == b.value, "Lobby code normalization matches");
    EXPECT(a.value != room.value, "Domain separation lobby vs room");
    EXPECT(room.value != roomUpper.value, "Room token stays case-sensitive");

    EXPECT(!VoiceChannelKey::FromLobbyCode("ab").ok, "Short lobby code rejected");
    EXPECT(!VoiceChannelKey::FromLobbyCode("   ab  ").ok, "Whitespace-padded short lobby code rejected");
    EXPECT(!VoiceChannelKey::FromLobbyCode(std::string(33, 'a')).ok, "Long lobby code rejected");
    EXPECT(!VoiceChannelKey::FromRoomToken("   ").ok, "Empty room token rejected");
    EXPECT(!VoiceChannelKey::ToHex(std::vector<uint8_t>(16, 0)).ok, "Invalid key length ToHex rejected");
}

void TestClockSyncEstimator() {
    // 1. Symmetric latency -> exact offset.
    {
        ClockSyncEstimator estimator;
        constexpr int64_t kTrueOffset = 5000;
        for (int i = 0; i < 10; ++i) {
            const int64_t send = i * 100;
            const int64_t server = send + 20 + kTrueOffset;
            EXPECT(estimator.AddSample(send, server, send + 40), "AddSample returns true");
        }
        EXPECT(estimator.IsSynchronized(), "Synchronized after 10 samples");
        EXPECT(estimator.OffsetMs() == kTrueOffset, "Exact symmetric offset");
        EXPECT(estimator.RoundTripMs() == 40, "Exact symmetric RTT");
        EXPECT(estimator.SpreadMs() == 0, "Zero spread");
        EXPECT(estimator.ToServerTimeMs(10) == kTrueOffset + 10, "ToServerTimeMs");
        EXPECT(estimator.ToLocalTimeMs(kTrueOffset + 10) == 10, "ToLocalTimeMs");
    }

    // 2. Slow outliers are ignored.
    {
        ClockSyncEstimator estimator;
        constexpr int64_t kTrueOffset = -2000;
        for (int i = 0; i < 8; ++i) {
            const int64_t send = i * 100;
            estimator.AddSample(send, send + 10 + kTrueOffset, send + 20);
        }
        for (int i = 0; i < 4; ++i) {
            const int64_t send = 1000 + i * 100;
            estimator.AddSample(send, send + 400 + kTrueOffset, send + 450);
        }
        EXPECT(estimator.OffsetMs() == kTrueOffset, "Slow outliers ignored for offset");
        EXPECT(estimator.RoundTripMs() == 20, "Slow outliers ignored for RTT");
    }

    // 3. Jittered samples stay within 10 ms.
    {
        std::mt19937 rng(1234);
        std::uniform_int_distribution<int> dist(0, 24);
        ClockSyncEstimator estimator;
        constexpr int64_t kTrueOffset = 123456;
        for (int i = 0; i < 50; ++i) {
            const int64_t send = i * 250;
            const int up = 15 + dist(rng);
            const int down = 15 + dist(rng);
            estimator.AddSample(send, send + up + kTrueOffset, send + up + down);
        }
        EXPECT(
            estimator.OffsetMs() >= kTrueOffset - 10 && estimator.OffsetMs() <= kTrueOffset + 10,
            "Jittered offset within 10 ms");
    }

    // 4. Negative RTT rejected.
    {
        ClockSyncEstimator estimator;
        EXPECT(!estimator.AddSample(100, 200, 50), "Negative RTT rejected");
        EXPECT(estimator.SampleCount() == 0, "Rejected sample not added");
    }

    // 5. Not synchronized until MinSamplesForSync, Reset works.
    {
        ClockSyncEstimator estimator;
        for (size_t i = 0; i < ClockSyncEstimator::kMinSamplesForSync - 1; ++i) {
            estimator.AddSample(static_cast<int64_t>(i), static_cast<int64_t>(i), static_cast<int64_t>(i) + 2);
        }
        EXPECT(!estimator.IsSynchronized(), "Not synchronized before min samples");
        estimator.AddSample(10, 10, 12);
        EXPECT(estimator.IsSynchronized(), "Synchronized at min samples");

        estimator.Reset();
        EXPECT(!estimator.IsSynchronized(), "Not synchronized after reset");
        EXPECT(estimator.OffsetMs() == 0, "Offset 0 after reset");
        EXPECT(estimator.SampleCount() == 0, "SampleCount 0 after reset");
    }

    // 6. Window size eviction & checked Create.
    {
        auto bad = ClockSyncEstimator::Create(3);
        EXPECT(!bad.ok, "Create rejects windowSize < 5");

        auto good = ClockSyncEstimator::Create(8);
        EXPECT(good.ok, "Create accepts windowSize = 8");
        if (good.ok) {
            for (int i = 0; i < 20; ++i) {
                good.value.AddSample(i, i, i + 2);
            }
            EXPECT(good.value.SampleCount() == 8, "Window keeps only 8 recent samples");
        }
    }
}

void TestSerializationAndValidation() {
    // Primitives + UTF-8 roundtrip.
    {
        XcWriter writer(1);
        writer.WriteByte(250);
        writer.WriteBool(true);
        writer.WriteUShort(65000);
        writer.WriteInt(-123456);
        writer.WriteUInt(4000000000u);
        writer.WriteLong(std::numeric_limits<int64_t>::min());
        writer.WriteFloat(1.5f);
        EXPECT(writer.WriteString("Gr\xC3\xBC\xC3\x9F" "e \xE2\x82\xAC", 16).ok, "WriteString UTF-8");

        XcReader reader(writer.Bytes());
        EXPECT(reader.ReadByte().value == 250, "ReadByte");
        EXPECT(reader.ReadBool().value == true, "ReadBool");
        EXPECT(reader.ReadUShort().value == 65000, "ReadUShort");
        EXPECT(reader.ReadInt().value == -123456, "ReadInt");
        EXPECT(reader.ReadUInt().value == 4000000000u, "ReadUInt");
        EXPECT(reader.ReadLong().value == std::numeric_limits<int64_t>::min(), "ReadLong");
        EXPECT(reader.ReadFloat().value == 1.5f, "ReadFloat");
        auto s = reader.ReadString(16);
        EXPECT(s.ok && s.value == "Gr\xC3\xBC\xC3\x9F" "e \xE2\x82\xAC", "ReadString UTF-8");
        EXPECT(reader.Remaining() == 0, "Remaining == 0");
    }

    // 4-byte UTF-8 (supplementary plane) counts as 2 UTF-16 code units, matching C# string.Length.
    {
        const std::string emoji = "\xF0\x9F\x8E\xB5";  // U+1F3B5 (4 UTF-8 bytes, 2 UTF-16 units)
        XcWriter w1;
        EXPECT(!w1.WriteString(emoji, 1).ok, "4-byte emoji rejected for maxChars=1");
        EXPECT(w1.WriteString(emoji, 2).ok, "4-byte emoji accepted for maxChars=2");

        XcReader rFail(w1.Bytes());
        EXPECT(!rFail.ReadString(1).ok, "ReadString rejects 4-byte emoji when maxChars=1");

        XcReader rOk(w1.Bytes());
        auto read = rOk.ReadString(2);
        EXPECT(read.ok && read.value == emoji, "ReadString accepts 4-byte emoji when maxChars=2");
    }

    // Invalid UTF-8 sequences must all be rejected.
    {
        const std::vector<std::vector<uint8_t>> badUtf8 = {
            {0xC3, 0x28},              // invalid continuation
            {0x80},                    // lone continuation
            {0xC0, 0xAF},              // overlong 2-byte
            {0xC1, 0xBF},              // overlong 2-byte
            {0xE0, 0x80, 0xAF},        // overlong 3-byte
            {0xED, 0xA0, 0x80},        // UTF-16 high surrogate U+D800
            {0xED, 0xBF, 0xBF},        // UTF-16 low surrogate U+DFFF
            {0xF0, 0x80, 0x80, 0xAF},  // overlong 4-byte
            {0xF4, 0x90, 0x80, 0x80},  // > U+10FFFF
            {0xF5, 0x80, 0x80, 0x80},  // invalid lead byte
            {0xE2, 0x82},              // truncated 3-byte
            {0xF0, 0x9F, 0x8E},        // truncated 4-byte
        };
        for (const auto& seq : badUtf8) {
            XcWriter w;
            w.WriteUShort(static_cast<uint16_t>(seq.size()));
            for (uint8_t b : seq) {
                w.WriteByte(b);
            }
            XcReader r(w.Bytes());
            EXPECT(!r.ReadString(16).ok, "Invalid UTF-8 rejected on read");

            XcWriter w2;
            std::string_view sv(reinterpret_cast<const char*>(seq.data()), seq.size());
            EXPECT(!w2.WriteString(sv, 16).ok, "Invalid UTF-8 rejected on write");
        }
    }

    // Bool / Enum / NaN / Inf rejection.
    {
        const std::vector<uint8_t> badBool = {2};
        EXPECT(!XcReader(badBool).ReadBool().ok, "Bool value 2 rejected");

        const std::vector<uint8_t> badEnum = {200};
        EXPECT(!XcReader(badEnum).ReadEnum<RoomPhase>().ok, "Undefined RoomPhase rejected");
        EXPECT(!XcReader(badEnum).ReadEnum<Difficulty>().ok, "Undefined Difficulty rejected");
        EXPECT(!XcReader(badEnum).ReadEnum<MapAvailability>().ok, "Undefined MapAvailability rejected");
        EXPECT(!XcReader(badEnum).ReadEnum<Platform>().ok, "Undefined Platform rejected");
        EXPECT(!XcReader(badEnum).ReadEnum<PlayerLayout>().ok, "Undefined PlayerLayout rejected");
        EXPECT(!XcReader(badEnum).ReadEnum<SongPickMode>().ok, "Undefined SongPickMode rejected");
        EXPECT(!XcReader(badEnum).ReadEnum<SongSpeed>().ok, "Undefined SongSpeed rejected");
        EXPECT(!XcReader(badEnum).ReadEnum<StartStage>().ok, "Undefined StartStage rejected");
        EXPECT(!XcReader(badEnum).ReadEnum<NoteResult>().ok, "Undefined NoteResult rejected");
        EXPECT(!XcReader(badEnum).ReadEnum<LevelEndReason>().ok, "Undefined LevelEndReason rejected");
        EXPECT(!XcReader(badEnum).ReadEnum<PlayerLeftReason>().ok, "Undefined PlayerLeftReason rejected");
        EXPECT(!XcReader(std::vector<uint8_t>{4}).ReadEnum<PlayerLeftReason>().ok, "PlayerLeftReason value 4 rejected");
        EXPECT(!XcReader(badEnum).ReadEnum<RoomKind>().ok, "Undefined RoomKind rejected");

        for (float nonFinite : {
                 std::numeric_limits<float>::quiet_NaN(),
                 std::numeric_limits<float>::infinity(),
                 -std::numeric_limits<float>::infinity()}) {
            XcWriter w;
            w.WriteFloat(nonFinite);
            EXPECT(!XcReader(w.Bytes()).ReadFloat().ok, "Non-finite float rejected");
        }
    }

    // Unknown packet id, version 0, oversized frame, oversized list count.
    {
        PacketSerializer serializer;
        EXPECT(!serializer.Decode({}).ok, "Empty frame rejected");

        const std::vector<uint8_t> unknownId = {0xFF, 0xFF, 1};
        EXPECT(!serializer.Decode(unknownId).ok, "Unknown PacketId rejected");

        auto ping = serializer.Encode(PingPacket{123});
        EXPECT(ping.ok, "Ping encode");
        ping.value[2] = 0;
        EXPECT(!serializer.Decode(ping.value).ok, "Packet version 0 rejected");

        std::vector<uint8_t> oversized(ProtocolInfo::kMaxPacketSizeBytes + 1, 0);
        EXPECT(!serializer.Decode(oversized).ok, "Oversized frame rejected");

        // RoomState claiming 11 players must be rejected before allocating.
        XcWriter w;
        w.WriteUShort(static_cast<uint16_t>(PacketId::RoomState));
        w.WriteByte(1);
        EXPECT(w.WriteString("ABCDE", ProtocolInfo::kRoomCodeLength).ok, "write code");
        w.WriteByte(static_cast<uint8_t>(RoomPhase::Lobby));
        w.WriteInt(1);
        EXPECT(RoomSettings{}.Write(w).ok, "write settings");
        w.WriteBool(false);
        w.WriteUShort(static_cast<uint16_t>(ProtocolInfo::kMaxPlayersPerRoom + 1));
        EXPECT(!serializer.Decode(w.Bytes()).ok, "Oversized RoomState player list rejected");

        // Encode list over limit rejected.
        RoomStatePacket tooMany;
        tooMany.roomCode = "ABCDE";
        tooMany.players.resize(ProtocolInfo::kMaxPlayersPerRoom + 1);
        EXPECT(!serializer.Encode(tooMany).ok, "Encode list over limit rejected");
    }

    // Unknown ErrorCode & ModifierFlags bits preserved; DifficultyMask extra bits masked.
    {
        PacketSerializer serializer;
        ErrorPacket err;
        err.code = static_cast<ErrorCode>(9999);
        err.message = "future error";
        err.isFatal = false;
        auto enc = serializer.Encode(err);
        EXPECT(enc.ok, "Encode unknown ErrorCode");
        auto dec = serializer.Decode(enc.value);
        EXPECT(dec.ok, "Decode unknown ErrorCode");
        if (dec.ok) {
            const auto* p = std::get_if<ErrorPacket>(&dec.value);
            EXPECT(p && static_cast<uint16_t>(p->code) == 9999, "Unknown ErrorCode preserved");
        }

        // BanPlayerPacket, ErrorCode::Banned, ErrorCode::Timeout, and PlayerLeftReason::Banned roundtrip.
        {
            BanPlayerPacket ban;
            ban.playerId = 42;
            auto banEnc = serializer.Encode(ban);
            EXPECT(banEnc.ok, "Encode BanPlayerPacket");
            auto banDec = serializer.Decode(banEnc.value);
            EXPECT(banDec.ok, "Decode BanPlayerPacket");
            if (banDec.ok) {
                const auto* p = std::get_if<BanPlayerPacket>(&banDec.value);
                EXPECT(p != nullptr && p->playerId == 42, "BanPlayerPacket playerId roundtrip");
            }

            PlayerLeftPacket left;
            left.playerId = 42;
            left.reason = PlayerLeftReason::Banned;
            auto leftEnc = serializer.Encode(left);
            EXPECT(leftEnc.ok, "Encode PlayerLeftPacket(Banned)");
            auto leftDec = serializer.Decode(leftEnc.value);
            EXPECT(leftDec.ok, "Decode PlayerLeftPacket(Banned)");
            if (leftDec.ok) {
                const auto* p = std::get_if<PlayerLeftPacket>(&leftDec.value);
                EXPECT(p != nullptr && p->playerId == 42 && p->reason == PlayerLeftReason::Banned,
                       "PlayerLeftPacket(Banned) roundtrip");
            }

            ErrorPacket banErr;
            banErr.code = ErrorCode::Banned;
            banErr.message = "You were banned from this lobby by the host.";
            banErr.isFatal = false;
            auto banErrEnc = serializer.Encode(banErr);
            EXPECT(banErrEnc.ok, "Encode ErrorPacket(Banned)");
            auto banErrDec = serializer.Decode(banErrEnc.value);
            EXPECT(banErrDec.ok, "Decode ErrorPacket(Banned)");
            if (banErrDec.ok) {
                const auto* p = std::get_if<ErrorPacket>(&banErrDec.value);
                EXPECT(p != nullptr && p->code == ErrorCode::Banned && !p->isFatal,
                       "ErrorPacket(Banned) roundtrip");
            }

            ErrorPacket timeoutErr;
            timeoutErr.code = ErrorCode::Timeout;
            timeoutErr.message = "Heartbeat timeout";
            timeoutErr.isFatal = true;
            auto timeoutEnc = serializer.Encode(timeoutErr);
            EXPECT(timeoutEnc.ok, "Encode ErrorPacket(Timeout)");
            auto timeoutDec = serializer.Decode(timeoutEnc.value);
            EXPECT(timeoutDec.ok, "Decode ErrorPacket(Timeout)");
            if (timeoutDec.ok) {
                const auto* p = std::get_if<ErrorPacket>(&timeoutDec.value);
                EXPECT(p != nullptr && p->code == ErrorCode::Timeout && p->isFatal,
                       "ErrorPacket(Timeout) roundtrip");
            }
        }

        // DifficultyMask high bits masked off in RoomStatePacket::Read.
        RoomStatePacket rs;
        rs.roomCode = "ABCDE";
        rs.difficulties = static_cast<DifficultyMask>(0xFF);
        auto rsEnc = serializer.Encode(rs);
        EXPECT(rsEnc.ok, "Encode RoomState with extra DifficultyMask bits");
        auto rsDec = serializer.Decode(rsEnc.value);
        EXPECT(rsDec.ok, "Decode RoomState with extra DifficultyMask bits");
        if (rsDec.ok) {
            const auto* p = std::get_if<RoomStatePacket>(&rsDec.value);
            EXPECT(p && p->difficulties == DifficultyMask::All, "DifficultyMask masked to All");
        }
    }

    // Model helpers.
    {
        const std::string hash = "abcdef0123456789abcdef0123456789abcdef01";
        LevelRef lvl;
        lvl.levelId = "custom_level_" + hash;
        auto extracted = lvl.CustomLevelHash();
        EXPECT(
            extracted.has_value() && *extracted == "ABCDEF0123456789ABCDEF0123456789ABCDEF01",
            "CustomLevelHash upper-cased");
        EXPECT(!(LevelRef{"100Bills", "Standard", Difficulty::Easy}.CustomLevelHash().has_value()), "Official level");
        EXPECT(!(LevelRef{"custom_level_abcdef0123", "Standard", Difficulty::Easy}.CustomLevelHash().has_value()), "Short hash");
        EXPECT(!(LevelRef{"custom_level_/../../UserData", "Standard", Difficulty::Easy}.CustomLevelHash().has_value()), "Path traversal rejected");
        EXPECT(!(LevelRef{"custom_level_" + std::string(40, 'G'), "Standard", Difficulty::Easy}.CustomLevelHash().has_value()), "Non-hex rejected");

        RoomSettings s;
        s.maxPlayers = 200;
        s.resultsTimeoutSec = 9999;
        RoomSettings c = s.Clamped(6);
        EXPECT(c.maxPlayers == 6, "Clamped maxPlayers");
        EXPECT(c.resultsTimeoutSec == RoomSettings::kMaxResultsTimeoutSec, "Clamped timeout");
        RoomSettings zero;
        zero.maxPlayers = 0;
        EXPECT(zero.Clamped(10).maxPlayers == RoomSettings::kMinMaxPlayers, "Clamped min players");

        ScoreSnapshot validSnap;
        validSnap.accuracyBasisPoints = 10000;
        validSnap.energyPercent = 100;
        EXPECT(validSnap.IsValid(), "Valid ScoreSnapshot");
        ScoreSnapshot badAcc;
        badAcc.accuracyBasisPoints = 10001;
        EXPECT(!badAcc.IsValid(), "Invalid ScoreSnapshot accuracy");
        ScoreSnapshot badScore;
        badScore.score = -1;
        EXPECT(!badScore.IsValid(), "Invalid ScoreSnapshot score");
        ScoreSnapshot badEnergy;
        badEnergy.energyPercent = 101;
        EXPECT(!badEnergy.IsValid(), "Invalid ScoreSnapshot energy");

        EXPECT(PlayerPose{}.IsValid(), "Default PlayerPose valid");
        PlayerPose farPose;
        farPose.head[1] = 500.0f;
        EXPECT(!farPose.IsValid(), "Far PlayerPose invalid");
        PlayerPose nonUnitPose;
        nonUnitPose.leftHand[3] = 2.0f;
        EXPECT(!nonUnitPose.IsValid(), "Non-unit PlayerPose invalid");
        PlayerPose nanPose;
        nanPose.head[0] = std::numeric_limits<float>::quiet_NaN();
        EXPECT(!nanPose.IsValid(), "NaN PlayerPose invalid");
        PlayerPose infPose;
        infPose.rightHand[0] = std::numeric_limits<float>::infinity();
        EXPECT(!infPose.IsValid(), "Inf PlayerPose invalid");
    }
}

void TestFuzzing(const std::vector<VectorEntry>& entries) {
    PacketSerializer serializer;
    std::mt19937 rng(0x58435031u);

    // 1. Random garbage frames of various lengths (0..512 bytes).
    for (int i = 0; i < 10000; ++i) {
        const size_t len = rng() % 513;
        std::vector<uint8_t> buf(len);
        for (uint8_t& b : buf) {
            b = static_cast<uint8_t>(rng() & 0xFFu);
        }
        auto res = serializer.Decode(buf);
        if (res.ok) {
            // Any decoded frame must re-encode safely without UB/crash.
            auto reenc = serializer.Encode(res.value);
            EXPECT(reenc.ok, "Fuzz-decoded packet failed to re-encode");
        }
    }

    // 2. Mutated golden frames (bit flips, byte overwrites, truncations).
    std::vector<const std::vector<uint8_t>*> corpus;
    for (const auto& e : entries) {
        if (e.kind == 0 || e.kind == 1) {
            corpus.push_back(&e.payload);
        }
    }
    EXPECT(!corpus.empty(), "Fuzz corpus non-empty");
    if (corpus.empty()) {
        return;
    }

    for (int i = 0; i < 10000; ++i) {
        std::vector<uint8_t> mutated = *corpus[rng() % corpus.size()];
        const int mutations = 1 + static_cast<int>(rng() % 5);
        for (int m = 0; m < mutations && !mutated.empty(); ++m) {
            const size_t idx = rng() % mutated.size();
            const unsigned mode = rng() % 3;
            if (mode == 0) {
                mutated[idx] ^= static_cast<uint8_t>(1u << (rng() % 8));
            } else if (mode == 1) {
                mutated[idx] = static_cast<uint8_t>(rng() & 0xFFu);
            } else {
                mutated.resize(idx);
            }
        }
        auto res = serializer.Decode(mutated);
        if (res.ok) {
            auto reenc = serializer.Encode(res.value);
            EXPECT(reenc.ok, "Mutated-decoded packet failed to re-encode");
        }
    }

    std::cout << "[OK] Fuzz test passed: 20000 random/mutated frames decoded safely\n";
}

}  // namespace

int main(int argc, char** argv) {
    const std::filesystem::path vectorPath = FindVectorsPath(argc, argv);
    const std::vector<VectorEntry> entries = LoadVectors(vectorPath);

    TestGoldenVectors(entries);
    TestVoiceChannelKey();
    TestClockSyncEstimator();
    TestSerializationAndValidation();
    TestFuzzing(entries);

    if (g_failures > 0) {
        std::cerr << "FAILED: " << g_failures << " failure(s) out of " << g_assertions << " assertions.\n";
        return 1;
    }

    std::cout << "ALL TESTS PASSED (" << g_assertions << " assertions, 0 failures).\n";
    return 0;
}
