# FEAT-05 planned: optional policy modules

## Status

**PLANNED**. Profiles currently select the supported baseline checks; optional
policy modules are not implemented or enforced.

## Capability

Allow a repository to explicitly select additional, independently versioned
policy modules while retaining the profile's required baseline.

## Context

Repositories differ in release controls, supply-chain evidence and hosted
workflow capabilities. Optional policy selection should make those differences
explicit without turning an unavailable or disabled check into passing
evidence.

## Requirements

### FEAT-05-001 - Explicit optional policy selection

An enrolled repository SHOULD be able to select named optional policy modules
in addition to its required profile. A module SHOULD declare its version,
managed assets, validators, required permissions and validation prerequisites.
Missing or incompatible selected modules MUST produce a visible diagnostic;
unselected modules MUST NOT be implied by available documentation.

**Acceptance:** a future implementation demonstrates selection, upgrade,
removal and unavailable-module diagnostics without changing the meaning of
existing profile names.

**Security:** optional selection MUST NOT weaken baseline checks or classify
disabled, unavailable or unobserved validations as passing evidence.

## Metrics Impact

**Instruments:** none - this design adds no runtime instrumentation.

## Verification

No implementation or passing test exists. Future tests should cover module
selection, ownership, upgrades, removal, incompatibility and baseline
preservation.

## Diagrams

```mermaid
flowchart LR
    Profile["Required profile"] --> Baseline["Required baseline"]
    Selection["Explicit optional selections"] --> Modules["Selected policy modules"]
    Baseline --> Validation["Combined validation"]
    Modules --> Validation
```
