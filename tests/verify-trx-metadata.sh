#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
results_root="${GOVERNANCE_TRX_RESULTS_ROOT:-$root/artifacts/trx-metadata-check}"
mkdir -p "$results_root"
results_root="$(cd "$results_root" && pwd)"
results="$(mktemp -d "$results_root/run.XXXXXX")"

for framework in MSTest XunitV2 NUnit; do
    project="tests/Mauve.Governance.Testing.$framework.Tests"
    output="$results/$framework"
    mkdir -p "$output"
    dotnet test "$project" -p:DefineConstants=GOVERNANCE_TARGET_FIXTURE \
        --logger governance-trx --results-directory "$output" -v:q
done

v3="tests/Mauve.Governance.Testing.XunitV3.Tests"
dotnet build "$v3" -p:DefineConstants=GOVERNANCE_TARGET_FIXTURE -v:q
mkdir -p "$results/XunitV3"
dotnet vstest "$v3/bin/Debug/net10.0/Mauve.Governance.Testing.XunitV3.Tests.dll" \
    /Logger:governance-trx "/ResultsDirectory:$results/XunitV3"

files=()
for framework in MSTest XunitV2 NUnit XunitV3; do
    mapfile -t emitted < <(find "$results/$framework" -maxdepth 1 -name 'governance-*.trx' -type f)
    if (( ${#emitted[@]} != 1 )); then
        echo "Expected one governance TRX for $framework, found ${#emitted[@]}" >&2
        exit 1
    fi
    files+=("${emitted[0]}")
done

dotnet run --project tests/Mauve.Governance.TrxVerification -- "${files[@]}"
mkdir -p "$results/consumer"
bundle_version="$(dotnet msbuild src/Mauve.Governance.Tool/Mauve.Governance.Tool.csproj \
    -getProperty:GovernanceTemplatesVersion -nologo)"
dotnet run --project src/Mauve.Governance.Tool -f net10.0 -c Release --no-build -- \
    repo init "$results/consumer" --profile core --bundle-version "$bundle_version"
printf '| dotnet11 | Runner fixture | Test runner |\n' >> "$results/consumer/docs/validation-targets.md"
trx_args=()
for file in "${files[@]}"; do
    trx_args+=("$file")
done
dotnet run --project src/Mauve.Governance.Tool -f net10.0 -c Release --no-build -- \
    evidence test import "${trx_args[@]}" --root "$results/consumer" \
    --validation-target portable --output "$results/evidence.json"

consumer="$results/consumer"
mkdir -p "$consumer/src" "$consumer/docs/Requirements/Planned"
preserve_fixture_sources() {
    for path in "$consumer"/src/*.cs; do
        if [[ -f "$path" ]]; then mv "$path" "$path.txt"; fi
    done
}
trap preserve_fixture_sources EXIT
printf '# Requirements\n' > "$consumer/docs/Requirements/README.md"
printf '# Planned requirements\n' > "$consumer/docs/Requirements/Planned/README.md"
cat > "$consumer/docs/Requirements/FEAT-Payments-Runner.md" <<'EOF'
# FEAT-Payments: Runner target fixture

## Status
**PARTIAL**
## Capability
Exercise target-scoped runner metadata.
## Context
This is a disposable integration fixture.
## Requirements
### FEAT-Payments-01 - Native metadata
**Acceptance:** Native metadata is observed.
**Security:** Different targets do not share observations.
### FEAT-Payments-02 - Unannotated tests
**Acceptance:** Unannotated tests remain expected.
**Security:** A filtered run does not imply execution.
### FEAT-Payments-03 - Convenience metadata
**Acceptance:** Convenience metadata is observed.
**Security:** Metadata does not imply execution.
### FEAT-Payments-04 - Multiple requirements
**Acceptance:** Multiple requirements are observed.
**Security:** Observations retain their identity.
## Metrics Impact
**Instruments:** none - fixture.
## Verification
Run the runner metadata script.
## Diagrams
No diagram is needed.
EOF
cat > "$consumer/docs/validation-gaps.md" <<'EOF'
# Validation gaps

| Requirement | Validation method | Evidence or procedure | Owner | Validation targets | Prerequisites | Gap or waiver details |
| --- | --- | --- | --- | --- | --- | --- |
| FEAT-Payments-01 | portable automated | Runner fixtures | Governance |  | .NET SDK | Fixture. |
| FEAT-Payments-02 | portable automated | Runner fixtures | Governance |  | .NET SDK | Fixture. |
| FEAT-Payments-03 | portable automated | Runner fixtures | Governance |  | .NET SDK | Fixture. |
| FEAT-Payments-04 | portable automated | Runner fixtures | Governance |  | .NET SDK | Fixture. |
EOF
filtered=()
for framework in MSTest XunitV2 NUnit XunitV3; do
    project="tests/Mauve.Governance.Testing.$framework.Tests"
    sed '/^#if GOVERNANCE_TARGET_FIXTURE$/d; /^#endif$/d' "$project/MetadataTests.cs" \
        > "$consumer/src/$framework.cs"
    output="$results/filtered/$framework"
    mkdir -p "$output"
    if [[ "$framework" == XunitV3 ]]; then
        dotnet vstest "$project/bin/Debug/net10.0/Mauve.Governance.Testing.XunitV3.Tests.dll" \
            /Logger:governance-trx "/ResultsDirectory:$output" '/TestCaseFilter:ValidationTarget=portable'
    else
        dotnet test "$project" --no-build --filter 'ValidationTarget=portable' \
            --logger governance-trx --results-directory "$output" -v:q
    fi
    mapfile -t emitted < <(find "$output" -maxdepth 1 -name 'governance-*.trx' -type f)
    if (( ${#emitted[@]} != 1 )); then
        echo "Expected one filtered $framework TRX, found ${#emitted[@]}" >&2
        exit 1
    fi
    filtered+=("${emitted[0]}")
done
tool=(dotnet run --project src/Mauve.Governance.Tool -f net10.0 -c Release --no-build --)
"${tool[@]}" evidence test import "${filtered[@]}" --root "$consumer" \
    --validation-target portable --output "$results/filtered-evidence.json"
"${tool[@]}" evidence matrix "$consumer" --automated "$results/filtered-evidence.json" \
    --output "$results/filtered-matrix.json"
jq -e '(.cells | any(.requirement == "FEAT-Payments-02" and .validationTarget == "portable" and
    .status == "NotObserved" and (.testCompleteness.missingTests | length) == 4)) and
    (.cells | map(select(.validationTarget == "dotnet11")) |
        length == 4 and all(.status == "NotObserved"))' \
    "$results/filtered-matrix.json" >/dev/null
"${tool[@]}" evidence matrix "$consumer" --automated "$results/evidence.json" \
    --output "$results/unrestricted-matrix.json"
jq -e '(.cells | any(.requirement == "FEAT-Payments-02" and .validationTarget == "portable" and
    .status == "Passed" and .testCompleteness.completeness == "Complete")) and
    (.cells | map(select(.validationTarget == "dotnet11")) |
        length == 4 and all(.status == "NotObserved"))' \
    "$results/unrestricted-matrix.json" >/dev/null
echo "Verified target-filtered runs do not credit unannotated tests across all four frameworks."
