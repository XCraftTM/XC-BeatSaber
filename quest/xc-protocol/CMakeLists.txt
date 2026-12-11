cmake_minimum_required(VERSION 3.20)
project(xc_protocol LANGUAGES CXX)

option(XC_PROTOCOL_BUILD_TESTS "Build xc_protocol native unit tests" OFF)

add_library(xc_protocol STATIC
    src/reader.cpp
    src/writer.cpp
    src/models.cpp
    src/packets.cpp
    src/serializer.cpp
    src/clock_sync.cpp
    src/voice_channel_key.cpp
)

add_library(xc::protocol ALIAS xc_protocol)

target_compile_features(xc_protocol PUBLIC cxx_std_20)
set_target_properties(xc_protocol PROPERTIES
    CXX_STANDARD 20
    CXX_STANDARD_REQUIRED ON
    CXX_EXTENSIONS OFF
)

target_include_directories(xc_protocol
    PUBLIC
        $<BUILD_INTERFACE:${CMAKE_CURRENT_SOURCE_DIR}/include>
        $<INSTALL_INTERFACE:include>
)

target_compile_options(xc_protocol
    PRIVATE
        -Wall
        -Wextra
        -Werror
)

if(XC_PROTOCOL_BUILD_TESTS)
    add_executable(xc_protocol_tests tests/test_protocol.cpp)
    target_link_libraries(xc_protocol_tests PRIVATE xc_protocol)
    target_compile_features(xc_protocol_tests PRIVATE cxx_std_20)
    target_compile_options(xc_protocol_tests PRIVATE -Wall -Wextra -Werror)
endif()
