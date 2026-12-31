#!/usr/bin/env bash
# Builds a game of tcs c for the web, build/wasm-tcs/lub.{js,wasm}: tests/c/shutdown.cs, which the test web-tcs.shutdown of tests/lub-test opens.
# Requires emcc (the emsdk environment) and dotnet.
set -euo pipefail
cd "$(dirname "$0")/.."
out=build/wasm-tcs
mkdir -p "$out"
libraries=()
for file in src/tcs-system/*.cs src/tcs-system/tcs/*.cs cs-lib/*.cs cs-lib/lub/*.cs cs-lib/lubx/*.cs; do
  libraries+=(--lib "$file")
done
scripts/tcs.sh c "$out/game.c" --gpu wgsl "${libraries[@]}" tests/c/shutdown.cs
emcmake cmake -S . -B "$out" -G Ninja -DCMAKE_BUILD_TYPE=Release -DLUB_GAME_C="$PWD/$out/game.c"
cmake --build "$out" --target lub
