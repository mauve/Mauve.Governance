#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
results_root="${GOVERNANCE_TRX_RESULTS_ROOT:-$root/artifacts/trx-metadata-check}"
mkdir -p "$results_root"
results_root="$(cd "$results_root" && pwd)"
results="$(mktemp -d "$results_root/run.XXXXXX")"
v3="tests/Mauve.Governance.Testing.XunitV3.Tests"

for target_framework in net10.0 net11.0; do
    target_id=portable
    [[ "$target_framework" == net11.0 ]] && target_id=dotnet11
    files=()
    for framework in MSTest XunitV2 NUnit; do
        project="tests/Mauve.Governance.Testing.$framework.Tests"
        output="$results/$target_framework/$framework"
        mkdir -p "$output"
        dotnet test "$project" -f "$target_framework" \
            -p:DefineConstants=GOVERNANCE_TARGET_FIXTURE \
            --logger governance-trx --results-directory "$output" -v:q
        mapfile -t emitted < <(find "$output" -maxdepth 1 -name 'governance-*.trx' -type f)
        if (( ${#emitted[@]} != 1 )); then
            echo "Expected one governance TRX for $framework/$target_framework, found ${#emitted[@]}" >&2
            exit 1
        fi
        files+=("${emitted[0]}")
    done

    output="$results/$target_framework/XunitV3"
    dotnet build "$v3" -f "$target_framework" \
        -p:DefineConstants=GOVERNANCE_TARGET_FIXTURE -v:q
    mkdir -p "$output"
    dotnet vstest "$v3/bin/Debug/$target_framework/Mauve.Governance.Testing.XunitV3.Tests.dll" \
        /Logger:governance-trx "/ResultsDirectory:$output"
    mapfile -t emitted < <(find "$output" -maxdepth 1 -name 'governance-*.trx' -type f)
    if (( ${#emitted[@]} != 1 )); then
        echo "Expected one governance TRX for XunitV3/$target_framework, found ${#emitted[@]}" >&2
        exit 1
    fi
    files+=("${emitted[0]}")
    dotnet run --project tests/Mauve.Governance.TrxVerification -- \
        "${files[@]}" "$target_id"
done

mkdir -p "$results/consumer"
dotnet build src/Mauve.Governance.Tool -f net10.0 -c Release -v:q
bundle_version="$(dotnet msbuild src/Mauve.Governance.Tool/Mauve.Governance.Tool.csproj \
    -getProperty:GovernanceTemplatesVersion -nologo)"
dotnet run --project src/Mauve.Governance.Tool -f net10.0 -c Release --no-build -- \
    repo init "$results/consumer" --profile core --bundle-version "$bundle_version"
printf '| dotnet11 | Runner fixture | Test runner |\n' >> "$results/consumer/docs/validation-targets.md"
for target_framework in net10.0 net11.0; do
    target_id=portable
    [[ "$target_framework" == net11.0 ]] && target_id=dotnet11
    mapfile -t framework_files < <(find "$results/$target_framework" -type f -name 'governance-*.trx' | sort)
    for file in "${framework_files[@]}"; do
        input=()
        [[ -f "$results/evidence.json" ]] && input=(--input "$results/evidence.json")
        dotnet run --project src/Mauve.Governance.Tool -f net10.0 -c Release --no-build -- \
            evidence test import "$file" "${input[@]}" --root "$results/consumer" \
            --validation-target "$target_id" --output "$results/evidence.json"
    done
done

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
### FEAT-Payments-04 - Multiple requirement links
**Acceptance:** Multiple requirements retain their feature owner.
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
for target_framework in net10.0 net11.0; do
    target_id=portable
    [[ "$target_framework" == net11.0 ]] && target_id=dotnet11
    for framework in MSTest XunitV2 NUnit XunitV3; do
        project="tests/Mauve.Governance.Testing.$framework.Tests"
        sed '/^#if GOVERNANCE_TARGET_FIXTURE$/d; /^#endif$/d' "$project/MetadataTests.cs" \
            > "$consumer/src/$framework.cs"
        output="$results/filtered/$target_framework/$framework"
        mkdir -p "$output"
        if [[ "$framework" == XunitV3 ]]; then
            dotnet vstest "$project/bin/Debug/$target_framework/Mauve.Governance.Testing.XunitV3.Tests.dll" \
                /Logger:governance-trx "/ResultsDirectory:$output" \
                '/TestCaseFilter:ValidationTarget=portable'
        else
            dotnet test "$project" -f "$target_framework" --no-build \
                --filter 'ValidationTarget=portable' \
                --logger governance-trx --results-directory "$output" -v:q
        fi
        mapfile -t emitted < <(find "$output" -maxdepth 1 -name 'governance-*.trx' -type f)
        if (( ${#emitted[@]} != 1 )); then
            echo "Expected one filtered $framework/$target_framework TRX, found ${#emitted[@]}" >&2
            exit 1
        fi
        input=()
        [[ -f "$results/filtered-evidence.json" ]] && input=(--input "$results/filtered-evidence.json")
        dotnet run --project src/Mauve.Governance.Tool -f net10.0 -c Release --no-build -- \
            evidence test import "${emitted[0]}" "${input[@]}" --root "$consumer" \
            --validation-target "$target_id" --output "$results/filtered-evidence.json"
    done
done
tool=(dotnet run --project src/Mauve.Governance.Tool -f net10.0 -c Release --no-build --)
"${tool[@]}" evidence matrix "$consumer" --automated "$results/filtered-evidence.json" \
    --output "$results/filtered-matrix.json"
jq -e '. as $matrix | all(["portable", "dotnet11"][];
    . as $target |
    ($matrix.cells | any(.requirement == "FEAT-Payments-02" and .validationTarget == $target and
        .status == "NotObserved" and (.testCompleteness.missingTests | length) == 4)) and
    ($matrix.cells | map(select(.validationTarget == $target and .requirement != "FEAT-Payments-02")) |
        length == 3 and all(.status == "Passed")))' \
    "$results/filtered-matrix.json" >/dev/null
"${tool[@]}" evidence matrix "$consumer" --automated "$results/evidence.json" \
    --output "$results/unrestricted-matrix.json"
jq -e '. as $matrix |
    ($matrix.cells | length == 8 and all(.status == "Passed")) and
    all(["portable", "dotnet11"][];
        . as $target | ($matrix.cells | any(.requirement == "FEAT-Payments-02" and
            .validationTarget == $target and .status == "Passed" and
            .testCompleteness.completeness == "Complete")))' \
    "$results/unrestricted-matrix.json" >/dev/null
echo "Verified target-filtered runs preserve missing-test evidence across all four frameworks and both target frameworks."
