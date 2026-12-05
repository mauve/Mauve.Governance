# FEAT-06: Package release and distribution

## Status

**PARTIAL / PROTECTED-ENVIRONMENT-GATED**. Release-note validation,
package-manifest verification, multi-target Tool packaging and the tagged
release workflow are implemented. The workflow is opt-in and requires
GitHub Packages access plus NuGet Trusted Publishing and a protected
`nuget-staging` environment. The hosted 0.15.0 run published GitHub packages
and uploaded the staging set; all 12 packages are available on NuGet.org.

## Capability

Create a versioned, reviewable release bundle for the Governance package set,
publish it to GitHub Packages, and stage the same package bytes for
explicit NuGet.org promotion.

## Context

The Tool validates tag/changelog alignment and package artifacts against a
versioned manifest. The tagged workflow builds, tests and attests one release
bundle; it does not publish directly to the public NuGet feed. NuGet staging
is a manual review boundary, not a package restore source.

## Requirements

### FEAT-06-001 - Release notes identify the reviewed source

Release notes and the Tool/package-set version MUST correspond to the same annotated
version tag and checked-out commit. The release MUST include one dated,
nonempty Keep a Changelog section for that version; a mismatch or ambiguous
section MUST stop release preparation. The separately versioned Templates
package MUST retain its explicit reviewed version as specified by FEAT-08;
it need not match the Tool release tag.

**Acceptance:** CLI process tests exercise successful note extraction and
reject an unannotated tag.

**Security:** release evidence MUST be bound to the reviewed tagged commit.

### FEAT-06-002 - Distribution preserves the reviewed package set

Every package prepared for distribution MUST match the reviewed manifest's
expected set, version, contents and dependency metadata. Malformed, missing,
unexpected or unverifiable artifacts MUST stop release preparation. The
release bundle MUST provide enough package, dependency, license,
vulnerability, source traceability, checksum and provenance evidence for
maintainers to review before publication or promotion. Executed product tests
MUST be accompanied by metadata-bearing run reports and per-requirement
observations; missing or skipped-only observations MUST NOT appear as passes.

**Acceptance:** package-verifier tests cover valid and invalid package sets;
release-evidence tests cover SPDX dependencies and fail on reported
vulnerabilities. Repeated fixed-timestamp packing MUST produce identical
package hashes.

**Security:** GitHub publication MUST use a repository-scoped credential.
Public NuGet packages MUST first enter staging through a staging-only
Trusted Publishing policy; promotion MUST remain an explicit maintainer
decision. Long-lived NuGet credentials and automatic public promotion are
not permitted.

## Metrics Impact

**Instruments:** none - release tooling emits package and workflow evidence,
not runtime telemetry.

## Verification

`CliProcessTests` exercise release-note extraction, package-set verification,
unknown manifest fields and CLI option documentation.
`CliProcessTests` also checks SPDX generation and vulnerability gating.
`eng/package-manifest.json` verifies all 13 package archives and
symbols. Local unit tests and package verification do not establish that
GitHub Packages, NuGet Trusted Publishing, staging validation or public
promotion succeeded; those require protected hosted execution and maintainer
review. The 0.15.0 hosted run uploaded the packages and symbols to staging;
a maintainer reported validation and promotion, and the 12 packages were
restored from NuGet.org.

## Diagrams

```mermaid
flowchart LR
    Tag["Annotated release tag"] --> Build["Build, test and attest"]
    Build --> GitHub["GitHub Packages"]
    Build --> Stage["NuGet staging group"]
    Stage --> Draft["Draft GitHub Release"]
    Stage --> Review["Maintainer review and promotion"]
    GitHub --> Draft
    Draft --> Publish["Publish GitHub Release"]
    Review --> Publish
```
