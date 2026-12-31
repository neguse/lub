#!/usr/bin/env bash
# Format first-party source with each formatter's default style, and check how C# is named.
# The only configs are .clang-format, which selects LLVM style, and .editorconfig, which holds the rule of the names.
#
#   clang-format     : C/C++/Objective-C and Slang-as-HLSL (LLVM default)
#   prettier         : Web TS/MJS/JSON/HTML    - npx gets the version that web/package-lock.json names
#   dotnet format    : C# (whitespace, names)  - bundled with the dotnet SDK
#
# Usage:
#   scripts/format.sh            # format everything
#   scripts/format.sh --check    # only check whether formatting is needed, and the names (CI format job, fails with a non-zero exit)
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

# npx alone would take what is in web/node_modules, and without that the newest version.
prettier() {
    local version
    version=$(node -p "require('./web/package-lock.json').packages['node_modules/prettier'].version")
    npx --yes "prettier@$version" "$@"
}

# In a git pathspec `*` crosses `/`.
# tests/tcs/refuse, tests/tcs/standard and tests/tcs/programs hold programs that are wrong on purpose, some of them in how they are laid out, and several in one file. Those in tests/tcs/caret are half written, and point at columns. tests/tcs/format shows what formatting changes.
mapfile -d '' C_FILES < <(git_files '*.c' '*.cc' '*.cpp' '*.h' '*.hpp' '*.m')
mapfile -d '' SLANG_FILES < <(git_files '*.slang')
mapfile -d '' CS_FILES < <(git_files '*.cs' ':!:tests/tcs/refuse/*' ':!:tests/tcs/standard/*' ':!:tests/tcs/programs/*' ':!:tests/tcs/caret/*' ':!:tests/tcs/format/*')
mapfile -d '' WEB_FILES < <(git_files \
    'web/*.html' \
    'web/*.json' \
    'web/*.ts' \
    'web/*.mjs')

if [[ $check -eq 1 ]]; then
    run_if_any C_FILES clang-format --dry-run --Werror
    run_if_any SLANG_FILES clang-format --assume-filename=shader.hlsl --dry-run --Werror
    run_if_any WEB_FILES prettier --check
    run_if_any CS_FILES dotnet format whitespace . --folder --verify-no-changes --include
    # Only here: nothing renames by itself, and it takes too long for a commit
    dotnet format style tools/names/names.csproj --diagnostics IDE1006 --verify-no-changes
else
    run_if_any C_FILES clang-format -i
    run_if_any SLANG_FILES clang-format --assume-filename=shader.hlsl -i
    run_if_any WEB_FILES prettier --write
    run_if_any CS_FILES dotnet format whitespace . --folder --include
fi
