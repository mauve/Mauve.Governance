#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
work="$(mktemp -d)"
trap 'rm -rf -- "$work"' EXIT

cat >"$work/report.json" <<'EOF'
{
  "Runs": [
    {"RunId":"run-1","Sha256":"hash-1","Tests":[
      {"Id":"test-1","Name":"one","Requirements":["FEAT-01-001"],"Outcome":"Passed"},
      {"Id":"test-2","Name":"two","Requirements":["FEAT-01-002"],"Outcome":"NotExecuted"}
    ]},
    {"RunId":"run-2","Sha256":"hash-2","Tests":[
      {"Id":"test-1","Name":"one","Requirements":["FEAT-01-001"],"Outcome":"Failed"}
    ]}
  ],
  "Requirements": [
    {"Id":"FEAT-01-001","Status":"Mixed","Passed":1,"Failed":1,"Other":0,"Skipped":0,"NotExecuted":0},
    {"Id":"FEAT-01-002","Status":"NotObserved","Passed":0,"Failed":0,"Other":0,"Skipped":0,"NotExecuted":1},
    {"Id":"FEAT-99-001","Status":"Passed","Passed":1,"Failed":0,"Other":0,"Skipped":0,"NotExecuted":0}
  ]
}
EOF
cat >"$work/ledger.md" <<'EOF'
| Requirement | Method |
| FEAT-01-001 | portable automated |
| FEAT-01-002 | portable automated |
| FEAT-01-003 | missing |
| FEAT-01-001 | manual |
EOF

bash "$root/tests/requirement-evidence.sh" "$work/report.json" "$work/ledger.md" "$work/result.json"
jq -e '
    (.requirements | length == 3) and
    (.requirements[] | select(.Id == "FEAT-01-001") |
      .Status == "Mixed" and (.observations | length == 2)) and
    (.requirements[] | select(.Id == "FEAT-01-002") |
      .Status == "NotObserved" and .NotExecuted == 1) and
    (.requirements[] | select(.Id == "FEAT-01-003") |
      .Status == "NotObserved" and (.observations | length == 0)) and
    (.unlistedObservedRequirements == ["FEAT-99-001"])
' "$work/result.json" >/dev/null

printf '{"Runs":[],"Requirements":[]}\n' >"$work/empty.json"
if bash "$root/tests/requirement-evidence.sh" "$work/empty.json" "$work/ledger.md" "$work/invalid.json"; then
    echo "Expected empty test evidence to fail." >&2
    exit 1
fi
jq '.Runs[0].ValidationTarget = "portable" | .Runs[1].ValidationTarget = "azure"' \
    "$work/report.json" >"$work/multi-target.json"
if bash "$root/tests/requirement-evidence.sh" "$work/multi-target.json" "$work/ledger.md" "$work/invalid.json"; then
    echo "Expected multi-target evidence to be rejected by the legacy projection." >&2
    exit 1
fi
echo "Requirement evidence projection verified."
