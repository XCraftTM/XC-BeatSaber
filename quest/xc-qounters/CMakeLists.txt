# libxc-qounters.so: the Qounters++ bridge of XC (Beat Saber Quest 1.40.8 only).
# Built first and embedded into libxc-core.so, which loads it on demand (see build.sh).
include(${CMAKE_CURRENT_SOURCE_DIR}/qpm_defines.cmake)

# Same minimum as libxc-core.so (Beat Saber 1.40.8+ on Meta Quest has minSdk=29).
set(ANDROID_PLATFORM 29)

cmake_minimum_required(VERSION 3.22)
project(${COMPILE_ID} LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
# Deliberately no LTO, as in libxc-core.so.
set(CMAKE_INTERPROCEDURAL_OPTIMIZATION FALSE)
set(CMAKE_EXPORT_COMPILE_COMMANDS TRUE)

# Only xc_qounters_attach is exported; --as-needed keeps unused QPM libraries out of DT_NEEDED.
# The file is embedded into libxc-core.so, so unreferenced header code is dropped (--gc-sections).
add_link_options(-Wl,--exclude-libs,ALL -Wl,--as-needed -Wl,--gc-sections)
add_compile_options(-fPIC -fvisibility=hidden -fvisibility-inlines-hidden -ffunction-sections -fdata-sections
                    -frtti -fexceptions -fdeclspec)

add_library(${COMPILE_ID} SHARED ${CMAKE_CURRENT_SOURCE_DIR}/src/bridge.cpp)

target_include_directories(${COMPILE_ID} PRIVATE ${SHARED_DIR})
target_link_libraries(${COMPILE_ID} PRIVATE -llog)

include(${CMAKE_CURRENT_SOURCE_DIR}/extern.cmake)

# Keep unstripped symbols under build/debug/ for crash analysis; the stripped file gets embedded.
add_custom_command(TARGET ${COMPILE_ID} POST_BUILD
    COMMAND ${CMAKE_COMMAND} -E make_directory debug
    COMMAND ${CMAKE_COMMAND} -E copy "$<TARGET_FILE:${COMPILE_ID}>" "debug/$<TARGET_FILE_NAME:${COMPILE_ID}>"
    COMMAND ${CMAKE_STRIP} -g -S -d --strip-all "$<TARGET_FILE:${COMPILE_ID}>" -o "stripped_$<TARGET_FILE_NAME:${COMPILE_ID}>"
    COMMAND ${CMAKE_COMMAND} -E rename "stripped_$<TARGET_FILE_NAME:${COMPILE_ID}>" "$<TARGET_FILE:${COMPILE_ID}>"
    COMMENT "Saved debug symbols and stripped $<TARGET_FILE_NAME:${COMPILE_ID}>"
)
