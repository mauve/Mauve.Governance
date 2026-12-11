#!/usr/bin/env bash
set -euo pipefail

if [[ $# != 1 ]]; then
    echo "Usage: $0 <new-output-directory>" >&2
    exit 2
fi

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
output="$1"
if [[ -e "$output" ]]; then
    echo "Validation evidence output already exists: $output" >&2
    exit 1
fi
mkdir -p "$output/raw" "$output/requirements" "$output/test-runs"
output="$(cd "$output" && pwd)"
logger="$root/src/Mauve.Governance.Testing.TrxLogger/bin/Release/net10.0"
tool=(dotnet run --project src/Mauve.Governance.Tool -f net11.0 -c Release --no-build --no-restore --)

collect_trx() {
    local name="$1" directory="$output/test-runs/$1"
    local -a emitted
    mapfile -t emitted < <(find "$directory" -maxdepth 1 -name 'governance-*.trx' -type f | sort)
    if (( ${#emitted[@]} == 0 )); then
        echo "Expected at least one governance TRX for $name; found none." >&2
        exit 1
    fi
    for index in "${!emitted[@]}"; do
        local destination="$output/raw/$name.trx"
        if (( ${#emitted[@]} > 1 )); then
            destination="$output/raw/$name-$((index + 1)).trx"
        fi
        cp "${emitted[index]}" "$destination"
        trx_files+=("$destination")
    done
}

trx_files=()
for project in TestResults Requirements Traceability Testing.TrxLogger Testing.Analyzers Logging.Analyzers Testing.MSTest Testing.XunitV2 Testing.NUnit; do
    mkdir -p "$output/test-runs/$project"
    dotnet test "tests/Mauve.Governance.$project.Tests" -c Release --no-build \
        --test-adapter-path "$logger" --logger governance-trx --results-directory "$output/test-runs/$project"
    collect_trx "$project"
done
mkdir -p "$output/test-runs/Testing.XunitV3"
dotnet vstest tests/Mauve.Governance.Testing.XunitV3.Tests/bin/Release/net10.0/Mauve.Governance.Testing.XunitV3.Tests.dll \
    "/TestAdapterPath:$logger" /Logger:governance-trx "/ResultsDirectory:$output/test-runs/Testing.XunitV3"
collect_trx Testing.XunitV3
mkdir -p "$output/test-runs/MSTest.Example"
dotnet test examples/Mauve.Governance.MSTest.Example -c Release --no-build \
    --test-adapter-path "$logger" --logger governance-trx --results-directory "$output/test-runs/MSTest.Example"
collect_trx MSTest.Example

if [[ -n "${GITHUB_SERVER_URL:-}" && -n "${GITHUB_REPOSITORY:-}" && -n "${GITHUB_RUN_ID:-}" ]]; then
    artifact="$GITHUB_SERVER_URL/$GITHUB_REPOSITORY/actions/runs/$GITHUB_RUN_ID/attempts/${GITHUB_RUN_ATTEMPT:-1}"
    producer="GitHub Actions attempt ${GITHUB_RUN_ATTEMPT:-1}"
else
    artifact="local:$output"
    producer="local"
fi
record() {
    local procedure="$1"
    shift
    local timestamp
    timestamp="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
    for requirement in "$@"; do
        jq -nc --arg id "$artifact/$procedure/$requirement" --arg requirement "$requirement" \
            --arg procedure "$procedure" --arg timestamp "$timestamp" \
            --arg artifact "$artifact" --arg producer "$producer" \
            '{id:$id,requirement:$requirement,validationTarget:"portable",procedure:$procedure,
              timestamp:$timestamp,artifact:$artifact,outcome:"Passed",producer:$producer}' \
            >> "$output/procedures.ndjson"
    done
}

bash tests/verify-metadata-filters.sh
record tests/verify-metadata-filters.sh FEAT-Payments-01 FEAT-Payments-02 FEAT-Payments-03 FEAT-Payments-04
bash tests/verify-trx-metadata.sh
record tests/verify-trx-metadata.sh FEAT-01-003 FEAT-03-003 FEAT-10-002
bash tests/verify-trx-outcomes.sh
record tests/verify-trx-outcomes.sh FEAT-03-003
bash tests/verify-matrix-case-completeness.sh
record tests/verify-matrix-case-completeness.sh FEAT-10-004
bash tests/verify-release-updater.sh
record tests/verify-release-updater.sh FEAT-02-001
bash tests/verify-local-consumer.sh
record tests/verify-local-consumer.sh FEAT-01-003 FEAT-02-001 FEAT-02-004 FEAT-03-001 FEAT-04-001 FEAT-08-004 FEAT-09-001 FEAT-10-001
bash tests/verify-feat-11.sh "$output/feat-11"
record tests/verify-feat-11.sh FEAT-11-001 FEAT-11-002 FEAT-11-003 FEAT-11-004

jq -s '{schemaVersion:1,observations:.}' "$output/procedures.ndjson" > "$output/procedures.json"
"${tool[@]}" evidence test import "${trx_files[@]}" --validation-target portable --output "$output/evidence.json"
"${tool[@]}" evidence source generate . "$output/traceability.json"
cp docs/validation-targets.md docs/validation-gaps.md "$output/"
cp docs/Requirements/FEAT-*.md "$output/requirements/"
"${tool[@]}" evidence matrix . --automated "$output/evidence.json" --procedure "$output/procedures.json" \
    --output "$output/matrix.json" --verify
