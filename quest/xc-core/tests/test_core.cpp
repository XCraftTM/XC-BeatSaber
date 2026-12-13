#include <cassert>
#include <chrono>
#include <cstdio>
#include <filesystem>
#include <iostream>
#include <stdexcept>
#include <string>
#include <thread>
#include <variant>
#include <vector>

#include "xc/core/config.hpp"
#include "xc/core/enet_client.hpp"
#include "xc/core/hook_chain.hpp"
#include "xc/core/main_thread_queue.hpp"
#include "xc/core/module.hpp"
#include "xc/protocol/serializer.hpp"

namespace {

class DummyModule final : public xc::core::IXcModule {
public:
    explicit DummyModule(std::string id, bool throwOnEnable = false)
        : id_(std::move(id)), throwOnEnable_(throwOnEnable) {}

    std::string id() const override { return id_; }
    std::string displayName() const override { return "Dummy " + id_; }
    std::string version() const override { return "0.1.0"; }
    std::string description() const override { return "Test module"; }

    void onEnable() override {
        ++enableCount;
        if (throwOnEnable_) {
            throw std::runtime_error("simulated module failure");
        }
    }

    void onDisable() override {
        ++disableCount;
    }

    int enableCount = 0;
    int disableCount = 0;

private:
    std::string id_;
    bool throwOnEnable_ = false;
};

void testConfig() {
    xc::core::ParsedServerUrl p;
    assert(xc::core::parseServerUrl("https://xcbsmp.xcrafttm.dev", p));
    assert(p.scheme == "https");
    assert(p.host == "xcbsmp.xcrafttm.dev");
    assert(p.httpPort == 443);
    assert(!p.hasExplicitPort);

    assert(xc::core::parseServerUrl("http://127.0.0.1:5180/", p));
    assert(p.scheme == "http");
    assert(p.host == "127.0.0.1");
    assert(p.httpPort == 5180);
    assert(p.hasExplicitPort);

    assert(!xc::core::parseServerUrl("", p));
    assert(!xc::core::parseServerUrl("ftp://invalid", p));
    assert(!xc::core::parseServerUrl("https://bad:99999", p));

    std::string tmpPath = "/tmp/xc_core_test_config.json";
    std::error_code ec;
    std::filesystem::remove(tmpPath, ec);

    // Missing file -> safe defaults
    auto defCfg = xc::core::loadCoreConfig(tmpPath);
    assert(defCfg.serverUrl == xc::core::kDefaultServerUrl);
    assert(defCfg.isModuleEnabled("xc-voice"));

    // Save + reload roundtrip
    defCfg.serverUrl = "https://xcbsmp.xcrafttm.dev";
    defCfg.enabledModules["xc-voice"] = false;
    defCfg.enabledModules["xc-multiplayer"] = true;
    assert(xc::core::saveCoreConfig(tmpPath, defCfg));

    auto loaded = xc::core::loadCoreConfig(tmpPath);
    assert(loaded.serverUrl == "https://xcbsmp.xcrafttm.dev");
    assert(!loaded.isModuleEnabled("xc-voice"));
    assert(loaded.isModuleEnabled("xc-multiplayer"));

    // Corrupt file -> safe fallback, never crashes
    {
        std::FILE* f = std::fopen(tmpPath.c_str(), "wb");
        assert(f != nullptr);
        const char* junk = "{{{corrupt json!!!";
        std::fwrite(junk, 1, 18, f);
        std::fclose(f);
    }
    auto recovered = xc::core::loadCoreConfig(tmpPath);
    assert(recovered.serverUrl == xc::core::kDefaultServerUrl);
    std::filesystem::remove(tmpPath, ec);
}

void testMainThreadQueue() {
    xc::core::MainThreadQueue q;
    int ran = 0;
    int errors = 0;

    q.enqueue([&]() { ++ran; });
    q.enqueue([]() { throw std::runtime_error("boom"); });
    q.enqueue([&]() { ++ran; });

    std::size_t count = q.drain(64, [&](const char*) { ++errors; });
    assert(ran == 2);
    assert(count == 2);
    assert(errors == 1);
    assert(q.size() == 0);

    // Bounded capacity check
    for (int i = 0; i < 2500; ++i) {
        q.enqueue([]() {});
    }
    assert(q.size() == xc::core::MainThreadQueue::kMaxPendingItems);
    q.clear();
    assert(q.size() == 0);
}

void testModuleIsolation() {
    xc::core::CoreConfig cfg;
    xc::core::ModuleRegistry reg;

    auto good = std::make_shared<DummyModule>("xc-good", false);
    auto bad = std::make_shared<DummyModule>("xc-bad", true);

    assert(reg.registerModule(good, cfg));
    assert(reg.registerModule(bad, cfg));  // Must isolate exception!
    assert(!reg.registerModule(good, cfg));  // Duplicate rejected

    auto snaps = reg.snapshot();
    assert(snaps.size() == 2);
    assert(snaps[0].enabled && !snaps[0].faulted);
    assert(!snaps[1].enabled && snaps[1].faulted);
    assert(good->enableCount == 1);
    assert(bad->enableCount == 1);

    reg.disableAll();
    assert(good->disableCount == 1);
}

void testInlineHookDetection() {
    using namespace xc::core;
    // An untouched function prologue (stp x29, x30, [sp, #-16]! ...) is not a hook.
    alignas(8) uint32_t plain[6] = {0xa9bf7bfdu, 0x910003fdu, 0x52800000u, 0xa8c17bfdu, 0xd65f03c0u, 0u};
    assert(existingInlineHookTargetSlot(plain) == nullptr);
    assert(existingInlineHookTargetSlot(nullptr) == nullptr);

    // Hook written at an 8-byte aligned address: jump, then the target.
    alignas(8) uint32_t hooked[6] = {kA64LoadX17FromNextLiteral, kA64BranchX17, 0x18b09ad8u, 0x0000007au, 0u, 0u};
    void** slot = existingInlineHookTargetSlot(hooked);
    assert(slot == reinterpret_cast<void**>(hooked + 2));
    assert(reinterpret_cast<uintptr_t>(*slot) == 0x0000007a18b09ad8ull);

    // Hook written at an address that needed the alignment NOP first.
    alignas(8) uint32_t padded[8] = {0u, kA64Nop, kA64LoadX17FromNextLiteral, kA64BranchX17, 0x1cace834u, 0x0000007au, 0u, 0u};
    slot = existingInlineHookTargetSlot(padded + 1);
    assert(slot == reinterpret_cast<void**>(padded + 4));
    assert(reinterpret_cast<uintptr_t>(*slot) == 0x0000007a1cace834ull);

    // The same words at a misaligned place are not the installer's work, and half a pattern is none.
    alignas(8) uint32_t misaligned[6] = {0u, kA64LoadX17FromNextLiteral, kA64BranchX17, 0x18b09ad8u, 0x0000007au, 0u};
    assert(existingInlineHookTargetSlot(misaligned + 1) == nullptr);
    alignas(8) uint32_t half[6] = {kA64LoadX17FromNextLiteral, 0xa9bf7bfdu, 0u, 0u, 0u, 0u};
    assert(existingInlineHookTargetSlot(half) == nullptr);
    std::cout << "inline hook detection ok\n";
}

void testLiveEnetHandshake() {
    xc::core::EnetClient client;
    assert(client.connect("xcbsmp.xcrafttm.dev", 7650));

    xc::protocol::PacketSerializer serializer;
    bool sentHello = false;
    bool gotWelcome = false;
    auto deadline = std::chrono::steady_clock::now() + std::chrono::seconds(6);
    std::vector<xc::core::EnetEvent> events;
    while (!gotWelcome && std::chrono::steady_clock::now() < deadline) {
        events.clear();
        client.drainEvents(events);
        for (const auto& ev : events) {
            if (ev.type == xc::core::EnetEventType::Connected && !sentHello) {
                xc::protocol::HelloPacket hello;
                hello.protocolVersion = xc::protocol::ProtocolInfo::kProtocolVersion;
                hello.modVersion = "0.1.0";
                hello.userId = "native-test";
                hello.userName = "NativeTest";
                hello.platform = xc::protocol::Platform::Oculus;
                auto encoded = serializer.Encode(hello);
                assert(encoded.ok);
                assert(client.send(0, std::move(encoded.value), true, false));
                sentHello = true;
            } else if (ev.type == xc::core::EnetEventType::PacketReceived) {
                auto decoded = serializer.Decode(ev.payload);
                assert(decoded.ok);
                if (const auto* w = std::get_if<xc::protocol::WelcomePacket>(&decoded.value)) {
                    assert(w->playerId > 0);
                    assert(!w->serverVersion.empty());
                    std::cout << "Live ENet Hello->Welcome OK (server=" << w->serverVersion
                              << ", playerId=" << w->playerId
                              << ", rtt=" << client.roundTripTimeMs() << " ms)\n";
                    gotWelcome = true;
                    break;
                }
            } else if (ev.type == xc::core::EnetEventType::Error) {
                std::cerr << "ENet error: " << ev.message << "\n";
                assert(false);
            }
        }
        std::this_thread::sleep_for(std::chrono::milliseconds(15));
    }
    assert(gotWelcome);
    client.disconnect();
    assert(!client.isConnected());
    assert(!client.isRunning());
}

}  // namespace

int main(int argc, char** argv) {
    testConfig();
    testMainThreadQueue();
    testModuleIsolation();
    testInlineHookDetection();
    if (argc == 2 && std::string(argv[1]) == "--live") testLiveEnetHandshake();
    std::cout << "ALL XC.CORE NATIVE TESTS PASSED (ASan + UBSan)\n";
    return 0;
}
