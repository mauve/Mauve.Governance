# Validation targets

This editable catalog names the targets in which validation is required.
`portable` is required. Add a row for each other target; names are independent
and do not imply that one target satisfies another.

| Target | Description | Prerequisites |
| --- | --- | --- |
| portable | Portable automated validation | No privileged or external environment |

Add rows for other required targets, for example `dotnet11-aot` or `azure`.
Features may name a subset in their `Status` section:

```md
**Validation targets:** `portable`, `azure`
```

Omission means all configured targets. Under an individual requirement
heading, the same declaration selects a subset of the feature's targets;
omitting it inherits the feature's targets:

```md
### FEAT-Example-001 - Azure behavior
**Validation targets:** `azure`
```

Tests may use repeatable `ValidationTarget` metadata; omission means all
targets applicable to the owning feature. A test linked to multiple
requirements contributes only where its own and each requirement's targets
intersect. Ledger rows list comma-separated target IDs from the requirement's
targets, or leave the cell empty to apply to all of that requirement's targets.

See [running tests for a validation target](testing-adapters.md#running-tests-for-a-validation-target)
for MSTest, xUnit v2, xUnit v3 and NUnit commands, including how to include
tests without explicit target metadata.

Import each set of TRX files with the actual run target:

```sh
governance evidence test import TestResults/run.trx \
  --validation-target portable --output artifacts/portable.json
governance evidence matrix . --automated artifacts/portable.json \
  --manual artifacts/manual.json --output artifacts/matrix.json --verify
```

When test compilation uses additional C# preprocessor symbols or a language
version override, pass the same `--define` and `--language-version` options to
`governance evidence matrix` so its source completeness scan includes the
applicable tests. `--define` may be supplied more than once.

For a second configured target, run the applicable tests in that target's
actual environment and import their TRX separately. Download the reports into
the reporting job before merging them:

```sh
governance evidence test import TestResults/dotnet11/run.trx \
  --validation-target dotnet11 --output artifacts/dotnet11.json
governance evidence matrix . --automated artifacts/portable.json \
  --automated artifacts/dotnet11.json --output artifacts/matrix.json
```

In GitHub Actions, retain each job's raw TRX and evidence report with
`actions/upload-artifact`, then use `actions/download-artifact` in the
reporting job before running the merge. The repository owns provisioning and
selection for each target; a report filename does not attest the environment.

Each TRX batch must have run on the specified target and come from the
`governance-trx` logger. The importer produces schema-3 reports containing
runner identities. Schema-1 and schema-2 reports remain readable through the
library but must be reimported from their original TRX files for this matrix.

Manual evidence is versioned JSON. Each observation needs a unique ID and
must match a manual procedure in the ledger:

```json
{
  "schemaVersion": 1,
  "observations": [{
    "id": "manual-2026-001",
    "requirement": "FEAT-Example-001",
    "validationTarget": "portable",
    "procedure": "procedures/check.md",
    "procedureVersion": "1",
    "operator": "Reviewer",
    "timestamp": "2026-01-01T12:00:00Z",
    "artifact": "build-123",
    "outcome": "Passed"
  }]
}
```

Automated non-C# procedures listed in the ledger use separate observations:

```json
{
  "schemaVersion": 1,
  "observations": [{
    "id": "job-123-check",
    "requirement": "FEAT-Example-001",
    "validationTarget": "portable",
    "procedure": "tests/check.sh",
    "timestamp": "2026-01-01T12:00:00Z",
    "artifact": "https://example.test/actions/runs/123",
    "outcome": "Passed",
    "producer": "CI"
  }]
}
```

Supply these files with repeatable `--procedure` options. The procedure must
match a normalized repository-relative path in an applicable automated ledger
row; a declared path is not a run observation.

Outcomes are `Passed`, `Failed`, `Skipped`, `NotExecuted`, `Unavailable`,
or `Other`. The matrix is report-only by default. With `--verify`, it writes
the matrix then exits nonzero unless every configured target is represented
and every applicable requirement and feature target is `Passed` or `Waived`.
An empty matrix fails verification. A valid waiver is approved, owned and
unexpired; it accepts the requirement-target gap, not a passing test result.
Observed failed, mixed, unavailable or indeterminate results take precedence
over a waiver. A waiver applies to the whole requirement-target cell, so
review its retained missing tests and methods as well as its stated reason.
This option can be made a required CI check.
It compares each requirement-target cell with its applicable source tests;
unannotated tests are expected on every applicable feature target. A test
linked to multiple requirements contributes independently to each.
The matrix contains cells only for applicable requirement-target pairs; a
feature target with no applicable requirements is `NotObserved`, not passed.
Skipped results do not satisfy an expected test, and a later pass does not
erase a failure. `testCompleteness` lists expected, observed, missing, dynamic
and unmatched test identities. `missingProcedures` lists unobserved automated
procedures. `Incomplete` means some required evidence is still missing.

Dynamic or undetermined data requires a non-neutral method observation; the
report lists those cases because the full runtime data set cannot be proven
from source. Static rows require exact case matching: currently integer and
Boolean literals are supported for all four runners, and short ASCII
strings and null for xUnit v2/v3. For single-ASCII-string xUnit v2 cases, the
supported VSTest adapter's exact case ID also permits long string arguments,
including truncated displays. This requires assembly and executor metadata
from the original Governance TRX; reimport older schema-3 reports to retain
it. Inline rows mixed with dynamic data remain
unmatched because a runner may render both sources identically. Other literals,
custom display names, ambiguous
renderings and unrecognized runner identity conventions remain unobserved
rather than being inferred from counts. Overloaded source tests with the same
runner identity are rejected. The source index is not runner discovery and
cannot establish that dynamically generated or otherwise unrecognized tests
were inventoried. Review those limitations and the actual runner artifacts
before interpreting a pass as exhaustive evidence.
