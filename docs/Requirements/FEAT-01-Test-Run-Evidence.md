# FEAT-01: Test-run feature evidence

## Status

**PARTIAL**. The TRX reader, merge library, `evidence test import` command,
metadata-bearing VSTest logger and import of runner-generated TRX with test
details and governance metadata from MTP/NativeAOT are implemented locally.
Real MSTest, xUnit v2/v3 and NUnit runs verify
parameterized pass/fail, skips and reruns. MTP integration tests exercise
managed runs; NativeAOT verification requires a Linux x64 toolchain and
explicit opt-in. MTP class-only identities cannot match method-level source
completeness. Protected hosted execution and artifact provenance remain planned.

## Capability

Aggregate observed test outcomes by each linked feature and requirement
across multiple TRX files, including an existing report and newly supplied
runs. A single observed test execution may link requirements owned by multiple
features.

## Context

Static source traceability describes possible coverage; TRX describes what
was actually observed. The run report MUST NOT fill missing TRX metadata
from source files or display names. See the canonical
[Mauve.Governance Policy](../governance.md).

## Requirements

### FEAT-01-001 - Bounded and truthful TRX evidence

The reader MUST accept only schema-3 evidence imported from runner-generated TRX
with test details and governance metadata from the Governance logger or MTP;
schema-1 and schema-2 reports MUST be rejected and reimported. It MUST reject
malformed, unbounded and external-entity XML, and
tests with missing, duplicate or cross-feature metadata. It MUST retain
individual run identities, test outcomes and digests; duplicate byte-identical
imports MUST be idempotent.

**Acceptance:** parser fixtures reject invalid metadata/XML and the CLI
reports a coded error without writing a success-shaped report.

**Security:** untrusted test output cannot become a fake feature pass or
force unbounded parse work.

### FEAT-01-002 - Order-independent result merging

Verdicts MUST derive from retained Passed, Failed and Other observations.
Skipped/NotExecuted observations MUST remain visible but neutral, and
skipped-only features MUST be NotObserved. Passed+Failed is Mixed,
Passed+Other is Indeterminate, and Failed+Other is Failed.

**Acceptance:** fixture tests cover order independence, a same-file rerun,
incremental imports and duplicate suppression at test, requirement and
feature granularity.

**Security:** a later passing scenario cannot erase a prior failure.

### FEAT-01-003 - Verified metadata-bearing TRX for each framework

The VSTest logger MUST preserve runner-provided feature and requirement IDs
in TRX for MSTest, xUnit v2/v3 and NUnit, including parameterized tests,
skips, failures and distinct reruns. Evidence MUST come from the actual TRX,
never from a source-only traceability index.
Run-completion failures MUST be retained as `test-run-completion` issues.
Runner results that report an assembly-cleanup failure against a duplicate
test ID MUST become an `assembly-cleanup` issue with bounded failure details,
not a second individual test observation. Both issue kinds MUST affect the
owning feature/requirement verdict separately from individual test outcomes.
The validation matrix MUST retain each issue's kind, outcome, details and
run provenance, include it in the affected requirement/feature verdict, and
exclude it from observed-test counts and completeness calculations. Issues
apply to the requirements represented by tests in the same run.
One runner observation MUST contribute to each explicitly linked
feature/requirement pair without duplicating the run or inventing test
observations. Known planned requirement links MAY be retained in imported
observations, but MUST NOT contribute to active matrix coverage or passing
active requirement verdicts; unknown links and owner mismatches MUST fail.
The matrix MUST reject an issue-bearing run with no test observations because
it cannot safely attribute the issue to a feature or requirement.

**Acceptance:** the real-runner metadata and outcome scripts import all four
frameworks' TRX, and the outcome script verifies eight distinct runs, each
with a pass, failure and skip under the owning feature. Integration tests
cover a run linked to active and planned requirements and verify that the
planned link is retained but absent from active matrix cells.
The MSTest assembly-cleanup fixture verifies its failure remains a separate
run issue and does not inflate the individual test-failure count.

**Security:** missing or contradictory metadata fails extraction rather than
being inferred from a test name or source annotation.

## Metrics Impact

**Instruments:** none - no runtime instruments are added.

No runtime metrics are introduced. The tool emits bounded report counts,
not telemetry; no user-controlled test output becomes a metric dimension.

## Verification

`Mauve.Governance.TestResults.Tests` exercises XML security, metadata
validation and merge transitions. Its MTP integration tests exercise managed
TRX import and, with `GOVERNANCE_TEST_NATIVE_AOT=1` on Linux x64, NativeAOT
publication and import. `tests/verify-trx-metadata.sh` imports
11 real runner results, and `tests/verify-trx-outcomes.sh` verifies local
failure, skip and rerun evidence for all four frameworks. Protected hosted
provenance remains unverified.
`tests/verify-local-consumer.sh` additionally restores the packaged Tool,
adapter and logger in an isolated external MSTest consumer and imports a
real passing TRX for each profile. This is local package integration evidence,
not product-consumer acceptance or protected provenance.

## Diagrams

No placement diagram is necessary for this library-only parsing/aggregation
feature; the input TRX and output JSON are explicit in its CLI contract.
