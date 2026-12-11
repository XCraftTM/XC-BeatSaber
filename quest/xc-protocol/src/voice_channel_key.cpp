#include "xc/protocol/voice_channel_key.hpp"

#include <cstring>

#include "xc/protocol/reader.hpp"

namespace xc::protocol {

namespace {

constexpr std::string_view kLobbyCodeDomain = "xc-voice-v1:";
constexpr std::string_view kRoomTokenDomain = "xc-voice-room-v1:";

constexpr std::array<uint32_t, 64> kSha256K = {
    0x428a2f98u, 0x71374491u, 0xb5c0fbcfu, 0xe9b5dba5u, 0x3956c25bu, 0x59f111f1u, 0x923f82a4u, 0xab1c5ed5u,
    0xd807aa98u, 0x12835b01u, 0x243185beu, 0x550c7dc3u, 0x72be5d74u, 0x80deb1feu, 0x9bdc06a7u, 0xc19bf174u,
    0xe49b69c1u, 0xefbe4786u, 0x0fc19dc6u, 0x240ca1ccu, 0x2de92c6fu, 0x4a7484aau, 0x5cb0a9dcu, 0x76f988dau,
    0x983e5152u, 0xa831c66du, 0xb00327c8u, 0xbf597fc7u, 0xc6e00bf3u, 0xd5a79147u, 0x06ca6351u, 0x14292967u,
    0x27b70a85u, 0x2e1b2138u, 0x4d2c6dfcu, 0x53380d13u, 0x650a7354u, 0x766a0abbu, 0x81c2c92eu, 0x92722c85u,
    0xa2bfe8a1u, 0xa81a664bu, 0xc24b8b70u, 0xc76c51a3u, 0xd192e819u, 0xd6990624u, 0xf40e3585u, 0x106aa070u,
    0x19a4c116u, 0x1e376c08u, 0x2748774cu, 0x34b0bcb5u, 0x391c0cb3u, 0x4ed8aa4au, 0x5b9cca4fu, 0x682e6ff3u,
    0x748f82eeu, 0x78a5636fu, 0x84c87814u, 0x8cc70208u, 0x90befffau, 0xa4506cebu, 0xbef9a3f7u, 0xc67178f2u,
};

constexpr uint32_t RotR(uint32_t x, unsigned n) noexcept {
    return (x >> n) | (x << (32u - n));
}

void ProcessSha256Block(const uint8_t block[64], uint32_t state[8]) noexcept {
    uint32_t w[64];
    for (size_t i = 0; i < 16; ++i) {
        w[i] = (static_cast<uint32_t>(block[i * 4 + 0]) << 24u) |
               (static_cast<uint32_t>(block[i * 4 + 1]) << 16u) |
               (static_cast<uint32_t>(block[i * 4 + 2]) << 8u) |
               (static_cast<uint32_t>(block[i * 4 + 3]));
    }
    for (size_t i = 16; i < 64; ++i) {
        const uint32_t s0 = RotR(w[i - 15], 7) ^ RotR(w[i - 15], 18) ^ (w[i - 15] >> 3u);
        const uint32_t s1 = RotR(w[i - 2], 17) ^ RotR(w[i - 2], 19) ^ (w[i - 2] >> 10u);
        w[i] = w[i - 16] + s0 + w[i - 7] + s1;
    }

    uint32_t a = state[0];
    uint32_t b = state[1];
    uint32_t c = state[2];
    uint32_t d = state[3];
    uint32_t e = state[4];
    uint32_t f = state[5];
    uint32_t g = state[6];
    uint32_t h = state[7];

    for (size_t i = 0; i < 64; ++i) {
        const uint32_t s1 = RotR(e, 6) ^ RotR(e, 11) ^ RotR(e, 25);
        const uint32_t ch = (e & f) ^ ((~e) & g);
        const uint32_t temp1 = h + s1 + ch + kSha256K[i] + w[i];
        const uint32_t s0 = RotR(a, 2) ^ RotR(a, 13) ^ RotR(a, 22);
        const uint32_t maj = (a & b) ^ (a & c) ^ (b & c);
        const uint32_t temp2 = s0 + maj;

        h = g;
        g = f;
        f = e;
        e = d + temp1;
        d = c;
        c = b;
        b = a;
        a = temp1 + temp2;
    }

    state[0] += a;
    state[1] += b;
    state[2] += c;
    state[3] += d;
    state[4] += e;
    state[5] += f;
    state[6] += g;
    state[7] += h;
}

bool IsAsciiWhitespace(char c) noexcept {
    return c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\v' || c == '\f';
}

std::string_view TrimAscii(std::string_view text) noexcept {
    while (!text.empty() && IsAsciiWhitespace(text.front())) {
        text.remove_prefix(1);
    }
    while (!text.empty() && IsAsciiWhitespace(text.back())) {
        text.remove_suffix(1);
    }
    return text;
}

VoiceChannelKey::KeyBytes HashString(std::string_view text) noexcept {
    return VoiceChannelKey::Sha256(
        std::span<const uint8_t>(reinterpret_cast<const uint8_t*>(text.data()), text.size()));
}

}  // namespace

VoiceChannelKey::KeyBytes VoiceChannelKey::Sha256(std::span<const uint8_t> data) noexcept {
    uint32_t state[8] = {
        0x6a09e667u, 0xbb67ae85u, 0x3c6ef372u, 0xa54ff53au,
        0x510e527fu, 0x9b05688cu, 0x1f83d9abu, 0x5be0cd19u,
    };

    size_t offset = 0;
    while (data.size() - offset >= 64) {
        ProcessSha256Block(data.data() + offset, state);
        offset += 64;
    }

    uint8_t tail[64];
    std::memset(tail, 0, sizeof(tail));
    const size_t rem = data.size() - offset;
    if (rem > 0) {
        std::memcpy(tail, data.data() + offset, rem);
    }
    tail[rem] = 0x80u;

    if (rem >= 56) {
        ProcessSha256Block(tail, state);
        std::memset(tail, 0, sizeof(tail));
    }

    const uint64_t bitLen = static_cast<uint64_t>(data.size()) * 8u;
    for (size_t i = 0; i < 8; ++i) {
        tail[56 + i] = static_cast<uint8_t>((bitLen >> (56u - i * 8u)) & 0xFFu);
    }
    ProcessSha256Block(tail, state);

    KeyBytes digest{};
    for (size_t i = 0; i < 8; ++i) {
        digest[i * 4 + 0] = static_cast<uint8_t>((state[i] >> 24u) & 0xFFu);
        digest[i * 4 + 1] = static_cast<uint8_t>((state[i] >> 16u) & 0xFFu);
        digest[i * 4 + 2] = static_cast<uint8_t>((state[i] >> 8u) & 0xFFu);
        digest[i * 4 + 3] = static_cast<uint8_t>(state[i] & 0xFFu);
    }
    return digest;
}

Result<VoiceChannelKey::KeyBytes> VoiceChannelKey::FromLobbyCode(std::string_view code) {
    const std::string_view trimmed = TrimAscii(code);
    Result<size_t> utf16Len = ValidateUtf8AndCountUtf16(trimmed);
    if (!utf16Len) {
        return Result<KeyBytes>::Error(std::move(utf16Len.error));
    }
    if (utf16Len.value < kMinCodeLength || utf16Len.value > kMaxCodeLength) {
        return Result<KeyBytes>::Error(
            "Voice lobby code must be " + std::to_string(kMinCodeLength) + "-" +
            std::to_string(kMaxCodeLength) + " characters.");
    }

    std::string combined;
    combined.reserve(kLobbyCodeDomain.size() + trimmed.size());
    combined.append(kLobbyCodeDomain);
    for (char c : trimmed) {
        if (c >= 'A' && c <= 'Z') {
            combined.push_back(static_cast<char>(c + ('a' - 'A')));
        } else {
            combined.push_back(c);
        }
    }

    return Result<KeyBytes>::Ok(HashString(combined));
}

Result<VoiceChannelKey::KeyBytes> VoiceChannelKey::FromRoomToken(std::string_view token) {
    const std::string_view trimmed = TrimAscii(token);
    Result<size_t> utf16Len = ValidateUtf8AndCountUtf16(trimmed);
    if (!utf16Len) {
        return Result<KeyBytes>::Error(std::move(utf16Len.error));
    }
    if (utf16Len.value == 0) {
        return Result<KeyBytes>::Error("Voice room token cannot be empty.");
    }

    std::string combined;
    combined.reserve(kRoomTokenDomain.size() + trimmed.size());
    combined.append(kRoomTokenDomain);
    combined.append(trimmed);

    return Result<KeyBytes>::Ok(HashString(combined));
}

Result<std::string> VoiceChannelKey::ToHex(std::span<const uint8_t> key) {
    if (!IsValid(key)) {
        return Result<std::string>::Error("Invalid voice channel key.");
    }
    static constexpr char kHex[] = "0123456789ABCDEF";
    std::string out;
    out.reserve(kKeyLengthBytes * 2);
    for (uint8_t b : key) {
        out.push_back(kHex[(b >> 4u) & 0x0Fu]);
        out.push_back(kHex[b & 0x0Fu]);
    }
    return Result<std::string>::Ok(std::move(out));
}

}  // namespace xc::protocol
