#!/usr/bin/env bash
# Format first-party source with each formatter's default style.
# The only config is .clang-format, which selects LLVM style.
#
#   clang-format     : C/C++/Objective-C and Slang-as-HLSL (LLVM default)
#   prettier         : Web TS/MJS/JSON/HTML    - `npm --prefix web install`
#   dotnet format    : C# (whitespace)         - bundled with the dotnet SDK
#
# Usage:
#   scripts/format.sh            # format everything
#   scripts/format.sh --check    # only check whether formatting is needed (CI format job, fails with a non-zero exit)
#   scripts/format.sh --changed  # only target files changed since HEAD
set -euo pipefail
cd "$(dirname "$0")/.."

check=0
changed=0
while [[ $# -gt 0 ]]; do
    case "$1" in
        --check) check=1 ;;
        --changed) changed=1 ;;
        -h | --help)
            sed -n '2,12p' "$0"
            exit 0
            ;;
        *)
            echo "unknown arg: $1" >&2
            exit 2
            ;;
    esac
    shift
done

git_files() {
    if [[ $changed -eq 1 ]]; then
        # Working tree + index vs HEAD; deletions have nothing to format.
        git diff -z --name-only --diff-filter=d HEAD -- "$@" \
            ':!:third_party/**' \
            ':!:web/dist/**' \
            ':!:web/public/**' \
            ':!:web/node_modules/**'
    else
        git ls-files -z -- "$@" \
            ':!:third_party/**' \
            ':!:web/dist/**' \
            ':!:web/public/**' \
            ':!:web/node_modules/**'
    fi
}

run_if_any() {
    local -n files_ref=$1
    shift
    if [[ ${#files_ref[@]} -gt 0 ]]; then
        "$@" "${files_ref[@]}"
    fi
}

# Without :(glob), `*` in a git pathspec crosses `/` (`**` is the same as two `*`).
# `dir/*.ext` picks up everything under dir recursively, but writing two directory levels like `dir/sub/*.ext` makes the trailing `/*.ext` require "one more level down", so it does not match files directly inside, and combined with the exclude pathspecs above, git 2.43 returns nothing at all.
# Patterns are kept to one directory level + `*.ext`.
# tests/tcs/refuse holds programs that are wrong on purpose, some of them in how they are laid out.
mapfile -d '' C_FILES < <(git_files '*.c' '*.cc' '*.cpp' '*.h' '*.hpp' '*.m')
mapfile -d '' SLANG_FILES < <(git_files 'samples/*.slang' 'tests/*.slang')
mapfile -d '' CS_FILES < <(git_files 'samples/*.cs' 'cs-lib/*.cs' 'dotnet/*.cs' 'templates/*.cs' 'src/*.cs' 'tests/tcs*.cs' ':!:tests/tcs/refuse/*')
mapfile -d '' WEB_FILES < <(git_files \
    'web/*.html' \
    'web/*.json' \
    'web/*.ts' \
    'web/*.mjs')

if [[ $check -eq 1 ]]; then
    run_if_any C_FILES clang-format --dry-run --Werror
    run_if_any SLANG_FILES clang-format --assume-filename=shader.hlsl --dry-run --Werror
    run_if_any WEB_FILES npx --prefix web prettier --check
    run_if_any CS_FILES dotnet format whitespace . --folder --verify-no-changes --include
else
    run_if_any C_FILES clang-format -i
    run_if_any SLANG_FILES clang-format --assume-filename=shader.hlsl -i
    run_if_any WEB_FILES npx --prefix web prettier --write
    run_if_any CS_FILES dotnet format whitespace . --folder --include
fi
