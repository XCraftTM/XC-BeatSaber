#include "xc/protocol/writer.hpp"

#include <algorithm>
#include <bit>
#include <limits>

#include "xc/protocol/reader.hpp"

namespace xc::protocol {

XcWriter::XcWriter(size_t initialCapacityBytes) {
    buffer_.reserve(std::max(kMinCapacityBytes, initialCapacityBytes));
}

void XcWriter::WriteByte(uint8_t value) {
    buffer_.push_back(value);
}

void XcWriter::WriteBool(bool value) {
    WriteByte(value ? 1u : 0u);
}

void XcWriter::WriteUShort(uint16_t value) {
    buffer_.push_back(static_cast<uint8_t>(value & 0xFFu));
    buffer_.push_back(static_cast<uint8_t>((value >> 8u) & 0xFFu));
}

void XcWriter::WriteUInt(uint32_t value) {
    for (unsigned i = 0; i < 4; ++i) {
        buffer_.push_back(static_cast<uint8_t>((value >> (8u * i)) & 0xFFu));
    }
}

void XcWriter::WriteInt(int32_t value) {
    WriteUInt(std::bit_cast<uint32_t>(value));
}

void XcWriter::WriteLong(int64_t value) {
    const uint64_t bits = std::bit_cast<uint64_t>(value);
    for (unsigned i = 0; i < 8; ++i) {
        buffer_.push_back(static_cast<uint8_t>((bits >> (8u * i)) & 0xFFu));
    }
}

void XcWriter::WriteFloat(float value) {
    WriteUInt(std::bit_cast<uint32_t>(value));
}

Status XcWriter::WriteString(std::string_view value, size_t maxChars) {
    Result<size_t> utf16Count = ValidateUtf8AndCountUtf16(value);
    if (!utf16Count) {
        return Status::Error(std::move(utf16Count.error));
    }
    if (utf16Count.value > maxChars) {
        return Status::Error("String longer than " + std::to_string(maxChars) + " characters.");
    }
    if (value.size() > std::numeric_limits<uint16_t>::max()) {
        return Status::Error("Encoded string exceeds 65535 bytes.");
    }

    WriteUShort(static_cast<uint16_t>(value.size()));
    if (!value.empty()) {
        const auto* ptr = reinterpret_cast<const uint8_t*>(value.data());
        buffer_.insert(buffer_.end(), ptr, ptr + value.size());
    }
    return Status::Ok();
}

Status XcWriter::WriteBytes(std::span<const uint8_t> value, size_t maxBytes) {
    if (value.size() > maxBytes || value.size() > std::numeric_limits<uint16_t>::max()) {
        return Status::Error(
            "Byte array has " + std::to_string(value.size()) + " bytes, limit is " +
            std::to_string(maxBytes) + ".");
    }

    WriteUShort(static_cast<uint16_t>(value.size()));
    if (!value.empty()) {
        buffer_.insert(buffer_.end(), value.begin(), value.end());
    }
    return Status::Ok();
}

Status XcWriter::WriteCount(size_t count, size_t maxCount) {
    if (count > maxCount || count > std::numeric_limits<uint16_t>::max()) {
        return Status::Error(
            "List has " + std::to_string(count) + " entries, limit is " +
            std::to_string(maxCount) + ".");
    }

    WriteUShort(static_cast<uint16_t>(count));
    return Status::Ok();
}

}  // namespace xc::protocol
