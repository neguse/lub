#!/usr/bin/env bash
# Makes the directory of one verification run and prints its path.
#   new-run.sh <name> [<game dir>]
# <game dir> is copied to <run>/game (default: templates/game), so the run never edits the repo's copy
# and two runs never share .lub/ (save/ is in <run>/xdg/data, the XDG_DATA_HOME of drive.py and os-input.sh).
# <run>/proof keeps the evidence; cleanup.sh removes everything else.
set -euo pipefail
repo="$(cd "$(dirname "$0")/../../../.." && pwd)"
name="${1:?usage: new-run.sh <name> [<game dir>]}"
src="${2:-$repo/templates/game}"
mkdir -p "$repo/.verify"
# mktemp makes the directory atomically, so two runs started in the same second never share it
run="$(mktemp -d "$repo/.verify/$(date +%Y%m%d-%H%M%S)-$name-XXXX")"
mkdir -p "$run/proof" "$run/xdg/tmp" "$run/xdg/cache" "$run/xdg/data"
chmod 700 "$run/xdg"
cp -r "$src" "$run/game"
# Build outputs of the source copy would be stale for this run
rm -rf "$run/game/bin" "$run/game/obj" "$run/game/.lub"
echo "$run"
