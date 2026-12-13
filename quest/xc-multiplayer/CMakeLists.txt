cmake_minimum_required(VERSION 3.20)
project(xc_multiplayer LANGUAGES C CXX)

option(XC_MULTIPLAYER_BUILD_TESTS "Build xc_multiplayer native Linux unit and live E2E tests" OFF)
option(XC_MULTIPLAYER_USE_LIBZIP "Use libzip for ZIP archive extraction and creation" OFF)

if(NOT TARGET xc::protocol)
    set(XC_PROTOCOL_BUILD_TESTS OFF CACHE BOOL "" FORCE)
    add_subdirectory(${CMAKE_CURRENT_SOURCE_DIR}/../xc-protocol ${CMAKE_CURRENT_BINARY_DIR}/xc-protocol)
endif()

add_library(xc_multiplayer STATIC
    src/multiplayer_config.cpp
    src/live_ranking.cpp
    src/rest_client.cpp
    src/zip_extractor.cpp
    src/multiplayer_session.cpp
)

add_library(xc::multiplayer ALIAS xc_multiplayer)

target_compile_features(xc_multiplayer PUBLIC cxx_std_20)
set_target_properties(xc_multiplayer PROPERTIES
    CXX_STANDARD 20
    CXX_STANDARD_REQUIRED ON
    CXX_EXTENSIONS OFF
)

target_include_directories(xc_multiplayer
    PUBLIC
        $<BUILD_INTERFACE:${CMAKE_CURRENT_SOURCE_DIR}/include>
        $<INSTALL_INTERFACE:include>
        ${CMAKE_CURRENT_SOURCE_DIR}/../xc-core/shared
        ${CMAKE_CURRENT_SOURCE_DIR}/../xc-protocol/include
)

target_link_libraries(xc_multiplayer
    PUBLIC
        xc::protocol
)

target_compile_options(xc_multiplayer
    PRIVATE
        -Wall
        -Wextra
)

if(XC_MULTIPLAYER_USE_LIBZIP)
    target_compile_definitions(xc_multiplayer PRIVATE XC_HAS_LIBZIP=1)
    if(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/../xc-core/extern/includes/zip/shared/zip.h")
        target_include_directories(xc_multiplayer PRIVATE
            ${CMAKE_CURRENT_SOURCE_DIR}/../xc-core/extern/includes
            ${CMAKE_CURRENT_SOURCE_DIR}/../xc-core/extern/includes/zip/shared
        )
    endif()
endif()

# Link zlib when available (used by pure-C++ deflate ZIP fallback on Linux and Android).
find_package(ZLIB QUIET)
if(ZLIB_FOUND)
    target_compile_definitions(xc_multiplayer PRIVATE XC_HAS_ZLIB=1)
    target_link_libraries(xc_multiplayer PRIVATE ZLIB::ZLIB)
elseif(ANDROID)
    target_compile_definitions(xc_multiplayer PRIVATE XC_HAS_ZLIB=1)
    target_link_libraries(xc_multiplayer PRIVATE z)
endif()

if(XC_MULTIPLAYER_BUILD_TESTS)
    find_package(Threads REQUIRED)
    add_executable(xc_multiplayer_tests
        tests/test_multiplayer.cpp
        ${CMAKE_CURRENT_SOURCE_DIR}/../xc-core/src/core/config.cpp
        ${CMAKE_CURRENT_SOURCE_DIR}/../xc-core/src/core/enet_client.cpp
        ${CMAKE_CURRENT_SOURCE_DIR}/../xc-core/src/core/enet_impl.c
        ${CMAKE_CURRENT_SOURCE_DIR}/../xc-core/src/core/room_context.cpp
    )
    target_include_directories(xc_multiplayer_tests PRIVATE
        ${CMAKE_CURRENT_SOURCE_DIR}/../xc-core/shared
        ${CMAKE_CURRENT_SOURCE_DIR}/../../third_party/enet
    )
    target_link_libraries(xc_multiplayer_tests PRIVATE
        xc::multiplayer
        Threads::Threads
    )
    target_compile_features(xc_multiplayer_tests PRIVATE cxx_std_20)
    target_compile_options(xc_multiplayer_tests PRIVATE
        $<$<COMPILE_LANGUAGE:CXX>:-Wall -Wextra -Werror>
    )
endif()
