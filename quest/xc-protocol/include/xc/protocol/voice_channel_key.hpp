#pragma once

#include <array>
#include <cstddef>
#include <cstdint>
#include <span>
#include <string>
#include <string_view>

#include "xc/protocol/result.hpp"

namespace xc::protocol {

class VoiceChannelKey {
public:
    static constexpr size_t kKeyLengthBytes = 32;
    static constexpr size_t kMinCodeLength = 4;
    static constexpr size_t kMaxCodeLength = 32;

    using KeyBytes = std::array<uint8_t, kKeyLengthBytes>;

    [[nodiscard]] static Result<KeyBytes> FromLobbyCode(std::string_view code);
    [[nodiscard]] static Result<KeyBytes> FromRoomToken(std::string_view token);
    [[nodiscard]] static bool IsValid(std::span<const uint8_t> key) noexcept {
        return key.size() == kKeyLengthBytes;
    }
    [[nodiscard]] static Result<std::string> ToHex(std::span<const uint8_t> key);

    // Self-contained FIPS 180-4 SHA-256 helper.
    [[nodiscard]] static KeyBytes Sha256(std::span<const uint8_t> data) noexcept;
};

}  // namespace xc::protocol
