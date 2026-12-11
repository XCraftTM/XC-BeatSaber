#include "xc/protocol/reader.hpp"

#include <bit>
#include <cmath>
#include <cstring>
#include <limits>

namespace xc::protocol {

Result<size_t> ValidateUtf8AndCountUtf16(std::span<const uint8_t> bytes) {
    size_t utf16Units = 0;
    size_t i = 0;
    const size_t n = bytes.size();

    while (i < n) {
        const uint8_t b0 = bytes[i];
        if (b0 <= 0x7Fu) {
            ++utf16Units;
            ++i;
            continue;
        }

        if (b0 >= 0xC2u && b0 <= 0xDFu) {
            if (i + 1 >= n) {
                return Result<size_t>::Error("String is not valid UTF-8.");
            }
            const uint8_t b1 = bytes[i + 1];
            if ((b1 & 0xC0u) != 0x80u) {
                return Result<size_t>::Error("String is not valid UTF-8.");
            }
            ++utf16Units;
            i += 2;
            continue;
        }

        if (b0 >= 0xE0u && b0 <= 0xEFu) {
            if (i + 2 >= n) {
                return Result<size_t>::Error("String is not valid UTF-8.");
            }
            const uint8_t b1 = bytes[i + 1];
            const uint8_t b2 = bytes[i + 2];
            if ((b2 & 0xC0u) != 0x80u) {
                return Result<size_t>::Error("String is not valid UTF-8.");
            }
            if (b0 == 0xE0u) {
                if (b1 < 0xA0u || b1 > 0xBFu) {
                    return Result<size_t>::Error("String is not valid UTF-8.");
                }
            } else if (b0 == 0xEDu) {
                // Reject UTF-16 surrogate code points U+D800..U+DFFF.
                if (b1 < 0x80u || b1 > 0x9Fu) {
                    return Result<size_t>::Error("String is not valid UTF-8.");
                }
            } else {
                if ((b1 & 0xC0u) != 0x80u) {
                    return Result<size_t>::Error("String is not valid UTF-8.");
                }
            }
            ++utf16Units;
            i += 3;
            continue;
        }

        if (b0 >= 0xF0u && b0 <= 0xF4u) {
            if (i + 3 >= n) {
                return Result<size_t>::Error("String is not valid UTF-8.");
            }
            const uint8_t b1 = bytes[i + 1];
            const uint8_t b2 = bytes[i + 2];
            const uint8_t b3 = bytes[i + 3];
            if ((b2 & 0xC0u) != 0x80u || (b3 & 0xC0u) != 0x80u) {
                return Result<size_t>::Error("String is not valid UTF-8.");
            }
            if (b0 == 0xF0u) {
                if (b1 < 0x90u || b1 > 0xBFu) {
                    return Result<size_t>::Error("String is not valid UTF-8.");
                }
            } else if (b0 == 0xF4u) {
                // Reject code points above U+10FFFF.
                if (b1 < 0x80u || b1 > 0x8Fu) {
                    return Result<size_t>::Error("String is not valid UTF-8.");
                }
            } else {
                if ((b1 & 0xC0u) != 0x80u) {
                    return Result<size_t>::Error("String is not valid UTF-8.");
                }
            }
            // Supplementary plane code points use 2 UTF-16 code units (surrogate pair) in C# string.Length.
            utf16Units += 2;
            i += 4;
            continue;
        }

        return Result<size_t>::Error("String is not valid UTF-8.");
    }

    return Result<size_t>::Ok(utf16Units);
}

Result<size_t> ValidateUtf8AndCountUtf16(std::string_view text) {
    return ValidateUtf8AndCountUtf16(
        std::span<const uint8_t>(reinterpret_cast<const uint8_t*>(text.data()), text.size()));
}

Status XcReader::Require(size_t bytes) const {
    if (bytes > Remaining()) {
        return Status::Error("Unexpected end of packet.");
    }
    return Status::Ok();
}

Status XcReader::ReadByte(uint8_t& out) {
    Status s = Require(1);
    if (!s) {
        return s;
    }
    out = data_[position_++];
    return Status::Ok();
}

Status XcReader::ReadBool(bool& out) {
    uint8_t value = 0;
    Status s = ReadByte(value);
    if (!s) {
        return s;
    }
    if (value > 1u) {
        return Status::Error("Invalid bool value.");
    }
    out = (value == 1u);
    return Status::Ok();
}

Status XcReader::ReadUShort(uint16_t& out) {
    Status s = Require(2);
    if (!s) {
        return s;
    }
    out = static_cast<uint16_t>(
        static_cast<uint16_t>(data_[position_]) |
        static_cast<uint16_t>(static_cast<uint16_t>(data_[position_ + 1]) << 8u));
    position_ += 2;
    return Status::Ok();
}

Status XcReader::ReadUInt(uint32_t& out) {
    Status s = Require(4);
    if (!s) {
        return s;
    }
    uint32_t value = 0;
    for (unsigned i = 0; i < 4; ++i) {
        value |= static_cast<uint32_t>(data_[position_++]) << (8u * i);
    }
    out = value;
    return Status::Ok();
}

Status XcReader::ReadInt(int32_t& out) {
    uint32_t raw = 0;
    Status s = ReadUInt(raw);
    if (!s) {
        return s;
    }
    out = std::bit_cast<int32_t>(raw);
    return Status::Ok();
}

Status XcReader::ReadLong(int64_t& out) {
    Status s = Require(8);
    if (!s) {
        return s;
    }
    uint64_t value = 0;
    for (unsigned i = 0; i < 8; ++i) {
        value |= static_cast<uint64_t>(data_[position_++]) << (8u * i);
    }
    out = std::bit_cast<int64_t>(value);
    return Status::Ok();
}

Status XcReader::ReadFloat(float& out) {
    uint32_t bits = 0;
    Status s = ReadUInt(bits);
    if (!s) {
        return s;
    }
    const float value = std::bit_cast<float>(bits);
    if (!std::isfinite(value)) {
        return Status::Error("Float is not finite.");
    }
    out = value;
    return Status::Ok();
}

Status XcReader::ReadString(size_t maxChars, std::string& out) {
    uint16_t byteLength = 0;
    Status s = ReadUShort(byteLength);
    if (!s) {
        return s;
    }

    // UTF-8 needs at most 3 bytes per UTF-16 char; anything longer cannot be valid.
    if (maxChars <= std::numeric_limits<size_t>::max() / 3 &&
        static_cast<size_t>(byteLength) > maxChars * 3) {
        return Status::Error("String byte length exceeds limit.");
    }

    s = Require(byteLength);
    if (!s) {
        return s;
    }

    const std::span<const uint8_t> slice = data_.subspan(position_, byteLength);
    Result<size_t> utf16Count = ValidateUtf8AndCountUtf16(slice);
    if (!utf16Count) {
        return Status::Error(std::move(utf16Count.error));
    }

    position_ += byteLength;
    if (utf16Count.value > maxChars) {
        return Status::Error("String longer than " + std::to_string(maxChars) + " characters.");
    }

    out.assign(reinterpret_cast<const char*>(slice.data()), slice.size());
    return Status::Ok();
}

Status XcReader::ReadBytes(size_t maxBytes, std::vector<uint8_t>& out) {
    uint16_t length = 0;
    Status s = ReadUShort(length);
    if (!s) {
        return s;
    }
    if (static_cast<size_t>(length) > maxBytes) {
        return Status::Error(
            "Byte array has " + std::to_string(length) + " bytes, limit is " +
            std::to_string(maxBytes) + ".");
    }
    s = Require(length);
    if (!s) {
        return s;
    }
    out.resize(length);
    if (length > 0) {
        std::memcpy(out.data(), data_.data() + position_, length);
        position_ += length;
    }
    return Status::Ok();
}

Status XcReader::ReadCount(size_t maxCount, size_t& out) {
    uint16_t count = 0;
    Status s = ReadUShort(count);
    if (!s) {
        return s;
    }
    if (static_cast<size_t>(count) > maxCount) {
        return Status::Error(
            "List has " + std::to_string(count) + " entries, limit is " +
            std::to_string(maxCount) + ".");
    }
    out = count;
    return Status::Ok();
}

Result<uint8_t> XcReader::ReadByte() {
    uint8_t v = 0;
    Status s = ReadByte(v);
    if (!s) return Result<uint8_t>::Error(std::move(s.error));
    return Result<uint8_t>::Ok(v);
}

Result<bool> XcReader::ReadBool() {
    bool v = false;
    Status s = ReadBool(v);
    if (!s) return Result<bool>::Error(std::move(s.error));
    return Result<bool>::Ok(v);
}

Result<uint16_t> XcReader::ReadUShort() {
    uint16_t v = 0;
    Status s = ReadUShort(v);
    if (!s) return Result<uint16_t>::Error(std::move(s.error));
    return Result<uint16_t>::Ok(v);
}

Result<int32_t> XcReader::ReadInt() {
    int32_t v = 0;
    Status s = ReadInt(v);
    if (!s) return Result<int32_t>::Error(std::move(s.error));
    return Result<int32_t>::Ok(v);
}

Result<uint32_t> XcReader::ReadUInt() {
    uint32_t v = 0;
    Status s = ReadUInt(v);
    if (!s) return Result<uint32_t>::Error(std::move(s.error));
    return Result<uint32_t>::Ok(v);
}

Result<int64_t> XcReader::ReadLong() {
    int64_t v = 0;
    Status s = ReadLong(v);
    if (!s) return Result<int64_t>::Error(std::move(s.error));
    return Result<int64_t>::Ok(v);
}

Result<float> XcReader::ReadFloat() {
    float v = 0.0f;
    Status s = ReadFloat(v);
    if (!s) return Result<float>::Error(std::move(s.error));
    return Result<float>::Ok(v);
}

Result<std::string> XcReader::ReadString(size_t maxChars) {
    std::string v;
    Status s = ReadString(maxChars, v);
    if (!s) return Result<std::string>::Error(std::move(s.error));
    return Result<std::string>::Ok(std::move(v));
}

Result<std::vector<uint8_t>> XcReader::ReadBytes(size_t maxBytes) {
    std::vector<uint8_t> v;
    Status s = ReadBytes(maxBytes, v);
    if (!s) return Result<std::vector<uint8_t>>::Error(std::move(s.error));
    return Result<std::vector<uint8_t>>::Ok(std::move(v));
}

Result<size_t> XcReader::ReadCount(size_t maxCount) {
    size_t v = 0;
    Status s = ReadCount(maxCount, v);
    if (!s) return Result<size_t>::Error(std::move(s.error));
    return Result<size_t>::Ok(v);
}

}  // namespace xc::protocol
