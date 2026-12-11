#pragma once

#include "HMUI/FlowCoordinator.hpp"
#include "HMUI/ViewController.hpp"
#include "custom-types/shared/macros.hpp"

// Note: custom-types classes live in namespace XCQuestUI for clean IL2CPP reflection.
DECLARE_CLASS_CODEGEN(XCQuestUI, XcModuleListViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidDeactivate, &HMUI::ViewController::DidDeactivate,
                                  bool removedFromHierarchy, bool screenSystemDisabling);
    DECLARE_INSTANCE_METHOD(void, RefreshContent);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcVoiceSettingsViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidDeactivate, &HMUI::ViewController::DidDeactivate,
                                  bool removedFromHierarchy, bool screenSystemDisabling);
    DECLARE_INSTANCE_METHOD(void, RefreshStatus);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcMpSettingsViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_INSTANCE_METHOD(void, RefreshStatus);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcMpHomeViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_INSTANCE_METHOD(void, RefreshContent);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcServerBrowserViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_INSTANCE_METHOD(void, RefreshRooms);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcRoomSettingsViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_INSTANCE_METHOD(void, RefreshContent);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcLobbyCenterViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_INSTANCE_METHOD(void, RefreshContent);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcPlayerListViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_INSTANCE_METHOD(void, RefreshContent);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcSongPickerViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_INSTANCE_METHOD(void, RefreshSongList);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcMainFlowCoordinator, HMUI::FlowCoordinator) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::FlowCoordinator::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidDeactivate, &HMUI::FlowCoordinator::DidDeactivate,
                                  bool removedFromHierarchy, bool screenSystemDisabling);
    DECLARE_OVERRIDE_METHOD_MATCH(void, BackButtonWasPressed, &HMUI::FlowCoordinator::BackButtonWasPressed,
                                  HMUI::ViewController* topViewController);
};

namespace xc::quest::ui {

enum class XcPage {
    Hub,
    VoiceSettings,
    MpSettings,
    MpHome,
    MpLobby,
    SongPicker,
};

/// Navigation & lifecycle hooks (main-thread only).
void navigateTo(XcPage page) noexcept;
void refreshActiveViews() noexcept;
void tickUiMainThread() noexcept;
void resetAllUiHandles() noexcept;

/// Shared server-URL update helper (syncs Core, Voice, Multiplayer configs + probes).
void applyServerUrlEverywhere(const std::string& url) noexcept;

/// Triggered from Main/Hub to re-attempt resolving real Quest username if still fallback.
void setRetryIdentityCallback(std::function<void()> cb) noexcept;

/// Triggered from MpSettings test buttons.
void setProbesCallbacks(std::function<void(std::function<void(std::string)>)> restProbe,
                        std::function<void(std::function<void(std::string)>)> enetProbe) noexcept;

}  // namespace xc::quest::ui
