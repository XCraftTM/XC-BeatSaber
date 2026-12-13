#!/usr/bin/env bash
# Native host tests. The live ENet tests require a separate explicit --live invocation.
set -euo pipefail
cd "$(dirname "$0")/../.."
build="${1:-TestResults/native}"
mkdir -p "$build"
if [[ ! -f quest/_deps/opus-1.5.2/CMakeLists.txt ]]; then
    mkdir -p quest/_deps
    curl -fsSL --retry 3 https://downloads.xiph.org/releases/opus/opus-1.5.2.tar.gz -o "$build/opus.tar.gz"
    echo "65c1d2f78b9f2fb20082c38cbe47c951ad5839345876e46941612ee87f9a7ce1  $build/opus.tar.gz" | sha256sum -c -
    tar -xzf "$build/opus.tar.gz" -C quest/_deps
fi
CC="${CC:-clang}" CXX="${CXX:-clang++}" cmake -S quest/tests -B "$build" \
    -DCMAKE_BUILD_TYPE=Debug -DCMAKE_CXX_FLAGS="-fsanitize=address,undefined -fno-sanitize-recover=all"
cmake --build "$build" -j "${XC_BUILD_JOBS:-2}"
ctest --test-dir "$build" --output-on-failure
