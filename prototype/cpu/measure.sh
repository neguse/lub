#!/usr/bin/env bash
# Throwaway. How long the CPU takes for the work of the GPU: the corners and the pixels of the harbor, and the three lists of the snowman, on the tcs VM and as
# the C of `tcs c`. Run from the root of the repository, after scripts/build-release.sh and scripts/build-tcs-dotnet.sh.
#   prototype/cpu/measure.sh build          builds the two games as C (build-tcs-c/cpu-harbor and build-tcs-c/cpu-snow)
#   prototype/cpu/measure.sh run [rounds]   runs every game and size on the VM and as C, in turns, and prints the lines of the games
set -u
root=$PWD; lub=${LUB:-$root/build-release-linux/lub}; tcs=${TCS:-$root/build-tcs/tcs.dll}; build=$root/build-tcs-c
sources() { local f; for f in src/tcs-system/*.cs src/tcs-system/tcs/*.cs cs-lib/*.cs cs-lib/lub/*.cs cs-lib/lubx/*.cs; do printf -- '--lib\n%s\n' "$f"; done; find "$1" -name '*.cs' | sort; }
one() { # name, frames, size, then the program
  local name=$1 frames=$2 size=$3; shift 3
  printf '%s\n' '{"cmd":"run","frames":'$frames'}' '{"cmd":"quit"}' | "$@" --headless --control --backend vulkan:lavapipe -- "$size" 2>&1 | grep -oE '"text":"cpu [^"]*' | sed "s/\"text\":\"/$name /"
}
case ${1:-} in
build)
  mkdir -p "$build/written"
  [ -d "$build/deps" ] || cp -r "$root/build-release-linux/deps" "$build/deps"
  for game in harbor snow; do
    mapfile -t files < <(sources prototype/cpu/$game)
    dotnet "$tcs" c "$build/written/cpu-$game.c" "${files[@]}" || exit 1
    cp "$build/written/cpu-$game.c" "$build/game.c"
    cmake -S "$root" -B "$build" -DCMAKE_BUILD_TYPE=Release -DLUB_GAME_C="$build/game.c" -DLUB_GAME_APPS= -G Ninja > "$build/configure-$game.log" 2>&1 || { tail -5 "$build/configure-$game.log"; exit 1; }
    cmake --build "$build" --target lub --parallel > "$build/build-$game.log" 2>&1 || { tail -20 "$build/build-$game.log"; exit 1; }
    cp "$build/lub" "$build/cpu-$game"; ls -la "$build/cpu-$game"
  done ;;
run)
  for round in $(seq "${2:-5}"); do
    for size in 1280x720 640x360 400x240; do
      one vm 12 $size "$lub" prototype/cpu/harbor/Harbor.csproj; one c 12 $size "$build/cpu-harbor"
    done
    for cells in 71 36 18; do
      one vm 5 $cells "$lub" prototype/cpu/snow/Snow.csproj; one c 5 $cells "$build/cpu-snow"
    done
  done ;;
*) sed -n 2,6p "$0" ;;
esac
