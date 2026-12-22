#!/usr/bin/env bash
# Writes the files that come from the declarations of the engine (cs-lib/Lub.ref.cs); tools/lub-gen/Program.cs lists them.
# scripts/gen-api.sh --check writes nothing and fails when one of them would change.
set -euo pipefail
cd "$(dirname "$0")/.."
exec dotnet run --project tools/lub-gen -- . "$@"
