#include <atomic>
#include <chrono>
#include <exception>
#include <memory>
#include <string>
#include <thread>
#include <variant>
#include <vector>

#include "beatsaber-hook/shared/utils/typedefs-wrappers.hpp"
#include "bsml/shared/BSML-Lite.hpp"
#include "bsml/shared/BSML.hpp"
#include "bsml/shared/BSML/MainThreadScheduler.hpp"
#include "paper2_scotland2/shared/logger.hpp"
#include "scotland2/shared/modloader.h"
#include "web-utils/shared/WebUtils.hpp"

#include "xc/core/config.hpp"
#include "xc/core/enet_client.hpp"
#include "xc/core/runtime.hpp"
#include "xc/protocol/serializer.hpp"

namespace {

constexpr auto Logger = Paper::ConstLoggerContext("XC.Core");

modloader::ModInfo gModInfo{MOD_ID, VERSION, 0};

// Unity UI references are ONLY touched on the Unity main thread and ALWAYS checked with isAlive().
SafePtrUnity<HMUI::CurvedTextMeshPro> gStatusText;
SafePtrUnity<HMUI::CurvedTextMeshPro> gUdpText;
SafePtrUnity<HMUI::CurvedTextMeshPro> gModulesText;

std::atomic<bool> gHttpCheckRunning{false};
std::atomic<bool> gUdpCheckRunning{false};

std::string makeConfigPath() {
    auto appId = modloader::get_application_id();
    if (appId.empty()) {
        appId = "com.beatgames.beatsaber";
    }
    return "/sdcard/ModData/" + appId + "/Configs/XC.Core.json";
}

void setMainThreadText(SafePtrUnity<HMUI::CurvedTextMeshPro>& target, std::string text) {
    BSML::MainThreadScheduler::Schedule([&target, msg = std::move(text)]() {
        try {
            if (target.isAlive()) {
                target->set_text(msg);
            }
        } catch (const std::exception& e) {
            Logger.error("Failed updating UI text: {}", e.what());
        } catch (...) {
            Logger.error("Unknown error updating UI text");
        }
    });
}

std::string buildModulesSummary() {
    auto mods = xc::core::Runtime::instance().moduleSnapshots();
    if (mods.empty()) {
        return "Modules: none registered yet (xc-core ready)";
    }
    std::string out = "Modules: ";
    for (std::size_t i = 0; i < mods.size(); ++i) {
        if (i > 0) out += " | ";
        out += mods[i].displayName;
        out += mods[i].faulted ? " [FAULT]" : (mods[i].enabled ? " [ON]" : " [OFF]");
    }
    return out;
}

void runHttpStatusCheck() {
    bool expected = false;
    if (!gHttpCheckRunning.compare_exchange_strong(expected, true)) {
        return;
    }

    auto cfg = xc::core::Runtime::instance().configSnapshot();
    std::string url = cfg.serverUrl;
    while (!url.empty() && url.back() == '/') {
        url.pop_back();
    }
    url += "/status";

    Logger.info("Checking XC server status at {}", url);
    setMainThreadText(gStatusText, "REST /status: checking...");

    WebUtils::URLOptions opts(url);
    opts.timeOut = 8;

    WebUtils::GetAsync<WebUtils::StringResponse>(opts, [url](WebUtils::StringResponse response) {
        try {
            std::string summary;
            if (response.IsSuccessful() && response.responseData.has_value()) {
                std::string body = response.responseData.value();
                if (body.size() > 140) {
                    body.resize(140);
                    body += "...";
                }
                summary = "REST OK (" + std::to_string(response.httpCode) + "): " + body;
                Logger.info("XC server status OK ({}): {}", response.httpCode, body);
            } else {
                summary = "REST FAIL (http=" + std::to_string(response.httpCode) +
                          ", curl=" + std::to_string(response.curlStatus) + ")";
                Logger.warn("XC server status failed for {}: http={} curl={}",
                            url, response.httpCode, response.curlStatus);
            }
            setMainThreadText(gStatusText, std::move(summary));
        } catch (const std::exception& e) {
            Logger.error("Exception in HTTP status callback: {}", e.what());
            setMainThreadText(gStatusText, "REST error: internal exception");
        } catch (...) {
            Logger.error("Unknown exception in HTTP status callback");
            setMainThreadText(gStatusText, "REST error: unknown exception");
        }
        gHttpCheckRunning.store(false, std::memory_order_release);
    });
}

void runUdpEnetCheck() {
    bool expected = false;
    if (!gUdpCheckRunning.compare_exchange_strong(expected, true)) {
        return;
    }

    auto cfg = xc::core::Runtime::instance().configSnapshot();
    xc::core::ParsedServerUrl parsed;
    if (!xc::core::parseServerUrl(cfg.serverUrl, parsed)) {
        setMainThreadText(gUdpText, "ENet UDP: invalid ServerUrl");
        gUdpCheckRunning.store(false, std::memory_order_release);
        return;
    }

    Logger.info("Testing ENet UDP connect to {}:7650", parsed.host);
    setMainThreadText(gUdpText, "ENet UDP: connecting to " + parsed.host + ":7650...");

    std::thread([host = parsed.host]() {
        try {
            xc::core::EnetClient client;
            std::string result = "ENet UDP: timeout";

            if (!client.connect(host, 7650, xc::core::EnetClient::kDefaultMagic)) {
                result = "ENet UDP: failed to start worker";
            } else {
                auto deadline = std::chrono::steady_clock::now() + std::chrono::seconds(6);
                bool done = false;
                bool sentHello = false;
                xc::protocol::PacketSerializer serializer;
                std::vector<xc::core::EnetEvent> events;
                while (!done && std::chrono::steady_clock::now() < deadline) {
                    events.clear();
                    client.drainEvents(events);
                    for (const auto& ev : events) {
                        if (ev.type == xc::core::EnetEventType::Connected && !sentHello) {
                            xc::protocol::HelloPacket hello;
                            hello.protocolVersion = xc::protocol::ProtocolInfo::kProtocolVersion;
                            hello.modVersion = VERSION;
                            hello.userId = "quest-probe";
                            hello.userName = "QuestProbe";
                            hello.platform = xc::protocol::Platform::Oculus;
                            hello.capabilities.push_back("XC.Core");
                            auto encoded = serializer.Encode(hello);
                            if (encoded) {
                                client.send(0, std::move(encoded.value), true, false);
                                sentHello = true;
                            } else {
                                result = "ENet UDP encode error: " + encoded.error;
                                done = true;
                                break;
                            }
                        } else if (ev.type == xc::core::EnetEventType::PacketReceived) {
                            auto decoded = serializer.Decode(ev.payload);
                            if (!decoded) {
                                result = "ENet UDP decode error: " + decoded.error;
                                done = true;
                                break;
                            }
                            if (const auto* w = std::get_if<xc::protocol::WelcomePacket>(&decoded.value)) {
                                result = "ENet Handshake OK (server=" + w->serverVersion +
                                         ", playerId=" + std::to_string(w->playerId) +
                                         ", rtt=" + std::to_string(client.roundTripTimeMs()) + " ms)";
                                done = true;
                                break;
                            }
                            if (const auto* err = std::get_if<xc::protocol::ErrorPacket>(&decoded.value)) {
                                result = "ENet Server Error: " + err->message;
                                done = true;
                                break;
                            }
                        } else if (ev.type == xc::core::EnetEventType::Error) {
                            result = "ENet UDP ERROR: " + ev.message;
                            done = true;
                            break;
                        } else if (ev.type == xc::core::EnetEventType::Disconnected) {
                            result = "ENet UDP disconnected before Welcome";
                            done = true;
                            break;
                        }
                    }
                    if (!done) {
                        std::this_thread::sleep_for(std::chrono::milliseconds(20));
                    }
                }
                client.disconnect();
            }

            Logger.info("{}", result);
            setMainThreadText(gUdpText, std::move(result));
        } catch (const std::exception& e) {
            Logger.error("Exception in ENet check: {}", e.what());
            setMainThreadText(gUdpText, "ENet UDP exception");
        } catch (...) {
            Logger.error("Unknown exception in ENet check");
            setMainThreadText(gUdpText, "ENet UDP unknown exception");
        }
        gUdpCheckRunning.store(false, std::memory_order_release);
    }).detach();
}

void onHubViewActivated(HMUI::ViewController* self, bool firstActivation, bool /*addedToHierarchy*/, bool /*screenSystemEnabling*/) {
    try {
        if (!self) {
            return;
        }
        if (firstActivation) {
            auto* container = BSML::Lite::CreateVerticalLayoutGroup(self->get_transform());
            container->set_spacing(2.5f);

            auto cfg = xc::core::Runtime::instance().configSnapshot();

            BSML::Lite::CreateText(container->get_transform(), "XC Core v" VERSION " (Quest 1.40.8)", 5.5f);
            BSML::Lite::CreateText(container->get_transform(), "Server: " + cfg.serverUrl, 3.8f);

            gModulesText = BSML::Lite::CreateText(container->get_transform(), buildModulesSummary(), 3.4f);
            gStatusText = BSML::Lite::CreateText(container->get_transform(), "REST /status: idle", 3.2f);
            gUdpText = BSML::Lite::CreateText(container->get_transform(), "ENet UDP: idle", 3.2f);

            auto* buttons = BSML::Lite::CreateHorizontalLayoutGroup(container->get_transform());
            buttons->set_spacing(3.0f);

            BSML::Lite::CreateUIButton(buttons->get_transform(), "Test REST /status", []() {
                runHttpStatusCheck();
            });
            BSML::Lite::CreateUIButton(buttons->get_transform(), "Test ENet UDP", []() {
                runUdpEnetCheck();
            });
        } else {
            if (gModulesText.isAlive()) {
                gModulesText->set_text(buildModulesSummary());
            }
        }
    } catch (const std::exception& e) {
        Logger.error("Exception in XC Hub DidActivate: {}", e.what());
    } catch (...) {
        Logger.error("Unknown exception in XC Hub DidActivate");
    }
}

}  // namespace

extern "C" __attribute__((visibility("default"))) void setup(CModInfo* info) {
    try {
        *info = gModInfo.to_c();
        Paper::Logger::RegisterFileContextId(Logger.tag);
        Logger.info("XC.Core v{} setup starting (Quest 1.40.8)", VERSION);

        xc::core::Runtime::instance().initialize(makeConfigPath());
        auto cfg = xc::core::Runtime::instance().configSnapshot();
        Logger.info("XC.Core config loaded: serverUrl={}", cfg.serverUrl);
    } catch (const std::exception& e) {
        Logger.error("XC.Core setup exception: {}", e.what());
    } catch (...) {
        Logger.error("XC.Core setup unknown exception");
    }
}

extern "C" __attribute__((visibility("default"))) void late_load() {
    try {
        Logger.info("XC.Core v{} late_load starting", VERSION);

        il2cpp_functions::Init();
        BSML::Init();

        xc::core::Runtime::instance().setMainThreadDispatcher([](std::function<void()> fn) {
            BSML::MainThreadScheduler::Schedule([cb = std::move(fn)]() {
                try {
                    if (cb) cb();
                } catch (const std::exception& e) {
                    Logger.error("MainThread task exception: {}", e.what());
                } catch (...) {
                    Logger.error("MainThread task unknown exception");
                }
            });
        });

        BSML::Events::onGameDidRestart += []() {
            gStatusText = nullptr;
            gUdpText = nullptr;
            gModulesText = nullptr;
        };

        BSML::Register::RegisterMainMenu(
            "XC Core",
            "XC",
            "XC Multiplayer & Voice for Beat Saber",
            onHubViewActivated);

        Logger.info("XC.Core v{} late_load complete (zero hooks installed)", VERSION);
    } catch (const std::exception& e) {
        Logger.error("XC.Core late_load exception: {}", e.what());
    } catch (...) {
        Logger.error("XC.Core late_load unknown exception");
    }
}
