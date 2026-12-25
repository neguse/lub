#!/usr/bin/env bash
# Full local gate (manual): what CI runs for Linux and the web, except the release kit and the comparison of speed.
# CI runs it on every PR. This is for when you do not want to wait for CI, or when CI is not available.
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$repo_root"

case "${1:-}" in
  -h|--help)
    cat <<'EOF'
Usage: scripts/pre-push.sh

Runs the full local gate:
  the fast commit gate (scripts/pre-commit.sh), the Release build, all tests
  (tests/lub-test), and then the WASM build, the site, and the tests of both
  in a headless browser.
Needs emsdk in ~/emsdk, and the .NET workload
wasm-tools.

npm ci and the formatter of the site are skipped when what they are made of
is unchanged since the last time.
EOF
    exit 0
    ;;
  "")
    ;;
  *)
    echo "unknown arg: $1" >&2
    exit 2
    ;;
esac

timeout_cmd=()
if command -v timeout >/dev/null 2>&1; then
  timeout_cmd=(timeout -k 30s 4h)
fi

run() {
  echo
  echo "==> $*"
  "$@"
}

run_timed() {
  echo
  echo "==> $*"
  "${timeout_cmd[@]}" "$@"
}

cleanup_pids=()
cleanup() {
  local pid
  for pid in "${cleanup_pids[@]:-}"; do
    if kill -0 "$pid" >/dev/null 2>&1; then
      kill "$pid" >/dev/null 2>&1 || true
      wait "$pid" >/dev/null 2>&1 || true
    fi
  done
}
trap cleanup EXIT INT TERM

wait_for_url() {
  local url="$1"
  local seconds="$2"
  local end=$((SECONDS + seconds))
  while (( SECONDS < end )); do
    if curl -fsS "$url" >/dev/null 2>&1; then
      return 0
    fi
    sleep 1
  done
  echo "timed out waiting for $url" >&2
  return 1
}

run bash scripts/pre-commit.sh
run_timed bash scripts/build-release.sh
run_timed dotnet run --project tests/lub-test --

if [[ ! -f "$HOME/emsdk/emsdk_env.sh" ]]; then
  echo "missing $HOME/emsdk/emsdk_env.sh: install emsdk there" >&2
  exit 1
fi
# shellcheck disable=SC1091
run source "$HOME/emsdk/emsdk_env.sh"
run_timed emcmake cmake --preset wasm-release
run_timed cmake --build build/wasm -j
run_timed cmake --build build/wasm --target lub_edit
run_timed bash scripts/web-tcs-host-build.sh

# npm ci wipes node_modules; only pay that when the manifests changed
# since the last successful install. fetch-slang is idempotent and cheap,
# so always run it to guarantee the slang-wasm vendoring exists.
npm_stamp="web/node_modules/.lub-npm-ci-stamp"
npm_hash="$(cat web/package.json web/package-lock.json | sha256sum | cut -d' ' -f1)"
if [[ -f "$npm_stamp" && "$(cat "$npm_stamp")" == "$npm_hash" ]]; then
  echo
  echo "==> npm ci skipped (web/package.json + package-lock.json unchanged)"
  run npm --prefix web run fetch-slang
else
  run npm --prefix web ci
  printf '%s\n' "$npm_hash" >"$npm_stamp"
fi

format_stamp="web/format-assets/dotnet.js"
if [[ -f "$format_stamp" && -z "$(find src/tcs-format global.json web/scripts/gen-format.mjs \( -name bin -o -name obj \) -prune -o -type f -newer "$format_stamp" -print -quit)" ]]; then
  echo
  echo "==> gen-format skipped (src/tcs-format unchanged)"
else
  run_timed npm --prefix web run gen-format
fi

run npm --prefix web run build
run env CF_SEND_TELEMETRY=false npm --prefix web run deploy:check

port="${LUB_PREPUSH_PORT:-4173}"
url="http://127.0.0.1:${port}/"
log="${TMPDIR:-/tmp}/lub-pre-push-vite.log"
rm -f "$log"
echo
echo "==> npm --prefix web run preview -- --host 127.0.0.1 --port $port --strictPort"
npm --prefix web run preview -- --host 127.0.0.1 --port "$port" --strictPort >"$log" 2>&1 &
cleanup_pids+=("$!")
wait_for_url "$url" 45 || {
  echo "the log of vite:" >&2
  tail -80 "$log" >&2 || true
  exit 1
}

run_timed dotnet run -p:Web=true --project tests/lub-test -- --label web --label web-site --label web-export --label web-tcs --web-url "$url"
