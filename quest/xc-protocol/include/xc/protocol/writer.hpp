#pragma once

#include <cstddef>
#include <cstdint>
#include <span>
#include <string_view>
#include <vector>

#include "xc/protocol/result.hpp"

namespace xc::protocol {

class XcWriter {
public:
    static constexpr size_t kDefaultCapacityBytes = 256;
    static constexpr size_t kMinCapacityBytes = 16;

    explicit XcWriter(size_t initialCapacityBytes = kDefaultCapacityBytes);

    [[nodiscard]] size_t Length() const noexcept { return buffer_.size(); }
    [[nodiscard]] const std::vector<uint8_t>& Data() const noexcept { return buffer_; }
    [[nodiscard]] std::span<const uint8_t> Bytes() const noexcept { return buffer_; }
    [[nodiscard]] std::vector<uint8_t> ToVector() const { return buffer_; }

    void Clear() noexcept { buffer_.clear(); }

    void WriteByte(uint8_t value);
    void WriteBool(bool value);
    void WriteUShort(uint16_t value);
    void WriteInt(int32_t value);
    void WriteUInt(uint32_t value);
    void WriteLong(int64_t value);
    void WriteFloat(float value);

    [[nodiscard]] Status WriteString(std::string_view value, size_t maxChars);
    [[nodiscard]] Status WriteBytes(std::span<const uint8_t> value, size_t maxBytes);
    [[nodiscard]] Status WriteCount(size_t count, size_t maxCount);

private:
    std::vector<uint8_t> buffer_;
};

}  // namespace xc::protocol
