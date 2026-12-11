#pragma once

#include <cstddef>
#include <cstdint>
#include <string_view>

namespace xc::protocol {

struct ProtocolInfo {
    static constexpr uint16_t kProtocolVersion = 1;
    static constexpr std::string_view kConnectionKey = "XC-Protocol";
    static constexpr uint32_t kEnetConnectionMagic = 0x58435031u;  // "XCP1"
    static constexpr int kChannelCount = 4;
    static constexpr size_t kMaxPacketSizeBytes = 32768;
    static constexpr size_t kMaxModIdLength = 48;
    static constexpr size_t kMaxForbiddenMods = 32;
    static constexpr size_t kFrameHeaderSizeBytes = 3;
    static constexpr size_t kMaxPlayersPerRoom = 10;
    static constexpr size_t kMaxPlayerNameLength = 32;
    static constexpr size_t kMaxUserIdLength = 64;
    static constexpr size_t kRoomCodeLength = 5;
    static constexpr std::string_view kRoomCodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    static constexpr int kDefaultUdpPort = 7650;
    static constexpr int kDefaultHttpPort = 5180;
};

}  // namespace xc::protocol
