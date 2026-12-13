#pragma once

#include <array>
#include <atomic>
#include <chrono>
#include <condition_variable>
#include <cstddef>
#include <cstdint>
#include <memory>
#include <mutex>
#include <string>
#include <thread>
#include <unordered_map>
#include <vector>

#include "xc/core/enet_client.hpp"
#include "xc/core/room_context.hpp"
#include "xc/protocol/models.hpp"
#include "xc/protocol/packets.hpp"
#include "xc/protocol/protocol_info.hpp"
#include "xc/protocol/serializer.hpp"
#include "xc/protocol/voice_channel_key.hpp"
#include "xc/voice/audio_engine.hpp"
#include "xc/voice/voice_cleanup.hpp"
#include "xc/voice/opus_codec.hpp"
#include "xc/voice/voice_config.hpp"

namespace xc::voice {

/// Immutable snapshot of a participant in the active voice channel.
struct VoicePeerSnapshot {
    int32_t peerId = 0;
    std::string displayName;
    bool isMuted = false;
    bool isSpeaking = false;
};

/// Thread-safe snapshot of the current voice session status for UI / HUD / tests.
struct VoiceStatusSnapshot {
    bool connected = false;
    bool inChannel = false;
    std::string channelLabel;
    bool isMuted = false;
    bool isTransmitting = false;
    bool micPermissionDenied = false;
    uint32_t rttMs = 0;
    int32_t localPeerId = 0;
    std::vector<VoicePeerSnapshot> peers;
    std::string lastError;
};

/// Pure-C++20 voice chat session (zero Unity/IL2CPP dependencies).
/// Owns ENet transport, Opus encoder, per-peer Opus decoders + jitter buffers, config, and audio engine.
///
/// IMPORTANT LIFECYCLE RULE:
/// NEVER call `start()` from Quest mod `setup()` or `late_load()`.
/// Only call `start()` from the Unity main loop after the game has finished booting.
class VoiceSession {
public:
    /// Reported in HelloPacket until the host mod calls setModVersion().
    static constexpr const char* kUnknownModVersion = "0.0.0";
    static constexpr int kTickIntervalMs = 20;
    static constexpr int kVadHoldFrames = 13;            // 260 ms (>= 250 ms hold)
    static constexpr int kSpeakingHoldMs = 250;          // 250 ms remote speaking indicator hold
    static constexpr int kPrebufferFrames = 3;           // 60 ms jitter buffer prebuffer
    static constexpr int kPrebufferTimeoutMs = 60;       // Flush short bursts (< 3 frames) after 60 ms
    static constexpr int kMaxJitterFrames = 12;          // 240 ms max jitter buffer per peer
    static constexpr int kMaxPlcFrames = 2;
    static constexpr int kTalkspurtResetGap = 15;
    static constexpr int kMaxCaptureFramesPerTick = 8;
    static constexpr int kHeartbeatIntervalMs = 5000;

    /// Constructs a VoiceSession. Does NOT start any threads or audio streams until `start()` is called.
    /// `roomContext` is optional (nullable) for standalone operation without XC.Multiplayer.
    /// `audioEngine` is optional; if null, `createPlatformAudioEngine()` is used.
    explicit VoiceSession(xc::core::RoomContext* roomContext = nullptr,
                          std::unique_ptr<IAudioEngine> audioEngine = nullptr,
                          uint16_t udpPort = static_cast<uint16_t>(xc::protocol::ProtocolInfo::kDefaultUdpPort)) noexcept;

    ~VoiceSession() noexcept;

    VoiceSession(const VoiceSession&) = delete;
    VoiceSession& operator=(const VoiceSession&) = delete;

    /// Sets local user identity sent in HelloPacket and JoinVoiceChannelPacket.
    void setLocalUser(std::string userId,
                      std::string displayName,
                      xc::protocol::Platform platform = xc::protocol::Platform::Oculus) noexcept;

    /// Sets the mod version reported in HelloPacket. The host mod passes its build version;
    /// the library itself carries no release number.
    void setModVersion(std::string modVersion) noexcept;

    /// Starts the dedicated 20 ms voice worker thread and subscribes to RoomContext.
    /// Safe to call repeatedly (no-op if already running).
    bool start() noexcept;

    /// Cleanly stops the worker thread, leaves the voice channel, disconnects ENet, and closes AAudio streams.
    void stop() noexcept;

    [[nodiscard]] bool isRunning() const noexcept { return running_.load(std::memory_order_acquire); }

    /// Updates VoiceConfig atomically; worker reconciles target server/channel on next wakeup.
    void updateConfig(VoiceConfig config) noexcept;

    /// Returns a copy of the current VoiceConfig.
    [[nodiscard]] VoiceConfig configSnapshot() const noexcept;

    /// Push-to-Talk held state (for VoiceActivationMode::Hold).
    void setPttHeld(bool held) noexcept;

    /// Toggles local microphone mute state.
    void toggleMute() noexcept;

    /// Sets local microphone mute state and notifies peers when in a channel.
    void setMuted(bool muted) noexcept;

    /// Returns a thread-safe status snapshot.
    [[nodiscard]] VoiceStatusSnapshot statusSnapshot() const noexcept;

private:
    struct PeerDecoderState {
        static constexpr std::size_t kBufferCapacity = static_cast<std::size_t>(kFrameSamples) * kMaxJitterFrames;
        static constexpr std::size_t kPrebufferSamples = static_cast<std::size_t>(kFrameSamples) * kPrebufferFrames;

        int32_t peerId = 0;
        std::string displayName;
        bool isMuted = false;

        OpusDecoderWrapper decoder;
        std::array<float, kBufferCapacity> jitterBuffer{};
        std::size_t readPos = 0;
        std::size_t writePos = 0;
        std::size_t bufferedSamples = 0;
        bool playing = false;

        bool hasSequence = false;
        uint16_t lastSequence = 0;
        bool hasAudioActivity = false;
        std::chrono::steady_clock::time_point lastAudioTime{};
        std::chrono::steady_clock::time_point firstBufferedTime{};

        void pushSamples(const float* samples, std::size_t count, std::chrono::steady_clock::time_point now) noexcept;
        std::size_t popSamples(float* dst, std::size_t count) noexcept;
        void clearBuffer() noexcept;
    };

    struct DesiredTarget {
        bool valid = false;
        std::string serverUrl;
        std::string host;
        uint16_t udpPort = static_cast<uint16_t>(xc::protocol::ProtocolInfo::kDefaultUdpPort);
        xc::protocol::VoiceChannelKey::KeyBytes channelKey{};
        std::string channelHex;
        std::string channelLabel;
    };

    void workerLoop() noexcept;
    void wakeWorker() noexcept;

    DesiredTarget resolveDesiredTarget(const VoiceConfig& cfg, const xc::core::RoomContextState& room) const noexcept;
    void reconcileTarget(const VoiceConfig& cfg,
                         const xc::core::RoomContextState& room,
                         std::chrono::steady_clock::time_point now) noexcept;
    void disconnectAndClear(bool sendLeave) noexcept;
    void sendHello() noexcept;
    void sendJoinChannel(const DesiredTarget& target) noexcept;
    void sendMuteState(bool muted) noexcept;
    void sendHeartbeatIfDue(std::chrono::steady_clock::time_point now) noexcept;

    void processEnetEvents(std::chrono::steady_clock::time_point now) noexcept;
    void handlePacket(const xc::protocol::Packet& packet, std::chrono::steady_clock::time_point now) noexcept;
    void handleChannelState(const xc::protocol::VoiceChannelStatePacket& state) noexcept;
    void handlePeerJoined(const xc::protocol::VoicePeer& peer) noexcept;
    void handlePeerLeft(int32_t peerId) noexcept;
    void handlePeerMute(const xc::protocol::VoiceMuteStatePacket& mute) noexcept;
    void handleVoiceAudio(const xc::protocol::VoiceAudioPacket& audio,
                          std::chrono::steady_clock::time_point now) noexcept;

    void processCaptureAndSend(const VoiceConfig& cfg, std::chrono::steady_clock::time_point now) noexcept;
    void processMixAndPlayback(const VoiceConfig& cfg, std::chrono::steady_clock::time_point now) noexcept;
    float computePeerGain(const VoiceConfig& cfg, const PeerDecoderState& peer) const noexcept;
    void publishSnapshot(std::chrono::steady_clock::time_point now) noexcept;

    // Owned components (declared before worker_ so stop() always terminates worker_ first).
    xc::core::RoomContext* roomContext_ = nullptr;
    uint64_t roomListenerHandle_ = 0;
    uint16_t defaultUdpPort_ = static_cast<uint16_t>(xc::protocol::ProtocolInfo::kDefaultUdpPort);

    std::unique_ptr<IAudioEngine> audioEngine_;
    xc::core::EnetClient enetClient_;
    xc::protocol::PacketSerializer serializer_;
    OpusEncoderWrapper encoder_;

    // Shared configuration & control state (protected by controlMutex_ / atomics).
    mutable std::mutex controlMutex_;
    VoiceConfig config_;
    std::string userId_;
    std::string displayName_ = "QuestPlayer";
    std::string modVersion_ = kUnknownModVersion;
    xc::protocol::Platform platform_ = xc::protocol::Platform::Oculus;
    bool targetDirty_ = true;
    bool muteDirty_ = false;

    std::atomic<bool> isMuted_{false};
    std::atomic<bool> pttHeld_{false};

    // Thread-safe status snapshot (published by worker thread, read by UI/HUD/tests).
    mutable std::mutex snapshotMutex_;
    VoiceStatusSnapshot snapshot_;

    // Worker thread synchronization.
    std::atomic<bool> running_{false};
    std::atomic<bool> stopRequested_{false};
    std::atomic<bool> wakePending_{false};
    std::mutex wakeMutex_;
    std::condition_variable wakeCv_;
    std::thread worker_;

    // Worker-thread-only state (never accessed concurrently from outside workerLoop).
    bool welcomed_ = false;
    bool inChannel_ = false;
    int32_t localPeerId_ = 0;
    std::string connectedServerUrl_;
    std::string joinedChannelHex_;
    std::string pendingChannelHex_;
    std::string activeChannelLabel_;
    std::string lastError_;
    DesiredTarget currentTarget_;

    bool reconnectScheduled_ = false;
    bool fatalError_ = false;
    int reconnectDelayMs_ = 2000;
    std::chrono::steady_clock::time_point nextReconnectAt_{};

    uint16_t audioSequence_ = 0;
    int vadHoldRemaining_ = 0;
    bool isTransmitting_ = false;
    std::chrono::steady_clock::time_point lastCaptureActivity_{};
    bool hasSentHeartbeat_ = false;
    std::chrono::steady_clock::time_point lastHeartbeatSentAt_{};

    std::unordered_map<int32_t, PeerDecoderState> peers_;
    std::vector<xc::core::EnetEvent> eventScratch_;
    VoiceCleanup cleanup_;
    std::chrono::steady_clock::time_point lastPlayback_{};
    std::array<float, kFrameSamples> captureFrame_{};
    std::array<float, kFrameSamples> decodeScratch_{};
    std::array<float, kFrameSamples> mixBuffer_{};
    std::vector<uint8_t> encodedScratch_;
};

}  // namespace xc::voice
