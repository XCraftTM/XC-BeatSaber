include(qpm_defines.cmake)

cmake_minimum_required(VERSION 3.22)
project(${COMPILE_ID} LANGUAGES C CXX)

set(CMAKE_CXX_STANDARD 20)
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
    UNITY_2021
    CORDL_RUNTIME_FIELD_NULL_CHECKS
)

set(XC_PROTOCOL_BUILD_TESTS OFF CACHE BOOL "" FORCE)
add_subdirectory(${CMAKE_CURRENT_SOURCE_DIR}/../xc-protocol ${CMAKE_CURRENT_BINARY_DIR}/xc-protocol)

add_library(
    ${COMPILE_ID}
    SHARED
    ${SOURCE_DIR}/main.cpp
    ${SOURCE_DIR}/core/config.cpp
    ${SOURCE_DIR}/core/main_thread_queue.cpp
    ${SOURCE_DIR}/core/enet_impl.c
    ${SOURCE_DIR}/core/enet_client.cpp
    ${SOURCE_DIR}/core/module.cpp
    ${SOURCE_DIR}/core/runtime.cpp
)

target_compile_options(${COMPILE_ID} PRIVATE $<$<COMPILE_LANGUAGE:CXX>:${XC_CXX_FLAGS}>)

target_include_directories(${COMPILE_ID}
    PRIVATE
        ${SOURCE_DIR}
        ${REPO_ROOT}/third_party/enet
    PUBLIC
        ${SHARED_DIR}
)

target_link_libraries(${COMPILE_ID} PRIVATE xc::protocol -llog -lz)

include(extern.cmake)

# Keep unstripped symbols under build/debug/ for ndk-stack crash analysis,
# and produce a stripped libxc-core.so for deployment on the Quest.
add_custom_command(TARGET ${COMPILE_ID} POST_BUILD
    COMMAND ${CMAKE_COMMAND} -E make_directory debug
    COMMAND ${CMAKE_COMMAND} -E copy "$<TARGET_FILE:${COMPILE_ID}>" "debug/$<TARGET_FILE_NAME:${COMPILE_ID}>"
    COMMAND ${CMAKE_STRIP} -g -S -d --strip-all "$<TARGET_FILE:${COMPILE_ID}>" -o "stripped_$<TARGET_FILE_NAME:${COMPILE_ID}>"
    COMMAND ${CMAKE_COMMAND} -E rename "stripped_$<TARGET_FILE_NAME:${COMPILE_ID}>" "$<TARGET_FILE:${COMPILE_ID}>"
    COMMENT "Saved debug symbols and stripped $<TARGET_FILE_NAME:${COMPILE_ID}>"
)
