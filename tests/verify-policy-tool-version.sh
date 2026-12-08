#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
workflow="$root/src/Mauve.Governance.Templates/templates/.github/workflows/governance-policy.yml"
script="$(mktemp)"
log="$(mktemp)"
output="$(mktemp)"
summary="$(mktemp)"
trap 'rm -f -- "$script" "$log" "$output" "$summary"' EXIT

awk '
    /^      - run: \|$/ { found = 1; next }
    found && (/^      - / || /^        shell: bash$/) { exit }
    found { sub(/^          /, ""); print }
' "$workflow" > "$script"
test -s "$script"

dotnet() {
    printf '%s\n' "$*" >> "$log"
    if [[ "$*" == 'tool run governance -- version --require >=0.19.0' ]]; then
        if [[ "$MOCK_VERSION" == unsupported || "$MOCK_VERSION" == old ]]; then
            echo "Unknown option" >&2
            return 2
        fi
    fi
}
export -f dotnet
export log MOCK_VERSION GITHUB_STEP_SUMMARY="$summary"

run_case() {
    local repository="$1" version="$2" expected="$3"
    MOCK_VERSION="$version"
    : > "$log"
    if GITHUB_REPOSITORY="$repository" bash -eo pipefail "$script" > "$output" 2>&1; then
        [[ "$expected" == pass ]] || { cat "$output"; echo "Expected failure for $version" >&2; exit 1; }
        if [[ "$repository" == consumer/repository ]]; then
            grep -q '^tool run governance -- repo validate \.$' "$log"
        else
            grep -q '^run --project src/Mauve.Governance.Tool .* repo validate \.$' "$log"
        fi
    else
        [[ "$expected" == fail ]] || { cat "$output"; echo "Unexpected failure for $version" >&2; exit 1; }
        grep -q '^::error::' "$output"
        if grep -q '^tool run governance -- repo validate' "$log"; then
            echo "Unsupported version reached validation: $version" >&2
            exit 1
        fi
    fi
}

run_case consumer/repository old fail
run_case consumer/repository unsupported fail
run_case consumer/repository current pass
run_case mauve/Mauve.Governance 0.18.0 pass
if grep -q '^tool run governance -- version --require' "$log"; then
    echo "The framework repository should not check a packaged tool version." >&2
    exit 1
fi
echo "Verified consumer Tool version guard and source-built repository bypass."
