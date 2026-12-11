# FEAT-08: Template package and repository operations

## Status

**IMPLEMENTED** for portable behavior. Hosted publication is
**PROTECTED/ENVIRONMENT-GATED**; see the [validation gaps](../validation-gaps.md).

## Capability

Version the template bundle independently of the Tool, generate its catalog
during build, and expose explicit repository operations rather than command strings.

## Context

Independent template distribution lets consumers review bundle changes
separately from Tool releases. FEAT-02 owns reconciliation behavior; FEAT-06
owns release integrity; FEAT-07 owns the public command grammar.

## Requirements

### FEAT-08-001 - Independent template package identity

`Mauve.Governance.Templates` MUST own all distributed templates. The Tool MUST
use an exact, reviewed Templates version, independently of its own package
version. Ownership manifests MUST identify the bundle and the Tool used to
render it; consumer tool manifests MUST pin that Tool version.

**Acceptance:** installation and update tests use distinct Tool/bundle versions,
including two Tools rendering the same bundle, and reject tampered metadata.

**Security:** runtime template downloads and floating dependency selection are
not permitted; rendering MUST preserve verifiable ownership.

### FEAT-08-002 - Generated bundle catalogs

The Templates build MUST generate sorted, typed paths, ownership kinds,
content hashes and historical catalogs from authored assets and versioned JSON
manifests. Catalog generation MUST reject malformed, duplicate or unsafe input.
Historical catalogs MUST retain the reviewed legacy hashes, schema and profiles.
Historical catalogs MUST distinguish framework-managed paths when checkout
ownership differs from the consumer bundle.
Every asset MUST declare its capability explicitly; no default based on a file
extension MAY enable customization. Companion capability MUST identify its
format-specific extension path and precedence strategy. Historical catalogs
MUST retain customizable path metadata so a later catalog cannot silently
reinterpret an installed base.

**Acceptance:** generator tests cover valid generation, input additions/removals,
stable ordering, malformed history, framework-managed path metadata, unsafe
paths and duplicate entries. Runtime tests compare embedded resources and
installed content with generated hashes.

**Security:** unsupported manifests and catalog/resource mismatches MUST fail
closed before repository changes.

### FEAT-08-003 - Typed repository operations

Enrollment, update and validation MUST have separate typed operation entry
points. Shared ownership, migration, path safety and reconciliation logic MUST
remain reusable without string-based operation dispatch. Existing CLI grammar,
diagnostics, exit behavior and unmanaged-file protections MUST be preserved.
The editable feature-document starter MUST be a scaffold sourced from the
Templates catalog, excluded from ownership manifests, and installed only
when missing.

**Acceptance:** repository operation and CLI process tests cover enrollment,
check/apply, validation, migrations, collision rejection, feature-template
scaffolding and preservation of consumer edits.

**Security:** validation and preview MUST remain read-only; invalid input MUST
be rejected before applying a reconciliation plan.

### FEAT-08-004 - Independent-version release verification

The reviewed release package set MUST include Templates and verify its version
independently of the Tool/package-set version. Local-consumer and release smoke
checks MUST install the exact Tool and verify the corresponding template bundle.

**Acceptance:** package-verifier tests and distinct-version package smoke checks
reject missing Templates artifacts and incorrect versions.

**Security:** package publication MUST preserve the digest, provenance and
protected review boundaries owned by FEAT-06.

## Design

The catalog is an implementation boundary between Templates and the Tool, not
a supported public library API. Historical manifests are reviewed migration
inputs; changing current templates must not rewrite their historical hashes.

The ownership manifest uses schema 3 for authenticated customization bases.
Each merge-capable entry adds a deterministic `BasePath`; `Sha256` authenticates
the upstream base, not an accepted consumer-result hash. The current target
is always the consumer input. Exact-managed entries keep their existing meaning.
Legacy bundles retain their original schema and reviewed hashes.
The `ToolVersion` field allows a Tool-only update to verify hashes
against the Tool that rendered the old bundle before writing the new pin.
Older Tools reject the newly versioned bundle rather than misinterpreting it.

## Metrics Impact

**Instruments:** none - packaging and operation decomposition add no runtime telemetry.

**Diagnostics:** `MGTPL001`

## Verification

Verify catalog integrity and version independence with
[`TemplateCatalogTests`](../../tests/Mauve.Governance.TestResults.Tests/TemplateCatalogTests.cs).
Verify repository-operation safety with
[`RepositorySetupTests`](../../tests/Mauve.Governance.TestResults.Tests/RepositorySetupTests.cs)
and [`ReleaseUpdaterTests`](../../tests/Mauve.Governance.TestResults.Tests/ReleaseUpdaterTests.cs).
Use the [local-consumer check](../../tests/verify-local-consumer.sh) and
[package reproducibility check](../../tests/verify-package-reproducibility.sh)
for distribution behavior. Record run results and hosted-publication evidence
in the [validation ledger](../validation-gaps.md), not this specification.

## Diagrams

```mermaid
flowchart LR
    Sources[Authored templates and historical manifests] --> Build[Build generator]
    Build --> Templates[Mauve.Governance.Templates]
    Templates --> Tool[Exact-version Tool dependency]
    Tool --> Operations[Init / Update / Validate]
    Operations --> Repository[Consumer ownership manifest and files]
```
