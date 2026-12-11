#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")/.."

for framework in MSTest XunitV2 NUnit; do
    requirement=FEAT-Payments-04
    operator='~'
    if [ "$framework" = MSTest ]; then
        requirement=FEAT-Payments-02
        operator='='
    fi
    output=$(dotnet test "tests/Mauve.Governance.Testing.$framework.Tests" \
        --no-restore --verbosity quiet --filter "Requirement$operator$requirement")
    printf '%s\n' "$output"
    grep -Eq 'Passed:[[:space:]]+1,[[:space:]]+Skipped:[[:space:]]+0,[[:space:]]+Total:[[:space:]]+1,' <<< "$output"
done

for target_framework in net10.0 net11.0; do
    output=$(dotnet run --no-restore --project tests/Mauve.Governance.Testing.XunitV3.Tests \
        --framework "$target_framework" -- -trait 'Requirement=FEAT-Payments|FEAT-Payments-04' -noLogo)
    printf '[%s]\n%s\n' "$target_framework" "$output"
    grep -Eq 'Total:[[:space:]]+1,[[:space:]]+Errors:[[:space:]]+0,[[:space:]]+Failed:[[:space:]]+0,' <<< "$output"
done
