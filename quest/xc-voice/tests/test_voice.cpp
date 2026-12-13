#include <algorithm>
#include <array>
#include <atomic>
#include <cassert>
#include <chrono>
#include <cmath>
#include <cstdio>
#include <filesystem>
#include <iostream>
#include <limits>
#include <memory>
#include <random>
#include <string>
#include <thread>
#include <vector>

#include "xc/core/room_context.hpp"
#include "xc/voice/audio_engine.hpp"
#include "xc/voice/opus_codec.hpp"
#include "xc/voice/ring_buffer.hpp"
#include "xc/voice/voice_config.hpp"
#include "xc/voice/voice_session.hpp"

namespace {

constexpr double kPi = 3.14159265358979323846;

std::vector<float> makeSineWave(std::size_t sampleCount, double freqHz, float amplitude, std::size_t phaseOffset = 0) {
    std::vector<float> pcm(sampleCount);
    for (std::size_t i = 0; i < sampleCount; ++i) {
        const double t = static_cast<double>(phaseOffset + i) / static_cast<double>(xc::voice::kSampleRate);
        pcm[i] = amplitude * static_cast<float>(std::sin(2.0 * kPi * freqHz * t));
    }
    return pcm;
}

float computeRms(const float* samples, std::size_t count) {
    if (!samples || count == 0) {
        return 0.0f;
    }
    double sumSq = 0.0;
    for (std::size_t i = 0; i < count; ++i) {
        assert(std::isfinite(samples[i]));
        sumSq += static_cast<double>(samples[i]) * static_cast<double>(samples[i]);
    }
    return static_cast<float>(std::sqrt(sumSq / static_cast<double>(count)));
}

// Compute maximum normalized cross-correlation across small lag window (accounts for Opus algorithmic delay).
double maxNormalizedCorrelation(const std::vector<float>& ref, const std::vector<float>& decoded, int maxLag) {
    const int n = static_cast<int>(std::min(ref.size(), decoded.size()));
    double best = -1.0;
    for (int lag = -maxLag; lag <= maxLag; ++lag) {
        double dot = 0.0;
        double normA = 0.0;
        double normB = 0.0;
        for (int i = 0; i < n; ++i) {
            const int j = i + lag;
            if (j < 0 || j >= n) {
                continue;
            }
            const double a = ref[static_cast<std::size_t>(i)];
            const double b = decoded[static_cast<std::size_t>(j)];
            dot += a * b;
            normA += a * a;
            normB += b * b;
        }
        if (normA > 1e-9 && normB > 1e-9) {
            const double corr = dot / std::sqrt(normA * normB);
            if (corr > best) {
                best = corr;
            }
        }
    }
    return best;
}

void testRingBuffer() {
    std::cout << "[Test] FloatRingBuffer wrap-around, full/empty & SPSC stress...\n";

    xc::voice::FloatRingBuffer<16> rb;
    assert(rb.empty());
    assert(!rb.full());
    assert(rb.capacity() == 16);
    assert(rb.freeSpace() == 16);

    // Push 12 samples, verify size/freeSpace.
    std::array<float, 20> in{};
    for (std::size_t i = 0; i < in.size(); ++i) {
        in[i] = static_cast<float>(i + 1);
    }
    assert(rb.push(in.data(), 12) == 12);
    assert(rb.size() == 12);
    assert(rb.freeSpace() == 4);

    // Attempt to push 10 more -> only 4 fit, buffer becomes full.
    assert(rb.push(in.data() + 12, 10) == 4);
    assert(rb.full());
    assert(rb.freeSpace() == 0);
    assert(rb.push(in.data(), 1) == 0);

    // Pop 10 samples -> verify values 1..10.
    std::array<float, 16> out{};
    assert(rb.pop(out.data(), 10) == 10);
    for (int i = 0; i < 10; ++i) {
        assert(out[static_cast<std::size_t>(i)] == static_cast<float>(i + 1));
    }
    assert(rb.size() == 6);

    // Push 10 samples across wrap-around boundary (indices 16..26 -> wrapped 0..10).
    std::array<float, 10> wrapIn{};
    for (int i = 0; i < 10; ++i) {
        wrapIn[static_cast<std::size_t>(i)] = static_cast<float>(100 + i);
    }
    assert(rb.push(wrapIn.data(), 10) == 10);
    assert(rb.full());

    // Pop all 16 samples -> 11..16 followed by 100..109.
    assert(rb.pop(out.data(), 16) == 16);
    assert(rb.empty());
    for (int i = 0; i < 6; ++i) {
        assert(out[static_cast<std::size_t>(i)] == static_cast<float>(11 + i));
    }
    for (int i = 0; i < 10; ++i) {
        assert(out[static_cast<std::size_t>(6 + i)] == static_cast<float>(100 + i));
    }
    assert(rb.pop(out.data(), 4) == 0);

    // Skip & clear tests.
    assert(rb.push(in.data(), 8) == 8);
    assert(rb.skip(3) == 3);
    assert(rb.size() == 5);
    assert(rb.pop(out.data(), 2) == 2);
    assert(out[0] == 4.0f && out[1] == 5.0f);
    rb.clear();
    assert(rb.empty());

    // Multi-thread SPSC stress test: 400,000 samples across wrap-around.
    xc::voice::FloatRingBuffer<1024> stressRb;
    constexpr std::size_t kTotalSamples = 400000;
    std::atomic<bool> producerDone{false};

    std::thread producer([&]() {
        std::array<float, 137> chunk{};
        std::size_t written = 0;
        while (written < kTotalSamples) {
            const std::size_t batch = std::min<std::size_t>(chunk.size(), kTotalSamples - written);
            for (std::size_t i = 0; i < batch; ++i) {
                chunk[i] = static_cast<float>(written + i);
            }
            std::size_t offset = 0;
            while (offset < batch) {
                const std::size_t n = stressRb.push(chunk.data() + offset, batch - offset);
                if (n == 0) {
                    std::this_thread::yield();
                } else {
                    offset += n;
                }
            }
            written += batch;
        }
        producerDone.store(true, std::memory_order_release);
    });

    std::thread consumer([&]() {
        std::array<float, 97> chunk{};
        std::size_t readTotal = 0;
        while (readTotal < kTotalSamples) {
            const std::size_t n = stressRb.pop(chunk.data(), chunk.size());
            if (n == 0) {
                std::this_thread::yield();
                continue;
            }
            for (std::size_t i = 0; i < n; ++i) {
                assert(chunk[i] == static_cast<float>(readTotal + i));
            }
            readTotal += n;
        }
        assert(readTotal == kTotalSamples);
    });

    producer.join();
    consumer.join();
    assert(producerDone.load(std::memory_order_acquire));
    assert(stressRb.empty());
    std::cout << "  PASS\n";
}

void testVoiceConfig() {
    std::cout << "[Test] VoiceConfig JSON save/load & corrupt recovery...\n";

    const std::string tmpPath = "/tmp/xc_voice_test_config.json";
    std::error_code ec;
    std::filesystem::remove(tmpPath, ec);

    // Missing file -> PC-matching defaults.
    auto def = xc::voice::loadVoiceConfig(tmpPath);
    assert(def.mode == xc::voice::VoiceMode::LobbyCode);
    assert(def.channelCode.empty());
    assert(def.serverUrl == xc::core::kDefaultServerUrl);
    assert(std::fabs(def.masterVolume - 1.0f) < 1e-5f);
    assert(std::fabs(def.micGain - 1.0f) < 1e-5f);
    assert(std::fabs(def.vadThreshold - 0.02f) < 1e-5f);
    assert(!def.startMuted);
    assert(def.voiceCleanup);
    assert(def.showHudIndicator);
    assert(std::fabs(def.hudOpacity - 0.75f) < 1e-5f);
    assert(std::fabs(def.hudOffsetCamX - 0.68f) < 1e-5f);
    assert(std::fabs(def.hudOffsetCamY - 0.30f) < 1e-5f);
    assert(std::fabs(def.hudOffsetCamZ - 0.50f) < 1e-5f);
    assert(def.activationMode == xc::voice::VoiceActivationMode::VoiceActivity);
    assert(def.keybind == xc::voice::VoiceKeybind::PrimaryButton);
    assert(def.keybindController == xc::voice::VoiceKeybindController::Either);
    assert(def.perUserVolume.empty());

    // Roundtrip with non-default fields & out-of-range clamping.
    xc::voice::VoiceConfig cfg;
    cfg.mode = xc::voice::VoiceMode::AutoSwitch;
    cfg.channelCode = "  squad-42  ";
    cfg.serverUrl = "https://xcbsmp.xcrafttm.dev";
    cfg.inputDevice = "Quest Mic \"Pro\"";
    cfg.masterVolume = 1.5f;
    cfg.micGain = 2.25f;
    cfg.vadThreshold = 0.035f;
    cfg.startMuted = true;
    cfg.voiceCleanup = false;
    cfg.showHudIndicator = false;
    cfg.hudOpacity = 0.45f;
    cfg.hudOffsetCamX = 0.25f;
    cfg.hudOffsetCamY = 0.80f;
    cfg.hudOffsetCamZ = 0.90f;
    cfg.activationMode = xc::voice::VoiceActivationMode::Hold;
    cfg.keybind = xc::voice::VoiceKeybind::Trigger;
    cfg.keybindController = xc::voice::VoiceKeybindController::Left;
    cfg.perUserVolume["Alice"] = 0.5f;
    cfg.perUserVolume["Bob"] = 5.0f;  // Should clamp to 2.0f.
    cfg.perUserVolume["MutedGuy"] = 0.0f;

    assert(xc::voice::saveVoiceConfig(tmpPath, cfg));
    assert(!std::filesystem::exists(tmpPath + ".tmp"));

    auto loaded = xc::voice::loadVoiceConfig(tmpPath);
    assert(loaded.mode == xc::voice::VoiceMode::AutoSwitch);
    assert(loaded.channelCode == "squad-42");
    assert(loaded.serverUrl == "https://xcbsmp.xcrafttm.dev");
    assert(loaded.inputDevice == "Quest Mic \"Pro\"");
    assert(std::fabs(loaded.masterVolume - 1.5f) < 1e-3f);
    assert(std::fabs(loaded.micGain - 2.25f) < 1e-3f);
    assert(std::fabs(loaded.vadThreshold - 0.035f) < 1e-3f);
    assert(loaded.startMuted);
    assert(!loaded.voiceCleanup);
    assert(!loaded.showHudIndicator);
    assert(std::fabs(loaded.hudOpacity - 0.45f) < 1e-3f);
    assert(std::fabs(loaded.hudOffsetCamX - 0.25f) < 1e-3f);
    assert(std::fabs(loaded.hudOffsetCamY - 0.80f) < 1e-3f);
    assert(std::fabs(loaded.hudOffsetCamZ - 0.90f) < 1e-3f);
    assert(loaded.activationMode == xc::voice::VoiceActivationMode::Hold);
    assert(loaded.keybind == xc::voice::VoiceKeybind::Trigger);
    assert(loaded.keybindController == xc::voice::VoiceKeybindController::Left);
    assert(loaded.perUserVolume.size() == 3);
    assert(std::fabs(loaded.perUserVolume["Alice"] - 0.5f) < 1e-3f);
    assert(std::fabs(loaded.perUserVolume["Bob"] - 2.0f) < 1e-3f);
    assert(std::fabs(loaded.perUserVolume["MutedGuy"] - 0.0f) < 1e-3f);

    // Integer enum compatibility (matches PC C# JSON numeric enums).
    {
        std::FILE* f = std::fopen(tmpPath.c_str(), "wb");
        assert(f != nullptr);
        const char* intJson =
            R"({"Mode":1,"ActivationMode":2,"Keybind":3,"KeybindController":2,"MasterVolume":99.0,"MicGain":0.01})";
        std::fwrite(intJson, 1, std::strlen(intJson), f);
        std::fclose(f);
    }
    auto intLoaded = xc::voice::loadVoiceConfig(tmpPath);
    assert(intLoaded.mode == xc::voice::VoiceMode::MultiplayerOnly);
    assert(intLoaded.activationMode == xc::voice::VoiceActivationMode::Toggle);
    assert(intLoaded.keybind == xc::voice::VoiceKeybind::StickPress);
    assert(intLoaded.keybindController == xc::voice::VoiceKeybindController::Right);
    assert(std::fabs(intLoaded.masterVolume - xc::voice::VoiceConfig::kMaxMasterVolume) < 1e-5f);
    assert(std::fabs(intLoaded.micGain - xc::voice::VoiceConfig::kMinMicGain) < 1e-5f);

    // NaN / Inf clamping.
    xc::voice::VoiceConfig badFloats;
    badFloats.masterVolume = std::numeric_limits<float>::quiet_NaN();
    badFloats.micGain = std::numeric_limits<float>::infinity();
    badFloats.clamp();
    assert(std::isfinite(badFloats.masterVolume) && badFloats.masterVolume == 0.0f);
    assert(std::isfinite(badFloats.micGain) && badFloats.micGain == xc::voice::VoiceConfig::kMinMicGain);

    // Corrupt JSON recovery -> safe defaults, never crashes.
    {
        std::FILE* f = std::fopen(tmpPath.c_str(), "wb");
        assert(f != nullptr);
        const char* junk = "{{corrupt_voice_json!![";
        std::fwrite(junk, 1, std::strlen(junk), f);
        std::fclose(f);
    }
    auto recovered = xc::voice::loadVoiceConfig(tmpPath);
    assert(recovered.serverUrl == xc::core::kDefaultServerUrl);
    assert(recovered.mode == xc::voice::VoiceMode::LobbyCode);

    std::filesystem::remove(tmpPath, ec);
    std::cout << "  PASS\n";
}

void testOpusCodec() {
    std::cout << "[Test] OpusCodec 48 kHz sine roundtrip & PLC packet-loss recovery...\n";

    xc::voice::OpusEncoderWrapper encoder;
    xc::voice::OpusDecoderWrapper decoder;
    assert(encoder.isValid());
    assert(decoder.isValid());

    constexpr std::size_t kNumFrames = 15;  // 300 ms of 440 Hz sine wave
    const auto fullSine = makeSineWave(kNumFrames * xc::voice::kFrameSamples, 440.0, 0.5f);

    std::vector<float> decodedAll;
    decodedAll.reserve(fullSine.size());
    std::vector<uint8_t> encoded;
    std::array<float, xc::voice::kFrameSamples> decodedFrame{};

    for (std::size_t f = 0; f < kNumFrames; ++f) {
        const std::span<const float> frameSpan(fullSine.data() + f * xc::voice::kFrameSamples, xc::voice::kFrameSamples);
        assert(encoder.encodeFrame(frameSpan, encoded));
        assert(!encoded.empty());
        assert(encoded.size() <= xc::voice::kMaxEncodedFrameBytes);

        const int samples = decoder.decode(encoded, decodedFrame.data(), xc::voice::kFrameSamples, false);
        assert(samples == xc::voice::kFrameSamples);
        decodedAll.insert(decodedAll.end(), decodedFrame.begin(), decodedFrame.end());
    }

    // Compare settled tail (last 10 frames = 200 ms) against original sine wave.
    const std::size_t skipSamples = 5 * xc::voice::kFrameSamples;
    std::vector<float> refTail(fullSine.begin() + static_cast<std::ptrdiff_t>(skipSamples), fullSine.end());
    std::vector<float> decTail(decodedAll.begin() + static_cast<std::ptrdiff_t>(skipSamples), decodedAll.end());

    const float decodedRms = computeRms(decTail.data(), decTail.size());
    const double corr = maxNormalizedCorrelation(refTail, decTail, 400);
    std::cout << "  Decoded sine RMS=" << decodedRms << ", max normalized correlation=" << corr << "\n";
    assert(decodedRms > 0.15f);
    assert(corr > 0.70);

    // PLC packet-loss recovery: simulate 1 dropped packet right after active sine wave.
    std::array<float, xc::voice::kFrameSamples> plcFrame{};
    const int plcSamples = decoder.decodePlc(plcFrame.data(), xc::voice::kFrameSamples);
    assert(plcSamples == xc::voice::kFrameSamples);
    const float plcRms = computeRms(plcFrame.data(), plcFrame.size());
    std::cout << "  PLC concealed frame RMS=" << plcRms << "\n";
    assert(plcRms > 0.05f);  // Must NOT be silent!

    // Verify move semantics and reset.
    xc::voice::OpusEncoderWrapper movedEnc = std::move(encoder);
    xc::voice::OpusDecoderWrapper movedDec = std::move(decoder);
    assert(!encoder.isValid() && movedEnc.isValid());
    assert(!decoder.isValid() && movedDec.isValid());
    movedEnc.reset();
    movedDec.reset();

    std::cout << "  PASS\n";
}

void testCleanup() {
    constexpr int frame = xc::voice::kFrameSamples;
    std::mt19937 rng(17);
    std::uniform_real_distribution<float> random(-1.f, 1.f);
    assert(xc::voice::playbackBoost(1) == 2.f);
    assert(xc::voice::playbackBoost(4) == 1.f);
    assert(xc::voice::softClip(0.1f * xc::voice::playbackBoost(1)) == 0.2f);
    assert(xc::voice::softClip(8.f) <= 1.f && xc::voice::softClip(-8.f) >= -1.f);
    xc::voice::VoiceCleanup cleaner;
    std::vector<float> playback(24 * frame);
    float smooth = 0.f;
    for (auto& sample : playback) sample = smooth = 0.88f * smooth + 0.08f * random(rng);
    for (int i = 0; i < 24; ++i) cleaner.addPlayback(playback.data() + i * frame);

    std::array<float, frame> mic{};
    // Non-integral frame delay across the playback ring boundary.
    for (int i = 0; i < frame; ++i) mic[i] = 0.4f * playback[16 * frame - 213 + i];
    const float echo = computeRms(mic.data(), frame);
    assert(echo > 0.01f);
    cleaner.process(mic.data(), true);
    assert(computeRms(mic.data(), frame) < 0.15f * echo);
    for (int n = 0; n < 150; ++n) {
        for (auto& sample : mic) sample = 0.01f * random(rng);
        cleaner.process(mic.data(), false);
    }
    assert(computeRms(mic.data(), frame) < 0.002f);
    auto local = makeSineWave(frame, 800., 0.15f);
    for (int i = 0; i < frame; ++i) mic[i] = local[i] + 0.4f * playback[16 * frame - 213 + i];
    cleaner.process(mic.data(), true);
    cleaner.process(local.data(), true);
    assert(computeRms(local.data(), frame) > 0.09f);
}

void testPermissionDeniedGraceful() {
    std::cout << "[Test] Missing RECORD_AUDIO permission graceful fallback...\n";

    auto mock = std::make_unique<xc::voice::MockAudioEngine>();
    mock->setSimulatePermissionDenied(true);
    assert(mock->start());
    assert(mock->isRunning());
    assert(mock->isPlaying());
    assert(!mock->isCapturing());
    assert(mock->capturePermissionError());

    // Playback must still work even when mic permission is denied.
    auto tone = makeSineWave(xc::voice::kFrameSamples, 440.0, 0.3f);
    assert(mock->writePlaybackSamples(tone.data(), tone.size()) == tone.size());
    std::array<float, xc::voice::kFrameSamples> out{};
    assert(mock->readPlaybackSamples(out.data(), out.size()) == out.size());
    assert(computeRms(out.data(), out.size()) > 0.15f);

    mock->stop();
    assert(!mock->isRunning());
    std::cout << "  PASS\n";
}

void testLiveE2eVoiceSessions() {
    std::cout << "[Test] LIVE E2E VoiceSession against https://xcbsmp.xcrafttm.dev (7650/udp)...\n";

    // Generate a unique random lobby code so concurrent runs never collide.
    std::random_device rd;
    std::mt19937_64 rng(rd());
    std::uniform_int_distribution<uint64_t> dist;
    char codeBuf[32];
    std::snprintf(codeBuf, sizeof(codeBuf), "qtest-%08llx",
                  static_cast<unsigned long long>(dist(rng) & 0xFFFFFFFFull));
    const std::string lobbyCode(codeBuf);
    std::cout << "  Lobby code: " << lobbyCode << "\n";

    auto mockA = std::make_unique<xc::voice::MockAudioEngine>();
    auto mockB = std::make_unique<xc::voice::MockAudioEngine>();
    xc::voice::MockAudioEngine* rawMockA = mockA.get();
    xc::voice::MockAudioEngine* rawMockB = mockB.get();

    xc::core::RoomContext roomCtxA;
    xc::core::RoomContext roomCtxB;

    xc::voice::VoiceSession sessionA(&roomCtxA, std::move(mockA));
    xc::voice::VoiceSession sessionB(&roomCtxB, std::move(mockB));

    sessionA.setLocalUser("quest-e2e-a", "QuestAlice", xc::protocol::Platform::Oculus);
    sessionB.setLocalUser("quest-e2e-b", "QuestBob", xc::protocol::Platform::Oculus);

    xc::voice::VoiceConfig cfg;
    cfg.mode = xc::voice::VoiceMode::LobbyCode;
    cfg.channelCode = lobbyCode;
    cfg.serverUrl = "https://xcbsmp.xcrafttm.dev";
    cfg.vadThreshold = 0.01f;
    cfg.masterVolume = 1.0f;
    cfg.micGain = 1.0f;
    cfg.startMuted = false;

    sessionA.updateConfig(cfg);
    sessionB.updateConfig(cfg);

    assert(sessionA.start());
    assert(sessionB.start());

    // 1. Wait until both sessions are connected, inChannel, and see each other.
    auto connectDeadline = std::chrono::steady_clock::now() + std::chrono::seconds(10);
    bool bothReady = false;
    int32_t alicePeerId = 0;
    while (std::chrono::steady_clock::now() < connectDeadline) {
        auto snapA = sessionA.statusSnapshot();
        auto snapB = sessionB.statusSnapshot();
        if (snapA.connected && snapA.inChannel && snapB.connected && snapB.inChannel &&
            snapA.peers.size() >= 2 && snapB.peers.size() >= 2) {
            alicePeerId = snapA.localPeerId;
            std::cout << "  Connected! Alice peerId=" << snapA.localPeerId
                      << " (rtt=" << snapA.rttMs << "ms), Bob peerId=" << snapB.localPeerId
                      << " (rtt=" << snapB.rttMs << "ms), peers=" << snapB.peers.size() << "\n";
            bothReady = true;
            break;
        }
        std::this_thread::sleep_for(std::chrono::milliseconds(25));
    }
    assert(bothReady);
    assert(alicePeerId > 0);

    // 2. Session A injects 440 Hz PCM sine frames into its mock input buffer.
    constexpr std::size_t kSendFrames = 10;  // 200 ms of 440 Hz tone
    const auto sinePcm = makeSineWave(kSendFrames * xc::voice::kFrameSamples, 440.0, 0.45f);
    for (std::size_t f = 0; f < kSendFrames; ++f) {
        const std::size_t pushed = rawMockA->injectCapturedSamples(
            sinePcm.data() + f * xc::voice::kFrameSamples,
            xc::voice::kFrameSamples);
        assert(pushed == xc::voice::kFrameSamples);
        std::this_thread::sleep_for(std::chrono::milliseconds(20));
    }

    // 3. Wait until Session B receives decoded Opus audio AND reports Session A as isSpeaking == true!
    auto audioDeadline = std::chrono::steady_clock::now() + std::chrono::seconds(5);
    bool sawAliceSpeaking = false;
    std::vector<float> receivedPcm;
    std::array<float, xc::voice::kFrameSamples> pullBuf{};

    while (std::chrono::steady_clock::now() < audioDeadline) {
        auto snapB = sessionB.statusSnapshot();
        for (const auto& peer : snapB.peers) {
            if (peer.peerId == alicePeerId && peer.isSpeaking) {
                sawAliceSpeaking = true;
            }
        }
        while (rawMockB->availablePlaybackSamples() >= pullBuf.size()) {
            const std::size_t got = rawMockB->readPlaybackSamples(pullBuf.data(), pullBuf.size());
            receivedPcm.insert(receivedPcm.end(), pullBuf.begin(), pullBuf.begin() + static_cast<std::ptrdiff_t>(got));
        }
        if (sawAliceSpeaking && receivedPcm.size() >= static_cast<std::size_t>(xc::voice::kFrameSamples) * 3) {
            break;
        }
        std::this_thread::sleep_for(std::chrono::milliseconds(15));
    }

    // Drain any remaining playback samples.
    while (rawMockB->availablePlaybackSamples() > 0) {
        const std::size_t got = rawMockB->readPlaybackSamples(pullBuf.data(), pullBuf.size());
        if (got == 0) break;
        receivedPcm.insert(receivedPcm.end(), pullBuf.begin(), pullBuf.begin() + static_cast<std::ptrdiff_t>(got));
    }

    const float rxRms = computeRms(receivedPcm.data(), receivedPcm.size());
    std::cout << "  Bob received " << receivedPcm.size() << " decoded PCM samples, RMS=" << rxRms
              << ", sawAliceSpeaking=" << (sawAliceSpeaking ? "true" : "false") << "\n";
    assert(sawAliceSpeaking);
    assert(receivedPcm.size() >= static_cast<std::size_t>(xc::voice::kFrameSamples));
    assert(rxRms > 0.05f);

    // Verify all output samples are strictly bounded by soft-clipper in [-1, 1].
    for (float s : receivedPcm) {
        assert(s >= -1.0f && s <= 1.0f);
    }

    // 4. Verify mute state propagation: Alice mutes -> Bob sees Alice isMuted == true.
    sessionA.setMuted(true);
    auto muteDeadline = std::chrono::steady_clock::now() + std::chrono::seconds(3);
    bool bobSawAliceMuted = false;
    while (std::chrono::steady_clock::now() < muteDeadline) {
        auto snapB = sessionB.statusSnapshot();
        for (const auto& peer : snapB.peers) {
            if (peer.peerId == alicePeerId && peer.isMuted) {
                bobSawAliceMuted = true;
                break;
            }
        }
        if (bobSawAliceMuted) break;
        std::this_thread::sleep_for(std::chrono::milliseconds(20));
    }
    assert(bobSawAliceMuted);
    std::cout << "  Mute propagation Alice -> Bob verified!\n";

    // 5. Clean RAII shutdown.
    sessionA.stop();
    sessionB.stop();
    assert(!sessionA.isRunning());
    assert(!sessionB.isRunning());
    std::cout << "  PASS\n";
}

}  // namespace

int main(int argc, char** argv) {
    testRingBuffer();
    testVoiceConfig();
    testCleanup();
    testOpusCodec();
    testPermissionDeniedGraceful();
    if (argc == 2 && std::string(argv[1]) == "--live") testLiveE2eVoiceSessions();
    std::cout << "ALL REQUESTED XC.VOICE TESTS PASSED (ASan + UBSan)\n";
    return 0;
}
