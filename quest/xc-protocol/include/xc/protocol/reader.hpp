#pragma once

#include <cstddef>
#include <cstdint>
#include <span>
#include <string>
#include <string_view>
#include <vector>

#include "xc/protocol/result.hpp"

namespace xc::protocol {

// Validates RFC 3629 UTF-8 and computes the UTF-16 code unit count (matching C# string.Length).
Result<size_t> ValidateUtf8AndCountUtf16(std::span<const uint8_t> bytes);
Result<size_t> ValidateUtf8AndCountUtf16(std::string_view text);

// Specialized for every byte enum validated by XcReader::ReadEnum.
template <typename TEnum>
struct EnumValidator;

class XcReader {
public:
    explicit XcReader(std::span<const uint8_t> data) noexcept
        : data_(data), position_(0) {}

    XcReader(const uint8_t* data, size_t size) noexcept
        : data_(data, size), position_(0) {}

    [[nodiscard]] size_t Remaining() const noexcept { return data_.size() - position_; }
    [[nodiscard]] size_t Position() const noexcept { return position_; }

    [[nodiscard]] Status ReadByte(uint8_t& out);
    [[nodiscard]] Status ReadBool(bool& out);
    [[nodiscard]] Status ReadUShort(uint16_t& out);
    [[nodiscard]] Status ReadInt(int32_t& out);
    [[nodiscard]] Status ReadUInt(uint32_t& out);
    [[nodiscard]] Status ReadLong(int64_t& out);
    [[nodiscard]] Status ReadFloat(float& out);
    [[nodiscard]] Status ReadString(size_t maxChars, std::string& out);
    [[nodiscard]] Status ReadBytes(size_t maxBytes, std::vector<uint8_t>& out);
    [[nodiscard]] Status ReadCount(size_t maxCount, size_t& out);

    template <typename TEnum>
    [[nodiscard]] Status ReadEnum(TEnum& out) {
        uint8_t raw = 0;
        Status s = ReadByte(raw);
        if (!s) {
            return s;
        }
        if (!EnumValidator<TEnum>::IsValid(raw)) {
            return Status::Error("Invalid enum value " + std::to_string(raw) + ".");
        }
        out = static_cast<TEnum>(raw);
        return Status::Ok();
    }

    // Convenience Result<T> wrappers.
    [[nodiscard]] Result<uint8_t> ReadByte();
    [[nodiscard]] Result<bool> ReadBool();
    [[nodiscard]] Result<uint16_t> ReadUShort();
    [[nodiscard]] Result<int32_t> ReadInt();
    [[nodiscard]] Result<uint32_t> ReadUInt();
    [[nodiscard]] Result<int64_t> ReadLong();
    [[nodiscard]] Result<float> ReadFloat();
    [[nodiscard]] Result<std::string> ReadString(size_t maxChars);
    [[nodiscard]] Result<std::vector<uint8_t>> ReadBytes(size_t maxBytes);
    [[nodiscard]] Result<size_t> ReadCount(size_t maxCount);

    template <typename TEnum>
    [[nodiscard]] Result<TEnum> ReadEnum() {
        TEnum value{};
        Status s = ReadEnum(value);
        if (!s) {
            return Result<TEnum>::Error(std::move(s.error));
        }
        return Result<TEnum>::Ok(value);
    }

private:
    [[nodiscard]] Status Require(size_t bytes) const;

    std::span<const uint8_t> data_;
    size_t position_;
};

}  // namespace xc::protocol
