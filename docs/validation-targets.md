# Validation targets and evidence matrices

A validation target names the environment where a check must run. Examples
include a portable test run, a specific .NET runtime, or a cloud environment.
A target is a requirement for validation; it does not provision that
environment or prove a test ran there.

## Configure targets

Edit `docs/validation-targets.md` in the consumer repository. Keep the
required `portable` target, then add a row for each other required target.
For example, add an `azure` target with a description of the check and its
required test subscription and credentials. Target names are identifiers;
two names do not mean the same environment.

| Target | Description | Prerequisites |
| --- | --- | --- |
| portable | Portable automated validation | No privileged or external environment |

In a feature document, an optional `**Validation targets:**` line selects
which configured targets apply. Without it, every configured target applies.
An individual requirement can narrow its feature's target list in the same
way.

Tests can use repeatable `ValidationTarget` metadata to apply to selected
targets. Tests without target metadata apply to every target that applies to
their feature. Ledger rows can list specific targets; an empty target cell
means all targets that apply to that requirement.

## Run tests and import their reports

Run each test on the actual target environment. Use the Governance TRX
logger to preserve test metadata, then import the emitted TRX with that
target's ID:

```sh
dotnet test path/to/Tests.csproj --logger governance-trx \
  --results-directory TestResults/portable

governance evidence test import TestResults/portable/governance-run.trx \
  --root . --validation-target portable \
  --output artifacts/portable.json
```

Use the TRX path written by your test run. Do not select a target based only
on the report filename. Import runs from other targets into separate evidence
reports or merge them with `--input`.

An exact test filter selects only tests that explicitly name that target.
It does not include tests without target metadata. Run applicable untagged
tests separately without the filter. A filter that discovers no tests is
not a passing result.

For source completeness checks that use additional C# preprocessor symbols
or a language-version override, pass the same `--define` or
`--language-version` values to `governance evidence matrix`.

## Add manual or procedure evidence

Manual checks and supported non-C# procedures use different versioned JSON
formats. These examples correspond to the two ledger rows in the
[workflow guide](testing-and-validation.md#1-choose-targets-and-methods).
Replace all example values with the actual run information. For a manual
check, save the following as `artifacts/manual.json`:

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

All fields shown are required. `procedureVersion` identifies the procedure
version followed, `operator` identifies the person who performed it,
`timestamp` includes a UTC `Z` or numeric offset, and `artifact` identifies
the supporting record. The requirement, target and procedure must match an
applicable manual row in `docs/validation-gaps.md`. Pass this report with
`--manual`.

Automated procedure observations use a separate format. They do not have
`procedureVersion` or `operator` fields; `procedure` identifies the procedure
listed in an applicable automated row in the ledger. Supply them with the
matrix command's repeatable `--procedure` option, not `--manual`:

```json
{
  "schemaVersion": 1,
  "observations": [{
    "id": "procedure-2026-001",
    "requirement": "FEAT-Example-001",
    "validationTarget": "portable",
    "procedure": "tests/check.sh",
    "timestamp": "2026-01-01T12:00:00Z",
    "artifact": "build-123",
    "outcome": "Passed",
    "producer": "CI"
  }]
}
```

Save this report as `artifacts/procedure.json`. All shown fields except
`producer` are required; `procedure` is a normalized repository-relative
path matching the automated ledger row. Both schemas require nonempty IDs
and provenance, timestamps with `Z` or a numeric offset, and actual artifact
identities. Unknown or duplicate JSON fields are rejected. Outcomes in either
schema may be `Passed`, `Failed`, `Skipped`,
`NotExecuted`, `Unavailable`, or `Other`. Pass the JSON report path with
`--procedure` when building the matrix. A declared procedure is not itself a
run observation.

## Build and verify a matrix

The matrix combines the configured targets, feature applicability, validation
ledger, source declarations, and supplied automated or manual observations:

```sh
governance evidence matrix . \
  --automated artifacts/portable.json \
  --manual artifacts/manual.json \
  --procedure artifacts/procedure.json \
  --output artifacts/matrix.json
```

The command is report-only by default. Add `--verify` to fail unless every
configured target is represented and every applicable requirement-target and
feature-target result is `Passed` or validly `Waived`:

```sh
governance evidence matrix . \
  --automated artifacts/portable.json \
  --manual artifacts/manual.json \
  --procedure artifacts/procedure.json \
  --output artifacts/matrix.json \
  --verify
```

Omit any input option for which you have no report; repeat an option to
include multiple reports. Missing inputs remain visible as gaps rather than
being treated as passes.

A waiver accepts a gap for one requirement and target; it is not a passing
test. It must have an approver, owner, reason, and expiry. A failure,
unavailable result, or conflicting observation is not hidden by a waiver.
Skipped results do not satisfy a required test, and a later pass does not
erase an earlier failure.

## Limits to keep in mind

- An evidence report records what its input files say. It is not a signed
  attestation of the machine, identity, or protected environment that
  produced them.
- The source index describes declared tests. It cannot establish that the
  runner discovered or executed them.
- Dynamic test data and some runner-specific parameterized identities cannot
  be matched completely from source. Review unmatched cases and runner
  artifacts before treating a matrix as exhaustive.
- The matrix contains only requirement-target combinations that apply. A
  target with no applicable requirement is `NotObserved`, not passed.
- Without `--verify`, the matrix is a report and does not fail a build.

See the [test metadata guide](testing-adapters.md) for adapter and logger
setup, and the [traceability guide](traceability.md) for source declarations.
