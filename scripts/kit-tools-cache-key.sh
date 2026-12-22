#!/usr/bin/env bash
# Prints, in GITHUB_OUTPUT form, the key for the C tcs (<build>/tcs/, the output of scripts/build-tcs-native.sh) stored in the CI cache (actions/cache).
#   scripts/kit-tools-cache-key.sh <target> >> "$GITHUB_OUTPUT"
# It is determined only by the contents of the inputs used to build it and of the inputs used for the comparison with the .NET version. If the inputs are the same, the one that passed the comparison is used as is:
#   the tcs sources (src/tcs, src/tcs-system, src/tcs-runtime), the inputs of the comparison (tests/tcs, tests/tcs-vm) and the comparison itself (tests/lub-test), the build script, and the C compiler version (CC. Pass the same one as the build)
set -euo pipefail
cd "$(dirname "$0")/.."
target="$1"
tcs="$(
  {
    git rev-parse HEAD:src/tcs HEAD:src/tcs-system HEAD:src/tcs-runtime HEAD:tests/tcs HEAD:tests/tcs-vm HEAD:tests/lub-test
    git hash-object scripts/build-tcs-native.sh
    "${CC:-cc}" --version
  } | git hash-object --stdin
)"
echo "tcs=kit-tcs-$target-$tcs"
