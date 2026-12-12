set(XC_GAME_VERSION "1.40.8" CACHE STRING "Target Beat Saber Quest game version (1.40.8 or 1.45.3)")
set(XC_QPM_DIR "${CMAKE_CURRENT_SOURCE_DIR}" CACHE PATH "Directory containing QPM extern/ and generated *.cmake files")

include(${XC_QPM_DIR}/qpm_defines.cmake)
# Override EXTERN_DIR / SHARED_DIR to point into the selected version's QPM directory.
set(EXTERN_DIR ${XC_QPM_DIR}/${EXTERN_DIR_NAME})
set(SHARED_DIR ${CMAKE_CURRENT_SOURCE_DIR}/shared)

# Keep runtime CModInfo.id strictly identical to qpm.json / mod.json ("xc-core").
set(MOD_ID "xc-core")
# Beat Saber 1.40.8+ on Meta Quest has minSdk=29; API 29 provides native AAudio for XC.Voice.
set(ANDROID_PLATFORM 29)

cmake_minimum_required(VERSION 3.22)
project(${COMPILE_ID} LANGUAGES C CXX)

if (XC_GAME_VERSION STREQUAL "1.45.3")
    set(CMAKE_CXX_STANDARD 23)
else()
    set(CMAKE_CXX_STANDARD 20)
endif()
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_C_STANDARD 11)

# Deliberately disable LTO for maximum Quest runtime stability.
set(CMAKE_INTERPROCEDURAL_OPTIMIZATION FALSE)
set(CMAKE_EXPORT_COMPILE_COMMANDS TRUE)

set(SOURCE_DIR ${CMAKE_CURRENT_SOURCE_DIR}/src)
set(REPO_ROOT ${CMAKE_CURRENT_SOURCE_DIR}/../..)

# Prevent symbol leaking / collisions with other installed Quest mods.
add_link_options(-Wl,--exclude-libs,ALL -Wl,--as-needed)
add_compile_options(-fPIE -fPIC -fvisibility=hidden)

# C++ flags matching Scotland2 / BSML / beatsaber-hook ABI.
set(XC_CXX_FLAGS -frtti -fexceptions -fdeclspec)

add_compile_definitions(
    VERSION="${MOD_VERSION}"
    MOD_ID="${MOD_ID}"
    XC_GAME_VERSION="${XC_GAME_VERSION}"
    CORDL_RUNTIME_FIELD_NULL_CHECKS
)
if (XC_GAME_VERSION STREQUAL "1.45.3")
    add_compile_definitions(XC_BS_1_45_3)
else()
    add_compile_definitions(UNITY_2021)
endif()

# Static protocol, voice (Opus + AAudio), and multiplayer (Session + REST + Zip) libraries
# linked into a single libxc-core.so to avoid cross-.so c++_static ABI/allocator hazards.
set(XC_PROTOCOL_BUILD_TESTS OFF CACHE BOOL "" FORCE)
add_subdirectory(${CMAKE_CURRENT_SOURCE_DIR}/../xc-protocol ${CMAKE_CURRENT_BINARY_DIR}/xc-protocol)

set(XC_VOICE_BUILD_TESTS OFF CACHE BOOL "" FORCE)
add_subdirectory(${CMAKE_CURRENT_SOURCE_DIR}/../xc-voice ${CMAKE_CURRENT_BINARY_DIR}/xc-voice)

set(XC_MULTIPLAYER_BUILD_TESTS OFF CACHE BOOL "" FORCE)
set(XC_MULTIPLAYER_USE_LIBZIP ON CACHE BOOL "" FORCE)
add_subdirectory(${CMAKE_CURRENT_SOURCE_DIR}/../xc-multiplayer ${CMAKE_CURRENT_BINARY_DIR}/xc-multiplayer)

# Expose Quest libzip headers to xc_multiplayer so zip_extractor.cpp uses libzip.so natively.
target_include_directories(xc_multiplayer PRIVATE ${EXTERN_DIR}/includes/zip/shared)

set(XC_HOOK_SOURCES "")
if (NOT XC_GAME_VERSION STREQUAL "1.45.3")
    list(APPEND XC_HOOK_SOURCES ${EXTERN_DIR}/includes/beatsaber-hook/shared/inline-hook/And64InlineHook.cpp)
endif()

add_library(
    ${COMPILE_ID}
    SHARED
    ${XC_HOOK_SOURCES}
    ${SOURCE_DIR}/main.cpp
    ${SOURCE_DIR}/core/config.cpp
    ${SOURCE_DIR}/core/main_thread_queue.cpp
    ${SOURCE_DIR}/core/enet_impl.c
    ${SOURCE_DIR}/core/enet_client.cpp
    ${SOURCE_DIR}/core/module.cpp
    ${SOURCE_DIR}/core/room_context.cpp
    ${SOURCE_DIR}/core/runtime.cpp
    ${SOURCE_DIR}/quest/dev_harness.cpp
    ${SOURCE_DIR}/quest/web_utils_http.cpp
    ${SOURCE_DIR}/quest/voice_bridge.cpp
    ${SOURCE_DIR}/quest/xc_saber_models.cpp
    ${SOURCE_DIR}/quest/xc_lane_notes.cpp
    ${SOURCE_DIR}/quest/xc_lobby_audio.cpp
    ${SOURCE_DIR}/quest/multiplayer_bridge.cpp
    ${SOURCE_DIR}/quest/ui/xc_hub_and_settings.cpp
    ${SOURCE_DIR}/quest/ui/xc_multiplayer_views.cpp
    ${SOURCE_DIR}/quest/ui/xc_native_browser.cpp
    ${SOURCE_DIR}/quest/ui/xc_native_lobby.cpp
    ${SOURCE_DIR}/quest/ui/xc_native_results.cpp
)

target_compile_options(${COMPILE_ID} PRIVATE $<$<COMPILE_LANGUAGE:CXX>:${XC_CXX_FLAGS}>)

target_include_directories(${COMPILE_ID}
    PRIVATE
        ${SOURCE_DIR}
        ${REPO_ROOT}/third_party/enet
    PUBLIC
        ${SHARED_DIR}
)

target_link_libraries(${COMPILE_ID} PRIVATE
    xc::protocol
    xc::voice
    xc::multiplayer
    -llog
    -lz
    -laaudio
)

include(${XC_QPM_DIR}/extern.cmake)

# Keep unstripped symbols under build/debug/ for ndk-stack crash analysis,
# and produce a stripped libxc-core.so for deployment on the Quest.
add_custom_command(TARGET ${COMPILE_ID} POST_BUILD
    COMMAND ${CMAKE_COMMAND} -E make_directory debug
    COMMAND ${CMAKE_COMMAND} -E copy "$<TARGET_FILE:${COMPILE_ID}>" "debug/$<TARGET_FILE_NAME:${COMPILE_ID}>"
    COMMAND ${CMAKE_STRIP} -g -S -d --strip-all "$<TARGET_FILE:${COMPILE_ID}>" -o "stripped_$<TARGET_FILE_NAME:${COMPILE_ID}>"
    COMMAND ${CMAKE_COMMAND} -E rename "stripped_$<TARGET_FILE_NAME:${COMPILE_ID}>" "$<TARGET_FILE:${COMPILE_ID}>"
    COMMENT "Saved debug symbols and stripped $<TARGET_FILE_NAME:${COMPILE_ID}>"
)
