# FEAT-01 planned: protected run-evidence provenance

## Status

**PLANNED** for hosted run provenance. Local real-runner fixtures verify
pass/fail, skip and rerun behavior for MSTest, xUnit v2/v3 and NUnit under
the active FEAT-01-003 requirement. No protected hosted test artifacts
or required-check evidence has been observed.

## Capability

Collect test-run evidence with protected CI provenance without presenting
untrusted local TRX or source-only inventory as a protected result.

## Context

The active FEAT-01 requirements own TRX parsing, verdict merging and verified
framework metadata. Those checks do not establish where a supplied artifact
originated or whether its CI run was protected. This proposal adds that
provenance boundary without changing the meaning of local test observations.

## Requirements

### FEAT-01-004 - Protected test-run provenance

Hosted release and consumer gates MUST record the exact CI run and trusted
artifact identity for supplied TRX files, verify their integrity, and
distinguish protected required-check results from local fixtures.

**Acceptance:** a future protected-run exercise links imported observations to
the exact CI run, commit and integrity-verified artifact. Negative cases reject
tampered artifacts and untrusted or mismatched run identities without promoting
local or unavailable evidence to a protected pass.

**Security:** an uploaded or edited TRX file must not be presented as
protected evidence solely because its internal test metadata is valid.

## Metrics Impact

**Instruments:** none - this provenance proposal defines no runtime instruments.

## Verification

The existing [metadata](../../../tests/verify-trx-metadata.sh) and
[outcome](../../../tests/verify-trx-outcomes.sh) fixtures exercise local
metadata-bearing TRX and merged outcomes under FEAT-01-003. They do not verify
protected provenance. Hosted identity, integrity and required-check validation
remain planned; no protected run or passing acceptance evidence is claimed.

## Diagrams

```mermaid
flowchart LR
    Run["Protected CI run and commit"] --> Artifact["TRX artifact and digest"]
    Artifact --> Provenance["Planned identity and integrity verification"]
    Provenance --> Evidence["Run observations with verified provenance"]
    Local["Local TRX observations"] --> Unprotected["Unprotected evidence only"]
```
