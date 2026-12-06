#!/usr/bin/env bash
set -euo pipefail

if [[ $# != 3 ]]; then
    echo "Usage: $0 <test-evidence.json> <validation-gaps.md> <output.json>" >&2
    exit 2
fi

report="$1"
ledger="$2"
output="$3"
ids="$(mktemp)"
trap 'rm -f -- "$ids"' EXIT

jq -e '.Runs | length > 0 and all(.[]; .Tests | length > 0)' "$report" >/dev/null
if ! jq -e '[.Runs[].ValidationTarget // ""] | unique | length == 1' "$report" >/dev/null; then
    echo "This legacy projection accepts one target only; use governance evidence matrix for multiple targets." >&2
    exit 1
fi
awk -F '|' '
    /^\|[[:space:]]*FEAT-/ {
        id = $2
        gsub(/^[[:space:]]+|[[:space:]]+$/, "", id)
        if (id ~ /^FEAT-[[:alnum:]]+(-[[:alnum:]]+)+$/) print id
    }
' "$ledger" | LC_ALL=C sort -u > "$ids"
if [[ ! -s "$ids" ]]; then
    echo "The validation ledger has no requirement IDs." >&2
    exit 1
fi

jq -n --slurpfile evidence "$report" --rawfile ids "$ids" '
    $evidence[0] as $report |
    ($ids | split("\n") | map(select(length > 0))) as $requirements |
    {
      schemaVersion: 1,
      inventory: "Requirement IDs from the validation ledger; extra entries may describe fixtures.",
      requirements: [
        $requirements[] as $id |
        ([$report.Requirements[] | select(.Id == $id)][0] //
          {Id: $id, Status: "NotObserved", Passed: 0, Failed: 0, Other: 0, Skipped: 0, NotExecuted: 0}) +
        {observations: [
          $report.Runs[] as $run |
          $run.Tests[] | select(.Requirements | index($id)) |
          {runId: $run.RunId, runSha256: $run.Sha256, validationTarget: $run.ValidationTarget,
           testId: .Id, name: .Name, outcome: .Outcome}
        ]}
      ],
      unlistedObservedRequirements: [
        $report.Requirements[].Id as $id |
        select($requirements | index($id) | not) | $id
      ]
    }
' > "$output"
