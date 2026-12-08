# FEAT-10: Validation targets and evidence matrix

## Status

**PARTIAL**. Some statically declared cases cannot yet be matched reliably
to runner observations, so their completeness remains unverified. Hosted
target evidence remains unverified.

## Capability

Let repositories declare the targets in which their features require
validation and report actual evidence independently for each target.

## Context

Targets are flat consumer-defined identifiers. `portable` is reserved for
portable automated validation. Targets do not imply one another, even when
their names describe related runtimes, architectures, providers, or stages.
Declarations are not execution evidence.
Test metadata does not provision an environment or enforce runner selection.
An exact target filter selects explicitly tagged tests, not unannotated
tests, which remain applicable to all feature targets.

## Requirements

### FEAT-10-001 - Consumer-owned targets and applicability

Enrollment MUST create an editable target catalog containing `portable` and
MUST preserve it on updates. Enabled repository validation MUST reject
unknown or malformed targets. An omitted feature target declaration means
all configured targets. A requirement MAY declare a subset of its feature's
targets; omission inherits the feature's targets. Omitted test target metadata
means all targets applicable to its feature. Explicit test targets MUST be
applicable to that feature; for each linked requirement, test applicability is
the intersection with that requirement's targets.

**Acceptance:** enrollment and validation tests cover preservation, defaults,
explicit subsets, duplicates, unknown IDs, and invalid catalog files.

**Security:** untrusted catalog or metadata input MUST NOT bypass validation
or overwrite consumer-owned content.

### FEAT-10-002 - Target-scoped automated evidence

Every imported TRX run MUST identify exactly one configured actual target.
The report MUST retain run provenance and runner-provided target restrictions,
and MUST aggregate observations separately for each target. Schema-1
reports MUST NOT be silently assigned a target.

**Acceptance:** real runner metadata and report tests cover multiple targets,
incremental imports, duplicates, conflicting outcomes, and invalid metadata.

**Security:** a result from one target MUST NOT create a pass for another.

### FEAT-10-003 - Target-aware validation gaps and manual evidence

The validation ledger MUST identify applicable targets separately from
prerequisites. An empty target cell applies to all of the requirement's
targets, and explicit targets MUST be a subset of them. Manual observations MUST identify requirement, target,
procedure and version, operator, time, artifact identity, and actual outcome.
Unknown validation-method diagnostics MUST list the fixed supported method
labels. Unknown-target diagnostics MUST list IDs from the repository's
`docs/validation-targets.md` catalog and distinguish a known but inapplicable
target from an unknown one. Successful repository validation MUST report
requirement usage for every configured target, including targets with no
usage, and ledger row counts by declared method. Ledger counts MUST NOT be
presented as executed-test evidence.
Missing, unavailable, and waived methods MUST NOT be treated as passes.

**Acceptance:** ledger and manual-evidence tests cover target subsets,
malformed input, actionable method and target diagnostics, missing provenance,
waivers, and duplicate observations. Repository validation process tests
cover target usage and declared-method counts.

**Security:** unverified declarations MUST NOT become observed evidence.

### FEAT-10-004 - Evidence matrix and optional verification

The release report MUST combine the target catalog, feature applicability,
ledger, automated reports and manual observations into a deterministic
requirement-by-target matrix with retained provenance and truthful verdicts.
It MUST omit inapplicable requirement-target pairs and report a feature target
with no applicable requirements as `NotObserved`.
Passing observations MUST NOT be represented as proof that every applicable
test associated with a requirement ran unless completeness is established.
Completeness MUST be evaluated per requirement and target, and a feature
MUST NOT pass on a target while an applicable requirement is incomplete.
Statically enumerable parameterized cases MUST each be observed; for
non-enumerable data, at least one non-neutral observation is required and
the inability to prove an exhaustive case set MUST be disclosed.
By default the report MUST remain report-only. An explicit verification mode
MUST fail unless every configured target is represented and every applicable
requirement and feature target is `Passed` or covered by an approved unexpired
waiver. A waiver MUST remain distinct from a pass; observed failures and
unavailable or indeterminate outcomes MUST NOT be hidden by it. Verification
MUST write the matrix even when valid evidence does not satisfy the gate.
Dynamic cases remain explicitly non-exhaustive under this contract.

**Acceptance:** matrix and command tests cover complete and incomplete
requirement-target inventories, static and dynamic cases, feature rollup,
unobserved, missing, unavailable, waived, passed, failed and mixed evidence,
verification exit status and output retention across distinct targets.

**Security:** missing, skipped or unavailable evidence MUST NOT become a
successful result, and later passes MUST NOT erase failures.

## Metrics Impact

**Instruments:** none - validation reports add no runtime telemetry.

## Verification

Behavioral tests exercise catalog parsing, applicability, target-scoped
imports, manual observations and matrix reporting. The editable
`docs/validation-gaps.md` records their declarations. Real-runner and
consumer scripts exercise local integration; declarations and unavailable
hosted targets are not passing execution evidence. The
[adapter guide](../testing-adapters.md#restrict-tests-to-validation-targets)
explains framework-specific selection, unrestricted tests and evidence import.

## Diagrams

No diagram is needed: the catalog and declarations feed a report that
separately consumes observed automated and manual evidence.
