cmake_minimum_required(VERSION 3.20)
project(xc_voice LANGUAGES C CXX)

option(XC_VOICE_BUILD_TESTS "Build xc_voice native unit and live E2E tests" OFF)

# Ensure xc::protocol is available when configured standalone or as a subproject.
if(NOT TARGET xc::protocol)
    set(XC_PROTOCOL_BUILD_TESTS OFF CACHE BOOL "" FORCE)
    add_subdirectory(${CMAKE_CURRENT_SOURCE_DIR}/../xc-protocol ${CMAKE_CURRENT_BINARY_DIR}/xc-protocol)
endif()

# Add vendored Opus 1.5.2 static library if not already defined.
if(NOT TARGET opus)
    set(OPUS_BUILD_PROGRAMS OFF CACHE BOOL "" FORCE)
    set(OPUS_BUILD_TESTING OFF CACHE BOOL "" FORCE)
    set(OPUS_BUILD_SHARED_LIBRARY OFF CACHE BOOL "" FORCE)
    set(OPUS_INSTALL_PKG_CONFIG_MODULE OFF CACHE BOOL "" FORCE)
    set(OPUS_INSTALL_CMAKE_CONFIG_MODULE OFF CACHE BOOL "" FORCE)
    add_subdirectory(${CMAKE_CURRENT_SOURCE_DIR}/../_deps/opus-1.5.2 ${CMAKE_CURRENT_BINARY_DIR}/opus EXCLUDE_FROM_ALL)
    set_target_properties(opus PROPERTIES POSITION_INDEPENDENT_CODE ON)
endif()

set(XC_VOICE_SOURCES
    src/voice_config.cpp
    src/opus_codec.cpp
    src/voice_session.cpp
)

if(ANDROID)
    list(APPEND XC_VOICE_SOURCES src/audio_engine_android.cpp)
else()
    list(APPEND XC_VOICE_SOURCES src/audio_engine_stub.cpp)
endif()

add_library(xc_voice STATIC ${XC_VOICE_SOURCES})
add_library(xc::voice ALIAS xc_voice)

target_compile_features(xc_voice PUBLIC cxx_std_20)
set_target_properties(xc_voice PROPERTIES
    CXX_STANDARD 20
    CXX_STANDARD_REQUIRED ON
    CXX_EXTENSIONS OFF
    POSITION_INDEPENDENT_CODE ON
)

target_include_directories(xc_voice
    PUBLIC
        $<BUILD_INTERFACE:${CMAKE_CURRENT_SOURCE_DIR}/include>
        $<BUILD_INTERFACE:${CMAKE_CURRENT_SOURCE_DIR}/../xc-core/shared>
        $<INSTALL_INTERFACE:include>
)

target_compile_options(xc_voice
    PRIVATE
        -Wall
        -Wextra
)

target_link_libraries(xc_voice
    PUBLIC
        xc::protocol
    PRIVATE
        opus
)

if(ANDROID)
    target_link_libraries(xc_voice PRIVATE aaudio log)
else()
    find_package(Threads REQUIRED)
    target_link_libraries(xc_voice PUBLIC Threads::Threads)
endif()

if(XC_VOICE_BUILD_TESTS)
    add_executable(xc_voice_tests
        tests/test_voice.cpp
        ${CMAKE_CURRENT_SOURCE_DIR}/../xc-core/src/core/config.cpp
        ${CMAKE_CURRENT_SOURCE_DIR}/../xc-core/src/core/room_context.cpp
        ${CMAKE_CURRENT_SOURCE_DIR}/../xc-core/src/core/enet_client.cpp
        ${CMAKE_CURRENT_SOURCE_DIR}/../xc-core/src/core/enet_impl.c
    )
    target_include_directories(xc_voice_tests
        PRIVATE
            ${CMAKE_CURRENT_SOURCE_DIR}/../../third_party/enet
    )
    target_link_libraries(xc_voice_tests
        PRIVATE
            xc::voice
            xc::protocol
    )
    target_compile_features(xc_voice_tests PRIVATE cxx_std_20)
    target_compile_options(xc_voice_tests PRIVATE $<$<COMPILE_LANGUAGE:CXX>:-Wall -Wextra>)
endif()
