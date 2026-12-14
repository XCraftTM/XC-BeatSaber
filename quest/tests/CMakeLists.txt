cmake_minimum_required(VERSION 3.20)
project(xc_native_tests LANGUAGES C CXX)

enable_testing()
find_package(Threads REQUIRED)
set(XC_PROTOCOL_BUILD_TESTS ON)
set(XC_MULTIPLAYER_BUILD_TESTS ON)
set(XC_VOICE_BUILD_TESTS ON)
add_subdirectory(../xc-protocol protocol)
target_compile_options(xc_protocol PRIVATE -fno-exceptions)
target_compile_options(xc_protocol_tests PRIVATE -fno-exceptions)
add_subdirectory(../xc-multiplayer multiplayer)
add_subdirectory(../xc-voice voice)

set(core ../xc-core/src/core)
add_executable(xc_core_tests ../xc-core/tests/test_core.cpp
    ${core}/config.cpp ${core}/enet_client.cpp ${core}/enet_impl.c
    ${core}/main_thread_queue.cpp ${core}/module.cpp
    ${core}/room_context.cpp ${core}/runtime.cpp)
target_include_directories(xc_core_tests PRIVATE ../xc-core/shared ../../third_party/enet)
target_link_libraries(xc_core_tests PRIVATE xc::protocol Threads::Threads)

add_test(NAME protocol COMMAND xc_protocol_tests ${CMAKE_CURRENT_SOURCE_DIR}/../../protocol/vectors/vectors.bin)
add_test(NAME core COMMAND xc_core_tests)
add_test(NAME multiplayer COMMAND xc_multiplayer_tests)
add_test(NAME voice COMMAND xc_voice_tests)
