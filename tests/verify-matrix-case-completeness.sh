#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
work="$(mktemp -d)"
trap 'rm -rf -- "$work"' EXIT

tool=(dotnet run --project src/Mauve.Governance.Tool -f net11.0 -c Release --no-build --no-restore --)
bundle="$(dotnet msbuild src/Mauve.Governance.Tool/Mauve.Governance.Tool.csproj \
    -getProperty:GovernanceTemplatesVersion -nologo)"
mkdir -p "$work/consumer"
"${tool[@]}" repo init "$work/consumer" --profile core-requirements --bundle-version "$bundle"
mkdir -p "$work/consumer/src"
cat > "$work/consumer/docs/Requirements/FEAT-03-Runner.md" <<'EOF'
# FEAT-03: Runner completeness fixture

## Status
**PARTIAL**
## Capability
Exercise actual runner cases.
## Context
This is a disposable integration fixture.
## Requirements
### FEAT-03-003 - Observe the runner cases
**Acceptance:** Each static case is observed.
**Security:** A partial run does not pass.
## Metrics Impact
**Instruments:** none - fixture.
## Verification
Run the runner completeness script.
## Diagrams
No diagram is needed.
EOF
cat > "$work/consumer/docs/validation-gaps.md" <<'EOF'
# Validation gaps

| Requirement | Validation method | Evidence or procedure | Owner | Validation targets | Prerequisites | Gap or waiver details |
| --- | --- | --- | --- | --- | --- | --- |
| FEAT-03-003 | portable automated | Source test fixtures | Governance |  | .NET SDK | Real-runner fixture. |
EOF

partial=()
complete=()
logger="$root/src/Mauve.Governance.Testing.TrxLogger/bin/Release/net10.0"
for framework in MSTest XunitV2 XunitV3 NUnit; do
    if [[ "$framework" == MSTest ]]; then
        project="tests/Mauve.Governance.LoggerOutcomes.Tests"
        awk '/    \[TestMethod\]/ { count++; if (count == 2) exit }
            /^#[[:space:]]*(if|endif)([[:space:]]|$)/ { next }
            { print }
            END { print "}" }' \
            "$project/OutcomeFixtures.cs" > "$work/consumer/src/$framework.cs"
        dotnet build "$project" -p:DefineConstants=GOVERNANCE_OUTCOME_FIXTURE -v:q
        assembly="$project/bin/Debug/net10.0/Mauve.Governance.LoggerOutcomes.Tests.dll"
    else
        project="tests/Mauve.Governance.Testing.$framework.Tests"
        if [[ "$framework" == NUnit ]]; then
            stop='    [Test]'
        else
            stop='    [Fact(Skip'
        fi
        awk -v stop="$stop" '
            /^#[[:space:]]*(if|endif)([[:space:]]|$)/ { next }
            index($0, stop) { exit }
            { print }
            END { print "}" }' "$project/OutcomeFixtures.cs" > "$work/consumer/src/$framework.cs"
        dotnet build "$project" -p:DefineConstants=GOVERNANCE_OUTCOME_FIXTURE -v:q
        assembly="$project/bin/Debug/net10.0/Mauve.Governance.Testing.$framework.Tests.dll"
    fi

    if [[ "$framework" == MSTest || "$framework" == NUnit ]]; then
        property=Name
    else
        property=DisplayName
    fi
    for selection in false-1 false-2 true; do
        directory="$work/$framework/$selection"
        mkdir -p "$directory"
        if [[ "$selection" == true ]]; then
            filter="$property~True"
            if dotnet vstest "$assembly" "/TestAdapterPath:$logger" /Logger:governance-trx \
                "/ResultsDirectory:$directory" "/TestCaseFilter:$filter"; then
                echo "Expected the $framework true case to fail." >&2
                exit 1
            fi
        else
            filter="$property~False"
            dotnet vstest "$assembly" "/TestAdapterPath:$logger" /Logger:governance-trx \
                "/ResultsDirectory:$directory" "/TestCaseFilter:$filter"
        fi
        mapfile -t emitted < <(find "$directory" -maxdepth 1 -name 'governance-*.trx' -type f)
        if (( ${#emitted[@]} != 1 )); then
            echo "Expected one $framework $selection TRX; found ${#emitted[@]}." >&2
            exit 1
        fi
        complete+=("${emitted[0]}")
        if [[ "$selection" != true ]]; then partial+=("${emitted[0]}"); fi
    done
done

"${tool[@]}" evidence test import "${partial[@]}" --root "$work/consumer" \
    --validation-target portable --output "$work/partial.json"
"${tool[@]}" evidence matrix "$work/consumer" --automated "$work/partial.json" --output "$work/partial-matrix.json"
jq -e '.cells | any(.requirement == "FEAT-03-003" and .status == "Incomplete" and
    .testCompleteness.completeness == "Partial" and
    (.testCompleteness.expectedTests | length) == 8 and
    (.testCompleteness.observedTests | length) == 4 and
    (.testCompleteness.missingTests | length) == 4)' "$work/partial-matrix.json" >/dev/null

"${tool[@]}" evidence test import "${complete[@]}" --root "$work/consumer" \
    --validation-target portable --output "$work/complete.json"
"${tool[@]}" evidence matrix "$work/consumer" --automated "$work/complete.json" --output "$work/complete-matrix.json"
jq -e '.cells | any(.requirement == "FEAT-03-003" and .status == "Mixed" and
    .testCompleteness.completeness == "Complete" and
    (.testCompleteness.observedTests | length) == 8 and
    (.testCompleteness.missingTests | length) == 0)' "$work/complete-matrix.json" >/dev/null
echo "Verified partial, repeated and complete real-runner case observations for all four frameworks."
