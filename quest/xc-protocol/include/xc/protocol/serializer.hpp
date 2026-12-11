#pragma once

#include <cstdint>
#include <span>
#include <vector>

#include "xc/protocol/packets.hpp"
#include "xc/protocol/result.hpp"
#include "xc/protocol/writer.hpp"

namespace xc::protocol {

class PacketSerializer {
public:
    PacketSerializer();

    [[nodiscard]] static const std::vector<PacketId>& RegisteredIds();

    [[nodiscard]] Result<std::vector<uint8_t>> Encode(const Packet& packet);

    template <typename TPacket>
    [[nodiscard]] Result<std::vector<uint8_t>> Encode(const TPacket& packet) {
        writer_.Clear();
        writer_.WriteUShort(static_cast<uint16_t>(TPacket::kId));
        writer_.WriteByte(TPacket::kVersion);
        Status status = packet.Write(writer_);
        if (!status) {
            return Result<std::vector<uint8_t>>::Error(std::move(status.error));
        }
        if (writer_.Length() > ProtocolInfo::kMaxPacketSizeBytes) {
            return Result<std::vector<uint8_t>>::Error(
                "Encoded packet is " + std::to_string(writer_.Length()) + " bytes, limit is " +
                std::to_string(ProtocolInfo::kMaxPacketSizeBytes) + ".");
        }
        return Result<std::vector<uint8_t>>::Ok(writer_.ToVector());
    }

    [[nodiscard]] Result<Packet> Decode(std::span<const uint8_t> data) const;

private:
    XcWriter writer_;
};

}  // namespace xc::protocol
