#include "quest/dev_harness.hpp"

#include <chrono>
#include <exception>
#include <filesystem>
#include <fstream>
#include <sstream>
#include <string>
#include <vector>

#include "System/GC.hpp"
#include "UnityEngine/AudioListener.hpp"
#include "UnityEngine/Camera.hpp"
#include "UnityEngine/Resources.hpp"
#include "UnityEngine/CameraClearFlags.hpp"
#include "UnityEngine/Color.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/ImageConversion.hpp"
#include "UnityEngine/Object.hpp"
#include "UnityEngine/Quaternion.hpp"
#include "UnityEngine/Rect.hpp"
#include "UnityEngine/RenderTexture.hpp"
#include "UnityEngine/StereoTargetEyeMask.hpp"
#include "UnityEngine/Texture2D.hpp"
#include "UnityEngine/TextureFormat.hpp"
#include "UnityEngine/Transform.hpp"
#include "UnityEngine/Vector3.hpp"
#include "paper2_scotland2/shared/logger.hpp"

#include "quest/multiplayer_bridge.hpp"
#include "quest/ui/xc_views.hpp"
#include "quest/voice_bridge.hpp"

namespace xc::quest {
namespace {

constexpr auto HLog = Paper::ConstLoggerContext("XC.Harness");

const char* kCmdPath = "/sdcard/ModData/com.beatgames.beatsaber/XC_TestCmd.txt";
const char* kResPath = "/sdcard/ModData/com.beatgames.beatsaber/XC_TestResult.txt";
const char* kShotDir = "/sdcard/ModData/com.beatgames.beatsaber/XC_Shots";

int64_t nowMs() noexcept {
    return std::chrono::duration_cast<std::chrono::milliseconds>(
               std::chrono::steady_clock::now().time_since_epoch())
        .count();
}

int64_t gNextPollMs = 0;

std::string renderVirtualSnapshot(const std::string& view, const std::string& fileName) noexcept {
    try {
        std::error_code ec;
        std::filesystem::create_directories(kShotDir, ec);

        constexpr int kW = 1280;
        constexpr int kH = 720;

        UnityEngine::Vector3 pos(0.0f, 1.55f, 0.0f);
        UnityEngine::Vector3 target(0.0f, 1.45f, 3.0f);
        float fov = 68.0f;

        if (view == "left") {
            pos = UnityEngine::Vector3(0.0f, 1.55f, 0.0f);
            target = UnityEngine::Vector3(-2.6f, 1.45f, 2.2f);
            fov = 68.0f;
        } else if (view == "right") {
            pos = UnityEngine::Vector3(0.0f, 1.55f, 0.0f);
            target = UnityEngine::Vector3(2.6f, 1.45f, 2.2f);
            fov = 68.0f;
        } else if (view == "wide") {
            pos = UnityEngine::Vector3(0.0f, 1.60f, -1.1f);
            target = UnityEngine::Vector3(0.0f, 1.45f, 3.0f);
            fov = 96.0f;
        } else if (view == "hud") {
            pos = UnityEngine::Vector3(0.0f, 1.65f, 0.0f);
            target = UnityEngine::Vector3(-1.35f, 1.65f, 3.2f);
            fov = 80.0f;
        } else if (view == "gameplay") {
            pos = UnityEngine::Vector3(0.0f, 1.70f, 0.0f);
            target = UnityEngine::Vector3(0.0f, 1.60f, 5.0f);
            fov = 82.0f;
            float rx = 0.0f, ry = 0.0f, rz = 0.0f, ryaw = 0.0f;
            if (MultiplayerBridge::instance().spectateRigPose(rx, ry, rz, ryaw)) {
                auto rigRot = UnityEngine::Quaternion::Euler(0.0f, ryaw, 0.0f);
                UnityEngine::Vector3 rigPos(rx, ry, rz);
                auto offsetPos = UnityEngine::Quaternion::op_Multiply(rigRot, pos);
                auto offsetTgt = UnityEngine::Quaternion::op_Multiply(rigRot, target);
                pos = UnityEngine::Vector3(rigPos.x + offsetPos.x, rigPos.y + offsetPos.y, rigPos.z + offsetPos.z);
                target = UnityEngine::Vector3(rigPos.x + offsetTgt.x, rigPos.y + offsetTgt.y, rigPos.z + offsetTgt.z);
            }
        } else if (view == "pause") {
            pos = UnityEngine::Vector3(0.0f, 1.65f, 0.0f);
            target = UnityEngine::Vector3(0.0f, 1.50f, 3.0f);
            fov = 76.0f;
        }

        auto* camGo = UnityEngine::GameObject::New_ctor("XC_HarnessCam");
        if (!camGo) return "Failed to create camera GameObject";
        auto* cam = camGo->AddComponent<UnityEngine::Camera*>();
        if (!cam) {
            UnityEngine::Object::Destroy(camGo);
            return "Failed to add Camera component";
        }

        auto mainCam = UnityEngine::Camera::get_main();
        cam->set_stereoTargetEye(UnityEngine::StereoTargetEyeMask::None);
        cam->set_fieldOfView(fov);
        cam->set_aspect(static_cast<float>(kW) / static_cast<float>(kH));
        cam->set_nearClipPlane(0.05f);
        cam->set_farClipPlane(200.0f);
        if (mainCam) {
            cam->set_cullingMask(mainCam->get_cullingMask() | (1 << 5) | 1);
            cam->set_clearFlags(mainCam->get_clearFlags());
            cam->set_backgroundColor(mainCam->get_backgroundColor());
        } else {
            cam->set_cullingMask(-1);
            cam->set_clearFlags(UnityEngine::CameraClearFlags::SolidColor);
            cam->set_backgroundColor(UnityEngine::Color(0.02f, 0.03f, 0.07f, 1.0f));
        }

        auto tr = camGo->get_transform();
        if (view == "visor" && mainCam) {
            auto mainTr = mainCam->get_transform();
            tr->set_position(mainTr->get_position());
            tr->set_rotation(mainTr->get_rotation());
            cam->set_fieldOfView(mainCam->get_fieldOfView());
        } else {
            tr->set_position(pos);
            tr->LookAt(target);
        }

        auto* rt = UnityEngine::RenderTexture::New_ctor(kW, kH, 24);
        auto prevActive = UnityEngine::RenderTexture::get_active();
        cam->set_targetTexture(rt);
        cam->Render();

        UnityEngine::RenderTexture::set_active(rt);
        auto* tex = UnityEngine::Texture2D::New_ctor(kW, kH, UnityEngine::TextureFormat::RGB24, false);
        tex->ReadPixels(UnityEngine::Rect(0.0f, 0.0f, static_cast<float>(kW), static_cast<float>(kH)), 0, 0);
        tex->Apply();

        UnityEngine::RenderTexture::set_active(prevActive ? prevActive.ptr() : nullptr);
        cam->set_targetTexture(nullptr);

        auto pngBytes = UnityEngine::ImageConversion::EncodeToPNG(tex);
        std::string safeName = fileName.empty() ? (view + ".png") : fileName;
        if (safeName.find(".png") == std::string::npos) safeName += ".png";
        std::string fullPath = std::string(kShotDir) + "/" + safeName;

        std::size_t written = 0;
        if (pngBytes && pngBytes.size() > 0) {
            std::ofstream out(fullPath, std::ios::binary | std::ios::trunc);
            if (out) {
                out.write(reinterpret_cast<const char*>(pngBytes.begin()),
                          static_cast<std::streamsize>(pngBytes.size()));
                written = pngBytes.size();
            }
        }

        UnityEngine::Object::Destroy(tex);
        UnityEngine::Object::Destroy(rt);
        UnityEngine::Object::Destroy(camGo);

        HLog.info("Captured snapshot view={} path={} bytes={}", view, fullPath, written);
        return "OK snap=" + fullPath + " bytes=" + std::to_string(written);
    } catch (const std::exception& e) {
        HLog.error("renderVirtualSnapshot exception: {}", e.what());
        return std::string("ERR snap: ") + e.what();
    } catch (...) {
        return "ERR snap: unknown exception";
    }
}

std::string executeCommand(const std::string& line) noexcept {
    std::istringstream iss(line);
    std::string cmd;
    iss >> cmd;
    if (cmd.empty()) return "EMPTY";

    HLog.info("Executing harness cmd: {}", line);

    if (cmd == "state") {
        return MultiplayerBridge::instance().harnessStateSummary();
    }
    if (cmd == "open_xc") {
        ui::openXcFlowFromMainMenu();
        return "OK open_xc";
    }
    if (cmd == "dismiss_xc") {
        ui::dismissXcFlowToMainMenu();
        return "OK dismiss_xc";
    }
    if (cmd == "open_mp") {
        ui::openXcFlowToPage(ui::XcPage::MpHome);
        return "OK open_mp";
    }
    if (cmd == "open_hub") {
        ui::openXcFlowToPage(ui::XcPage::Hub);
        return "OK open_hub";
    }
    if (cmd == "open_browser") {
        ui::navigateTo(ui::XcPage::MpBrowser);
        return "OK open_browser";
    }
    if (cmd == "open_quickplay") {
        ui::navigateTo(ui::XcPage::MpQuickPlay);
        return "OK open_quickplay";
    }
    if (cmd == "open_voice") {
        ui::navigateTo(ui::XcPage::VoiceSettings);
        return "OK open_voice";
    }
    if (cmd == "open_mp_settings") {
        ui::navigateTo(ui::XcPage::MpSettings);
        return "OK open_mp_settings";
    }
    if (cmd == "settings_tab") {
        int index = -1;
        iss >> index;
        return ui::selectSettingsTab(index) ? "OK settings_tab" : "No XC settings page with that tab is shown";
    }
    if (cmd == "mute") {
        // Silences the whole game for unattended test runs; resets with the next game start.
        std::string mode;
        iss >> mode;
        const bool mute = mode != "off";
        UnityEngine::AudioListener::set_volume(mute ? 0.0f : 1.0f);
        return mute ? "OK mute on" : "OK mute off";
    }
    if (cmd == "spectate_probe") {
        std::string mode;
        int index = 0;
        iss >> mode >> index;
        return MultiplayerBridge::instance().harnessSpectateProbe(mode, index);
    }
    if (cmd == "gc") {
        // The asset garbage collector walks every managed object; a dangling reference crashes here.
        System::GC::Collect();
        UnityEngine::Resources::UnloadUnusedAssets();
        return "OK gc (GC.Collect + Resources.UnloadUnusedAssets)";
    }
    if (cmd == "avatar_probe") {
        std::string mode;
        iss >> mode;
        return MultiplayerBridge::instance().harnessAvatarProbe(mode != "status");
    }
    if (cmd == "create_room") {
        MultiplayerBridge::instance().createRoom();
        return "OK create_room";
    }
    if (cmd == "join_room") {
        std::string code;
        iss >> code;
        if (code.empty()) return "ERR missing code";
        MultiplayerBridge::instance().joinRoom(code);
        return "OK join_room " + code;
    }
    if (cmd == "leave_room") {
        MultiplayerBridge::instance().leaveRoom();
        return "OK leave_room";
    }
    if (cmd == "select_first_song") {
        return MultiplayerBridge::instance().harnessSelectSong(0, true);
    }
    if (cmd == "select_song") {
        int idx = 0;
        int noFail = 1;
        iss >> idx >> noFail;
        return MultiplayerBridge::instance().harnessSelectSong(idx, noFail != 0);
    }
    if (cmd == "select_missing_song") {
        return MultiplayerBridge::instance().harnessSelectMissingSong();
    }
    if (cmd == "select_custom_level") {
        std::string levelId;
        int diff = 2;
        std::string songName;
        iss >> levelId >> diff;
        std::getline(iss, songName);
        while (!songName.empty() && songName.front() == ' ') songName.erase(songName.begin());
        return MultiplayerBridge::instance().harnessSelectCustomLevel(levelId, diff, songName, "");
    }
    if (cmd == "open_song_browser") {
        ui::openNativeSongSelector();
        return "OK open_song_browser";
    }
    if (cmd == "ready") {
        MultiplayerBridge::instance().toggleReady();
        return "OK ready";
    }
    if (cmd == "start_round") {
        MultiplayerBridge::instance().startRound(true);
        return "OK start_round";
    }
    if (cmd == "stop_round") {
        MultiplayerBridge::instance().stopRound();
        return "OK stop_round";
    }
    if (cmd == "pause") {
        return MultiplayerBridge::instance().harnessPause();
    }
    if (cmd == "resume") {
        return MultiplayerBridge::instance().harnessResume();
    }
    if (cmd == "quit_level") {
        return MultiplayerBridge::instance().harnessQuitLevel();
    }
    if (cmd == "join_round") {
        return MultiplayerBridge::instance().harnessJoinRound();
    }
    if (cmd == "spectate") {
        return MultiplayerBridge::instance().harnessSpectate();
    }
    if (cmd == "spectate_next") {
        return MultiplayerBridge::instance().harnessCycleSpectate(1);
    }
    if (cmd == "spectate_prev") {
        return MultiplayerBridge::instance().harnessCycleSpectate(-1);
    }
    if (cmd == "spectate_view") {
        std::string mode;
        iss >> mode;
        return MultiplayerBridge::instance().harnessSetSpectateView(mode);
    }
    if (cmd == "live_ranking") {
        std::string name;
        iss >> name;
        return MultiplayerBridge::instance().harnessSetLiveRanking(name);
    }
    if (cmd == "qounters") {
        std::string mode;
        int anchor = 0;
        iss >> mode >> anchor;
        return MultiplayerBridge::instance().harnessQounters(mode, anchor);
    }
    if (cmd == "spectate_avatars") {
        std::string arg;
        iss >> arg;
        return MultiplayerBridge::instance().harnessSetHideSpectateAvatars(arg);
    }
    if (cmd == "set_rules") {
        std::string csv;
        std::getline(iss, csv);
        while (!csv.empty() && csv.front() == ' ') csv.erase(csv.begin());
        return MultiplayerBridge::instance().harnessSetRules(csv);
    }
    if (cmd == "mods") {
        auto mods = MultiplayerBridge::instance().installedModIds();
        std::ostringstream out;
        out << "mods(" << mods.size() << "):";
        for (std::size_t i = 0; i < mods.size(); ++i) {
            out << (i == 0 ? " " : ", ") << mods[i];
        }
        return out.str();
    }
    if (cmd == "tab_lobby") {
        if (ui::isShowingLobbyLeaderboard()) {
            ui::toggleLobbyRightLeaderboard();
        }
        return "OK tab_lobby";
    }
    if (cmd == "tab_global") {
        if (!ui::isShowingLobbyLeaderboard()) {
            ui::toggleLobbyRightLeaderboard();
        }
        return "OK tab_global";
    }
    if (cmd == "voice_status") {
        return VoiceBridge::instance().statusSummary();
    }
    if (cmd == "voice_mute") {
        VoiceBridge::instance().setMuted(true);
        return "OK voice_mute";
    }
    if (cmd == "voice_unmute") {
        VoiceBridge::instance().setMuted(false);
        return "OK voice_unmute";
    }
    if (cmd == "snap") {
        std::string view = "center";
        std::string file;
        iss >> view >> file;
        return renderVirtualSnapshot(view, file);
    }

    return "UNKNOWN cmd: " + cmd;
}

}  // namespace

void tickDevHarness() noexcept {
    const int64_t t = nowMs();
    if (t < gNextPollMs) return;
    gNextPollMs = t + 200;

    std::error_code ec;
    if (!std::filesystem::exists(kCmdPath, ec) || ec) {
        return;
    }

    try {
        std::ifstream in(kCmdPath);
        std::string line;
        std::getline(in, line);
        in.close();

        // Remove command file before running so a crash can never loop.
        std::filesystem::remove(kCmdPath, ec);

        while (!line.empty() && (line.back() == '\r' || line.back() == '\n' || line.back() == ' ')) {
            line.pop_back();
        }

        std::string res = executeCommand(line);
        std::ofstream out(kResPath, std::ios::trunc);
        if (out) {
            out << res << "\n";
        }
    } catch (const std::exception& e) {
        HLog.error("tickDevHarness exception: {}", e.what());
    } catch (...) {
    }
}

}  // namespace xc::quest
