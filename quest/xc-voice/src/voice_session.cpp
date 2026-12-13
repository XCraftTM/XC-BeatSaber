#include "xc/voice/voice_session.hpp"

#include <algorithm>
#include <cmath>
#include <cstring>
#include <utility>

#include "xc/core/config.hpp"

namespace xc::voice {
namespace {

inline float clamp01(float v, float lo, float hi) noexcept {
    if (std::isnan(v) || std::isinf(v)) {
        return lo;
    }
    return std::max(lo, std::min(hi, v));
}

std::string truncateUtf8Safe(const std::string& input, std::size_t maxLen) {
    if (input.size() <= maxLen) {
        return input;
    }
    return input.substr(0, maxLen);
}

}  // namespace

// -------------------- PeerDecoderState --------------------

void VoiceSession::PeerDecoderState::pushSamples(const float* samples,
                                                 std::size_t count,
                                                 std::chrono::steady_clock::time_point now) noexcept {
    if (!samples || count == 0) {
        return;
    }
    if (bufferedSamples == 0) {
        firstBufferedTime = now;
    }

    // Drop oldest samples if overflowing so latency stays strictly bounded.
    if (count >= kBufferCapacity) {
        samples += (count - kBufferCapacity);
        count = kBufferCapacity;
        readPos = 0;
        writePos = 0;
        bufferedSamples = 0;
    } else if (bufferedSamples + count > kBufferCapacity) {
        const std::size_t overflow = (bufferedSamples + count) - kBufferCapacity;
        readPos = (readPos + overflow) % kBufferCapacity;
        bufferedSamples -= overflow;
    }

    const std::size_t firstPart = std::min(count, kBufferCapacity - writePos);
    std::memcpy(jitterBuffer.data() + writePos, samples, firstPart * sizeof(float));
    const std::size_t secondPart = count - firstPart;
    if (secondPart > 0) {
        std::memcpy(jitterBuffer.data(), samples + firstPart, secondPart * sizeof(float));
    }

    writePos = (writePos + count) % kBufferCapacity;
    bufferedSamples += count;
}

std::size_t VoiceSession::PeerDecoderState::popSamples(float* dst, std::size_t count) noexcept {
    if (!dst || count == 0 || bufferedSamples == 0) {
        return 0;
    }
    const std::size_t toRead = std::min(count, bufferedSamples);
    const std::size_t firstPart = std::min(toRead, kBufferCapacity - readPos);
    std::memcpy(dst, jitterBuffer.data() + readPos, firstPart * sizeof(float));
    const std::size_t secondPart = toRead - firstPart;
    if (secondPart > 0) {
        std::memcpy(dst + firstPart, jitterBuffer.data(), secondPart * sizeof(float));
    }

    readPos = (readPos + toRead) % kBufferCapacity;
    bufferedSamples -= toRead;
    if (bufferedSamples == 0) {
        playing = false;
    }
    return toRead;
}

void VoiceSession::PeerDecoderState::clearBuffer() noexcept {
    readPos = 0;
    writePos = 0;
    bufferedSamples = 0;
    playing = false;
}

// -------------------- VoiceSession --------------------

VoiceSession::VoiceSession(xc::core::RoomContext* roomContext,
                           std::unique_ptr<IAudioEngine> audioEngine,
                           uint16_t udpPort) noexcept
    : roomContext_(roomContext),
      defaultUdpPort_(udpPort == 0 ? static_cast<uint16_t>(xc::protocol::ProtocolInfo::kDefaultUdpPort) : udpPort),
      audioEngine_(std::move(audioEngine)) {
    try {
        if (!audioEngine_) {
            audioEngine_ = createPlatformAudioEngine();
        }
        config_.clamp();
        encodedScratch_.reserve(kMaxEncodedFrameBytes);
        eventScratch_.reserve(64);
    } catch (...) {
    }
}

VoiceSession::~VoiceSession() noexcept {
    stop();
}

void VoiceSession::setLocalUser(std::string userId,
                                std::string displayName,
                                xc::protocol::Platform platform) noexcept {
    try {
        std::lock_guard<std::mutex> lock(controlMutex_);
        userId_ = truncateUtf8Safe(userId, xc::protocol::ProtocolInfo::kMaxUserIdLength);
        if (displayName.empty()) {
            displayName_ = "QuestPlayer";
        } else {
            displayName_ = truncateUtf8Safe(displayName, xc::protocol::ProtocolInfo::kMaxPlayerNameLength);
        }
        platform_ = platform;
    } catch (...) {
    }
}

bool VoiceSession::start() noexcept {
    try {
        if (running_.exchange(true, std::memory_order_acq_rel)) {
            return true;  // Already running.
        }

        stopRequested_.store(false, std::memory_order_release);

        {
            std::lock_guard<std::mutex> lock(controlMutex_);
            if (config_.startMuted) {
                isMuted_.store(true, std::memory_order_release);
            }
            targetDirty_ = true;
        }

        if (roomContext_) {
            roomListenerHandle_ = roomContext_->addListener([this](const xc::core::RoomContextState&) noexcept {
                try {
                    {
                        std::lock_guard<std::mutex> lock(controlMutex_);
                        targetDirty_ = true;
                    }
                    wakeWorker();
                } catch (...) {
                }
            });
        }

        worker_ = std::thread(&VoiceSession::workerLoop, this);
        return true;
    } catch (...) {
        if (roomContext_ && roomListenerHandle_ != 0) {
            roomContext_->removeListener(roomListenerHandle_);
            roomListenerHandle_ = 0;
        }
        running_.store(false, std::memory_order_release);
        return false;
    }
}

void VoiceSession::stop() noexcept {
    try {
        if (roomContext_ && roomListenerHandle_ != 0) {
            roomContext_->removeListener(roomListenerHandle_);
            roomListenerHandle_ = 0;
        }

        stopRequested_.store(true, std::memory_order_release);
        wakeWorker();

        if (worker_.joinable()) {
            worker_.join();
        }

        // Belt-and-suspenders: ensure audio engine & ENet are strictly stopped before returning.
        disconnectAndClear(false);
        running_.store(false, std::memory_order_release);
        publishSnapshot(std::chrono::steady_clock::now());
    } catch (...) {
        running_.store(false, std::memory_order_release);
    }
}

void VoiceSession::updateConfig(VoiceConfig config) noexcept {
    try {
        config.clamp();
        {
            std::lock_guard<std::mutex> lock(controlMutex_);
            config_ = std::move(config);
            if (config_.activationMode != VoiceActivationMode::Hold) {
                pttHeld_.store(false, std::memory_order_release);
            }
            targetDirty_ = true;
        }
        wakeWorker();
    } catch (...) {
    }
}

VoiceConfig VoiceSession::configSnapshot() const noexcept {
    try {
        std::lock_guard<std::mutex> lock(controlMutex_);
        return config_;
    } catch (...) {
        return VoiceConfig{};
    }
}

void VoiceSession::setPttHeld(bool held) noexcept {
    const bool prev = pttHeld_.exchange(held, std::memory_order_acq_rel);
    if (prev != held) {
        wakeWorker();
    }
}

void VoiceSession::toggleMute() noexcept {
    setMuted(!isMuted_.load(std::memory_order_acquire));
}

void VoiceSession::setMuted(bool muted) noexcept {
    const bool prev = isMuted_.exchange(muted, std::memory_order_acq_rel);
    if (prev == muted) {
        return;
    }
    try {
        {
            std::lock_guard<std::mutex> lock(controlMutex_);
            muteDirty_ = true;
        }
        {
            std::lock_guard<std::mutex> snapLock(snapshotMutex_);
            snapshot_.isMuted = muted;
            if (muted) {
                snapshot_.isTransmitting = false;
            }
        }
        wakeWorker();
    } catch (...) {
    }
}

VoiceStatusSnapshot VoiceSession::statusSnapshot() const noexcept {
    try {
        std::lock_guard<std::mutex> lock(snapshotMutex_);
        return snapshot_;
    } catch (...) {
        return VoiceStatusSnapshot{};
    }
}

void VoiceSession::wakeWorker() noexcept {
    try {
        {
            std::lock_guard<std::mutex> lock(wakeMutex_);
            wakePending_.store(true, std::memory_order_release);
        }
        wakeCv_.notify_one();
    } catch (...) {
    }
}

VoiceSession::DesiredTarget VoiceSession::resolveDesiredTarget(
    const VoiceConfig& cfg,
    const xc::core::RoomContextState& room) const noexcept {
    DesiredTarget target;
    try {
        const bool hasRoom = room.inRoom && !room.voiceToken.empty();
        auto lobbyRes = xc::protocol::VoiceChannelKey::FromLobbyCode(cfg.channelCode);
        const bool hasLobbyCode = static_cast<bool>(lobbyRes);

        auto fillFromRoom = [&]() -> bool {
            auto keyRes = xc::protocol::VoiceChannelKey::FromRoomToken(room.voiceToken);
            if (!keyRes) {
                return false;
            }
            const std::string url = room.serverUrl.empty() ? cfg.serverUrl : room.serverUrl;
            xc::core::ParsedServerUrl parsed;
            if (!xc::core::parseServerUrl(url, parsed)) {
                return false;
            }
            auto hexRes = xc::protocol::VoiceChannelKey::ToHex(keyRes.value);
            if (!hexRes) {
                return false;
            }
            target.valid = true;
            target.serverUrl = url;
            target.host = std::move(parsed.host);
            target.udpPort = defaultUdpPort_;
            target.channelKey = keyRes.value;
            target.channelHex = std::move(hexRes.value);
            target.channelLabel = "Multiplayer";
            return true;
        };

        auto fillFromLobby = [&]() -> bool {
            if (!hasLobbyCode) {
                return false;
            }
            xc::core::ParsedServerUrl parsed;
            if (!xc::core::parseServerUrl(cfg.serverUrl, parsed)) {
                return false;
            }
            auto hexRes = xc::protocol::VoiceChannelKey::ToHex(lobbyRes.value);
            if (!hexRes) {
                return false;
            }
            target.valid = true;
            target.serverUrl = cfg.serverUrl;
            target.host = std::move(parsed.host);
            target.udpPort = defaultUdpPort_;
            target.channelKey = lobbyRes.value;
            target.channelHex = std::move(hexRes.value);
            target.channelLabel = "Lobby";
            return true;
        };

        switch (cfg.mode) {
            case VoiceMode::MultiplayerOnly:
                if (hasRoom) {
                    (void)fillFromRoom();
                }
                break;
            case VoiceMode::AutoSwitch:
                if (hasRoom) {
                    (void)fillFromRoom();
                } else if (hasLobbyCode) {
                    (void)fillFromLobby();
                }
                break;
            case VoiceMode::LobbyCode:
            default:
                if (hasLobbyCode) {
                    (void)fillFromLobby();
                }
                break;
        }
    } catch (...) {
        target = DesiredTarget{};
    }
    return target;
}

void VoiceSession::reconcileTarget(const VoiceConfig& cfg,
                                   const xc::core::RoomContextState& room,
                                   std::chrono::steady_clock::time_point now) noexcept {
    try {
        DesiredTarget desired = resolveDesiredTarget(cfg, room);
        currentTarget_ = desired;
        activeChannelLabel_ = desired.channelLabel;

        if (!desired.valid) {
            reconnectScheduled_ = false;
            fatalError_ = false;
            lastError_.clear();
            disconnectAndClear(true);
            return;
        }

        // Reuse existing ENet connection if connected/connecting to the same server.
        if (enetClient_.isRunning() && connectedServerUrl_ == desired.serverUrl) {
            if (welcomed_ && pendingChannelHex_.empty() && joinedChannelHex_ != desired.channelHex) {
                if (reconnectScheduled_ && now < nextReconnectAt_) return;
                reconnectScheduled_ = false;
                sendJoinChannel(desired);
            }
            return;
        }

        if (fatalError_) {
            return;
        }

        if (reconnectScheduled_ && now < nextReconnectAt_) {
            return;
        }

        reconnectScheduled_ = false;
        disconnectAndClear(true);

        connectedServerUrl_ = desired.serverUrl;
        lastError_.clear();
        if (!enetClient_.connect(desired.host, desired.udpPort, xc::protocol::ProtocolInfo::kEnetConnectionMagic)) {
            lastError_ = "Failed to start ENet connection";
            reconnectScheduled_ = true;
            nextReconnectAt_ = now + std::chrono::milliseconds(reconnectDelayMs_);
            reconnectDelayMs_ = std::min(15000, reconnectDelayMs_ * 2);
        }
    } catch (...) {
    }
}

void VoiceSession::disconnectAndClear(bool sendLeave) noexcept {
    try {
        if (sendLeave && welcomed_ && inChannel_ && enetClient_.isConnected()) {
            xc::protocol::LeaveVoiceChannelPacket leavePkt;
            auto encoded = serializer_.Encode(leavePkt);
            if (encoded.ok) {
                (void)enetClient_.send(
                    static_cast<uint8_t>(xc::protocol::DeliveryChannel::ReliableOrdered),
                    std::move(encoded.value),
                    /*reliable=*/true,
                    /*unsequenced=*/false);
            }
        }

        if (audioEngine_ && audioEngine_->isRunning()) {
            audioEngine_->stop();
        }

        enetClient_.disconnect();
        eventScratch_.clear();
        enetClient_.drainEvents(eventScratch_);
        eventScratch_.clear();
        welcomed_ = false;
        inChannel_ = false;
        localPeerId_ = 0;
        connectedServerUrl_.clear();
        joinedChannelHex_.clear();
        pendingChannelHex_.clear();
        peers_.clear();
        vadHoldRemaining_ = 0;
        isTransmitting_ = false;
        hasSentHeartbeat_ = false;
        encoder_.reset();
    } catch (...) {
    }
}

void VoiceSession::setModVersion(std::string modVersion) noexcept {
    try {
        std::lock_guard<std::mutex> lock(controlMutex_);
        modVersion_ = modVersion.empty()
            ? std::string(kUnknownModVersion)
            : truncateUtf8Safe(modVersion, xc::protocol::HelloPacket::kMaxModVersionLength);
    } catch (...) {
    }
}

void VoiceSession::sendHello() noexcept {
    try {
        xc::protocol::HelloPacket hello;
        hello.protocolVersion = xc::protocol::ProtocolInfo::kProtocolVersion;
        {
            std::lock_guard<std::mutex> lock(controlMutex_);
            hello.modVersion = modVersion_;
            hello.userId = userId_;
            hello.userName = displayName_;
            hello.platform = platform_;
        }
        hello.capabilities.emplace_back("XC.Voice");

        auto encoded = serializer_.Encode(hello);
        if (!encoded.ok) {
            lastError_ = encoded.error;
            return;
        }
        (void)enetClient_.send(
            static_cast<uint8_t>(xc::protocol::DeliveryChannel::ReliableOrdered),
            std::move(encoded.value),
            /*reliable=*/true,
            /*unsequenced=*/false);
    } catch (...) {
    }
}

void VoiceSession::sendJoinChannel(const DesiredTarget& target) noexcept {
    if (!target.valid || !welcomed_ || !enetClient_.isConnected()) {
        return;
    }
    try {
        xc::protocol::JoinVoiceChannelPacket join;
        join.channelKey.assign(target.channelKey.begin(), target.channelKey.end());
        {
            std::lock_guard<std::mutex> lock(controlMutex_);
            join.displayName = displayName_;
        }
        join.isMuted = isMuted_.load(std::memory_order_acquire);

        auto encoded = serializer_.Encode(join);
        if (!encoded.ok) {
            lastError_ = encoded.error;
            return;
        }

        cleanup_.reset();
        pendingChannelHex_ = target.channelHex;
        joinedChannelHex_.clear();
        inChannel_ = false;
        peers_.clear();
        if (audioEngine_) {
            audioEngine_->clearBuffers();
        }

        (void)enetClient_.send(
            static_cast<uint8_t>(xc::protocol::DeliveryChannel::ReliableOrdered),
            std::move(encoded.value),
            /*reliable=*/true,
            /*unsequenced=*/false);
    } catch (...) {
    }
}

void VoiceSession::sendMuteState(bool muted) noexcept {
    if (!welcomed_ || !inChannel_ || !enetClient_.isConnected()) {
        return;
    }
    try {
        xc::protocol::VoiceMuteStatePacket pkt;
        pkt.peerId = localPeerId_;
        pkt.isMuted = muted;

        auto encoded = serializer_.Encode(pkt);
        if (encoded.ok) {
            (void)enetClient_.send(
                static_cast<uint8_t>(xc::protocol::DeliveryChannel::ReliableOrdered),
                std::move(encoded.value),
                /*reliable=*/true,
                /*unsequenced=*/false);
        }

        auto it = peers_.find(localPeerId_);
        if (it != peers_.end()) {
            it->second.isMuted = muted;
        }
    } catch (...) {
    }
}

void VoiceSession::sendHeartbeatIfDue(std::chrono::steady_clock::time_point now) noexcept {
    if (!welcomed_ || !enetClient_.isConnected()) {
        return;
    }
    if (hasSentHeartbeat_ &&
        (now - lastHeartbeatSentAt_) < std::chrono::milliseconds(kHeartbeatIntervalMs)) {
        return;
    }
    try {
        xc::protocol::PingPacket ping;
        ping.clientTimeMs = std::chrono::duration_cast<std::chrono::milliseconds>(now.time_since_epoch()).count();
        auto encoded = serializer_.Encode(ping);
        if (encoded.ok) {
            if (enetClient_.send(
                    static_cast<uint8_t>(xc::protocol::PingPacket::kChannel),
                    std::move(encoded.value),
                    /*reliable=*/true,
                    /*unsequenced=*/false)) {
                hasSentHeartbeat_ = true;
                lastHeartbeatSentAt_ = now;
            }
        }
    } catch (...) {
    }
}

void VoiceSession::processEnetEvents(std::chrono::steady_clock::time_point now) noexcept {
    try {
        eventScratch_.clear();
        enetClient_.drainEvents(eventScratch_);

        for (const auto& ev : eventScratch_) {
            switch (ev.type) {
                case xc::core::EnetEventType::Connected:
                    welcomed_ = false;
                    inChannel_ = false;
                    hasSentHeartbeat_ = false;
                    sendHello();
                    break;

                case xc::core::EnetEventType::PacketReceived: {
                    auto decoded = serializer_.Decode(ev.payload);
                    if (decoded.ok) {
                        handlePacket(decoded.value, now);
                    }
                    break;
                }

                case xc::core::EnetEventType::Disconnected:
                case xc::core::EnetEventType::Error: {
                    if (audioEngine_ && audioEngine_->isRunning()) {
                        audioEngine_->stop();
                    }
                    welcomed_ = false;
                    inChannel_ = false;
                    localPeerId_ = 0;
                    joinedChannelHex_.clear();
                    pendingChannelHex_.clear();
                    peers_.clear();
                    vadHoldRemaining_ = 0;
                    isTransmitting_ = false;
                    hasSentHeartbeat_ = false;
                    lastError_ = ev.message.empty() ? "Voice connection lost" : ev.message;

                    if (!fatalError_ && currentTarget_.valid && !stopRequested_.load(std::memory_order_acquire)) {
                        reconnectScheduled_ = true;
                        nextReconnectAt_ = now + std::chrono::milliseconds(reconnectDelayMs_);
                        reconnectDelayMs_ = std::min(15000, reconnectDelayMs_ * 2);
                    }
                    break;
                }
            }
        }
    } catch (...) {
    }
}

void VoiceSession::handlePacket(const xc::protocol::Packet& packet,
                                std::chrono::steady_clock::time_point now) noexcept {
    try {
        if (const auto* welcome = std::get_if<xc::protocol::WelcomePacket>(&packet)) {
            welcomed_ = true;
            localPeerId_ = welcome->playerId;
            reconnectDelayMs_ = 2000;
            reconnectScheduled_ = false;
            fatalError_ = false;
            lastError_.clear();
            hasSentHeartbeat_ = true;
            lastHeartbeatSentAt_ = now;
            if (currentTarget_.valid) {
                sendJoinChannel(currentTarget_);
            }
            return;
        }

        if (std::get_if<xc::protocol::PongPacket>(&packet)) {
            return;
        }

        if (const auto* state = std::get_if<xc::protocol::VoiceChannelStatePacket>(&packet)) {
            handleChannelState(*state);
            return;
        }

        if (const auto* joined = std::get_if<xc::protocol::VoicePeerJoinedPacket>(&packet)) {
            handlePeerJoined(joined->peer);
            return;
        }

        if (const auto* left = std::get_if<xc::protocol::VoicePeerLeftPacket>(&packet)) {
            handlePeerLeft(left->peerId);
            return;
        }

        if (const auto* mute = std::get_if<xc::protocol::VoiceMuteStatePacket>(&packet)) {
            handlePeerMute(*mute);
            return;
        }

        if (const auto* audio = std::get_if<xc::protocol::VoiceAudioPacket>(&packet)) {
            handleVoiceAudio(*audio, now);
            return;
        }

        if (const auto* err = std::get_if<xc::protocol::ErrorPacket>(&packet)) {
            lastError_ = err->message;
            if (err->code == xc::protocol::ErrorCode::RoomFull && !pendingChannelHex_.empty()) {
                pendingChannelHex_.clear();
                auto leave = serializer_.Encode(xc::protocol::LeaveVoiceChannelPacket{});
                if (leave.ok) {
                    (void)enetClient_.send(static_cast<uint8_t>(xc::protocol::DeliveryChannel::ReliableOrdered),
                                           std::move(leave.value), true, false);
                }
                if (audioEngine_) audioEngine_->stop();
                reconnectScheduled_ = true;
                nextReconnectAt_ = now + std::chrono::milliseconds(reconnectDelayMs_);
                reconnectDelayMs_ = std::min(15000, reconnectDelayMs_ * 2);
            }
            if (err->code == xc::protocol::ErrorCode::IncompatibleProtocol ||
                err->code == xc::protocol::ErrorCode::Replaced) {
                fatalError_ = true;
            }
            return;
        }
    } catch (...) {
    }
}

void VoiceSession::handleChannelState(const xc::protocol::VoiceChannelStatePacket& state) noexcept {
    try {
        if (pendingChannelHex_.empty()) return;
        joinedChannelHex_ = pendingChannelHex_;
        pendingChannelHex_.clear();
        if (joinedChannelHex_ != currentTarget_.channelHex) {
            sendJoinChannel(currentTarget_);
            return;
        }
        reconnectScheduled_ = false;
        reconnectDelayMs_ = 2000;
        peers_.clear();
        for (const auto& peer : state.peers) {
            auto& entry = peers_[peer.peerId];
            entry.peerId = peer.peerId;
            entry.displayName = peer.displayName;
            entry.isMuted = peer.isMuted;
        }
        inChannel_ = true;
        lastError_.clear();
        const bool muted = isMuted_.load(std::memory_order_acquire);
        if (auto it = peers_.find(localPeerId_); it != peers_.end() && it->second.isMuted != muted) {
            sendMuteState(muted);
        }

        if (audioEngine_ && !audioEngine_->isRunning()) {
            (void)audioEngine_->start();
        }
    } catch (...) {
    }
}

void VoiceSession::handlePeerJoined(const xc::protocol::VoicePeer& peer) noexcept {
    try {
        auto& entry = peers_[peer.peerId];
        entry.peerId = peer.peerId;
        entry.displayName = peer.displayName;
        entry.isMuted = peer.isMuted;
    } catch (...) {
    }
}

void VoiceSession::handlePeerLeft(int32_t peerId) noexcept {
    peers_.erase(peerId);
}

void VoiceSession::handlePeerMute(const xc::protocol::VoiceMuteStatePacket& mute) noexcept {
    auto it = peers_.find(mute.peerId);
    if (it != peers_.end()) {
        it->second.isMuted = mute.isMuted;
    }
}

void VoiceSession::handleVoiceAudio(const xc::protocol::VoiceAudioPacket& audio,
                                    std::chrono::steady_clock::time_point now) noexcept {
    if (!inChannel_ || audio.senderId == localPeerId_ ||
        audio.opusFrame.empty() ||
        audio.opusFrame.size() > xc::protocol::VoiceAudioPacket::kMaxOpusFrameBytes) {
        return;
    }

    try {
        auto it = peers_.find(audio.senderId);
        if (it == peers_.end()) {
            auto& created = peers_[audio.senderId];
            created.peerId = audio.senderId;
            created.displayName = "Player #" + std::to_string(audio.senderId);
            it = peers_.find(audio.senderId);
        }

        PeerDecoderState& peer = it->second;
        if (!peer.decoder.isValid()) {
            return;
        }

        if (peer.hasSequence) {
            const uint16_t delta = static_cast<uint16_t>(audio.sequence - peer.lastSequence);
            if (delta == 0 || delta > 32768u) {
                // Duplicate or out-of-order late packet: drop.
                return;
            }
            if (delta > kTalkspurtResetGap) {
                peer.decoder.reset();
            } else if (delta > 1) {
                const int missed = std::min<int>(static_cast<int>(delta) - 1, kMaxPlcFrames);
                for (int i = 0; i < missed; ++i) {
                    const int plcSamples = peer.decoder.decodePlc(decodeScratch_.data(), kFrameSamples);
                    if (plcSamples > 0) {
                        peer.pushSamples(decodeScratch_.data(), static_cast<std::size_t>(plcSamples), now);
                    }
                }
            }
        }

        peer.hasSequence = true;
        peer.lastSequence = audio.sequence;

        const int decoded = peer.decoder.decode(audio.opusFrame, decodeScratch_.data(), kFrameSamples, false);
        if (decoded > 0) {
            peer.pushSamples(decodeScratch_.data(), static_cast<std::size_t>(decoded), now);
            peer.hasAudioActivity = true;
            peer.lastAudioTime = now;
        }
    } catch (...) {
    }
}

void VoiceSession::processCaptureAndSend(const VoiceConfig& cfg,
                                         std::chrono::steady_clock::time_point now) noexcept {
    if (!welcomed_ || !inChannel_ || !enetClient_.isConnected() || !audioEngine_ || !audioEngine_->isCapturing()) {
        vadHoldRemaining_ = 0;
        isTransmitting_ = false;
        return;
    }

    const bool muted = isMuted_.load(std::memory_order_acquire);
    const bool ptt = pttHeld_.load(std::memory_order_acquire);
    const bool effectivelyMuted = muted || (cfg.activationMode == VoiceActivationMode::Hold && !ptt);
    const float effectiveVad =
        (cfg.activationMode == VoiceActivationMode::Hold && ptt && !muted) ? 0.0f : cfg.vadThreshold;

    // Bound capture backlog after thread hitches.
    const std::size_t maxBuffered = static_cast<std::size_t>(kFrameSamples) * kMaxCaptureFramesPerTick;
    std::size_t avail = audioEngine_->availableCapturedSamples();
    if (avail > maxBuffered) {
        std::size_t toDiscard = avail - maxBuffered;
        while (toDiscard > 0) {
            const std::size_t chunk = std::min(toDiscard, captureFrame_.size());
            const std::size_t popped = audioEngine_->readCapturedSamples(captureFrame_.data(), chunk);
            if (popped == 0) {
                break;
            }
            toDiscard -= popped;
        }
        avail = audioEngine_->availableCapturedSamples();
    }

    int emitted = 0;
    while (avail >= static_cast<std::size_t>(kFrameSamples) && emitted < kMaxCaptureFramesPerTick) {
        const std::size_t got = audioEngine_->readCapturedSamples(captureFrame_.data(), kFrameSamples);
        if (got < static_cast<std::size_t>(kFrameSamples)) {
            break;
        }
        avail -= got;
        ++emitted;
        lastCaptureActivity_ = now;

        if (cfg.voiceCleanup && !effectivelyMuted) {
            cleanup_.process(captureFrame_.data(), now - lastPlayback_ < std::chrono::milliseconds(320));
        }

        double sumSq = 0.0;
        for (int i = 0; i < kFrameSamples; ++i) {
            float sample = captureFrame_[static_cast<std::size_t>(i)] * cfg.micGain;
            if (sample > 1.0f) {
                sample = 1.0f;
            } else if (sample < -1.0f) {
                sample = -1.0f;
            }
            captureFrame_[static_cast<std::size_t>(i)] = sample;
            sumSq += static_cast<double>(sample) * static_cast<double>(sample);
        }

        const float rms = static_cast<float>(std::sqrt(sumSq / static_cast<double>(kFrameSamples)));

        if (effectivelyMuted) {
            vadHoldRemaining_ = 0;
            isTransmitting_ = false;
            continue;
        }

        if (effectiveVad <= 0.0f || rms >= effectiveVad) {
            vadHoldRemaining_ = kVadHoldFrames;
            isTransmitting_ = true;
        } else if (vadHoldRemaining_ > 0) {
            --vadHoldRemaining_;
            isTransmitting_ = true;
        } else {
            isTransmitting_ = false;
        }

        if (isTransmitting_ && encoder_.isValid()) {
            if (encoder_.encodeFrame(captureFrame_, encodedScratch_)) {
                xc::protocol::VoiceAudioPacket pkt;
                pkt.senderId = 0;
                pkt.sequence = ++audioSequence_;
                pkt.opusFrame = encodedScratch_;

                auto serialized = serializer_.Encode(pkt);
                if (serialized.ok) {
                    (void)enetClient_.send(
                        static_cast<uint8_t>(xc::protocol::DeliveryChannel::Voice),
                        std::move(serialized.value),
                        /*reliable=*/false,
                        /*unsequenced=*/false);
                }
            }
        }
    }

    if (effectivelyMuted) {
        vadHoldRemaining_ = 0;
        isTransmitting_ = false;
    } else if (emitted == 0 && isTransmitting_ &&
               (now - lastCaptureActivity_ > std::chrono::milliseconds(kSpeakingHoldMs))) {
        isTransmitting_ = false;
    }
}

float VoiceSession::computePeerGain(const VoiceConfig& cfg, const PeerDecoderState& peer) const noexcept {
    float userMul = 1.0f;
    auto it = cfg.perUserVolume.find(peer.displayName);
    if (it != cfg.perUserVolume.end()) {
        userMul = clamp01(it->second, 0.0f, 2.0f);
    }
    return clamp01(cfg.masterVolume * userMul, 0.0f, 2.0f);
}

void VoiceSession::processMixAndPlayback(const VoiceConfig& cfg,
                                         std::chrono::steady_clock::time_point now) noexcept {
    if (!inChannel_ || !audioEngine_ || !audioEngine_->isPlaying()) {
        return;
    }

    // Produce 1 frame per 20 ms tick (or up to 2 frames if a peer's jitter buffer accumulated excess).
    const int maxMixPasses = 2;
    for (int pass = 0; pass < maxMixPasses; ++pass) {
        if (audioEngine_->availablePlaybackSpace() < static_cast<std::size_t>(kFrameSamples)) {
            break;
        }

        bool anyPeerReady = false;
        bool anyPeerHighWater = false;
        for (const auto& [peerId, peer] : peers_) {
            if (peerId == localPeerId_ || peer.bufferedSamples == 0) {
                continue;
            }
            const bool timedOut =
                (now - peer.firstBufferedTime) >= std::chrono::milliseconds(kPrebufferTimeoutMs);
            if (peer.playing || peer.bufferedSamples >= PeerDecoderState::kPrebufferSamples || timedOut) {
                anyPeerReady = true;
            }
            if (peer.bufferedSamples >= static_cast<std::size_t>(kFrameSamples) * 6) {
                anyPeerHighWater = true;
            }
        }

        if (!anyPeerReady || (pass > 0 && !anyPeerHighWater)) {
            break;
        }

        mixBuffer_.fill(0.0f);
        int audible = 0;

        for (auto& [peerId, peer] : peers_) {
            if (peerId == localPeerId_ || peer.bufferedSamples == 0) {
                continue;
            }
            const bool timedOut =
                (now - peer.firstBufferedTime) >= std::chrono::milliseconds(kPrebufferTimeoutMs);
            if (!peer.playing && peer.bufferedSamples < PeerDecoderState::kPrebufferSamples && !timedOut) {
                continue;
            }

            peer.playing = true;
            const float gain = computePeerGain(cfg, peer);
            const std::size_t popped = peer.popSamples(decodeScratch_.data(), kFrameSamples);
            if (popped > 0 && gain > 0.0f) {
                for (std::size_t i = 0; i < popped; ++i) {
                    mixBuffer_[i] += decodeScratch_[i] * gain;
                }
                ++audible;
            }
        }

        if (audible > 0) {
            const float boost = playbackBoost(audible);
            for (float& sample : mixBuffer_) {
                sample = softClip(sample * boost);
            }
            (void)audioEngine_->writePlaybackSamples(mixBuffer_.data(), kFrameSamples);
            cleanup_.addPlayback(mixBuffer_.data());
            lastPlayback_ = now;
        }
    }
}

void VoiceSession::publishSnapshot(std::chrono::steady_clock::time_point now) noexcept {
    try {
        VoiceStatusSnapshot snap;
        snap.connected = welcomed_ && enetClient_.isConnected();
        snap.inChannel = inChannel_ && snap.connected;
        snap.channelLabel = activeChannelLabel_;
        snap.isMuted = isMuted_.load(std::memory_order_acquire);
        snap.isTransmitting = isTransmitting_ && snap.inChannel;
        snap.micPermissionDenied = audioEngine_ ? audioEngine_->capturePermissionError() : false;
        snap.rttMs = snap.connected ? enetClient_.roundTripTimeMs() : 0;
        snap.localPeerId = localPeerId_;
        snap.lastError = lastError_;

        snap.peers.reserve(peers_.size());
        for (const auto& [peerId, peer] : peers_) {
            VoicePeerSnapshot ps;
            ps.peerId = peer.peerId;
            ps.displayName = peer.displayName;
            ps.isMuted = (peerId == localPeerId_) ? snap.isMuted : peer.isMuted;
            if (peerId == localPeerId_) {
                ps.isSpeaking = snap.isTransmitting;
            } else {
                ps.isSpeaking = peer.hasAudioActivity &&
                                ((now - peer.lastAudioTime) <= std::chrono::milliseconds(kSpeakingHoldMs));
            }
            snap.peers.push_back(std::move(ps));
        }

        std::sort(snap.peers.begin(), snap.peers.end(), [](const VoicePeerSnapshot& a, const VoicePeerSnapshot& b) {
            return a.peerId < b.peerId;
        });

        std::lock_guard<std::mutex> lock(snapshotMutex_);
        snapshot_ = std::move(snap);
    } catch (...) {
    }
}

void VoiceSession::workerLoop() noexcept {
    try {
        auto nextTick = std::chrono::steady_clock::now();

        while (!stopRequested_.load(std::memory_order_acquire)) {
            const auto now = std::chrono::steady_clock::now();

            VoiceConfig cfgCopy;
            bool needReconcile = false;
            bool needSendMute = false;
            {
                std::lock_guard<std::mutex> lock(controlMutex_);
                cfgCopy = config_;
                needReconcile = targetDirty_;
                targetDirty_ = false;
                needSendMute = muteDirty_;
                muteDirty_ = false;
            }

            if (needReconcile || (reconnectScheduled_ && now >= nextReconnectAt_)) {
                xc::core::RoomContextState roomState = roomContext_ ? roomContext_->snapshot() : xc::core::RoomContextState{};
                reconcileTarget(cfgCopy, roomState, now);
            }

            // Handle automatic AAudio stream recovery on device disconnect (off audio thread!).
            if (audioEngine_ && audioEngine_->isRunning() && audioEngine_->needsRestart()) {
                audioEngine_->stop();
                if (inChannel_) {
                    (void)audioEngine_->start();
                }
            }

            processEnetEvents(now);
            sendHeartbeatIfDue(now);

            if (needSendMute) {
                sendMuteState(isMuted_.load(std::memory_order_acquire));
            }

            processCaptureAndSend(cfgCopy, now);
            processMixAndPlayback(cfgCopy, now);
            publishSnapshot(now);

            const auto afterTick = std::chrono::steady_clock::now();
            if (afterTick >= nextTick) {
                nextTick = afterTick + std::chrono::milliseconds(kTickIntervalMs);
            }

            std::unique_lock<std::mutex> wakeLock(wakeMutex_);
            wakeCv_.wait_until(wakeLock, nextTick, [this]() {
                return stopRequested_.load(std::memory_order_acquire) ||
                       wakePending_.load(std::memory_order_acquire);
            });
            wakePending_.store(false, std::memory_order_release);
        }

        disconnectAndClear(true);
    } catch (...) {
        disconnectAndClear(false);
    }
}

}  // namespace xc::voice
