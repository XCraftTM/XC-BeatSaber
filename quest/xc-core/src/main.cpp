#include <atomic>
#include <chrono>
#include <exception>
#include <memory>
#include <string>
#include <thread>
#include <variant>
#include <vector>

#include "GlobalNamespace/IPlatformUserModel.hpp"
#include "GlobalNamespace/UserInfo.hpp"
#include "System/Threading/CancellationToken.hpp"
#include "System/Threading/Tasks/Task_1.hpp"
#include "beatsaber-hook/shared/utils/typedefs-wrappers.hpp"
#include "bsml/shared/BSML-Lite.hpp"
#include "bsml/shared/BSML.hpp"
#include "bsml/shared/BSML/MainThreadScheduler.hpp"
#include "bsml/shared/Helpers/getters.hpp"
#include "custom-types/shared/register.hpp"
#include "paper2_scotland2/shared/logger.hpp"
#include "scotland2/shared/modloader.h"
#include "web-utils/shared/WebUtils.hpp"

#include "quest/multiplayer_bridge.hpp"
#include "quest/voice_bridge.hpp"
#include "xc/core/config.hpp"
#include "xc/core/enet_client.hpp"
#include "xc/core/runtime.hpp"
#include "xc/protocol/serializer.hpp"

namespace {

constexpr auto Logger = Paper::ConstLoggerContext("XC.Core");

modloader::ModInfo gModInfo{MOD_ID, VERSION, 0};

// Main-thread-only Unity references (ALWAYS check isAlive(), reset onGameDidRestart!).
SafePtrUnity<HMUI::CurvedTextMeshPro> gStatusText;
SafePtrUnity<HMUI::CurvedTextMeshPro> gUdpText;
SafePtrUnity<HMUI::CurvedTextMeshPro> gModulesText;

std::atomic<bool> gHttpCheckRunning{false};
std::atomic<bool> gUdpCheckRunning{false};
bool gPostBootScheduled = false;
bool gTickRunning = false;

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
        }
    });
}

std::string buildModulesSummary() {
    auto mods = xc::core::Runtime::instance().moduleSnapshots();
    if (mods.empty()) {
        return "Modules: none";
    }
    std::string out;
    for (std::size_t i = 0; i < mods.size(); ++i) {
        if (i > 0) out += "\n";
        out += mods[i].displayName;
        out += mods[i].faulted ? " [FAULT]" : (mods[i].enabled ? " [ON]" : " [OFF]");
        if (!mods[i].statusText.empty()) {
            out += " - " + mods[i].statusText;
        }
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

    Logger.info("Testing ENet UDP handshake to {}:7650", parsed.host);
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
            setMainThreadText(gUdpText, "ENet UDP unknown exception");
        }
        gUdpCheckRunning.store(false, std::memory_order_release);
    }).detach();
}

void resolveQuestUserIdentityAsync() noexcept {
    try {
        auto* container = BSML::Helpers::GetDiContainer();
        if (!container) return;
        auto* userModel = container->TryResolve<GlobalNamespace::IPlatformUserModel*>();
        if (!userModel) return;

        auto* task = userModel->GetUserInfo(System::Threading::CancellationToken::get_None());
        if (!task) return;

        // Safe non-blocking poll on Unity main thread using SafePtr (never blocks main thread!).
        auto safeTask = std::make_shared<SafePtr<System::Threading::Tasks::Task_1<GlobalNamespace::UserInfo*>>>(task);
        BSML::MainThreadScheduler::ScheduleUntil(
            [safeTask]() -> bool {
                try {
                    if (!safeTask || !safeTask->isHandleValid() || !safeTask->ptr()) return true;
                    return safeTask->ptr()->get_IsCompleted();
                } catch (...) {
                    return true;
                }
            },
            [safeTask]() {
                try {
                    if (!safeTask || !safeTask->isHandleValid() || !safeTask->ptr()) return;
                    auto* t = safeTask->ptr();
                    if (t->get_IsCompletedSuccessfully()) {
                        auto* info = t->get_Result();
                        if (info) {
                            std::string uid = info->platformUserId ? static_cast<std::string>(info->platformUserId) : "";
                            std::string name = info->userName ? static_cast<std::string>(info->userName) : "";
                            if (!name.empty()) {
                                Logger.info("Resolved Quest UserInfo: name='{}' id='{}'", name, uid);
                                xc::quest::VoiceBridge::instance().setLocalUser(uid, name);
                                xc::quest::MultiplayerBridge::instance().setLocalUser(uid, name);
                            }
                        }
                    }
                } catch (const std::exception& e) {
                    Logger.warn("Failed reading Quest UserInfo: {}", e.what());
                } catch (...) {
                }
            });
    } catch (const std::exception& e) {
        Logger.warn("resolveQuestUserIdentityAsync exception: {}", e.what());
    } catch (...) {
    }
}

void startPostBootSubsystems() noexcept {
    try {
        Logger.info("XC.Core post-boot initialization starting on Unity main thread");

        std::string fallbackId = "quest-player";
        std::string fallbackName = "QuestPlayer";
        xc::quest::VoiceBridge::instance().startAfterBoot(fallbackId, fallbackName);
        xc::quest::MultiplayerBridge::instance().startAfterBoot(fallbackId, fallbackName);
        resolveQuestUserIdentityAsync();

        if (!gTickRunning) {
            gTickRunning = true;
            BSML::MainThreadScheduler::ScheduleUntil(
                []() -> bool {
                    try {
                        xc::core::Runtime::instance().mainThread().drain(32);
                        xc::quest::VoiceBridge::instance().tickMainThread();
                        xc::quest::MultiplayerBridge::instance().tickMainThread();
                    } catch (const std::exception& e) {
                        Logger.error("Main-thread tick exception: {}", e.what());
                    } catch (...) {
                    }
                    return false;  // Keep ticking safely every frame.
                },
                []() {});
        }

        Logger.info("XC.Core post-boot initialization complete");
    } catch (const std::exception& e) {
        Logger.error("startPostBootSubsystems exception: {}", e.what());
    } catch (...) {
    }
}

void onCoreSettingsViewActivated(HMUI::ViewController* self,
                                 bool firstActivation,
                                 bool /*addedToHierarchy*/,
                                 bool /*screenSystemEnabling*/) {
    try {
        if (!self) return;
        if (firstActivation) {
            auto* scroll = BSML::Lite::CreateScrollableSettingsContainer(self->get_transform());
            auto parent = scroll->get_transform();
            auto cfg = xc::core::Runtime::instance().configSnapshot();

            BSML::Lite::CreateText(parent, "XC Core v" VERSION " (Quest 1.40.8)", 5.0f);

            BSML::Lite::CreateStringSetting(parent, "XC Server URL", cfg.serverUrl, [](StringW val) {
                std::string s = static_cast<std::string>(val);
                if (xc::core::Runtime::instance().updateServerUrl(s)) {
                    Logger.info("Updated XC ServerUrl to {}", s);
                }
            });

            auto mods = xc::core::Runtime::instance().moduleSnapshots();
            for (const auto& m : mods) {
                std::string modId = m.id;
                BSML::Lite::CreateToggle(parent, "Enable " + m.displayName, m.enabled, [modId](bool en) {
                    xc::core::Runtime::instance().setModuleEnabled(modId, en);
                    if (gModulesText.isAlive()) {
                        gModulesText->set_text(buildModulesSummary());
                    }
                });
            }

            gModulesText = BSML::Lite::CreateText(parent, buildModulesSummary(), 3.2f);
            gStatusText = BSML::Lite::CreateText(parent, "REST /status: idle", 3.0f);
            gUdpText = BSML::Lite::CreateText(parent, "ENet UDP: idle", 3.0f);

            auto* buttons = BSML::Lite::CreateHorizontalLayoutGroup(parent);
            buttons->set_spacing(2.5f);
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
        Logger.error("Exception in XC Core Settings DidActivate: {}", e.what());
    } catch (...) {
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
        Logger.info("XC.Core v{} late_load starting (zero game hooks)", VERSION);

        il2cpp_functions::Init();
        custom_types::Register::AutoRegister();
        BSML::Init();

        xc::core::Runtime::instance().setMainThreadDispatcher([](std::function<void()> fn) {
            BSML::MainThreadScheduler::Schedule([cb = std::move(fn)]() {
                try {
                    if (cb) cb();
                } catch (const std::exception& e) {
                    Logger.error("MainThread task exception: {}", e.what());
                } catch (...) {
                }
            });
        });

        // Register modules (NO threads or network I/O started here!).
        const std::string& cfgDir = xc::core::Runtime::instance().configDirectory();
        xc::quest::VoiceBridge::instance().registerModule(cfgDir);
        xc::quest::MultiplayerBridge::instance().registerModule(cfgDir);

        BSML::Events::onGameDidRestart += []() {
            gStatusText = nullptr;
            gUdpText = nullptr;
            gModulesText = nullptr;
            xc::quest::VoiceBridge::instance().onGameDidRestart();
            xc::quest::MultiplayerBridge::instance().onGameDidRestart();
        };

        // Main menu buttons + Mod Settings entry (pure BSML, zero fragile game hooks).
        BSML::Register::RegisterMainMenu(
            "XC Multiplayer",
            "XC Multiplayer",
            "Crossplay ENet Multiplayer (PC & Quest)",
            [](HMUI::ViewController* self, bool firstActivation, bool, bool) {
                xc::quest::MultiplayerBridge::instance().onMultiplayerViewActivated(self, firstActivation);
            });

        BSML::Register::RegisterMainMenu(
            "XC Voice",
            "XC Voice",
            "Standalone Opus Voice Chat (Lobby Code & Multiplayer)",
            [](HMUI::ViewController* self, bool firstActivation, bool, bool) {
                xc::quest::VoiceBridge::instance().onSettingsViewActivated(self, firstActivation);
            });

        BSML::Register::RegisterSettingsMenu(
            "XC Core",
            onCoreSettingsViewActivated,
            false);

        // Strictly defer starting background threads / network / audio until Unity main loop is running!
        if (!gPostBootScheduled) {
            gPostBootScheduled = true;
            BSML::MainThreadScheduler::ScheduleAfterTime(2.5f, []() {
                startPostBootSubsystems();
            });
        }

        Logger.info("XC.Core v{} late_load complete (modules=XC.Voice,XC.Multiplayer; zero hooks)", VERSION);
    } catch (const std::exception& e) {
        Logger.error("XC.Core late_load exception: {}", e.what());
    } catch (...) {
        Logger.error("XC.Core late_load unknown exception");
    }
}
