#include <atomic>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <functional>
#include <iostream>
#include <string>
#include <thread>
#include <vector>

#include "enet.h"
#include "xc/core/room_context.hpp"
#include "xc/multiplayer/http_transport.hpp"
#include "xc/multiplayer/live_ranking.hpp"
#include "xc/multiplayer/multiplayer_config.hpp"
#include "xc/multiplayer/multiplayer_session.hpp"
#include "xc/multiplayer/rest_client.hpp"
#include "xc/multiplayer/zip_extractor.hpp"
#include "xc/protocol/serializer.hpp"

using namespace xc::multiplayer;
using namespace xc::protocol;

namespace {

int gPassed = 0;
int gFailed = 0;

#define CHECK(cond, msg)                                                                        \
    do {                                                                                        \
        if (cond) {                                                                             \
            ++gPassed;                                                                          \
        } else {                                                                                \
            ++gFailed;                                                                          \
            std::cerr << "[FAIL] " << __FILE__ << ":" << __LINE__ << " (" << (msg) << ")\n";   \
        }                                                                                       \
    } while (0)

std::filesystem::path makeTempTestRoot(const std::string& name) {
    auto p = std::filesystem::temp_directory_path() /
             ("xc_mp_test_" + name + "_" +
              std::to_string(std::chrono::steady_clock::now().time_since_epoch().count()));
    std::filesystem::create_directories(p);
    return p;
}

// Helper to craft a raw stored ZIP archive containing arbitrary entry names (including malicious Zip-Slip paths!).
bool writeRawStoredZip(const std::filesystem::path& zipPath,
                       const std::vector<std::pair<std::string, std::string>>& entries) {
    auto writeU16 = [](std::ostream& o, uint16_t v) {
        uint8_t b[2] = {static_cast<uint8_t>(v & 0xFFu), static_cast<uint8_t>((v >> 8) & 0xFFu)};
        o.write(reinterpret_cast<const char*>(b), 2);
    };
    auto writeU32 = [](std::ostream& o, uint32_t v) {
        uint8_t b[4] = {
            static_cast<uint8_t>(v & 0xFFu),
            static_cast<uint8_t>((v >> 8) & 0xFFu),
            static_cast<uint8_t>((v >> 16) & 0xFFu),
            static_cast<uint8_t>((v >> 24) & 0xFFu),
        };
        o.write(reinterpret_cast<const char*>(b), 4);
    };
    auto calcCrc = [](const std::string& data) -> uint32_t {
        uint32_t c = 0xFFFFFFFFu;
        for (unsigned char ch : data) {
            c ^= ch;
            for (int k = 0; k < 8; ++k) {
                c = (c & 1u) ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
            }
        }
        return ~c;
    };

    std::ofstream out(zipPath, std::ios::binary | std::ios::trunc);
    if (!out.is_open()) return false;

    struct Meta {
        std::string name;
        uint32_t crc;
        uint32_t size;
        uint32_t offset;
    };
    std::vector<Meta> metas;
    metas.reserve(entries.size());

    for (const auto& [name, content] : entries) {
        Meta m;
        m.name = name;
        m.crc = calcCrc(content);
        m.size = static_cast<uint32_t>(content.size());
        m.offset = static_cast<uint32_t>(out.tellp());

        writeU32(out, 0x04034B50u);
        writeU16(out, 20);
        writeU16(out, 0);
        writeU16(out, 0);  // stored
        writeU16(out, 0);
        writeU16(out, 0);
        writeU32(out, m.crc);
        writeU32(out, m.size);
        writeU32(out, m.size);
        writeU16(out, static_cast<uint16_t>(name.size()));
        writeU16(out, 0);
        out.write(name.data(), static_cast<std::streamsize>(name.size()));
        out.write(content.data(), static_cast<std::streamsize>(content.size()));
        metas.push_back(std::move(m));
    }

    uint32_t cdStart = static_cast<uint32_t>(out.tellp());
    for (const auto& m : metas) {
        writeU32(out, 0x02014B50u);
        writeU16(out, 20);
        writeU16(out, 20);
        writeU16(out, 0);
        writeU16(out, 0);
        writeU16(out, 0);
        writeU16(out, 0);
        writeU32(out, m.crc);
        writeU32(out, m.size);
        writeU32(out, m.size);
        writeU16(out, static_cast<uint16_t>(m.name.size()));
        writeU16(out, 0);
        writeU16(out, 0);
        writeU16(out, 0);
        writeU16(out, 0);
        writeU32(out, 0);
        writeU32(out, m.offset);
        out.write(m.name.data(), static_cast<std::streamsize>(m.name.size()));
    }
    uint32_t cdSize = static_cast<uint32_t>(out.tellp()) - cdStart;

    writeU32(out, 0x06054B50u);
    writeU16(out, 0);
    writeU16(out, 0);
    writeU16(out, static_cast<uint16_t>(metas.size()));
    writeU16(out, static_cast<uint16_t>(metas.size()));
    writeU32(out, cdSize);
    writeU32(out, cdStart);
    writeU16(out, 0);
    out.flush();
    return out.good();
}

void testSelectionAndRoster() {
    RoomSnapshot room;
    room.inRoom = true;
    room.localPlayerId = 1;
    room.players.resize(3);
    for (int i = 0; i < 3; ++i) room.players[i].info.playerId = i + 1;
    LevelSelection song;
    song.level.levelId = "custom_level_repeat";
    room.selectMap(song);
    const auto key = room.selectionKey();
    room.players[0].mapAvailability = MapAvailability::Ready;
    room.downloadPercent[1] = 90;
    room.selectMap(song);
    CHECK(!key.empty() && room.selectionKey() != key, "identical pick gets a new availability report");
    CHECK(room.localPlayer()->mapAvailability == MapAvailability::Unknown && room.downloadPercent.empty(),
          "stale availability and progress cleared");
    CHECK(!room.shouldDownloadNow(), "browsing never downloads a ZIP");
    room.startStage = StartStage::WaitingForMaps;
    CHECK(room.shouldDownloadNow(), "start permits download");
    room.startStage = StartStage::None;
    room.phase = RoomPhase::Playing;
    CHECK(room.shouldDownloadNow(), "late join permits download");
    room.awaitingRoster = true;
    PlayerScorePacket score;
    score.playerId = 3;
    room.receiveScore(score);
    room.receiveScore(score);
    CHECK(room.currentParticipants == std::vector<int32_t>{3}, "legacy scoring excludes idle host and duplicates");
    LevelStartPacket start;
    start.participantIds = {3};
    CHECK(!room.admitsLocalPlayer(start), "another joiner cannot release our start gate");
    start.participantIds.push_back(1);
    CHECK(room.admitsLocalPlayer(start), "confirmed player may start");
}

void testMultiplayerConfig() {
    std::cout << "=== Test 1: MultiplayerConfig save/load + corrupt fallback ===\n";
    auto root = makeTempTestRoot("config");
    auto cfgPath = (root / "XC.Multiplayer.json").string();

    // Missing file -> defaults
    MultiplayerConfig def = loadMultiplayerConfig(cfgPath);
    CHECK(def.serverUrl == xc::core::kDefaultServerUrl, "default serverUrl");
    CHECK(def.scoreSendRateHz == 4, "default scoreSendRateHz");
    CHECK(std::fabs(def.jumpInLoadBufferSec - 1.5f) < 0.001f, "default jumpInLoadBufferSec");
    CHECK(std::fabs(def.replayDelaySec - 0.35f) < 0.001f, "default replayDelaySec");
    CHECK(std::fabs(def.lobbyMusicVolume - 0.8f) < 0.001f, "default lobbyMusicVolume");
    CHECK(def.poseSendRateHz == 30, "default poseSendRateHz");
    CHECK(def.showAvatars == true, "default showAvatars");
    CHECK(def.showOtherPlayersNotes == true, "default showOtherPlayersNotes");
    CHECK(def.replaceOnlineButton == true, "default replaceOnlineButton");
    CHECK(def.spectateView == SpectateViewMode::FromRight, "default spectateView");
    CHECK(def.liveRankingPosition == LiveRankingPosition::FarLeft, "default liveRankingPosition");
    CHECK(std::fabs(def.liveRankingOffsetX) < 0.001f && std::fabs(def.liveRankingOffsetY) < 0.001f &&
              std::fabs(def.liveRankingOffsetZ) < 0.001f && std::fabs(def.liveRankingTiltDeg) < 0.001f &&
              std::fabs(def.liveRankingScale - 1.0f) < 0.001f,
          "default live ranking offsets/tilt/scale");
    CHECK(def.hideSpectateAvatars == false, "default hideSpectateAvatars");
    CHECK(def.quickPlayDifficulties == 0, "default quickPlayDifficulties");

    // Save custom values and reload
    MultiplayerConfig custom;
    custom.serverUrl = "https://example.xcrafttm.dev:8443";
    custom.scoreSendRateHz = 8;
    custom.jumpInLoadBufferSec = 4.5f;
    custom.replayDelaySec = 1.25f;
    custom.lobbyMusicVolume = 0.35f;
    custom.poseSendRateHz = 45;
    custom.showAvatars = false;
    custom.showOtherPlayersNotes = false;
    custom.replaceOnlineButton = false;
    custom.compactMenus = true;
    custom.spectateView = SpectateViewMode::Pov;
    custom.liveRankingPosition = LiveRankingPosition::Floor;
    custom.liveRankingOffsetX = -0.35f;
    custom.liveRankingOffsetY = 0.15f;
    custom.liveRankingOffsetZ = 1.25f;
    custom.liveRankingTiltDeg = -10.0f;
    custom.liveRankingScale = 1.20f;
    custom.hideSpectateAvatars = true;
    custom.quickPlayDifficulties = 0x15;
    xc::protocol::RoomSettings savedDefaults;
    savedDefaults.isPublic = true;
    savedDefaults.maxPlayers = 4;
    savedDefaults.layout = xc::protocol::PlayerLayout::Front;
    savedDefaults.songSelection = xc::protocol::SongPickMode::Vote;
    savedDefaults.perPlayerDifficulty = true;
    savedDefaults.perPlayerModifiers = true;
    savedDefaults.countdownSec = 99;
    savedDefaults.skipResults = true;
    savedDefaults.resultsTimeoutSec = 45;
    savedDefaults.allowScoreSubmission = true;
    custom.roomDefaults = savedDefaults;
    custom.roomForbiddenMods = std::vector<std::string>{" IntroSkip ", "", "introskip", "Chroma"};

    CHECK(saveMultiplayerConfig(cfgPath, custom), "saveMultiplayerConfig succeeded");
    CHECK(!std::filesystem::exists(cfgPath + ".tmp"), "atomic save left no .tmp file");

    MultiplayerConfig loaded = loadMultiplayerConfig(cfgPath);
    CHECK(loaded.serverUrl == custom.serverUrl, "loaded serverUrl matches");
    CHECK(loaded.scoreSendRateHz == 8, "loaded scoreSendRateHz matches");
    CHECK(std::fabs(loaded.jumpInLoadBufferSec - 4.5f) < 0.01f, "loaded jumpInLoadBufferSec matches");
    CHECK(std::fabs(loaded.replayDelaySec - 1.25f) < 0.01f, "loaded replayDelaySec matches");
    CHECK(std::fabs(loaded.lobbyMusicVolume - 0.35f) < 0.01f, "loaded lobbyMusicVolume matches");
    CHECK(loaded.poseSendRateHz == 45, "loaded poseSendRateHz matches");
    CHECK(loaded.showAvatars == false, "loaded showAvatars matches");
    CHECK(loaded.showOtherPlayersNotes == false, "loaded showOtherPlayersNotes matches");
    CHECK(!def.compactMenus && loaded.compactMenus, "compact menus default off and persist");
    CHECK(loaded.replaceOnlineButton == false, "loaded replaceOnlineButton matches");
    CHECK(loaded.spectateView == SpectateViewMode::Pov, "loaded spectateView matches");
    CHECK(loaded.liveRankingPosition == LiveRankingPosition::Floor, "loaded liveRankingPosition matches");
    CHECK(std::fabs(loaded.liveRankingOffsetX - (-0.35f)) < 0.01f &&
              std::fabs(loaded.liveRankingOffsetY - 0.15f) < 0.01f &&
              std::fabs(loaded.liveRankingOffsetZ - 1.25f) < 0.01f &&
              std::fabs(loaded.liveRankingTiltDeg - (-10.0f)) < 0.01f &&
              std::fabs(loaded.liveRankingScale - 1.20f) < 0.01f,
          "loaded live ranking offsets/tilt/scale match");
    CHECK(loaded.hideSpectateAvatars == true, "loaded hideSpectateAvatars matches");
    CHECK(loaded.quickPlayDifficulties == 0x15, "loaded quickPlayDifficulties matches");
    CHECK(!def.roomDefaults.has_value() && !def.roomForbiddenMods.has_value(), "room defaults start empty");
    CHECK(loaded.roomDefaults.has_value(), "loaded roomDefaults present");
    if (loaded.roomDefaults.has_value()) {
        const auto& rd = *loaded.roomDefaults;
        CHECK(!rd.isPublic, "roomDefaults forces isPublic false");
        CHECK(rd.countdownSec == xc::protocol::RoomSettings::kMaxCountdownSec, "roomDefaults clamps countdownSec");
        CHECK(rd.layout == xc::protocol::PlayerLayout::Front, "roomDefaults layout matches");
        CHECK(rd.songSelection == xc::protocol::SongPickMode::Vote, "roomDefaults songSelection matches");
        CHECK(rd.perPlayerDifficulty && rd.perPlayerModifiers, "roomDefaults per-player flags match");
        CHECK(rd.skipResults && rd.allowScoreSubmission && rd.resultsTimeoutSec == 45, "roomDefaults extra flags match");
    }
    CHECK(loaded.roomForbiddenMods.has_value() &&
              *loaded.roomForbiddenMods == (std::vector<std::string>{"IntroSkip", "Chroma"}),
          "loaded roomForbiddenMods normalized and preserved");

    // Merge preserves existing room's isPublic & maxPlayers and returns nullopt when already matching.
    xc::protocol::RoomSettings existingRoom;
    existingRoom.isPublic = true;
    existingRoom.maxPlayers = 6;
    auto merged = mergeRoomDefaultsForRoom(existingRoom, loaded.roomDefaults);
    CHECK(merged.has_value() && merged->isPublic && merged->maxPlayers == 6 &&
              merged->layout == xc::protocol::PlayerLayout::Front &&
              merged->songSelection == xc::protocol::SongPickMode::Vote,
          "mergeRoomDefaultsForRoom preserves isPublic/maxPlayers and applies saved fields");
    CHECK(!mergeRoomDefaultsForRoom(*merged, loaded.roomDefaults).has_value(),
          "mergeRoomDefaultsForRoom returns nullopt when room already matches");
    auto rulesApply = buildRulesToApplyForRoom({}, loaded.roomForbiddenMods);
    CHECK(rulesApply.has_value() && *rulesApply == (std::vector<std::string>{"IntroSkip", "Chroma"}),
          "buildRulesToApplyForRoom applies saved blocked mods");
    CHECK(!buildRulesToApplyForRoom({"introskip", "chroma"}, loaded.roomForbiddenMods).has_value(),
          "buildRulesToApplyForRoom returns nullopt when matching case-insensitively");
    auto clearRules = buildRulesToApplyForRoom({"IntroSkip"}, std::vector<std::string>{});
    CHECK(clearRules.has_value() && clearRules->empty(),
          "buildRulesToApplyForRoom clears previous host rules when empty list saved");

    // Legacy timing defaults migration (6.0s -> 1.5s, 0.75s -> 0.35s)
    {
        std::ofstream legacy(cfgPath, std::ios::binary | std::ios::trunc);
        legacy << "{\n"
               << "  \"ServerUrl\": \"https://example.xcrafttm.dev\",\n"
               << "  \"JumpInLoadBufferSec\": 6.0,\n"
               << "  \"ReplayDelaySec\": 0.75\n"
               << "}\n";
    }
    MultiplayerConfig migrated = loadMultiplayerConfig(cfgPath);
    CHECK(migrated.serverUrl == "https://example.xcrafttm.dev", "legacy migration preserves serverUrl");
    CHECK(std::fabs(migrated.jumpInLoadBufferSec - 1.5f) < 0.001f, "legacy migration 6.0f -> 1.5f");
    CHECK(std::fabs(migrated.replayDelaySec - 0.35f) < 0.001f, "legacy migration 0.75f -> 0.35f");

    // Non-legacy custom timing values are preserved without migration
    {
        std::ofstream nonLegacy(cfgPath, std::ios::binary | std::ios::trunc);
        nonLegacy << "{\n"
                  << "  \"JumpInLoadBufferSec\": 2.25,\n"
                  << "  \"ReplayDelaySec\": 0.5\n"
                  << "}\n";
    }
    MultiplayerConfig preserved = loadMultiplayerConfig(cfgPath);
    CHECK(std::fabs(preserved.jumpInLoadBufferSec - 2.25f) < 0.001f, "non-legacy jumpInLoadBufferSec preserved");
    CHECK(std::fabs(preserved.replayDelaySec - 0.5f) < 0.001f, "non-legacy replayDelaySec preserved");

    // Live ranking position: names as the PC config writes them, the settings labels, numbers, garbage
    const std::pair<const char*, LiveRankingPosition> rankingValues[] = {
        {"\"FarLeft\"", LiveRankingPosition::FarLeft},         {"\"Left\"", LiveRankingPosition::Left},
        {"\"Right\"", LiveRankingPosition::Right},             {"\"FarRight\"", LiveRankingPosition::FarRight},
        {"\"Top\"", LiveRankingPosition::Top},                 {"\"TopLeft\"", LiveRankingPosition::TopLeft},
        {"\"TopRight\"", LiveRankingPosition::TopRight},       {"\"BottomLeft\"", LiveRankingPosition::BottomLeft},
        {"\"BottomRight\"", LiveRankingPosition::BottomRight}, {"\"BelowCombo\"", LiveRankingPosition::BelowCombo},
        {"\"BelowMultiplier\"", LiveRankingPosition::BelowMultiplier},
        {"\"Floor\"", LiveRankingPosition::Floor},             {"\"FloorLeft\"", LiveRankingPosition::FloorLeft},
        {"\"FloorRight\"", LiveRankingPosition::FloorRight},   {"\"Off\"", LiveRankingPosition::Off},
        {"\"Far right\"", LiveRankingPosition::FarRight},      {"\"Floor left\"", LiveRankingPosition::FloorLeft},
        {"\"Below combo\"", LiveRankingPosition::BelowCombo},  {"\"Hidden\"", LiveRankingPosition::Off},
        {"\"top\"", LiveRankingPosition::Top},                 {"3", LiveRankingPosition::FarRight},
        {"11", LiveRankingPosition::Floor},                    {"14", LiveRankingPosition::Off},
        {"42", LiveRankingPosition::FarLeft},                  {"\"Nowhere\"", LiveRankingPosition::FarLeft},
    };
    for (const auto& [json, expected] : rankingValues) {
        {
            std::ofstream file(cfgPath, std::ios::binary | std::ios::trunc);
            file << "{ \"LiveRankingPosition\": " << json << " }\n";
        }
        CHECK(loadMultiplayerConfig(cfgPath).liveRankingPosition == expected,
              std::string("liveRankingPosition parses ") + json);
    }

    // The default pose is the panel's pose before the setting existed.
    const LiveRankingPose farLeft = liveRankingPose(LiveRankingPosition::FarLeft);
    CHECK(farLeft.xM == -2.4f && farLeft.yM == 1.6f && farLeft.zM == 3.0f && farLeft.yawDeg == -35.0f &&
              farLeft.pitchDeg == 0.0f,
          "default live ranking pose unchanged");

    // Direction (degrees off straight ahead, negative = left) of the panel's top-left corner, where the
    // ranking text starts. 0.58 m is half the panel's width.
    const auto textStartDeg = [](LiveRankingPosition position) {
        const float degToRad = 3.14159265f / 180.0f;
        const float halfWidthM = 0.58f;
        const LiveRankingPose pose = liveRankingPose(position);
        const float x = pose.xM - halfWidthM * std::cos(pose.yawDeg * degToRad);
        const float z = pose.zM + halfWidthM * std::sin(pose.yawDeg * degToRad);
        return std::atan2(x, z) / degToRad;
    };
    const float farLeftDeg = textStartDeg(LiveRankingPosition::FarLeft);
    const float leftDeg = textStartDeg(LiveRankingPosition::Left);
    const float rightDeg = textStartDeg(LiveRankingPosition::Right);
    const float farRightDeg = textStartDeg(LiveRankingPosition::FarRight);
    CHECK(farLeftDeg < leftDeg && leftDeg < 0.0f && 0.0f < rightDeg && rightDeg < farRightDeg,
          "live ranking text runs Far left < Left < centre < Right < Far right");
    CHECK(leftDeg - farLeftDeg > 5.0f && farRightDeg - rightDeg > 5.0f,
          "near and far live ranking positions differ noticeably");
    // The game's HUD columns sit about 25 degrees off-centre; side text must start outside them.
    const float hudColumnOuterEdgeDeg = 28.0f;
    CHECK(rightDeg > hudColumnOuterEdgeDeg, "Right starts outside the right HUD column");
    const LiveRankingPose top = liveRankingPose(LiveRankingPosition::Top);
    CHECK(top.yM > 2.0f && top.pitchDeg < 0.0f && top.yawDeg == 0.0f && std::fabs(top.xM) < 0.5f && top.centered,
          "Top is above the lanes, centered, and tilted towards the player");

    const LiveRankingPose floorBase = liveRankingPose(LiveRankingPosition::Floor);
    CHECK(isFloorLiveRankingPosition(LiveRankingPosition::Floor) &&
              isFloorLiveRankingPosition(LiveRankingPosition::FloorLeft) &&
              isFloorLiveRankingPosition(LiveRankingPosition::FloorRight) &&
              !isFloorLiveRankingPosition(LiveRankingPosition::FarLeft),
          "isFloorLiveRankingPosition identifies Floor presets");
    CHECK(floorBase.yM < 0.25f && floorBase.pitchDeg > 60.0f && floorBase.centered,
          "Floor sits low on the floor angled upward and centered");

    MultiplayerConfig floorCfg;
    floorCfg.liveRankingPosition = LiveRankingPosition::Floor;
    floorCfg.liveRankingOffsetX = 0.40f;
    floorCfg.liveRankingOffsetY = -1.50f;  // must clamp above floor surface (0.04m)
    floorCfg.liveRankingOffsetZ = 1.20f;   // slides further forward along the floor
    floorCfg.liveRankingTiltDeg = 30.0f;   // must clamp to <= 90 deg
    floorCfg.liveRankingScale = 1.30f;
    const LiveRankingPose floorResolved = resolveLiveRankingPose(floorCfg);
    CHECK(std::fabs(floorResolved.xM - (floorBase.xM + 0.40f)) < 0.01f, "Floor offsetX shifts laterally");
    CHECK(std::fabs(floorResolved.yM - 0.04f) < 0.001f, "Floor offsetY clamps above floor (>= 0.04m)");
    CHECK(std::fabs(floorResolved.zM - (floorBase.zM + 1.20f)) < 0.01f, "Floor offsetZ moves forward along floor");
    CHECK(std::fabs(floorResolved.pitchDeg - 90.0f) < 0.01f, "Floor pitch clamps to <= 90 deg");
    CHECK(std::fabs(floorResolved.scale - 1.30f) < 0.01f, "resolveLiveRankingPose propagates scale");

    // Corrupt JSON -> safe fallback to defaults
    {
        std::ofstream corrupt(cfgPath, std::ios::binary | std::ios::trunc);
        corrupt << "{ \"ServerUrl\": \"https://bad\", \"ScoreSendRateHz\": [broken";
    }
    MultiplayerConfig fallback = loadMultiplayerConfig(cfgPath);
    CHECK(fallback.serverUrl == xc::core::kDefaultServerUrl, "corrupt fallback serverUrl");
    CHECK(fallback.scoreSendRateHz == 4, "corrupt fallback scoreSendRateHz");
    CHECK(fallback.showAvatars == true, "corrupt fallback showAvatars");

    // Sanitize clamping
    MultiplayerConfig insane;
    insane.serverUrl = "ftp://not-valid";
    insane.scoreSendRateHz = 9999;
    insane.poseSendRateHz = -5;
    insane.lobbyMusicVolume = 5.0f;
    insane.spectateView = static_cast<SpectateViewMode>(99);
    insane.liveRankingPosition = static_cast<LiveRankingPosition>(99);
    insane.liveRankingOffsetX = 99.0f;
    insane.liveRankingOffsetY = -99.0f;
    insane.liveRankingOffsetZ = 99.0f;
    insane.liveRankingTiltDeg = -180.0f;
    insane.liveRankingScale = 10.0f;
    insane.quickPlayDifficulties = 0xFF;
    insane.sanitize();
    CHECK(insane.serverUrl == xc::core::kDefaultServerUrl, "sanitize bad scheme -> default");
    CHECK(insane.scoreSendRateHz == 20, "sanitize clamps scoreSendRateHz");
    CHECK(insane.poseSendRateHz == 5, "sanitize clamps poseSendRateHz");
    CHECK(std::fabs(insane.lobbyMusicVolume - 1.0f) < 0.001f, "sanitize clamps lobbyMusicVolume");
    CHECK(insane.spectateView == SpectateViewMode::FromRight, "sanitize resets invalid spectateView");
    CHECK(insane.liveRankingPosition == LiveRankingPosition::FarLeft, "sanitize resets invalid liveRankingPosition");
    CHECK(std::fabs(insane.liveRankingOffsetX - 2.5f) < 0.001f &&
              std::fabs(insane.liveRankingOffsetY - (-2.0f)) < 0.001f &&
              std::fabs(insane.liveRankingOffsetZ - 3.0f) < 0.001f &&
              std::fabs(insane.liveRankingTiltDeg - (-45.0f)) < 0.001f &&
              std::fabs(insane.liveRankingScale - 1.6f) < 0.001f,
          "sanitize clamps live ranking offsets/tilt/scale");
    CHECK(insane.quickPlayDifficulties == 0x1F, "sanitize masks quickPlayDifficulties");

    std::filesystem::remove_all(root);
}

void testLiveRankingText() {
    std::cout << "=== Test 1b: live ranking text ===\n";
    const std::string header = "<color=#00E5FF>XC</color> Live\n";

    CHECK(formatLiveRanking({}) == header, "an empty round shows the header only");

    std::vector<LiveRankingRow> rows = {
        LiveRankingRow{"Second", 1000, 9050, 12, true, false},
        LiveRankingRow{"Waiting", -1, 10000, 0, false, false},
        LiveRankingRow{"First", 2500, 9876, 40, true, true},
    };
    CHECK(formatLiveRanking(rows) == header + "1. <color=#00E5FF>First</color>  2500  98.8%  40x\n"
                                              "2. Second  1000  90.5%  12x\n"
                                              "3. Waiting  \xE2\x80\x93\n",
          "rows are ranked by score, the highlighted row is coloured, a missing score shows a dash");

    CHECK(formatLiveRanking({LiveRankingRow{"ABCDEFGHIJKLMNOPQRSTUVWXYZ", 1, 10000, 1, true, false}}) ==
              header + "1. ABCDEFGHIJKLMNO\xE2\x80\xA6  1  100.0%  1x\n",
          "long names are cut to 15 characters and an ellipsis");
    CHECK(formatLiveRanking({LiveRankingRow{"ABCDEFGHIJKLMNOP", 1, 10000, 1, true, false}}) ==
              header + "1. ABCDEFGHIJKLMNOP  1  100.0%  1x\n",
          "a 16 character name is kept whole");

    CHECK(escapeRichText("<b>x</b>") == "\xE2\x80\x8B<b>x\xE2\x80\x8B</b>", "tags in names are defused");
    CHECK(formatLiveRanking({LiveRankingRow{"<size=900>", 5, 10000, 0, true, false}})
                  .find("1. \xE2\x80\x8B<size=900>  5") != std::string::npos,
          "a name cannot inject rich text into the ranking");

    const std::string sample = formatLiveRanking(sampleLiveRankingRows());
    CHECK(sample.rfind(header, 0) == 0 && sample.find("1. <color=#00E5FF>You</color>") != std::string::npos &&
              sample.find("3. Player 3  \xE2\x80\x93\n") != std::string::npos,
          "the sample ranking shows a highlighted player and one without a score");
}

void testRestJsonParsers() {
    std::cout << "=== Test 2: RestClient JSON parsers ===\n";

    // /status
    {
        auto res = RestClient::parseStatusJson(
            R"({"name":"XC.Server","version":"0.1.0","protocolVersion":1,"udpPort":7650,"rooms":3,"players":12})");
        CHECK(res.ok, "/status parses cleanly");
        CHECK(res.value.name == "XC.Server", "/status name");
        CHECK(res.value.version == "0.1.0", "/status version");
        CHECK(res.value.protocolVersion == 1, "/status protocolVersion");
        CHECK(res.value.udpPort == 7650, "/status udpPort");
        CHECK(res.value.rooms == 3, "/status rooms");
        CHECK(res.value.players == 12, "/status players");

        auto bad = RestClient::parseStatusJson(R"({"name":"broken"})");
        CHECK(!bad.ok, "/status rejects missing required fields");
    }

    // POST /rooms
    {
        auto res = RestClient::parseCreateRoomJson(
            R"({"code":"AB3CD","hostKey":"secret-key-999","udpPort":7650})");
        CHECK(res.ok, "POST /rooms parses cleanly");
        CHECK(res.value.code == "AB3CD", "POST /rooms code");
        CHECK(res.value.hostKey == "secret-key-999", "POST /rooms hostKey");
        CHECK(res.value.udpPort == 7650, "POST /rooms udpPort");

        auto bad = RestClient::parseCreateRoomJson(R"({"code":"AB3CD","udpPort":7650})");
        CHECK(!bad.ok, "POST /rooms rejects missing hostKey");
    }

    // POST /quickplay
    {
        auto res = RestClient::parseQuickPlayJson(R"({"code":"QP7XY","udpPort":7650})");
        CHECK(res.ok, "POST /quickplay parses cleanly");
        CHECK(res.value.code == "QP7XY", "POST /quickplay code");
        CHECK(res.value.udpPort == 7650, "POST /quickplay udpPort");
    }

    // GET /rooms
    {
        auto res = RestClient::parsePublicRoomsJson(
            R"([
                {"code":"R1234","name":"Friday Lobby","kind":"Custom","playerCount":2,"maxPlayers":10,"phase":"Lobby","songName":null,"difficulties":31},
                {"code":"QP999","name":"QuickPlay","kind":"QuickPlay","playerCount":4,"maxPlayers":6,"phase":"Playing","songName":"Reality Check","difficulties":24}
            ])");
        CHECK(res.ok, "GET /rooms parses cleanly");
        CHECK(res.value.size() == 2, "GET /rooms count == 2");
        if (res.value.size() == 2) {
            CHECK(res.value[0].code == "R1234", "room 0 code");
            CHECK(!res.value[0].isQuickPlay, "room 0 is custom");
            CHECK(res.value[0].songName.empty(), "room 0 null songName -> empty");
            CHECK(res.value[1].code == "QP999", "room 1 code");
            CHECK(res.value[1].isQuickPlay, "room 1 is QuickPlay");
            CHECK(res.value[1].playerCount == 4 && res.value[1].maxPlayers == 6, "room 1 counts");
            CHECK(res.value[1].songName == "Reality Check", "room 1 songName");
            CHECK(res.value[1].difficulties == (DifficultyMask::Expert | DifficultyMask::ExpertPlus),
                  "room 1 difficulties mask");
        }

        auto empty = RestClient::parsePublicRoomsJson("[]");
        CHECK(empty.ok && empty.value.empty(), "GET /rooms empty array");
    }

    // BeatSaver /maps/hash/{hash}
    {
        const std::string targetHash = "0123456789abcdef0123456789abcdef01234567";
        const std::string json =
            R"json({
                "id": "25f",
                "name": "Test Song",
                "metadata": {
                    "songName": "Test: Song / *Name*",
                    "songSubName": "(VIP Remix)",
                    "songAuthorName": "Artist",
                    "levelAuthorName": "Mapper",
                    "bpm": 175.5,
                    "duration": 212
                },
                "versions": [
                    {
                        "hash": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                        "downloadURL": "https://cdn.example/old.zip",
                        "diffs": [
                            {"characteristic": "Standard", "difficulty": "Easy", "nps": 1.0, "njs": 10.0, "offset": 0.0, "notes": 100, "obstacles": 2, "bombs": 0}
                        ]
                    },
                    {
                        "hash": "0123456789ABCDEF0123456789ABCDEF01234567",
                        "downloadURL": "https://cdn.example/new.zip",
                        "coverURL": "https://cdn.example/cover.jpg",
                        "diffs": [
                            {"characteristic": "Standard", "difficulty": "Hard", "nps": 4.25, "njs": 16.5, "offset": -0.25, "notes": 512, "obstacles": 14, "bombs": 8},
                            {"characteristic": "OneSaber", "difficulty": "ExpertPlus", "nps": 7.75, "njs": 20.0, "offset": 0.5, "notes": 980, "obstacles": 32, "bombs": 19}
                        ]
                    }
                ]
            })json";
        auto res = RestClient::parseBeatSaverMapJson(json, targetHash);
        CHECK(res.ok, "BeatSaver JSON parses cleanly");
        CHECK(res.value.id == "25f", "BeatSaver id");
        CHECK(res.value.songName == "Test: Song / *Name*", "BeatSaver songName");
        CHECK(res.value.songSubName == "(VIP Remix)", "BeatSaver songSubName");
        CHECK(res.value.levelAuthorName == "Mapper", "BeatSaver mapper");
        CHECK(std::fabs(res.value.bpm - 175.5f) < 0.01f, "BeatSaver bpm");
        CHECK(res.value.durationSec == 212, "BeatSaver durationSec");
        CHECK(res.value.downloadUrl == "https://cdn.example/new.zip", "BeatSaver matched version URL");
        CHECK(res.value.coverUrl == "https://cdn.example/cover.jpg", "BeatSaver matched version coverURL");
        CHECK(res.value.diffs.size() == 2, "BeatSaver matched version diffs count == 2");
        if (res.value.diffs.size() == 2) {
            const auto& d0 = res.value.diffs[0];
            CHECK(d0.characteristic == "Standard", "BeatSaver diff 0 characteristic");
            CHECK(d0.difficulty == Difficulty::Hard, "BeatSaver diff 0 difficulty Hard");
            CHECK(std::fabs(d0.nps - 4.25f) < 0.01f, "BeatSaver diff 0 nps");
            CHECK(std::fabs(d0.njs - 16.5f) < 0.01f, "BeatSaver diff 0 njs");
            CHECK(std::fabs(d0.offset - (-0.25f)) < 0.01f, "BeatSaver diff 0 offset");
            CHECK(d0.notes == 512, "BeatSaver diff 0 notes");
            CHECK(d0.obstacles == 14, "BeatSaver diff 0 obstacles");
            CHECK(d0.bombs == 8, "BeatSaver diff 0 bombs");

            const auto& d1 = res.value.diffs[1];
            CHECK(d1.characteristic == "OneSaber", "BeatSaver diff 1 characteristic");
            CHECK(d1.difficulty == Difficulty::ExpertPlus, "BeatSaver diff 1 difficulty ExpertPlus");
            CHECK(std::fabs(d1.nps - 7.75f) < 0.01f, "BeatSaver diff 1 nps");
            CHECK(std::fabs(d1.njs - 20.0f) < 0.01f, "BeatSaver diff 1 njs");
            CHECK(std::fabs(d1.offset - 0.5f) < 0.01f, "BeatSaver diff 1 offset");
            CHECK(d1.notes == 980, "BeatSaver diff 1 notes");
            CHECK(d1.obstacles == 32, "BeatSaver diff 1 obstacles");
            CHECK(d1.bombs == 19, "BeatSaver diff 1 bombs");
        }

        std::string folder = RestClient::buildBeatSaverFolderName(res.value);
        CHECK(folder.find('/') == std::string::npos && folder.find(':') == std::string::npos &&
                  folder.find('*') == std::string::npos,
              "BeatSaver folder name sanitized");

        auto mismatch = RestClient::parseBeatSaverMapJson(json, "ffffffffffffffffffffffffffffffffffffffff");
        CHECK(!mismatch.ok, "BeatSaver rejects unmatched hash");
    }

    CHECK(RestClient::urlEncode("a b+c/d") == "a%20b%2Bc%2Fd", "urlEncode encodes special chars");
}

void testZipSlipAndArchives() {
    std::cout << "=== Test 3: Zip-Slip protection & ZIP archive streaming ===\n";

    // Default uncompressed limit matches PC SharedMapArchive.MaxUnpackedBytes (150 MB)
    CHECK(ZipExtractOptions{}.maxTotalUncompressedBytes == 150ULL * 1024 * 1024,
          "default maxTotalUncompressedBytes is 150 MB");

    // Path sanitization unit checks
    CHECK(!isSafeZipEntryPath("../evil"), "reject ../evil");
    CHECK(!isSafeZipEntryPath("/etc/passwd"), "reject /etc/passwd");
    CHECK(!isSafeZipEntryPath("a/../../b"), "reject a/../../b");
    CHECK(!isSafeZipEntryPath("..\\evil.dat"), "reject backslash traversal");
    CHECK(!isSafeZipEntryPath("sub\\file.dat"), "reject backslash separator");
    CHECK(!isSafeZipEntryPath("C:/Windows/win.ini"), "reject Windows drive letter");
    CHECK(!isSafeZipEntryPath("C:evil.dat"), "reject Windows drive relative");
    CHECK(!isSafeZipEntryPath("./Info.dat"), "reject dot segment");
    CHECK(!isSafeZipEntryPath("a//b.dat"), "reject double slash");
    CHECK(!isSafeZipEntryPath(""), "reject empty path");
    CHECK(!isSafeZipEntryPath("Info.dat/"), "reject trailing slash");
    CHECK(isSafeZipEntryPath("Info.dat"), "allow normal Info.dat");
    CHECK(isSafeZipEntryPath("StandardExpertPlus.dat", true), "allow flat file in flatOnly");
    CHECK(isSafeZipEntryPath("sub/Standard.dat", false), "allow nested path when not flatOnly");
    CHECK(!isSafeZipEntryPath("sub/Standard.dat", true), "reject nested path when flatOnly");

    auto root = makeTempTestRoot("zip");

    // 1. Create a valid Beat Saber map directory, pack via createMapZip, extract via extractZipToDirectory
    auto mapSrcDir = root / "map_src";
    std::filesystem::create_directories(mapSrcDir);
    {
        std::ofstream f(mapSrcDir / "Info.dat");
        f << R"({"_version":"2.0.0","_songName":"XC Test","_customData":{"_requirements":["Chroma"]}})";
    }
    {
        std::ofstream f(mapSrcDir / "Expert.dat");
        f << R"({"_notes":[{"_time":1.0}]})";
    }
    {
        // Disallowed file should be skipped by createMapZip
        std::ofstream f(mapSrcDir / "evil.dll");
        f << "MZ_NOT_ALLOWED";
    }

    auto createdZip = root / "shared_map.zip";
    auto packRes = createMapZip(mapSrcDir.string(), createdZip.string());
    CHECK(packRes.ok, "createMapZip succeeded");
    CHECK(packRes.filesProcessed == 2, "createMapZip packed only allowed map files (skipped evil.dll)");

    auto extractDir = root / "extracted_good";
    ZipExtractOptions sharedOpts;
    sharedOpts.enforceSharedMapRules = true;
    auto extRes = extractZipToDirectory(createdZip.string(), extractDir.string(), sharedOpts);
    CHECK(extRes.ok, "extractZipToDirectory succeeded with shared map rules");
    CHECK(extRes.filesProcessed == 2, "extracted 2 files");
    CHECK(std::filesystem::exists(extractDir / "Info.dat"), "Info.dat exists");
    CHECK(std::filesystem::exists(extractDir / "Expert.dat"), "Expert.dat exists");
    CHECK(!std::filesystem::exists(extractDir / "evil.dll"), "evil.dll not present");

    // 2. Crafted Zip-Slip archive must be rejected and leave nothing behind
    auto evilZip = root / "zipslip.zip";
    CHECK(writeRawStoredZip(evilZip, {{"../escaped.txt", "pwned"}, {"Info.dat", "{}"}}),
          "wrote crafted Zip-Slip archive");
    auto evilDest = root / "evil_dest";
    auto evilRes = extractZipToDirectory(evilZip.string(), evilDest.string());
    CHECK(!evilRes.ok, "Zip-Slip archive rejected");
    CHECK(!std::filesystem::exists(root / "escaped.txt"), "Zip-Slip did NOT escape destination");
    CHECK(!std::filesystem::exists(evilDest), "failed extraction left no destination directory");

    // 3. Too many entries (>256) rejected
    auto manyZip = root / "too_many.zip";
    std::vector<std::pair<std::string, std::string>> manyEntries;
    manyEntries.reserve(260);
    for (int i = 0; i < 260; ++i) {
        manyEntries.emplace_back("file_" + std::to_string(i) + ".dat", "x");
    }
    CHECK(writeRawStoredZip(manyZip, manyEntries), "wrote 260-entry archive");
    auto manyRes = extractZipToDirectory(manyZip.string(), (root / "many_dest").string());
    CHECK(!manyRes.ok, "archive with >256 entries rejected");

    // 4. Uncompressed size limit exceeded rejected
    auto bigZip = root / "too_big.zip";
    CHECK(writeRawStoredZip(bigZip, {{"Info.dat", std::string(2048, 'A')}}), "wrote 2KB archive");
    ZipExtractOptions tinyLimit;
    tinyLimit.maxTotalUncompressedBytes = 1024;
    auto bigRes = extractZipToDirectory(bigZip.string(), (root / "big_dest").string(), tinyLimit);
    CHECK(!bigRes.ok, "archive exceeding maxTotalUncompressedBytes rejected");

    // 5. Shared map with disallowed requirement (e.g. Vivify) rejected
    auto badReqZip = root / "bad_req.zip";
    CHECK(writeRawStoredZip(badReqZip, {
        {"Info.dat", R"({"_customData":{"_requirements":["Vivify"]}})"}}),
        "wrote Vivify-required archive");
    auto badReqRes = extractZipToDirectory(badReqZip.string(), (root / "bad_req_dest").string(), sharedOpts);
    CHECK(!badReqRes.ok, "shared map requiring disallowed mod Vivify rejected");

    std::filesystem::remove_all(root);
}

bool waitUntil(const std::function<bool()>& pred,
               const std::function<void()>& pump,
               int timeoutMs = 15000) {
    auto deadline = std::chrono::steady_clock::now() + std::chrono::milliseconds(timeoutMs);
    while (std::chrono::steady_clock::now() < deadline) {
        pump();
        if (pred()) {
            return true;
        }
        std::this_thread::sleep_for(std::chrono::milliseconds(15));
    }
    return pred();
}

void testSameBatchBanAndDisconnect() {
    std::cout << "=== Test 3b: Same-batch ErrorPacket(Banned) + Disconnected preserves 'Banned by Host' ===\n";

    class MockStatusHttp final : public IHttpTransport {
    public:
        explicit MockStatusHttp(uint16_t port) : port_(port) {}
        HttpResponse getText(const std::string&, int) noexcept override {
            HttpResponse r;
            r.statusCode = 200;
            r.body = R"({"name":"Test","version":"0.1.0","protocolVersion":)" +
                     std::to_string(ProtocolInfo::kProtocolVersion) +
                     R"(,"udpPort":)" + std::to_string(port_) + R"(,"rooms":1,"players":1})";
            return r;
        }
        HttpResponse postJson(const std::string&, const std::string&, int) noexcept override {
            return {500, "", "unused"};
        }
        HttpResponse downloadToFile(const std::string&, const std::string&, uint64_t,
                                    ProgressCallback, int, const std::atomic<bool>*) noexcept override {
            return {500, "", "unused"};
        }
        HttpResponse uploadFile(const std::string&, const std::string&, const std::string&,
                                int, const std::atomic<bool>*) noexcept override {
            return {500, "", "unused"};
        }

    private:
        uint16_t port_;
    };

    CHECK(enet_initialize() == 0, "enet_initialize for local ban test");

    ENetHost* server = nullptr;
    uint16_t boundPort = 0;
    for (uint16_t p = 27650; p < 27750; ++p) {
        ENetAddress addr{};
        enet_address_set_hostname(&addr, "127.0.0.1");
        addr.port = p;
        server = enet_host_create(&addr, 4, 4, 0, 0, 0);
        if (server) {
            boundPort = p;
            break;
        }
    }
    CHECK(server != nullptr && boundPort != 0, "local loopback ENet server bound");
    if (!server) {
        enet_deinitialize();
        return;
    }

    std::atomic<bool> stopServer{false};
    std::atomic<bool> triggerBan{false};
    std::atomic<bool> banDisconnectDone{false};

    std::thread serverThread([&]() {
        PacketSerializer ser;
        ENetPeer* clientPeer = nullptr;
        bool banSent = false;
        auto sendPkt = [&](ENetPeer* peer, const auto& pkt) {
            auto enc = ser.Encode(pkt);
            if (!enc) return;
            ENetPacket* ep = enet_packet_create(enc.value.data(), enc.value.size(), ENET_PACKET_FLAG_RELIABLE);
            if (ep) {
                enet_peer_send(peer, static_cast<uint8_t>(std::decay_t<decltype(pkt)>::kChannel), ep);
            }
        };

        while (!stopServer.load(std::memory_order_acquire)) {
            if (triggerBan.load(std::memory_order_acquire) && clientPeer && !banSent) {
                banSent = true;
                ErrorPacket err;
                err.code = ErrorCode::Banned;
                err.message = "Banned by host";
                err.isFatal = true;
                sendPkt(clientPeer, err);
                // Disconnect immediately with data=0 so client ENet worker queues
                // PacketReceived(ErrorPacket(Banned)) followed by Disconnected(data=0) in one batch!
                enet_peer_disconnect_later(clientPeer, 0);
                enet_host_flush(server);
            }

            ENetEvent ev{};
            while (enet_host_service(server, &ev, 5) > 0) {
                if (ev.type == ENET_EVENT_TYPE_CONNECT) {
                    clientPeer = ev.peer;
                } else if (ev.type == ENET_EVENT_TYPE_RECEIVE && ev.packet) {
                    auto dec = ser.Decode(std::span<const uint8_t>(ev.packet->data, ev.packet->dataLength));
                    enet_packet_destroy(ev.packet);
                    if (dec) {
                        if (std::get_if<HelloPacket>(&dec.value)) {
                            WelcomePacket w;
                            w.playerId = 2;
                            w.serverVersion = "0.1.0";
                            w.serverTimeMs = 1000;
                            sendPkt(ev.peer, w);
                        } else if (std::get_if<JoinRoomPacket>(&dec.value)) {
                            RoomStatePacket rs;
                            rs.roomCode = "ABCD";
                            rs.hostPlayerId = 1;
                            rs.phase = RoomPhase::Lobby;
                            RoomPlayer hostP;
                            hostP.info.playerId = 1;
                            hostP.info.name = "Host";
                            RoomPlayer guestP;
                            guestP.info.playerId = 2;
                            guestP.info.name = "Guest";
                            rs.players = {hostP, guestP};
                            sendPkt(ev.peer, rs);
                        }
                    }
                } else if (ev.type == ENET_EVENT_TYPE_DISCONNECT ||
                           ev.type == ENET_EVENT_TYPE_DISCONNECT_TIMEOUT) {
                    if (banSent) {
                        banDisconnectDone.store(true, std::memory_order_release);
                    }
                    clientPeer = nullptr;
                }
            }
        }
    });

    {
        MultiplayerConfig cfg;
        cfg.serverUrl = "http://127.0.0.1:80";
        auto http = std::make_shared<MockStatusHttp>(boundPort);
        MultiplayerSession session(cfg, http, nullptr);

        PlayerIdentity id;
        id.userId = "ban-test-guest";
        id.userName = "Guest";
        id.platform = Platform::Oculus;
        id.modVersion = "0.1.0";
        session.setIdentity(id);

        CHECK(session.joinRoom("ABCD"), "ban test joinRoom started");
        bool joined = waitUntil([&]() { return session.snapshot().inRoom; },
                                [&]() { session.tick(); }, 5000);
        CHECK(joined, "ban test guest entered loopback room");

        if (joined) {
            // Stop ticking while server sends ErrorPacket(Banned) + Disconnected(data=0)
            // so BOTH land in EnetClient::inQueue_ before a single session.tick() drains them!
            triggerBan.store(true, std::memory_order_release);
            auto deadline = std::chrono::steady_clock::now() + std::chrono::seconds(3);
            while (!banDisconnectDone.load(std::memory_order_acquire) &&
                   std::chrono::steady_clock::now() < deadline) {
                std::this_thread::sleep_for(std::chrono::milliseconds(5));
            }
            // Give client ENet worker thread time to push both PacketReceived and Disconnected into inQueue_.
            std::this_thread::sleep_for(std::chrono::milliseconds(60));

            session.tick();
            RoomSnapshot after = session.snapshot();
            CHECK(after.connectionState == ConnectionState::Disconnected,
                  "same-batch ban transitions to Disconnected");
            CHECK(!after.inRoom, "same-batch ban leaves room");
            CHECK(after.lastDisconnectTitle == "Banned by Host",
                  "same-batch ErrorPacket(Banned) + Disconnected preserves 'Banned by Host'");
            CHECK(after.lastError == "You were banned from this lobby by the host.",
                  "same-batch ErrorPacket(Banned) + Disconnected preserves human ban message");
        }
    }

    stopServer.store(true, std::memory_order_release);
    if (serverThread.joinable()) serverThread.join();
    enet_host_destroy(server);
    enet_deinitialize();
}

void testFatalErrorCodesAndRestFailures() {
    std::cout << "=== Test 3c: All 6 fatal ErrorCodes + REST Connection Failed notices ===\n";

    class FailingHttp final : public IHttpTransport {
    public:
        HttpResponse getText(const std::string&, int) noexcept override {
            return {0, "", "Could not resolve host"};
        }
        HttpResponse postJson(const std::string&, const std::string&, int) noexcept override {
            return {503, "Service Unavailable", "HTTP 503"};
        }
        HttpResponse downloadToFile(const std::string&, const std::string&, uint64_t,
                                    ProgressCallback, int, const std::atomic<bool>*) noexcept override {
            return {500, "", "unused"};
        }
        HttpResponse uploadFile(const std::string&, const std::string&, const std::string&,
                                int, const std::atomic<bool>*) noexcept override {
            return {500, "", "unused"};
        }
    };

    // 1. REST failure populates lastDisconnectTitle="Connection Failed" and lastError
    {
        MultiplayerConfig cfg;
        cfg.serverUrl = "https://unreachable.invalid";
        MultiplayerSession s(cfg, std::make_shared<FailingHttp>(), nullptr);
        CHECK(s.createRoom(), "createRoom with failing HTTP starts async work");
        bool done = waitUntil(
            [&]() { return s.snapshot().connectionState == ConnectionState::Disconnected && !s.snapshot().lastError.empty(); },
            [&]() { s.tick(); }, 3000);
        CHECK(done, "REST createRoom failure transitions to Disconnected");
        CHECK(s.snapshot().lastDisconnectTitle == "Connection Failed",
              "REST createRoom failure sets lastDisconnectTitle='Connection Failed'");
        CHECK(s.snapshot().lastError.find("Could not create room") != std::string::npos,
              "REST createRoom failure sets clear lastError");

        CHECK(s.joinRoom("ABCD"), "joinRoom with failing HTTP starts async work");
        done = waitUntil(
            [&]() { return s.snapshot().connectionState == ConnectionState::Disconnected && !s.snapshot().lastError.empty(); },
            [&]() { s.tick(); }, 3000);
        CHECK(done && s.snapshot().lastDisconnectTitle == "Connection Failed",
              "REST joinRoom failure sets lastDisconnectTitle='Connection Failed'");

        CHECK(s.quickPlay(DifficultyMask::All), "quickPlay with failing HTTP starts async work");
        done = waitUntil(
            [&]() { return s.snapshot().connectionState == ConnectionState::Disconnected && !s.snapshot().lastError.empty(); },
            [&]() { s.tick(); }, 3000);
        CHECK(done && s.snapshot().lastDisconnectTitle == "Connection Failed",
              "REST quickPlay failure sets lastDisconnectTitle='Connection Failed'");
    }

    // 2. All 6 fatal ErrorCodes over loopback ENet
    struct FatalCase {
        ErrorCode code;
        const char* rawMsg;
        const char* expectedTitle;
        const char* expectedMsg;
    };
    const FatalCase cases[] = {
        {ErrorCode::RoomFull, "", "Room Full", "This room is full."},
        {ErrorCode::Replaced, "", "Disconnected", "Another connection signed in with your account."},
        {ErrorCode::RoomNotFound, "", "Room Not Found", "The room no longer exists."},
        {ErrorCode::Banned, "Banned", "Banned by Host", "You were banned from this lobby by the host."},
        {ErrorCode::Kicked, "Kicked", "Kicked by Host", "You were kicked from the lobby by the host."},
        {ErrorCode::Timeout, "", "Connection Timed Out", "Lost connection to the server (20s health check timeout)."},
    };

    class MockStatusHttp2 final : public IHttpTransport {
    public:
        explicit MockStatusHttp2(uint16_t port) : port_(port) {}
        HttpResponse getText(const std::string&, int) noexcept override {
            HttpResponse r;
            r.statusCode = 200;
            r.body = R"({"name":"Test","version":"0.1.0","protocolVersion":)" +
                     std::to_string(ProtocolInfo::kProtocolVersion) +
                     R"(,"udpPort":)" + std::to_string(port_) + R"(,"rooms":1,"players":1})";
            return r;
        }
        HttpResponse postJson(const std::string&, const std::string&, int) noexcept override { return {500, "", ""}; }
        HttpResponse downloadToFile(const std::string&, const std::string&, uint64_t, ProgressCallback, int,
                                    const std::atomic<bool>*) noexcept override { return {500, "", ""}; }
        HttpResponse uploadFile(const std::string&, const std::string&, const std::string&, int,
                                const std::atomic<bool>*) noexcept override { return {500, "", ""}; }
    private:
        uint16_t port_;
    };

    CHECK(enet_initialize() == 0, "enet_initialize for fatal ErrorCode test");
    for (const auto& tc : cases) {
        ENetHost* server = nullptr;
        uint16_t boundPort = 0;
        for (uint16_t p = 27800; p < 27900; ++p) {
            ENetAddress addr{};
            enet_address_set_hostname(&addr, "127.0.0.1");
            addr.port = p;
            server = enet_host_create(&addr, 4, 4, 0, 0, 0);
            if (server) {
                boundPort = p;
                break;
            }
        }
        CHECK(server != nullptr && boundPort != 0, "loopback server bound for fatal ErrorCode");
        if (!server) continue;

        std::atomic<bool> stop{false};
        std::thread srv([&]() {
            PacketSerializer ser;
            auto sendPkt = [&](ENetPeer* peer, const auto& pkt) {
                auto enc = ser.Encode(pkt);
                if (!enc) return;
                ENetPacket* ep = enet_packet_create(enc.value.data(), enc.value.size(), ENET_PACKET_FLAG_RELIABLE);
                if (ep) enet_peer_send(peer, static_cast<uint8_t>(std::decay_t<decltype(pkt)>::kChannel), ep);
            };
            while (!stop.load(std::memory_order_acquire)) {
                ENetEvent ev{};
                while (enet_host_service(server, &ev, 5) > 0) {
                    if (ev.type == ENET_EVENT_TYPE_RECEIVE && ev.packet) {
                        auto dec = ser.Decode(std::span<const uint8_t>(ev.packet->data, ev.packet->dataLength));
                        enet_packet_destroy(ev.packet);
                        if (dec) {
                            if (std::get_if<HelloPacket>(&dec.value)) {
                                WelcomePacket w;
                                w.playerId = 2;
                                w.serverVersion = "0.1.0";
                                w.serverTimeMs = 1000;
                                sendPkt(ev.peer, w);
                            } else if (std::get_if<JoinRoomPacket>(&dec.value)) {
                                ErrorPacket err;
                                err.code = tc.code;
                                err.message = tc.rawMsg;
                                err.isFatal = false;  // Verify terminal even if server leaves isFatal=false
                                sendPkt(ev.peer, err);
                                enet_host_flush(server);
                            }
                        }
                    }
                }
            }
        });

        {
            MultiplayerConfig cfg;
            cfg.serverUrl = "http://127.0.0.1:80";
            MultiplayerSession session(cfg, std::make_shared<MockStatusHttp2>(boundPort), nullptr);
            PlayerIdentity id;
            id.userId = "fatal-test";
            id.userName = "Guest";
            id.platform = Platform::Oculus;
            session.setIdentity(id);

            CHECK(session.joinRoom("FULL"), "joinRoom started for fatal ErrorCode case");
            bool disconnected = waitUntil(
                [&]() {
                    auto snap = session.snapshot();
                    return snap.connectionState == ConnectionState::Disconnected && !snap.lastDisconnectTitle.empty();
                },
                [&]() { session.tick(); }, 5000);
            RoomSnapshot snap = session.snapshot();
            CHECK(disconnected, std::string("fatal code disconnects cleanly: ") + tc.expectedTitle);
            CHECK(!snap.inRoom, std::string("fatal code clears inRoom: ") + tc.expectedTitle);
            CHECK(snap.lastDisconnectTitle == tc.expectedTitle,
                  std::string("fatal code title matches: ") + tc.expectedTitle);
            CHECK(snap.lastError == tc.expectedMsg,
                  std::string("fatal code message matches: ") + tc.expectedMsg);
        }

        stop.store(true, std::memory_order_release);
        if (srv.joinable()) srv.join();
        enet_host_destroy(server);
    }
    enet_deinitialize();
}

void testLiveE2EAgainstProductionServer() {
    std::cout << "=== Test 4: LIVE E2E against https://xcbsmp.xcrafttm.dev ===\n";

    auto transport = createDefaultHttpTransport();
    CHECK(transport != nullptr, "default Linux curl HTTP transport created");
    if (!transport) return;

    MultiplayerConfig cfg;
    cfg.serverUrl = xc::core::kDefaultServerUrl;  // https://xcbsmp.xcrafttm.dev

    xc::core::RoomContext hostRoomCtx;
    xc::core::RoomContext guestRoomCtx;

    MultiplayerSession host(cfg, transport, &hostRoomCtx);
    MultiplayerSession guest(cfg, transport, &guestRoomCtx);

    const std::string suffix = std::to_string(
        std::chrono::steady_clock::now().time_since_epoch().count() % 1000000);

    PlayerIdentity hostId;
    hostId.userId = "quest-e2e-host-" + suffix;
    hostId.userName = "QuestHost";
    hostId.platform = Platform::Oculus;
    hostId.modVersion = "0.1.0";
    hostId.installedModIds = {"XC.Core", "XC.Multiplayer"};
    host.setIdentity(hostId);

    PlayerIdentity guestId;
    guestId.userId = "quest-e2e-guest-" + suffix;
    guestId.userName = "QuestGuest";
    guestId.platform = Platform::Oculus;
    guestId.modVersion = "0.1.0";
    guestId.installedModIds = {"XC.Core", "XC.Multiplayer"};
    guest.setIdentity(guestId);

    bool hostGotLoadLevel = false;
    bool guestGotLoadLevel = false;
    bool hostGotLevelStart = false;
    bool guestGotLevelStart = false;
    int64_t hostLocalStartMs = 0;
    int64_t guestLocalStartMs = 0;
    bool hostGotGuestScore = false;
    bool guestGotHostScore = false;
    bool hostGotGuestPose = false;
    bool guestGotHostPose = false;
    bool hostGotGuestNotes = false;
    bool hostGotResults = false;
    bool guestGotResults = false;
    ResultsPacket hostResults;
    ResultsPacket guestResults;

    SessionCallbacks hostCb;
    hostCb.onLoadLevel = [&](const LoadLevelPacket& pkt) {
        hostGotLoadLevel = true;
        std::cout << "  [Host] LoadLevel: " << pkt.selection.songName
                  << " (" << pkt.participantIds.size() << " participants)\n";
    };
    hostCb.onLevelStart = [&](const LevelStartPacket& pkt, int64_t localStartMs) {
        hostGotLevelStart = true;
        hostLocalStartMs = localStartMs;
        std::cout << "  [Host] LevelStart: serverMs=" << pkt.startTimeServerMs
                  << " localStartMs=" << localStartMs << "\n";
    };
    hostCb.onPlayerScore = [&](const PlayerScorePacket& pkt) {
        if (pkt.score.score == 42000) hostGotGuestScore = true;
    };
    hostCb.onPlayerPose = [&](const PlayerPosePacket& pkt) {
        if (std::fabs(pkt.pose.head[1] - 1.65f) < 0.01f) hostGotGuestPose = true;
    };
    hostCb.onPlayerNoteEvents = [&](const PlayerNoteEventsPacket& pkt) {
        if (!pkt.events.empty() && pkt.events[0].result == NoteResult::GoodCut) {
            hostGotGuestNotes = true;
        }
    };
    hostCb.onResults = [&](const ResultsPacket& pkt) {
        hostGotResults = true;
        hostResults = pkt;
    };
    hostCb.onError = [](const std::string& err) {
        std::cerr << "  [Host Error] " << err << "\n";
    };
    host.setCallbacks(std::move(hostCb));

    SessionCallbacks guestCb;
    guestCb.onLoadLevel = [&](const LoadLevelPacket& pkt) {
        guestGotLoadLevel = true;
        std::cout << "  [Guest] LoadLevel: " << pkt.selection.songName
                  << " (" << pkt.participantIds.size() << " participants)\n";
    };
    guestCb.onLevelStart = [&](const LevelStartPacket& pkt, int64_t localStartMs) {
        guestGotLevelStart = true;
        guestLocalStartMs = localStartMs;
        std::cout << "  [Guest] LevelStart: serverMs=" << pkt.startTimeServerMs
                  << " localStartMs=" << localStartMs << "\n";
    };
    guestCb.onPlayerScore = [&](const PlayerScorePacket& pkt) {
        if (pkt.score.score == 55000) guestGotHostScore = true;
    };
    guestCb.onPlayerPose = [&](const PlayerPosePacket& pkt) {
        if (std::fabs(pkt.pose.head[1] - 1.75f) < 0.01f) guestGotHostPose = true;
    };
    guestCb.onResults = [&](const ResultsPacket& pkt) {
        guestGotResults = true;
        guestResults = pkt;
    };
    guestCb.onError = [](const std::string& err) {
        std::cerr << "  [Guest Error] " << err << "\n";
    };
    guest.setCallbacks(std::move(guestCb));

    auto pumpBoth = [&]() {
        host.tick();
        guest.tick();
    };

    // 1. Host creates room via POST /rooms & joins over ENet UDP 7650
    CHECK(host.createRoom(), "host.createRoom() started");
    bool hostJoined = waitUntil([&]() { return host.snapshot().inRoom; }, pumpBoth, 15000);
    CHECK(hostJoined, "host entered room over live ENet UDP 7650");
    if (!hostJoined) {
        std::cerr << "Host failed to join room: " << host.snapshot().lastError << "\n";
        return;
    }

    RoomSnapshot hostSnap = host.snapshot();
    std::cout << "  [Host] Room " << hostSnap.roomCode
              << " playerId=" << hostSnap.localPlayerId
              << " isHost=" << hostSnap.isHost()
              << " voiceTokenLen=" << hostSnap.voiceToken.size() << "\n";
    CHECK(!hostSnap.roomCode.empty(), "host got non-empty roomCode");
    CHECK(hostSnap.isHost(), "host is room host");
    CHECK(!hostSnap.voiceToken.empty(), "host received voiceToken in RoomState v5+");

    // Verify RoomContext synced automatically!
    xc::core::RoomContextState ctxSnap = hostRoomCtx.snapshot();
    CHECK(ctxSnap.inRoom, "RoomContext.inRoom == true");
    CHECK(ctxSnap.roomCode == hostSnap.roomCode, "RoomContext.roomCode matches room");
    CHECK(ctxSnap.voiceToken == hostSnap.voiceToken && !ctxSnap.voiceToken.empty(),
          "RoomContext.voiceToken matches room voiceToken");

    // 2. Guest joins the same room
    CHECK(guest.joinRoom(hostSnap.roomCode), "guest.joinRoom() started");
    bool guestJoined = waitUntil(
        [&]() {
            return guest.snapshot().inRoom &&
                   host.snapshot().players.size() == 2 &&
                   guest.snapshot().players.size() == 2;
        },
        pumpBoth, 15000);
    CHECK(guestJoined, "guest joined same room & both see 2 players");
    if (!guestJoined) {
        host.leaveRoom();
        return;
    }

    CHECK(guestRoomCtx.snapshot().voiceToken == hostSnap.voiceToken,
          "guest RoomContext has matching voiceToken");

    // Wait for clock sync (at least 5 ping/pong samples at 100ms intervals -> ~600ms)
    bool synced = waitUntil(
        [&]() { return host.snapshot().clockSynced && guest.snapshot().clockSynced; },
        pumpBoth, 5000);
    CHECK(synced, "both sessions achieved NTP clock sync");
    std::cout << "  [Sync] host rtt=" << host.snapshot().rttMs
              << "ms offset=" << host.snapshot().clockOffsetMs
              << "ms | guest rtt=" << guest.snapshot().rttMs << "ms\n";

    // 3. Host updates countdownSec = 0 for fast round transition & selects a level
    RoomSettings fastSettings = host.snapshot().settings;
    fastSettings.countdownSec = 0;
    CHECK(host.updateSettings(fastSettings), "host sent updateSettings(countdownSec=0)");

    LevelSelection sel;
    sel.level.levelId = "Escape";
    sel.level.characteristic = "Standard";
    sel.level.difficulty = Difficulty::Expert;
    sel.songName = "Escape";
    sel.songAuthor = "Jaroslav Beck";
    sel.mapper = "Beat Games";
    CHECK(host.selectLevel(sel), "host selected level");

    bool bothSelected = waitUntil(
        [&]() {
            auto hs = host.snapshot();
            auto gs = guest.snapshot();
            return hs.selection.has_value() && hs.selection->level.levelId == "Escape" &&
                   gs.selection.has_value() && gs.selection->level.levelId == "Escape" &&
                   hs.settings.countdownSec == 0;
        },
        pumpBoth, 5000);
    CHECK(bothSelected, "both host and guest received SelectLevel + RoomSettings");

    // 4. Both report MapAvailability::Ready and toggle Ready
    CHECK(host.setMapAvailability(MapAvailability::Ready), "host map ready");
    CHECK(guest.setMapAvailability(MapAvailability::Ready), "guest map ready");
    CHECK(host.setReady(true), "host setReady(true)");
    CHECK(guest.setReady(true), "guest setReady(true)");

    bool bothReady = waitUntil(
        [&]() {
            auto hs = host.snapshot();
            if (hs.players.size() != 2) return false;
            return hs.players[0].isReady && hs.players[1].isReady;
        },
        pumpBoth, 5000);
    CHECK(bothReady, "both players marked Ready in RoomSnapshot");

    // 5. Start round -> LoadLevel -> LevelLoaded -> LevelStart
    CHECK(host.startRound(false), "host sent StartRequest(force=false)");
    bool bothLoading = waitUntil([&]() { return hostGotLoadLevel && guestGotLoadLevel; }, pumpBoth, 10000);
    CHECK(bothLoading, "both players received LoadLevel");

    CHECK(host.sendLevelLoaded(true), "host sent LevelLoaded(true)");
    CHECK(guest.sendLevelLoaded(true), "guest sent LevelLoaded(true)");

    bool bothStarted = waitUntil(
        [&]() {
            return hostGotLevelStart && guestGotLevelStart &&
                   host.snapshot().phase == RoomPhase::Playing &&
                   guest.snapshot().phase == RoomPhase::Playing;
        },
        pumpBoth, 10000);
    CHECK(bothStarted, "both players received LevelStart and entered Playing phase");
    CHECK(hostLocalStartMs > 0 && guestLocalStartMs > 0, "localStartMonoMs computed from ClockSync");

    // 6. Exchange ScoreUpdate, PoseUpdate, NoteEvents
    ScoreSnapshot hostScore{55000, 9525, 120, 1, 15000, 88};
    ScoreSnapshot guestScore{42000, 9100, 85, 3, 15000, 72};

    PlayerPose hostPose;
    hostPose.head = {0.0f, 1.75f, 0.0f, 0.0f, 0.0f, 0.0f, 1.0f};
    PlayerPose guestPose;
    guestPose.head = {0.0f, 1.65f, 0.0f, 0.0f, 0.0f, 0.0f, 1.0f};

    NoteEvent noteEv;
    noteEv.noteTimeSec = 12.5f;
    noteEv.lineIndex = 1;
    noteEv.lineLayer = 0;
    noteEv.color = 0;
    noteEv.result = NoteResult::GoodCut;
    noteEv.score = 115;

    // Sequenced UDP packets can be retried a couple times while waiting just in case of UDP jitter.
    int sendTicks = 0;
    bool exchanged = waitUntil(
        [&]() {
            return hostGotGuestScore && guestGotHostScore &&
                   hostGotGuestPose && guestGotHostPose &&
                   hostGotGuestNotes;
        },
        [&]() {
            if (sendTicks % 10 == 0) {
                host.sendScore(hostScore);
                guest.sendScore(guestScore);
                host.sendPose(hostPose);
                guest.sendPose(guestPose);
                if (!hostGotGuestNotes) {
                    guest.sendNoteEvents({noteEv});
                }
            }
            ++sendTicks;
            pumpBoth();
        },
        5000);
    CHECK(exchanged, "exchanged ScoreUpdate, PoseUpdate, and NoteEvents between both clients");

    // 7. Send LevelFinished -> receive Results -> back to Lobby
    PlayerResult hostRes;
    hostRes.endReason = LevelEndReason::Cleared;
    hostRes.score = 123456;
    hostRes.accuracyBasisPoints = 9650;
    hostRes.misses = 1;
    hostRes.maxCombo = 250;

    PlayerResult guestRes;
    guestRes.endReason = LevelEndReason::Cleared;
    guestRes.score = 98765;
    guestRes.accuracyBasisPoints = 9200;
    guestRes.misses = 4;
    guestRes.maxCombo = 180;

    CHECK(host.sendLevelFinished(hostRes), "host sent LevelFinished");
    CHECK(!host.sendLevelFinished(hostRes), "duplicate sendLevelFinished suppressed");
    CHECK(guest.sendLevelFinished(guestRes), "guest sent LevelFinished");

    bool bothGotResults = waitUntil(
        [&]() {
            return hostGotResults && guestGotResults &&
                   host.snapshot().phase == RoomPhase::Lobby &&
                   guest.snapshot().phase == RoomPhase::Lobby;
        },
        pumpBoth, 10000);
    CHECK(bothGotResults, "both players received Results and returned to Lobby");
    CHECK(hostResults.results.size() == 2, "host Results has 2 player entries");
    CHECK(guestResults.results.size() == 2, "guest Results has 2 player entries");
    if (hostResults.results.size() == 2) {
        CHECK(hostResults.results[0].score == 123456, "1st place sorted by score descending");
        CHECK(hostResults.results[1].score == 98765, "2nd place score matches");
    }

    // 7b. Regression check: repeated setMapAvailability(Ready) is idempotent & never triggers RateLimited
    for (int i = 0; i < 200; ++i) {
        host.setMapAvailability(MapAvailability::Ready);
    }
    for (int i = 0; i < 25; ++i) {
        pumpBoth();
        std::this_thread::sleep_for(std::chrono::milliseconds(10));
    }
    CHECK(host.snapshot().lastError.find("RateLimited") == std::string::npos,
          "repeated setMapAvailability(Ready) does not trigger RateLimited");

    // 8. Cleanly leave and verify RoomContext cleared
    guest.leaveRoom();
    host.leaveRoom();
    CHECK(!host.snapshot().inRoom && host.snapshot().connectionState == ConnectionState::Disconnected,
          "host disconnected cleanly");
    CHECK(!guest.snapshot().inRoom && guest.snapshot().connectionState == ConnectionState::Disconnected,
          "guest disconnected cleanly");
    CHECK(!hostRoomCtx.snapshot().inRoom && hostRoomCtx.snapshot().roomCode.empty() &&
              hostRoomCtx.snapshot().voiceToken.empty(),
          "host RoomContext cleared on leaveRoom");
    CHECK(!guestRoomCtx.snapshot().inRoom && guestRoomCtx.snapshot().roomCode.empty() &&
              guestRoomCtx.snapshot().voiceToken.empty(),
          "guest RoomContext cleared on leaveRoom");
}

}  // namespace

int main(int argc, char** argv) {
    testSelectionAndRoster();
    testMultiplayerConfig();
    testLiveRankingText();
    testRestJsonParsers();
    testZipSlipAndArchives();
    testSameBatchBanAndDisconnect();
    testFatalErrorCodesAndRestFailures();
    if (argc == 2 && std::string(argv[1]) == "--live") testLiveE2EAgainstProductionServer();

    std::cout << "\n========================================\n"
              << "xc-multiplayer tests: " << gPassed << " passed, " << gFailed << " failed.\n"
              << "========================================\n";
    return gFailed == 0 ? 0 : 1;
}
