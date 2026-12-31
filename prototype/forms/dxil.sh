#!/usr/bin/env bash
# Throwaway. dxil.sh <the directory of a Linux release of DirectXShaderCompiler> <file.hlsl>...: src/dxc.cpp, which only the Windows build of lub has, turns
# the stages into DXIL here, with libdxcompiler.so of the release. stages.py --out leaves the HLSL of every stage.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
release=$(cd "$1" && pwd)
shift
out=$(mktemp -d)
clang++ -std=c++17 -Wall -Wextra -I "$here/../../include" -isystem "$release/include/dxc" "$here/dxil.cpp" "$here/../../src/dxc.cpp" -ldl -o "$out/dxil"
LD_LIBRARY_PATH="$release/lib" "$out/dxil" "$@"
