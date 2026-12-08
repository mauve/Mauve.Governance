#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
script="$(mktemp)"
trap 'rm -f -- "$script"' EXIT

dotnet() {
    if [[ "$FAIL_COMMAND" == generate && "$*" == *"evidence source generate . artifacts/traceability.json"* ]] ||
       [[ "$FAIL_COMMAND" == diff && "$*" == *"evidence source diff artifacts/traceability-base.json"* ]]; then
        return 42
    fi
}
tee() { cat; }
export -f dotnet tee
export FAIL_COMMAND GITHUB_STEP_SUMMARY=/dev/null

extract_step() {
    awk -v needle="$2" '
        /^      - / {
            if (found) exit
            in_run = 0; shell = 0; block = ""
        }
        /^      - run: \|$/ || /^        run: \|$/ { in_run = 1; next }
        /^        shell: bash$/ { shell = 1; in_run = 0; next }
        in_run && /^          / {
            line = $0
            sub(/^          /, "", line)
            block = block line "\n"
            if (index(line, needle)) found = 1
        }
        END {
            if (!found || !shell) exit 1
            printf "%s", block
        }
    ' "$1" > "$script"
}

check_step() {
    local workflow="$1" needle="$2" failure="$3" repository="$4" status
    extract_step "$workflow" "$needle"
    FAIL_COMMAND=none GITHUB_REPOSITORY="$repository" bash --noprofile --norc -eo pipefail "$script" > /dev/null
    if FAIL_COMMAND="$failure" GITHUB_REPOSITORY="$repository" bash --noprofile --norc -eo pipefail "$script" > /dev/null; then
        echo "Expected $failure failure in $workflow ($repository)." >&2
        exit 1
    else
        status=$?
        if [[ "$status" != 42 ]]; then
            echo "Unexpected exit code $status in $workflow ($repository)." >&2
            exit 1
        fi
    fi
}

for workflow in "$root/.github/workflows/governance.yml" \
    "$root/src/Mauve.Governance.Templates/templates/.github/workflows/governance-policy.yml"; do
    for repository in mauve/Mauve.Governance consumer/repository; do
        check_step "$workflow" 'evidence source generate . artifacts/traceability.json' generate "$repository"
        check_step "$workflow" 'evidence source diff artifacts/traceability-base.json' diff "$repository"
    done
done
echo "Verified source-report failures propagate in both workflows."
