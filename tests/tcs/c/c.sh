#!/usr/bin/env bash
# tests/tcs/c/c.sh: builds the tests of the C runtime of tcs with the address and the undefined behavior sanitizer, and runs them.
set -euo pipefail
cd "$(dirname "$0")/../../.."
cmake -S tests/tcs/c -B build-tcs-runtime -G Ninja
cmake --build build-tcs-runtime -j 4
ctest --test-dir build-tcs-runtime --output-on-failure
