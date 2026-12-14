#include <atomic>
#include <chrono>
#include <exception>
#include <functional>
#include <memory>
#include <string>
#include <thread>
#include <variant>
#include <vector>

#ifdef XC_BS_1_45_3
#include "OculusStudios/Platform/Core/IPlatform.hpp"
#include "OculusStudios/Platform/Core/IPlatformUser.hpp"
#else
#include "GlobalNamespace/IPlatformUserModel.hpp"
#include "GlobalNamespace/UserInfo.hpp"
#include "System/Threading/CancellationToken.hpp"
#include "System/Threading/Tasks/Task_1.hpp"
#include "web-utils/shared/WebUtils.hpp"
#endif
#include "GlobalNamespace/PlatformLeaderboardsModel.hpp"
#include "UnityEngine/Resources.hpp"
#include "bsml/shared/BSML.hpp"
#include "bsml/shared/BSML/MainThreadScheduler.hpp"
#include "bsml/shared/Helpers/getters.hpp"
#include "custom-types/shared/register.hpp"
#include "paper2_scotland2/shared/logger.hpp"
#include "scotland2/shared/modloader.h"

#include "quest/bs_compat.hpp"
#include "quest/dev_harness.hpp"
#include "quest/multiplayer_bridge.hpp"
#include "quest/qounters_integration.hpp"
#include "quest/server_health.hpp"
#include "quest/ui/bsml_helpers.hpp"
#include "quest/ui/xc_native_lobby.hpp"
#include "quest/ui/xc_ui_kit.hpp"
#include "quest/ui/xc_views.hpp"
#include "quest/voice_bridge.hpp"
#include "quest/web_utils_http.hpp"
#include "xc/core/config.hpp"
#include "xc/core/enet_client.hpp"
#include "xc/core/runtime.hpp"
#include "xc/multiplayer/rest_client.hpp"
#include "xc/protocol/serializer.hpp"

namespace {

constexpr auto Logger = Paper::ConstLoggerContext("XC.Core");

modloader::ModInfo gModInfo{MOD_ID, VERSION, 0};

std::atomic<bool> gHttpCheckRunning{false};
std::atomic<bool> gUdpCheckRunning{false};
bool gPostBootScheduled = false;
bool gTickRunning = false;
bool gIdentityResolved = false;
bool gIdentityCheckInFlight = false;
int gIdentityRetriesRemaining = 5;

std::string makeConfigPath() {
    auto appId = modloader::get_application_id();
    if (appId.empty()) {
        appId = "com.beatgames.beatsaber";
    }
    return "/sdcard/ModData/" + appId + "/Configs/XC.Core.json";
}

void runHttpStatusCheck(std::function<void(std::string)> onResult) {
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

#ifdef XC_BS_1_45_3
    std::thread([url, onResult = std::move(onResult)]() mutable {
        std::string summary;
        try {
            auto http = xc::quest::createWebUtilsHttpTransport();
            if (!http) {
                summary = "REST error: HTTP transport unavailable";
            } else {
                auto response = http->getText(url, 8);
                if (response.isSuccess()) {
                    std::string body = response.body;
                    if (body.size() > 110) {
                        body.resize(110);
                        body += "...";
                    }
                    summary = "REST OK (" + std::to_string(response.statusCode) + "): " + body;
                    Logger.info("XC server status OK ({}): {}", response.statusCode, body);
                } else {
                    summary = "REST FAIL (http=" + std::to_string(response.statusCode) +
                              ", err=" + response.error + ")";
                    Logger.warn("XC server status failed for {}: http={} err={}",
                                url, response.statusCode, response.error);
                }
            }
        } catch (const std::exception& e) {
            Logger.error("Exception in HTTP status check: {}", e.what());
            summary = "REST error: internal exception";
        } catch (...) {
            summary = "REST error: unknown exception";
        }
        gHttpCheckRunning.store(false, std::memory_order_release);
        if (onResult) {
            BSML::MainThreadScheduler::Schedule([cb = std::move(onResult), msg = std::move(summary)]() {
                try {
                    cb(msg);
                } catch (...) {
                }
            });
        }
    }).detach();
#else
    WebUtils::URLOptions opts(url);
    opts.timeOut = 8;

    WebUtils::GetAsync<WebUtils::StringResponse>(opts, [url, onResult = std::move(onResult)](WebUtils::StringResponse response) mutable {
        std::string summary;
        try {
            if (response.IsSuccessful() && response.responseData.has_value()) {
                std::string body = response.responseData.value();
                if (body.size() > 110) {
                    body.resize(110);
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
        } catch (const std::exception& e) {
            Logger.error("Exception in HTTP status callback: {}", e.what());
            summary = "REST error: internal exception";
        } catch (...) {
            summary = "REST error: unknown exception";
        }
        gHttpCheckRunning.store(false, std::memory_order_release);
        if (onResult) {
            BSML::MainThreadScheduler::Schedule([cb = std::move(onResult), msg = std::move(summary)]() {
                try {
                    cb(msg);
                } catch (...) {
                }
            });
        }
    });
#endif
}

void runUdpEnetCheck(std::function<void(std::string)> onResult) {
    bool expected = false;
    if (!gUdpCheckRunning.compare_exchange_strong(expected, true)) {
        return;
    }

    auto cfg = xc::core::Runtime::instance().configSnapshot();
    xc::core::ParsedServerUrl parsed;
    if (!xc::core::parseServerUrl(cfg.serverUrl, parsed)) {
        gUdpCheckRunning.store(false, std::memory_order_release);
        if (onResult) onResult("ENet UDP: invalid ServerUrl");
        return;
    }

    std::thread([host = parsed.host, serverUrl = cfg.serverUrl, onResult = std::move(onResult)]() mutable {
        std::string result = "ENet UDP: timeout";
        try {
            xc::core::EnetClient client;
            xc::multiplayer::RestClient api(xc::quest::createWebUtilsHttpTransport());
            const auto status = api.getStatus(serverUrl);
            if (!status || !status.value.udpPort) {
                result = "ENet UDP: cannot read port from /status";
            } else if (status.value.protocolVersion != static_cast<int>(xc::protocol::ProtocolInfo::kProtocolVersion)) {
                result = "ENet UDP: incompatible protocol";
            } else if (!client.connect(host, status.value.udpPort, xc::core::EnetClient::kDefaultMagic)) {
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
                            hello.userId = "quest-probe-" + std::to_string(xc::multiplayer::MultiplayerSession::nowMonoMs());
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
                                result = "ENet OK (server=" + w->serverVersion +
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
        } catch (const std::exception& e) {
            Logger.error("Exception in ENet check: {}", e.what());
            result = "ENet UDP exception";
        } catch (...) {
            result = "ENet UDP unknown exception";
        }
        gUdpCheckRunning.store(false, std::memory_order_release);
        if (onResult) {
            BSML::MainThreadScheduler::Schedule([cb = std::move(onResult), msg = std::move(result)]() {
                try {
                    cb(msg);
                } catch (...) {
                }
            });
        }
    }).detach();
}

#ifdef XC_BS_1_45_3
OculusStudios::Platform::Core::IPlatform* findPlatform() noexcept {
    try {
        if (auto* container = BSML::Helpers::GetDiContainer()) {
            if (auto* p = container->TryResolve<OculusStudios::Platform::Core::IPlatform*>()) {
                Logger.info("Found IPlatform via Zenject DiContainer");
                return p;
            }
        }
        auto models = UnityEngine::Resources::FindObjectsOfTypeAll<GlobalNamespace::PlatformLeaderboardsModel*>();
        if (models) {
            for (int i = 0; i < models.size(); ++i) {
                auto* lm = models[i];
                if (lm && lm->_platform) {
                    Logger.info("Found IPlatform via PlatformLeaderboardsModel");
                    return lm->_platform;
                }
            }
        }
    } catch (const std::exception& e) {
        Logger.warn("findPlatform exception: {}", e.what());
    } catch (...) {
    }
    return nullptr;
}

void resolveQuestUserIdentityAsync() noexcept {
    try {
        if (gIdentityResolved || gIdentityCheckInFlight) return;

        auto* platform = findPlatform();
        auto* user = platform ? platform->get_user() : nullptr;
        if (!user) {
            if (gIdentityRetriesRemaining > 0) {
                --gIdentityRetriesRemaining;
                Logger.info("IPlatform/IPlatformUser not ready yet; scheduling retry ({} left)", gIdentityRetriesRemaining);
                BSML::MainThreadScheduler::ScheduleAfterTime(2.0f, []() {
                    resolveQuestUserIdentityAsync();
                });
            }
            return;
        }

        uint64_t rawId = user->get_userId();
        StringW rawName = user->get_displayName();
        std::string uid = rawId != 0 ? std::to_string(rawId) : "";
        std::string name = rawName ? static_cast<std::string>(rawName) : "";
        if (!name.empty()) {
            gIdentityResolved = true;
            Logger.info("Resolved Quest IPlatformUser: name='{}' id='{}'", name, uid);
            xc::quest::VoiceBridge::instance().setLocalUser(uid, name);
            xc::quest::MultiplayerBridge::instance().setLocalUser(uid, name);
            xc::quest::ui::refreshActiveViews();
            return;
        }

        if (gIdentityRetriesRemaining > 0) {
            --gIdentityRetriesRemaining;
            Logger.info("IPlatformUser displayName empty; scheduling retry ({} left)", gIdentityRetriesRemaining);
            BSML::MainThreadScheduler::ScheduleAfterTime(2.0f, []() {
                resolveQuestUserIdentityAsync();
            });
        }
    } catch (const std::exception& e) {
        Logger.warn("resolveQuestUserIdentityAsync exception: {}", e.what());
    } catch (...) {
    }
}
#else
GlobalNamespace::IPlatformUserModel* findPlatformUserModel() noexcept {
    try {
        if (auto* container = BSML::Helpers::GetDiContainer()) {
            if (auto* m = container->TryResolve<GlobalNamespace::IPlatformUserModel*>()) {
                Logger.info("Found IPlatformUserModel via Zenject DiContainer");
                return m;
            }
        }
        auto models = UnityEngine::Resources::FindObjectsOfTypeAll<GlobalNamespace::PlatformLeaderboardsModel*>();
        if (models) {
            for (int i = 0; i < models.size(); ++i) {
                auto* lm = models[i];
                if (lm && lm->_platformUserModel) {
                    Logger.info("Found IPlatformUserModel via PlatformLeaderboardsModel");
                    return lm->_platformUserModel;
                }
            }
        }
    } catch (const std::exception& e) {
        Logger.warn("findPlatformUserModel exception: {}", e.what());
    } catch (...) {
    }
    return nullptr;
}

void resolveQuestUserIdentityAsync() noexcept {
    try {
        if (gIdentityResolved || gIdentityCheckInFlight) return;

        auto* userModel = findPlatformUserModel();
        if (!userModel) {
            if (gIdentityRetriesRemaining > 0) {
                --gIdentityRetriesRemaining;
                Logger.info("IPlatformUserModel not ready yet; scheduling retry ({} left)", gIdentityRetriesRemaining);
                BSML::MainThreadScheduler::ScheduleAfterTime(2.0f, []() {
                    resolveQuestUserIdentityAsync();
                });
            }
            return;
        }

        auto* task = userModel->GetUserInfo(System::Threading::CancellationToken::get_None());
        if (!task) {
            Logger.warn("IPlatformUserModel::GetUserInfo returned null task");
            return;
        }

        gIdentityCheckInFlight = true;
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
                gIdentityCheckInFlight = false;
                try {
                    if (!safeTask || !safeTask->isHandleValid() || !safeTask->ptr()) return;
                    auto* t = safeTask->ptr();
                    if (t->get_IsCompletedSuccessfully()) {
                        auto* info = t->get_Result();
                        if (info) {
                            std::string uid = info->platformUserId ? static_cast<std::string>(info->platformUserId) : "";
                            std::string name = info->userName ? static_cast<std::string>(info->userName) : "";
                            if (!name.empty()) {
                                gIdentityResolved = true;
                                Logger.info("Resolved Quest UserInfo: name='{}' id='{}'", name, uid);
                                xc::quest::VoiceBridge::instance().setLocalUser(uid, name);
                                xc::quest::MultiplayerBridge::instance().setLocalUser(uid, name);
                                xc::quest::ui::refreshActiveViews();
                                return;
                            }
                        }
                    }
                    Logger.warn("Quest UserInfo task completed without valid name");
                } catch (const std::exception& e) {
                    Logger.warn("Failed reading Quest UserInfo: {}", e.what());
                } catch (...) {
                }
            });
    } catch (const std::exception& e) {
        gIdentityCheckInFlight = false;
        Logger.warn("resolveQuestUserIdentityAsync exception: {}", e.what());
    } catch (...) {
        gIdentityCheckInFlight = false;
    }
}
#endif

void startPostBootSubsystems() noexcept {
    try {
        Logger.info("XC.Core post-boot initialization starting on Unity main thread");

        // Until the platform user is resolved there is no id at all: the server treats an empty id as
        // "not unique" and never displaces, reclaims host for or bans another player on it. (A fixed
        // placeholder id made two such headsets replace each other.)
        std::string fallbackId;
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
                        xc::quest::ServerHealthMonitor::instance().tickMainThread();
                        xc::quest::VoiceBridge::instance().tickMainThread();
                        xc::quest::MultiplayerBridge::instance().tickMainThread();
                        xc::quest::ui::tickUiMainThread();
                        xc::quest::tickDevHarness();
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

}  // namespace

extern "C" __attribute__((visibility("default"))) void setup(CModInfo* info) {
    try {
        *info = gModInfo.to_c();
        Paper::Logger::RegisterFileContextId(Logger.tag);
        Paper::Logger::RegisterFileContextId(xc::quest::ui::UiLog.tag);
        Logger.info("XC.Core v{} setup starting (Quest {})", VERSION, XC_GAME_VERSION);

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
        custom_types::Register::AutoRegister();
        BSML::Init();

        // Install gameplay-only multiplayer hooks + ServerPlayerList guard hooks
        // (100% pass-through outside XC MP rounds / XC lobby).
        xc::quest::MultiplayerBridge::instance().installGameplayHooks();
        xc::quest::ui::NativeLobbyUi::instance().installHooks();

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

        // Initialize XC.UI theme from persisted CoreConfig & keep it live-reactive.
        auto initCfg = xc::core::Runtime::instance().configSnapshot();
        xc::quest::ui::XcTheme::setTheme(initCfg.uiTheme);
        xc::quest::ServerHealthMonitor::instance().setTargetUrl(initCfg.serverUrl);
        xc::core::Runtime::instance().addThemeListener([](const std::string& themeKey) {
            xc::core::Runtime::instance().postToMainThread([themeKey]() {
                xc::quest::ui::XcTheme::setTheme(themeKey);
            });
        });

        // Register modules (NO threads or network I/O started here!).
        const std::string& cfgDir = xc::core::Runtime::instance().configDirectory();
        xc::quest::VoiceBridge::instance().registerModule(cfgDir);
        xc::quest::MultiplayerBridge::instance().registerModule(cfgDir);

        // Optional: offer the live ranking to Qounters++ as a counter. Does nothing without it.
        xc::quest::QountersIntegration::instance().attach([](bool preview) {
            return xc::quest::MultiplayerBridge::instance().qountersLiveRankingText(preview);
        });

        xc::quest::ui::setRetryIdentityCallback([]() {
            if (!gIdentityResolved) {
                gIdentityRetriesRemaining = std::max(gIdentityRetriesRemaining, 1);
                resolveQuestUserIdentityAsync();
            }
        });
        xc::quest::ui::setProbesCallbacks(
            [](std::function<void(std::string)> cb) { runHttpStatusCheck(std::move(cb)); },
            [](std::function<void(std::string)> cb) { runUdpEnetCheck(std::move(cb)); });

        BSML::Events::onGameDidRestart += []() {
            xc::quest::ServerHealthMonitor::instance().reset();
            xc::quest::ui::resetAllUiHandles();
            xc::quest::ui::resetXcUiKit();
            xc::quest::VoiceBridge::instance().onGameDidRestart();
            xc::quest::MultiplayerBridge::instance().onGameDidRestart();
        };

        // Single clean "XC" Main Menu button (matching PC!) + Mod Settings entry.
        BSML::Register::RegisterMainMenu<XCQuestUI::XcMainFlowCoordinator*>(
            "XC",
            "XC Multiplayer & Voice Chat");

        BSML::Register::RegisterSettingsMenu<XCQuestUI::XcMainFlowCoordinator*>("XC");

        // Strictly defer starting background threads / network / audio until Unity main loop is running!
        if (!gPostBootScheduled) {
            gPostBootScheduled = true;
            BSML::MainThreadScheduler::ScheduleAfterTime(2.5f, []() {
                startPostBootSubsystems();
            });
        }

        Logger.info("XC.Core v{} late_load complete (modules=XC.Voice,XC.Multiplayer; native lobby UI; 4 gameplay hooks)", VERSION);
    } catch (const std::exception& e) {
        Logger.error("XC.Core late_load exception: {}", e.what());
    } catch (...) {
        Logger.error("XC.Core late_load unknown exception");
    }
}
